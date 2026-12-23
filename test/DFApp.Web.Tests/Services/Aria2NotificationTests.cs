using DFApp.Aria2;
using DFApp.Aria2.Response.TellStatus;

namespace DFApp.Web.Tests.Services;

/// <summary>
/// Aria2 下载完成推送辅助逻辑单元测试
/// </summary>
public class Aria2NotificationTests
{
    [Fact]
    public void ShouldSkipFile_WhenSelectedVideoWithPositiveLength_ShouldReturnFalse()
    {
        var file = new FilesItem
        {
            Selected = true,
            Length = 1897999264,
            Path = "/home/telegram/aria2/downloads/bt/demo/video.mp4"
        };

        Aria2Manager.ShouldSkipFile(file).Should().BeFalse("正常选中的视频文件应推送给下载器");
    }

    [Theory]
    [InlineData(false, 1024L, "/home/telegram/aria2/downloads/bt/a.mp4")]
    [InlineData(null, 1024L, "/home/telegram/aria2/downloads/bt/a.mp4")]
    [InlineData(true, 0L, "/home/telegram/aria2/downloads/bt/a.mp4")]
    [InlineData(true, -1L, "/home/telegram/aria2/downloads/bt/a.mp4")]
    [InlineData(true, 1024L, "")]
    [InlineData(true, 1024L, "[METADATA]4297d41fddc639d4")]
    [InlineData(true, 21388L, "/home/telegram/aria2/downloads/bt/4297d41fddc639d4.torrent")]
    public void ShouldSkipFile_WhenUnselectedEmptyOrMetadata_ShouldReturnTrue(
        bool? selected, long? length, string path)
    {
        var file = new FilesItem
        {
            Selected = selected,
            Length = length,
            Path = path
        };

        Aria2Manager.ShouldSkipFile(file).Should().BeTrue();
    }

    [Fact]
    public void BuildDownloadUrl_WithSubdirChineseSpacesAndComma_ShouldStripPrefixAndEscapeSegments()
    {
        var url = Aria2Manager.BuildDownloadUrl(
            "https://downcc.bdbfbp.top/aria2/",
            "/home/telegram/aria2/downloads/",
            "/home/telegram/aria2/downloads/bt/测试 合集，01/视频 1.mp4");

        url.Should().Be(
            "https://downcc.bdbfbp.top/aria2/bt/" +
            $"{Uri.EscapeDataString("测试 合集，01")}/{Uri.EscapeDataString("视频 1.mp4")}");
    }

    [Fact]
    public void BuildDownloadUrl_WithoutReplacePrefix_ShouldUseEncodedFileName()
    {
        var url = Aria2Manager.BuildDownloadUrl(
            "https://downcc.bdbfbp.top/aria2",
            "",
            "/other/dir/clip file.mp4");

        url.Should().Be($"https://downcc.bdbfbp.top/aria2/{Uri.EscapeDataString("clip file.mp4")}");
    }

    [Theory]
    [InlineData("", "/home/telegram/aria2/downloads/", "/home/telegram/aria2/downloads/bt/a.mp4")]
    [InlineData("https://downcc.bdbfbp.top/aria2/", "/home/telegram/aria2/downloads/", "/etc/passwd")]
    [InlineData("https://downcc.bdbfbp.top/aria2/", "/home/telegram/aria2/downloads/", "/home/telegram/aria2/downloads/../secret.txt")]
    [InlineData("https://downcc.bdbfbp.top/aria2/", "/home/telegram/aria2/downloads", "/home/telegram/aria2/downloads-other/a.mp4")]
    public void BuildDownloadUrl_WhenOutsidePrefixOrUnsafe_ShouldReturnNull(
        string urlPrefix, string replacePrefix, string filePath)
    {
        var url = Aria2Manager.BuildDownloadUrl(urlPrefix, replacePrefix, filePath);
        url.Should().BeNull();
    }

    [Theory]
    [InlineData("movie.mp4", "video/mp4")]
    [InlineData("clip.MKV", "video/x-matroska")]
    [InlineData("old.avi", "video/x-msvideo")]
    [InlineData("phone.mov", "video/quicktime")]
    [InlineData("web.webm", "video/webm")]
    [InlineData("stream.ts", "video/mp2t")]
    [InlineData("apple.m4v", "video/x-m4v")]
    [InlineData("cover.JPG", "image/jpeg")]
    [InlineData("pic.jpeg", "image/jpeg")]
    [InlineData("shot.png", "image/png")]
    [InlineData("anim.webp", "image/webp")]
    [InlineData("meme.gif", "image/gif")]
    [InlineData("archive.zip", "application/octet-stream")]
    [InlineData("noext", "application/octet-stream")]
    public void InferMimeType_ShouldMapKnownExtensions(string fileName, string expected)
    {
        Aria2Manager.InferMimeType(fileName).Should().Be(expected);
    }
}
