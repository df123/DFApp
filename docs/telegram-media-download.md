# Telegram 媒体下载与空间回收

> 适用模块：`src/DFApp.Web/Background/ListenTelegramService.cs`
> 创建日期：2026-08-13

## 一、下载主循环

`DownloadMediaAsync` 从内部队列取出媒体任务逐个下载（图片走 `Photo`，视频/文件走 `Document`）。每个任务下载前依次检查：

1. **磁盘空间**（`IsSpaceUpperLimitAsync`）：`(盘可用MB - 文件MB) < 配置 AvailableFreeSpace` 时判定空间不足。
2. **日流量限制**（`CheckBandwidthLimitAsync`）：今日已下载总量超 `Bandwidth` 配置则等待到次日。

## 二、空间不足时的处理（`IsLoopDownload` 配置）

| `IsLoopDownload` | 空间不足时行为 |
|------------------|---------------|
| `false` | 直接删除**当前**这条媒体的 DB 记录并跳过（不下载） |
| `true`  | 调用 `DeleteOldestMediaUntilSpaceAvailableAsync`，**删除最旧的已下载文件**腾出空间后再下载当前 |

`DeleteOldestMediaUntilSpaceAvailableAsync` 在循环中反复判断空间，每次删除一个最旧的 `IsDownloadCompleted && !IsExternalLinkGenerated` 媒体（删物理文件 + 置 `IsExternalLinkGenerated=true`），直到空间足够或无可删项。

## 三、下载器取回保护（2026-08-14 新增）

**背景**：空间清理按 `CreationTime` 最旧优先删除，而下载器（DFApp.Downloader）也是按通知/队列顺序取回——清理命中的往往正是下载器**正在下载**的那个文件，导致下载中途源文件消失、任务失败（且清理后媒体被标记为已取回，补漏同步不会再下发，内容永久丢失）。

**机制**（新增 `Services/Media/MediaRetrievalTracker.cs`，内存态、单例）：
- **标记保护**：媒体下载完成推送下载器通知时（`NotifyDownloaderAsync`）与补漏同步下发时（`GetDownloadCompletedAsync`）调用 `MarkPending`，进入取回保护期。
- **解除保护（提前清除）**：下载器确认取回回写 `mark-external-link-generated` 时立即调用 `ClearPending`——正常流程下保护只持续"通知→下载完成"的几分钟，**不等到超时**。
- **保护时长**：默认 **2 小时**，可配置 `RetrievalProtectionHours`（小时，sql/20-add-retrieval-protection-config.sql）。超时仍未确认取回（如下载器失联）则自动失效，防止磁盘永远无法回收。
- **清理跳过**：`DeleteOldestMediaUntilSpaceAvailableAsync` 只删除**非保护期**的媒体；全部处于保护期时跳过本轮清理（记 WARN 日志）。
- **重启重建**：`ListenTelegramService` 启动时为存量 `IsDownloadCompleted && !IsExternalLinkGenerated` 媒体统一重建保护，避免后端重启后清理误删。
- **兜底**：清理后磁盘空间仍不足时（可删项均处于保护期）跳过本次 Telegram 下载，避免写盘失败。

> 保护期内文件不参与空间回收，空间不足时优先阻塞新的 Telegram 下载，保证下载器在途任务不被破坏。

## 四、一键清理已取回媒体文件（2026-08-14 新增）

**背景**：下载器确认取回（`IsExternalLinkGenerated=true`）后应删除远程文件，但删除失败（网络中断、HTTP 错误）时文件会残留在服务器上，占用磁盘且界面上无法区分。

**功能**：媒体管理页面新增"清理已取回文件"按钮，调用 `POST /api/app/media-info/cleanup-retrieved-files`（`MediaInfoService.CleanupRetrievedFilesAsync`）：
- 扫描所有 `IsExternalLinkGenerated=true` 的媒体；
- 跳过仍被**有效（未移除）外链**引用的媒体（删除会破坏外链内容）；
- 其余媒体若物理文件仍存在则删除，返回统计：`Deleted`（删除数）、`Skipped`（被外链引用跳过数）、`NoFile`（路径为空或文件已不存在，无需处理）。

> 仅删除物理文件，不删 DB 记录、不改任何字段——与下载器取回后的单文件删除（`DELETE /file`）行为一致，可重复执行。

## 五、2026-08-13 变更：移除"时间密度算法"

**原行为**：`IsLoopDownload=true` 时曾用 `GetHighDensityMediaToDelete`（时间密度算法）选择删除目标——优先删同一时间窗口（默认 2 分钟，配置 `TimeDensityWindowMinutes`）内聚集的旧文件。

**现行为**：已删除该方法及其配置读取，统一改为**删除最旧的文件**（按 `CreationTime` 升序）。

> 注：磁盘空间不足时仍会删除媒体（仅选择方式由"密度优先"改为"最旧优先"）。下载器在途/未取回媒体由取回保护机制（见第三节）排除在清理范围之外。

## 六、2026-08-14 变更：聊天消息（Message）随下载通知下发

**背景**：下载器媒体库页面需要展示每条媒体的聊天消息文本，此前 `MediaDownloadNotificationDto` 只下发 `ChatTitle` 不含 `Message`。

**变更**：
- `MediaDownloadNotificationDto` 新增 `Message` 字段（对应 `MediaInfo.Message`）；
- `MediaInfoService.GetDownloadCompletedAsync` 映射时填充 `Message = e.Message`；
- 下载器 `DownloadItem`/`MediaDownloadNotification` 同步新增 `Message`，旧记录由下载器按 mediaId 从 `media-info/paged` 回填（详见 `docs/downloader/media-gallery.md`）。

## 七、2026-08-14 变更：移除 DownloaderEnabled 开关

**背景**：`DownloaderEnabled` 配置（SQL 种子默认 `false`）控制是否向 Downloader 子程序推送下载完成通知。实际部署后从未置为 `true`，导致通知一直静默不推送——下载器只能靠手动/启动补漏同步拉取新任务，表现为"远程有新媒体但本地不自动下载"。

**变更**：
- 删除 `ListenTelegramService.NotifyDownloaderAsync` 与 `Aria2Manager.NotifyDownloaderAsync` 中的 `DownloaderEnabled` 检查，**改为无条件推送**——下载器是本项目配套组件，通知推送为必需功能，无需开关（避免"忘配置 → 静默不推送"的坑）；
- 保留 `ReturnDownloadUrlPrefix`/`ReplaceUrlPrefix`（Telegram）与 `Aria2ApachePathPrefix`（Aria2）的前缀配置检查，并改为 WARN 日志（不再静默）；
- `sql/19-add-downloader-config.sql` 移除该配置种子；新增 `sql/21-remove-downloader-enabled-config.sql` 供远程清理存量配置。

## 八、2026-08-25 变更：Telegram 登录接口权限收紧

- `/api/app/tg-login/status`、`/config`、`/chats` 均要求 `DFApp.TelegramManagement` 权限。
- 新增 `sql/25-add-telegram-management-permission.sql`，为 `admin` 角色授予该权限。

## 九、2026-12-22 新增：ia 媒体低水位溢出中转（策略 A）

- **背景**：充分利用 `ia` 剩余磁盘作为 `cc` 的第二层临时下载缓冲池，同时保持 `k20` 下载器零代码改动、`ia` 零常驻应用进程。
- **配置**（`appsettings.json` 的 `MediaSpool` 节，默认 `Enabled: false`）：
  - `TriggerFreeSpaceMB`: 默认 `5120`（`cc` 可用空间低于 5 GB 时触发新下载完成文件向 `ia` 转存）。
  - `DownloadUrlPrefix`: `https://downia.bdbfbp.top/telegram/`。
  - 通过受限 SSH 强制命令 `docs/scripts/media-spool/ia-dfapp-media-spool.sh`（配额 10 GB、根分区保底 3 GB）及每小时 GC `ia-dfapp-media-gc.sh` 读写 `/var/lib/dfapp-media`。
- **路径约定**：迁至 `ia` 的记录 `SavePath` 标记为 `ia://<相对路径>`（不改 DB 表结构）。
- **核心行为**：
  - `ListenTelegramService`：新媒体下载完成且 `cc` 可用空间 `< TriggerFreeSpaceMB` 时，在推送 `DownloadCompleted` 之前先转存 `ia`、更新 `SavePath` 并删本地，避免下载器竞态 404；空间极端不足清理旧文件时也优先溢流未保护的本地旧文件至 `ia`，失败才回退删除。
  - `MediaInfoService` / `ExternalLinkService` / `MediaInfoController`：自动按 `ia://` 拼接 `downia` 下载链接（`/download` 直接 `Redirect`），并在 `DELETE /file`、`cleanup-retrieved-files`、外链移除时同步删除 `ia` 上对应文件。

## 十、2026-12-22 修复：共享媒体库归属校验与相对路径围栏

- **背景**：`dfapp-download` 非管理员账号在拉取、回写标记和删除后台自动采集（`CreatorId=NULL`）的媒体时被 `MediaInfoService` 对象级归属校验拦截（HTTP 400），且 `MediaPathGuard` 将 `SaveDrive="/"` 与相对路径 `../Telegram/...` 误拼成 `/Telegram/...`。
- **修复**：
  - `MediaInfoService` 标注 `[OwnerCheckDisabledForSharedData]` 并将 `RequireOwnerCheck => false`，权限隔离继续由 Controller 层 `DFApp.Medias.*` 保证；`ExternalLinkService` 读取 `MediaInfo` 时同步去掉 `FilterOwnedListAsync`。
  - `MediaPathGuard` 新增 `BuildAllowedRoots(...)` 与多根目录 `ResolveContainedPath(...)`：优先使用 `SavePhotoPathPrefix`、`SaveVideoPathPrefix`、`ReplaceUrlPrefix`（含照片目录非根父级）作为白名单，仅在前缀均为空时回退 `SaveDrive`；解析相对路径时先按工作目录解析并校验是否落在白名单内，再尝试相对各根目录补全。

## 十一、2026-12-23 修复：下载器超时误判取消与僵尸任务自愈

- **现象**：`k20` 端 `DFApp.Downloader` 虽已完成并清理 46 个媒体，但另有 49 个大视频停在 `Downloading` 且 `0 KB/s`、`pending=0`，`cc` 积压 12 GB，且日志无失败/切线/看门狗重启记录。
- **根因**：`DownloadEngine` 的 `catch (OperationCanceledException)` 及 `e.Cancelled` 回调未校验外部取消令牌，将网络/HTTP 超时误判为正常取消；取消回调清除了 `_lastProgressAt` 而 DB 状态仍为 `Downloading`，导致 `StallWatchdogAsync` 跳过这些僵尸记录。
- **修复**：详见 `DFApp.Downloader/README.md`（区分主动取消与超时失败并上报路线故障；调优 `BlockTimeout=30s`、`HttpClientTimeout=30m`、`MaxTryAgainOnFailure=5`；看门狗新增孤儿 `Downloading` 自愈；失败重试改为 `MaxDownloadRetries=6` + 线性退避入队）。

## 十二、2026-12-23 修复：直连 Socket 标记 DSCP CS6 绕过路由器嗅探回落 CDN

- **现象**：`k20` 标记为 `Direct` 的下载连接实测 TCP RTT 仅 `2–5 ms`，`cc` 端无家用宽带直连 IP、全部来自 Cloudflare 边缘 IP。
- **根因**：WR30U 路由器 Xray 入站 `sniffing` 启用了 `destOverride` 且 `routeOnly: false`，嗅探 TLS SNI（`downcc.bdbfbp.top`）后将目标地址从直连 IP 改写回域名，命中 `dfapp-download-direct` 后重新解析到 Cloudflare，导致 `Direct` 与 `Cdn` 两条路线实际都走 CF。
- **修复**：在 `DownloaderSettings` 新增 `DirectSocketDscp`（0–63，默认不标记）；`DownloadRouteSelector.ApplyDirectSocketOptions` 在 `Direct` 下载与 TCP 探测 Socket 上设置 `IP_TOS = dscp << 2`。`k20` 端配置 `"DirectSocketDscp": 48`（`CS6`）以命中路由器既有 `nftables` 旁路规则；部署后实测 `k20` RTT 恢复为 `~195–202 ms`、`cc` 端全部下载流均直连来自 `220.198.98.140`。

## 十三、2026-12-23 修复：打通 Aria2 下载完成自动推送至 Downloader（保留做种）

- **背景**：此前 `cc` 线上 `aria2ws` 误配为 `ws://127.0.01:6800/jsonrpc` 且缺少 `Aria2ApachePathPrefix`，同时 `Aria2Manager.NotifyDownloaderAsync` 仅取首个文件的纯文件名、误用 `taskDto.TotalLength` 且无防重与 MIME 推断。
- **修复**：
  - **SQL 修正脚本**：新增 `sql/33-fix-aria2ws-localhost.sql`，幂等修正 `aria2ws` 中 `127.0.01` → `127.0.0.1`。
  - **配置复用**：`Aria2Manager.NotifyDownloaderAsync` 优先读取 `Aria2BtDownloadUrlPrefix`（缺失时回退 `Aria2ApachePathPrefix`），并读取 `replaceString` 作为 Apache 暴露目录剥离前缀。
  - **多文件逐个推送与安全编码**：跳过未选中（`Selected != true`）、空文件（`Length <= 0`）、`[METADATA]` 及 `.torrent` 元数据文件；保留子目录并逐段 `Uri.EscapeDataString` 编码（拒绝越出前缀或含 `..` 的路径）；`FileSize` 使用单文件 `Length`、`SourceId` 使用 `FilesItem.Id`、`MimeType` 按扩展名推断。
  - **防做种重复推送与保留做种**：在插入 `TellStatusResult` 前按 `GID` 判重，避免 BT 任务先触发 `OnBtDownloadComplete` 后、做种结束再次触发 `OnDownloadComplete` 时重复推送；下载器仅对 `SourceType == "Telegram"` 删除远程文件，`Aria2` 任务拉回后保留 `cc` 端文件继续做种。

## 十四、2026-12-24 更新：下载器晚高峰静默时段与双线并行下载

- **晚高峰静默时段**：新增 `EnableQuietHours` / `QuietHoursStart` / `QuietHoursEnd`（`k20` 配置 `18:00-23:59`），静默期内仅接收通知排队为 `Pending`、暂停活跃任务且不计失败/重试，结束自动恢复。
- **双线并行与调优**：新增 `EnableDualRouteParallel`，对 `downcc.bdbfbp.top` 的 2 个并发任务分别分配 `Direct`（源站 IPv4）与 `Cdn`（Cloudflare IPv4），两路均打 `DSCP CS6` 绕过路由器 Xray 直出 WAN；单路卡死或连续失败 2 次自动冷却 15 分钟。同时将 `BufferBlockSize` 提升至 `65536`（64 KB），`k20` `MaxSegmentsPerFile` 调至 `4`。详见 `DFApp.Downloader/README.md`。
- **移除第三方 Downloader 库切换原生动态分片引擎**：因 `Downloader` 5.10.2 静态分片受联通 ECMP 慢端口拖累严重（实测 `4.5 KB/s` vs 裸 4 流 `23 MB/s`），已移除该依赖并重写为原生 `SocketsHttpHandler` + `RandomAccess.WriteAsync`（`4 MB` 动态小分片 + Keep-Alive 复用 + 慢端口主动淘汰重摇）。`k20` 上线实测总速达 **`31.57 MB/s`**，`658.6 MB` 视频 `35.1s` 下完（均速 `18.75 MB/s`）；`k20` 默认关闭 `EnableDualRouteParallel` 让 `Direct` 全力跑满（`Cdn` 保留自动故障切换）。
