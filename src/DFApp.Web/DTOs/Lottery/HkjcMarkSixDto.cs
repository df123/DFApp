using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace DFApp.Web.DTOs.Lottery;

/// <summary>
/// 香港赛马会（HKJC）六合彩官方 GraphQL 响应 DTO
/// </summary>
public class HkjcGraphQlResponseDto
{
    [JsonPropertyName("data")]
    public HkjcGraphQlDataDto? Data { get; set; }
}

public class HkjcGraphQlDataDto
{
    [JsonPropertyName("lotteryDraws")]
    public List<HkjcDrawItemDto>? LotteryDraws { get; set; }
}

public class HkjcDrawItemDto
{
    [JsonPropertyName("id")]
    public string? Id { get; set; }

    [JsonPropertyName("year")]
    public string? Year { get; set; }

    [JsonPropertyName("no")]
    public int No { get; set; }

    [JsonPropertyName("openDate")]
    public string? OpenDate { get; set; }

    [JsonPropertyName("closeDate")]
    public string? CloseDate { get; set; }

    [JsonPropertyName("drawDate")]
    public string? DrawDate { get; set; }

    [JsonPropertyName("status")]
    public string? Status { get; set; }

    [JsonPropertyName("snowballName_ch")]
    public string? SnowballNameCh { get; set; }

    [JsonPropertyName("lotteryPool")]
    public HkjcLotteryPoolDto? LotteryPool { get; set; }

    [JsonPropertyName("drawResult")]
    public HkjcDrawResultDto? DrawResult { get; set; }
}

public class HkjcLotteryPoolDto
{
    [JsonPropertyName("sell")]
    public bool Sell { get; set; }

    [JsonPropertyName("status")]
    public string? Status { get; set; }

    [JsonPropertyName("totalInvestment")]
    public string? TotalInvestment { get; set; }

    [JsonPropertyName("jackpot")]
    public string? Jackpot { get; set; }

    [JsonPropertyName("unitBet")]
    public int UnitBet { get; set; }

    [JsonPropertyName("derivedFirstPrizeDiv")]
    public string? DerivedFirstPrizeDiv { get; set; }

    [JsonPropertyName("lotteryPrizes")]
    public List<HkjcPrizeDto>? LotteryPrizes { get; set; }
}

public class HkjcPrizeDto
{
    [JsonPropertyName("type")]
    public int Type { get; set; }

    [JsonPropertyName("winningUnit")]
    public int WinningUnit { get; set; }

    [JsonPropertyName("dividend")]
    public string? Dividend { get; set; }
}

public class HkjcDrawResultDto
{
    [JsonPropertyName("drawnNo")]
    public List<int>? DrawnNo { get; set; }

    [JsonPropertyName("xDrawnNo")]
    public int XDrawnNo { get; set; }
}
