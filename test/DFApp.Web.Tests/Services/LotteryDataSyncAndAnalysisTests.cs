using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using DFApp.Lottery;
using DFApp.Web.Data;
using DFApp.Web.Data.Configuration;
using DFApp.Web.DTOs.Lottery;
using DFApp.Web.DTOs.Lottery.Analysis;
using DFApp.Web.Mapping;
using DFApp.Web.Services.Lottery;
using DFApp.Web.Services.Lottery.Analysis;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using SqlSugar;

namespace DFApp.Web.Tests.Services;

/// <summary>
/// 多源采集服务（CWL + Sporttery）与高奖金分析服务集成测试
/// </summary>
public class LotteryDataSyncAndAnalysisTests : IDisposable
{
    private readonly List<string> _tempDbPaths = [];

    [Theory]
    [InlineData("一等奖", "101", "1")]
    [InlineData("一等奖(追加)", "201", "1_add")]
    [InlineData("二等奖", "301", "2")]
    [InlineData("二等奖(追加)", "401", "2_add")]
    [InlineData("三等奖", "501", "3")]
    [InlineData("三等奖派奖", "501", "3_promo")]
    [InlineData("七等奖派奖", "901", "7_promo")]
    public void 体彩奖级名称标准化_应区分常规追加与派奖档位(string level, string group, string expected)
    {
        LotteryDataSyncService.NormalizeSportteryPrizeType(level, group).Should().Be(expected);
    }

    [Fact]
    public async Task 同步体彩与福彩七乐彩并执行高奖金分析_端到端应写入数据日志并返回完整对比()
    {
        var db = CreateTestDb(out var path);
        _tempDbPaths.Add(path);

        using var server = new FakeMultiSourceServer();
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["LotteryProxy:Url"] = server.BaseUrl,
                ["LotteryProxy:SportteryUrl"] = server.BaseUrl
            })
            .Build();

        var syncService = new LotteryDataSyncService(
            new SqlSugarRepository<LotteryResult, long>(db),
            new SqlSugarReadOnlyRepository<LotteryResult, long>(db),
            new SqlSugarRepository<LotteryPrizegrades, long>(db),
            new SqlSugarReadOnlyRepository<LotteryPrizegrades, long>(db),
            new SqlSugarRepository<LotterySyncLog, long>(db),
            new SqlSugarReadOnlyRepository<LotterySyncLog, long>(db),
            new ConfigurationInfoRepository(db),
            new LotteryMapper(),
            new SimpleHttpClientFactory(),
            config,
            NullLogger<LotteryDataSyncService>.Instance);

        var summary = await syncService.SyncManualAsync(new LotterySyncRequestDto
        {
            LotteryNames = [LotteryConst.QLC, LotteryConst.DLT, LotteryConst.QXC, LotteryConst.PL5],
            FullHistory = false,
            MaxPagesPerLottery = 1,
            BackfillMissingPrizegrades = true
        });

        summary.SkippedDueToLock.Should().BeFalse();
        summary.Items.Should().HaveCount(4);
        summary.Items.Should().OnlyContain(i => i.Status == "Success" || i.Status == "NoNewData");
        summary.TotalInserted.Should().Be(4);

        // 再次增量同步应幂等去重，不再重复插入
        var second = await syncService.SyncManualAsync(new LotterySyncRequestDto
        {
            LotteryNames = [LotteryConst.DLT],
            MaxPagesPerLottery = 1
        });
        second.TotalInserted.Should().Be(0);

        // 验证数据库落盘格式与标准化奖级
        var dltRow = db.Queryable<LotteryResult>().Single(x => x.Name == LotteryConst.DLT);
        dltRow.Red.Should().Be("02,05,23,32,35");
        dltRow.Blue.Should().Be("08,09");
        dltRow.Date.Should().Be("2026-12-30(三)");
        dltRow.PoolMoney.Should().Be("770571096.30");

        var dltPrizes = db.Queryable<LotteryPrizegrades>().Where(p => p.LotteryResultId == dltRow.Id).ToList();
        dltPrizes.Should().Contain(p => p.Type == "1" && p.TypeMoney == "7506641" && p.TypeNum == "7");
        dltPrizes.Should().Contain(p => p.Type == "1_add" && p.TypeMoney == "0");
        dltPrizes.Should().Contain(p => p.Type == "3_promo");

        // 验证采集日志已落库
        var logs = db.Queryable<LotterySyncLog>().ToList();
        logs.Should().HaveCount(5);

        // 端到端验证 LotteryAnalysisService 四个查询接口
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var analysisService = new LotteryAnalysisService(
            new SqlSugarReadOnlyRepository<LotteryResult, long>(db),
            new SqlSugarReadOnlyRepository<LotteryPrizegrades, long>(db),
            new LotteryProbabilityEngine(),
            syncService,
            cache);

        var cmp = await analysisService.CompareAsync(100m, "currentRule", "historicalMedian", 0m);
        cmp.Plays.Should().HaveCount(9);
        cmp.Plays.First().NormalizedScore.Should().Be(100.0);
        cmp.Highlights.BestNormalized.Should().NotBeNull();
        cmp.Highlights.HighestTopPrizeProbability!.PlayKey.Should().Be("pl5");

        var dltHistory = await analysisService.GetHistoryPayoutsAsync(LotteryConst.DLT, "currentRule");
        dltHistory.TotalDraws.Should().Be(1);
        dltHistory.Tiers.Should().Contain(t => t.TierCode == "1" && t.MedianMoney == 7_506_641m && t.OneInTickets > 20_000_000);
        dltHistory.Trend.Should().HaveCount(1);

        var curve = await analysisService.GetBudgetCurveAsync("currentRule", "theoreticalCap", 0m);
        curve.Budgets.Should().NotBeEmpty();
        curve.Series.Should().HaveCount(9);

        var status = await analysisService.GetDataStatusAsync();
        status.Games.Should().HaveCount(6);
        status.TotalDraws.Should().Be(4);
        status.RecentLogs.Should().NotBeEmpty();
    }

    private static SqlSugarClient CreateTestDb(out string path)
    {
        path = Path.Combine(Path.GetTempPath(), $"lottery-sync-test-{Guid.NewGuid():N}.db");
        var db = new SqlSugarClient(new ConnectionConfig
        {
            ConnectionString = $"DataSource={path}",
            DbType = DbType.Sqlite,
            InitKeyType = InitKeyType.Attribute,
            IsAutoCloseConnection = true
        });

        db.Ado.ExecuteCommand(@"
CREATE TABLE ""AppLotteryResult"" (
    ""Id"" INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT,
    ""Name"" TEXT NULL, ""Code"" TEXT NULL, ""DetailsLink"" TEXT NULL, ""VideoLink"" TEXT NULL,
    ""Date"" TEXT NULL, ""Week"" TEXT NULL, ""Red"" TEXT NULL, ""Blue"" TEXT NULL, ""Blue2"" TEXT NULL,
    ""Sales"" TEXT NULL, ""PoolMoney"" TEXT NULL, ""Content"" TEXT NULL, ""AddMoney"" TEXT NULL,
    ""AddMoney2"" TEXT NULL, ""Msg"" TEXT NULL, ""Z2Add"" TEXT NULL, ""M2Add"" TEXT NULL,
    ""ConcurrencyStamp"" TEXT NOT NULL, ""CreationTime"" TEXT NOT NULL,
    ""CreatorId"" TEXT NULL, ""LastModificationTime"" TEXT NULL, ""LastModifierId"" TEXT NULL
);
CREATE TABLE ""AppLotteryPrizegrades"" (
    ""Id"" INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT,
    ""ConcurrencyStamp"" TEXT NOT NULL, ""CreationTime"" TEXT NOT NULL, ""CreatorId"" TEXT NULL,
    ""LastModificationTime"" TEXT NULL, ""LastModifierId"" TEXT NULL,
    ""LotteryResultId"" INTEGER NOT NULL, ""Type"" TEXT NULL, ""TypeMoney"" TEXT NULL, ""TypeNum"" TEXT NULL
);
CREATE TABLE ""AppLotterySyncLog"" (
    ""Id"" INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT,
    ""LotteryName"" TEXT NOT NULL, ""Source"" TEXT NOT NULL, ""TriggerType"" TEXT NOT NULL,
    ""Status"" TEXT NOT NULL, ""FetchedCount"" INTEGER NOT NULL DEFAULT 0,
    ""InsertedCount"" INTEGER NOT NULL DEFAULT 0, ""PrizeUpdatedCount"" INTEGER NOT NULL DEFAULT 0,
    ""LatestCode"" TEXT NULL, ""LatestDate"" TEXT NULL, ""DurationMs"" INTEGER NOT NULL DEFAULT 0,
    ""ErrorMessage"" TEXT NULL, ""ConcurrencyStamp"" TEXT NOT NULL,
    ""CreationTime"" TEXT NOT NULL, ""CreatorId"" TEXT NULL
);
CREATE TABLE ""AppConfigurationInfo"" (
    ""Id"" INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT,
    ""ConcurrencyStamp"" TEXT NULL, ""CreationTime"" TEXT NOT NULL, ""CreatorId"" TEXT NULL,
    ""LastModificationTime"" TEXT NULL, ""LastModifierId"" TEXT NULL,
    ""ModuleName"" TEXT NULL, ""ConfigurationName"" TEXT NULL, ""ConfigurationValue"" TEXT NULL, ""Remark"" TEXT NULL
);");

        db.Aop.DataExecuting = (_, entityInfo) =>
        {
            if (entityInfo.PropertyName == "ConcurrencyStamp" && entityInfo.EntityValue != null)
            {
                var p = entityInfo.EntityValue.GetType().GetProperty("ConcurrencyStamp");
                if (p != null && p.GetValue(entityInfo.EntityValue) == null)
                {
                    p.SetValue(entityInfo.EntityValue, Guid.NewGuid().ToString("N"));
                }
            }
        };

        return db;
    }

    private sealed class SimpleHttpClientFactory : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new();
    }

    private sealed class FakeMultiSourceServer : IDisposable
    {
        private readonly HttpListener _listener;
        public string BaseUrl { get; }

        public FakeMultiSourceServer()
        {
            var port = GetFreePort();
            BaseUrl = $"http://127.0.0.1:{port}";
            _listener = new HttpListener();
            _listener.Prefixes.Add($"{BaseUrl}/");
            _listener.Start();
            _ = Task.Run(AcceptLoopAsync);
        }

        private async Task AcceptLoopAsync()
        {
            while (_listener.IsListening)
            {
                try
                {
                    var ctx = await _listener.GetContextAsync();
                    var path = ctx.Request.Url!.AbsolutePath;
                    var query = ctx.Request.Url.Query;
                    string json;

                    if (path.Contains("findDrawNotice"))
                    {
                        json = JsonSerializer.Serialize(new
                        {
                            state = 0,
                            message = "查询成功",
                            total = 1,
                            pageNum = 1,
                            pageNo = 1,
                            pageSize = 30,
                            result = new[]
                            {
                                new
                                {
                                    name = "七乐彩",
                                    code = "2026151",
                                    date = "2026-12-30(三)",
                                    week = "三",
                                    red = "06,13,15,19,20,27,28",
                                    blue = "01",
                                    blue2 = "",
                                    sales = "2771254",
                                    poolmoney = "0",
                                    content = "",
                                    prizegrades = new[]
                                    {
                                        new { type = "1", typenum = "3", typemoney = "173326" },
                                        new { type = "2", typenum = "1", typemoney = "74282" }
                                    }
                                }
                            }
                        });
                    }
                    else if (query.Contains("gameNo=85"))
                    {
                        json = JsonSerializer.Serialize(new
                        {
                            success = true,
                            errorCode = "0",
                            value = new
                            {
                                total = 1,
                                pages = 1,
                                pageNo = 1,
                                pageSize = 100,
                                list = new[]
                                {
                                    new
                                    {
                                        lotteryDrawNum = "26150",
                                        lotteryDrawTime = "2026-12-30",
                                        lotteryDrawResult = "02 05 23 32 35 08 09",
                                        lotteryGameName = "超级大乐透",
                                        poolBalanceAfterdraw = "770,571,096.30",
                                        totalSaleAmount = "307,206,563",
                                        prizeLevelList = new[]
                                        {
                                            new { prizeLevel = "一等奖", group = "101", stakeCount = "7", stakeAmount = "7,506,641", stakeAmountFormat = "7506641" },
                                            new { prizeLevel = "一等奖(追加)", group = "201", stakeCount = "0", stakeAmount = "---", stakeAmountFormat = "-1" },
                                            new { prizeLevel = "二等奖", group = "301", stakeCount = "80", stakeAmount = "223,392", stakeAmountFormat = "223392" },
                                            new { prizeLevel = "三等奖派奖", group = "501", stakeCount = "10", stakeAmount = "5,000", stakeAmountFormat = "5000" }
                                        }
                                    }
                                }
                            }
                        });
                    }
                    else if (query.Contains("gameNo=04"))
                    {
                        json = JsonSerializer.Serialize(new
                        {
                            success = true,
                            errorCode = "0",
                            value = new
                            {
                                total = 1,
                                pages = 1,
                                pageNo = 1,
                                pageSize = 100,
                                list = new[]
                                {
                                    new
                                    {
                                        lotteryDrawNum = "26150",
                                        lotteryDrawTime = "2026-12-29",
                                        lotteryDrawResult = "4 0 6 8 4 2 7",
                                        lotteryGameName = "7星彩",
                                        poolBalanceAfterdraw = "23,169,264.83",
                                        totalSaleAmount = "13,966,204",
                                        prizeLevelList = new[]
                                        {
                                            new { prizeLevel = "一等奖", group = "10", stakeCount = "0", stakeAmount = "---", stakeAmountFormat = "-1" },
                                            new { prizeLevel = "二等奖", group = "20", stakeCount = "1", stakeAmount = "254,819", stakeAmountFormat = "254819" }
                                        }
                                    }
                                }
                            }
                        });
                    }
                    else
                    {
                        json = JsonSerializer.Serialize(new
                        {
                            success = true,
                            errorCode = "0",
                            value = new
                            {
                                total = 1,
                                pages = 1,
                                pageNo = 1,
                                pageSize = 100,
                                list = new[]
                                {
                                    new
                                    {
                                        lotteryDrawNum = "26350",
                                        lotteryDrawTime = "2026-12-30",
                                        lotteryDrawResult = "5 7 4 5 9",
                                        lotteryGameName = "排列5",
                                        poolBalanceAfterdraw = "9,821,081.64",
                                        totalSaleAmount = "22,943,272",
                                        prizeLevelList = new[]
                                        {
                                            new { prizeLevel = "一等奖", group = "1010", stakeCount = "93", stakeAmount = "100,000", stakeAmountFormat = "100000" }
                                        }
                                    }
                                }
                            }
                        });
                    }

                    var bytes = Encoding.UTF8.GetBytes(json);
                    ctx.Response.ContentType = "application/json; charset=utf-8";
                    await ctx.Response.OutputStream.WriteAsync(bytes);
                    ctx.Response.Close();
                }
                catch
                {
                    break;
                }
            }
        }

        private static int GetFreePort()
        {
            var l = new TcpListener(IPAddress.Loopback, 0);
            l.Start();
            var port = ((IPEndPoint)l.LocalEndpoint).Port;
            l.Stop();
            return port;
        }

        public void Dispose()
        {
            try { _listener.Stop(); } catch { }
            try { _listener.Close(); } catch { }
        }
    }

    public void Dispose()
    {
        foreach (var path in _tempDbPaths)
        {
            try { File.Delete(path); } catch { }
        }
    }
}
