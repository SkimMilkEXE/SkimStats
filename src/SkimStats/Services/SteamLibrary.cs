using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.Versioning;
using System.Security;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace SkimStats.Services;

public record SteamGame(int AppId, string Name);

// finds which installed steam game an exe belongs to, from steam's local files only (no network)
[SupportedOSPlatform("windows")]
public sealed class SteamLibrary
{
    // each game's install folder (ending in a slash) and the game it belongs to
    private List<(string Folder, SteamGame Game)> _games = [];

    // null when the exe isn't inside any steam game's folder
    public SteamGame? FindByExe(string exePath)
    {
        // a miss might be a game installed since the last read, so reload once before giving up
        if (Match(exePath) is { } game)
            return game;
        Reload();
        return Match(exePath);
    }

    private SteamGame? Match(string exePath) =>
        _games.FirstOrDefault(g => exePath.StartsWith(g.Folder, StringComparison.OrdinalIgnoreCase)).Game;

    private void Reload()
    {
        var games = new List<(string, SteamGame)>();
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam");
            if (key?.GetValue("SteamPath") is string steamPath)
            {
                var vdf = Path.Combine(steamPath, "steamapps", "libraryfolders.vdf");
                var libraries = File.Exists(vdf) ? ParseLibraryFolders(File.ReadAllText(vdf)) : [];

                // the main steam folder is always a library, even if the vdf is missing
                foreach (var library in libraries.Append(steamPath).Select(Path.GetFullPath).Distinct(StringComparer.OrdinalIgnoreCase))
                {
                    var steamapps = Path.Combine(library, "steamapps");
                    if (!Directory.Exists(steamapps))
                        continue;
                    foreach (var file in Directory.EnumerateFiles(steamapps, "appmanifest_*.acf"))
                    {
                        if (ParseManifest(File.ReadAllText(file)) is not { } manifest)
                            continue;
                        var folder = Path.GetFullPath(Path.Combine(steamapps, "common", manifest.InstallDir));
                        games.Add((folder.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar, new SteamGame(manifest.AppId, manifest.Name)));
                    }
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException or ArgumentException)
        {
            Trace.WriteLine($"couldn't read steam libraries: {ex.Message}");
        }
        _games = games;
    }

    // libraryfolders.vdf lists each library as "path"  "D:\\SteamLibrary"
    public static List<string> ParseLibraryFolders(string vdf) =>
        KeyPattern("path").Matches(vdf).Select(m => Unescape(m.Groups[1].Value)).ToList();

    // appmanifest_<id>.acf has "appid", "name" and "installdir", null if any is missing
    public static (int AppId, string Name, string InstallDir)? ParseManifest(string acf)
    {
        var appId = KeyPattern("appid").Match(acf);
        var name = KeyPattern("name").Match(acf);
        var installDir = KeyPattern("installdir").Match(acf);
        if (!appId.Success || !installDir.Success || !int.TryParse(appId.Groups[1].Value, out int id))
            return null;
        var dir = Unescape(installDir.Groups[1].Value);
        return (id, name.Success ? Unescape(name.Groups[1].Value) : dir, dir);
    }

    // "key"  "value" with \" and \\ escapes inside the value
    private static Regex KeyPattern(string key) =>
        new($"\"{key}\"\\s+\"((?:[^\"\\\\]|\\\\.)*)\"", RegexOptions.IgnoreCase);

    private static string Unescape(string value) => Regex.Replace(value, @"\\(.)", "$1");
}
