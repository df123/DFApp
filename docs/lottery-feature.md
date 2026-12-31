# 彩票开奖数据功能文档

## 目录
- [功能概述](#功能概述)
- [技术架构](#技术架构)
- [数据库设计](#数据库设计)
- [文件结构](#文件结构)
- [核心流程](#核心流程)
- [2026-08 断档修复](#2026-08-断档修复)
- [单元测试（TDD）](#单元测试tdd)
- [配置说明](#配置说明)
- [故障排查](#故障排查)

---

## 功能概述

自动从中福彩官网（www.cwl.gov.cn）抓取双色球、快乐8 开奖数据，入库并提供查询、统计、走势等服务。

### 核心功能
1. **历史数据初始化** - 首次运行从起始期号全量拉取（双色球 2013 起、快乐8 2020 起）
2. **每日增量补数** - Quartz 定时任务（每天 23:00）从库内最新期号续抓到当天
3. **奖级信息** - 每期开奖同步保存奖级（一等/二等奖注数与金额）

> 注：原有的手动抓取与数据获取测试页面/接口（`LotteryDataFetch*`）已于 2026-12 下线，统一由每晚 23:00 定时任务自动维护。

## 技术架构

- **ORM**: SqlSugar（`ISqlSugarRepository` / `ISqlSugarReadOnlyRepository`）
- **数据库**: SQLite（主库 DFApp.db）
- **后台任务**: Quartz.NET，cron `0 0 23 * * ?`
- **时钟**: `TimeProvider` 注入（可测试），生产为 `TimeProvider.System`
- **中转代理**: `DFApp.LotteryProxy`（独立进程，默认端口 5000），转发官网 findDrawNotice 接口

## 数据库设计

- `AppLotteryResult` - 开奖主表：Name（中文名）、Code（期号）、Date（"yyyy-MM-dd(周X)"）、Red/Blue、Sales/PoolMoney 等审计字段；`ExtraProperties`/`IsDeleted` 遗留列已随 sql/03 删除，实体不再映射
- `AppLotteryPrizegrades` - 奖级表：LotteryResultId 关联主表，Type/TypeNum/TypeMoney 及审计字段

## 文件结构

| 文件 | 职责 |
| --- | --- |
| `src/DFApp.Web/Background/LotteryResultJob.cs` | 定时任务：初始化 + 增量补数 |
| `src/DFApp.Web/DTOs/Lottery/LotteryConst.cs` | 彩种常量（中英文名、起始期号） |
| `src/DFApp.Web/DTOs/Lottery/LotteryInputDto.cs` | 上游响应 DTO（total/pageNo/pageSize/result） |
| `src/DFApp.Web/Mapping/LotteryMapper.cs` | Mapperly 实体映射 |
| `DFApp.LotteryProxy/` | 官网接口中转代理 |

## 核心流程

`LotteryResultJob.Execute` 对每个彩种（先双色球后快乐8）：

1. 库内无任何数据 → 全量初始化（2013-01-01 至今，pageNo 从 1 开始翻页）
2. 判断是否需要增量：周二/四/日（双色球开奖日）或快乐8（每日开奖）
3. 按彩种检查当天是否已有数据，没有则：
   - 更新奖级信息（失败仅记日志，不中断）
   - **按彩种**取最新期号的日期作为 dayStart
   - 从 dayStart 起翻页续抓（每页 30 条），写入主表 + 奖级表

上游契约（实测）：请求用英文名（name=ssq），响应用中文名；`pageNo=0` 返回 404，翻页必须从 1 开始。

## 2026-08 断档修复

现象：库内数据停在 2026-01（双色球 2026007 / 快乐8 2026017），之后每晚任务都无法续上。根因是 4 个叠加缺陷，全部已修：

1. **增量起点页号错误** - `GetCurrentLotteryResult(dayStart, 0, ...)` 传 pageNo=0，上游 nginx 直接 404，每次必失败。已改为从 1 开始。
2. **"今天已有数据"检查未按彩种过滤** - 双色球写入后，同晚快乐8 误判"今天有数据"而跳过。已加 `item.Name == lotteryType` 过滤。
3. **最新期号选取未按彩种过滤** - 快乐8 期号比双色球新，双色球把快乐8 的日期当起点导致漏抓/错乱。已在 `OrderByDescending(Code)` 前加 `Where(x => x.Name == lotteryType)`。
4. **实体与已迁移表结构不一致（2026-08-21 修复）** - 远程库 sql/03 已删除两表的 `ExtraProperties`/`IsDeleted` 遗留列，但断档修复时为适配本地旧库给实体补了 `ExtraProperties` 属性，导致远程所有查询报 `no such column: ExtraProperties`（列表接口 500）。已从实体删除该属性并对齐表结构，本地开发库补跑了同款 DROP。

另将 `DateTime.Now` 全部替换为注入的 `TimeProvider`，使时钟可控可测。

任务加了静态 `SemaphoreSlim` 并发防护：手动触发与定时任务（或重复点击）重叠时，后一次直接跳过并记日志，避免并发写入产生重复期号。Quartz 每次执行都新建 Job 实例，因此锁必须为 static。

无需 SQL 脚本；部署后当晚 23:00 任务（或页面"立即补数"按钮）会自动从断档处补齐到当天。

## 单元测试（TDD）

`test/DFApp.Web.Tests/Background/LotteryResultJobTests.cs`，采用先红后绿开发：临时 SQLite 建生产同构表，`HttpListener` 起本地假中转代理（模拟上游分页、中英文彩种名、pageNo=0 返回 404），`FixedLocalTimeProvider` 固定时钟。

| 用例 | 覆盖缺陷 |
| --- | --- |
| 断档补数_应从最后日期续到今天并写入全部缺漏期数 | pageNo=0 起点页号 |
| 今日已有其他彩种数据时_当前彩种仍应正常拉取 | 今天检查未按彩种过滤 |
| 断档起点_应取当前彩种自己的最新期号 | 最新期号选取未按彩种过滤 |
| 任务执行中重复触发_应直接跳过不产生重复数据 | 并发防护（假代理阻塞门构造慢上游场景） |
| 数据库配置令牌后_补数任务请求应携带该令牌 | 令牌只读数据库（AppConfigurationInfo） |
| 配置文件配置令牌_已移除不再生效 | 移除 appsettings/环境变量配置途径 |

运行：`dotnet test test/DFApp.Web.Tests --filter "FullyQualifiedName~LotteryResultJobTests"`

## 配置说明

- `LotteryProxy:Url` - 中转代理地址，默认 `http://localhost:5000`
- 代理共享密钥（`X-Proxy-Token` 请求头）**只在数据库配置**：`AppConfigurationInfo` 表中模块 `DFApp.Web.Lottery`、名称 `LotteryProxyToken`（可通过界面的配置管理修改，SQL 见 `sql/24`）；未配置或留空表示不携带令牌。值与代理端 `ProxySettings:ProxyToken` 配成对。appsettings/环境变量途径已移除
- 中转代理需独立部署启动（见 `DFApp.LotteryProxy`）

## 故障排查

- **持续无法补数**：先 `curl` 中转代理确认存活；再看日志是否出现 404（pageNo 问题已修复，出现则说明上游契约再变）
- **查询/写入报 no such column: ExtraProperties**：说明运行的库还带 sql/03 之前的遗留列结构或实体带了多余映射；实体已不映射该列，本地开发库已同步 DROP，远程无需任何 SQL
- **某彩种停更**：检查当天判断与最新期号选取是否带 `Name == lotteryType` 过滤

## 2026-08 25 安全与契约更新

- `sql/24` 不再种子真实代理令牌，`sql/26` 用于将历史泄露令牌置空。
- 彩票数据页按后端 `/batch` 契约提交红球和蓝球记录数组，删除时使用期号加组号的组删除接口。
- 中奖统计前端类型补充 `buyAmount`，与 `StatisticsWinDto` 保持一致。

## 2026-12 高奖金概率与历史派奖分析扩展

新增覆盖 6 大官方彩种、9 种玩法的高奖金概率对比与多源历史采集系统（聚焦 **≥10万 / ≥100万 / ≥300万 / ≥500万 / ≥1000万** 门槛）。

### 新增表与索引（`sql/34-lottery-analysis-indexes-and-sync-log.sql`）
- 复合索引：`IX_AppLotteryResult_Name_Code`、`IX_AppLotteryResult_Name_Date`、`IX_AppLotteryPrizegrades_LotteryResultId_Type`
- 新增采集审计表：`AppLotterySyncLog`（记录触发方式、数据源、抓取/新增/补奖数量、最新期号、耗时与错误）

### 多源采集范围
| 彩种 | 数据源 | 代码/编号 | 现行规则生效日 |
| --- | --- | --- | --- |
| 双色球 | 福彩官网（`DFApp.LotteryProxy`） | `ssq` | `2013-01-01` |
| 快乐8 | 福彩官网（`DFApp.LotteryProxy`） | `kl8` | `2020-10-28` |
| 七乐彩 | 福彩官网（`DFApp.LotteryProxy`） | `qlc` | `2013-01-01` |
| 超级大乐透 | 体彩官方（代理优先、直连回退） | `85` | `2019-02-20` |
| 7星彩 | 体彩官方（代理优先、直连回退） | `04` | `2020-10-11` |
| 排列5 | 体彩官方（代理优先、直连回退） | `350133` | `2013-01-01` |

`DFApp.LotteryProxy` 新增 `/api/proxy/sporttery/getHistoryPageList` 路由；`LotteryResultJob` 在原有双色球/快乐8任务结束后自动调用 `LotteryDataSyncService.SyncExtendedGamesScheduledAsync()` 持续增量积累。

### 新增分析 API（`/api/app/lottery-analysis`）
- `GET compare`：各自最高奖金概率与归一化对比（参数：`budget`、`window`、`basis`=`historicalMedian`/`historicalMean`/`historicalMax`/`theoreticalCap`、`minTopPrize`）
- `GET history-payouts`：单彩种各奖级精确单注概率、资金效率、历史实派分位数、近 120 期走势及金额分布桶
- `GET budget-curve`：20元~10,000元预算-归一化等价概率（折算每 100 万头奖尺度）增长曲线
- `GET data-status`：6 大彩种库内覆盖率与最近 20 条采集日志
- `POST sync`：手动触发增量同步或历史补齐（权限 `DFApp.Lottery.Create`）

### 组合数学与归一化模型说明
- 所有组合空间采用 `BigInteger` 精确二项式系数计算（`LotteryRuleCatalog`）。
- 各自头奖同预算至少命中一次概率使用高精度 `log1p`/`expm1` 公式，避免极小概率浮点下溢。
- 不再硬性规定 10万/300万/500万 固定门槛，而是标出每个玩法各自最高奖金 `V_top` 与精确概率 `p_top`，计算单位资金头奖效率 `E_top = p_top × V_top / c`，再按当前集合最大值 = `100` 分归一化，同时提供折算每 100 万等价概率与每百万期望成本。
- 大乐透追加合并 `1 + 1_add`（追加轮空时按官规 `×1.8` 封顶 1800 万）。
- 开奖结果列表接口 `GET /api/app/lottery-result/paged` 增加可选 `name` 筛选参数。
