# 下载引擎：基于 Downloader 库的分片下载

> 适用模块：`DFApp.Downloader.Core/Engine/DownloadEngine.cs` + `DownloadManager.cs`
> 创建日期：2026-08-13（2026-08-13 改用成熟下载库）

## 一、实现

下载引擎**不再自行实现分片/Range 逻辑**，改用 NuGet 库 [`Downloader`](https://www.nuget.org/packages/Downloader)（bezzad）：
- 多分片并行下载，分片直接写入最终文件（无临时文件）；
- 自动探测服务器是否支持 Range，不支持时自动回退单连接；
- 自带断点续传、分片级失败重试（`MaxTryAgainOnFailure`）；
- 通过 `DownloadProgressChanged` 事件提供**已下载字节**与**瞬时速度**。

包引用在 `DFApp.Downloader.Core.csproj`：`<PackageReference Include="Downloader" Version="5.9.5" />`。

## 二、配置映射（`DownloadEngine.BuildConfiguration`）

| 库配置 | 取值 | 说明 |
|--------|------|------|
| `ChunkCount` | `MaxSegmentsPerFile` | 文件切分片数 |
| `ParallelDownload` / `ParallelCount` | `true` / `MaxSegmentsPerFile` | 分片并行下载 |
| `MaxTryAgainOnFailure` | `3` | 分片失败自动重试 |
| `CustomHttpMessageHandlerFactory` | `SocketsHttpHandler { UseProxy = false }` | **禁用系统代理**，绕过本地 `http(s)_proxy=127.0.0.1:10079`，与原注入 HttpClient 的 `UseProxy=false` 一致 |
| `RequestConfiguration.Authorization` | `Basic(ApacheUsername:ApachePassword)` | Apache Basic Auth（非空时设置） |

> 历史教训：旧实现用 `MaxSegmentsPerFile` 封顶分片数后**未重算每片大小**，导致大文件只下载前 `MaxSegmentsPerFile × SegmentSize` 字节（默认恰好 16MB）即被标记完成。改用库后此问题彻底消除。

## 三、设置项

| 配置项（settings.json） | 现用途 |
|------------------------|--------|
| `MaxSegmentsPerFile` | 映射到库 `ChunkCount` / `ParallelCount` |
| `MaxConcurrentDownloads` | 文件级并发（`DownloadEngine` 的 `SemaphoreSlim`），与库的分片并行正交 |
| `SegmentSize` | **已废弃**（库按 `ChunkCount` 均分，不再使用）；字段保留以免破坏旧配置 |

## 四、进度与速度来源

- **进度**：库 `DownloadProgressChanged.ReceivedBytesSize` → `OnProgress` → `DownloadManager.OnProgressReceived` **节流（每项 ≤1s）写回 DB `DownloadedBytes`**，界面进度条据此实时更新。
- **速度**：库 `DownloadProgressChanged.BytesPerSecondSpeed` → 直接存入内存 `_activeSpeeds`，`GetStatus` 求和得总速度，单条速度由 `GetItemSpeed` 返回。
- **完成结果**：库以 `DownloadFileCompleted` 事件交付成败，引擎用 `TaskCompletionSource` 桥接到 `await`，映射为 `OnDownloadCompleted` / `OnDownloadFailed`。

## 五、完成完整性校验（兜底）

`DownloadManager.OnDownloadCompleted` 在标记 `Completed` 前，校验本地文件实际大小 == `FileSize`；不匹配则按**下载失败**处理（删除本地错误文件后进入失败自动重试流程，见下节），**不**回写"已取回"、**不**删远程文件，避免任何原因的下载不完整被误判为完成。

## 六、失败自动重试（2026-08-14 新增）

**背景**：下载失败（网络抖动、服务器 5xx、下载不完整等）原先直接标记 `Failed`，需要用户手动点"恢复"才能重试。

**机制**（`DownloadManager`）：
- `DownloadItem.RetryCount` 记录已自动重试次数（新库默认为 0；旧库启动时 `EnsureTablesCreated` 自动补列）；
- 每次下载失败（`OnDownloadFailed`，含完整性校验失败）时：`RetryCount < 3` → 重置为 `Pending` 并重新入队自动重试（保留 `.download` 临时文件，断点续传）；完整性校验失败会先删除本地错误文件再重下；
- `RetryCount ≥ 3` 时标记 `Failed`，需用户在界面手动点"重试"处理；
- 手动"恢复/重试"（`ResumeDownload`）会重置 `RetryCount = 0`，重新获得完整重试额度；
- 引擎在清理活动下载登记、释放并发槽位**之后**才触发失败回调，避免失败回调立即重新入队时与活动下载表产生竞态（重试任务覆盖/被误删同一条目）；
- 与库内分片级重试（`MaxTryAgainOnFailure = 3`）正交：库内重试是单次任务内的请求级重试，本机制是任务级重新入队。

## 七、卡死看门狗（2026-08-13 新增）

**背景**：多分片并行下载时，个别分片连接可能被服务器/Cloudflare 静默掐断——连接看似存在但不再有数据流，下载库的超时机制（`BlockTimeout` 等）覆盖不到此场景，导致任务**永远卡在 Downloading**（实测卡死 8 小时+），既不完成也不失败。

**机制**（`DownloadManager.StallWatchdogAsync`，随管理器启动，每 60s 检查一次）：
- 每个下载项维护"最近一次进度事件时间"（`_lastProgressAt`，每次进度事件都更新，不节流）；
- 若某 Downloading 任务超过 **5 分钟**无任何进度事件 → 判定卡死 → 自动：`PauseDownload`（取消当前下载）→ 删除 `.download` 临时文件 → 重置 `Status=Pending / DownloadedBytes=0` → 重新入队。
- 全程记录 WARN 日志"下载疑似卡死…自动重启"。

**效果**：分片连接挂起后最多 ~6 分钟即被自动重启（5 分钟阈值 + 1 分钟检查间隔），不再无限挂起。

## 八、SignalR Token 过期与自动重连（2026-08-14 新增）

**背景**：后端 JWT 有效期 60 分钟（`Jwt:ExpirationMinutes`），且 `ValidateLifetime=true` + `ClockSkew=0`——token 一过期，任何新的 SignalR 握手都会 401 拒绝。此前 `DownloadNotificationClient` 只在启动时登录一次，`AccessTokenProvider` 永远返回旧 token；内置 `WithAutomaticReconnect` 仅 5 次重试，耗尽后进入 `Closed` 永久掉线——下载器运行超过 60 分钟后一旦断线就无法恢复，远程新下载不再自动拉取。

**机制**（`DownloadNotificationClient`）：
- `LoginAsync` 保存 `settings`/`httpClient` 引用，供后续重新登录使用；
- `Reconnecting` 事件：连接断开后先调用 `RefreshTokenSafelyAsync()`（重新登录刷新 `_jwtToken`），SignalR 内置自动重连的每次握手都会重新调用 `AccessTokenProvider`，从而带着新 token 重试；
- `Closed` 事件：内置 5 次重试耗尽后接管，启动 `ReconnectLoopAsync()` 手动无限重连——每次重连前同样先刷新 token，成功后 `JoinDownloadGroup` 重新入组；指数退避 5s 起、上限 60s；`_reconnectRunning`（`Interlocked`）防止并发重连循环；
- `StopAsync`/`DisposeAsync` 置 `_isStopping` 并取消 `_stopCts`，正常停止时不会触发重连循环。

**初次连接失败重试（2026-10-23 新增，`DownloadManager`）**：上述重连只覆盖"先连上、后断开"的情形；若启动时就连不上（如开机自启时 Wi-Fi 尚未就绪、后端宕机），旧版 `TryConnectAsync` 只记一条 Warning 就永久放弃，SignalR 的 `Closed` 事件永远不会触发。现在 `TryConnectAsync` 失败后由 `ConnectRetryLoopAsync` 后台重试：指数退避 10s 起、封顶约 80s（`delay += delay`，40s<60s 时直接翻到 80s，不再增长），连上即退出、之后的断线交回上面的 SignalR 重连；`_connectGate`（SemaphoreSlim）串行化初次连接/手动重连/后台重试，`when (ct.IsCancellationRequested)` 异常过滤器区分服务停止与 HttpClient 超时（超时抛的 `TaskCanceledException` 是 `OperationCanceledException` 子类，不能据此退出循环）。

**验证**：进程 SIGSTOP 45 秒强制服务端断开连接后恢复，日志依次出现 `SignalR 连接断开，正在刷新 Token 并重连` → `登录 DFApp 成功` → `SignalR 重新连接成功`，断线自动恢复正常。

## 九、下载统计（2026-08-14 新增）

**功能**：仪表盘页展示累计下载大小、视频数、文件数，随状态接口每 3 秒刷新（2026-08-16 从下载队列页迁移至仪表盘）。

**实现**：
- `DownloaderStatus` record 新增 `TotalDownloadedBytes`（已完成任务 `FileSize` 总和）与 `VideoCount`（已完成且 `MimeType` 以 `video` 开头，不区分大小写）；
- `DownloadManager.GetStatus` 一次性查询已完成任务的 `FileSize`/`MimeType` 聚合得出；
- 前端 `GlobalStatus` 接口 + `Dashboard.vue` 统计卡片行（累计下载/视频/文件，`el-card` + `formatBytes`）展示，数据直接取自已有的 `getStatus` 轮询；下载队列页不再单独拉取状态接口。

## 十、API 时间字段 UTC 标记（2026-08-16 修复）

**问题**：下载队列/媒体库页面的时间显示比真实本地时间早 8 小时。

**根因链**：
1. 实体以 `DateTime.UtcNow` 正确存 UTC；
2. SQLite 无时区概念，SqlSugar 读回的 `DateTime.Kind` 为 `Unspecified`（丢失 UTC 标记）；
3. System.Text.Json 序列化 `Unspecified` 时不输出 `Z` 后缀；
4. 前端 `new Date('...T06:41:45')` 对无时区字符串按浏览器本地时区解析，把 UTC 数值当成本地时间。

**修复**：`DownloadsController` 新增 `MarkUtc()` 帮助方法，列表/详情/活跃/队列四个端点返回实体前调用 `DateTime.SpecifyKind(..., DateTimeKind.Utc)` 补标记；gallery 端点的 `CompletedAt` 同样处理。序列化后带 `Z` 后缀，前端 `toLocaleString('zh-CN')` 自动换算为浏览器本地时间。`CompletedAt` 为 `MinValue`（未完成）时跳过，避免前端解析出 Invalid Date。

**注意**：新增返回 `DownloadItem` 的端点时必须调用 `MarkUtc()`，否则该端点时间又会偏差 8 小时。日志接口（`LogsController`）返回的是本地时间字符串，不受影响。

## 十一、下载列表排序优先级（2026-08-16 调整）

`GET /api/downloads` 列表排序：**下载中 > 等待中 > 失败 > 已暂停 > 已完成**，组内按 `UpdatedAt` 倒序（正在下载的任务会被回调刷新 `UpdatedAt` 浮到组内顶部）。SQL 为 `CASE WHEN Status=... THEN 0/1/2/3/4`，前端按返回顺序直接展示。
