using SnowDownloader.Core.Services;

namespace SnowDownloader.Core.Tests;

/// <summary>Extração de URLs, normalização e trecho de vídeo (section.go / history.go).</summary>
public sealed class UrlHelperTests
{
    [Fact]
    public void ExtractUrls_FindsLinks_Dedupes_AndTrimsPunctuation()
    {
        var urls = UrlHelper.ExtractUrls(
            "Veja https://www.youtube.com/watch?v=abc123, e também https://youtu.be/abc123. " +
            "Repetido: https://www.youtube.com/watch?v=abc123 e um texto sem link.");

        Assert.Equal(2, urls.Count);
        Assert.Equal("https://www.youtube.com/watch?v=abc123", urls[0]);
        Assert.Equal("https://youtu.be/abc123", urls[1]);
    }

    [Fact]
    public void ExtractUrls_IgnoresNonHttp()
    {
        Assert.Empty(UrlHelper.ExtractUrls("ftp://exemplo.com/arquivo e www.exemplo.com"));
    }

    [Theory]
    [InlineData("https://youtu.be/dQw4w9WgXcQ", "https://youtube.com/watch?v=dQw4w9WgXcQ")]
    [InlineData("https://www.youtube.com/watch?v=dQw4w9WgXcQ&t=10s", "https://youtube.com/watch?v=dQw4w9WgXcQ")]
    [InlineData("https://www.youtube.com/shorts/dQw4w9WgXcQ", "https://youtube.com/watch?v=dQw4w9WgXcQ")]
    [InlineData("https://m.youtube.com/watch?v=dQw4w9WgXcQ", "https://youtube.com/watch?v=dQw4w9WgXcQ")]
    [InlineData("https://example.com/video/", "https://example.com/video")]
    [InlineData("https://example.com/video#t=10", "https://example.com/video")]
    public void NormalizeUrl_UnifiesEquivalentLinks(string raw, string expected)
    {
        Assert.Equal(expected, UrlHelper.NormalizeUrl(raw));
    }

    [Theory]
    [InlineData("90", 90)]
    [InlineData("1:30", 90)]
    [InlineData("1:02:03", 3723)]
    [InlineData("1:30.5", 90.5)]
    public void ToSeconds_ConvertsFormats(string value, double expected)
    {
        Assert.Equal(expected, UrlHelper.ToSeconds(value));
    }

    [Fact]
    public void BuildSectionArg_Disabled_ReturnsEmpty()
    {
        Assert.Equal(string.Empty, UrlHelper.BuildSectionArg(false, "1:30", "5:00"));
    }

    [Fact]
    public void BuildSectionArg_ValidRange()
    {
        Assert.Equal("*1:30-5:00", UrlHelper.BuildSectionArg(true, "1:30", "5:00"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("fim")]
    [InlineData("end")]
    [InlineData("inf")]
    public void BuildSectionArg_EmptyEnd_MeansInfinity(string to)
    {
        Assert.Equal("*1:30-inf", UrlHelper.BuildSectionArg(true, "1:30", to));
    }

    [Fact]
    public void BuildSectionArg_EmptyStart_MeansZero()
    {
        Assert.Equal("*0-5:00", UrlHelper.BuildSectionArg(true, "", "5:00"));
    }

    [Fact]
    public void BuildSectionArg_InvalidStart_Throws()
    {
        var ex = Assert.Throws<ArgumentException>(() => UrlHelper.BuildSectionArg(true, "abc", "5:00"));
        Assert.Contains("tempo inicial", ex.Message);
    }

    [Fact]
    public void BuildSectionArg_InvalidEnd_Throws()
    {
        var ex = Assert.Throws<ArgumentException>(() => UrlHelper.BuildSectionArg(true, "1:30", "xyz"));
        Assert.Contains("tempo final", ex.Message);
    }

    [Fact]
    public void BuildSectionArg_EndBeforeStart_Throws()
    {
        var ex = Assert.Throws<ArgumentException>(() => UrlHelper.BuildSectionArg(true, "5:00", "1:30"));
        Assert.Contains("maior que o inicial", ex.Message);
    }
}
