using SnowDownloader.Core.Services;

namespace SnowDownloader.Core.Tests;

/// <summary>Presets de conversão (portado de convert.go).</summary>
public sealed class ConversionPresetsTests
{
    [Fact]
    public void HasFourteenFormats_InGoOrder()
    {
        Assert.Equal(14, ConversionPresets.Formats.Count);
        Assert.Equal("Vídeo — MP4 para WhatsApp (leve, até 720p)", ConversionPresets.Formats[0].Name);
        Assert.Equal("Áudio — OGG (Vorbis)", ConversionPresets.Formats[13].Name);
    }

    [Fact]
    public void WhatsappPreset_UsesH264Main_720p_AndTag()
    {
        var format = ConversionPresets.Formats[0];

        Assert.Equal("mp4", format.Ext);
        Assert.Equal("whatsapp", format.Tag);
        Assert.Contains("libx264", format.Args);
        Assert.Contains("27", format.Args); // -crf 27
        Assert.Contains("main", format.Args); // -profile:v main
        Assert.Contains("yuv420p", format.Args);
        Assert.Contains("+faststart", format.Args);
    }

    [Fact]
    public void MkvPreset_OnlyRemuxes_NoReencode()
    {
        var format = ConversionPresets.Formats[2];

        Assert.Equal("mkv", format.Ext);
        Assert.Contains("-c", format.Args);
        Assert.Contains("copy", format.Args);
        Assert.DoesNotContain("libx264", format.Args);
    }

    [Fact]
    public void GifPreset_IsLimitedTo20Seconds()
    {
        var format = ConversionPresets.Formats[6];

        Assert.Equal("gif", format.Ext);
        Assert.Equal(20, format.MaxSec);
        Assert.Contains("-t", format.Args);
        Assert.Contains("20", format.Args);
        Assert.Contains("-an", format.Args);
    }

    [Fact]
    public void OpusVoicePreset_IsMono32k()
    {
        var format = ConversionPresets.Formats[7];

        Assert.Equal("opus", format.Ext);
        Assert.Equal("voz", format.Tag);
        Assert.Contains("32k", format.Args);
        Assert.Contains("voip", format.Args);
    }

    [Fact]
    public void BuildArguments_PlacesInputBeforePreset_AndOutputLast()
    {
        var format = ConversionPresets.Formats[1]; // MP4 compatível
        var args = ConversionPresets.BuildArguments(@"C:\V\origem.mkv", @"C:\V\origem.mp4", format);

        Assert.Equal("-hide_banner", args[0]);
        Assert.Contains("-i", args);
        Assert.Equal(@"C:\V\origem.mkv", args[args.ToList().IndexOf("-i") + 1]);
        Assert.Equal(@"C:\V\origem.mp4", args[^1]);
        Assert.Contains("-progress", args);
        Assert.Contains("pipe:1", args);
    }

    [Fact]
    public void UniqueOutputPath_NeverOverwrites_AndUsesTag()
    {
        var dir = Path.Combine(Path.GetTempPath(), "snow-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var source = Path.Combine(dir, "video.mp4");
            File.WriteAllText(source, "x");
            var format = ConversionPresets.Formats[0]; // tag whatsapp

            var first = ConversionPresets.UniqueOutputPath(dir, source, format);
            Assert.Equal(Path.Combine(dir, "video [whatsapp].mp4"), first);

            File.WriteAllText(first, "x");
            var second = ConversionPresets.UniqueOutputPath(dir, source, format);
            Assert.Equal(Path.Combine(dir, "video [whatsapp] (1).mp4"), second);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void ExpandPaths_ExpandsFolders_OnlyMediaFiles()
    {
        var dir = Path.Combine(Path.GetTempPath(), "snow-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var video = Path.Combine(dir, "a.mp4");
            var audio = Path.Combine(dir, "sub", "b.mp3");
            Directory.CreateDirectory(Path.Combine(dir, "sub"));
            var text = Path.Combine(dir, "c.txt");
            File.WriteAllText(video, "x");
            File.WriteAllText(audio, "x");
            File.WriteAllText(text, "x");

            var expanded = ConversionPresets.ExpandPaths(new[] { dir, text });
            Assert.Contains(video, expanded);
            Assert.Contains(audio, expanded);
            Assert.Contains(text, expanded); // arquivo solto entra como está
            Assert.Equal(3, expanded.Count);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Theory]
    [InlineData(0, "0:00")]
    [InlineData(65, "1:05")]
    [InlineData(3723, "1:02:03")]
    [InlineData(-5, "0:00")]
    public void FormatEta_FormatsSeconds(double seconds, string expected)
    {
        Assert.Equal(expected, ConversionPresets.FormatEta(seconds));
    }

    [Theory]
    [InlineData("Stream map '0:a:0' matches no streams", "esse arquivo não tem áudio/vídeo para esse formato")]
    [InlineData("Invalid data found when processing input", "arquivo corrompido ou não é um vídeo/áudio")]
    [InlineData("Unknown encoder 'libx264'", "o ffmpeg desta máquina não tem esse codec")]
    [InlineData("Permission denied", "sem permissão para gravar nessa pasta")]
    [InlineData("No space left on device", "sem espaço no disco")]
    public void FriendlyConversionError_TranslatesCommonErrors(string message, string expectedStart)
    {
        Assert.StartsWith(expectedStart, ConversionPresets.FriendlyConversionError(message));
    }
}
