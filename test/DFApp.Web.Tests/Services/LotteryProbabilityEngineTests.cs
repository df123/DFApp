using System.Numerics;
using DFApp.Web.DTOs.Lottery;
using DFApp.Web.Services.Lottery.Analysis;

namespace DFApp.Web.Tests.Services;

/// <summary>
/// 彩票组合数学概率引擎与各自最高奖归一化分析单元测试
/// </summary>
public class LotteryProbabilityEngineTests
{
    private readonly LotteryProbabilityEngine _engine = new();

    [Fact]
    public void 规则目录组合数与核心奖级概率_应与官方组合数学公式完全一致()
    {
        var byKey = LotteryRuleCatalog.Plays.ToDictionary(p => p.PlayKey);

        byKey["ssq"].TotalCombinations.Should().Be(new BigInteger(17_721_088));
        byKey["ssq"].HighTiers.First(t => t.Code == "1").ExactProbability
            .Should().BeApproximately(1.0 / 17_721_088, 1e-14);
        byKey["ssq"].HighTiers.First(t => t.Code == "2").ExactProbability
            .Should().BeApproximately(15.0 / 17_721_088, 1e-14);

        byKey["dlt_basic"].TotalCombinations.Should().Be(new BigInteger(21_425_712));
        byKey["dlt_basic"].HighTiers.First(t => t.Code == "1").ExactProbability
            .Should().BeApproximately(1.0 / 21_425_712, 1e-14);
        byKey["dlt_basic"].HighTiers.First(t => t.Code == "2").ExactProbability
            .Should().BeApproximately(20.0 / 21_425_712, 1e-14);

        byKey["kl8_x10"].TotalCombinations.Should().Be(BigInteger.Parse("1646492110120"));
        byKey["kl8_x10"].HighTiers.First(t => t.Code == "x10z10").WinningWays
            .Should().Be(new BigInteger(184_756));
        byKey["kl8_x10"].HighTiers.First(t => t.Code == "x10z10").ExactProbability
            .Should().BeApproximately(184_756.0 / 1_646_492_110_120.0, 1e-14);

        var kl8x9 = byKey["kl8_x9"];
        kl8x9.RuleEffectiveDate.Should().Be("2025-12-30");
        var x9z9 = kl8x9.HighTiers.First(t => t.Code == "x9z9");
        x9z9.IsFixed.Should().BeFalse("快乐8自2025-12-30第2025350期起将选九中九改为浮动奖");
        x9z9.CapMoney.Should().Be(250_000m);
        x9z9.ExactProbability
            .Should().BeApproximately((double)LotteryRuleCatalog.Binomial(20, 9) / (double)LotteryRuleCatalog.Binomial(80, 9), 1e-14);
        (x9z9.ExactProbability * 250_000.0 / 2.0).Should().BeLessThanOrEqualTo(0.0906);

        byKey["ssq"].RuleEffectiveDate.Should().Be("2026-02-01");
        byKey["ssq"].TheoreticalReturnRate.Should().Be(0.51);
        byKey["dlt_basic"].RuleEffectiveDate.Should().Be("2026-01-31");
        byKey["dlt_additional"].RuleEffectiveDate.Should().Be("2026-01-31");
        byKey["kl8_x8"].HighTiers.First(t => t.Code == "x8z8").ExactProbability
            .Should().BeApproximately((double)LotteryRuleCatalog.Binomial(20, 8) / (double)LotteryRuleCatalog.Binomial(80, 8), 1e-14);

        byKey["qlc"].TotalCombinations.Should().Be(new BigInteger(2_035_800));
        byKey["qlc"].HighTiers.First(t => t.Code == "1").ExactProbability
            .Should().BeApproximately(1.0 / 2_035_800, 1e-14);

        byKey["qxc"].TotalCombinations.Should().Be(new BigInteger(15_000_000));
        byKey["qxc"].HighTiers.First(t => t.Code == "1").ExactProbability
            .Should().BeApproximately(1.0 / 15_000_000, 1e-14);
        byKey["qxc"].HighTiers.First(t => t.Code == "2").ExactProbability
            .Should().BeApproximately(14.0 / 15_000_000, 1e-14);

        byKey["pl5"].TotalCombinations.Should().Be(new BigInteger(100_000));
        byKey["pl5"].HighTiers.First(t => t.Code == "1").ExactProbability
            .Should().BeApproximately(1.0 / 100_000, 1e-14);

        // 香港六合彩：C(49,6) = 13,983,816，10港元/注，返奖基金 54%
        var hk = byKey["hk_marksix"];
        hk.Currency.Should().Be("HKD");
        hk.BetCost.Should().Be(10m);
        hk.TheoreticalReturnRate.Should().Be(0.54);
        hk.TotalCombinations.Should().Be(new BigInteger(13_983_816));
        hk.HighTiers.First(t => t.Code == "1").ExactProbability
            .Should().BeApproximately(1.0 / 13_983_816.0, 1e-14);
        hk.HighTiers.First(t => t.Code == "2").ExactProbability
            .Should().BeApproximately(6.0 / 13_983_816.0, 1e-14);
        hk.HighTiers.First(t => t.Code == "3").ExactProbability
            .Should().BeApproximately(252.0 / 13_983_816.0, 1e-14);
    }

    [Fact]
    public void 极小概率至少命中一次计算_不应发生浮点下溢()
    {
        double p = 1.0 / 21_425_712.0;
        double oneTicket = LotteryProbabilityEngine.ComputeAtLeastOneProbability(p, 1);
        oneTicket.Should().BeApproximately(p, 1e-14);

        double fiftyTickets = LotteryProbabilityEngine.ComputeAtLeastOneProbability(p, 50);
        double expected = 1.0 - Math.Pow(1.0 - p, 50);
        fiftyTickets.Should().BePositive();
        fiftyTickets.Should().BeApproximately(expected, 1e-12);
        fiftyTickets.Should().BeApproximately(50 * p, p * 1e-4);
    }

    [Fact]
    public void 理论封顶口径_各玩法归一化得分最高应为100且排列5头奖效率为0点50()
    {
        var result = _engine.Compare(
            budget: 100m,
            window: "currentRule",
            basis: "theoreticalCap",
            minTopPrize: 0m,
            drawsByGame: new Dictionary<string, List<DrawSnapshot>>());

        result.Plays.Should().HaveCount(10);
        result.Plays.First().NormalizedScore.Should().Be(100.0);
        result.Plays.Should().BeInDescendingOrder(p => p.NormalizedScore);

        var pl5 = result.Plays.Single(p => p.PlayKey == "pl5");
        pl5.TopPrizeAmount.Should().Be(100_000m);
        pl5.TopPrizeEfficiency.Should().BeApproximately(0.5, 1e-10);
        pl5.ExpectedCostPerMillionTopPrize.Should().BeApproximately(2_000_000.0, 1e-4);

        var ssq = result.Plays.Single(p => p.PlayKey == "ssq");
        ssq.TopPrizeAmount.Should().Be(10_000_000m);
        ssq.TopPrizeEfficiency.Should().BeApproximately(10_000_000.0 / (2.0 * 17_721_088.0), 1e-10);

        result.Highlights.HighestTopPrize!.PlayKey.Should().Be("dlt_additional");
        result.Highlights.HighestTopPrize.TopPrizeAmount.Should().Be(18_000_000m);
        result.Highlights.HighestTopPrizeProbability!.PlayKey.Should().Be("pl5");
    }

    [Fact]
    public void 按头奖规模过滤后_归一化得分应在筛选集合内重新以100分为基准()
    {
        var result = _engine.Compare(
            budget: 100m,
            window: "currentRule",
            basis: "theoreticalCap",
            minTopPrize: 1_000_000m,
            drawsByGame: new Dictionary<string, List<DrawSnapshot>>());

        result.Plays.Should().OnlyContain(p => p.TopPrizeAmount >= 1_000_000m);
        result.Plays.Should().NotContain(p => p.PlayKey == "pl5");
        result.Plays.Should().NotContain(p => p.PlayKey == "kl8_x9");
        result.Plays.Should().NotContain(p => p.PlayKey == "kl8_x8");
        result.Plays.First().NormalizedScore.Should().Be(100.0);
        // 理论封顶下七乐彩 500万 / (2 * 2,035,800) ≈ 1.228 最高
        result.Plays.First().PlayKey.Should().Be("qlc");
    }

    [Fact]
    public void 历史实派均值口径_应反映排列5限赔摊薄且大乐透追加正确合并()
    {
        var dltDraws = new List<DrawSnapshot>
        {
            new(1, LotteryConst.DLT, "26001", "2026-01-03", "2026-01-03(六)", 800_000_000m,
                new Dictionary<string, (int, decimal)>
                {
                    ["1"] = (3, 7_000_000m),
                    ["1_add"] = (1, 5_600_000m),
                    ["2"] = (80, 180_000m),
                    ["2_add"] = (0, 0m)
                }),
            new(2, LotteryConst.DLT, "26002", "2026-01-05", "2026-01-05(一)", 900_000_000m,
                new Dictionary<string, (int, decimal)>
                {
                    ["1"] = (0, 0m),
                    ["1_add"] = (0, 0m),
                    ["2"] = (50, 200_000m),
                    ["2_add"] = (10, 160_000m)
                })
        };

        var pl5Draws = new List<DrawSnapshot>
        {
            new(3, LotteryConst.PL5, "26001", "2026-01-01", "2026-01-01(四)", 0m,
                new Dictionary<string, (int, decimal)> { ["1"] = (50, 100_000m) }),
            new(4, LotteryConst.PL5, "26002", "2026-01-02", "2026-01-02(五)", 0m,
                new Dictionary<string, (int, decimal)> { ["1"] = (800, 40_000m) })
        };

        var addTier = LotteryRuleCatalog.Plays.Single(p => p.PlayKey == "dlt_additional").HighTiers[0];
        var (ok1, money1, roll1) = LotteryProbabilityEngine.ResolveTierActualMoney(dltDraws[0], addTier);
        ok1.Should().BeTrue();
        roll1.Should().BeFalse();
        money1.Should().Be(12_600_000m);

        var cmpMean = _engine.Compare(
            budget: 300m,
            window: "currentRule",
            basis: "historicalMean",
            minTopPrize: 0m,
            drawsByGame: new Dictionary<string, List<DrawSnapshot>>
            {
                [LotteryConst.DLT] = dltDraws,
                [LotteryConst.PL5] = pl5Draws
            });

        var pl5 = cmpMean.Plays.Single(p => p.PlayKey == "pl5");
        pl5.HistoricalMeanTopPrize.Should().Be(70_000m);
        pl5.TopPrizeAmount.Should().Be(70_000m);
        pl5.TopPrizeEfficiency.Should().BeApproximately(0.35, 1e-10);
        // 测试数据中七乐彩未注入历史期，回退参考值 150万 (E=0.3684) 高于 排列5 限赔均值 7万 (E=0.35)
        pl5.MeanRank.Should().Be(2);
        pl5.MedianRank.Should().BeGreaterThanOrEqualTo(1);
        pl5.MillionEquivalentExpectationIndex.Should().BePositive();
        pl5.TopPrizeDistinctBudgetProbability.Should().HaveValue();

        var dltAdd = cmpMean.Plays.Single(p => p.PlayKey == "dlt_additional");
        dltAdd.TopPrizeAmount.Should().Be(12_600_000m);
        dltAdd.RolloverTopPrizeDraws.Should().Be(1);
    }

    [Fact]
    public void 香港六合彩汇率折算_不同汇率下头奖效率应严格一致且注数随汇率变化()
    {
        var hkDraws = new List<DrawSnapshot>
        {
            new(10, LotteryConst.HK_MARKSIX, "2026133N", "2026-12-17", "2026-12-17(四)", 19_000_000m,
                new Dictionary<string, (int, decimal)> { ["1"] = (10, 20_322_060m) }),
            new(11, LotteryConst.HK_MARKSIX, "2026136N", "2026-12-24", "2026-12-24(四)", 8_000_000m,
                new Dictionary<string, (int, decimal)> { ["1"] = (10, 8_000_000m) })
        };
        var dict = new Dictionary<string, List<DrawSnapshot>> { [LotteryConst.HK_MARKSIX] = hkDraws };

        var cmpLowFx = _engine.Compare(100m, "currentRule", "historicalMean", 0m, dict, hkdToCnyRate: 0.85m, hkdRateSource: "Override");
        var cmpHighFx = _engine.Compare(100m, "currentRule", "historicalMean", 0m, dict, hkdToCnyRate: 0.95m, hkdRateSource: "Override");

        var hkLow = cmpLowFx.Plays.Single(p => p.PlayKey == "hk_marksix");
        var hkHigh = cmpHighFx.Plays.Single(p => p.PlayKey == "hk_marksix");

        hkLow.Currency.Should().Be("HKD");
        hkLow.OriginalTopPrizeAmount.Should().Be(14_161_030m);
        hkLow.TopPrizeEfficiency.Should().BeApproximately(hkHigh.TopPrizeEfficiency, 1e-14);
        hkLow.MaxTicketsForBudget.Should().BeGreaterThan(hkHigh.MaxTicketsForBudget);
        hkHigh.TopPrizeAmount.Should().BeGreaterThan(hkLow.TopPrizeAmount);
    }
}
