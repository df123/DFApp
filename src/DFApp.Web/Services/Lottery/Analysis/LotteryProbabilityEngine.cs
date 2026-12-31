using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using DFApp.Web.DTOs.Lottery;
using DFApp.Web.DTOs.Lottery.Analysis;

namespace DFApp.Web.Services.Lottery.Analysis;

/// <summary>
/// 标准化单期开奖与奖级内存快照（供概率与派奖分析高速计算）
/// </summary>
public sealed record DrawSnapshot(
    long Id,
    string Name,
    string Code,
    string IsoDate,
    string RawDate,
    decimal PoolMoney,
    IReadOnlyDictionary<string, (int Count, decimal Money)> Prizegrades);

/// <summary>
/// 彩票组合概率与头奖期望回报效率分析引擎（无状态，可单元测试）
/// </summary>
public class LotteryProbabilityEngine
{
    public const decimal MillionScale = 1_000_000m;

    /// <summary>
    /// 独立随机选号假设下“至少命中一次”概率计算：1 - (1 - p)^trials（高精度防下溢）
    /// </summary>
    public static double ComputeAtLeastOneProbability(double p, long trials)
    {
        if (trials <= 0 || p <= 0d) return 0d;
        if (p >= 1d) return 1d;

        double log1mp = Log1p(-p);
        double x = trials * log1mp;
        if (x < -745d) return 1d;
        double result = -Expm1(x);
        if (result < 0d) return 0d;
        if (result > 1d) return 1d;
        return result;
    }

    private static double Log1p(double x)
    {
        if (Math.Abs(x) < 1e-4)
        {
            return x - (x * x) / 2.0 + (x * x * x) / 3.0 - (x * x * x * x) / 4.0;
        }
        return Math.Log(1.0 + x);
    }

    private static double Expm1(double x)
    {
        if (Math.Abs(x) < 1e-5)
        {
            return x + (x * x) / 2.0 + (x * x * x) / 6.0 + (x * x * x * x) / 24.0;
        }
        return Math.Exp(x) - 1.0;
    }

    /// <summary>
    /// 标准化头奖金额口径参数（默认历史实派均值，以符合数学期望定义）
    /// </summary>
    public static string NormalizeBasis(string? basis) => basis?.Trim().ToLowerInvariant() switch
    {
        "historicalmedian" or "median" => "historicalMedian",
        "historicalmax" or "max" => "historicalMax",
        "theoreticalcap" or "theoretical" or "cap" => "theoreticalCap",
        _ => "historicalMean"
    };

    /// <summary>
    /// 执行跨彩种各自最高奖概率与头奖期望回报效率对比（同时输出均值主排名与中位辅排名）
    /// </summary>
    public LotteryComparisonResponseDto Compare(
        decimal budget,
        string window,
        string basis,
        decimal minTopPrize,
        IReadOnlyDictionary<string, List<DrawSnapshot>> drawsByGame,
        decimal hkdToCnyRate = LotteryConst.DEFAULT_HKD_TO_CNY_RATE,
        string hkdRateSource = "Fallback")
    {
        if (budget < 2m) budget = 2m;
        if (minTopPrize < 0m) minTopPrize = 0m;
        if (hkdToCnyRate <= 0m) hkdToCnyRate = LotteryConst.DEFAULT_HKD_TO_CNY_RATE;
        var normalizedBasis = NormalizeBasis(basis);

        var rows = new List<PlayComparisonRowDto>();
        var fallbackGames = new List<string>();

        foreach (var play in LotteryRuleCatalog.Plays)
        {
            drawsByGame.TryGetValue(play.LotteryName, out var draws);
            draws ??= [];

            var (row, usedFallback) = EvaluatePlay(play, draws, budget, normalizedBasis, hkdToCnyRate);
            if (usedFallback && normalizedBasis != "theoreticalCap")
            {
                fallbackGames.Add(play.DisplayName);
            }

            if (minTopPrize > 0m && row.TopPrizeAmount < minTopPrize)
            {
                continue;
            }

            rows.Add(row);
        }

        // 当前口径归一化相对分（最高头奖期望回报效率 = 100 分，非中奖概率）
        double maxEff = rows.Count > 0 ? rows.Max(r => r.TopPrizeEfficiency) : 0d;
        double maxMeanEff = rows.Count > 0 ? rows.Max(r => r.MeanTopPrizeEfficiency) : 0d;
        double maxMedianEff = rows.Count > 0 ? rows.Max(r => r.MedianTopPrizeEfficiency) : 0d;

        foreach (var row in rows)
        {
            row.NormalizedScore = maxEff > 0d
                ? Math.Round(row.TopPrizeEfficiency / maxEff * 100.0, 2)
                : 0d;
            row.MeanNormalizedScore = maxMeanEff > 0d
                ? Math.Round(row.MeanTopPrizeEfficiency / maxMeanEff * 100.0, 2)
                : 0d;
            row.MedianNormalizedScore = maxMedianEff > 0d
                ? Math.Round(row.MedianTopPrizeEfficiency / maxMedianEff * 100.0, 2)
                : 0d;
        }

        // 填充均值排名（主数学期望排名）与中位数排名（典型回报辅助排名）
        var meanOrder = rows
            .OrderByDescending(r => r.MeanTopPrizeEfficiency)
            .ThenByDescending(r => r.HistoricalMeanTopPrize)
            .ToList();
        for (int i = 0; i < meanOrder.Count; i++)
        {
            meanOrder[i].MeanRank = i + 1;
        }

        var medianOrder = rows
            .OrderByDescending(r => r.MedianTopPrizeEfficiency)
            .ThenByDescending(r => r.HistoricalMedianTopPrize)
            .ToList();
        for (int i = 0; i < medianOrder.Count; i++)
        {
            medianOrder[i].MedianRank = i + 1;
        }

        rows = rows
            .OrderByDescending(r => r.NormalizedScore)
            .ThenByDescending(r => r.TopPrizeEfficiency)
            .ThenByDescending(r => r.TopPrizeAmount)
            .ToList();

        var highlights = new ComparisonHighlightsDto
        {
            BestNormalized = ToHighlight(rows.FirstOrDefault()),
            BestMillionPlusNormalized = ToHighlight(
                rows.Where(r => r.TopPrizeAmount >= MillionScale)
                    .OrderByDescending(r => r.NormalizedScore)
                    .ThenByDescending(r => r.TopPrizeEfficiency)
                    .FirstOrDefault()),
            HighestTopPrize = ToHighlight(
                rows.OrderByDescending(r => r.TopPrizeAmount)
                    .ThenByDescending(r => r.TopPrizeSingleBetProbability)
                    .FirstOrDefault()),
            HighestTopPrizeProbability = ToHighlight(
                rows.OrderByDescending(r => r.TopPrizeBudgetHitProbability)
                    .ThenByDescending(r => r.TopPrizeSingleBetProbability)
                    .FirstOrDefault())
        };

        var warnings = BuildWarnings(normalizedBasis, minTopPrize, fallbackGames);

        return new LotteryComparisonResponseDto
        {
            Budget = budget,
            Window = window,
            Basis = normalizedBasis,
            MinTopPrize = minTopPrize,
            HkdToCnyRate = hkdToCnyRate,
            HkdRateSource = hkdRateSource,
            Highlights = highlights,
            Plays = rows,
            RiskWarnings = warnings
        };
    }

    private static (PlayComparisonRowDto Row, bool UsedFallback) EvaluatePlay(
        LotteryPlayRule play,
        List<DrawSnapshot> draws,
        decimal budget,
        string basis,
        decimal hkdToCnyRate)
    {
        var topTier = play.HighTiers[0];
        var validMonies = new List<decimal>();
        int rollover = 0;

        foreach (var d in draws)
        {
            var (hasEffective, money, isRollover) = ResolveTierActualMoney(d, topTier);
            if (hasEffective && money > 0)
            {
                validMonies.Add(money);
            }
            else if (isRollover)
            {
                rollover++;
            }
        }
        validMonies.Sort();

        bool hasHistory = validMonies.Count > 0;
        bool isHkd = string.Equals(play.Currency, "HKD", StringComparison.OrdinalIgnoreCase);
        decimal fx = isHkd ? hkdToCnyRate : 1m;

        // 先在原币种下统计历史头奖，保证 E_top = p × V / c 不受汇率舍入误差影响
        decimal origTheoreticalCap = topTier.CapMoney ?? topTier.ReferenceMoney;
        decimal origHistMedian = hasHistory ? ComputePercentile(validMonies, 0.50) : topTier.ReferenceMoney;
        decimal origHistMean = hasHistory ? Math.Round(validMonies.Average(), 0) : topTier.ReferenceMoney;
        decimal origHistMax = hasHistory ? validMonies[^1] : origTheoreticalCap;

        decimal origTopPrize = basis switch
        {
            "historicalMedian" => origHistMedian,
            "historicalMax" => origHistMax,
            "theoreticalCap" => origTheoreticalCap,
            _ => origHistMean
        };

        decimal betCostCny = Math.Round(play.BetCost * fx, 4);
        decimal theoreticalCapCny = topTier.CapMoney.HasValue ? Math.Round(topTier.CapMoney.Value * fx, 0) : 0m;
        decimal histMedianCny = Math.Round(origHistMedian * fx, 0);
        decimal histMeanCny = Math.Round(origHistMean * fx, 0);
        decimal histMaxCny = Math.Round(origHistMax * fx, 0);
        decimal topPrizeCny = Math.Round(origTopPrize * fx, 0);

        var maxTickets = betCostCny > 0m ? (long)Math.Floor(budget / betCostCny) : 0L;
        double singleProb = topTier.ExactProbability;
        double oneInTickets = singleProb > 0d ? 1.0 / singleProb : 0d;
        double budgetProb = ComputeAtLeastOneProbability(singleProb, maxTickets);
        double oneInBudgets = budgetProb > 0d ? 1.0 / budgetProb : 0d;

        double? distinctProb = play.IsExclusiveTopPrize && maxTickets > 0
            ? Math.Min(1.0, maxTickets * singleProb)
            : null;

        // 同币种计算无量纲头奖期望回报效率 E_top，汇率天然抵消
        double topPrizeEfficiency = singleProb * (double)origTopPrize / (double)play.BetCost;
        double meanEfficiency = singleProb * (double)origHistMean / (double)play.BetCost;
        double medianEfficiency = singleProb * (double)origHistMedian / (double)play.BetCost;

        double scaleRatio = (double)topPrizeCny / (double)MillionScale;
        double millionIndex = budgetProb * scaleRatio;
        double millionReciprocal = millionIndex > 0d ? 1.0 / millionIndex : 0d;
        double expectedCostPerMillion = topPrizeEfficiency > 0d
            ? (double)MillionScale / topPrizeEfficiency
            : 0d;
        double shareOfReturn = play.TheoreticalReturnRate > 0d
            ? Math.Round(topPrizeEfficiency / play.TheoreticalReturnRate, 4)
            : 0d;

        var row = new PlayComparisonRowDto
        {
            PlayKey = play.PlayKey,
            LotteryName = play.LotteryName,
            DisplayName = play.DisplayName,
            Source = play.Source,
            Currency = play.Currency,
            OriginalBetCost = play.BetCost,
            OriginalTopPrizeAmount = origTopPrize,
            BetCost = betCostCny,
            MaxTicketsForBudget = maxTickets,
            TotalCombinationsText = play.TotalCombinations.ToString("N0", CultureInfo.InvariantCulture),
            RuleEffectiveDate = play.RuleEffectiveDate,
            SampleDraws = draws.Count,
            ValidTopPrizeDraws = validMonies.Count,
            RolloverTopPrizeDraws = rollover,
            RiskNote = play.RiskNote,

            TopPrizeTierName = topTier.Name,
            TopPrizeIsFixed = topTier.IsFixed,
            IsExclusiveTopPrize = play.IsExclusiveTopPrize,
            TopPrizeAmount = topPrizeCny,
            HistoricalMedianTopPrize = histMedianCny,
            HistoricalMeanTopPrize = histMeanCny,
            HistoricalMaxTopPrize = histMaxCny,
            TheoreticalCapTopPrize = theoreticalCapCny,
            TopPrizeSingleBetProbability = singleProb,
            TopPrizeOneInTickets = oneInTickets,
            TopPrizeBudgetHitProbability = budgetProb,
            TopPrizeOneInBudgets = oneInBudgets,
            TopPrizeDistinctBudgetProbability = distinctProb,

            TopPrizeEfficiency = topPrizeEfficiency,
            NormalizedScore = 0d,
            MillionEquivalentExpectationIndex = millionIndex,
            MillionEquivalentReciprocal = millionReciprocal,
            ExpectedCostPerMillionTopPrize = expectedCostPerMillion,
            TopPrizeShareOfReturn = shareOfReturn,

            MeanTopPrizeEfficiency = meanEfficiency,
            MedianTopPrizeEfficiency = medianEfficiency,

            TheoreticalReturnRate = play.TheoreticalReturnRate
        };

        return (row, !hasHistory);
    }

    private static PlayHighlightItemDto? ToHighlight(PlayComparisonRowDto? row)
    {
        if (row == null) return null;
        return new PlayHighlightItemDto
        {
            PlayKey = row.PlayKey,
            DisplayName = row.DisplayName,
            LotteryName = row.LotteryName,
            TopPrizeTierName = row.TopPrizeTierName,
            TopPrizeAmount = row.TopPrizeAmount,
            TopPrizeSingleBetProbability = row.TopPrizeSingleBetProbability,
            TopPrizeOneInTickets = row.TopPrizeOneInTickets,
            TopPrizeBudgetHitProbability = row.TopPrizeBudgetHitProbability,
            TopPrizeOneInBudgets = row.TopPrizeOneInBudgets,
            TopPrizeEfficiency = row.TopPrizeEfficiency,
            NormalizedScore = row.NormalizedScore,
            MillionEquivalentExpectationIndex = row.MillionEquivalentExpectationIndex,
            ExpectedCostPerMillionTopPrize = row.ExpectedCostPerMillionTopPrize
        };
    }

    private static List<string> BuildWarnings(string basis, decimal minTopPrize, List<string> fallbackGames)
    {
        var warnings = new List<string>();
        var basisLabel = basis switch
        {
            "historicalMedian" => "历史实派中位数（代表中奖时的典型头奖金额，适合作为稳健辅助参考）",
            "historicalMax" => "历史实派最高值（反映极端高奖池/派奖上限，不代表常态期望）",
            "theoreticalCap" => "官方理论封顶（按各玩法规则上限计算，未扣除限赔与销量波动）",
            _ => "历史实派均值（数学期望主口径，自动反映限赔摊薄与高奖池长尾）"
        };
        warnings.Add($"当前主口径：{basisLabel}。相对分 100 分仅代表头奖期望回报效率（E_top = p_top × V_top / c）最高，不代表中奖概率或整体返奖率 100%。");
        warnings.Add("预算命中概率采用独立随机选号模型 1-(1-p)^N（允许重复号码）；唯一头奖玩法若同盘不重复买 N 注，互斥精确概率为 min(1, N·p)。");

        if (minTopPrize > 0m)
        {
            warnings.Add($"已按头奖规模 ≥ {minTopPrize / 10_000m:0.##} 万元过滤，相对分已在筛选集合内重新以第 1 名为 100 分折算。");
        }

        if (fallbackGames.Count > 0)
        {
            warnings.Add($"以下玩法当前时间窗无有效头奖派奖样本，已回退官规参考金额：{string.Join("、", fallbackGames)}。");
        }

        return warnings;
    }

    /// <summary>
    /// 提取单期某奖级的真实派奖金额（兼容大乐透追加合并计算）
    /// </summary>
    public static (bool HasEffective, decimal Money, bool IsRollover) ResolveTierActualMoney(DrawSnapshot draw, LotteryTierRule tier)
    {
        if (!draw.Prizegrades.TryGetValue(tier.Code, out var baseGrade))
        {
            return (false, 0m, false);
        }

        bool isRollover = baseGrade.Count == 0 || baseGrade.Money <= 0m;
        if (isRollover)
        {
            return (false, 0m, true);
        }

        if (!tier.IsAdditionalCombine || string.IsNullOrEmpty(tier.AdditionalCode))
        {
            return (true, baseGrade.Money, false);
        }

        if (draw.Prizegrades.TryGetValue(tier.AdditionalCode, out var addGrade) && addGrade.Count > 0 && addGrade.Money > 0m)
        {
            return (true, baseGrade.Money + addGrade.Money, false);
        }

        decimal combined = baseGrade.Money * 1.8m;
        if (tier.CapMoney.HasValue)
        {
            combined = Math.Min(tier.CapMoney.Value, combined);
        }
        return (true, combined, false);
    }

    /// <summary>
    /// 计算单彩种历史实际派奖统计、走势与分布
    /// </summary>
    public LotteryHistoryPayoutResponseDto BuildHistoryPayouts(
        string lotteryName,
        string window,
        List<DrawSnapshot> draws,
        decimal hkdToCnyRate = LotteryConst.DEFAULT_HKD_TO_CNY_RATE)
    {
        var play = LotteryRuleCatalog.Plays.FirstOrDefault(p => p.LotteryName == lotteryName)
            ?? LotteryRuleCatalog.Plays[0];

        var inspectTiers = new List<(LotteryTierRule Tier, decimal BetCost)>();
        foreach (var t in play.HighTiers)
        {
            inspectTiers.Add((t, play.BetCost));
        }

        if (lotteryName == LotteryConst.DLT)
        {
            var addPlay = LotteryRuleCatalog.Plays.First(p => p.PlayKey == "dlt_additional");
            foreach (var t in addPlay.HighTiers)
            {
                inspectTiers.Add((t, addPlay.BetCost));
            }
        }
        else if (lotteryName == LotteryConst.KL8)
        {
            inspectTiers.Add((LotteryRuleCatalog.Plays.First(p => p.PlayKey == "kl8_x9").HighTiers[0], play.BetCost));
            inspectTiers.Add((LotteryRuleCatalog.Plays.First(p => p.PlayKey == "kl8_x8").HighTiers[0], play.BetCost));
        }

        var sortedDraws = draws.OrderBy(d => d.IsoDate).ThenBy(d => d.Code).ToList();
        var tierStats = new List<TierPayoutStatsDto>();
        foreach (var (tier, betCost) in inspectTiers)
        {
            var valid = new List<decimal>();
            int rollover = 0;
            foreach (var d in sortedDraws)
            {
                var (ok, money, isRoll) = ResolveTierActualMoney(d, tier);
                if (ok && money > 0) valid.Add(money);
                else if (isRoll) rollover++;
            }
            valid.Sort();

            var mean = valid.Count > 0 ? Math.Round(valid.Average(), 0) : 0m;
            var median = valid.Count > 0 ? ComputePercentile(valid, 0.50) : 0m;
            var exactProb = tier.ExactProbability;
            var effBase = mean > 0 ? mean : tier.ReferenceMoney;
            var eff = exactProb * (double)effBase / (double)betCost;

            tierStats.Add(new TierPayoutStatsDto
            {
                TierCode = tier.IsAdditionalCombine ? $"{tier.Code}_add_total" : tier.Code,
                TierName = tier.Name,
                IsFixed = tier.IsFixed,
                ExactProbability = exactProb,
                OneInTickets = exactProb > 0d ? 1.0 / exactProb : 0d,
                TierEfficiency = eff,
                TotalDraws = sortedDraws.Count,
                ValidDraws = valid.Count,
                RolloverDraws = rollover,
                MinMoney = valid.Count > 0 ? valid[0] : 0m,
                P25Money = valid.Count > 0 ? ComputePercentile(valid, 0.25) : 0m,
                MedianMoney = median,
                MeanMoney = mean,
                P75Money = valid.Count > 0 ? ComputePercentile(valid, 0.75) : 0m,
                MaxMoney = valid.Count > 0 ? valid[^1] : 0m
            });
        }

        var trendSource = sortedDraws.Count > 120 ? sortedDraws.Skip(sortedDraws.Count - 120).ToList() : sortedDraws;
        var trend = trendSource.Select(d =>
        {
            decimal? firstMoney = null;
            int? firstCount = null;
            if (d.Prizegrades.TryGetValue(play.PrimaryTrendCode, out var fg))
            {
                firstCount = fg.Count;
                if (fg.Count > 0 && fg.Money > 0) firstMoney = fg.Money;
            }

            decimal? firstAddTotal = null;
            if (lotteryName == LotteryConst.DLT && firstMoney.HasValue)
            {
                var addTier = LotteryRuleCatalog.Plays.First(p => p.PlayKey == "dlt_additional").HighTiers[0];
                var (ok, money, _) = ResolveTierActualMoney(d, addTier);
                if (ok && money > 0) firstAddTotal = money;
            }

            decimal? secondMoney = null;
            if (!string.IsNullOrEmpty(play.SecondaryTrendCode) && d.Prizegrades.TryGetValue(play.SecondaryTrendCode, out var sg) && sg.Count > 0 && sg.Money > 0)
            {
                secondMoney = sg.Money;
            }

            return new PayoutTrendPointDto
            {
                Code = d.Code,
                Date = d.IsoDate,
                FirstPrizeMoney = firstMoney,
                FirstPrizeCount = firstCount,
                FirstAddTotalMoney = firstAddTotal,
                SecondPrizeMoney = secondMoney,
                PoolMoney = d.PoolMoney > 0 ? d.PoolMoney : null
            };
        }).ToList();

        var topMonies = new List<decimal>();
        var topTierForDist = play.HighTiers[0];
        foreach (var d in sortedDraws)
        {
            var (ok, m, _) = ResolveTierActualMoney(d, topTierForDist);
            if (ok && m > 0) topMonies.Add(m);
        }

        return new LotteryHistoryPayoutResponseDto
        {
            LotteryName = lotteryName,
            Currency = play.Currency,
            HkdToCnyRate = hkdToCnyRate,
            Window = window,
            RuleEffectiveDate = play.RuleEffectiveDate,
            TotalDraws = sortedDraws.Count,
            DrawsWithPrizegrades = sortedDraws.Count(d => d.Prizegrades.Count > 0),
            EarliestDate = sortedDraws.FirstOrDefault()?.IsoDate,
            LatestDate = sortedDraws.LastOrDefault()?.IsoDate,
            Tiers = tierStats,
            Trend = trend,
            TopPrizeDistribution = BuildDistributionBuckets(topMonies)
        };
    }

    private static List<PayoutDistributionBucketDto> BuildDistributionBuckets(List<decimal> monies)
    {
        var defs = new (string Label, decimal Min, decimal Max)[]
        {
            ("< 10万", 0m, 100_000m),
            ("10~100万", 100_000m, 1_000_000m),
            ("100~300万", 1_000_000m, 3_000_000m),
            ("300~500万", 3_000_000m, 5_000_000m),
            ("500~1000万", 5_000_000m, 10_000_000m),
            ("≥ 1000万", 10_000_000m, decimal.MaxValue)
        };

        int total = monies.Count;
        return defs.Select(b =>
        {
            int c = monies.Count(m => m >= b.Min && m < b.Max);
            return new PayoutDistributionBucketDto
            {
                Label = b.Label,
                Count = c,
                Ratio = total == 0 ? 0d : Math.Round(c * 100.0 / total, 2)
            };
        }).ToList();
    }

    /// <summary>
    /// 计算预算-百万奖金等价头奖期望指数增长曲线
    /// </summary>
    public BudgetCurveResponseDto BuildBudgetCurve(
        string window,
        string basis,
        decimal minTopPrize,
        IReadOnlyDictionary<string, List<DrawSnapshot>> drawsByGame,
        decimal hkdToCnyRate = LotteryConst.DEFAULT_HKD_TO_CNY_RATE,
        string hkdRateSource = "Fallback")
    {
        var normalizedBasis = NormalizeBasis(basis);
        var budgets = new decimal[] { 20m, 50m, 100m, 200m, 500m, 1000m, 2000m, 5000m, 10000m };

        var firstCmp = Compare(budgets[0], window, normalizedBasis, minTopPrize, drawsByGame, hkdToCnyRate, hkdRateSource);
        var seriesMap = firstCmp.Plays.ToDictionary(
            p => p.PlayKey,
            p => new BudgetCurveSeriesDto
            {
                PlayKey = p.PlayKey,
                DisplayName = p.DisplayName,
                LotteryName = p.LotteryName,
                TopPrizeAmount = p.TopPrizeAmount
            });

        foreach (var b in budgets)
        {
            var cmp = b == budgets[0] ? firstCmp : Compare(b, window, normalizedBasis, minTopPrize, drawsByGame, hkdToCnyRate, hkdRateSource);
            foreach (var row in cmp.Plays)
            {
                if (seriesMap.TryGetValue(row.PlayKey, out var s))
                {
                    s.Indices.Add(row.MillionEquivalentExpectationIndex);
                }
            }
        }

        var series = seriesMap.Values
            .OrderByDescending(s => s.Indices.LastOrDefault())
            .ToList();

        return new BudgetCurveResponseDto
        {
            Basis = normalizedBasis,
            Window = window,
            MinTopPrize = minTopPrize,
            Budgets = budgets.ToList(),
            Series = series
        };
    }

    public static decimal ComputePercentile(List<decimal> sortedValues, double percentile)
    {
        if (sortedValues.Count == 0) return 0m;
        if (sortedValues.Count == 1) return sortedValues[0];
        double index = percentile * (sortedValues.Count - 1);
        int lower = (int)Math.Floor(index);
        int upper = (int)Math.Ceiling(index);
        if (lower == upper) return sortedValues[lower];
        double weight = index - lower;
        return Math.Round(sortedValues[lower] + (sortedValues[upper] - sortedValues[lower]) * (decimal)weight, 0);
    }
}
