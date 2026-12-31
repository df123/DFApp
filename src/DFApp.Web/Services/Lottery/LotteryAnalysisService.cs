using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;
using DFApp.Lottery;
using DFApp.Web.Data;
using DFApp.Web.DTOs.Lottery;
using DFApp.Web.DTOs.Lottery.Analysis;
using DFApp.Web.Services.Lottery.Analysis;
using Microsoft.Extensions.Caching.Memory;

namespace DFApp.Web.Services.Lottery;

/// <summary>
/// 彩票高奖金概率与历史实际派奖分析服务（全局只读共享数据，支持短缓存）
/// </summary>
public class LotteryAnalysisService
{
    private readonly ISqlSugarReadOnlyRepository<LotteryResult, long> _resultReadOnly;
    private readonly ISqlSugarReadOnlyRepository<LotteryPrizegrades, long> _prizeReadOnly;
    private readonly LotteryProbabilityEngine _engine;
    private readonly LotteryDataSyncService _syncService;
    private readonly IMemoryCache _cache;
    private readonly TimeProvider _timeProvider;
    private readonly IHttpClientFactory? _httpClientFactory;

    public LotteryAnalysisService(
        ISqlSugarReadOnlyRepository<LotteryResult, long> resultReadOnly,
        ISqlSugarReadOnlyRepository<LotteryPrizegrades, long> prizeReadOnly,
        LotteryProbabilityEngine engine,
        LotteryDataSyncService syncService,
        IMemoryCache cache,
        TimeProvider? timeProvider = null,
        IHttpClientFactory? httpClientFactory = null)
    {
        _resultReadOnly = resultReadOnly;
        _prizeReadOnly = prizeReadOnly;
        _engine = engine;
        _syncService = syncService;
        _cache = cache;
        _timeProvider = timeProvider ?? TimeProvider.System;
        _httpClientFactory = httpClientFactory;
    }

    public async Task<LotteryComparisonResponseDto> CompareAsync(
        decimal budget = 100m,
        string window = "currentRule",
        string basis = "historicalMean",
        decimal minTopPrize = 0m,
        decimal? hkdToCnyRate = null)
    {
        var normalizedWindow = NormalizeWindow(window);
        var normalizedBasis = LotteryProbabilityEngine.NormalizeBasis(basis);
        var (rate, source) = await ResolveHkdToCnyRateAsync(hkdToCnyRate);
        var drawsByGame = await LoadDrawsByGameAsync(normalizedWindow);
        return _engine.Compare(budget, normalizedWindow, normalizedBasis, minTopPrize, drawsByGame, rate, source);
    }

    public async Task<LotteryHistoryPayoutResponseDto> GetHistoryPayoutsAsync(
        string lotteryName,
        string window = "currentRule",
        decimal? hkdToCnyRate = null)
    {
        var normalizedWindow = NormalizeWindow(window);
        var name = string.IsNullOrWhiteSpace(lotteryName) ? LotteryConst.SSQ : lotteryName.Trim();
        var (rate, _) = await ResolveHkdToCnyRateAsync(hkdToCnyRate);
        var drawsByGame = await LoadDrawsByGameAsync(normalizedWindow);
        drawsByGame.TryGetValue(name, out var draws);
        return _engine.BuildHistoryPayouts(name, normalizedWindow, draws ?? [], rate);
    }

    public async Task<BudgetCurveResponseDto> GetBudgetCurveAsync(
        string window = "currentRule",
        string basis = "historicalMean",
        decimal minTopPrize = 0m,
        decimal? hkdToCnyRate = null)
    {
        var normalizedWindow = NormalizeWindow(window);
        var normalizedBasis = LotteryProbabilityEngine.NormalizeBasis(basis);
        var (rate, source) = await ResolveHkdToCnyRateAsync(hkdToCnyRate);
        var drawsByGame = await LoadDrawsByGameAsync(normalizedWindow);
        return _engine.BuildBudgetCurve(normalizedWindow, normalizedBasis, minTopPrize, drawsByGame, rate, source);
    }

    private async Task<(decimal Rate, string Source)> ResolveHkdToCnyRateAsync(decimal? overrideRate)
    {
        if (overrideRate.HasValue && overrideRate.Value > 0m)
        {
            return (Math.Round(overrideRate.Value, 6), "Override");
        }

        const string fxCacheKey = "lottery-analysis:fx:hkd-cny";
        if (_cache.TryGetValue<(decimal Rate, string Source)>(fxCacheKey, out var cached) && cached.Rate > 0m)
        {
            return cached;
        }

        if (_httpClientFactory != null)
        {
            try
            {
                using var client = _httpClientFactory.CreateClient();
                client.Timeout = TimeSpan.FromSeconds(5);
                using var resp = await client.GetAsync(LotteryConst.HKD_FX_API_URL);
                if (resp.IsSuccessStatusCode)
                {
                    var body = await resp.Content.ReadAsStringAsync();
                    using var doc = JsonDocument.Parse(body);
                    if (doc.RootElement.TryGetProperty("rates", out var rates) &&
                        rates.TryGetProperty("CNY", out var cny) &&
                        cny.TryGetDecimal(out var liveRate) &&
                        liveRate > 0.1m && liveRate < 5m)
                    {
                        var val = (Math.Round(liveRate, 6), "Live");
                        _cache.Set(fxCacheKey, val, TimeSpan.FromHours(12));
                        return val;
                    }
                }
            }
            catch
            {
                // 网络异常时优雅回退默认汇率
            }
        }

        return (LotteryConst.DEFAULT_HKD_TO_CNY_RATE, "Fallback");
    }

    public Task<LotteryDataStatusDto> GetDataStatusAsync()
    {
        return _syncService.GetDataStatusAsync();
    }

    public Task<LotterySyncSummaryDto> SyncDataAsync(LotterySyncRequestDto request)
    {
        return _syncService.SyncManualAsync(request ?? new LotterySyncRequestDto());
    }

    private async Task<Dictionary<string, List<DrawSnapshot>>> LoadDrawsByGameAsync(string window)
    {
        var cacheKey = $"lottery-analysis:snapshots:{window}:v{LotteryDataSyncService.CacheVersion}";
        if (_cache.TryGetValue<Dictionary<string, List<DrawSnapshot>>>(cacheKey, out var cached) && cached != null)
        {
            return cached;
        }

        var results = await _resultReadOnly.GetQueryable()
            .Select(r => new { r.Id, r.Name, r.Code, r.Date, r.PoolMoney })
            .ToListAsync();

        var now = _timeProvider.GetLocalNow().DateTime;
        string? windowCutoff = window switch
        {
            "recent1y" => now.AddYears(-1).ToString("yyyy-MM-dd"),
            "recent3y" => now.AddYears(-3).ToString("yyyy-MM-dd"),
            _ => null
        };

        var ruleDates = LotteryDataSyncService.SupportedGames
            .ToDictionary(g => g.LotteryName, g => g.RuleEffectiveDate, StringComparer.Ordinal);

        var filteredResults = results
            .Where(r => !string.IsNullOrEmpty(r.Name) && ruleDates.ContainsKey(r.Name!))
            .Select(r => new
            {
                r.Id,
                Name = r.Name!,
                Code = r.Code ?? string.Empty,
                IsoDate = LotteryDataSyncService.ExtractIsoDate(r.Date),
                RawDate = r.Date ?? string.Empty,
                PoolMoney = ParseDecimal(r.PoolMoney)
            })
            .Where(r =>
            {
                if (window == "all") return true;
                if (window == "currentRule")
                {
                    return string.Compare(r.IsoDate, ruleDates[r.Name], StringComparison.Ordinal) >= 0;
                }
                return windowCutoff == null || string.Compare(r.IsoDate, windowCutoff, StringComparison.Ordinal) >= 0;
            })
            .ToList();

        var resultIds = filteredResults.Select(r => r.Id).ToList();
        var prizeMap = new Dictionary<long, Dictionary<string, (int Count, decimal Money)>>();

        if (resultIds.Count > 0)
        {
            // 分批查询奖级以防 SQLite 参数数量超限
            const int batchSize = 900;
            for (int i = 0; i < resultIds.Count; i += batchSize)
            {
                var batch = resultIds.Skip(i).Take(batchSize).ToList();
                var prizes = await _prizeReadOnly.GetQueryable()
                    .Where(p => batch.Contains(p.LotteryResultId))
                    .Select(p => new { p.LotteryResultId, p.Type, p.TypeNum, p.TypeMoney })
                    .ToListAsync();

                foreach (var p in prizes)
                {
                    if (string.IsNullOrWhiteSpace(p.Type)) continue;
                    if (!prizeMap.TryGetValue(p.LotteryResultId, out var inner))
                    {
                        inner = new Dictionary<string, (int, decimal)>(StringComparer.OrdinalIgnoreCase);
                        prizeMap[p.LotteryResultId] = inner;
                    }

                    int count = ParseInt(p.TypeNum);
                    decimal money = ParseDecimal(p.TypeMoney);
                    inner[p.Type.Trim()] = (count, money);
                }
            }
        }

        var dict = new Dictionary<string, List<DrawSnapshot>>(StringComparer.Ordinal);
        foreach (var r in filteredResults)
        {
            if (!dict.TryGetValue(r.Name, out var list))
            {
                list = [];
                dict[r.Name] = list;
            }
            prizeMap.TryGetValue(r.Id, out var inner);
            list.Add(new DrawSnapshot(
                r.Id,
                r.Name,
                r.Code,
                r.IsoDate,
                r.RawDate,
                r.PoolMoney,
                inner ?? new Dictionary<string, (int, decimal)>()));
        }

        _cache.Set(cacheKey, dict, TimeSpan.FromMinutes(5));
        return dict;
    }

    private static string NormalizeWindow(string? window) => window?.Trim() switch
    {
        "recent1y" => "recent1y",
        "recent3y" => "recent3y",
        "all" => "all",
        _ => "currentRule"
    };

    private static decimal ParseDecimal(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return 0m;
        var clean = raw.Replace(",", string.Empty).Trim();
        return decimal.TryParse(clean, NumberStyles.Any, CultureInfo.InvariantCulture, out var val) ? val : 0m;
    }

    private static int ParseInt(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return 0;
        var clean = raw.Replace(",", string.Empty).Trim();
        return int.TryParse(clean, NumberStyles.Integer, CultureInfo.InvariantCulture, out var val) ? val : 0;
    }
}
