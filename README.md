<p align="center">
  <img src="src/SkimStats/Assets/app-icon.png" width="96" alt="SkimStats icon">
</p>

<h1 align="center">SkimStats</h1>

<p align="center">
  A lightweight Windows system monitor with a click-through overlay for games.<br>
  Part of the <a href="https://skimmilkexe.dev/software">SkimMilk.EXE</a> app family.
</p>

<p align="center">
  <img src="docs/overlay-in-game.png" alt="SkimStats overlay in the top right corner of a game">
</p>

## Features

- **Live graphs** of CPU, RAM, GPU, disk and network usage in the main window
- **Game overlay**: a transparent, always-on-top, click-through window that shows the stats you pick, with optional mini graphs
- **FPS, 1% low and frame time** for the game in front, measured with Intel PresentMon
- **GPU and CPU temperatures**
- **Shows up only when you need it**: always, whenever a fullscreen app is in front, or only for the games you list
- **Customizable**: pick the stats, corner or drag-to-place position, monitor, size, font, color and background opacity
- **Global hotkey** (`Ctrl+Shift+O` by default) and a tray icon
- Starts minimized and can launch with Windows
- **Share your FPS with SkimLobby** (optional, off by default): after a Steam game closes, send that session's FPS and hardware so other players can see how the game runs
- **Light on resources**: the overlay uses well under 1% CPU

<p align="center">
  <img src="docs/overlay.png" alt="Overlay close-up showing FPS, CPU and GPU">
</p>

![Main window with live CPU, GPU, RAM, disk and network graphs](docs/main-window.png)

## Install

Download `SkimStats.exe` from the [latest release](https://github.com/SkimMilkEXE/SkimStats/releases/latest), put it anywhere and run it.

Needs Windows 10 or 11 (64-bit). Nothing else to install, because .NET is bundled into the exe. Settings are saved in `%AppData%\SkimStats`, and the PresentMon helper used for FPS is copied to `%LocalAppData%\SkimStats` the first time FPS is turned on.

Windows SmartScreen may warn you because the exe isn't code-signed. Click **More info → Run anyway**.

## Is it safe with anti-cheat?

The overlay is a normal window that sits on top of the game. SkimStats doesn't inject DLLs, hook DirectX or Vulkan, or touch the game's memory. FPS comes from frame events that Windows already logs (ETW), read by Intel's PresentMon.

The one exception is the optional **CPU temperature** (see below). It uses a kernel driver, and some anti-cheats don't like that. It's off by default.

## Sharing benchmarks with SkimLobby

SkimStats can help other players see how a game runs on their hardware by sharing your results with [SkimLobby](https://skimlobby.com). It's **off by default**, and nothing is ever sent without you clicking **Share**.

To turn it on, open **Settings** and switch on **Ask to share FPS results after a game** under **SkimLobby**. It needs FPS turned on, and only works for games installed through Steam. Switch it off again in the same place.

When a Steam game closes after at least a minute of play, a small window shows the game, how long you played, and an optional graphics preset picker. It lists every field that will be sent, with its value:

- **Game**: the Steam app ID
- **Hardware**: your GPU and CPU names, total RAM in GB, and the game's screen resolution
- **Performance**: average FPS, 1% low FPS, and how many seconds were measured
- **Preset**: only if you pick one
- **SkimStats version**
- **Install ID**: a random ID made by SkimStats the first time the prompt opens. It isn't based on your hardware or accounts, and SkimLobby only stores a hash of it, to limit spam.

No name, Steam account, file paths or list of running apps is sent. There's no account or login.

Only time with the game in front and drawing frames counts. Time spent alt-tabbed, minimized or on a frozen loading screen is left out, so it doesn't pull the average down. You can share up to 20 sessions a day.

## Notes and limits

- **Exclusive fullscreen.** The overlay works over borderless/windowed games and most "fullscreen" games on Windows 10/11, because Windows runs them with fullscreen optimizations. A game in true exclusive fullscreen draws over everything, the overlay included. Switch it to borderless if that happens.
- **FPS needs a one-time permission.** Windows only lets admins and members of the *Performance Log Users* group read frame timings. Turn on FPS in settings and click **Allow FPS tracking**. That adds your account to the group after one admin prompt. Sign out of Windows and back in for it to take effect.
- **CPU temperature needs admin and the PawnIO driver.** Reading the CPU sensor needs the free [PawnIO](https://pawnio.eu/) driver installed and SkimStats running as admin. Settings has buttons for both. GPU temperature needs neither: it comes from the same source Task Manager uses.
- **Windows only** for now. A Linux build may come later.

## Build from source

Needs the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0).

```powershell
dotnet run --project src/SkimStats   # run
dotnet test                          # run the tests
.\publish.ps1                        # build the release exe into artifacts/
```

### Tech

- C# / .NET 10 with [Avalonia UI](https://avaloniaui.net/), using MVVM via CommunityToolkit.Mvvm
- [LiveCharts2](https://livecharts.dev/) for the main window graphs, and a small custom-drawn sparkline for the overlay
- Win32 interop for click-through windows, global hotkeys and foreground-app detection
- Performance counters, `GlobalMemoryStatusEx`, network interface stats and D3DKMT (GPU temperature)
- [PresentMon](https://github.com/GameTechDev/PresentMon) for FPS and [LibreHardwareMonitor](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor) for CPU temperature
- Steam app lookup from Steam's local library files (`libraryfolders.vdf`, `appmanifest_*.acf`), no network
- xUnit tests for the core logic (ring buffer, formatting, network rates, hotkeys, frame stats, overlay show/hide rules, benchmark histogram, Steam file parsing and upload checks)

```
src/SkimStats/
  Models/       settings and stat snapshots
  Services/     stat readers, sampler, hotkeys, win32 interop, fps monitor, skimlobby sharing
  ViewModels/   main, overlay, settings and share prompt view models
  Views/        main window, overlay, settings, share prompt
  Controls/     sparkline
tests/SkimStats.Tests/
```

## License

[MIT](LICENSE). Bundled third-party software and its licenses are listed in [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
