using System.Linq;
using System.Threading.Tasks;
using DFApp.Web.Infrastructure;
using DFApp.Web.Permissions;
using DFApp.Web.Services.Rss;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace DFApp.Web.Controllers;

[ApiController, Authorize, Route("api/app/rss-word-tools")]
public class RssWordToolsController(ICurrentUser user, IPermissionChecker checker, WordWorkspace workspace,
    WordRebuildService rebuild, WordTrendService trends) : DFAppControllerBase(user, checker)
{
    [HttpGet("dictionary"), Permission(DFAppPermissions.Rss.Default)]
    public IActionResult Dictionary() => Success(workspace.Dictionary);

    [HttpPut("dictionary"), Permission(DFAppPermissions.Rss.Update), Authorize(Roles = "admin")]
    public IActionResult Save([FromBody] WordDictionary input) => Success(workspace.Save(input));

    [HttpGet("quality"), Permission(DFAppPermissions.Rss.Default)]
    public async Task<IActionResult> Quality() => Success(await rebuild.QualityAsync());

    [HttpPost("compare"), Permission(DFAppPermissions.Rss.Default), Authorize(Roles = "admin")]
    public async Task<IActionResult> Compare([FromBody] WordDictionary draft) =>
        Success(await rebuild.CompareAsync(draft));

    public record Sample(string Title);

    [HttpPost("preview"), Permission(DFAppPermissions.Rss.Default)]
    public IActionResult Preview([FromBody] Sample sample)
    {
        if (string.IsNullOrWhiteSpace(sample.Title) || sample.Title.Length > 2048)
            throw new BusinessException("请输入 1 至 2048 个字符");
        return Success(workspace.Engine.Rows(new DFApp.Rss.RssMirrorItem { Title = sample.Title })
            .Select(r => new { r.Word, r.LanguageType, Category = r.PartOfSpeech, r.Count }));
    }

    [HttpGet("rebuild"), Permission(DFAppPermissions.Rss.Default)]
    public IActionResult Status() => Success(workspace.State);

    [HttpPost("rebuild"), Permission(DFAppPermissions.Rss.Update), Authorize(Roles = "admin")]
    public async Task<IActionResult> Start([FromBody] RebuildRange range) => Success(await rebuild.StartAsync(range));

    [HttpPost("rebuild/{actionName}"), Permission(DFAppPermissions.Rss.Update), Authorize(Roles = "admin")]
    public IActionResult Control(string actionName) => Success(workspace.Control(actionName));

    [HttpGet("ranking"), Permission(DFAppPermissions.Rss.Default)]
    public async Task<IActionResult> Ranking(int days, string mode, long? sourceId, bool tagsOnly = false) =>
        Success(await trends.RankAsync(days, mode, sourceId, tagsOnly));

    [HttpGet("history"), Permission(DFAppPermissions.Rss.Default)]
    public async Task<IActionResult> History(string word, long? sourceId) =>
        Success(await trends.HistoryAsync(word, sourceId));
}
