#!/bin/bash
set -euo pipefail

# DFApp 备份拉取、校验、归档与轮转脚本（部署于 ia 与 k20:/usr/local/sbin/dfapp-backup-pull）
CONFIG_FILE="${DFAPP_BACKUP_CONFIG:-/etc/default/dfapp-backup-pull}"
if [ ! -f "$CONFIG_FILE" ]; then
    echo "[ERROR] 缺少配置文件: $CONFIG_FILE" >&2
    exit 1
fi
# shellcheck source=/dev/null
source "$CONFIG_FILE"

REMOTE_HOST="${REMOTE_HOST:?缺少 REMOTE_HOST}"
REMOTE_PORT="${REMOTE_PORT:-28067}"
REMOTE_USER="${REMOTE_USER:-dfappbackup}"
SSH_KEY="${SSH_KEY:?缺少 SSH_KEY}"
KNOWN_HOSTS="${KNOWN_HOSTS:?缺少 KNOWN_HOSTS}"
BACKUP_DIR="${BACKUP_DIR:?缺少 BACKUP_DIR}"
DAILY_KEEP="${DAILY_KEEP:-30}"
MONTHLY_KEEP="${MONTHLY_KEEP:-12}"
MAX_AGE_HOURS="${MAX_AGE_HOURS:-28}"
NOTIFY_CMD="${NOTIFY_CMD:-}"
UPTIME_KUMA_PUSH_URL="${UPTIME_KUMA_PUSH_URL:-}"
LOCK_FILE="/run/dfapp-backup-pull.lock"

STEP="初始化"
HOST_LABEL="$(hostname)"

notify_failure() {
    local code=$?
    local reason="${1:-步骤「${STEP}」失败（退出码 ${code}）}"
    echo "[ERROR] ${HOST_LABEL}: ${reason}" >&2
    if [ -n "$NOTIFY_CMD" ] && [ -x "$NOTIFY_CMD" ]; then
        "$NOTIFY_CMD" send --level timeSensitive --group DFApp --key dfapp-backup-fail --every 21600 \
            "DFApp 数据库备份失败" "${HOST_LABEL}: ${reason}" || true
    fi
}
trap 'notify_failure' ERR

exec 9>"$LOCK_FILE"
if ! flock -n 9; then
    echo "[ERROR] 已有备份拉取任务正在运行" >&2
    exit 1
fi

WORK_DIR="$(mktemp -d /tmp/dfapp-backup-pull.XXXXXX)"
cleanup() {
    rm -rf "$WORK_DIR"
}
trap cleanup EXIT

for cmd in ssh python3 tar gzip sha256sum; do
    if ! command -v "$cmd" >/dev/null 2>&1; then
        echo "[ERROR] 缺少必要命令: $cmd" >&2
        exit 1
    fi
done

mkdir -p "${BACKUP_DIR}/daily" "${BACKUP_DIR}/monthly"

SSH_OPTS=(
    -i "$SSH_KEY"
    -o BatchMode=yes
    -o StrictHostKeyChecking=yes
    -o "UserKnownHostsFile=${KNOWN_HOSTS}"
    -o ConnectTimeout=15
    -p "$REMOTE_PORT"
)

remote_get() {
    ssh "${SSH_OPTS[@]}" "${REMOTE_USER}@${REMOTE_HOST}" "get $1"
}

STEP="获取远端 LATEST"
ARCHIVE_NAME="$(remote_get LATEST | tr -d '\r\n')"
if [[ ! "$ARCHIVE_NAME" =~ ^dfapp-backup-([0-9]{8}-[0-9]{6})\.tar\.gz$ ]]; then
    echo "[ERROR] LATEST 文件名非法: ${ARCHIVE_NAME}" >&2
    exit 1
fi
BACKUP_TS="${BASH_REMATCH[1]}"
BASE_NAME="${ARCHIVE_NAME%.tar.gz}"
SHA_NAME="${BASE_NAME}.sha256"

STEP="检查备份新鲜度"
AGE_INFO="$(python3 - "$BACKUP_TS" "$MAX_AGE_HOURS" <<'PYEOF'
import datetime, sys
ts_str, max_hours = sys.argv[1], float(sys.argv[2])
dt = datetime.datetime.strptime(ts_str, "%Y%m%d-%H%M%S").replace(tzinfo=datetime.timezone.utc)
age_hours = (datetime.datetime.now(datetime.timezone.utc) - dt).total_seconds() / 3600.0
print(f"{age_hours:.2f}")
if age_hours > max_hours:
    print(f"远端最新备份已过期: {age_hours:.2f}h > {max_hours}h", file=sys.stderr)
    sys.exit(2)
if age_hours < -1.0:
    print(f"远端最新备份时间戳异常（超前当前时间）: {age_hours:.2f}h", file=sys.stderr)
    sys.exit(2)
PYEOF
)"

DAILY_ARCHIVE="${BACKUP_DIR}/daily/${ARCHIVE_NAME}"
DAILY_SHA="${BACKUP_DIR}/daily/${SHA_NAME}"
NEED_DOWNLOAD=true

if [ -f "$DAILY_ARCHIVE" ] && [ -f "$DAILY_SHA" ]; then
    if (cd "${BACKUP_DIR}/daily" && sha256sum -c "$SHA_NAME" >/dev/null 2>&1); then
        NEED_DOWNLOAD=false
        cp -f "$DAILY_ARCHIVE" "${WORK_DIR}/${ARCHIVE_NAME}"
        cp -f "$DAILY_SHA" "${WORK_DIR}/${SHA_NAME}"
        echo "[INFO] 本地已存在并通过校验: ${ARCHIVE_NAME}（距今 ${AGE_INFO}h）"
    fi
fi

if [ "$NEED_DOWNLOAD" = true ]; then
    STEP="下载校验文件"
    remote_get "$SHA_NAME" > "${WORK_DIR}/${SHA_NAME}"
    STEP="下载备份压缩包"
    remote_get "$ARCHIVE_NAME" > "${WORK_DIR}/${ARCHIVE_NAME}"
fi

STEP="校验 SHA256"
(
    cd "$WORK_DIR"
    sha256sum -c "$SHA_NAME" >/dev/null
)

STEP="解压并校验 SQLite 完整性"
EXTRACT_DIR="${WORK_DIR}/extract"
mkdir -p "$EXTRACT_DIR"
tar -xzf "${WORK_DIR}/${ARCHIVE_NAME}" -C "$EXTRACT_DIR"

SUMMARY_JSON="$(python3 - "${EXTRACT_DIR}/DFApp.db" "${EXTRACT_DIR}/manifest.json" "$ARCHIVE_NAME" "$AGE_INFO" <<'PYEOF'
import datetime, json, os, sqlite3, sys

db_path, manifest_path, archive_name, age_hours = sys.argv[1], sys.argv[2], sys.argv[3], float(sys.argv[4])
if not os.path.isfile(db_path):
    raise RuntimeError("备份包缺少 DFApp.db")

conn = sqlite3.connect(db_path)
try:
    rows = conn.execute("PRAGMA integrity_check;").fetchall()
    if rows != [("ok",)]:
        raise RuntimeError(f"integrity_check 失败: {rows}")
    cat_count = conn.execute("SELECT COUNT(*) FROM AppBookkeepingCategory").fetchone()[0]
    exp_count = conn.execute("SELECT COUNT(*) FROM AppBookkeepingExpenditure").fetchone()[0]
    if cat_count <= 0 or exp_count <= 0:
        raise RuntimeError(f"关键表为空: category={cat_count}, expenditure={exp_count}")
finally:
    conn.close()

manifest = {}
if os.path.isfile(manifest_path):
    with open(manifest_path, "r", encoding="utf-8") as f:
        manifest = json.load(f)

summary = {
    "verifiedAtUtc": datetime.datetime.now(datetime.timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ"),
    "archive": archive_name,
    "ageHours": age_hours,
    "dbBytes": os.path.getsize(db_path),
    "bookkeepingCategoryCount": cat_count,
    "bookkeepingExpenditureCount": exp_count,
    "hasDictionary": bool(manifest.get("hasDictionary", False)),
    "remoteCreatedAtUtc": manifest.get("createdAtUtc"),
}
print(json.dumps(summary, ensure_ascii=False))
PYEOF
)"

if [ "$NEED_DOWNLOAD" = true ]; then
    STEP="原子写入 daily 备份"
    install -m 0600 "${WORK_DIR}/${ARCHIVE_NAME}" "${DAILY_ARCHIVE}.tmp"
    install -m 0600 "${WORK_DIR}/${SHA_NAME}" "${DAILY_SHA}.tmp"
    mv -f "${DAILY_ARCHIVE}.tmp" "$DAILY_ARCHIVE"
    mv -f "${DAILY_SHA}.tmp" "$DAILY_SHA"
fi

STEP="月度归档"
MONTH_KEY="${BACKUP_TS:0:6}"
if ! find "${BACKUP_DIR}/monthly" -maxdepth 1 -type f -name "dfapp-backup-${MONTH_KEY}*.tar.gz" | grep -q .; then
    cp -f "$DAILY_ARCHIVE" "${BACKUP_DIR}/monthly/${ARCHIVE_NAME}.tmp"
    cp -f "$DAILY_SHA" "${BACKUP_DIR}/monthly/${SHA_NAME}.tmp"
    chmod 0600 "${BACKUP_DIR}/monthly/${ARCHIVE_NAME}.tmp" "${BACKUP_DIR}/monthly/${SHA_NAME}.tmp"
    mv -f "${BACKUP_DIR}/monthly/${ARCHIVE_NAME}.tmp" "${BACKUP_DIR}/monthly/${ARCHIVE_NAME}"
    mv -f "${BACKUP_DIR}/monthly/${SHA_NAME}.tmp" "${BACKUP_DIR}/monthly/${SHA_NAME}"
    echo "[INFO] 已生成当月归档: ${ARCHIVE_NAME}"
fi

STEP="轮转旧备份"
rotate_dir() {
    local dir="$1"
    local keep="$2"
    if [ "$keep" -le 0 ]; then
        return
    fi
    mapfile -t files < <(find "$dir" -maxdepth 1 -type f -name 'dfapp-backup-[0-9][0-9][0-9][0-9][0-9][0-9][0-9][0-9]-[0-9][0-9][0-9][0-9][0-9][0-9].tar.gz' -printf '%f\n' | sort -r)
    if [ "${#files[@]}" -gt "$keep" ]; then
        for old in "${files[@]:$keep}"; do
            base="${old%.tar.gz}"
            rm -f "${dir}/${old}" "${dir}/${base}.sha256"
        done
    fi
}
rotate_dir "${BACKUP_DIR}/daily" "$DAILY_KEEP"
rotate_dir "${BACKUP_DIR}/monthly" "$MONTHLY_KEEP"

printf '%s\n' "$SUMMARY_JSON" > "${BACKUP_DIR}/last-success.json.tmp"
chmod 0600 "${BACKUP_DIR}/last-success.json.tmp"
mv -f "${BACKUP_DIR}/last-success.json.tmp" "${BACKUP_DIR}/last-success.json"

if [ -n "$UPTIME_KUMA_PUSH_URL" ]; then
    curl -fsS --max-time 15 "$UPTIME_KUMA_PUSH_URL" >/dev/null || echo "[WARN] Uptime Kuma 心跳回调失败" >&2
fi

echo "[OK] 拉取并校验完成: ${ARCHIVE_NAME} (${SUMMARY_JSON})"
