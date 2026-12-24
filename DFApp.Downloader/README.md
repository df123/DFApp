# DFApp.Downloader

媒体文件自动下载子程序，从 DFApp 下载已完成的 Telegram 媒体文件和 Aria2 下载文件到本地 Windows 电脑。

## 快速开始

### 前置条件

- .NET 10.0 SDK
- Node.js 18+ (pnpm)

### 1. 构建前端

```bash
cd DFApp.Downloader/web
pnpm install
pnpm run build
```

构建产物会自动复制到 `src/DFApp.Downloader.App/wwwroot/`（如果已存在则覆盖）。

### 2. 运行

```bash
cd DFApp.Downloader
dotnet run --project src/DFApp.Downloader.App
```

首次启动后打开浏览器访问 `http://localhost:9550`，使用默认账号 `admin / admin` 登录（请尽快在设置页修改密码）。

### 认证说明

- Web 管理界面使用账号密码登录（含本机访问），会话有效期 7 天
- 默认账号 `admin/admin`，首次启动时自动种子；可用环境变量 `DFAPP_DOWNLOADER_ADMIN_PASSWORD` 指定初始密码
- 脚本/程序化调用可通过 `settings.json` 的 `ManagementToken`（或环境变量 `DFAPP_DOWNLOADER_MANAGEMENT_TOKEN`）携带 `X-Management-Token` 请求头访问 API
- 旧版本升级：`downloader.db` 与 `settings.json` 自动兼容，Accounts 表自动创建并种子管理员
- 局域网访问：将 `WebServerBind` 改为 `0.0.0.0`（设置页或 settings.json）

### 3. 发布（Windows 单文件）

```bash
dotnet publish src/DFApp.Downloader.App -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o publish
```

发布后运行 `publish/DFApp.Downloader.App.exe`。

Linux 使用框架依赖发布时，请指定 `linux-x64` 运行时标识。项目会将运行时所需的 `Microsoft.AspNetCore.WebUtilities.dll` 一并发布，以兼容缺少该程序集的系统 ASP.NET Core 运行时包。

## 项目结构

```
DFApp.Downloader/
├── DFApp.Downloader.slnx              # 解决方案
├── src/
│   ├── DFApp.Downloader.Core/         # 核心库
│   │   ├── Configuration/             # 配置模型
│   │   ├── Data/                      # SQLite 数据库
│   │   ├── Engine/                    # 下载引擎
│   │   ├── Entities/                  # 实体
│   │   ├── Models/                    # DTO
│   │   └── SignalR/                   # SignalR 客户端
│   └── DFApp.Downloader.App/          # 主应用
│       ├── Controllers/               # REST API
│       ├── Program.cs                 # 入口
│       └── wwwroot/                   # 前端静态文件（构建生成）
└── web/                               # 前端源码（Vue 3）
    ├── src/views/                     # 页面
    ├── src/api/                       # API 封装
    └── src/router/                    # 路由
```

## 开发

### 前端开发

```bash
cd DFApp.Downloader/web
pnpm run dev    # 开发服务器 http://localhost:9551
```

Vite 会将 `/api` 请求代理到 `http://localhost:9550`。

### 后端开发

```bash
cd DFApp.Downloader
dotnet run --project src/DFApp.Downloader.App
```

## API 端点

| 方法 | 路由 | 说明 |
|------|------|------|
| POST | `/api/auth/login` | 登录（成功设置会话 Cookie） |
| POST | `/api/auth/logout` | 注销 |
| GET | `/api/auth/session` | 会话探测（200/401） |
| POST | `/api/auth/change-password` | 修改登录密码 |
| GET | `/api/downloads` | 下载列表（分页，需登录） |
| GET | `/api/downloads/{id}` | 下载详情 |
| GET | `/api/downloads/active` | 活跃下载 |
| GET | `/api/downloads/queue` | 等待队列 |
| POST | `/api/downloads/{id}/pause` | 暂停 |
| POST | `/api/downloads/{id}/resume` | 恢复 |
| DELETE | `/api/downloads/{id}` | 取消/删除 |
| DELETE | `/api/downloads/failed` | 批量删除失败任务及本地临时文件 |
| GET | `/api/settings` | 获取设置 |
| PUT | `/api/settings` | 更新设置 |
| GET | `/api/status` | 全局状态 |
| GET | `/api/speed-history?range=24h` | 速度记录（range: 1h/6h/24h/7d/30d，按时间桶聚合） |
| GET | `/api/connection` | 连接状态（含 lastError 失败原因） |
| POST | `/api/connection/reconnect` | 重新连接（返回 isConnected + lastError） |
| POST | `/api/downloads/sync-missed` | 补漏同步：拉取服务器已完成但本地缺失的媒体 |
| GET | `/api/routes` | 获取直连源站与 CDN 双路线路状态及开关 |
| POST | `/api/routes/{host}/switch` | 手动切换指定域名下载线路（`Direct` / `Cdn`） |
| GET | `/api/logs` | 日志文件列表（按修改时间倒序） |
| GET | `/api/logs/{fileName}?lines=800&order=tail` | 读取日志内容（lines 上限 5000，order: tail/head） |

## 2026-12-22 更新：双路择优切换与移动端重设计

- **双路择优与故障切换（方案 2）**：新增 `DownloadRouteSelector` 与 `SocketsHttpHandler.ConnectCallback`；在 `settings.json` 中配置 `PreferIPv4`、`EnableRouteFailover`、`DirectHostOverrides`（域名 → 直连源站 IPv4），保留 TLS SNI 完成原生 HTTPS 校验与路由器 SNI 分流。默认优先直连 IPv4，下载失败或卡死（看门狗超时 6 分钟）时仅在任务所用路线仍为当前活跃路线且过 60 秒防抖窗口后切换至 CDN 线路，15 分钟冷却后自动探测恢复。
- **并发与重启保护**：`DownloadEngine` 防重入并精确清理登记、`ActiveDownloadCount` 按实际占用信号量槽位计数；看门狗重启等待旧任务彻底退出释放槽位与临时文件句柄后再重新入队，取消宽限期 1 分钟，普通取消清理速度采样避免幽灵速度。
- **移动端适配与界面重构**：重写 `web/` 全站为现代浅色卡片风格 + 移动端毛玻璃顶栏与底部 5 格 TabBar，适配 iPhone 17 标准版（安全区与防聚焦放大）与 Redmi K70 标准版（2 列 KPI / 2 列瀑布流 / 卡片化任务列表 / 内置 HTML5 视频播放器），并在仪表盘与设置页内置线路监控与配置入口。

## 2026-12-23 修复：网络超时误判取消与僵尸任务自愈

- **超时与取消严格区分**：`DownloadEngine` 的 `SubmitDownloadAsync`、`ExecuteDownloadAsync`（含 `DownloadFileCompleted` 的 `e.Cancelled` 回调）仅在外部 `cancellationToken` 真正取消时判定为 `Canceled`；其余因网络/HTTP 超时或下载库内部取消触发的 `OperationCanceledException` / `e.Cancelled` 统一按 `Failed` 处理，上报 `DownloadRouteSelector.ReportRouteIssue` 触发线路评估切换与自动重试。
- **下载库超时调优**：在 `Downloader` 5.10.2 配置中放宽 `BlockTimeout` 至 `30000` ms（默认 5000 ms）、`HttpClientTimeout` 至 `1800000` ms（30 分钟，默认 100 秒）、`MaxTryAgainOnFailure` 至 `5`，减少慢速大视频误超时，真正卡死仍由 6 分钟无进度看门狗接管。
- **看门狗孤儿自愈与退避重试**：`DownloadEngine` 暴露 `IsItemActive(itemId)`；`DownloadManager.StallWatchdogAsync` 若发现数据库状态为 `Downloading` 但引擎已无活跃登记且超过 30 秒宽限期，则自动清理临时文件并重新入队；`MaxDownloadRetries` 提升至 `6` 并改为线性退避延迟入队（15s / 30s / 45s / 60s / 60s / 60s）。
- **直连 Socket DSCP 旁路（`DirectSocketDscp`）**：新增可空配置 `DirectSocketDscp`（0–63，`null` 或 `0` 表示不标记），在 `Direct` 线路的下载与 TCP 探测 Socket 上通过 `IP_TOS` 写入 DSCP 值（`dscp << 2`）。`k20` 上配置为 `48`（`CS6`），以命中 WR30U 路由器既有 `nftables` TPROXY 旁路规则，避免 Xray `routeOnly: false` 将直连 IP 嗅探改写回 Cloudflare，确保 `Direct` 与 `Cdn` 真正走两条独立线路。

## 2026-12-24 更新：晚高峰静默时段、双线并行与缓冲/分片调优

- **晚高峰静默时段（仅入队不下载）**：新增 `EnableQuietHours`、`QuietHoursStart`、`QuietHoursEnd`（本机时区 `HH:mm`，支持跨午夜）。`k20` 设为 `18:00-23:59`：静默期内照常接收 SignalR 通知与补漏同步写入 `Pending`；进入静默期时自动暂停活跃下载并重置回 `Pending`（不扣重试次数、不触发线路冷却）；静默结束自动恢复消费队列；仪表盘 Hero 区同步展示静默提示徽章。
- **双线并行下载（`EnableDualRouteParallel`）**：配置了 `DirectHostOverrides` 的域名，2 个并发下载文件分别分配给 `Direct`（源站 IPv4）与 `Cdn`（Cloudflare IPv4），**两路均打 `DSCP CS6` 绕过路由器 Xray 直出 WAN（均不经 `ia` 代理）**；单路卡死或连续失败 2 次即进入 15 分钟冷却，期间并发槽自动交给健康路线。
- **缓冲与分片调优**：`DownloadConfiguration.BufferBlockSize` 由默认 `1024`（1 KB）提升至 `65536`（64 KB）；`k20` 将 `MaxSegmentsPerFile` 调至 `4` 以降低超长单连接被 QoS 劣化的概率。

## 2026-12-24 重大升级：移除第三方 Downloader 包，切换原生动态分片引擎

- **背景**：实测发现联通出口按 TCP 五元组（源端口）做 ECMP 哈希分流，同一秒直连 `cc` 不同端口速度相差数千倍（`1.8 KB/s` vs `13 MB/s`）。第三方 `Downloader` 5.10.2 采用静态等分分片且无慢连接淘汰机制，一旦某一片抽中拥塞端口就会把整个文件拖死数小时（例如 `658 MB` 视频卡至 `4.5 KB/s`）。
- **改动**：移除 `Downloader` NuGet 包，重写 `DownloadEngine.cs` 为 .NET 原生 `SocketsHttpHandler` + `RandomAccess.WriteAsync` 引擎：
  - `4 MB`（受 `SegmentSize` 控制，钳位 `1–16 MB`）动态小分片队列 + 多 Worker 工作窃取；
  - 每 Worker 独立 `HttpClient`（`MaxConnectionsPerServer=1`，HTTP/1.1 Keep-Alive），持续复用已命中的高速 TCP 源端口；
  - **慢端口主动淘汰重摇**：已观测到高速 Worker 时，速率低于 `150 KB/s` 满 `6s`（收尾阶段 `3.5s`）即刻断连换新源端口，并将剩余字节放回队列由高速 Worker 接走；全网低速时自动放宽阈值避免死循环；
  - 使用 `ArrayPool<byte>` 64 KB 池化缓冲与临时文件原子 `File.Move` 落盘，保留完整并发控制、静默时段、看门狗重启与 `DSCP CS6` 旁路。
- **实测效果（`k20` 11:28）**：同一时段总速由 `4.5 KB/s` 飙升至 **`31.57 MB/s`**；`160.5 MB` 耗时 `18.7s`（均速 `8.59 MB/s`，重摇 6 次），`658.6 MB` 耗时 `35.1s`（均速 `18.75 MB/s`，重摇 1 次），完整性校验与远程清理全部正常。

## 运行时文件

程序运行时会在同目录生成以下文件：

- `settings.json` — 配置文件
- `downloader.db` — SQLite 数据库
- `logs/` — 日志目录

## 工作流程

1. DFApp 后端下载 Telegram/Aria2 文件完成
2. 通过 SignalR 推送通知到 Downloader
3. Downloader 通过 Apache HTTP 下载文件到本地
4. 支持多线程分片下载、断点续传

## 端口

- Downloader Web 管理：`9550`（可配置）
- 前端开发服务器：`9551`
- DFApp 后端：`44369`
