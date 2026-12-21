using System;
using System.Diagnostics;
using System.Threading.Tasks;
using DFApp.Web.Services.Rss;
using Microsoft.Extensions.Logging;
using Quartz;

namespace DFApp.Web.Background;

[DisallowConcurrentExecution]
public class WordRebuildJob(WordWorkspace workspace, WordRebuildService service, ILogger<WordRebuildJob> logger) : IJob
{
    public async Task Execute(IJobExecutionContext context)
    {
        var timer = Stopwatch.StartNew();
        while (!context.CancellationToken.IsCancellationRequested && timer.Elapsed.TotalSeconds < 4)
        {
            var state = workspace.State;
            if (state.Status != "running") break;
            try
            {
                await service.BatchAsync(state);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "分词重建失败，游标 {Cursor}", state.Cursor);
                workspace.Advance(state, state with { Status = "failed" });
                break;
            }
            await Task.Delay(50);
        }
    }
}
