#!/bin/bash
set -euo pipefail

# DFApp 生产数据库在线热备脚本（部署于 cc:/usr/local/sbin/dfapp-backup）
DB_PATH="${DB_PATH:-/home/telegram/publish/DFApp.db}"
DICT_PATH="${DICT_PATH:-/home/telegram/publish/App_Data/rss-words/dictionary.json}"
BACKUP_DIR="${BACKUP_DIR:-/var/backups/dfapp}"
BACKUP_GROUP="${BACKUP_GROUP:-dfappbackup}"
KEEP_COUNT="${KEEP_COUNT:-7}"
LOCK_FILE="/run/dfapp-backup.lock"

exec 9>"$LOCK_FILE"
if ! flock -n 9; then
    echo "[ERROR] 已有备份任务正在运行" >&2
    exit 1
fi

WORK_DIR="$(mktemp -d /tmp/dfapp-backup.XXXXXX)"
cleanup() {
    rm -rf "$WORK_DIR"
}
trap cleanup EXIT

for cmd in sqlite3 python3 tar gzip sha256sum; do
    if ! command -v "$cmd" >/dev/null 2>&1; then
        echo "[ERROR] 缺少必要命令: $cmd" >&2
        exit 1
    fi
done

if [ ! -f "$DB_PATH" ]; then
    echo "[ERROR] 未找到数据库文件: $DB_PATH" >&2
    exit 1
fi

mkdir -p "$BACKUP_DIR"
TS="$(date -u +%Y%m%d-%H%M%S)"
NAME="dfapp-backup-${TS}"
ARCHIVE_NAME="${NAME}.tar.gz"
SHA_NAME="${NAME}.sha256"
STAGING="${WORK_DIR}/staging"
mkdir -p "$STAGING"

# 使用 SQLite 在线备份 API 安全合并 WAL
sqlite3 "$DB_PATH" ".backup '${STAGING}/DFApp.db'"

HAS_DICT=false
if [ -f "$DICT_PATH" ]; then
    mkdir -p "${STAGING}/rss-words"
    cp -f "$DICT_PATH" "${STAGING}/rss-words/dictionary.json"
    HAS_DICT=true
fi

# 校验快照完整性并生成清单
python3 - "${STAGING}/DFApp.db" "${STAGING}/manifest.json" "$HAS_DICT" <<'PYEOF'
import datetime, hashlib, json, os, socket, sqlite3, sys

db_path, manifest_path, has_dict = sys.argv[1], sys.argv[2], sys.argv[3].lower() == "true"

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

h = hashlib.sha256()
with open(db_path, "rb") as f:
    for chunk in iter(lambda: f.read(1024 * 1024), b""):
        h.update(chunk)

manifest = {
    "createdAtUtc": datetime.datetime.now(datetime.timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ"),
    "hostname": socket.gethostname(),
    "dbBytes": os.path.getsize(db_path),
    "dbSha256": h.hexdigest(),
    "bookkeepingCategoryCount": cat_count,
    "bookkeepingExpenditureCount": exp_count,
    "hasDictionary": has_dict,
}
with open(manifest_path, "w", encoding="utf-8") as f:
    json.dump(manifest, f, ensure_ascii=False, indent=2)
PYEOF

tar -czf "${WORK_DIR}/${ARCHIVE_NAME}" -C "$STAGING" .
(
    cd "$WORK_DIR"
    sha256sum "$ARCHIVE_NAME" > "$SHA_NAME"
)

# 原子落盘并授权给只读拉取组
install -m 0640 -o root -g "$BACKUP_GROUP" "${WORK_DIR}/${ARCHIVE_NAME}" "${BACKUP_DIR}/${ARCHIVE_NAME}.tmp"
install -m 0640 -o root -g "$BACKUP_GROUP" "${WORK_DIR}/${SHA_NAME}" "${BACKUP_DIR}/${SHA_NAME}.tmp"
mv -f "${BACKUP_DIR}/${ARCHIVE_NAME}.tmp" "${BACKUP_DIR}/${ARCHIVE_NAME}"
mv -f "${BACKUP_DIR}/${SHA_NAME}.tmp" "${BACKUP_DIR}/${SHA_NAME}"

printf '%s\n' "$ARCHIVE_NAME" > "${BACKUP_DIR}/LATEST.tmp"
chown "root:${BACKUP_GROUP}" "${BACKUP_DIR}/LATEST.tmp"
chmod 0640 "${BACKUP_DIR}/LATEST.tmp"
mv -f "${BACKUP_DIR}/LATEST.tmp" "${BACKUP_DIR}/LATEST"

# 轮转清理，仅保留最新 KEEP_COUNT 份
mapfile -t archives < <(find "$BACKUP_DIR" -maxdepth 1 -type f -name 'dfapp-backup-[0-9][0-9][0-9][0-9][0-9][0-9][0-9][0-9]-[0-9][0-9][0-9][0-9][0-9][0-9].tar.gz' -printf '%f\n' | sort -r)
if [ "${#archives[@]}" -gt "$KEEP_COUNT" ]; then
    for old in "${archives[@]:$KEEP_COUNT}"; do
        if [ "$old" = "$ARCHIVE_NAME" ]; then
            continue
        fi
        base="${old%.tar.gz}"
        rm -f "${BACKUP_DIR}/${old}" "${BACKUP_DIR}/${base}.sha256"
    done
fi

SIZE_HUMAN="$(du -h "${BACKUP_DIR}/${ARCHIVE_NAME}" | awk '{print $1}')"
echo "[OK] 备份完成: ${BACKUP_DIR}/${ARCHIVE_NAME} (${SIZE_HUMAN})"
