using DFApp.Lottery;
using DFApp.Web.Data;
using DFApp.Web.Data.Configuration;
using DFApp.Web.DTOs.Lottery;
using DFApp.Web.Mapping;
using DFApp.Web.Services.Lottery;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Quartz;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace DFApp.Web.Background;

/// <summary>
/// 彩票开奖结果定时任务
/// 每天晚上 23 点执行，从代理服务获取双色球(SSQ)和快乐8(KL8)的最新开奖数据并更新数据库
/// </summary>
public class LotteryResultJob : IJob
{
    private readonly ISqlSugarRepository<LotteryResult, long> _lotteryResultRepository;
    private readonly ISqlSugarReadOnlyRepository<LotteryResult, long> _resultReadOnly;
    private readonly ISqlSugarRepository<LotteryPrizegrades, long> _lotteryPrizegradesRepository;
    private readonly ISqlSugarReadOnlyRepository<LotteryPrizegrades, long> _prizegradesReadOnly;
    private readonly IConfigurationInfoRepository _configurationInfoRepository;
    private readonly LotteryMapper _mapper;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IConfiguration _configuration;
    private readonly ILogger<LotteryResultJob> _logger;
    private readonly TimeProvider _timeProvider;
    private readonly LotteryDataSyncService? _dataSyncService;

    // Quartz 每次执行都会创建新的 Job 实例，防并发锁必须用 static（手动触发可能与定时任务重叠）
    private static readonly SemaphoreSlim _executionLock = new(1, 1);

    public LotteryResultJob(
        ISqlSugarRepository<LotteryResult, long> lotteryResultRepository,
        ISqlSugarReadOnlyRepository<LotteryResult, long> resultReadOnly,
        ISqlSugarRepository<LotteryPrizegrades, long> lotteryPrizegradesRepository,
        ISqlSugarReadOnlyRepository<LotteryPrizegrades, long> prizegradesReadOnly,
        IConfigurationInfoRepository configurationInfoRepository,
        LotteryMapper mapper,
        IHttpClientFactory httpClientFactory,
        IConfiguration configuration,
        ILogger<LotteryResultJob> logger,
        TimeProvider? timeProvider = null,
        LotteryDataSyncService? dataSyncService = null)
    {
        _lotteryResultRepository = lotteryResultRepository;
        _resultReadOnly = resultReadOnly;
        _lotteryPrizegradesRepository = lotteryPrizegradesRepository;
        _prizegradesReadOnly = prizegradesReadOnly;
        _configurationInfoRepository = configurationInfoRepository;
        _mapper = mapper;
        _httpClientFactory = httpClientFactory;
        _configuration = configuration;
        _logger = logger;
        _timeProvider = timeProvider ?? TimeProvider.System;
        _dataSyncService = dataSyncService;
    }

    public async Task Execute(IJobExecutionContext context)
    {
        if (!await _executionLock.WaitAsync(0))
        {
            _logger.LogWarning("开奖补数任务已在执行中，跳过本次触发");
            return;
        }

        try
        {
            // 处理双色球（SSQ），失败不影响其他彩票类型
            try
            {
                await StartWork(LotteryConst.SSQ, LotteryConst.SSQ_ENG, LotteryConst.SSQ_START_CODE);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "处理双色球(SSQ)时发生异常，将继续处理其他彩票类型");
            }

            // 处理快乐8（KL8），失败不影响其他彩票类型
            try
            {
                await StartWork(LotteryConst.KL8, LotteryConst.KL8_ENG, LotteryConst.KL8_STRAT_CODE);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "处理快乐8(KL8)时发生异常，将继续处理其他彩票类型");
            }

            // 同步扩展官方彩种（七乐彩、超级大乐透、7星彩、排列5）
            if (_dataSyncService != null)
            {
                try
                {
                    var summary = await _dataSyncService.SyncExtendedGamesScheduledAsync();
                    _logger.LogInformation("扩展彩种定时同步结束：{Message}", summary.Message);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "同步扩展彩种时发生异常");
                }
            }
        }
        finally
        {
            _executionLock.Release();
        }
    }

    private async Task StartWork(string lotteryType, string lotteryTypeEng, string code)
    {
        _logger.LogInformation("开始任务......{LotteryType} (英文类型: {LotteryTypeEng}, 起始代码: {Code})", lotteryType, lotteryTypeEng, code);

        try
        {
            // 检查是否已有数据
            _logger.LogInformation("检查数据库中是否存在彩票类型为 {LotteryType} 且代码为 {Code} 的数据", lotteryType, code);
            List<LotteryResult> result = await _resultReadOnly.GetListAsync(item => item.Code == code && item.Name == lotteryType);
            _logger.LogInformation("查询到 {Count} 条历史数据", result?.Count ?? 0);

            if (result == null || result.Count <= 0)
            {
                _logger.LogInformation("未找到历史数据，开始获取所有历史数据");
                string dayStart, dayEnd;
                dayStart = "2013-01-01"; // KL8的开始时间是2020年，小于2013年所有可以直接用2013
                dayEnd = _timeProvider.GetLocalNow().DateTime.ToString("yyyy-MM-dd");
                _logger.LogInformation("获取历史数据范围: {DayStart} 至 {DayEnd}", dayStart, dayEnd);
                await GetAllLotteryResults(dayStart, dayEnd, 1, lotteryTypeEng);
            }
            else
            {
                _logger.LogInformation("已存在历史数据，跳过历史数据获取");
            }

            // 检查是否需要获取最新数据
            var now = _timeProvider.GetLocalNow().DateTime;
            bool shouldFetchLatest = now.DayOfWeek == DayOfWeek.Sunday
                || now.DayOfWeek == DayOfWeek.Thursday
                || now.DayOfWeek == DayOfWeek.Tuesday
                || lotteryType == LotteryConst.KL8;

            _logger.LogInformation("是否需要获取最新数据: {ShouldFetchLatest} (当前星期: {DayOfWeek})", shouldFetchLatest, now.DayOfWeek);

            if (shouldFetchLatest)
            {
                string day = now.ToString("yyyy-MM-dd");
                _logger.LogInformation("检查今天 ({Day}) 是否已有 {LotteryType} 数据", day, lotteryType);
                // 必须按彩种过滤：否则其他彩种（快乐8 每天开奖）先写入后，当前彩种会误判今天已有数据而跳过
                List<LotteryResult> result1 = await _resultReadOnly.GetListAsync(item => item.Name == lotteryType && item.Date != null && item.Date.StartsWith(day));
                _logger.LogInformation("今天的数据条数: {Count}", result1?.Count ?? 0);

                if (result1 == null || result1.Count <= 0)
                {
                    _logger.LogInformation("今天没有数据，开始获取最新数据");

                    _logger.LogInformation("开始更新奖级信息");
                    try
                    {
                        await UpdatePrizegrades(lotteryType, lotteryTypeEng);
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, "更新奖级信息时发生异常，继续获取最新数据");
                    }

                    _logger.LogInformation("获取最新一期开奖结果作为起始点");
                    // 按彩种过滤：快乐8 期号比双色球更新，不能拿别的彩种的最新日期当起点
                    LotteryResult lotteryResult = _resultReadOnly.GetQueryable()
                        .Where(x => x.Name == lotteryType)
                        .OrderByDescending(x => x.Code)
                        .First();
                    string dayStart = (lotteryResult.Date!.Split('('))[0];
                    _logger.LogInformation("从 {DayStart} 开始获取最新数据", dayStart);

                    // 上游 pageNo 从 1 开始（pageNo=0 返回 404）
                    await GetCurrentLotteryResult(dayStart, 1, lotteryTypeEng);
                    _logger.LogInformation("最新数据获取完成");
                }
                else
                {
                    _logger.LogInformation("今天已有数据，跳过最新数据获取");
                }
            }

            _logger.LogInformation("任务成功结束......{LotteryType}", lotteryType);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "任务执行失败......{LotteryType}", lotteryType);
            throw;
        }
    }

    /// <summary>
    /// 逐条处理开奖结果，每条独立写入数据库，某条失败不影响其他条目
    /// </summary>
    private async Task ProcessResultsIndividually(List<DFApp.Web.DTOs.Lottery.ResultItemDto> items)
    {
        int successCount = 0;
        int skipCount = 0;
        int failCount = 0;

        foreach (var item in items)
        {
            try
            {
                // 按期号+彩票类型去重检查
                bool exists = await _resultReadOnly.AnyAsync(r => r.Code == item.Code && r.Name == item.Name);
                if (exists)
                {
                    _logger.LogDebug("跳过已存在的记录 - 彩票类型: {Name}, 期号: {Code}", item.Name, item.Code);
                    skipCount++;
                    continue;
                }

                LotteryResult entity = _mapper.MapToEntityFromResultItem(item);
                // 使用 InsertReturnIdAsync 获取自增 Id，InsertAsync 不会回填自增主键
                entity.Id = await _lotteryResultRepository.InsertReturnIdAsync(entity);
                successCount++;

                // 同时写入该条结果对应的奖级信息
                if (item.Prizegrades != null && item.Prizegrades.Count > 0)
                {
                    var prizeEntities = item.Prizegrades.Select(pg =>
                    {
                        var prizeEntity = _mapper.MapToEntityFromPrizegradesItem(pg);
                        prizeEntity.LotteryResultId = entity.Id;
                        return prizeEntity;
                    }).ToList();

                    await _lotteryPrizegradesRepository.InsertAsync(prizeEntities);
                }
            }
            catch (Exception ex)
            {
                failCount++;
                _logger.LogError(ex, "逐条写入失败 - 彩票类型: {Name}, 期号: {Code}，继续处理下一条", item.Name, item.Code);
            }
        }

        _logger.LogInformation("逐条处理完成 - 成功: {Success}, 跳过(已存在): {Skip}, 失败: {Fail}", successCount, skipCount, failCount);
    }

    private async Task GetCurrentLotteryResult(string dayStart, int pageNo, string lotteryType)
    {
        string dayEnd = _timeProvider.GetLocalNow().DateTime.ToString("yyyy-MM-dd");
        _logger.LogInformation("获取当前彩票结果 - 起始日期: {DayStart}, 结束日期: {DayEnd}, 彩票类型: {LotteryType}, 页码: {PageNo}", dayStart, dayEnd, lotteryType, pageNo);

        LotteryInputDto dto = await GetLotteryResult(dayStart, dayEnd, pageNo, lotteryType);

        if (dto.Result != null && dto.Result.Count > 0)
        {
            _logger.LogInformation("获取到 {Count} 条数据，开始逐条处理", dto.Result.Count);
            await ProcessResultsIndividually(dto.Result);

            if (dto.PageNo < dto.PageNum)
            {
                _logger.LogInformation("当前页 {PageNo} 小于总页数 {PageNum}，继续获取下一页数据", dto.PageNo, dto.PageNum);
                await GetCurrentLotteryResult(dayStart, pageNo + 1, lotteryType);
            }
            else
            {
                _logger.LogInformation("已获取所有页数据，当前页 {PageNo}，总页数 {PageNum}", dto.PageNo, dto.PageNum);
            }
        }
        else
        {
            _logger.LogInformation("未获取到任何数据，结束当前彩票类型的数据获取");
        }
    }

    private async Task GetAllLotteryResults(string dayStart, string dayEnd, int pageNo, string lotteryType)
    {
        _logger.LogInformation("获取所有历史彩票结果 - 起始日期: {DayStart}, 结束日期: {DayEnd}, 彩票类型: {LotteryType}, 页码: {PageNo}", dayStart, dayEnd, lotteryType, pageNo);

        LotteryInputDto dto = await GetLotteryResult(dayStart, dayEnd, pageNo, lotteryType);

        if (dto.Result != null && dto.Result.Count > 0)
        {
            _logger.LogInformation("获取到 {Count} 条历史数据，开始逐条处理", dto.Result.Count);
            await ProcessResultsIndividually(dto.Result);

            if (dto.PageNo < dto.PageNum)
            {
                _logger.LogInformation("当前页 {PageNo} 小于总页数 {PageNum}，继续获取下一页历史数据", dto.PageNo, dto.PageNum);
                await GetAllLotteryResults(dayStart, dayEnd, pageNo + 1, lotteryType);
            }
            else
            {
                _logger.LogInformation("已获取所有历史页数据，当前页 {PageNo}，总页数 {PageNum}", dto.PageNo, dto.PageNum);
            }
        }
        else
        {
            _logger.LogInformation("未获取到任何历史数据，结束历史数据获取");
        }
    }

    private async Task UpdatePrizegrades(string lotteryType, string lotteryTypeEng)
    {
        _logger.LogInformation("开始更新奖级信息 - 彩票类型: {LotteryType} (英文: {LotteryTypeEng})", lotteryType, lotteryTypeEng);

        try
        {
            // 查询该彩票类型的所有结果
            _logger.LogInformation("查询彩票类型为 {LotteryType} 的所有结果", lotteryType);
            var allResults = await _resultReadOnly.GetListAsync(x => x.Name == lotteryType);
            _logger.LogInformation("查询到 {Count} 条彩票结果记录", allResults.Count);

            if (allResults.Count == 0)
            {
                _logger.LogInformation("没有找到任何彩票结果记录，跳过奖级更新");
                return;
            }

            // 查询已有奖级的结果ID集合
            var resultIds = allResults.Select(r => r.Id).ToList();
            var existingPrizegrades = await _prizegradesReadOnly.GetListAsync(p => resultIds.Contains(p.LotteryResultId));
            var prizeResultIdSet = existingPrizegrades.Select(p => p.LotteryResultId).ToHashSet();

            int noPrizeCount = allResults.Count(r => !prizeResultIdSet.Contains(r.Id));
            _logger.LogInformation("其中 {NoPrizeCount} 条记录没有奖级信息", noPrizeCount);

            int processedCount = 0;
            foreach (var item in allResults)
            {
                if (!prizeResultIdSet.Contains(item.Id))
                {
                    _logger.LogInformation("处理彩票结果 ID: {Id}, 代码: {Code}, 日期: {Date}", item.Id, item.Code, item.Date);

                    try
                    {
                        string dayStart = (item.Date!.Split('('))[0];
                        _logger.LogInformation("获取 {DayStart} 的奖级信息", dayStart);

                        LotteryInputDto dto = await GetLotteryResult(dayStart, dayStart, 1, lotteryTypeEng);

                        if (dto.Result != null && dto.Result.Count > 0)
                        {
                            _logger.LogInformation("获取到 {Count} 条奖级数据", dto.Result.Count);

                            foreach (var resultItem in dto.Result)
                            {
                                if (resultItem.Prizegrades != null && resultItem.Prizegrades.Count > 0)
                                {
                                    _logger.LogInformation("为彩票结果 ID: {Id} 添加 {PrizeCount} 条奖级信息", item.Id, resultItem.Prizegrades.Count);

                                    var prizeEntities = resultItem.Prizegrades.Select(pg =>
                                    {
                                        var entity = _mapper.MapToEntityFromPrizegradesItem(pg);
                                        entity.LotteryResultId = item.Id;
                                        return entity;
                                    }).ToList();

                                    await _lotteryPrizegradesRepository.InsertAsync(prizeEntities);
                                    processedCount++;
                                }
                                else
                                {
                                    _logger.LogWarning("彩票结果代码: {Code} 没有奖级信息", resultItem.Code);
                                }
                            }
                        }
                        else
                        {
                            _logger.LogWarning("未获取到 {DayStart} 的奖级数据", dayStart);
                        }
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, "处理彩票结果 ID: {Id} 的奖级信息时发生异常", item.Id);
                    }
                }
            }

            _logger.LogInformation("奖级信息更新完成，共处理 {ProcessedCount} 条记录", processedCount);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "更新奖级信息时发生异常");
            throw;
        }
    }

    private async Task<LotteryInputDto> GetLotteryResult(string dayStart, string dayEnd, int pageNo, string lotteryType)
    {
        string proxyServerUrl = LotteryConst.GetLotteryProxyUrl(_configuration);
        string requestUrl = $"{proxyServerUrl}/api/proxy/lottery/findDrawNotice?name={lotteryType}&dayStart={dayStart}&dayEnd={dayEnd}&pageNo={pageNo}&pageSize=30&week=&systemType=PC";

        _logger.LogInformation("开始通过代理获取彩票数据 - 彩票类型: {LotteryType}, 开始日期: {DayStart}, 结束日期: {DayEnd}, 页码: {PageNo}", lotteryType, dayStart, dayEnd, pageNo);

        const int maxRetries = 3;
        const int retryDelaySeconds = 5;

        for (int attempt = 1; attempt <= maxRetries; attempt++)
        {
            try
            {
                using var client = _httpClientFactory.CreateClient();
                client.Timeout = TimeSpan.FromSeconds(60);

                _logger.LogInformation("发送代理HTTP请求 (尝试 {Attempt}/{MaxRetries})...", attempt, maxRetries);

                using var request = new HttpRequestMessage(HttpMethod.Get, requestUrl);
                string? proxyToken = await LotteryConst.GetLotteryProxyTokenAsync(_configurationInfoRepository);
                if (!string.IsNullOrEmpty(proxyToken))
                {
                    request.Headers.Add("X-Proxy-Token", proxyToken);
                }

                using HttpResponseMessage message = await client.SendAsync(request);

                _logger.LogInformation("代理HTTP响应状态码: {StatusCode} ({Status})", (int)message.StatusCode, message.StatusCode);

                string responseContent = await message.Content.ReadAsStringAsync();

                if (!message.IsSuccessStatusCode)
                {
                    _logger.LogError("代理请求失败 - 状态码: {StatusCode}, 响应内容: {Content}",
                        (int)message.StatusCode,
                        responseContent.Length > 500 ? responseContent.Substring(0, 500) : responseContent);

                    if ((int)message.StatusCode == 502 || (int)message.StatusCode == 504)
                    {
                        if (attempt < maxRetries)
                        {
                            _logger.LogWarning("遇到网关错误 {StatusCode}，等待 {Delay} 秒后重试 (尝试 {Attempt}/{MaxRetries})",
                                (int)message.StatusCode, retryDelaySeconds * attempt, attempt, maxRetries);
                            await Task.Delay(TimeSpan.FromSeconds(retryDelaySeconds * attempt));
                            continue;
                        }

                        throw new HttpRequestException(
                            $"代理请求在 {maxRetries} 次尝试后仍然失败，最后状态码: {(int)message.StatusCode}，响应: {(responseContent.Length > 200 ? responseContent.Substring(0, 200) : responseContent)}");
                    }

                    throw new HttpRequestException(
                        $"代理请求失败，状态码: {(int)message.StatusCode}，响应: {(responseContent.Length > 200 ? responseContent.Substring(0, 200) : responseContent)}");
                }

                _logger.LogInformation("代理响应内容长度: {Length} 字符", responseContent.Length);

                if (responseContent.Length > 500)
                {
                    _logger.LogInformation("代理响应内容前500字符: {Content}...", responseContent.Substring(0, 500));
                }
                else
                {
                    _logger.LogInformation("代理响应内容: {Content}", responseContent);
                }

                LotteryInputDto? dto = JsonSerializer.Deserialize<LotteryInputDto>(responseContent);

                if (dto == null)
                {
                    _logger.LogWarning("反序列化代理响应失败，响应为null，创建空对象");
                    dto = new LotteryInputDto();
                }
                else
                {
                    _logger.LogInformation("反序列化代理响应成功 - 总数据量: {Total}, 当前页: {PageNo}/{PageNum}, 每页大小: {PageSize}", dto.Total, dto.PageNo, dto.PageNum, dto.PageSize);

                    if (dto.Result != null)
                    {
                        _logger.LogInformation("当前页数据条数: {Count}", dto.Result.Count);

                        if (dto.Result.Count > 0)
                        {
                            var firstResult = dto.Result[0];
                            _logger.LogInformation("第一条数据 - 彩票类型: {Name}, 期号: {Code}, 开奖日期: {Date}, 红球: {Red}, 蓝球: {Blue}", firstResult.Name, firstResult.Code, firstResult.Date, firstResult.Red, firstResult.Blue);
                        }
                    }
                    else
                    {
                        _logger.LogWarning("代理响应中的Result字段为null");
                    }
                }

                return dto;
            }
            catch (HttpRequestException)
            {
                throw;
            }
            catch (JsonException ex)
            {
                _logger.LogError(ex, "代理JSON解析异常: {Message}", ex.Message);
                throw;
            }
            catch (TaskCanceledException ex)
            {
                _logger.LogError(ex, "代理请求超时 (尝试 {Attempt}/{MaxRetries}): {Message}", attempt, maxRetries, ex.Message);

                if (attempt == maxRetries)
                {
                    throw;
                }

                await Task.Delay(TimeSpan.FromSeconds(retryDelaySeconds * attempt));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "代理未知异常 (尝试 {Attempt}/{MaxRetries}): {Message}", attempt, maxRetries, ex.Message);

                if (attempt == maxRetries)
                {
                    throw;
                }

                await Task.Delay(TimeSpan.FromSeconds(retryDelaySeconds * attempt));
            }
        }

        throw new InvalidOperationException($"获取彩票数据失败，已重试 {maxRetries} 次");
    }
}
