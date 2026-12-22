#!/bin/bash
set -euo pipefail
umask 022

# DFApp ia 媒体中转受限 SSH 强制命令（部署于 ia:/usr/local/sbin/dfapp-media-spool）
# 配合 authorized_keys 的 command="/usr/local/sbin/dfapp-media-spool",restrict 使用
ROOT_DIR="${MEDIA_SPOOL_ROOT:-/var/lib/dfapp-media}"
QUOTA_BYTES="${MEDIA_SPOOL_QUOTA_BYTES:-$((10240 * 1024 * 1024))}"
MIN_ROOT_FREE_BYTES="${MEDIA_SPOOL_MIN_FREE_BYTES:-$((3072 * 1024 * 1024))}"
REL_RE='^[A-Za-z0-9._-]+(/[A-Za-z0-9._-]+)*$'
CMD="${SSH_ORIGINAL_COMMAND:-}"

forbid() {
    echo "forbidden" >&2
    exit 1
}

validate_relpath() {
    local rel="$1"
    if [[ ! "$rel" =~ $REL_RE ]]; then
        forbid
    fi
    local seg
    IFS='/' read -ra segs <<< "$rel"
    for seg in "${segs[@]}"; do
        # 拒绝 ..、. 与隐藏文件/目录段
        if [ -z "$seg" ] || [ "$seg" = "." ] || [ "$seg" = ".." ] || [[ "$seg" == .* ]]; then
            forbid
        fi
    done
}

used_bytes() {
    du -sb "$ROOT_DIR" 2>/dev/null | awk '{print $1}'
}

root_free_bytes() {
    df -B1 --output=avail "$ROOT_DIR" | tail -n 1 | tr -d '[:space:]'
}

cleanup_empty_dirs() {
    local dir="$1"
    while [ "$dir" != "$ROOT_DIR" ] && [[ "$dir" == "$ROOT_DIR/"* ]]; do
        if ! rmdir "$dir" 2>/dev/null; then
            break
        fi
        dir="$(dirname "$dir")"
    done
}

if [ -z "$CMD" ]; then
    forbid
fi

mkdir -p "$ROOT_DIR"

read -r op arg1 arg2 extra <<< "$CMD" || true
if [ -n "${extra:-}" ]; then
    forbid
fi

case "${op:-}" in
    usage)
        if [ -n "${arg1:-}" ]; then forbid; fi
        printf '%s %s %s %s\n' "$(used_bytes)" "$QUOTA_BYTES" "$(root_free_bytes)" "$MIN_ROOT_FREE_BYTES"
        ;;
    stat)
        if [ -z "${arg1:-}" ] || [ -n "${arg2:-}" ]; then forbid; fi
        validate_relpath "$arg1"
        full="${ROOT_DIR}/${arg1}"
        if [ -L "$full" ] || [ ! -f "$full" ]; then
            echo "missing" >&2
            exit 2
        fi
        stat -c '%s' -- "$full"
        ;;
    put)
        if [ -z "${arg1:-}" ] || [ -z "${arg2:-}" ]; then forbid; fi
        validate_relpath "$arg1"
        if [[ ! "$arg2" =~ ^[0-9]+$ ]]; then forbid; fi
        expected="$arg2"
        if [ "$expected" -le 0 ]; then
            echo "invalid_size" >&2
            exit 1
        fi
        used="$(used_bytes)"
        free_b="$(root_free_bytes)"
        if [ $((used + expected)) -gt "$QUOTA_BYTES" ] || [ $((free_b - expected)) -lt "$MIN_ROOT_FREE_BYTES" ]; then
            echo "quota_exceeded used=${used} quota=${QUOTA_BYTES} free=${free_b} min_free=${MIN_ROOT_FREE_BYTES} need=${expected}" >&2
            exit 28
        fi
        full="${ROOT_DIR}/${arg1}"
        parent="$(dirname "$full")"
        mkdir -p "$parent"
        # 确保目录对 Apache www-data 可遍历
        chmod 0755 "$ROOT_DIR" "$parent"
        tmp="${full}.tmp.$$"
        trap 'rm -f "$tmp"' EXIT
        cat > "$tmp"
        actual="$(stat -c '%s' -- "$tmp")"
        if [ "$actual" -ne "$expected" ]; then
            echo "size_mismatch expected=${expected} actual=${actual}" >&2
            exit 1
        fi
        chmod 0644 "$tmp"
        mv -f "$tmp" "$full"
        trap - EXIT
        echo "ok ${actual}"
        ;;
    delete)
        if [ -z "${arg1:-}" ] || [ -n "${arg2:-}" ]; then forbid; fi
        validate_relpath "$arg1"
        full="${ROOT_DIR}/${arg1}"
        if [ -L "$full" ]; then
            forbid
        fi
        if [ -f "$full" ]; then
            rm -f -- "$full"
            cleanup_empty_dirs "$(dirname "$full")"
        fi
        echo "ok"
        ;;
    *)
        forbid
        ;;
esac
