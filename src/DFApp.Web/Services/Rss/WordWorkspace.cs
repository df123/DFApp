using System;
using System.IO;
using System.Text.Json;
using DFApp.Web.Infrastructure;
using Microsoft.Extensions.Hosting;

namespace DFApp.Web.Services.Rss;

public record WordDictionary(int Revision, WordRule[] Rules, WordFilters? Filters = null);
public record RebuildRange(long? SourceId = null, DateTime? From = null, DateTime? To = null);
public record RebuildState(string Status = "idle", long Cursor = 0, long Last = 0, int Done = 0,
    int Total = 0, RebuildRange? Range = null, int Version = WordSegmentService.Version, int Revision = 0);

public sealed class WordWorkspace
{
    private readonly string directory;
    private readonly object gate = new();
    private WordDictionary dictionary;
    private RebuildState state;
    private WordSegmentService engine;

    public WordWorkspace(IHostEnvironment environment)
    {
        directory = Path.Combine(environment.ContentRootPath, "App_Data", "rss-words");
        dictionary = Load<WordDictionary>("dictionary") ?? new(0, WordSegmentService.Defaults);
        dictionary = dictionary with { Filters = dictionary.Filters ?? new() };
        engine = new(dictionary.Rules, dictionary.Filters);
        state = Load<RebuildState>("rebuild") ?? new();
        if (state.Status == "running") state = state with { Status = "paused" };
    }

    private T? Load<T>(string name) where T : class
    {
        var file = Path.Combine(directory, name + ".json");
        return File.Exists(file) ? JsonSerializer.Deserialize<T>(File.ReadAllText(file)) : null;
    }

    private T Store<T>(string name, T value)
    {
        Directory.CreateDirectory(directory);
        var file = Path.Combine(directory, name + ".json");
        File.WriteAllText(file + ".tmp", JsonSerializer.Serialize(value));
        File.Move(file + ".tmp", file, true);
        return value;
    }

    public WordSegmentService Engine { get { lock (gate) return engine; } }
    public WordDictionary Dictionary { get { lock (gate) return dictionary; } }
    public RebuildState State { get { lock (gate) return state; } }

    public WordDictionary Save(WordDictionary input)
    {
        if (input.Rules == null) throw new BusinessException("缺少规则列表");
        var next = new WordSegmentService(input.Rules, input.Filters);
        lock (gate)
        {
            if (state.Status == "running") throw new BusinessException("请先暂停重建");
            if (dictionary.Revision != input.Revision) throw new BusinessException("词典已变更，请重新加载");
            dictionary = Store("dictionary", input with { Revision = input.Revision + 1 });
            engine = next;
            return dictionary;
        }
    }

    public RebuildState Start(RebuildRange range, long last, int total)
    {
        lock (gate)
        {
            if (state.Status == "running") throw new BusinessException("已有任务正在运行");
            return state = Store("rebuild", new RebuildState("running", Last:last, Total:total,
                Range:range, Revision:dictionary.Revision));
        }
    }

    public RebuildState Control(string action)
    {
        lock (gate)
        {
            if (action == "pause" && state.Status == "running")
                return state = Store("rebuild", state with { Status = "paused" });
            if (action == "resume" && state.Status is "paused" or "failed")
            {
                if (state.Revision != dictionary.Revision || state.Version != WordSegmentService.Version)
                    throw new BusinessException("词典或算法已变更，请重新开始任务");
                return state = Store("rebuild", state with { Status = "running" });
            }
            throw new BusinessException("当前任务状态不支持此操作");
        }
    }

    public void Advance(RebuildState before, RebuildState after)
    {
        lock (gate)
        {
            // 暂停时允许当前批次提交，下次从旧游标幂等重做。
            if (ReferenceEquals(state, before)) state = Store("rebuild", after);
        }
    }
}
