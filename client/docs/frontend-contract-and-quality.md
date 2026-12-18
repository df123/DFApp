# 前端契约修正与质量检查

## 轻量前端重构（2026-12-18）

- 彻底移除 `Pure Admin Thin`、`Element Plus`、`ECharts`、`Pinia`、`crypto-js`、`qs`、`sass`、`stylelint`、`commitlint`、`husky` 等重型模板与冗余依赖。
- 当前底座：`Vue 3` + `TypeScript` + `Tailwind CSS v4` + `Vue Router` + `Axios` + `Chart.js` + `Lucide Icons` + `@microsoft/signalr` + `dayjs`。
- 布局改为移动端/桌面端自适应的个人应用壳子（`src/layout/AppShell.vue`）：桌面端为窄侧栏 + 顶部横向子路由 Tab，移动端为紧凑顶栏 + 底部 5 格 Tab + 抽屉。
- 生产构建环境无关：接口和 SignalR 全部使用同域相对路径（`/api`、`/hubs`），不包含任何私有域名或 `.env` 密钥；部署环境的非敏感配置通过运行时加载 `/config.json`（参见 `src/utils/config.ts`）注入。
- 质量检查与构建产物通过 GitHub Actions 产出 `DFApp-web.tar.gz` 附带在 Release 中，部署服务器（参见 `docs/scripts/publish-vue.sh`）直接拉取并解压，无需在服务器上安装 Node/pnpm 或编译。

## API 契约修正

- 密码重置类型与后端对齐：`userNameOrEmail`、`token`、`newPassword`、`confirmNewPassword`；令牌验证接口返回 `boolean`。
- 电动车充电记录保持与后端一致的字段，不传递后端不存在的车站、时长、SOC、归属和备注字段。
- 油车配置改用 `/api/app/configuration-info/module/{moduleName}`，不再给分页接口传递不支持的 `moduleName`。
- 油电对比请求类型改为 `startDate`、`endDate`、可选 `vehicleId`、可选 `isBelongToSelf`。
- RSS 源 API 在前端把 `pageIndex/pageSize` 转换为后端要求的 `skipCount/maxResultCount`，并传递 `filter` 与 `sorting`。
- 彩票数据页按组创建红球与蓝球记录，删除时调用期号加组号接口。
- 彩票统计使用包含 `buyAmount` 的 `StatisticsWinDto`。
- RSS 镜像日期范围的空值保持类型稳定。

## 密码重置入口

后端尚未接入邮件或短信发送服务。登录页已隐藏“忘记密码”入口，直达重置路由时显示“请联系管理员”的安全占位页，不再提交无法送达的验证码请求。

## 质量检查

```bash
pnpm typecheck
pnpm lint:check
pnpm build
```
