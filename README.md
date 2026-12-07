<p align="center">
  <img src="docs/images/logo.png" width="112" alt="DDC Monitor Tray logo">
</p>

<h1 align="center">DDC Monitor Tray</h1>

<p align="center">
  Control your external monitor's <b>brightness</b> and <b>volume</b> from the Windows taskbar.<br>
  No vendor software, no drivers. A single tiny exe that talks standard DDC/CI.
</p>

<p align="center">
  <img alt="Platform" src="https://img.shields.io/badge/platform-Windows%2010%20%7C%2011-0078D4?logo=windows&logoColor=white">
  <img alt=".NET Framework" src="https://img.shields.io/badge/.NET%20Framework-4.7.2%2B-512BD4">
  <img alt="Language" src="https://img.shields.io/badge/language-C%23-239120">
  <img alt="License" src="https://img.shields.io/badge/license-MIT-A50034">
  <a href="https://github.com/jxm4/ddc-monitor-tray/releases/latest"><img alt="Release" src="https://img.shields.io/github/v/release/jxm4/ddc-monitor-tray?color=A50034"></a>
</p>

<p align="center">
  <a href="https://github.com/jxm4/ddc-monitor-tray/releases/latest"><b>⬇ Download the latest release</b></a>
</p>

<p align="center">
  <img src="docs/images/banner.png" alt="DDC Monitor Tray: main panel and settings panel" width="820">
</p>

---

## Why

Monitor makers ship large companion apps (hundreds of MB, background services, auto-updaters) just to move a brightness slider.
But almost every external monitor already supports **DDC/CI**, a standard way for the PC to change monitor settings over the HDMI or DisplayPort cable.
Windows has a built-in API for it, so a ~26 KB tray app is all you need.

## Features

- **Brightness** and **volume** sliders in a Windows 11-style flyout that opens from a tray icon
- **Mute / unmute**: click the speaker icon next to the volume slider
- **Settings page** (gear icon):
  - Mute
  - Dim (10%) toggle that remembers your previous brightness
  - Start with Windows (on by default)
  - Contrast
  - Sharpness
- Mouse-wheel support on every slider; while you drag, only the latest value is sent to the monitor, so it doesn't lag
- Reads the monitor's real values every time you open the flyout
- Rounded, dark, accent-tinted UI; closes on <kbd>Esc</kbd> or when you click away
- Single instance, nothing to install, no admin rights needed
- Bonus: a PowerShell script (`scripts/monitor.ps1`) for keyboard shortcuts and automation

## Screenshots

| Main panel | Settings |
|:--:|:--:|
| <img src="docs/images/main_view.png" width="360" alt="Main panel"> | <img src="docs/images/settings_view.png" width="360" alt="Settings panel"> |

## Getting started

### Requirements
- Windows 10 or 11 (.NET Framework 4.7.2+ is built in)
- An **external** monitor with **DDC/CI enabled** in its on-screen menu (usually on by default)

### Download

Grab `DDC-Monitor-Tray-<version>-win.zip` from the [latest release](https://github.com/jxm4/ddc-monitor-tray/releases/latest), unzip it anywhere, and run `LGMonitorTray.exe`.
The exe is unsigned, so SmartScreen may warn the first time: click **More info → Run anyway**, or build it yourself (below).

### Build from source

There is no Visual Studio or SDK to install. Windows already includes the C# compiler.

```powershell
git clone https://github.com/jxm4/ddc-monitor-tray.git
cd ddc-monitor-tray
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

This produces `dist\LGMonitorTray.exe`.

### Run

Double-click `dist\LGMonitorTray.exe`. A red monitor icon appears in the system tray.

| Action | What it does |
|---|---|
| Left-click the icon | Open or close the flyout |
| Right-click the icon | Open / Exit menu |
| Gear icon | Settings page |
| Refresh icon | Re-detect the monitor |

> **Tip:** Windows puts new tray icons in the hidden-icons menu (**^**). Drag the icon onto the taskbar to keep it visible.

### Command line (optional)

```powershell
.\scripts\monitor.ps1                    # show brightness, volume, mute
.\scripts\monitor.ps1 -Brightness 40     # absolute (0-100)
.\scripts\monitor.ps1 -Brightness +10    # relative
.\scripts\monitor.ps1 -Volume 20
.\scripts\monitor.ps1 -Mute              # or -Unmute
```

## How it works

The app uses the Windows **High-Level Monitor Configuration API** (`dxva2.dll`). Windows sends standard **MCCS VCP** codes to the monitor over DDC/CI (I²C on the video cable):

| Control | VCP code | Range |
|---|:--:|---|
| Brightness | `0x10` | 0–100 |
| Contrast | `0x12` | 0–100 |
| Volume | `0x62` | 0–100 |
| Mute | `0x8D` | 1 = muted, 2 = unmuted |
| Sharpness | `0x87` | monitor-defined |

```
Slider ──► write queue (latest value per code) ──► SetVCPFeature ──► dxva2 ──► GPU driver ──► DDC/CI ──► monitor
Open   ──► GetVCPFeatureAndVCPFeatureReply  ◄──────────────────────────────────────────────────────────┘
```

Notes from development:
- Some monitors never answer the *capabilities* request, so the app does not depend on it. It reads each code directly.
- `GetPhysicalMonitorsFromHMONITOR` can return handle `0`, and DDC calls on that handle fail. The app detects this and opens a second, valid handle.

## Compatibility

| Works | Doesn't work |
|---|---|
| Most external monitors over HDMI / DisplayPort / USB-C DP-Alt | Built-in laptop panels (they use a different brightness path) |
| Any brand: LG, Dell, Samsung, ASUS, BenQ, AOC, ... | Monitors with DDC/CI turned off in their menu |
| | Some docks, KVM switches and adapters that don't pass DDC/CI |

Controls a monitor doesn't support (for example, volume on a monitor with no speakers) show `--`.
With several external monitors, the first one that responds is controlled.

Tested on an LG UltraGear 27GS60QC (DisplayPort) on Windows 11.

## Project layout

```
ddc-monitor-tray/
├─ src/LGMonitorTray.cs     # the whole app (WinForms, ~550 lines)
├─ scripts/monitor.ps1      # command-line control
├─ build.ps1                # one-step build with the built-in csc.exe
└─ docs/images/             # logo and screenshots
```

## Roadmap

- [ ] Multi-monitor picker
- [ ] Global hotkeys for brightness and volume
- [ ] Input source switching (VCP `0x60`)

## Contributing

Issues and pull requests are welcome. Please keep the app dependency-free and buildable with `build.ps1`.

## License

[MIT](LICENSE)

## Disclaimer

This is an independent project and is not affiliated with, endorsed by, or sponsored by LG Electronics or any other monitor manufacturer.
All trademarks belong to their respective owners. Changing monitor settings over DDC/CI is a standard feature, but use it at your own risk.
