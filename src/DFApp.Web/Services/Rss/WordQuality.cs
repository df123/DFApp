using System;
using System.Collections.Generic;
using System.Linq;
using DFApp.Rss;

namespace DFApp.Web.Services.Rss;

public record QualitySummary(int Rows, int Unique, int Singles, int[] Languages, int Empty, int Tags, string[] Top);
public record WordComparison(int Titles, QualitySummary Before, QualitySummary After, int Stopped, int Lost);

public static class WordQuality
{
    public static WordComparison Compare(List<RssMirrorItem> sample, List<RssWordSegment> stored, WordSegmentService engine)
    {
        var stopped = 0;
        var proposed = new List<RssWordSegment>();
        foreach (var item in sample)
        {
            var terms = engine.Analyze(item.Title, out var removed);
            stopped += removed;
            proposed.AddRange(WordSegmentService.GroupRows(item, terms));
        }

        QualitySummary Describe(List<RssWordSegment> rows)
        {
            var keywords = rows.Where(r => !WordSegmentService.Tags.Contains(r.PartOfSpeech)).ToList();
            var groups = keywords.GroupBy(r => r.Word, StringComparer.OrdinalIgnoreCase).ToList();
            var top = groups.OrderByDescending(g => g.Sum(r => r.Count))
                .ThenBy(g => g.Key, StringComparer.Ordinal).Take(50).Select(g => g.Key).ToArray();
            return new(keywords.Count, groups.Count, keywords.Count(r => r.Word.Length == 1),
                [.. Enumerable.Range(0, 3).Select(i => keywords.Count(r => r.LanguageType == i))],
                sample.Count - rows.Select(r => r.RssMirrorItemId).Distinct().Count(), rows.Count - keywords.Count, top);
        }
        return new(sample.Count, Describe(stored), Describe(proposed), stopped,
            stored.Select(r => r.RssMirrorItemId).Except(proposed.Select(r => r.RssMirrorItemId)).Count());
    }
}
