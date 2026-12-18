#!/bin/bash
set -euo pipefail

# ============================================================
# DFApp 前端发布脚本（免服务器编译版）
# 从 GitHub Release 下载已构建好的 DFApp-web.tar.gz 并解压部署
# 保留服务器本地的 config.json（若存在）不被覆盖
# ============================================================

REPO="df123/DFApp"
ASSET_NAME="DFApp-web.tar.gz"
TARGET_DIR="/var/www/DFAppVue"
TARGET_TAG="${1:-}"
WORK_DIR="$(mktemp -d /tmp/dfapp-web-deploy.XXXXXX)"

BLUE='\033[0;34m'
GREEN='\033[0;32m'
RED='\033[0;31m'
NC='\033[0m'

info() { echo -e "${BLUE}[INFO]${NC} $1"; }
success() { echo -e "${GREEN}[SUCCESS]${NC} $1"; }
error() { echo -e "${RED}[ERROR]${NC} $1" >&2; }

cleanup() {
    rm -rf "$WORK_DIR"
}
trap cleanup EXIT

for cmd in curl tar python3; do
    if ! command -v "$cmd" &>/dev/null; then
        error "缺少必要命令: $cmd"
        exit 1
    fi
done

info "查询 GitHub Release (${REPO})..."
API_URL="https://api.github.com/repos/${REPO}/releases?per_page=15"
RELEASE_JSON="${WORK_DIR}/releases.json"
curl -fsSL -H "Accept: application/vnd.github+json" "$API_URL" -o "$RELEASE_JSON"

PARSED=$(python3 - "$RELEASE_JSON" "$ASSET_NAME" "$TARGET_TAG" <<'PYEOF'
import json, sys

json_path, asset_name, target_tag = sys.argv[1], sys.argv[2], sys.argv[3]
with open(json_path, "r", encoding="utf-8") as f:
    releases = json.load(f)

for rel in releases:
    tag = rel.get("tag_name", "")
    if target_tag and tag != target_tag:
        continue
    for asset in rel.get("assets", []):
        if asset.get("name") == asset_name:
            print(tag)
            print(asset.get("browser_download_url", ""))
            sys.exit(0)

sys.exit(1)
PYEOF
) || {
    error "未找到包含 ${ASSET_NAME} 的 Release（tag=${TARGET_TAG:-latest}）"
    exit 1
}

RESOLVED_TAG=$(echo "$PARSED" | sed -n '1p')
DOWNLOAD_URL=$(echo "$PARSED" | sed -n '2p')

info "准备部署 Release: ${RESOLVED_TAG}"
ARCHIVE_PATH="${WORK_DIR}/${ASSET_NAME}"
EXTRACT_DIR="${WORK_DIR}/dist"
mkdir -p "$EXTRACT_DIR"

info "下载构建产物: ${DOWNLOAD_URL}"
curl -fL "$DOWNLOAD_URL" -o "$ARCHIVE_PATH"

info "解压产物..."
tar -xzf "$ARCHIVE_PATH" -C "$EXTRACT_DIR"
if [ ! -f "${EXTRACT_DIR}/index.html" ]; then
    error "产物校验失败：缺少 index.html"
    exit 1
fi

# 若服务器存在本地自定义运行时配置 config.json，则保留它
BACKUP_CONFIG="${WORK_DIR}/config.json.local"
if [ -f "${TARGET_DIR}/config.json" ]; then
    info "检测到本地 config.json，将保留不被覆盖"
    cp "${TARGET_DIR}/config.json" "$BACKUP_CONFIG"
fi

info "部署到 ${TARGET_DIR}..."
rm -rf "$TARGET_DIR"
mkdir -p "$(dirname "$TARGET_DIR")"
cp -r "$EXTRACT_DIR" "$TARGET_DIR"

if [ -f "$BACKUP_CONFIG" ]; then
    cp "$BACKUP_CONFIG" "${TARGET_DIR}/config.json"
fi

chmod -R a+rX "$TARGET_DIR"

success "前端发布完成！（版本: ${RESOLVED_TAG}）"
