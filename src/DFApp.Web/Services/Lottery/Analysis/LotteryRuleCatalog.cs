using System.Collections.Generic;
using System.Numerics;
using DFApp.Web.DTOs.Lottery;

namespace DFApp.Web.Services.Lottery.Analysis;

/// <summary>
/// 单一奖级的组合数学与规则元数据
/// </summary>
public sealed record LotteryTierRule(
    string Code,
    string Name,
    BigInteger WinningWays,
    BigInteger TotalCombinations,
    decimal ReferenceMoney,
    decimal? CapMoney,
    bool IsFixed,
    bool IsAdditionalCombine = false,
    string? AdditionalCode = null,
    bool RolloverAsEstimated = false)
{
    public double ExactProbability => (double)WinningWays / (double)TotalCombinations;
}

/// <summary>
/// 单个官方玩法的规则元数据
/// </summary>
public sealed record LotteryPlayRule(
    string PlayKey,
    string LotteryName,
    string DisplayName,
    string Source,
    decimal BetCost,
    BigInteger TotalCombinations,
    string RuleEffectiveDate,
    double TheoreticalReturnRate,
    bool IsAdditionalPlay,
    string? RiskNote,
    IReadOnlyList<LotteryTierRule> HighTiers,
    string PrimaryTrendCode,
    string? SecondaryTrendCode = null);

/// <summary>
/// 中国官方彩票组合数学规则目录（所有组合数使用 BigInteger 精确计算）
/// </summary>
public static class LotteryRuleCatalog
{
    public static BigInteger Binomial(int n, int k)
    {
        if (k < 0 || k > n) return BigInteger.Zero;
        if (k == 0 || k == n) return BigInteger.One;
        if (k > n - k) k = n - k;

        BigInteger result = BigInteger.One;
        for (int i = 1; i <= k; i++)
        {
            result = result * (n - k + i) / i;
        }
        return result;
    }

    public static readonly IReadOnlyList<LotteryPlayRule> Plays = BuildPlays();

    private static List<LotteryPlayRule> BuildPlays()
    {
        // 双色球：C(33,6) * C(16,1) = 17,721,088
        var ssqTotal = Binomial(33, 6) * 16;

        // 大乐透：C(35,5) * C(12,2) = 21,425,712
        var dltTotal = Binomial(35, 5) * Binomial(12, 2);

        // 快乐8：从80个号码摇出20个
        var kl8x10Total = Binomial(80, 10);
        var kl8x9Total = Binomial(80, 9);
        var kl8x8Total = Binomial(80, 8);

        // 七乐彩：C(30,7) = 2,035,800
        var qlcTotal = Binomial(30, 7);

        // 7星彩（2020-10-11新规）：10^6 * 15 = 15,000,000
        var qxcTotal = BigInteger.Pow(10, 6) * 15;

        // 排列5：10^5 = 100,000
        var pl5Total = BigInteger.Pow(10, 5);

        return
        [
            new LotteryPlayRule(
                PlayKey: "ssq",
                LotteryName: LotteryConst.SSQ,
                DisplayName: "双色球",
                Source: "CWL",
                BetCost: 2m,
                TotalCombinations: ssqTotal,
                RuleEffectiveDate: "2013-01-01",
                TheoreticalReturnRate: 0.49,
                IsAdditionalPlay: false,
                RiskNote: "浮动奖金受奖池与当期中奖注数影响，单注封顶1000万元（高奖池规则）",
                HighTiers:
                [
                    new("1", "一等奖 (6+1)", BigInteger.One, ssqTotal, 8_000_000m, 10_000_000m, false, RolloverAsEstimated: true),
                    new("2", "二等奖 (6+0)", 15, ssqTotal, 200_000m, 5_000_000m, false, RolloverAsEstimated: true),
                    new("3", "三等奖 (5+1)", Binomial(6, 5) * Binomial(27, 1), ssqTotal, 3_000m, 3_000m, true)
                ],
                PrimaryTrendCode: "1",
                SecondaryTrendCode: "2"),

            new LotteryPlayRule(
                PlayKey: "dlt_basic",
                LotteryName: LotteryConst.DLT,
                DisplayName: "超级大乐透（基本）",
                Source: "Sporttery",
                BetCost: 2m,
                TotalCombinations: dltTotal,
                RuleEffectiveDate: "2019-02-20",
                TheoreticalReturnRate: 0.51,
                IsAdditionalPlay: false,
                RiskNote: "现行规则（2019-02-20起），基本投注一等奖封顶1000万元",
                HighTiers:
                [
                    new("1", "一等奖 (5+2)", BigInteger.One, dltTotal, 8_000_000m, 10_000_000m, false, RolloverAsEstimated: true),
                    new("2", "二等奖 (5+1)", Binomial(2, 1) * Binomial(10, 1), dltTotal, 150_000m, 5_000_000m, false, RolloverAsEstimated: true)
                ],
                PrimaryTrendCode: "1",
                SecondaryTrendCode: "2"),

            new LotteryPlayRule(
                PlayKey: "dlt_additional",
                LotteryName: LotteryConst.DLT,
                DisplayName: "超级大乐透（追加）",
                Source: "Sporttery",
                BetCost: 3m,
                TotalCombinations: dltTotal,
                RuleEffectiveDate: "2019-02-20",
                TheoreticalReturnRate: 0.51,
                IsAdditionalPlay: true,
                RiskNote: "每注加1元追加，一/二等奖多得80%奖金，一等奖理论封顶1800万元；单注≥1000万主力玩法",
                HighTiers:
                [
                    new("1", "一等奖+追加 (5+2)", BigInteger.One, dltTotal, 14_400_000m, 18_000_000m, false, IsAdditionalCombine: true, AdditionalCode: "1_add", RolloverAsEstimated: true),
                    new("2", "二等奖+追加 (5+1)", Binomial(2, 1) * Binomial(10, 1), dltTotal, 270_000m, 9_000_000m, false, IsAdditionalCombine: true, AdditionalCode: "2_add", RolloverAsEstimated: true)
                ],
                PrimaryTrendCode: "1",
                SecondaryTrendCode: "2"),

            new LotteryPlayRule(
                PlayKey: "kl8_x10",
                LotteryName: LotteryConst.KL8,
                DisplayName: "快乐8（选十）",
                Source: "CWL",
                BetCost: 2m,
                TotalCombinations: kl8x10Total,
                RuleEffectiveDate: "2020-10-28",
                TheoreticalReturnRate: 0.58,
                IsAdditionalPlay: false,
                RiskNote: "超几何分布单注选十中十约1/891万，单注封顶500万元，存在单期总返奖限赔风险",
                HighTiers:
                [
                    new("x10z10", "选十中十", Binomial(20, 10), kl8x10Total, 5_000_000m, 5_000_000m, false, RolloverAsEstimated: true),
                    new("x10z9", "选十中九", Binomial(20, 9) * Binomial(60, 1), kl8x10Total, 8_000m, 8_000m, true)
                ],
                PrimaryTrendCode: "x10z10",
                SecondaryTrendCode: "x10z9"),

            new LotteryPlayRule(
                PlayKey: "kl8_x9",
                LotteryName: LotteryConst.KL8,
                DisplayName: "快乐8（选九）",
                Source: "CWL",
                BetCost: 2m,
                TotalCombinations: kl8x9Total,
                RuleEffectiveDate: "2020-10-28",
                TheoreticalReturnRate: 0.58,
                IsAdditionalPlay: false,
                RiskNote: "选九中九单注固定30万元，概率约1/138万；高倍投存在快乐8全国限赔分摊风险",
                HighTiers:
                [
                    new("x9z9", "选九中九", Binomial(20, 9), kl8x9Total, 300_000m, 300_000m, true)
                ],
                PrimaryTrendCode: "x9z9"),

            new LotteryPlayRule(
                PlayKey: "kl8_x8",
                LotteryName: LotteryConst.KL8,
                DisplayName: "快乐8（选八）",
                Source: "CWL",
                BetCost: 2m,
                TotalCombinations: kl8x8Total,
                RuleEffectiveDate: "2020-10-28",
                TheoreticalReturnRate: 0.58,
                IsAdditionalPlay: false,
                RiskNote: "单注最高5万元（单注直达<10万），允许倍投模式下2倍(4元)可冲10万元，但受全国限赔约束",
                HighTiers:
                [
                    new("x8z8", "选八中八", Binomial(20, 8), kl8x8Total, 50_000m, 50_000m, true)
                ],
                PrimaryTrendCode: "x8z8"),

            new LotteryPlayRule(
                PlayKey: "qlc",
                LotteryName: LotteryConst.QLC,
                DisplayName: "七乐彩",
                Source: "CWL",
                BetCost: 2m,
                TotalCombinations: qlcTotal,
                RuleEffectiveDate: "2013-01-01",
                TheoreticalReturnRate: 0.50,
                IsAdditionalPlay: false,
                RiskNote: "一等奖概率约1/203万较高，但近年销量较低、单注头奖常波动在数十万至数百万元之间",
                HighTiers:
                [
                    new("1", "一等奖 (7+0)", BigInteger.One, qlcTotal, 1_500_000m, 5_000_000m, false, RolloverAsEstimated: true),
                    new("2", "二等奖 (6+1)", 7, qlcTotal, 40_000m, 500_000m, false, RolloverAsEstimated: true),
                    new("3", "三等奖 (6+0)", Binomial(7, 6) * Binomial(22, 1), qlcTotal, 1_500m, 50_000m, false)
                ],
                PrimaryTrendCode: "1",
                SecondaryTrendCode: "2"),

            new LotteryPlayRule(
                PlayKey: "qxc",
                LotteryName: LotteryConst.QXC,
                DisplayName: "7星彩（新规）",
                Source: "Sporttery",
                BetCost: 2m,
                TotalCombinations: qxcTotal,
                RuleEffectiveDate: "2020-10-11",
                TheoreticalReturnRate: 0.50,
                IsAdditionalPlay: false,
                RiskNote: "仅统计2020-10-11新规后样本（前6位0-9、后1位0-14）；一等奖最高500万元",
                HighTiers:
                [
                    new("1", "一等奖 (6+1)", BigInteger.One, qxcTotal, 5_000_000m, 5_000_000m, false, RolloverAsEstimated: true),
                    new("2", "二等奖 (6+0)", 14, qxcTotal, 200_000m, 2_000_000m, false, RolloverAsEstimated: true),
                    new("3", "三等奖 (5+1)", Binomial(6, 5) * 9, qxcTotal, 3_000m, 3_000m, true)
                ],
                PrimaryTrendCode: "1",
                SecondaryTrendCode: "2"),

            new LotteryPlayRule(
                PlayKey: "pl5",
                LotteryName: LotteryConst.PL5,
                DisplayName: "排列5",
                Source: "Sporttery",
                BetCost: 2m,
                TotalCombinations: pl5Total,
                RuleEffectiveDate: "2013-01-01",
                TheoreticalReturnRate: 0.50,
                IsAdditionalPlay: false,
                RiskNote: "单注1/10万固定10万元；若倍投冲击更高门槛，存在严重全国风险控制与限赔风险",
                HighTiers:
                [
                    new("1", "一等奖 (5位全中)", BigInteger.One, pl5Total, 100_000m, 100_000m, true)
                ],
                PrimaryTrendCode: "1")
        ];
    }
}
