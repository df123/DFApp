using DFApp.Rss;
using DFApp.Web.Data;
using DFApp.Web.Services.Rss;
using Microsoft.Extensions.Logging.Abstractions;
using SqlSugar;
using Xunit;

namespace DFApp.Web.Tests.Services;

public class RssWordSegmentTests
{
    [Fact]
    public async Task StatisticsGroupsBeforePagingAndCountsDistinctItems()
    {
        using var db = new SqlSugarClient(new ConnectionConfig
        {
            DbType = DbType.Sqlite,
            ConnectionString = "Data Source=:memory:",
            InitKeyType = InitKeyType.Attribute,
            IsAutoCloseConnection = false
        });
        db.Ado.ExecuteCommand("""
            CREATE TABLE AppRssMirrorItem (Id INTEGER PRIMARY KEY, RssSourceId INTEGER);
            INSERT INTO AppRssMirrorItem VALUES (1,7),(2,8);
            CREATE TABLE AppRssWordSegment (Word TEXT, Count INTEGER, RssMirrorItemId INTEGER, LanguageType INTEGER);
            INSERT INTO AppRssWordSegment VALUES ('RSS',2,1,1),('rss',1,1,1),('rss',3,2,1),('中文',6,2,0),('abc',1,1,1);
            """);
        var service = new RssWordSegmentAppService(null!, null!,
            new SqlSugarRepository<RssWordSegment, long>(db), null!, null!,
            NullLogger<RssWordSegmentAppService>.Instance);

        var page = await service.GetStatisticsAsync(new() { MaxResultCount = 1, Sorting = "totalCount desc" });
        Assert.Equal(3, page.TotalCount);
        var row = Assert.Single(page.Items);
        Assert.Equal("RSS", row.Word);
        Assert.Equal(6, row.TotalCount);
        Assert.Equal(2, row.ItemCount);
        var next = await service.GetStatisticsAsync(new() { SkipCount = 1, MaxResultCount = 1 });
        Assert.Equal("中文", Assert.Single(next.Items).Word);
        var filtered = await service.GetStatisticsAsync(new() { RssSourceId = 7, LanguageType = 1, Filter = "ss" });
        Assert.Equal(1, filtered.TotalCount);
        Assert.Equal(3, Assert.Single(filtered.Items).TotalCount);
    }
}
