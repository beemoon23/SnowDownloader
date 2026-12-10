using SnowDownloader.Core.Models;
using SnowDownloader.Core.Services;

namespace SnowDownloader.Core.Tests;

/// <summary>Montagem da linha de comando do yt-dlp (portado de engine.go).</summary>
public sealed class YtDlpArgumentsTests
{
    private static JobItem Job(JobOptions options) => new()
    {
        Url = "https://www.youtube.com/watch?v=dQw4w9WgXcQ",
        Options = options,
    };

    private static JobOptions Defaults(string outDir = @"C:\Videos") => new()
    {
        OutDir = outDir,
        Quality = 0,
        Cookies = 0,
        Thumbnail = false,
        Subtitles = false,
        Playlist = false,
        LiveFromStart = false,
        ExtraArgs = string.Empty,
    };

    [Fact]
    public void DefaultQuality_UsesBestFormatAndSort()
    {
        var args = YtDlpService.BuildArguments(Job(Defaults()), @"C:\tools");

        Assert.Contains("-f", args);
        Assert.Contains("bv*+ba/b", args);
        Assert.Contains("-S", args);
        Assert.Contains("res,vcodec:h264,acodec:m4a", args);
        Assert.Contains("--merge-output-format", args);
        Assert.Contains("mp4", args);
        Assert.Contains("--no-playlist", args);
        Assert.DoesNotContain("--yes-playlist", args);
    }

    [Fact]
    public void AudioOnly_UsesExtractAudioInsteadOfFormat()
    {
        var options = Defaults();
        options.Quality = 6; // "Só áudio — MP3"
        var args = YtDlpService.BuildArguments(Job(options), @"C:\tools");

        Assert.Contains("-x", args);
        Assert.Contains("--audio-format", args);
        Assert.Contains("mp3", args);
        Assert.DoesNotContain("-f", args);
        Assert.DoesNotContain("--merge-output-format", args);
    }

    [Fact]
    public void Quality1080_LimitsHeight()
    {
        var options = Defaults();
        options.Quality = 3; // "Até 1080p (Full HD)"
        var args = YtDlpService.BuildArguments(Job(options), @"C:\tools");

        Assert.Contains("bv*[height<=1080]+ba/b[height<=1080]", args);
    }

    [Fact]
    public void Playlist_UsesYesPlaylist()
    {
        var options = Defaults();
        options.Playlist = true;
        var args = YtDlpService.BuildArguments(Job(options), @"C:\tools");

        Assert.Contains("--yes-playlist", args);
        Assert.DoesNotContain("--no-playlist", args);
    }

    [Fact]
    public void Thumbnail_EmbedsThumbnailAndMetadata()
    {
        var options = Defaults();
        options.Thumbnail = true;
        var args = YtDlpService.BuildArguments(Job(options), @"C:\tools");

        Assert.Contains("--embed-thumbnail", args);
        Assert.Contains("--embed-metadata", args);
    }

    [Fact]
    public void Subtitles_OnlyForVideo_NotForAudio()
    {
        var video = Defaults();
        video.Subtitles = true;
        var videoArgs = YtDlpService.BuildArguments(Job(video), @"C:\tools");
        Assert.Contains("--write-subs", videoArgs);
        Assert.Contains("--sub-langs", videoArgs);
        Assert.Contains("pt.*,en.*", videoArgs);

        var audio = Defaults();
        audio.Subtitles = true;
        audio.Quality = 6;
        var audioArgs = YtDlpService.BuildArguments(Job(audio), @"C:\tools");
        Assert.DoesNotContain("--write-subs", audioArgs);
    }

    [Fact]
    public void LiveFromStart_AndSection_AreIncluded()
    {
        var options = Defaults();
        options.LiveFromStart = true;
        options.Section = "*1:30-5:00";
        var args = YtDlpService.BuildArguments(Job(options), @"C:\tools");

        Assert.Contains("--live-from-start", args);
        Assert.Contains("--download-sections", args);
        Assert.Contains("*1:30-5:00", args);
    }

    [Fact]
    public void CookiesFromBrowser_UsesSelectedBrowser()
    {
        var options = Defaults();
        options.Cookies = 3; // firefox
        var args = YtDlpService.BuildArguments(Job(options), @"C:\tools");

        Assert.Contains("--cookies-from-browser", args);
        Assert.Contains("firefox", args);
    }

    [Fact]
    public void ExtraArgs_AreSplitAndAppended()
    {
        var options = Defaults();
        options.ExtraArgs = "--limit-rate 2M --no-check-certificates";
        var args = YtDlpService.BuildArguments(Job(options), @"C:\tools");

        Assert.Contains("--limit-rate", args);
        Assert.Contains("2M", args);
        Assert.Contains("--no-check-certificates", args);
    }

    [Fact]
    public void Url_IsLast_AfterDoubleDash()
    {
        var args = YtDlpService.BuildArguments(Job(Defaults()), @"C:\tools");

        Assert.Equal("--", args[^2]);
        Assert.Equal("https://www.youtube.com/watch?v=dQw4w9WgXcQ", args[^1]);
    }

    [Fact]
    public void OutputTemplate_AndRetries_ArePresent()
    {
        var args = YtDlpService.BuildArguments(Job(Defaults()), @"C:\tools");

        Assert.Contains("-o", args);
        Assert.Contains("%(title).150B [%(id)s].%(ext)s", args);
        Assert.Contains("--windows-filenames", args);
        Assert.Contains("--hls-use-mpegts", args);
        Assert.Contains("--retries", args);
        Assert.Contains("10", args);
    }

    [Theory]
    [InlineData("[Merger] Merging formats into \"C:\\V\\video [abc].mp4\"", @"C:\V\video [abc].mp4")]
    [InlineData("[ExtractAudio] Destination: C:\\V\\audio.mp3", @"C:\V\audio.mp3")]
    [InlineData("[download] Destination: C:\\V\\video.mp4", @"C:\V\video.mp4")]
    [InlineData("[download] C:\\V\\video.mp4 has already been downloaded", @"C:\V\video.mp4")]
    [InlineData("[download] Destination: C:\\V\\legenda.pt.vtt", "")]
    [InlineData("[download] Destination: C:\\V\\video.mp4.part", "")]
    [InlineData("qualquer outra linha", "")]
    public void PathFromLine_ExtractsFinalMediaPath(string line, string expected)
    {
        Assert.Equal(expected, YtDlpService.PathFromLine(line));
    }

    [Theory]
    [InlineData("download:SNOW|45.2%|1.20MiB/s|00:10|Meu vídeo", "45.2%", 45.2, "1.20MiB/s", "00:10", "Meu vídeo", false)]
    [InlineData("download:SNOW|NA|NA|NA|Live agora", "—", -1, "—", "—", "Live agora", true)]
    public void TryParseProgress_ParsesTemplateLine(
        string line, string percent, double pctValue, string speed, string eta, string title, bool isLive)
    {
        var update = YtDlpService.TryParseProgress(line);

        Assert.NotNull(update);
        Assert.Equal(percent, update!.Percent);
        Assert.Equal(pctValue, update.PctValue);
        Assert.Equal(speed, update.Speed);
        Assert.Equal(eta, update.Eta);
        Assert.Equal(title, update.Title);
        Assert.Equal(isLive, update.IsLive);
    }

    [Fact]
    public void TryParseProgress_ReturnsNullForOtherLines()
    {
        Assert.Null(YtDlpService.TryParseProgress("[download] 10% de 100MiB"));
        Assert.Null(YtDlpService.TryParseProgress("SNOW|incompleto"));
    }

    [Theory]
    [InlineData("ERROR: Sign in to confirm you're not a bot", "YouTube pediu login")]
    [InlineData("ERROR: This video is private", "Precisa de login")]
    [InlineData("ERROR: Requested format is not available", "Qualidade indisponível")]
    [InlineData("ERROR: Unsupported URL: https://exemplo.com", "Link não suportado")]
    [InlineData("ERROR: This video has been removed", "Vídeo indisponível")]
    [InlineData("ERROR: content is DRM protected", "Conteúdo com DRM")]
    public void FriendlyError_TranslatesCommonErrors(string message, string expectedStart)
    {
        Assert.StartsWith(expectedStart, YtDlpService.FriendlyError(message));
    }
}
