<div align="center">

<img src="src/Prism.Desktop/Assets/prism.png" width="128" alt="Prism Desktop Icon" />

# Prism Desktop

**A modern, native cross-platform desktop client for the Lampa media ecosystem — built for Windows 10/11 and Linux.**

[![Build & Release](https://github.com/sh1zuku-svg/prism-desktop/actions/workflows/release.yml/badge.svg)](https://github.com/sh1zuku-svg/prism-desktop/actions/workflows/release.yml)
[![Release](https://img.shields.io/github/v/release/sh1zuku-svg/prism-desktop?color=f5b841&label=Release)](https://github.com/sh1zuku-svg/prism-desktop/releases/latest)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4?logo=dotnet&logoColor=white)](https://dotnet.microsoft.com/)
[![Avalonia UI](https://img.shields.io/badge/Avalonia%20UI-11.2-8B44AC?logo=avaloniaui&logoColor=white)](https://avaloniaui.net/)
[![Platforms](https://img.shields.io/badge/Platforms-Windows%2010%2F11%20%7C%20Linux-0078D4?logo=linux&logoColor=white)](#installation)
[![License: MIT](https://img.shields.io/badge/License-MIT-yellow.svg)](LICENSE)

<br />

<img src="docs/screenshots/linux-showcase.png" width="880" alt="Prism Desktop Showcase" />

</div>

---

## About Prism Desktop

**Prism Desktop** is a native cross-platform desktop application for **Windows 10/11** and **Linux** built with **C#**, **.NET 8**, **Avalonia UI**, and **FluentAvalonia**. Designed specifically for desktop screens, it delivers smooth catalog browsing for movies, series, cartoons, and anime, integrated torrent discovery and streaming, and hardware-accelerated playback via a built-in **`libmpv`** player.

All core Lampa integrations — **TMDB**, **CUB**, **TorrServer**, **Jackett / JacRed / Prowlarr**, and **Lampa JS plugins** (on Windows) — work seamlessly, with a full **multilingual interface (`English`, `Russian`, `Ukrainian`)** across both Windows 10/11 and Linux.

> Looking for the Android mobile companion (with Wi-Fi LAN Cast to PC)? Check out [sh1zuku-svg/prism](https://github.com/sh1zuku-svg/prism).

---

## Key Features

- **Native Design & Multilingual UI**
  - **Windows 10 / 11:** Native **Mica**, **Acrylic Blur**, DWM rounded window corners, and system accent color integration.
  - **Linux (X11 / Wayland / SteamOS):** Hardware-accelerated OpenGL UI with dark and light themes.
  - **Prism Cinema & Languages:** Signature dark theater theme and a built-in **multilingual UI (`English`, `Russian`, `Ukrainian`)** available on both Windows 10/11 and Linux.
- **Built-In `libmpv` Player**
  - **Windows:** **D3D11 / DXVA2** hardware rendering (`4K HDR`, `HEVC`, `AV1`) with a transparent DWM overlay.
  - **Linux:** Direct OpenGL rendering via `mpv_render_context` across **Wayland**, **X11**, and fullscreen without window-layering artifacts.
  - **Clean Audio Boost (`0..+12 dB`)** without clipping (`FFmpeg volume + alimiter`), plus audio and subtitle delay adjustment (`±0.5s`).
  - **Online TMDB Subtitle Search** directly from the subtitle menu, adjustable text size, and drag-and-drop `.srt` / `.ass` / `.vtt` support.
  - **Picture Controls** (brightness, contrast, saturation, gamma), **Picture-in-Picture (PiP)** mini-player, **frame screenshots**, and **seek-bar hover timestamps**.
  - Quick handoff to external players (`PotPlayer`, `VLC`, `MPC-HC`, `mpv`, `Celluloid`, `Haruna`, `SMPlayer`).
- **Phone ↔ PC Sync (LAN Cast) & TorrServer**
  - One-click automatic installation and launch of a local `TorrServer` instance, or connection to an external server.
  - Receive video streams over local Wi-Fi from **Prism Android** (UDP auto-discovery + HTTP receiver on port `8195`).
  - Offline download manager with queue management, speed/ETA tracking, and background system tray operation.
  - Search across **Jackett / JacRed / Prowlarr / TorrServer**, **CUB** bookmark and watch-history sync, and `magnet:` / `.torrent` file associations.
- **Windows Extras**
  - **Lampa JS plugins** (powered by **Microsoft Edge WebView2**), **Windows SMTC** media key controls, and **Discord Rich Presence**.

---

## Tech Stack

| Layer | Technology |
| --- | --- |
| **Language & Runtime** | C# 12, .NET 8 |
| **UI Framework** | Avalonia UI 11.2.3, FluentAvaloniaUI 2.2.0 |
| **Playback** | `libmpv` (D3D11 / DXVA2 on Windows, OpenGL `mpv_render_context` on Linux) |
| **Database & Storage** | SQLite (`Microsoft.Data.Sqlite`), local settings & CUB cloud sync |
| **Networking & Cast** | `HttpClient`, UDP LAN discovery + HTTP receiver (port `8195`) |
| **Windows Integrations** | Microsoft Edge WebView2 (JS plugins), Windows SMTC, Discord Rich Presence |
| **Localization** | Multilingual UI (`English`, `Russian`, `Ukrainian`) across Windows & Linux |

---

## Keyboard Shortcuts

| Shortcut | Action |
| --- | --- |
| `Space` / `K` / Click | Play / Pause |
| `←` / `→` | Seek backward / forward |
| `↑` / `↓` or Mouse Wheel | Volume ±5% |
| `F` / `F11` / Double-click | Toggle fullscreen |
| `I` | Picture-in-Picture (PiP) mini-player |
| `S` | Save frame screenshot (`Pictures/Prism`) |
| `M` | Mute / Unmute |
| `[` / `]` | Playback speed (−0.25x / +0.25x) |
| `N` / `P` | Next / Previous episode |
| `H` | Hide / Show player controls |
| `F1` | Keyboard shortcuts help |
| `Ctrl + F` | Focus search bar |
| `Esc` | Exit mode / Close player |

---

## Installation

### Windows 10 / 11

Download from [GitHub Releases](https://github.com/sh1zuku-svg/prism-desktop/releases):

- `prism-desktop-setup-v*.exe` — Windows installer
- `prism-desktop-portable-v*-win-x64.zip` — Portable build (no installation required)

### Linux (Ubuntu / Debian / Arch / Fedora / SteamOS)

Download from [GitHub Releases](https://github.com/sh1zuku-svg/prism-desktop/releases):

- **Debian / Ubuntu (`.deb`):**
  ```bash
  sudo apt update
  sudo apt install ./prism-desktop_*_amd64.deb
  ```
- **Any distribution (`.AppImage`):**
  ```bash
  chmod +x PrismDesktop-*-x86_64.AppImage
  ./PrismDesktop-*-x86_64.AppImage
  ```
- **Portable archive (`.tar.gz`):** `prism-desktop-portable-v*-linux-x64.tar.gz`

> **Note:** For the built-in player in the `.AppImage` or `.tar.gz` build, make sure `libmpv` is installed on your system (`sudo apt install libmpv2` on Ubuntu/Debian, `sudo pacman -S mpv` on Arch, `sudo dnf install mpv-libs` on Fedora). Installing via `.deb` pulls in `libmpv2 | libmpv1` automatically.

---

## Build From Source

Requires the **.NET 8 SDK**:

```bash
git clone https://github.com/sh1zuku-svg/prism-desktop.git
cd prism-desktop
dotnet test

# Windows x64:
dotnet publish src/Prism.Desktop/Prism.Desktop.csproj -c Release -f net8.0-windows10.0.19041.0 -r win-x64 --self-contained true -o publish/win-x64

# Linux x64:
dotnet publish src/Prism.Desktop/Prism.Desktop.csproj -c Release -f net8.0 -r linux-x64 --self-contained true -o publish/linux-x64
```

Pre-built installers and packages are published automatically in [GitHub Releases](https://github.com/sh1zuku-svg/prism-desktop/releases).

---

## О проекте (RU) / Про проєкт (UA)

- **RU:** **Prism Desktop** — это нативное кроссплатформенное приложение для **Windows 10/11** и **Linux** (`C#`, `.NET 8`, `Avalonia UI`, `FluentAvalonia`, `libmpv`) с поддержкой русского, украинского и английского языков. Приложение объединяет каталог TMDB, синхронизацию CUB, поиск торрентов (Jackett/JacRed/Prowlarr/TorrServer), менеджер загрузок, приём видео с телефона по Wi-Fi (LAN Cast) и аппаратный плеер с субтитрами, усилением звука и режимом PiP.
- **UA:** **Prism Desktop** — це нативний кросплатформний додаток для **Windows 10/11** та **Linux** (`C#`, `.NET 8`, `Avalonia UI`, `FluentAvalonia`, `libmpv`) з підтримкою української, російської та англійської мов. Додаток поєднує каталог TMDB, синхронізацію CUB, пошук торентів (Jackett/JacRed/Prowlarr/TorrServer), менеджер завантажень, прийом відео з телефону по Wi-Fi (LAN Cast) і апаратний плеєр із субтитрами, підсиленням звуку та режимом PiP.
