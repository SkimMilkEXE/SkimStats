using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.Versioning;
using System.Text.Json;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SkimStats.Services;

namespace SkimStats.ViewModels;

// one row of the "exactly what will be sent" list
public record SentField(string Name, string Value);

// after a steam game closes: shows the session, lets the player pick a preset, and only sends on Share
[SupportedOSPlatform("windows")]
public partial class SharePromptViewModel : ViewModelBase
{
    private const string NoPreset = "Don't know";

    private readonly BenchmarkSession _session;
    private readonly string _installId;
    private readonly string _gpu = HardwareInfo.GpuName();
    private readonly string _cpu = HardwareInfo.CpuName();
    private readonly int _ramGb = HardwareInfo.RamGb();

    public SharePromptViewModel(BenchmarkSession session, string installId)
    {
        _session = session;
        _installId = installId;
        UpdateFields();
    }

    public string GameName => _session.Game.Name;

    // "Played 1 h 5 min · 142.6 FPS average · 88.1 FPS 1% low"
    public string Summary
    {
        get
        {
            var played = TimeSpan.FromSeconds(_session.MeasuredSeconds);
            var time = played.TotalHours >= 1 ? $"{(int)played.TotalHours} h {played.Minutes} min" : $"{played.Minutes} min";
            return $"Played {time} · {_session.AverageFps:0.0} FPS average · {_session.OnePercentLowFps:0.0} FPS 1% low";
        }
    }

    public string[] PresetOptions { get; } = [NoPreset, .. BenchmarkPayload.Presets];

    [ObservableProperty] public partial string SelectedPreset { get; set; } = NoPreset;
    [ObservableProperty] public partial IReadOnlyList<SentField> Fields { get; set; } = [];

    // why it can't be sent, or the server's answer after sending
    [ObservableProperty] public partial string? Status { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ShareCommand))]
    public partial bool IsSending { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ShareCommand))]
    [NotifyPropertyChangedFor(nameof(CloseText))]
    public partial bool IsShared { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ShareCommand))]
    public partial string? Problem { get; set; }

    public string CloseText => IsShared ? "Close" : "Don't share";

    partial void OnSelectedPresetChanged(string value) => UpdateFields();

    private BenchmarkPayload Payload => BenchmarkPayload.Create(_session, _installId, _gpu, _cpu, _ramGb,
        SelectedPreset == NoPreset ? null : SelectedPreset, BenchmarkUploader.AppVersion);

    // rows come from the real json body, so the preview can't drift from what's sent
    private void UpdateFields()
    {
        var payload = Payload;
        using var json = JsonDocument.Parse(BenchmarkUploader.ToJson(payload));
        Fields = json.RootElement.EnumerateObject().Select(p => new SentField(p.Name, p.Value.ToString())).ToList();
        Problem = payload.Problem();
        Status = Problem is null ? null : $"Can't share this session: {Problem}";
    }

    private bool CanShare() => Problem is null && !IsSending && !IsShared;

    [RelayCommand(CanExecute = nameof(CanShare))]
    private async Task Share()
    {
        IsSending = true;
        Status = "Sending…";
        var error = await BenchmarkUploader.SendAsync(Payload);
        IsSending = false;
        IsShared = error is null;
        Status = error ?? "Shared! Thanks for helping other players.";
    }

    [RelayCommand]
    private void OpenGamePage() =>
        Process.Start(new ProcessStartInfo(BenchmarkUploader.GameUrl(_session.Game.AppId)) { UseShellExecute = true });
}
