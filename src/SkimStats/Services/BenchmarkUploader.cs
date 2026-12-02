using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace SkimStats.Services;

// exactly what gets sent to skimlobby, property names become the server's camelCase json fields
public record BenchmarkPayload(
    string InstallId, int AppId, string Gpu, string Cpu, int? RamGb, string Resolution, string? Preset,
    double AvgFps, double Low1Fps, int DurationS, string SkimstatsVersion)
{
    public const int MinDurationS = 60;
    public const int MaxDurationS = 86400;
    public static readonly string[] Presets = ["Low", "Medium", "High", "Ultra", "Custom"];

    public static BenchmarkPayload Create(BenchmarkSession session, string installId, string gpu, string cpu,
        int ramGb, string? preset, string version)
    {
        double avg = Math.Round(session.AverageFps, 1);
        // rounding can't be allowed to push the 1% low above the average, the server rejects that
        double low = Math.Min(Math.Round(session.OnePercentLowFps, 1), avg);
        return new BenchmarkPayload(installId, session.Game.AppId, gpu, cpu, ramGb is >= 1 and <= 2048 ? ramGb : null,
            session.Resolution, preset, avg, low, (int)session.MeasuredSeconds, version);
    }

    // the same rules the server checks, so a bad upload never gets sent, null = fine
    public string? Problem()
    {
        if (InstallId.Length is < 16 or > 128) return "The install ID is invalid.";
        if (AppId <= 0) return "This game has no Steam app ID.";
        if (Gpu.Length is < 1 or > 200) return "Couldn't read your GPU name.";
        if (Cpu.Length is < 1 or > 200) return "Couldn't read your CPU name.";
        if (RamGb is < 1 or > 2048) return "RAM size is out of range.";
        if (!Regex.IsMatch(Resolution, @"^[1-9]\d*x[1-9]\d*$")) return "Couldn't read the game's resolution.";
        if (Preset is not null && !Presets.Contains(Preset)) return "Unknown graphics preset.";
        if (AvgFps is < 1 or > 1000) return "Average FPS must be between 1 and 1000.";
        if (Low1Fps is < 1 or > 1000) return "1% low FPS must be between 1 and 1000.";
        if (Low1Fps > AvgFps) return "1% low can't be higher than the average.";
        if (DurationS < MinDurationS) return "Sessions under a minute can't be shared.";
        if (DurationS > MaxDurationS) return "Sessions over 24 hours can't be shared.";
        if (!Regex.IsMatch(SkimstatsVersion, @"^\d+\.\d+(\.\d+)?$")) return "SkimStats version is invalid.";
        return null;
    }
}

// sends one shared session to skimlobby
public static class BenchmarkUploader
{
    // use http://localhost:5173 to test against skimlobby's dev server
    public const string BaseUrl = "https://skimlobby.com";

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(10) };
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull, // no preset picked = leave it out
    };

    public static string GameUrl(int appId) => $"{BaseUrl}/game/{appId}";

    public static string AppVersion => typeof(BenchmarkUploader).Assembly.GetName().Version?.ToString(3) ?? "0.0";

    public static string ToJson(BenchmarkPayload payload) => JsonSerializer.Serialize(payload, Json);

    // null on success, otherwise a plain message for the player, never throws
    public static async Task<string?> SendAsync(BenchmarkPayload payload)
    {
        try
        {
            using var response = await Http.PostAsJsonAsync($"{BaseUrl}/api/benchmarks", payload, Json);
            if (response.IsSuccessStatusCode)
                return null;

            var error = await ReadError(response);
            if (response.StatusCode == HttpStatusCode.TooManyRequests)
                return error ?? "You've hit SkimLobby's sharing limit (20 runs a day). Try again tomorrow.";
            return error ?? $"SkimLobby couldn't save it ({(int)response.StatusCode}). Try again later.";
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            return "Couldn't reach SkimLobby. Check your connection and try again later.";
        }
    }

    // every server error is { "error": "plain words" }
    private static async Task<string?> ReadError(HttpResponseMessage response)
    {
        try
        {
            return (await response.Content.ReadFromJsonAsync<ErrorBody>(Json))?.Error;
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException)
        {
            return null;
        }
    }

    private sealed record ErrorBody(string? Error);
}
