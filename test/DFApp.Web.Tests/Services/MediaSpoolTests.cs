using System.Linq.Expressions;
using DFApp.Media;
using DFApp.Web.Data;
using DFApp.Web.Data.Configuration;
using DFApp.Web.Infrastructure;
using DFApp.Web.Permissions;
using DFApp.Web.Services.Media;

namespace DFApp.Web.Tests.Services;

/// <summary>
/// ia 媒体溢出中转路径与删除委托单元测试
/// </summary>
public class MediaSpoolTests
{
    [Theory]
    [InlineData("ia://Video/12345/clip.mp4", true)]
    [InlineData("IA://Photo/1/a.jpg", true)]
    [InlineData("../Telegram/Video/12345/clip.mp4", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void IsRemotePath_ShouldIdentifyIaPrefix(string? path, bool expected)
    {
        MediaStorageHelper.IsRemotePath(path).Should().Be(expected);
    }

    [Theory]
    [InlineData("../Telegram/Video/12345/clip.mp4", "../Telegram/", "Video/12345/clip.mp4")]
    [InlineData("..\\Telegram\\Photo\\99\\img_1.jpg", "../Telegram/", "Photo/99/img_1.jpg")]
    [InlineData("ia://Video/12345/clip.mp4", "../Telegram/", "Video/12345/clip.mp4")]
    public void ToRelativePath_ShouldNormalizeValidPaths(string savePath, string replacePrefix, string expected)
    {
        MediaStorageHelper.ToRelativePath(savePath, replacePrefix).Should().Be(expected);
    }

    [Theory]
    [InlineData("../secret")]
    [InlineData("Video/../etc/passwd")]
    [InlineData("Video/.hidden/a.mp4")]
    [InlineData("Video/bad name.mp4")]
    [InlineData("")]
    public void ValidateRelativePath_ShouldRejectUnsafePaths(string relPath)
    {
        var act = () => MediaStorageHelper.ValidateRelativePath(relPath);
        act.Should().Throw<BusinessException>();
    }

    [Fact]
    public void BuildDownloadUrl_ShouldUseCorrectPrefixForLocalAndRemote()
    {
        var local = MediaStorageHelper.BuildDownloadUrl(
            "../Telegram/Video/123/a.mp4",
            "https://downcc.bdbfbp.top/telegram/",
            "../Telegram/",
            "https://downia.bdbfbp.top/telegram/");
        local.Should().Be("https://downcc.bdbfbp.top/telegram/Video/123/a.mp4");

        var remote = MediaStorageHelper.BuildDownloadUrl(
            "ia://Video/123/a.mp4",
            "https://downcc.bdbfbp.top/telegram/",
            "../Telegram/",
            "https://downia.bdbfbp.top/telegram/");
        remote.Should().Be("https://downia.bdbfbp.top/telegram/Video/123/a.mp4");
    }

    [Fact]
    public async Task DeletePhysicalFileAsync_WhenRemotePath_ShouldDelegateToSpoolService()
    {
        var userId = Guid.Parse("11111111-1111-1111-1111-111111111111");
        var user = new Mock<ICurrentUser>();
        user.SetupGet(u => u.Id).Returns(userId);
        user.SetupGet(u => u.UserName).Returns("tester");

        var checker = new Mock<IPermissionChecker>();
        var mediaRepo = new Mock<ISqlSugarRepository<MediaInfo, long>>();
        mediaRepo.Setup(r => r.GetFirstOrDefaultAsync(It.IsAny<Expression<Func<MediaInfo, bool>>>()))
            .ReturnsAsync(new MediaInfo
            {
                Id = 42,
                CreatorId = userId,
                SavePath = "ia://Video/123/test.mp4"
            });

        var configRepo = new Mock<IConfigurationInfoRepository>();
        var spool = new Mock<IMediaSpoolService>();
        spool.Setup(s => s.DeleteAsync("ia://Video/123/test.mp4", It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        var linkRepo = new Mock<ISqlSugarRepository<MediaExternalLink, long>>();
        var linkMediaRepo = new Mock<ISqlSugarRepository<MediaExternalLinkMediaIds, long>>();

        var service = new MediaInfoService(
            user.Object,
            checker.Object,
            mediaRepo.Object,
            configRepo.Object,
            new MediaRetrievalTracker(),
            spool.Object,
            linkRepo.Object,
            linkMediaRepo.Object);

        var ok = await service.DeletePhysicalFileAsync(42);
        ok.Should().BeTrue();
        spool.Verify(s => s.DeleteAsync("ia://Video/123/test.mp4", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task NonAdminDownloader_ShouldMarkAndDeleteSharedMediaWithNullCreatorId()
    {
        var downloaderUserId = Guid.Parse("22222222-2222-2222-2222-222222222222");
        var user = new Mock<ICurrentUser>();
        user.SetupGet(u => u.Id).Returns(downloaderUserId);
        user.SetupGet(u => u.UserName).Returns("dfapp-download");

        var checker = new Mock<IPermissionChecker>();
        checker.Setup(c => c.IsInRoleAsync("admin")).ReturnsAsync(false);

        var entity = new MediaInfo
        {
            Id = 78092,
            CreatorId = null,
            IsDownloadCompleted = true,
            IsExternalLinkGenerated = false,
            SavePath = "ia://Video/3238384794/test.mp4"
        };

        var mediaRepo = new Mock<ISqlSugarRepository<MediaInfo, long>>();
        mediaRepo.Setup(r => r.GetFirstOrDefaultAsync(It.IsAny<Expression<Func<MediaInfo, bool>>>()))
            .ReturnsAsync(entity);
        mediaRepo.Setup(r => r.UpdateAsync(It.IsAny<MediaInfo>())).ReturnsAsync(1);

        var configRepo = new Mock<IConfigurationInfoRepository>();
        var spool = new Mock<IMediaSpoolService>();
        spool.Setup(s => s.DeleteAsync("ia://Video/3238384794/test.mp4", It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        var service = new MediaInfoService(
            user.Object,
            checker.Object,
            mediaRepo.Object,
            configRepo.Object,
            new MediaRetrievalTracker(),
            spool.Object,
            new Mock<ISqlSugarRepository<MediaExternalLink, long>>().Object,
            new Mock<ISqlSugarRepository<MediaExternalLinkMediaIds, long>>().Object);

        var marked = await service.MarkExternalLinkGeneratedAsync(78092);
        marked.Should().BeTrue();
        entity.IsExternalLinkGenerated.Should().BeTrue();

        var deleted = await service.DeletePhysicalFileAsync(78092);
        deleted.Should().BeTrue();
        spool.Verify(s => s.DeleteAsync("ia://Video/3238384794/test.mp4", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public void BuildAllowedRootsAndResolve_ShouldResolveRelativeTelegramPathsAndRejectEscape()
    {
        var roots = MediaPathGuard.BuildAllowedRoots(
            "../Telegram/Photo",
            "../Telegram/Video",
            "../Telegram/",
            "/");

        var videoPath = MediaPathGuard.ResolveContainedPath(roots, "../Telegram/Video/3238384794/clip.mp4");
        videoPath.Should().Be(Path.GetFullPath("../Telegram/Video/3238384794/clip.mp4"));

        var zipPath = MediaPathGuard.ResolveContainedPath(roots, "../Telegram/20261222.zip");
        zipPath.Should().Be(Path.GetFullPath("../Telegram/20261222.zip"));

        var readEtc = () => MediaPathGuard.ResolveContainedPath(roots, "/etc/passwd");
        readEtc.Should().Throw<BusinessException>();

        var traverse = () => MediaPathGuard.ResolveContainedPath(roots, "../../etc/passwd");
        traverse.Should().Throw<BusinessException>();
    }

    [Fact]
    public void SingleRootFallback_ShouldResolveFileNameAndRejectParentTraversal()
    {
        var root = Path.Combine(Path.GetTempPath(), "dfapp-media-guard-test");
        var roots = MediaPathGuard.BuildAllowedRoots(null, null, null, root);

        var resolved = MediaPathGuard.ResolveContainedPath(roots, "clip.mp4");
        resolved.Should().Be(Path.GetFullPath(Path.Combine(root, "clip.mp4")));

        var escape = () => MediaPathGuard.ResolveContainedPath(roots, "../secret.txt");
        escape.Should().Throw<BusinessException>();
    }
}
