using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace DFApp.Web.DTOs.Lottery;

/// <summary>
/// 体彩官方历史开奖接口响应 DTO（webapi.sporttery.cn/gateway/lottery/getHistoryPageListV1.qry）
/// </summary>
public class SportteryHistoryResponseDto
{
    [JsonPropertyName("errorCode")]
    public string? ErrorCode { get; set; }

    [JsonPropertyName("errorMessage")]
    public string? ErrorMessage { get; set; }

    [JsonPropertyName("success")]
    public bool Success { get; set; }

    [JsonPropertyName("value")]
    public SportteryHistoryValueDto? Value { get; set; }
}

public class SportteryHistoryValueDto
{
    [JsonPropertyName("total")]
    public int Total { get; set; }

    [JsonPropertyName("pages")]
    public int Pages { get; set; }

    [JsonPropertyName("pageNo")]
    public int PageNo { get; set; }

    [JsonPropertyName("pageSize")]
    public int PageSize { get; set; }

    [JsonPropertyName("list")]
    public List<SportteryDrawItemDto>? List { get; set; }
}

public class SportteryDrawItemDto
{
    [JsonPropertyName("lotteryDrawNum")]
    public string? LotteryDrawNum { get; set; }

    [JsonPropertyName("lotteryDrawTime")]
    public string? LotteryDrawTime { get; set; }

    [JsonPropertyName("lotteryDrawResult")]
    public string? LotteryDrawResult { get; set; }

    [JsonPropertyName("lotteryGameName")]
    public string? LotteryGameName { get; set; }

    [JsonPropertyName("lotteryGameNum")]
    public string? LotteryGameNum { get; set; }

    [JsonPropertyName("poolBalanceAfterdraw")]
    public string? PoolBalanceAfterdraw { get; set; }

    [JsonPropertyName("totalSaleAmount")]
    public string? TotalSaleAmount { get; set; }

    [JsonPropertyName("prizeLevelList")]
    public List<SportteryPrizeLevelDto>? PrizeLevelList { get; set; }
}

public class SportteryPrizeLevelDto
{
    [JsonPropertyName("prizeLevel")]
    public string? PrizeLevel { get; set; }

    [JsonPropertyName("group")]
    public string? Group { get; set; }

    [JsonPropertyName("stakeCount")]
    public string? StakeCount { get; set; }

    [JsonPropertyName("stakeAmount")]
    public string? StakeAmount { get; set; }

    [JsonPropertyName("stakeAmountFormat")]
    public string? StakeAmountFormat { get; set; }

    [JsonPropertyName("totalPrizeamount")]
    public string? TotalPrizeamount { get; set; }
}
