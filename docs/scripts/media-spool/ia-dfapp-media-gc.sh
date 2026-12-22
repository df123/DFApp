#!/bin/bash
set -euo pipefail

# DFApp ia 媒体中转目录保底清理脚本（部署于 ia:/usr/local/sbin/dfapp-media-gc）
# 防止异常堆积写满 ia 影响 xray 与数据库备份
ROOT_DIR="${MEDIA_SPOOL_ROOT:-/var/lib/dfapp-media}"
MAX_SPOOL_BYTES="${MEDIA_SPOOL_GC_MAX_BYTES:-$((10500 * 1024 * 1024))}"
TARGET_SPOOL_BYTES="${MEDIA_SPOOL_GC_TARGET_BYTES:-$((9500 * 1024 * 1024))}"
MIN_ROOT_FREE_BYTES="${MEDIA_SPOOL_MIN_FREE_BYTES:-$((3072 * 1024 * 1024))}"
MAX_ROOT_USE_PCT="${MEDIA_SPOOL_MAX_ROOT_USE_PCT:-82}"

if [ ! -d "$ROOT_DIR" ]; then
    exit 0
fi

# 清理遗留的过期临时文件（超过 2 小时）
find "$ROOT_DIR" -type f -name '*.tmp.*' -mmin +120 -delete || true

need_gc() {
    local used free_b pct
    used="$(du -sb "$ROOT_DIR" | awk '{print $1}')"
    free_b="$(df -B1 --output=avail "$ROOT_DIR" | tail -n 1 | tr -d '[:space:]')"
    pct="$(df --output=pcent "$ROOT_DIR" | tail -n 1 | tr -dc '0-9')"
    [ "$used" -gt "$MAX_SPOOL_BYTES" ] || [ "$free_b" -lt "$MIN_ROOT_FREE_BYTES" ] || [ "$pct" -ge "$MAX_ROOT_USE_PCT" ]
}

below_target() {
    local used free_b pct
    used="$(du -sb "$ROOT_DIR" | awk '{print $1}')"
    free_b="$(df -B1 --output=avail "$ROOT_DIR" | tail -n 1 | tr -d '[:space:]')"
    pct="$(df --output=pcent "$ROOT_DIR" | tail -n 1 | tr -dc '0-9')"
    [ "$used" -le "$TARGET_SPOOL_BYTES" ] && [ "$free_b" -ge "$MIN_ROOT_FREE_BYTES" ] && [ "$pct" -lt "$MAX_ROOT_USE_PCT" ]
}

if ! need_gc; then
    exit 0
fi

deleted=0
while IFS= read -r line; do
    file="${line#* }"
    if [ -L "$file" ] || [ ! -f "$file" ]; then
        continue
    fi
    rm -f -- "$file"
    deleted=$((deleted + 1))
    if below_target; then
        break
    fi
done < <(find "$ROOT_DIR" -type f -printf '%T@ %p\n' | sort -n)

find "$ROOT_DIR" -mindepth 1 -type d -empty -delete || true
echo "[OK] 媒体中转保底清理完成，删除 ${deleted} 个文件"
