#!/bin/bash
set -euo pipefail

# DFApp 只读备份 SSH 强制命令（部署于 cc:/usr/local/sbin/dfapp-backup-serve）
# 配合 authorized_keys 的 command="/usr/local/sbin/dfapp-backup-serve",restrict 使用
BACKUP_DIR="/var/backups/dfapp"
NAME_RE='^(LATEST|dfapp-backup-[0-9]{8}-[0-9]{6}\.(tar\.gz|sha256))$'
CMD="${SSH_ORIGINAL_COMMAND:-}"

forbid() {
    echo "forbidden" >&2
    exit 1
}

if [ -z "$CMD" ]; then
    forbid
fi

case "$CMD" in
    list)
        find "$BACKUP_DIR" -maxdepth 1 -type f -printf '%f\n' | grep -E "$NAME_RE" | sort || true
        ;;
    "get "*)
        target="${CMD#get }"
        if [[ ! "$target" =~ $NAME_RE ]]; then
            forbid
        fi
        full="${BACKUP_DIR}/${target}"
        if [ -L "$full" ] || [ ! -f "$full" ]; then
            forbid
        fi
        exec cat -- "$full"
        ;;
    *)
        forbid
        ;;
esac
