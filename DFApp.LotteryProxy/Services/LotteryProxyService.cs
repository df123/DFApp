using DFApp.LotteryProxy.Models;
using Microsoft.AspNetCore.Http;
using System.Diagnostics;
using System.Net.Http.Headers;
using System.Text.Json;

namespace DFApp.LotteryProxy.Services;

/// <summary>
/// 彩票API代理服务
/// 日志约定：每个请求只输出一行汇总（[代理] 前缀），过程细节一律 Debug，避免容器日志刷屏
/// </summary>
public class LotteryProxyService
{
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ILogger<LotteryProxyService> _logger;
    private readonly ProxySettings _proxySettings;

    public LotteryProxyService(
        IHttpClientFactory httpClientFactory,
        ILogger<LotteryProxyService> logger,
        ProxySettings proxySettings)
    {
        _httpClientFactory = httpClientFactory;
        _logger = logger;
        _proxySettings = proxySettings;
    }

    /// <summary>
    /// 代理福彩开奖数据请求
    /// </summary>
    /// <param name="queryString">查询字符串</param>
    /// <returns>响应内容</returns>
    public async Task<IResult> ProxyRequestAsync(string queryString)
    {
        var targetUrl = $"/cwl_admin/front/cwlkj/search/kjxx/findDrawNotice?{queryString}";
        var summary = SummarizeQuery(queryString);
        return await ExecuteProxyGetAsync(
            baseUrl: _proxySettings.TargetBaseUrl,
            relativeUrl: targetUrl,
            summary: summary,
            referer: null);
    }

    /// <summary>
    /// 代理体彩历史开奖数据请求
    /// </summary>
    /// <param name="queryString">查询字符串</param>
    /// <returns>响应内容</returns>
    public async Task<IResult> ProxySportteryRequestAsync(string queryString)
    {
        var targetUrl = $"/gateway/lottery/getHistoryPageListV1.qry?{queryString}";
        var summary = SummarizeSportteryQuery(queryString);
        return await ExecuteProxyGetAsync(
            baseUrl: _proxySettings.SportteryTargetBaseUrl,
            relativeUrl: targetUrl,
            summary: $"[体彩] {summary}",
            referer: "https://static.sporttery.cn/");
    }

    private async Task<IResult> ExecuteProxyGetAsync(string baseUrl, string relativeUrl, string summary, string? referer)
    {
        var stopwatch = Stopwatch.StartNew();

        _logger.LogDebug("代理请求到目标URL: {BaseUrl}{TargetUrl}", baseUrl, relativeUrl);

        using var client = _httpClientFactory.CreateClient();
        var baseUri = new Uri(baseUrl);
        client.BaseAddress = baseUri;

        // 配置请求头，模拟真实浏览器
        ConfigureClientHeaders(client, baseUri.Host, referer);

        var maxRetries = _proxySettings.RetryCount;
        var retryDelay = TimeSpan.FromSeconds(_proxySettings.RetryDelaySeconds);

        for (int attempt = 1; attempt <= maxRetries; attempt++)
        {
            try
            {
                _logger.LogDebug("发送请求 (尝试 {Attempt}/{MaxRetries})", attempt, maxRetries);

                using var response = await client.GetAsync(relativeUrl);

                _logger.LogDebug("收到响应 - 状态码: {StatusCode}", response.StatusCode);

                if (response.IsSuccessStatusCode)
                {
                    // 使用UTF-8编码读取响应内容
                    var content = await response.Content.ReadAsStringAsync();

                    // 检查响应内容是否为有效的JSON
                    if (string.IsNullOrWhiteSpace(content))
                    {
                        _logger.LogWarning("[代理] {Query} → 空响应，{Elapsed}ms（尝试 {Attempt}/{MaxRetries}）",
                            summary, stopwatch.ElapsedMilliseconds, attempt, maxRetries);
                        return Results.Problem(
                            detail: "目标服务器返回空响应",
                            statusCode: (int)System.Net.HttpStatusCode.BadGateway,
                            title: "代理请求失败"
                        );
                    }

                    // 检查响应内容是否为HTML（错误页面）
                    if (content.StartsWith("<!DOCTYPE html>") || content.StartsWith("<html"))
                    {
                        _logger.LogWarning("[代理] {Query} → 返回HTML错误页（疑似被拦截），{Length}字符，{Elapsed}ms",
                            summary, content.Length, stopwatch.ElapsedMilliseconds);
                        return Results.Problem(
                            detail: "目标服务器返回错误页面，可能是访问被拒绝",
                            statusCode: (int)System.Net.HttpStatusCode.BadGateway,
                            title: "代理请求失败"
                        );
                    }

                    // 记录响应内容的前500字符用于调试
                    if (content.Length > 500)
                    {
                        _logger.LogDebug("响应内容前500字符: {Content}", content.Substring(0, 500));
                    }
                    else
                    {
                        _logger.LogDebug("响应内容: {Content}", content);
                    }

                    // 成功：单行汇总（常规日志里每个请求仅此一行）
                    _logger.LogInformation("[代理] {Query} → {StatusCode}，{Length}字符，{Elapsed}ms（尝试 {Attempt}/{MaxRetries}）",
                        summary, (int)response.StatusCode, content.Length, stopwatch.ElapsedMilliseconds, attempt, maxRetries);

                    // 设置响应头
                    var headers = new Dictionary<string, string>
                    {
                        { "Content-Type", "application/json; charset=utf-8" },
                        { "Access-Control-Allow-Origin", "*" },
                        { "Access-Control-Allow-Methods", "GET, POST, OPTIONS" },
                        { "Access-Control-Allow-Headers", "Content-Type, Authorization" }
                    };

                    return Results.Content(content, "application/json");
                }
                else if (response.StatusCode == System.Net.HttpStatusCode.Forbidden)
                {
                    _logger.LogWarning("[代理] {Query} → 403 拒绝访问（疑似反爬拦截），{Elapsed}ms",
                        summary, stopwatch.ElapsedMilliseconds);
                    return Results.Problem(
                        detail: "目标服务器拒绝访问，可能被反爬虫机制拦截",
                        statusCode: (int)System.Net.HttpStatusCode.BadGateway,
                        title: "代理请求失败"
                    );
                }
                else
                {
                    if (attempt == maxRetries)
                    {
                        _logger.LogWarning("[代理] {Query} → {StatusCode}，重试 {MaxRetries} 次后放弃，{Elapsed}ms",
                            summary, (int)response.StatusCode, maxRetries, stopwatch.ElapsedMilliseconds);
                        return Results.Problem(
                            detail: $"目标服务器返回错误: {response.StatusCode}",
                            statusCode: (int)System.Net.HttpStatusCode.BadGateway,
                            title: "代理请求失败"
                        );
                    }

                    _logger.LogDebug("目标服务器返回错误状态码: {StatusCode}，等待重试", response.StatusCode);
                }
            }
            catch (HttpRequestException ex)
            {
                if (attempt == maxRetries)
                {
                    _logger.LogError(ex, "[代理] {Query} → HTTP异常，重试 {MaxRetries} 次后放弃，{Elapsed}ms",
                        summary, maxRetries, stopwatch.ElapsedMilliseconds);
                    return Results.Problem(
                        detail: $"HTTP请求异常: {ex.Message}",
                        statusCode: (int)System.Net.HttpStatusCode.BadGateway,
                        title: "代理请求失败"
                    );
                }

                _logger.LogDebug("HTTP请求异常 (尝试 {Attempt}/{MaxRetries}): {Message}", attempt, maxRetries, ex.Message);
            }
            catch (TaskCanceledException ex)
            {
                if (attempt == maxRetries)
                {
                    _logger.LogError(ex, "[代理] {Query} → 请求超时，重试 {MaxRetries} 次后放弃，{Elapsed}ms",
                        summary, maxRetries, stopwatch.ElapsedMilliseconds);
                    return Results.Problem(
                        detail: $"请求超时: {ex.Message}",
                        statusCode: (int)System.Net.HttpStatusCode.GatewayTimeout,
                        title: "代理请求超时"
                    );
                }

                _logger.LogDebug("请求超时 (尝试 {Attempt}/{MaxRetries}): {Message}", attempt, maxRetries, ex.Message);
            }
            catch (Exception ex)
            {
                if (attempt == maxRetries)
                {
                    _logger.LogError(ex, "[代理] {Query} → 未知异常，重试 {MaxRetries} 次后放弃，{Elapsed}ms",
                        summary, maxRetries, stopwatch.ElapsedMilliseconds);
                    return Results.Problem(
                        detail: $"未知异常: {ex.Message}",
                        statusCode: (int)System.Net.HttpStatusCode.InternalServerError,
                        title: "代理请求失败"
                    );
                }

                _logger.LogDebug("未知异常 (尝试 {Attempt}/{MaxRetries}): {Message}", attempt, maxRetries, ex.Message);
            }

            // 如果不是最后一次尝试，等待后重试
            if (attempt < maxRetries)
            {
                _logger.LogDebug("等待 {DelaySeconds} 秒后重试...", retryDelay.TotalSeconds);
                await Task.Delay(retryDelay);
            }
        }

        _logger.LogError("[代理] {Query} → 未知错误，{Elapsed}ms", summary, stopwatch.ElapsedMilliseconds);
        return Results.Problem(
            detail: "未知错误",
            statusCode: (int)System.Net.HttpStatusCode.InternalServerError,
            title: "代理请求失败"
        );
    }

    /// <summary>
    /// 压缩查询串为关键参数，避免整段 URL 刷屏
    /// </summary>
    private static string SummarizeQuery(string queryString)
    {
        var parameters = queryString.Split('&', StringSplitOptions.RemoveEmptyEntries)
            .Select(kv => kv.Split('=', 2))
            .ToDictionary(kv => kv[0], kv => kv.Length > 1 ? Uri.UnescapeDataString(kv[1]) : "");

        return string.Join(" ", new[] { "name", "dayStart", "dayEnd", "pageNo", "pageSize" }
            .Select(k => $"{k}={parameters.GetValueOrDefault(k, "")}"));
    }

    /// <summary>
    /// 压缩体彩查询串为关键参数
    /// </summary>
    private static string SummarizeSportteryQuery(string queryString)
    {
        var parameters = queryString.Split('&', StringSplitOptions.RemoveEmptyEntries)
            .Select(kv => kv.Split('=', 2))
            .ToDictionary(kv => kv[0], kv => kv.Length > 1 ? Uri.UnescapeDataString(kv[1]) : "");

        return string.Join(" ", new[] { "gameNo", "pageNo", "pageSize" }
            .Select(k => $"{k}={parameters.GetValueOrDefault(k, "")}"));
    }

    /// <summary>
    /// 配置HTTP客户端请求头
    /// </summary>
    private void ConfigureClientHeaders(HttpClient client, string host, string? referer)
    {
        client.Timeout = TimeSpan.FromSeconds(_proxySettings.TimeoutSeconds);

        // 清除默认请求头
        client.DefaultRequestHeaders.Clear();

        client.DefaultRequestHeaders.Add("Host", host);
        client.DefaultRequestHeaders.Add("User-Agent", "Mozilla/5.0 (X11; Linux x86_64; rv:102.0) Gecko/20100101 Firefox/102.0");
        client.DefaultRequestHeaders.Add("Accept", "application/json, text/plain, */*");
        client.DefaultRequestHeaders.Add("Accept-Language", "zh-CN,zh;q=0.9,en;q=0.5");
        if (!string.IsNullOrEmpty(referer))
        {
            client.DefaultRequestHeaders.Add("Referer", referer);
        }

        _logger.LogDebug("已配置HTTP客户端请求头");
    }
}
