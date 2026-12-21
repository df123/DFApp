using DFApp.Web.Services.Rss;
using DFApp.Rss;
using Xunit;

namespace DFApp.Web.Tests.Services;

public class RssWordEngineTests
{
    [Fact]
    public void MixedLanguagesAndAliases()
    {
        var engine = new WordSegmentService(WordSegmentService.Defaults);
        var tokens = engine.Segment("我喜欢看科幻电影 The Wandering Earth 日本語を勉強する Ｓ０２Ｅ０８ 1080p WEB-DL H.265 CHS");
        Assert.Contains(tokens, t => t.Word == "电影" && t.LanguageType == 0);
        Assert.Contains(tokens, t => t.Word == "wandering" && t.LanguageType == 1);
        Assert.Contains(tokens, t => t.Word == "勉強" && t.LanguageType == 2);
        Assert.DoesNotContain(tokens, t => t.Word is "the" or "を");
        foreach (var word in new[] { "S02E08", "1080p", "WEB-DL", "HEVC", "简体中文" })
            Assert.Contains(tokens, t => t.Word == word);
    }

    [Fact]
    public void ScriptBoundariesAndPublisher()
    {
        var engine = new WordSegmentService(WordSegmentService.Defaults);
        var hd = Assert.Single(engine.Rows(new RssMirrorItem { Title = "高清 高清 高清" }));
        Assert.Equal(3, hd.Count);
        var tokens = engine.Segment("[示例字幕组]東京です Hello电影 Beautiful avclub");
        Assert.Contains(tokens, t => t.Word == "示例字幕组" && t.Category == "发布组织");
        Assert.Contains(tokens, t => t.Word == "東京" && t.LanguageType == 2);
        Assert.Contains(tokens, t => t.Word == "电影" && t.LanguageType == 0);
        Assert.Contains(tokens, t => t.Word == "avclub" && t.LanguageType == 1);
        Assert.DoesNotContain(tokens, t => t.Word == "です");
    }

    [Fact]
    public void CountsAndOverrides()
    {
        var engine = new WordSegmentService([new("東京", LanguageType: 2), new("流浪地球2", "流浪地球"), new("高清", Stop:true)]);
        var rows = engine.Rows(new RssMirrorItem { Id = 9, Title = "東京 流浪地球2 高清 RSS rss RSS H.265 HEVC" });
        Assert.Equal(4, rows.Count);
        Assert.Contains(rows, r => r.Word == "東京" && r.LanguageType == 2);
        Assert.Contains(rows, r => r.Word == "流浪地球");
        Assert.Contains(rows, r => r.Word == "rss" && r.Count == 3);
        Assert.Contains(rows, r => r.Word == "HEVC" && r.Count == 2);
    }

    [Fact]
    public void FiltersGrammarAndKeepsVerbBaseForms()
    {
        var engine = new WordSegmentService(WordSegmentService.Defaults);
        var words = engine.Segment("で て た な 中 と し 大 人 女 X 123 720P 2026 走った 昨日は映画を見ました");
        Assert.All(words, t => Assert.True(t.Word.Length > 1));
        Assert.DoesNotContain(words, t => t.Word is "123" or "まし" or "ました");
        Assert.Contains(words, t => t.Word == "走る");
        Assert.Contains(words, t => t.Word == "見る");
        Assert.Contains(words, t => t.Word == "720P" && t.Category == "分辨率");
        Assert.Contains(words, t => t.Word == "2026" && t.Category == "年份");
    }

    [Fact]
    public void OptionsAndProtectedTermsTakePrecedence()
    {
        var engine = new WordSegmentService([new("X"), new("cat", Stop:true)],
            new(English:4, Japanese:1, DropNumbers:false));
        var words = engine.Segment("X RSS cat Hello 1234 東京 は テスト");
        Assert.DoesNotContain(words, t => t.Word is "rss" or "は" or "cat");
        Assert.Contains(words, t => t.Word == "X");
        Assert.Contains(words, t => t.Word == "1234");
        Assert.Contains(words, t => t.Word == "東京" && t.LanguageType == 2);
        Assert.Throws<DFApp.Web.Infrastructure.BusinessException>(() => new WordSegmentService([], new(Chinese:0)));
    }
}
