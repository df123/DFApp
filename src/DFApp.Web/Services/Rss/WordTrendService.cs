using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using DFApp.Rss;
using DFApp.Web.Data;
using DFApp.Web.Infrastructure;
using Microsoft.Extensions.Caching.Memory;
using SqlSugar;

namespace DFApp.Web.Services.Rss;

public class TrendRow
{
    public string Word { get; set; } = "";
    public int Current { get; set; }
    public int Previous { get; set; }
    public DateTime FirstSeen { get; set; }
}

public class WordTrendService(ISqlSugarReadOnlyRepository<RssWordSegment, long> segments, IMemoryCache cache)
{
    internal static ISugarQueryable<RssWordSegment> FilterTags(ISugarQueryable<RssWordSegment> query, bool? tagsOnly)
    {
        var tags = WordSegmentService.Tags;
        return tagsOnly switch
        {
            true => query.Where(s => tags.Contains(s.PartOfSpeech)),
            false => query.Where(s => s.PartOfSpeech == null || !tags.Contains(s.PartOfSpeech)),
            null => query
        };
    }

    private ISugarQueryable<RssWordSegment> Query(long? sourceId)
    {
        var query = segments.GetQueryable();
        if (sourceId.HasValue)
            query = query.Where(s => SqlFunc.Subqueryable<RssMirrorItem>()
                .Where(i => i.Id == s.RssMirrorItemId && i.RssSourceId == sourceId.Value).Any());
        return query;
    }

    public async Task<List<TrendRow>> RankAsync(int days, string mode, long? sourceId, bool tagsOnly = false)
    {
        if (days is not (1 or 7 or 30) || mode is not ("hot" or "new" or "growth"))
            throw new BusinessException("不支持的趋势条件");
        var start = DateTime.Today.AddDays(1 - days);
        var previous = start.AddDays(-days);
        var key = ("rss-ranking", start, days, mode, sourceId, tagsOnly);
        if (cache.TryGetValue(key, out List<TrendRow>? cached)) return cached!;
        var query = FilterTags(Query(sourceId), tagsOnly);
        if (mode != "new") query = query.Where(s => s.CreationTime >= previous);
        var grouped = query.GroupBy(s => s.Word.ToLower()).Select(s => new TrendRow
        {
            Word = SqlFunc.AggregateMin(s.Word),
            Current = SqlFunc.AggregateSum(SqlFunc.IIF(s.CreationTime >= start, s.Count, 0)),
            Previous = SqlFunc.AggregateSum(SqlFunc.IIF(s.CreationTime < start, s.Count, 0)),
            FirstSeen = SqlFunc.AggregateMin(s.CreationTime)
        }).MergeTable().Where(r => r.Current > 0);
        if (mode == "new") grouped = grouped.Where(r => r.FirstSeen >= start);
        if (mode == "growth") grouped = grouped.Where(r => r.Current > r.Previous)
            .OrderByDescending(r => r.Current - r.Previous);
        var result = await grouped.OrderByDescending(r => r.Current).OrderBy(r => r.Word).Take(30).ToListAsync();
        return cache.Set(key, result, TimeSpan.FromMinutes(2));
    }

    public async Task<object> HistoryAsync(string word, long? sourceId)
    {
        if (string.IsNullOrWhiteSpace(word) || word.Length > 200) throw new BusinessException("分词无效");
        var start = DateTime.Today.AddDays(-29);
        return await Query(sourceId).Where(s => s.CreationTime >= start && s.Word.ToLower() == word.ToLower())
            .GroupBy(s => s.CreationTime.Date)
            .Select(s => new { Day = s.CreationTime.Date, Count = SqlFunc.AggregateSum(s.Count) })
            .OrderBy("Day asc").ToListAsync();
    }
}
