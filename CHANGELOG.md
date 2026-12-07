# Changelog

All notable changes to this project are documented here.
The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/).

## [1.0.0] - 2026-12-07

### Added
- Tray app with a flyout for brightness and volume (DDC/CI VCP 0x10 / 0x62)
- Mute and unmute from the speaker icon (VCP 0x8D)
- Settings page: Mute, Dim (10%), Start with Windows (on by default), Contrast, Sharpness
- Mouse-wheel control; only the latest slider value is sent while you drag
- `scripts/monitor.ps1` command-line control
- `build.ps1` build script that uses the C# compiler built into Windows

### Fixed
- Monitors that return physical-monitor handle 0 are now detected correctly
- Monitors that don't answer the capabilities request are supported
