using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.Versioning;
using System.Security;
using Microsoft.Win32;

namespace SkimStats.Services;

// raw cpu / gpu / ram names for benchmark sharing, read from the registry so no extra packages
[SupportedOSPlatform("windows")]
public static class HardwareInfo
{
    private const string DisplayAdapterClass = @"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}";

    // software and remote-desktop adapters that aren't a real gpu
    private static readonly string[] NotAGpu = ["Basic Display", "Basic Render", "Virtual", "Remote", "Parsec", "Indirect"];

    // shortcut: guesses discrete cards by name, read the game's adapter from the gpu engine counters if laptops pick wrong
    private static readonly string[] DiscreteNames = ["NVIDIA", "Radeon RX", "Radeon Pro", "Arc(TM) A", "Arc(TM) B"];

    // e.g. "AMD Ryzen 7 5800X3D 8-Core Processor", empty if unreadable
    public static string CpuName()
    {
        using var key = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0");
        return (key?.GetValue("ProcessorNameString") as string)?.Trim() ?? "";
    }

    // e.g. "NVIDIA GeForce RTX 4070", the discrete card when there's also an integrated one
    public static string GpuName()
    {
        var names = new List<string>();
        using var adapters = Registry.LocalMachine.OpenSubKey(DisplayAdapterClass);
        foreach (var sub in adapters?.GetSubKeyNames() ?? [])
        {
            try
            {
                using var key = adapters!.OpenSubKey(sub);
                if (key?.GetValue("DriverDesc") is string name)
                    names.Add(name.Trim());
            }
            catch (Exception ex) when (ex is SecurityException or UnauthorizedAccessException)
            {
                // the "Properties" subkey is admin only, it isn't an adapter anyway
            }
        }
        return PickGpu(names) ?? "";
    }

    public static string? PickGpu(IEnumerable<string> names)
    {
        var real = names.Where(n => !NotAGpu.Any(w => n.Contains(w, StringComparison.OrdinalIgnoreCase))).ToList();
        return real.FirstOrDefault(n => DiscreteNames.Any(w => n.Contains(w, StringComparison.OrdinalIgnoreCase)))
            ?? real.FirstOrDefault();
    }

    // total physical memory rounded to whole gb, e.g. 31.9 -> 32
    public static int RamGb() => (int)Math.Round(GC.GetGCMemoryInfo().TotalAvailableMemoryBytes / (1024.0 * 1024 * 1024));
}
