using System;
using System.Collections.Generic;

namespace DFApp.Web.DTOs.Lottery.Analysis;

/// <summary>
/// 手动触发多源数据同步请求
/// </summary>
public class LotterySyncRequestDto
{
    /// <summary>
    /// 指定同步的彩种中文名列表；为空时同步全部 6 个官方彩种
    /// </summary>
    public List<string>? LotteryNames { get; set; }

    /// <summary>
    /// 是否全量补齐历史（false 为增量拉取最新，true 为拉取更多历史页）
    /// </summary>
    public bool FullHistory { get; set; }

    /// <summary>
    /// 单彩种最多拉取页数；0 或 null 使用默认策略（增量最多 5 页，全量最多 80 页）
    /// </summary>
    public int? MaxPagesPerLottery { get; set; }

    /// <summary>
    /// 是否同时回补缺失奖级的已有开奖期（限量处理以防超时）
    /// </summary>
    public bool BackfillMissingPrizegrades { get; set; } = true;
}

/// <summary>
/// 单彩种同步结果
/// </summary>
public class LotterySyncItemResultDto
{
    public string LotteryName { get; set; } = string.Empty;
    public string Source { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public int FetchedCount { get; set; }
    public int InsertedCount { get; set; }
    public int PrizeUpdatedCount { get; set; }
    public string? LatestCode { get; set; }
    public string? LatestDate { get; set; }
    public long DurationMs { get; set; }
    public string? ErrorMessage { get; set; }
}

/// <summary>
/// 多源数据同步汇总响应
/// </summary>
public class LotterySyncSummaryDto
{
    public bool SkippedDueToLock { get; set; }
    public string Message { get; set; } = string.Empty;
    public int TotalInserted { get; set; }
    public int TotalPrizeUpdated { get; set; }
    public List<LotterySyncItemResultDto> Items { get; set; } = new();
}

/// <summary>
/// 单彩种库内数据覆盖情况
/// </summary>
public class LotteryGameCoverageDto
{
    public string LotteryName { get; set; } = string.Empty;
    public string Source { get; set; } = string.Empty;
    public string GameCode { get; set; } = string.Empty;
    public string HistoryStartDate { get; set; } = string.Empty;
    public string RuleEffectiveDate { get; set; } = string.Empty;
    public int TotalDraws { get; set; }
    public int DrawsWithPrizegrades { get; set; }
    public int CurrentRuleDraws { get; set; }
    public double PrizeCoverageRate { get; set; }
    public string? EarliestCode { get; set; }
    public string? EarliestDate { get; set; }
    public string? LatestCode { get; set; }
    public string? LatestDate { get; set; }
}

/// <summary>
/// 同步审计日志 DTO
/// </summary>
public class LotterySyncLogDto
{
    public long Id { get; set; }
    public string LotteryName { get; set; } = string.Empty;
    public string Source { get; set; } = string.Empty;
    public string TriggerType { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public int FetchedCount { get; set; }
    public int InsertedCount { get; set; }
    public int PrizeUpdatedCount { get; set; }
    public string? LatestCode { get; set; }
    public string? LatestDate { get; set; }
    public long DurationMs { get; set; }
    public string? ErrorMessage { get; set; }
    public DateTime CreationTime { get; set; }
}

/// <summary>
/// 数据采集与历史覆盖状态总览
/// </summary>
public class LotteryDataStatusDto
{
    public int TotalDraws { get; set; }
    public int TotalDrawsWithPrizegrades { get; set; }
    public List<LotteryGameCoverageDto> Games { get; set; } = new();
    public List<LotterySyncLogDto> RecentLogs { get; set; } = new();
}
