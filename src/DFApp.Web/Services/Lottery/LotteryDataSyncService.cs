using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using DFApp.Lottery;
using DFApp.Web.Data;
using DFApp.Web.Data.Configuration;
using DFApp.Web.DTOs.Lottery;
using DFApp.Web.DTOs.Lottery.Analysis;
using DFApp.Web.Mapping;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace DFApp.Web.Services.Lottery;

/// <summary>
/// 统一彩票多源数据采集服务：支持福彩（双色球/快乐8/七乐彩）与体彩（超级大乐透/7星彩/排列5）
/// </summary>
public class LotteryDataSyncService
{
    private readonly ISqlSugarRepository<LotteryResult, long> _resultRepo;
    private readonly ISqlSugarReadOnlyRepository<LotteryResult, long> _resultReadOnly;
    private readonly ISqlSugarRepository<LotteryPrizegrades, long> _prizeRepo;
    private readonly ISqlSugarReadOnlyRepository<LotteryPrizegrades, long> _prizeReadOnly;
    private readonly ISqlSugarRepository<LotterySyncLog, long> _syncLogRepo;
    private readonly ISqlSugarReadOnlyRepository<LotterySyncLog, long> _syncLogReadOnly;
    private readonly IConfigurationInfoRepository _configRepo;
    private readonly LotteryMapper _mapper;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IConfiguration _configuration;
    private readonly ILogger<LotteryDataSyncService> _logger;
    private readonly TimeProvider _timeProvider;

    private static readonly SemaphoreSlim _syncLock = new(1, 1);
    private static long _cacheVersion;

    /// <summary>
    /// 每次写入新开奖或奖级数据后自增，供分析服务缓存失效判定
    /// </summary>
    public static long CacheVersion => Interlocked.Read(ref _cacheVersion);

    public sealed record GameDefinition(
        string LotteryName,
        string Source,
        string ApiCode,
        string StartCode,
        string HistoryStartDate,
        string RuleEffectiveDate,
        bool DailyDraw);

    public static readonly IReadOnlyList<GameDefinition> SupportedGames =
    [
        // HistoryStartDate 与 RuleEffectiveDate 必须解耦：新规日期仅用于统计过滤，不能截断历史采集
        new(LotteryConst.SSQ, "CWL", LotteryConst.SSQ_ENG, LotteryConst.SSQ_START_CODE, "2013-01-01", "2026-02-01", false),
        new(LotteryConst.DLT, "Sporttery", LotteryConst.DLT_GAME_NO, "13001", "2013-01-01", "2026-01-31", false),
        new(LotteryConst.KL8, "CWL", LotteryConst.KL8_ENG, LotteryConst.KL8_STRAT_CODE, "2020-10-28", "2025-12-30", true),
        new(LotteryConst.QLC, "CWL", LotteryConst.QLC_ENG, LotteryConst.QLC_START_CODE, "2013-01-01", "2013-01-01", false),
        new(LotteryConst.QXC, "Sporttery", LotteryConst.QXC_GAME_NO, "13001", "2013-01-01", "2020-10-11", false),
        new(LotteryConst.PL5, "Sporttery", LotteryConst.PL5_GAME_NO, "13001", "2013-01-01", "2013-01-01", true),
        new(LotteryConst.HK_MARKSIX, "HKJC", LotteryConst.HK_MARKSIX_CODE, "2013001N", "2013-01-01", "2013-01-01", false)
    ];

    public LotteryDataSyncService(
        ISqlSugarRepository<LotteryResult, long> resultRepo,
        ISqlSugarReadOnlyRepository<LotteryResult, long> resultReadOnly,
        ISqlSugarRepository<LotteryPrizegrades, long> prizeRepo,
        ISqlSugarReadOnlyRepository<LotteryPrizegrades, long> prizeReadOnly,
        ISqlSugarRepository<LotterySyncLog, long> syncLogRepo,
        ISqlSugarReadOnlyRepository<LotterySyncLog, long> syncLogReadOnly,
        IConfigurationInfoRepository configRepo,
        LotteryMapper mapper,
        IHttpClientFactory httpClientFactory,
        IConfiguration configuration,
        ILogger<LotteryDataSyncService> logger,
        TimeProvider? timeProvider = null)
    {
        _resultRepo = resultRepo;
        _resultReadOnly = resultReadOnly;
        _prizeRepo = prizeRepo;
        _prizeReadOnly = prizeReadOnly;
        _syncLogRepo = syncLogRepo;
        _syncLogReadOnly = syncLogReadOnly;
        _configRepo = configRepo;
        _mapper = mapper;
        _httpClientFactory = httpClientFactory;
        _configuration = configuration;
        _logger = logger;
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    /// <summary>
    /// 供定时任务调用：同步除原有双色球/快乐8之外的扩展彩种（七乐彩、大乐透、7星彩、排列5）
    /// </summary>
    public async Task<LotterySyncSummaryDto> SyncExtendedGamesScheduledAsync()
    {
        var req = new LotterySyncRequestDto
        {
            LotteryNames = [LotteryConst.QLC, LotteryConst.DLT, LotteryConst.QXC, LotteryConst.PL5, LotteryConst.HK_MARKSIX],
            FullHistory = false,
            BackfillMissingPrizegrades = true
        };
        return await SyncInternalAsync(req, "Scheduled");
    }

    /// <summary>
    /// 手动触发同步（支持全部或指定彩种、增量或全量补齐）
    /// </summary>
    public Task<LotterySyncSummaryDto> SyncManualAsync(LotterySyncRequestDto request)
    {
        return SyncInternalAsync(request, "Manual");
    }

    private async Task<LotterySyncSummaryDto> SyncInternalAsync(LotterySyncRequestDto request, string triggerType)
    {
        var summary = new LotterySyncSummaryDto();
        if (!await _syncLock.WaitAsync(0))
        {
            summary.SkippedDueToLock = true;
            summary.Message = "已有采集任务正在执行中，已跳过本次触发";
            _logger.LogWarning("{Message}", summary.Message);
            return summary;
        }

        try
        {
            var targets = SupportedGames;
            if (request.LotteryNames != null && request.LotteryNames.Count > 0)
            {
                var set = request.LotteryNames
                    .Where(x => !string.IsNullOrWhiteSpace(x))
                    .Select(x => x.Trim())
                    .ToHashSet(StringComparer.OrdinalIgnoreCase);
                targets = SupportedGames
                    .Where(g => set.Contains(g.LotteryName) || set.Contains(g.ApiCode))
                    .ToList();
            }

            foreach (var game in targets)
            {
                var item = game.Source switch
                {
                    "CWL" => await SyncCwlGameAsync(game, request, triggerType),
                    "HKJC" => await SyncHkjcGameAsync(game, request, triggerType),
                    _ => await SyncSportteryGameAsync(game, request, triggerType)
                };

                summary.Items.Add(item);
                summary.TotalInserted += item.InsertedCount;
                summary.TotalPrizeUpdated += item.PrizeUpdatedCount;

                await TryWriteSyncLogAsync(item, triggerType);
            }

            if (summary.TotalInserted > 0 || summary.TotalPrizeUpdated > 0)
            {
                Interlocked.Increment(ref _cacheVersion);
            }

            var failedCount = summary.Items.Count(x => x.Status == "Failed");
            summary.Message = failedCount == 0
                ? $"同步完成：新增 {summary.TotalInserted} 期，补齐奖级 {summary.TotalPrizeUpdated} 期"
                : $"同步完成（{failedCount} 个彩种失败）：新增 {summary.TotalInserted} 期，补齐奖级 {summary.TotalPrizeUpdated} 期";
            return summary;
        }
        finally
        {
            _syncLock.Release();
        }
    }

    /// <summary>
    /// 查询 6 大官方彩种库内数据覆盖率及最近同步日志
    /// </summary>
    public async Task<LotteryDataStatusDto> GetDataStatusAsync()
    {
        var allResults = await _resultReadOnly.GetQueryable()
            .Select(r => new { r.Id, r.Name, r.Code, r.Date })
            .ToListAsync();

        var prizeResultIds = (await _prizeReadOnly.GetQueryable()
                .GroupBy(p => p.LotteryResultId)
                .Select(p => p.LotteryResultId)
                .ToListAsync())
            .ToHashSet();

        var games = new List<LotteryGameCoverageDto>();
        foreach (var game in SupportedGames)
        {
            var rows = allResults
                .Where(r => r.Name == game.LotteryName)
                .OrderBy(r => ExtractIsoDate(r.Date))
                .ThenBy(r => r.Code)
                .ToList();

            var withPrize = rows.Count(r => prizeResultIds.Contains(r.Id));
            var currentRuleCount = rows.Count(r =>
                string.Compare(ExtractIsoDate(r.Date), game.RuleEffectiveDate, StringComparison.Ordinal) >= 0);

            var earliest = rows.FirstOrDefault();
            var latest = rows.LastOrDefault();

            games.Add(new LotteryGameCoverageDto
            {
                LotteryName = game.LotteryName,
                Source = game.Source,
                GameCode = game.ApiCode,
                HistoryStartDate = game.HistoryStartDate,
                RuleEffectiveDate = game.RuleEffectiveDate,
                TotalDraws = rows.Count,
                DrawsWithPrizegrades = withPrize,
                CurrentRuleDraws = currentRuleCount,
                PrizeCoverageRate = rows.Count == 0 ? 0 : Math.Round(withPrize * 100.0 / rows.Count, 2),
                EarliestCode = earliest?.Code,
                EarliestDate = earliest?.Date,
                LatestCode = latest?.Code,
                LatestDate = latest?.Date
            });
        }

        List<LotterySyncLogDto> recentLogs = [];
        try
        {
            var logs = await _syncLogReadOnly.GetQueryable()
                .OrderByDescending(x => x.CreationTime)
                .Take(20)
                .ToListAsync();
            recentLogs = logs.Select(x => new LotterySyncLogDto
            {
                Id = x.Id,
                LotteryName = x.LotteryName,
                Source = x.Source,
                TriggerType = x.TriggerType,
                Status = x.Status,
                FetchedCount = x.FetchedCount,
                InsertedCount = x.InsertedCount,
                PrizeUpdatedCount = x.PrizeUpdatedCount,
                LatestCode = x.LatestCode,
                LatestDate = x.LatestDate,
                DurationMs = x.DurationMs,
                ErrorMessage = x.ErrorMessage,
                CreationTime = x.CreationTime
            }).ToList();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "读取 AppLotterySyncLog 失败，请确认已执行 sql/34 迁移脚本");
        }

        return new LotteryDataStatusDto
        {
            TotalDraws = games.Sum(g => g.TotalDraws),
            TotalDrawsWithPrizegrades = games.Sum(g => g.DrawsWithPrizegrades),
            Games = games,
            RecentLogs = recentLogs
        };
    }

    private async Task<LotterySyncItemResultDto> SyncCwlGameAsync(
        GameDefinition game,
        LotterySyncRequestDto request,
        string triggerType)
    {
        var sw = Stopwatch.StartNew();
        var item = new LotterySyncItemResultDto
        {
            LotteryName = game.LotteryName,
            Source = game.Source,
            Status = "Success"
        };

        try
        {
            var today = _timeProvider.GetLocalNow().DateTime.ToString("yyyy-MM-dd");
            var existingRows = await _resultReadOnly.GetQueryable()
                .Where(r => r.Name == game.LotteryName)
                .Select(r => new { r.Id, r.Code, r.Date })
                .ToListAsync();

            var existingCodes = existingRows
                .Where(r => !string.IsNullOrEmpty(r.Code))
                .Select(r => r.Code!)
                .ToHashSet(StringComparer.Ordinal);

            string dayStart;
            if (request.FullHistory || existingRows.Count == 0)
            {
                dayStart = game.HistoryStartDate;
            }
            else
            {
                var latestExisting = existingRows
                    .OrderByDescending(r => r.Code)
                    .First();
                dayStart = ExtractIsoDate(latestExisting.Date);
                if (string.IsNullOrWhiteSpace(dayStart))
                {
                    dayStart = game.HistoryStartDate;
                }
            }

            var maxPages = ResolveMaxPages(request, defaultIncremental: 5, defaultFull: 200);
            for (int pageNo = 1; pageNo <= maxPages; pageNo++)
            {
                var dto = await FetchCwlPageAsync(game.ApiCode, dayStart, today, pageNo);
                if (dto.Result == null || dto.Result.Count == 0)
                {
                    break;
                }

                item.FetchedCount += dto.Result.Count;
                int pageInserted = 0;

                foreach (var draw in dto.Result)
                {
                    if (string.IsNullOrWhiteSpace(draw.Code) || existingCodes.Contains(draw.Code))
                    {
                        continue;
                    }

                    var entity = _mapper.MapToEntityFromResultItem(draw);
                    entity.Name = game.LotteryName;
                    entity.Id = await _resultRepo.InsertReturnIdAsync(entity);
                    existingCodes.Add(draw.Code);
                    pageInserted++;
                    item.InsertedCount++;

                    if (draw.Prizegrades != null && draw.Prizegrades.Count > 0)
                    {
                        var prizeEntities = draw.Prizegrades.Select(pg =>
                        {
                            var pe = _mapper.MapToEntityFromPrizegradesItem(pg);
                            pe.LotteryResultId = entity.Id;
                            return pe;
                        }).ToList();
                        await _prizeRepo.InsertAsync(prizeEntities);
                    }
                }

                if (pageNo >= dto.PageNum)
                {
                    break;
                }

                if (!request.FullHistory && existingRows.Count > 0 && pageInserted == 0)
                {
                    break;
                }
            }

            if (request.BackfillMissingPrizegrades)
            {
                item.PrizeUpdatedCount = await BackfillCwlMissingPrizegradesAsync(game, maxRows: request.FullHistory ? 500 : 20);
            }

            await PopulateLatestAsync(game.LotteryName, item);
            if (item.InsertedCount == 0 && item.PrizeUpdatedCount == 0 && item.FetchedCount > 0)
            {
                item.Status = "NoNewData";
            }
        }
        catch (Exception ex)
        {
            item.Status = "Failed";
            item.ErrorMessage = ex.Message;
            _logger.LogError(ex, "同步福彩 {LotteryName} 失败（触发方式：{TriggerType}）", game.LotteryName, triggerType);
        }
        finally
        {
            sw.Stop();
            item.DurationMs = sw.ElapsedMilliseconds;
        }

        return item;
    }

    private async Task<int> BackfillCwlMissingPrizegradesAsync(GameDefinition game, int maxRows)
    {
        var results = await _resultReadOnly.GetQueryable()
            .Where(r => r.Name == game.LotteryName)
            .Select(r => new { r.Id, r.Code, r.Date })
            .ToListAsync();
        if (results.Count == 0) return 0;

        var resultIds = results.Select(r => r.Id).ToList();
        var existingPrizeIds = (await _prizeReadOnly.GetQueryable()
                .Where(p => resultIds.Contains(p.LotteryResultId))
                .GroupBy(p => p.LotteryResultId)
                .Select(p => p.LotteryResultId)
                .ToListAsync())
            .ToHashSet();

        var missing = results
            .Where(r => !existingPrizeIds.Contains(r.Id) && !string.IsNullOrWhiteSpace(r.Date))
            .OrderByDescending(r => r.Code)
            .Take(maxRows)
            .ToList();

        int updated = 0;
        foreach (var row in missing)
        {
            try
            {
                var date = ExtractIsoDate(row.Date);
                var dto = await FetchCwlPageAsync(game.ApiCode, date, date, 1);
                var match = dto.Result?.FirstOrDefault(x => x.Code == row.Code) ?? dto.Result?.FirstOrDefault();
                if (match?.Prizegrades != null && match.Prizegrades.Count > 0)
                {
                    var entities = match.Prizegrades.Select(pg =>
                    {
                        var pe = _mapper.MapToEntityFromPrizegradesItem(pg);
                        pe.LotteryResultId = row.Id;
                        return pe;
                    }).ToList();
                    await _prizeRepo.InsertAsync(entities);
                    updated++;
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "回补 {LotteryName} 期号 {Code} 奖级失败", game.LotteryName, row.Code);
            }
        }

        return updated;
    }

    private async Task<LotterySyncItemResultDto> SyncSportteryGameAsync(
        GameDefinition game,
        LotterySyncRequestDto request,
        string triggerType)
    {
        var sw = Stopwatch.StartNew();
        var item = new LotterySyncItemResultDto
        {
            LotteryName = game.LotteryName,
            Source = game.Source,
            Status = "Success"
        };

        try
        {
            var existingRows = await _resultReadOnly.GetQueryable()
                .Where(r => r.Name == game.LotteryName)
                .Select(r => new { r.Id, r.Code })
                .ToListAsync();

            var existingMap = existingRows
                .Where(r => !string.IsNullOrEmpty(r.Code))
                .ToDictionary(r => r.Code!, r => r.Id, StringComparer.Ordinal);

            var existingPrizeIds = existingRows.Count == 0
                ? new HashSet<long>()
                : (await _prizeReadOnly.GetQueryable()
                    .Where(p => existingRows.Select(r => r.Id).Contains(p.LotteryResultId))
                    .GroupBy(p => p.LotteryResultId)
                    .Select(p => p.LotteryResultId)
                    .ToListAsync()).ToHashSet();

            var isInitial = existingRows.Count == 0;
            var threeYearsAgo = _timeProvider.GetLocalNow().DateTime.AddYears(-3).ToString("yyyy-MM-dd");
            var initialCutoff = string.Compare(game.RuleEffectiveDate, threeYearsAgo, StringComparison.Ordinal) < 0
                ? game.RuleEffectiveDate
                : threeYearsAgo;
            var maxPages = ResolveMaxPages(
                request,
                defaultIncremental: isInitial ? 15 : 5,
                defaultFull: 200);

            for (int pageNo = 1; pageNo <= maxPages; pageNo++)
            {
                var dto = await FetchSportteryPageAsync(game.ApiCode, pageNo, 100);
                var list = dto.Value?.List;
                if (list == null || list.Count == 0)
                {
                    break;
                }

                item.FetchedCount += list.Count;
                int pageInserted = 0;
                int pagePrizeBackfilled = 0;
                bool reachedOlderThanEffectiveRule = false;

                foreach (var draw in list)
                {
                    var code = draw.LotteryDrawNum?.Trim();
                    var drawDate = draw.LotteryDrawTime?.Trim();
                    if (string.IsNullOrWhiteSpace(code) || string.IsNullOrWhiteSpace(drawDate))
                    {
                        continue;
                    }

                    if (existingMap.TryGetValue(code, out var existingId))
                    {
                        // 已有开奖记录但缺少奖级时顺带补齐
                        if (request.BackfillMissingPrizegrades && !existingPrizeIds.Contains(existingId))
                        {
                            var backfillPrizes = MapSportteryPrizegrades(draw, existingId);
                            if (backfillPrizes.Count > 0)
                            {
                                await _prizeRepo.InsertAsync(backfillPrizes);
                                existingPrizeIds.Add(existingId);
                                pagePrizeBackfilled++;
                                item.PrizeUpdatedCount++;
                            }
                        }
                        continue;
                    }

                    var entity = MapSportteryDrawToEntity(game.LotteryName, draw);
                    entity.Id = await _resultRepo.InsertReturnIdAsync(entity);
                    existingMap[code] = entity.Id;
                    pageInserted++;
                    item.InsertedCount++;

                    var prizeEntities = MapSportteryPrizegrades(draw, entity.Id);
                    if (prizeEntities.Count > 0)
                    {
                        await _prizeRepo.InsertAsync(prizeEntities);
                        existingPrizeIds.Add(entity.Id);
                    }

                    if (isInitial && !request.FullHistory &&
                        string.Compare(drawDate, initialCutoff, StringComparison.Ordinal) < 0)
                    {
                        reachedOlderThanEffectiveRule = true;
                    }
                    else if (request.FullHistory &&
                        string.Compare(drawDate, game.HistoryStartDate, StringComparison.Ordinal) < 0)
                    {
                        reachedOlderThanEffectiveRule = true;
                    }
                }

                if (dto.Value != null && pageNo >= dto.Value.Pages)
                {
                    break;
                }

                if (!request.FullHistory && !isInitial && pageInserted == 0 && pagePrizeBackfilled == 0)
                {
                    break;
                }

                if (reachedOlderThanEffectiveRule)
                {
                    break;
                }
            }

            await PopulateLatestAsync(game.LotteryName, item);
            if (item.InsertedCount == 0 && item.PrizeUpdatedCount == 0 && item.FetchedCount > 0)
            {
                item.Status = "NoNewData";
            }
        }
        catch (Exception ex)
        {
            item.Status = "Failed";
            item.ErrorMessage = ex.Message;
            _logger.LogError(ex, "同步体彩 {LotteryName} 失败（触发方式：{TriggerType}）", game.LotteryName, triggerType);
        }
        finally
        {
            sw.Stop();
            item.DurationMs = sw.ElapsedMilliseconds;
        }

        return item;
    }

    private async Task<LotterySyncItemResultDto> SyncHkjcGameAsync(
        GameDefinition game,
        LotterySyncRequestDto request,
        string triggerType)
    {
        var sw = Stopwatch.StartNew();
        var item = new LotterySyncItemResultDto
        {
            LotteryName = game.LotteryName,
            Source = game.Source,
            Status = "Success"
        };

        try
        {
            var existingCodes = (await _resultReadOnly.GetQueryable()
                    .Where(r => r.Name == game.LotteryName)
                    .Select(r => r.Code)
                    .ToListAsync())
                .Where(c => !string.IsNullOrEmpty(c))
                .Select(c => c!)
                .ToHashSet(StringComparer.Ordinal);

            bool isInitial = existingCodes.Count == 0;
            var batches = new List<object>();

            if (!isInitial && !request.FullHistory)
            {
                batches.Add(new { lastNDraw = 20, startDate = (string?)null, endDate = (string?)null, drawType = "All" });
            }
            else
            {
                var today = _timeProvider.GetLocalNow().DateTime.Date;
                var minDate = request.FullHistory
                    ? DateTime.ParseExact(game.HistoryStartDate, "yyyy-MM-dd", CultureInfo.InvariantCulture)
                    : today.AddYears(-3);
                int maxQuarters = request.MaxPagesPerLottery.HasValue && request.MaxPagesPerLottery.Value > 0
                    ? Math.Min(request.MaxPagesPerLottery.Value, 80)
                    : (request.FullHistory ? 60 : 12);

                var end = today;
                for (int i = 0; i < maxQuarters && end >= minDate; i++)
                {
                    var start = end.AddDays(-89);
                    if (start < minDate) start = minDate;
                    batches.Add(new
                    {
                        lastNDraw = (int?)null,
                        startDate = start.ToString("yyyyMMdd"),
                        endDate = end.ToString("yyyyMMdd"),
                        drawType = "All"
                    });
                    end = start.AddDays(-1);
                }
            }

            foreach (var variables in batches)
            {
                var draws = await FetchHkjcDrawsAsync(variables);
                if (draws.Count == 0) continue;

                item.FetchedCount += draws.Count;
                foreach (var draw in draws)
                {
                    var code = draw.Id?.Trim();
                    if (string.IsNullOrWhiteSpace(code) || existingCodes.Contains(code))
                    {
                        continue;
                    }
                    // 仅写入已开奖出结果的期次
                    if (draw.DrawResult?.DrawnNo == null || draw.DrawResult.DrawnNo.Count == 0)
                    {
                        continue;
                    }

                    var entity = MapHkjcDrawToEntity(draw);
                    entity.Id = await _resultRepo.InsertReturnIdAsync(entity);
                    existingCodes.Add(code);
                    item.InsertedCount++;

                    var prizes = MapHkjcPrizegrades(draw, entity.Id);
                    if (prizes.Count > 0)
                    {
                        await _prizeRepo.InsertAsync(prizes);
                    }
                }
            }

            await PopulateLatestAsync(game.LotteryName, item);
            if (item.InsertedCount == 0 && item.FetchedCount > 0)
            {
                item.Status = "NoNewData";
            }
        }
        catch (Exception ex)
        {
            item.Status = "Failed";
            item.ErrorMessage = ex.Message;
            _logger.LogError(ex, "同步香港六合彩失败（触发方式：{TriggerType}）", triggerType);
        }
        finally
        {
            sw.Stop();
            item.DurationMs = sw.ElapsedMilliseconds;
        }

        return item;
    }

    private const string HkjcMarkSixQuery = """
        query marksixResult($lastNDraw: Int, $startDate: String, $endDate: String, $drawType: LotteryDrawType) {
          lotteryDraws(
            lastNDraw: $lastNDraw
            startDate: $startDate
            endDate: $endDate
            drawType: $drawType
          ) {
            id
            year
            no
            openDate
            closeDate
            drawDate
            status
            snowballCode
            snowballName_en
            snowballName_ch
            lotteryPool {
              sell
              status
              totalInvestment
              jackpot
              unitBet
              estimatedPrize
              derivedFirstPrizeDiv
              lotteryPrizes {
                type
                winningUnit
                dividend
              }
            }
            drawResult {
              drawnNo
              xDrawnNo
            }
          }
        }
        """;

    private async Task<List<HkjcDrawItemDto>> FetchHkjcDrawsAsync(object variables)
    {
        var url = _configuration["LotteryProxy:HkjcUrl"] ?? LotteryConst.HKJC_GRAPHQL_URL;
        var payload = JsonSerializer.Serialize(new
        {
            operationName = "marksixResult",
            variables,
            query = HkjcMarkSixQuery
        });

        const int maxRetries = 3;
        for (int attempt = 1; attempt <= maxRetries; attempt++)
        {
            try
            {
                using var client = _httpClientFactory.CreateClient();
                client.Timeout = TimeSpan.FromSeconds(30);
                using var req = new HttpRequestMessage(HttpMethod.Post, url)
                {
                    Content = new StringContent(payload, Encoding.UTF8, "application/json")
                };
                req.Headers.Add("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36");
                req.Headers.Add("Origin", "https://bet.hkjc.com");
                req.Headers.Add("Referer", "https://bet.hkjc.com/");
                req.Headers.Add("Accept-Encoding", "gzip");

                using var resp = await client.SendAsync(req);
                var rawBytes = await resp.Content.ReadAsByteArrayAsync();
                if (!resp.IsSuccessStatusCode)
                {
                    throw new HttpRequestException($"HKJC GraphQL 请求失败：HTTP {(int)resp.StatusCode}");
                }

                // HKJC 接口常强制返回 GZip 压缩体，按魔数自动解压以兼容不同 HttpClient 配置
                string body;
                bool isGzip = rawBytes.Length >= 2 && rawBytes[0] == 0x1F && rawBytes[1] == 0x8B;
                if (isGzip)
                {
                    using var ms = new MemoryStream(rawBytes);
                    using var gz = new GZipStream(ms, CompressionMode.Decompress);
                    using var sr = new StreamReader(gz, Encoding.UTF8);
                    body = await sr.ReadToEndAsync();
                }
                else
                {
                    body = Encoding.UTF8.GetString(rawBytes);
                }

                var parsed = JsonSerializer.Deserialize<HkjcGraphQlResponseDto>(body);
                return parsed?.Data?.LotteryDraws ?? [];
            }
            catch when (attempt < maxRetries)
            {
                await Task.Delay(TimeSpan.FromSeconds(2 * attempt));
            }
        }

        throw new InvalidOperationException($"HKJC GraphQL 接口重试 {maxRetries} 次后仍失败");
    }

    /// <summary>
    /// 将香港六合彩单期数据标准化为 AppLotteryResult（金额保留港币 HKD 原值）
    /// </summary>
    public static LotteryResult MapHkjcDrawToEntity(HkjcDrawItemDto draw)
    {
        var isoDate = !string.IsNullOrWhiteSpace(draw.DrawDate) && draw.DrawDate.Length >= 10
            ? draw.DrawDate[..10]
            : string.Empty;
        var weekChar = FormatChineseWeekday(isoDate);
        var formattedDate = string.IsNullOrEmpty(weekChar) ? isoDate : $"{isoDate}({weekChar})";

        var drawn = draw.DrawResult?.DrawnNo ?? [];
        var red = string.Join(",", drawn.OrderBy(n => n).Select(n => n.ToString("D2")));
        var blue = draw.DrawResult != null && draw.DrawResult.XDrawnNo > 0
            ? draw.DrawResult.XDrawnNo.ToString("D2")
            : string.Empty;

        var pool = draw.LotteryPool;
        var poolMoney = !string.IsNullOrWhiteSpace(pool?.DerivedFirstPrizeDiv)
            ? pool!.DerivedFirstPrizeDiv!
            : (pool?.Jackpot ?? string.Empty);

        return new LotteryResult
        {
            Name = LotteryConst.HK_MARKSIX,
            Code = draw.Id?.Trim(),
            Date = formattedDate,
            Week = weekChar,
            Red = red,
            Blue = blue,
            Blue2 = string.Empty,
            Sales = StripCommas(pool?.TotalInvestment),
            PoolMoney = StripCommas(poolMoney),
            Content = draw.SnowballNameCh ?? string.Empty,
            AddMoney = string.Empty,
            AddMoney2 = string.Empty,
            Msg = string.Empty,
            Z2Add = string.Empty,
            M2Add = string.Empty,
            ConcurrencyStamp = Guid.NewGuid().ToString("N")
        };
    }

    /// <summary>
    /// 将香港六合彩 lotteryPrizes 映射为 AppLotteryPrizegrades（金额为 10 港元原币派彩）
    /// </summary>
    public static List<LotteryPrizegrades> MapHkjcPrizegrades(HkjcDrawItemDto draw, long lotteryResultId)
    {
        var list = new List<LotteryPrizegrades>();
        var prizes = draw.LotteryPool?.LotteryPrizes;
        if (prizes == null) return list;

        foreach (var p in prizes)
        {
            if (p.Type <= 0) continue;
            list.Add(new LotteryPrizegrades
            {
                LotteryResultId = lotteryResultId,
                Type = p.Type.ToString(CultureInfo.InvariantCulture),
                TypeNum = p.WinningUnit.ToString(CultureInfo.InvariantCulture),
                TypeMoney = NormalizeNumericString(p.Dividend),
                ConcurrencyStamp = Guid.NewGuid().ToString("N")
            });
        }

        return list;
    }

    private async Task PopulateLatestAsync(string lotteryName, LotterySyncItemResultDto item)
    {
        var latest = await _resultReadOnly.GetQueryable()
            .Where(r => r.Name == lotteryName)
            .OrderByDescending(r => r.Code)
            .Select(r => new { r.Code, r.Date })
            .FirstAsync();
        item.LatestCode = latest?.Code;
        item.LatestDate = latest?.Date;
    }

    private async Task TryWriteSyncLogAsync(LotterySyncItemResultDto item, string triggerType)
    {
        try
        {
            var log = new LotterySyncLog
            {
                LotteryName = item.LotteryName,
                Source = item.Source,
                TriggerType = triggerType,
                Status = item.Status,
                FetchedCount = item.FetchedCount,
                InsertedCount = item.InsertedCount,
                PrizeUpdatedCount = item.PrizeUpdatedCount,
                LatestCode = item.LatestCode,
                LatestDate = item.LatestDate,
                DurationMs = item.DurationMs,
                ErrorMessage = item.ErrorMessage,
                CreationTime = _timeProvider.GetLocalNow().DateTime,
                ConcurrencyStamp = Guid.NewGuid().ToString("N")
            };
            await _syncLogRepo.InsertAsync(log);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "写入 AppLotterySyncLog 失败（{LotteryName}）", item.LotteryName);
        }
    }

    private async Task<LotteryInputDto> FetchCwlPageAsync(string apiCode, string dayStart, string dayEnd, int pageNo)
    {
        string proxyServerUrl = LotteryConst.GetLotteryProxyUrl(_configuration).TrimEnd('/');
        string requestUrl = $"{proxyServerUrl}/api/proxy/lottery/findDrawNotice?name={apiCode}&dayStart={dayStart}&dayEnd={dayEnd}&pageNo={pageNo}&pageSize=30&week=&systemType=PC";

        using var client = _httpClientFactory.CreateClient();
        client.Timeout = TimeSpan.FromSeconds(45);

        using var req = new HttpRequestMessage(HttpMethod.Get, requestUrl);
        string? proxyToken = await LotteryConst.GetLotteryProxyTokenAsync(_configRepo);
        if (!string.IsNullOrEmpty(proxyToken))
        {
            req.Headers.Add("X-Proxy-Token", proxyToken);
        }

        using var resp = await client.SendAsync(req);
        var body = await resp.Content.ReadAsStringAsync();
        if (!resp.IsSuccessStatusCode)
        {
            throw new HttpRequestException($"CWL 代理请求失败：HTTP {(int)resp.StatusCode}，{Truncate(body, 200)}");
        }

        return JsonSerializer.Deserialize<LotteryInputDto>(body) ?? new LotteryInputDto();
    }

    private async Task<SportteryHistoryResponseDto> FetchSportteryPageAsync(string gameNo, int pageNo, int pageSize)
    {
        var query = $"gameNo={gameNo}&provinceId=0&pageSize={pageSize}&isVerify=1&pageNo={pageNo}";
        var configuredProxy = _configuration[LotteryConst.LOTTERY_PROXY_URL_KEY];

        // 显式配置了代理时优先走代理（支持容器部署统一出口），若代理未实现体彩路由或不可用则自动回退直连
        if (!string.IsNullOrWhiteSpace(configuredProxy))
        {
            try
            {
                var proxyUrl = $"{configuredProxy.TrimEnd('/')}/api/proxy/sporttery/getHistoryPageList?{query}";
                using var proxyClient = _httpClientFactory.CreateClient();
                proxyClient.Timeout = TimeSpan.FromSeconds(30);
                using var proxyReq = new HttpRequestMessage(HttpMethod.Get, proxyUrl);
                string? proxyToken = await LotteryConst.GetLotteryProxyTokenAsync(_configRepo);
                if (!string.IsNullOrEmpty(proxyToken))
                {
                    proxyReq.Headers.Add("X-Proxy-Token", proxyToken);
                }

                using var proxyResp = await proxyClient.SendAsync(proxyReq);
                if (proxyResp.IsSuccessStatusCode)
                {
                    var body = await proxyResp.Content.ReadAsStringAsync();
                    return ParseSportteryResponse(body);
                }

                if (proxyResp.StatusCode != HttpStatusCode.NotFound)
                {
                    _logger.LogWarning("体彩代理请求返回 HTTP {StatusCode}，回退直连官方接口", (int)proxyResp.StatusCode);
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "体彩代理不可用，回退直连官方接口");
            }
        }

        var directBaseUrl = (_configuration["LotteryProxy:SportteryUrl"] ?? LotteryConst.SPORTTERY_API_BASE_URL).TrimEnd('/');
        var directUrl = $"{directBaseUrl}/gateway/lottery/getHistoryPageListV1.qry?{query}";

        const int maxRetries = 3;
        for (int attempt = 1; attempt <= maxRetries; attempt++)
        {
            try
            {
                using var client = _httpClientFactory.CreateClient();
                client.Timeout = TimeSpan.FromSeconds(30);
                using var req = new HttpRequestMessage(HttpMethod.Get, directUrl);
                req.Headers.Add("User-Agent", "Mozilla/5.0 (X11; Linux x86_64; rv:102.0) Gecko/20100101 Firefox/102.0");
                req.Headers.Add("Accept", "application/json, text/plain, */*");
                req.Headers.Add("Referer", "https://static.sporttery.cn/");

                using var resp = await client.SendAsync(req);
                var body = await resp.Content.ReadAsStringAsync();
                if (!resp.IsSuccessStatusCode)
                {
                    throw new HttpRequestException($"体彩官方接口请求失败：HTTP {(int)resp.StatusCode}，{Truncate(body, 200)}");
                }

                return ParseSportteryResponse(body);
            }
            catch when (attempt < maxRetries)
            {
                await Task.Delay(TimeSpan.FromSeconds(2 * attempt));
            }
        }

        throw new InvalidOperationException($"体彩官方接口重试 {maxRetries} 次后仍失败");
    }

    private static SportteryHistoryResponseDto ParseSportteryResponse(string body)
    {
        var dto = JsonSerializer.Deserialize<SportteryHistoryResponseDto>(body);
        if (dto == null || !dto.Success)
        {
            throw new InvalidOperationException($"体彩响应异常：{dto?.ErrorMessage ?? "空响应"}");
        }
        return dto;
    }

    /// <summary>
    /// 将体彩单期开奖数据标准化为 AppLotteryResult 实体（保持与福彩表结构完全统一）
    /// </summary>
    public static LotteryResult MapSportteryDrawToEntity(string lotteryName, SportteryDrawItemDto draw)
    {
        var drawDate = draw.LotteryDrawTime?.Trim() ?? string.Empty;
        var weekChar = FormatChineseWeekday(drawDate);
        var formattedDate = string.IsNullOrEmpty(weekChar) ? drawDate : $"{drawDate}({weekChar})";

        var balls = (draw.LotteryDrawResult ?? string.Empty)
            .Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        string red;
        string blue;
        if (lotteryName == LotteryConst.DLT && balls.Length >= 7)
        {
            red = string.Join(",", balls.Take(5));
            blue = string.Join(",", balls.Skip(5));
        }
        else if (lotteryName == LotteryConst.QXC && balls.Length >= 7)
        {
            red = string.Join(",", balls.Take(6));
            blue = balls[6];
        }
        else
        {
            red = string.Join(",", balls);
            blue = string.Empty;
        }

        return new LotteryResult
        {
            Name = lotteryName,
            Code = draw.LotteryDrawNum?.Trim(),
            Date = formattedDate,
            Week = weekChar,
            Red = red,
            Blue = blue,
            Blue2 = string.Empty,
            Sales = StripCommas(draw.TotalSaleAmount),
            PoolMoney = StripCommas(draw.PoolBalanceAfterdraw),
            Content = string.Empty,
            AddMoney = string.Empty,
            AddMoney2 = string.Empty,
            Msg = string.Empty,
            Z2Add = string.Empty,
            M2Add = string.Empty,
            ConcurrencyStamp = Guid.NewGuid().ToString("N")
        };
    }

    /// <summary>
    /// 将体彩 prizeLevelList 标准化为 AppLotteryPrizegrades 实体列表
    /// </summary>
    public static List<LotteryPrizegrades> MapSportteryPrizegrades(SportteryDrawItemDto draw, long lotteryResultId)
    {
        var list = new List<LotteryPrizegrades>();
        if (draw.PrizeLevelList == null) return list;

        foreach (var p in draw.PrizeLevelList)
        {
            var type = NormalizeSportteryPrizeType(p.PrizeLevel, p.Group);
            if (string.IsNullOrEmpty(type)) continue;

            var rawMoney = p.StakeAmountFormat;
            if (string.IsNullOrWhiteSpace(rawMoney) || rawMoney == "-1" || rawMoney == "---")
            {
                rawMoney = p.StakeAmount;
            }
            var money = NormalizeNumericString(rawMoney);
            var count = NormalizeNumericString(p.StakeCount);

            list.Add(new LotteryPrizegrades
            {
                LotteryResultId = lotteryResultId,
                Type = type,
                TypeNum = count,
                TypeMoney = money,
                ConcurrencyStamp = Guid.NewGuid().ToString("N")
            });
        }

        return list;
    }

    /// <summary>
    /// 标准化体彩奖级名称为统一 Type 编码，避免派奖档位污染常规统计
    /// </summary>
    public static string NormalizeSportteryPrizeType(string? prizeLevel, string? group)
    {
        var text = (prizeLevel ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(text))
        {
            return group?.Trim() ?? string.Empty;
        }

        bool isPromo = text.Contains("派奖", StringComparison.Ordinal);
        bool isAdd = text.Contains("追加", StringComparison.Ordinal);

        string baseCode = text switch
        {
            var s when s.StartsWith("一等奖", StringComparison.Ordinal) => "1",
            var s when s.StartsWith("二等奖", StringComparison.Ordinal) => "2",
            var s when s.StartsWith("三等奖", StringComparison.Ordinal) => "3",
            var s when s.StartsWith("四等奖", StringComparison.Ordinal) => "4",
            var s when s.StartsWith("五等奖", StringComparison.Ordinal) => "5",
            var s when s.StartsWith("六等奖", StringComparison.Ordinal) => "6",
            var s when s.StartsWith("七等奖", StringComparison.Ordinal) => "7",
            var s when s.StartsWith("八等奖", StringComparison.Ordinal) => "8",
            var s when s.StartsWith("九等奖", StringComparison.Ordinal) => "9",
            _ => text
        };

        if (isAdd) baseCode += "_add";
        if (isPromo) baseCode += "_promo";
        return baseCode;
    }

    public static string ExtractIsoDate(string? dateText)
    {
        if (string.IsNullOrWhiteSpace(dateText)) return string.Empty;
        var idx = dateText.IndexOf('(');
        var raw = idx > 0 ? dateText[..idx] : dateText;
        return raw.Trim();
    }

    private static string FormatChineseWeekday(string isoDate)
    {
        if (DateTime.TryParseExact(isoDate, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt))
        {
            return "日一二三四五六"[(int)dt.DayOfWeek].ToString();
        }
        return string.Empty;
    }

    private static string StripCommas(string? input)
    {
        if (string.IsNullOrWhiteSpace(input)) return string.Empty;
        return input.Replace(",", string.Empty).Trim();
    }

    private static string NormalizeNumericString(string? input)
    {
        var cleaned = StripCommas(input);
        if (string.IsNullOrEmpty(cleaned) || cleaned == "---" || cleaned == "-1" || cleaned == "--")
        {
            return "0";
        }
        return cleaned;
    }

    private static int ResolveMaxPages(LotterySyncRequestDto request, int defaultIncremental, int defaultFull)
    {
        if (request.MaxPagesPerLottery.HasValue && request.MaxPagesPerLottery.Value > 0)
        {
            return Math.Min(request.MaxPagesPerLottery.Value, 250);
        }
        return request.FullHistory ? defaultFull : defaultIncremental;
    }

    private static string Truncate(string text, int maxLength)
    {
        if (string.IsNullOrEmpty(text) || text.Length <= maxLength) return text;
        return text[..maxLength];
    }
}
