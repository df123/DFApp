using DFApp.Web.Domain;
using SqlSugar;

namespace DFApp.Lottery;

/// <summary>
/// 彩票数据采集同步审计日志
/// </summary>
[SugarTable("AppLotterySyncLog")]
public class LotterySyncLog : CreationAuditedEntity<long>
{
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
}
