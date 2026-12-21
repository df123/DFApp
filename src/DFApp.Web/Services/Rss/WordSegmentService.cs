using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using DFApp.Rss;
using DFApp.Web.Infrastructure;
using Lucene.Net.Analysis;
using Lucene.Net.Analysis.Cn.Smart;
using Lucene.Net.Analysis.Ja;
using Lucene.Net.Analysis.TokenAttributes;
using Lucene.Net.Util;

namespace DFApp.Web.Services.Rss;

public record WordRule(string Word, string? Replacement = null, string? Category = null,
    int? LanguageType = null, bool Stop = false);

public sealed class WordSegmentService : IWordSegmentService
{
    public const int Version = 2;
    private static readonly SmartChineseAnalyzer Chinese = new(LuceneVersion.LUCENE_48, false);
    private static readonly Regex Kana = new(@"[ぁ-ヿ]");
    private static readonly Regex Publisher = new(
        @"^\s*[【\[](?<name>[^】\]\r\n]{1,60}(?:组|組|字幕社|fansub))[】\]]",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex Parts = new(
        @"(?:(?<episode>S\d{1,3}E\d{1,4}|EP\d{1,4}|第\d+[集話话季])|(?<resolution>\d{3,4}[pi]|[248]K)|(?<codec>H[.\-]?26[45]|X26[45]|HEVC|AVC|AV1|AAC|FLAC|DTS)|(?<source>WEB[ .\-]?DL|BLU[ .\-]?RAY|WEBRIP))(?![a-z])|(?<subtitle>中文字幕|简体中文|繁体中文|简中|繁中|CHS|CHT|字幕)|(?<asian>[㐀-鿿ぁ-ヿ々]+)|(?<latin>[a-z0-9]+(?:['’][a-z]+)?)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled, TimeSpan.FromSeconds(1));
    private static readonly Dictionary<string, string> Aliases = new(StringComparer.OrdinalIgnoreCase)
    {
        ["H.265"]="HEVC", ["H-265"]="HEVC", ["H265"]="HEVC", ["H.264"]="AVC", ["H-264"]="AVC", ["H264"]="AVC",
        ["WEBDL"]="WEB-DL", ["WEB DL"]="WEB-DL", ["BLU-RAY"]="BluRay", ["BLU RAY"]="BluRay",
        ["简中"]="简体中文", ["CHS"]="简体中文", ["繁中"]="繁体中文", ["CHT"]="繁体中文"
    };
    public static WordRule[] Defaults => "的 了 是 一个 以及 the a an of and の を は が に です"
        .Split(' ').Select(w => new WordRule(w, Stop: true))
        .Concat(new WordRule[]
        {
            new("高清", Category: "画质"), new("蓝光原盘", Category: "资源类型"),
            new("杜比视界", Category: "视频技术"), new("完整版", Category: "版本")
        }).ToArray();

    private readonly Dictionary<string, WordRule> rules = new(StringComparer.OrdinalIgnoreCase);
    private readonly Regex? protectedTerms;

    public WordSegmentService(WordRule[] entries)
    {
        if (entries.Length > 2000) throw new BusinessException("词典最多支持 2000 条规则");
        foreach (var entry in entries)
        {
            if (entry == null || string.IsNullOrWhiteSpace(entry.Word) || entry.Word.Length > 80 ||
                entry.Replacement?.Length > 80 || entry.Category?.Length > 32 || entry.LanguageType is < 0 or > 2)
                throw new BusinessException("请检查词条、替换词、类别长度及语言");
            var word = entry.Word.Trim().Normalize(NormalizationForm.FormKC);
            if (!rules.TryAdd(word, entry with { Word = word }))
                throw new BusinessException($"词条重复：{word}");
        }

        var terms = rules.Values.Where(r => !r.Stop || r.Word.Length > 1 && !Kana.IsMatch(r.Word)).OrderByDescending(r => r.Word.Length)
            .Select(r => (char.IsAsciiLetterOrDigit(r.Word[0]) ? @"(?<![a-z0-9])" : "") +
                Regex.Escape(r.Word) + (char.IsAsciiLetterOrDigit(r.Word[^1]) ? @"(?![a-z0-9])" : "")).ToArray();
        if (terms.Length > 0)
            protectedTerms = new Regex(string.Join("|", terms), RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
                TimeSpan.FromSeconds(1));
    }

    public List<WordSegmentResult> Segment(string text)
    {
        var results = new List<WordSegmentResult>();
        if (string.IsNullOrWhiteSpace(text)) return results;
        var normalized = text.Normalize(NormalizationForm.FormKC);
        void Add(string raw, int language, string category)
        {
            if (rules.TryGetValue(raw, out var rule))
            {
                if (rule.Stop) return;
                language = rule.LanguageType ?? language;
                category = string.IsNullOrWhiteSpace(rule.Category) ? "自定义" : rule.Category.Trim();
                raw = string.IsNullOrWhiteSpace(rule.Replacement) ? rule.Word : rule.Replacement.Trim().Normalize(NormalizationForm.FormKC);
            }
            else if (Aliases.TryGetValue(raw, out var alias))
            {
                raw = alias;
                language = Language(alias);
            }
            else if (category == "英文") raw = raw.ToLowerInvariant();
            if (rules.TryGetValue(raw, out var canonical) && canonical.Stop) return;
            results.Add(new WordSegmentResult { Word = raw, LanguageType = language, Category = category });
        }

        void Parse(string part)
        {
            foreach (Match match in Parts.Matches(part))
            {
                var word = match.Value;
                if (match.Groups["asian"].Success)
                {
                    var japanese = Kana.IsMatch(word);
                    using TokenStream stream = japanese
                        ? new JapaneseTokenizer(new StringReader(word), null, true, JapaneseTokenizerMode.NORMAL)
                        : Chinese.GetTokenStream("title", new StringReader(word));
                    var term = stream.AddAttribute<ICharTermAttribute>();
                    stream.Reset();
                    while (stream.IncrementToken())
                        Add(term.ToString(), japanese ? 2 : 0, japanese ? "日文" : "中文");
                    stream.End();
                    continue;
                }
                var category = match.Groups["episode"].Success ? "季集" :
                    match.Groups["resolution"].Success ? "分辨率" :
                    match.Groups["codec"].Success ? "编码" :
                    match.Groups["source"].Success ? "来源" :
                    match.Groups["subtitle"].Success ? "字幕" :
                    int.TryParse(word, out var year) && year is >= 1900 and <= 2099 ? "年份" :
                    word.All(char.IsDigit) ? "数字" : "英文";
                Add(word, Language(word), category);
            }
        }

        var publisher = Publisher.Match(normalized);
        if (publisher.Success)
        {
            var name = publisher.Groups["name"].Value;
            Add(name, Language(name), "发布组织");
            normalized = normalized[publisher.Length..];
        }
        var offset = 0;
        if (protectedTerms != null)
        {
            foreach (Match match in protectedTerms.Matches(normalized))
            {
                Parse(normalized[offset..match.Index]);
                Add(match.Value, Language(match.Value), "自定义");
                offset = match.Index + match.Length;
            }
        }
        Parse(normalized[offset..]);
        return results;
    }

    private static int Language(string word) => Kana.IsMatch(word) ? 2 : word.Any(c => c >= '㐀' && c <= '鿿') ? 0 : 1;

    public List<RssWordSegment> Rows(RssMirrorItem item) => Segment(item.Title)
        .GroupBy(s => s.Word, StringComparer.OrdinalIgnoreCase)
        .Select(g => new RssWordSegment
        {
            RssMirrorItemId = item.Id, Word = g.Key, Count = g.Count(), LanguageType = g.First().LanguageType,
            PartOfSpeech = g.First().Category, CreationTime = item.CreationTime, ConcurrencyStamp = Guid.NewGuid().ToString()
        }).ToList();

    public Dictionary<string,int> SegmentAndCount(string text) => Segment(text)
        .GroupBy(s => s.Word, StringComparer.OrdinalIgnoreCase)
        .ToDictionary(g => g.Key, g => g.Count(), StringComparer.OrdinalIgnoreCase);
}
