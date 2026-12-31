using System.Threading.Tasks;
using DFApp.Web.DTOs.Lottery.Analysis;
using DFApp.Web.Infrastructure;
using DFApp.Web.Permissions;
using DFApp.Web.Services.Lottery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace DFApp.Web.Controllers;

/// <summary>
/// 彩票高奖金概率与历史派奖分析控制器
/// </summary>
[ApiController]
[Route("api/app/lottery-analysis")]
[Authorize]
public class LotteryAnalysisController : DFAppControllerBase
{
    private readonly LotteryAnalysisService _analysisService;

    public LotteryAnalysisController(
        LotteryAnalysisService analysisService,
        ICurrentUser currentUser,
        IPermissionChecker permissionChecker)
        : base(currentUser, permissionChecker)
    {
        _analysisService = analysisService;
    }

    /// <summary>
    /// 跨彩种各自最高奖金概率与归一化对比
    /// </summary>
    [HttpGet("compare")]
    [Permission(DFAppPermissions.Lottery.Default)]
    public async Task<IActionResult> CompareAsync(
        [FromQuery] decimal budget = 100m,
        [FromQuery] string window = "currentRule",
        [FromQuery] string basis = "historicalMean",
        [FromQuery] decimal minTopPrize = 0m,
        [FromQuery] decimal? hkdToCnyRate = null)
    {
        if (budget < 2m || budget > 10_000_000m)
        {
            return BadRequest(new { message = "预算金额必须在 2 ~ 10,000,000 元之间" });
        }

        var result = await _analysisService.CompareAsync(budget, window, basis, minTopPrize, hkdToCnyRate);
        return Success(result);
    }

    /// <summary>
    /// 获取指定彩种的历史实际派奖分析、走势与金额分布
    /// </summary>
    [HttpGet("history-payouts")]
    [Permission(DFAppPermissions.Lottery.Default)]
    public async Task<IActionResult> GetHistoryPayoutsAsync(
        [FromQuery] string lotteryName = "双色球",
        [FromQuery] string window = "currentRule",
        [FromQuery] decimal? hkdToCnyRate = null)
    {
        var result = await _analysisService.GetHistoryPayoutsAsync(lotteryName, window, hkdToCnyRate);
        return Success(result);
    }

    /// <summary>
    /// 获取预算-百万奖金等价头奖期望指数增长曲线
    /// </summary>
    [HttpGet("budget-curve")]
    [Permission(DFAppPermissions.Lottery.Default)]
    public async Task<IActionResult> GetBudgetCurveAsync(
        [FromQuery] string window = "currentRule",
        [FromQuery] string basis = "historicalMean",
        [FromQuery] decimal minTopPrize = 0m,
        [FromQuery] decimal? hkdToCnyRate = null)
    {
        var result = await _analysisService.GetBudgetCurveAsync(window, basis, minTopPrize, hkdToCnyRate);
        return Success(result);
    }

    /// <summary>
    /// 获取 6 大官方彩种的数据覆盖率与最近采集日志
    /// </summary>
    [HttpGet("data-status")]
    [Permission(DFAppPermissions.Lottery.Default)]
    public async Task<IActionResult> GetDataStatusAsync()
    {
        var result = await _analysisService.GetDataStatusAsync();
        return Success(result);
    }

    /// <summary>
    /// 手动触发多源数据采集（增量同步或全量补齐历史）
    /// </summary>
    [HttpPost("sync")]
    [Permission(DFAppPermissions.Lottery.Create)]
    public async Task<IActionResult> SyncAsync([FromBody] LotterySyncRequestDto? request)
    {
        var result = await _analysisService.SyncDataAsync(request ?? new LotterySyncRequestDto());
        return Success(result);
    }
}
