using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.Versioning;

namespace SkimStats.Services;

// one finished steam game session, ready to show in the share prompt
public record BenchmarkSession(SteamGame Game, double AverageFps, double OnePercentLowFps, double MeasuredSeconds, string Resolution);

// whole-session frame times without keeping every frame: 0.1ms buckets up to 1000ms (~120kb)
public sealed class FrameHistogram
{
    private const double BucketMs = 0.1;
    private const int BucketCount = 10000;
    private readonly int[] _counts = new int[BucketCount];
    private readonly double[] _sums = new double[BucketCount]; // real time per bucket so the 1% low stays exact

    public long Count { get; private set; }
    public double TotalMs { get; private set; }

    public void Add(double frameMs)
    {
        int bucket = Math.Clamp((int)(frameMs / BucketMs), 0, BucketCount - 1);
        _counts[bucket]++;
        _sums[bucket] += frameMs;
        Count++;
        TotalMs += frameMs;
    }

    public double AverageFps => TotalMs <= 0 ? 0 : 1000.0 * Count / TotalMs;

    // same rule as FpsMonitor.OnePercentLowFps: average fps of the slowest 1% of frames, read from the slow end
    public double OnePercentLowFps()
    {
        if (Count == 0)
            return 0;
        long wanted = Math.Max(1, (long)Math.Ceiling(Count * 0.01));
        long taken = 0;
        double time = 0;
        for (int i = BucketCount - 1; i >= 0 && taken < wanted; i--)
        {
            if (_counts[i] == 0)
                continue;
            long take = Math.Min(_counts[i], wanted - taken);
            time += _sums[i] / _counts[i] * take; // a partly used bucket counts at its average frame time
            taken += take;
        }
        return time <= 0 ? 0 : 1000.0 * taken / time;
    }
}

// records fps for a steam game from the moment it's in front until it exits
// only frames drawn while the game is in front count, so alt-tab and pauses don't drag the average down
[SupportedOSPlatform("windows")]
public sealed class BenchmarkRecorder
{
    private const double PauseGapMs = 2000; // a gap this long means the game stopped drawing, same as FpsMonitor

    private readonly SteamLibrary _steam;
    private readonly object _lock = new();
    private readonly HashSet<int> _notSteam = []; // pids already checked, so other apps are looked up once
    private FrameHistogram _frames = new();
    private Process? _process;
    private SteamGame? _game;
    private string _resolution = "";
    private volatile int _countingPid; // frames only count for this pid, 0 = none

    // raised on the ui thread for sessions with at least a minute of measured play
    public event Action<BenchmarkSession>? SessionEnded;

    public BenchmarkRecorder(FpsMonitor fps, SteamLibrary steam)
    {
        _steam = steam;
        fps.FrameArrived += OnFrame;
    }

    // presentmon's thread
    private void OnFrame(int pid, double frameMs)
    {
        if (pid != _countingPid || frameMs > PauseGapMs)
            return;
        lock (_lock)
            _frames.Add(frameMs);
    }

    // once per stats tick on the ui thread, enabled = sharing is on and presentmon is running
    public void Tick(bool enabled, int pid)
    {
        if (_process is not null && HasExited(_process))
            End();
        if (!enabled)
        {
            Drop();
            return;
        }

        if (_process is null && pid != 0 && pid != Environment.ProcessId)
            TryStart(pid);

        bool gameInFront = _process is not null && pid == _process.Id;
        _countingPid = gameInFront ? pid : 0;
        if (gameInFront && Win32Interop.ForegroundMonitorSize() is var (width, height))
            _resolution = $"{width}x{height}";
    }

    private void TryStart(int pid)
    {
        if (_notSteam.Contains(pid))
            return;
        var game = Win32Interop.ProcessPath(pid) is { } path ? _steam.FindByExe(path) : null;
        if (game is null)
        {
            _notSteam.Add(pid);
            return;
        }
        try
        {
            _process = Process.GetProcessById(pid);
        }
        catch (ArgumentException)
        {
            return; // closed in the meantime
        }
        _game = game;
        _resolution = "";
        lock (_lock)
            _frames = new FrameHistogram();
    }

    private void End()
    {
        BenchmarkSession? session = null;
        lock (_lock)
        {
            if (_frames.TotalMs >= BenchmarkPayload.MinDurationS * 1000 && _resolution != "")
                session = new BenchmarkSession(_game!, _frames.AverageFps, _frames.OnePercentLowFps(), _frames.TotalMs / 1000, _resolution);
        }
        Drop();
        if (session is not null)
            SessionEnded?.Invoke(session);
    }

    private void Drop()
    {
        if (_process is null)
            return;
        _countingPid = 0;
        _process.Dispose();
        _process = null;
        _game = null;
    }

    // a protected process may refuse even this, treat that as still running
    private static bool HasExited(Process process)
    {
        try
        {
            return process.HasExited;
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return false;
        }
    }
}
