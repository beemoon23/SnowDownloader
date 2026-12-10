using SnowDownloader.Core.Models;
using SnowDownloader.Core.Services;

namespace SnowDownloader.Core.Tests;

/// <summary>Histórico anti-duplicado e configurações (history.go / settings.go).</summary>
public sealed class StoresTests : IDisposable
{
    private readonly string _dir;

    public StoresTests()
    {
        _dir = Path.Combine(Path.GetTempPath(), "snow-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_dir, recursive: true);
        }
        catch
        {
            // Ignora.
        }
    }

    [Fact]
    public void History_NormalizesUrls_WhenChecking()
    {
        var store = new HistoryStore(Path.Combine(_dir, "history.json"));
        store.Add("https://youtu.be/dQw4w9WgXcQ", "Vídeo", @"C:\V\video.mp4");

        Assert.True(store.TryGet("https://www.youtube.com/watch?v=dQw4w9WgXcQ", out var entry));
        Assert.Equal("Vídeo", entry.Title);
        Assert.Equal(1, store.Count);
    }

    [Fact]
    public void History_PersistsAcrossInstances()
    {
        var path = Path.Combine(_dir, "history.json");
        var first = new HistoryStore(path);
        first.Add("https://example.com/video", "Título", @"C:\V\video.mp4");

        var second = new HistoryStore(path);
        Assert.Equal(1, second.Count);
        Assert.True(second.TryGet("https://example.com/video", out _));
    }

    [Fact]
    public void History_Clear_Empties()
    {
        var store = new HistoryStore(Path.Combine(_dir, "history.json"));
        store.Add("https://example.com/video", "Título", @"C:\V\video.mp4");
        Assert.Equal(1, store.Count);

        store.Clear();
        Assert.Equal(0, store.Count);
        Assert.False(store.TryGet("https://example.com/video", out _));
    }

    [Fact]
    public void History_MissingFile_StartsEmpty()
    {
        var store = new HistoryStore(Path.Combine(_dir, "nao-existe.json"));
        Assert.Equal(0, store.Count);
    }

    [Fact]
    public void Settings_MissingFile_ReturnsDefaults()
    {
        var store = new SettingsStore(Path.Combine(_dir, "settings.json"));
        var settings = store.Load();

        Assert.Equal(0, settings.Quality);
        Assert.True(settings.Thumbnail);
        Assert.True(settings.TrayMin);
        Assert.True(settings.ConvSameDir);
        Assert.Equal(1, settings.Concurrency);
        Assert.EndsWith(Path.Combine("Videos", "SnowDownloader"), settings.OutDir);
    }

    [Fact]
    public void Settings_RoundTrip_PreservesValues()
    {
        var path = Path.Combine(_dir, "settings.json");
        var store = new SettingsStore(path);
        var settings = new AppSettings
        {
            OutDir = @"D:\Downloads",
            Quality = 3,
            Cookies = 2,
            Concurrency = 2,
            Thumbnail = false,
            Subtitles = true,
            Playlist = true,
            LiveFromStart = true,
            ExtraArgs = "--limit-rate 2M",
            TrayMin = false,
            LastYtDlpCheck = 1700000000,
            ConvFormat = 2,
            ConvSameDir = false,
            ConvOutDir = @"D:\Convertidos",
        };
        store.Save(settings);

        var loaded = new SettingsStore(path).Load();
        Assert.Equal(@"D:\Downloads", loaded.OutDir);
        Assert.Equal(3, loaded.Quality);
        Assert.Equal(2, loaded.Cookies);
        Assert.Equal(2, loaded.Concurrency);
        Assert.False(loaded.Thumbnail);
        Assert.True(loaded.Subtitles);
        Assert.True(loaded.Playlist);
        Assert.True(loaded.LiveFromStart);
        Assert.Equal("--limit-rate 2M", loaded.ExtraArgs);
        Assert.False(loaded.TrayMin);
        Assert.Equal(1700000000, loaded.LastYtDlpCheck);
        Assert.Equal(2, loaded.ConvFormat);
        Assert.False(loaded.ConvSameDir);
        Assert.Equal(@"D:\Convertidos", loaded.ConvOutDir);
    }

    [Fact]
    public void Settings_JsonPropertyNames_MatchGoFormat()
    {
        // O formato precisa ser idêntico ao do Go para migrar sem perder dados.
        var path = Path.Combine(_dir, "settings.json");
        var store = new SettingsStore(path);
        store.Save(new AppSettings { Quality = 3, LiveFromStart = true });

        var json = File.ReadAllText(path);
        Assert.Contains("\"quality\": 3", json);
        Assert.Contains("\"liveFromStart\": true", json);
        Assert.Contains("\"outDir\":", json);
        Assert.Contains("\"convFormat\":", json);
    }
}
