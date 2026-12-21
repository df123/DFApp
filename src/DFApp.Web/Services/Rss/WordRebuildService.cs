using System;
using System.Linq;
using System.Threading.Tasks;
using DFApp.Rss;
using DFApp.Web.Data;
using DFApp.Web.Infrastructure;
using SqlSugar;

namespace DFApp.Web.Services.Rss;

public class WordRebuildService(WordWorkspace workspace, TransientDbConnection db,
    ISqlSugarReadOnlyRepository<RssMirrorItem, long> items,
    ISqlSugarRepository<RssWordSegment, long> segments)
{
    private ISugarQueryable<RssMirrorItem> Query(RebuildRange range)
    {
        var query = items.GetQueryable();
        if (range.SourceId.HasValue) query = query.Where(i => i.RssSourceId == range.SourceId.Value);
        if (range.From.HasValue) query = query.Where(i => i.CreationTime >= range.From.Value);
        if (range.To.HasValue)
        {
            var end = range.To.Value.Date.AddDays(1);
            query = query.Where(i => i.CreationTime < end);
        }
        return query;
    }

    public async Task<object> QualityAsync()
    {
        var titles = await items.GetQueryable().CountAsync();
        var keywords = WordTrendService.FilterTags(segments.GetQueryable(), false);
        var totals = await keywords.Clone().GroupBy(s => s.LanguageType).Select(s => new
        {
            Language = s.LanguageType,
            Rows = SqlFunc.AggregateCount(s.Word),
            Singles = SqlFunc.AggregateSum(SqlFunc.IIF(s.Word.Length == 1, 1, 0))
        }).ToListAsync();
        var unique = await keywords.GroupBy(s => s.Word.ToLower()).Select(s => s.Word.ToLower()).CountAsync();
        return new
        {
            Titles = titles, Unique = unique, Rows = totals.Sum(t => t.Rows), Singles = totals.Sum(t => t.Singles),
            Languages = Enumerable.Range(0, 3).Select(i => totals.FirstOrDefault(t => t.Language == i)?.Rows ?? 0)
        };
    }

    public async Task<WordComparison> CompareAsync(WordDictionary draft)
    {
        if (draft.Rules == null) throw new BusinessException("缺少词典");
        var engine = new WordSegmentService(draft.Rules, draft.Filters);
        var sample = await items.GetQueryable().OrderBy("random()").Take(1000)
            .Select(i => new RssMirrorItem { Id = i.Id, Title = i.Title }).ToListAsync();
        var ids = sample.Select(i => i.Id).ToArray();
        var stored = new System.Collections.Generic.List<RssWordSegment>();
        foreach (var chunk in ids.Chunk(400))
        {
            stored.AddRange(await segments.GetQueryable().Where(s => chunk.Contains(s.RssMirrorItemId))
                .Select(s => new RssWordSegment { RssMirrorItemId = s.RssMirrorItemId, Word = s.Word,
                    Count = s.Count, LanguageType = s.LanguageType, PartOfSpeech = s.PartOfSpeech }).ToListAsync());
        }
        return WordQuality.Compare(sample, stored, engine);
    }

    public async Task<RebuildState> StartAsync(RebuildRange range)
    {
        if (range.From > range.To || range.To?.Date == DateTime.MaxValue.Date)
            throw new BusinessException("日期范围无效");
        var last = await Query(range).OrderByDescending(i => i.Id).Select(i => i.Id).FirstAsync();
        var total = await Query(range).Where(i => i.Id <= last).CountAsync();
        return workspace.Start(range, last, total);
    }

    public async Task BatchAsync(RebuildState state)
    {
        var engine = workspace.Engine;
        if (!ReferenceEquals(workspace.State, state) || state.Status != "running") return;
        var batch = await Query(state.Range!).Where(i => i.Id > state.Cursor && i.Id <= state.Last)
            .OrderBy(i => i.Id).Take(50)
            .Select(i => new RssMirrorItem { Id = i.Id, Title = i.Title, CreationTime = i.CreationTime }).ToListAsync();
        if (batch.Count == 0)
        {
            workspace.Advance(state, state with { Status = "completed" });
            return;
        }

        var ids = batch.Select(i => i.Id).ToArray();
        var rows = batch.SelectMany(engine.Rows).ToList();
        if (!ReferenceEquals(workspace.State, state)) return;
        db.Client.Ado.BeginTran();
        try
        {
            await segments.DeleteAsync(s => ids.Contains(s.RssMirrorItemId));
            var existing = (await items.GetQueryable().Where(i => ids.Contains(i.Id)).Select(i => i.Id).ToListAsync()).ToHashSet();
            foreach (var chunk in rows.Where(r => existing.Contains(r.RssMirrorItemId)).Chunk(100))
                await segments.InsertAsync(chunk.ToList());
            db.Client.Ado.CommitTran();
        }
        catch
        {
            db.Client.Ado.RollbackTran();
            throw;
        }
        workspace.Advance(state, state with
        {
            Cursor = ids[^1],
            Done = state.Done + batch.Count,
            Status = ids[^1] == state.Last ? "completed" : "running"
        });
    }
}
