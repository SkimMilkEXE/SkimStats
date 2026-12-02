using System.Runtime.Versioning;
using System.Text.Json;
using SkimStats.Services;

namespace SkimStats.Tests;

[SupportedOSPlatform("windows")]
public class BenchmarkTests
{
    private static readonly BenchmarkSession Session =
        new(new SteamGame(1966720, "Lethal Company"), 142.64, 88.12, 1834.7, "2560x1440");

    private static BenchmarkPayload ValidPayload(string? preset = "High") =>
        BenchmarkPayload.Create(Session, "3f6c2b1e-8a4d-4c1f-9b7e-2d5a6c8e9f01",
            "NVIDIA GeForce RTX 4070", "AMD Ryzen 7 5800X3D 8-Core Processor", 32, preset, "1.0.2");

    // the whole-session histogram has to agree with the overlay's exact 1% low
    [Theory]
    [InlineData(1)]
    [InlineData(42)]
    [InlineData(7)]
    public void HistogramOnePercentLowMatchesExactOne(int seed)
    {
        var random = new Random(seed);
        // mostly ~144 fps with some stutter spikes
        var frames = Enumerable.Range(0, 50_000)
            .Select(_ => random.NextDouble() < 0.02 ? 20 + random.NextDouble() * 60 : 6 + random.NextDouble() * 2)
            .ToList();
        var histogram = new FrameHistogram();
        frames.ForEach(histogram.Add);

        Assert.Equal(FpsMonitor.OnePercentLowFps(frames), histogram.OnePercentLowFps(), 0.1);
        Assert.Equal(FpsMonitor.AverageFps(frames), histogram.AverageFps, 0.001);
    }

    [Fact]
    public void HistogramWithNoFramesIsZero()
    {
        Assert.Equal(0, new FrameHistogram().OnePercentLowFps());
    }

    [Fact]
    public void ParsesEveryLibraryFolder()
    {
        const string vdf = """
            "libraryfolders"
            {
                "0"
                {
                    "path"		"C:\\Program Files (x86)\\Steam"
                    "apps" { "228980" "0" }
                }
                "1"
                {
                    "path"		"D:\\SteamLibrary"
                }
            }
            """;

        Assert.Equal([@"C:\Program Files (x86)\Steam", @"D:\SteamLibrary"], SteamLibrary.ParseLibraryFolders(vdf));
    }

    [Fact]
    public void ParsesAppManifest()
    {
        const string acf = """
            "AppState"
            {
                "appid"		"1966720"
                "Universe"		"1"
                "name"		"Lethal Company"
                "installdir"		"Lethal Company"
            }
            """;

        Assert.Equal((1966720, "Lethal Company", "Lethal Company"), SteamLibrary.ParseManifest(acf));
    }

    [Fact]
    public void ManifestWithoutInstallDirIsSkipped()
    {
        Assert.Null(SteamLibrary.ParseManifest("\"AppState\" { \"appid\" \"10\" }"));
    }

    [Fact]
    public void PrefersDiscreteGpuAndSkipsSoftwareAdapters()
    {
        Assert.Equal("NVIDIA GeForce RTX 4070",
            HardwareInfo.PickGpu(["Microsoft Basic Display Adapter", "Intel(R) UHD Graphics 770", "NVIDIA GeForce RTX 4070"]));
        Assert.Equal("Intel(R) UHD Graphics 770", HardwareInfo.PickGpu(["Intel(R) UHD Graphics 770"]));
        Assert.Null(HardwareInfo.PickGpu(["Microsoft Basic Render Driver"]));
    }

    [Fact]
    public void ValidPayloadPassesAndUsesServerFieldNames()
    {
        var payload = ValidPayload();
        var json = JsonDocument.Parse(BenchmarkUploader.ToJson(payload)).RootElement;

        Assert.Null(payload.Problem());
        Assert.Equal(142.6, json.GetProperty("avgFps").GetDouble());
        Assert.Equal(88.1, json.GetProperty("low1Fps").GetDouble());
        Assert.Equal(1834, json.GetProperty("durationS").GetInt32());
        Assert.Equal("1.0.2", json.GetProperty("skimstatsVersion").GetString());
    }

    [Fact]
    public void NoPresetIsLeftOutOfTheJson()
    {
        var json = JsonDocument.Parse(BenchmarkUploader.ToJson(ValidPayload(preset: null))).RootElement;

        Assert.False(json.TryGetProperty("preset", out _));
    }

    [Fact]
    public void RoundingNeverPushesLowAboveAverage()
    {
        var payload = BenchmarkPayload.Create(Session with { AverageFps = 60.04, OnePercentLowFps = 60.04 },
            new string('a', 16), "gpu", "cpu", 16, null, "1.0");

        Assert.True(payload.Low1Fps <= payload.AvgFps);
        Assert.Null(payload.Problem());
    }

    [Theory]
    [InlineData("2560x1440", true)]
    [InlineData("2560 x 1440", false)]
    [InlineData("0x1440", false)]
    [InlineData("", false)]
    public void ResolutionMustBeWidthXHeight(string resolution, bool ok)
    {
        Assert.Equal(ok, (ValidPayload() with { Resolution = resolution }).Problem() is null);
    }

    [Fact]
    public void RejectsWhatTheServerWould()
    {
        var good = ValidPayload();

        Assert.NotNull((good with { DurationS = 59 }).Problem());
        Assert.NotNull((good with { DurationS = 86401 }).Problem());
        Assert.NotNull((good with { Low1Fps = good.AvgFps + 1 }).Problem());
        Assert.NotNull((good with { AvgFps = 1001 }).Problem());
        Assert.NotNull((good with { AvgFps = 0.5, Low1Fps = 0.5 }).Problem());
        Assert.NotNull((good with { InstallId = "short" }).Problem());
        Assert.NotNull((good with { Gpu = "" }).Problem());
        Assert.NotNull((good with { Preset = "Epic" }).Problem());
        Assert.NotNull((good with { SkimstatsVersion = "1" }).Problem());
        Assert.Null((good with { RamGb = null }).Problem());
    }
}
