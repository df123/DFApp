# DFApp Web 前端

基于 **Vue 3 + TypeScript + Tailwind CSS v4** 的轻量级个人应用前端，面向移动端与桌面端自适应。

## 核心依赖

- **框架与路由**：`vue`、`vue-router`
- **样式与图标**：`tailwindcss`（`@tailwindcss/vite`）、`lucide-vue-next`
- **网络与实时通信**：`axios`、`@microsoft/signalr`
- **图表与日期**：`chart.js`、`dayjs`

## 本地开发

在 `client/` 目录运行：

```bash
pnpm install
pnpm dev
```

默认监听端口 `9949`，通过 `vite.config.ts` 将 `/api` 与 `/hubs` 代理到 `.env` 中的 `VITE_API_BASE_URL`（默认 `http://localhost:44369`）。

## 质量检查与构建

```bash
pnpm typecheck
pnpm lint:check
pnpm build
```

## 生产部署

- 生产构建全部使用同域相对路径（`/api`、`/hubs`），不包含任何私有地址或密钥。
- 若需按环境覆盖非敏感标题等配置，可在静态根目录放置 `/config.json`（参考 `public/config.json`）。
- 推送 `master` 分支后，GitHub Actions 会自动构建 `dist/` 并打包为 `DFApp-web.tar.gz` 上传至 Release；服务端运行 `docs/scripts/publish-vue.sh` 即可完成下载解压部署（会保留本地 `config.json`）。
