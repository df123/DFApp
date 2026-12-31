using System.Collections.Generic;

namespace DFApp.Web.DTOs.Lottery.Analysis;

/// <summary>
/// 跨彩种最高奖金概率与归一化对比总响应
/// </summary>
public class LotteryComparisonResponseDto
{
    public decimal Budget { get; set; }
    public string Window { get; set; } = "currentRule";
    public string Basis { get; set; } = "historicalMedian";
    public decimal MinTopPrize { get; set; }
    public ComparisonHighlightsDto Highlights { get; set; } = new();
    public List<PlayComparisonRowDto> Plays { get; set; } = [];
    public List<string> RiskWarnings { get; set; } = [];
    public string Disclaimer { get; set; } = "本系统基于组合数学、概率论与官方历史开奖/派奖统计进行客观分析，不提供任何号码预测或投注建议。";
}

/// <summary>
/// 核心对比摘要卡片（聚焦各自最高奖与归一化表现）
/// </summary>
public class ComparisonHighlightsDto
{
    public PlayHighlightItemDto? BestNormalized { get; set; }
    public PlayHighlightItemDto? BestMillionPlusNormalized { get; set; }
    public PlayHighlightItemDto? HighestTopPrize { get; set; }
    public PlayHighlightItemDto? HighestTopPrizeProbability { get; set; }
}

public class PlayHighlightItemDto
{
    public string PlayKey { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string LotteryName { get; set; } = string.Empty;
    public string TopPrizeTierName { get; set; } = string.Empty;
    public decimal TopPrizeAmount { get; set; }
    public double TopPrizeSingleBetProbability { get; set; }
    public double TopPrizeOneInTickets { get; set; }
    public double TopPrizeBudgetHitProbability { get; set; }
    public double TopPrizeOneInBudgets { get; set; }
    public double TopPrizeEfficiency { get; set; }
    public double NormalizedScore { get; set; }
    public double NormalizedProbPerMillion { get; set; }
    public double ExpectedCostPerMillionTopPrize { get; set; }
}

/// <summary>
/// 单个玩法围绕各自最高奖金与归一化效率的对比行
/// </summary>
public class PlayComparisonRowDto
{
    public string PlayKey { get; set; } = string.Empty;
    public string LotteryName { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string Source { get; set; } = string.Empty;
    public decimal BetCost { get; set; }
    public long MaxTicketsForBudget { get; set; }
    public string TotalCombinationsText { get; set; } = string.Empty;
    public string RuleEffectiveDate { get; set; } = string.Empty;
    public int SampleDraws { get; set; }
    public int ValidTopPrizeDraws { get; set; }
    public int RolloverTopPrizeDraws { get; set; }
    public string? RiskNote { get; set; }

    // 各自最高奖（头奖）金额与精确概率
    public string TopPrizeTierName { get; set; } = string.Empty;
    public bool TopPrizeIsFixed { get; set; }
    public decimal TopPrizeAmount { get; set; }
    public decimal HistoricalMedianTopPrize { get; set; }
    public decimal HistoricalMeanTopPrize { get; set; }
    public decimal HistoricalMaxTopPrize { get; set; }
    public decimal TheoreticalCapTopPrize { get; set; }
    public double TopPrizeSingleBetProbability { get; set; }
    public double TopPrizeOneInTickets { get; set; }
    public double TopPrizeBudgetHitProbability { get; set; }
    public double TopPrizeOneInBudgets { get; set; }

    // 归一化核心指标
    public double TopPrizeEfficiency { get; set; }
    public double NormalizedScore { get; set; }
    public double NormalizedProbPerMillion { get; set; }
    public double NormalizedOneInPerMillion { get; set; }
    public double ExpectedCostPerMillionTopPrize { get; set; }
    public double TopPrizeShareOfReturn { get; set; }

    // 次要辅助指标
    public double TheoreticalReturnRate { get; set; }
}

/// <summary>
/// 单个彩种的历史实际派奖分析响应
/// </summary>
public class LotteryHistoryPayoutResponseDto
{
    public string LotteryName { get; set; } = string.Empty;
    public string Window { get; set; } = "currentRule";
    public string RuleEffectiveDate { get; set; } = string.Empty;
    public int TotalDraws { get; set; }
    public int DrawsWithPrizegrades { get; set; }
    public string? EarliestDate { get; set; }
    public string? LatestDate { get; set; }
    public List<TierPayoutStatsDto> Tiers { get; set; } = [];
    public List<PayoutTrendPointDto> Trend { get; set; } = [];
    public List<PayoutDistributionBucketDto> TopPrizeDistribution { get; set; } = [];
}

/// <summary>
/// 高额奖级历史派奖统计（含单注精确概率与资金效率）
/// </summary>
public class TierPayoutStatsDto
{
    public string TierCode { get; set; } = string.Empty;
    public string TierName { get; set; } = string.Empty;
    public bool IsFixed { get; set; }
    public double ExactProbability { get; set; }
    public double OneInTickets { get; set; }
    public double TierEfficiency { get; set; }
    public int TotalDraws { get; set; }
    public int ValidDraws { get; set; }
    public int RolloverDraws { get; set; }
    public decimal MinMoney { get; set; }
    public decimal P25Money { get; set; }
    public decimal MedianMoney { get; set; }
    public decimal MeanMoney { get; set; }
    public decimal P75Money { get; set; }
    public decimal MaxMoney { get; set; }
}

/// <summary>
/// 历史奖金走势单点
/// </summary>
public class PayoutTrendPointDto
{
    public string Code { get; set; } = string.Empty;
    public string Date { get; set; } = string.Empty;
    public decimal? FirstPrizeMoney { get; set; }
    public int? FirstPrizeCount { get; set; }
    public decimal? FirstAddTotalMoney { get; set; }
    public decimal? SecondPrizeMoney { get; set; }
    public decimal? PoolMoney { get; set; }
}

/// <summary>
/// 历史头奖金额区间分布桶
/// </summary>
public class PayoutDistributionBucketDto
{
    public string Label { get; set; } = string.Empty;
    public int Count { get; set; }
    public double Ratio { get; set; }
}

/// <summary>
/// 预算-归一化等价概率（折算每 100 万头奖尺度）增长曲线响应
/// </summary>
public class BudgetCurveResponseDto
{
    public string Basis { get; set; } = "historicalMedian";
    public string Window { get; set; } = "currentRule";
    public decimal MinTopPrize { get; set; }
    public List<decimal> Budgets { get; set; } = [];
    public List<BudgetCurveSeriesDto> Series { get; set; } = [];
}

public class BudgetCurveSeriesDto
{
    public string PlayKey { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string LotteryName { get; set; } = string.Empty;
    public decimal TopPrizeAmount { get; set; }
    public List<double> Probabilities { get; set; } = [];
}
