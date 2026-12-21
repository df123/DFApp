using DFApp.Rss;
using DFApp.Web.Data;
using DFApp.Web.Services.Rss;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace DFApp.Web.Tests.Services;

public class RssWordRebuildTests
{
    [Fact]
    public async Task RebuildAndTrendsUseTransientStore()
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            var env = Mock.Of<IHostEnvironment>(e => e.ContentRootPath == dir.FullName);
            var workspace = new WordWorkspace(env);
            workspace.Save(new(0, [new("東京", LanguageType: 2)]));
            var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Transient"] = $"Data Source={dir.FullName}/t.db;Pooling=False"
            }).Build();
            var context = new TransientDbContext(new SqlSugarConfig(new HttpContextAccessor(), config), config);
            context.EnsureTablesCreated();
            var connection = new TransientDbConnection(context);
            using var db = connection.Client;
            var mirrors = new SqlSugarRepository<RssMirrorItem,long>(db);
            foreach (var (title,day,source) in new[] { ("RSS RSS 東京",0,1), ("RSS",-1,1), ("Other",0,2) })
                await mirrors.InsertReturnIdAsync(new RssMirrorItem { Title=title, RssSourceId=source, Link=title,
                    CreationTime=DateTime.Today.AddDays(day).AddHours(1), ConcurrencyStamp="seed" });
            var items = new SqlSugarReadOnlyRepository<RssMirrorItem,long>(db);
            var segments = new SqlSugarRepository<RssWordSegment,long>(db);
            var rebuild = new WordRebuildService(workspace, connection, items, segments);
            var preview = await rebuild.CompareAsync(workspace.Dictionary);
            Assert.Equal(3, preview.Titles);
            Assert.Equal(4, preview.After.Rows);
            Assert.Empty(await segments.GetListAsync());
            var state = await rebuild.StartAsync(new(1,DateTime.Today.AddDays(-1),DateTime.Today));
            Assert.Equal(2, state.Total);
            Assert.Equal("paused", new WordWorkspace(env).State.Status);
            workspace.Control("pause");
            await rebuild.BatchAsync(workspace.Control("resume"));
            await rebuild.BatchAsync(workspace.State);
            Assert.Equal("completed", workspace.State.Status);
            await rebuild.BatchAsync(await rebuild.StartAsync(new(1)));
            Assert.Equal(3, (await segments.GetListAsync()).Count);
            var summary = System.Text.Json.JsonSerializer.SerializeToElement(await rebuild.QualityAsync());
            Assert.Equal(2, summary.GetProperty("Unique").GetInt32());
            Assert.Equal(3, summary.GetProperty("Rows").GetInt32());
            Assert.Equal(0, summary.GetProperty("Singles").GetInt32());
            db.Ado.ExecuteCommand("""
                CREATE TRIGGER BlockInsert BEFORE INSERT ON AppRssWordSegment
                BEGIN SELECT RAISE(ABORT, '写入失败'); END;
                """);
            var failed = await rebuild.StartAsync(new(1));
            await Assert.ThrowsAnyAsync<Exception>(() => rebuild.BatchAsync(failed));
            Assert.Equal(0, workspace.State.Cursor);
            Assert.Equal(3, (await segments.GetListAsync()).Count);
            workspace.Control("pause");
            workspace.Save(new(1, []));
            Assert.Throws<DFApp.Web.Infrastructure.BusinessException>(() => workspace.Control("resume"));
            using var cache = new MemoryCache(new MemoryCacheOptions());
            var trends = new WordTrendService(new SqlSugarReadOnlyRepository<RssWordSegment,long>(db), cache);
            Assert.Empty(await trends.RankAsync(1, "hot", 1, true));
            var hot = await trends.RankAsync(1, "hot", 1);
            Assert.Equal(2, hot[0].Current);
            Assert.Equal(1, hot[0].Previous);
            Assert.Equal("東京", Assert.Single(await trends.RankAsync(1, "new", null)).Word);
            Assert.Equal(2, (await trends.RankAsync(1, "growth", null)).Count);
            Assert.Equal(2, ((System.Collections.IList)await trends.HistoryAsync("rss",1)).Count);
        }
        finally { dir.Delete(true); }
    }
}
