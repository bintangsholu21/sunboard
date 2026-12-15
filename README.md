<div align="center">

# ☀️ Sunboard

**Native Windows Desktop Soundboard with Solar Stream Deck UI, Global Numpad Shortcuts & Dual WASAPI Audio Output**

![.NET 10](https://img.shields.io/badge/.NET-10.0--windows-512BD4?style=flat-square&logo=dotnet)
![WPF](https://img.shields.io/badge/UI-WPF%20%28MVVM%29-F59E0B?style=flat-square)
![Version](https://img.shields.io/badge/Version-v1.0.0-EA580C?style=flat-square)
![Audio](https://img.shields.io/badge/Audio-WASAPI%20Dual%20Output-10B981?style=flat-square)
![Offline](https://img.shields.io/badge/Privacy-100%25%20Offline--First-3B82F6?style=flat-square)

[Screenshots](#-screenshots) · [Key Features](#-key-features) · [Shortcuts](#-default-numpad-shortcuts) · [VB-CABLE Guide](#-virtual-audio-device-routing-vb-cable-guide) · [Quick Start](#-build-test-run--publish) · [Benchmarks](#-measured-performance--packaging-v100-win-x64)

</div>

---

**Sunboard** is a native Windows desktop soundboard built from the ground up with **C# / .NET 10 / WPF** using clean **MVVM** architecture. Designed with a warm solar-obsidian **4×3 Stream Deck-style** interface, Sunboard delivers overlapping low-latency playback, global `WH_KEYBOARD_LL` hotkeys across fullscreen games and voice chats, dual-endpoint WASAPI routing (speakers + virtual cable), system tray background operation, and zero cloud dependencies.

---

## 📸 Screenshots

### Solar Stream Deck & Live Pad Inspector
Paginated **4×3 (12-pad)** soundboard grid with per-pad gradient cards, custom colors and icons, shortcut badges, category filter pills, real-time search, and a live side Inspector.

![Sunboard Soundboard View](docs/screenshots/soundboard.png)

### Audio Output Routing, Engine Limits & VB-CABLE Settings
Independent **Main** and **Secondary** WASAPI playback selectors, voice concurrency policies (`1–32` voices), bounded LRU cache management, system tray & startup options, and built-in virtual audio routing guidance.

![Sunboard Settings View](docs/screenshots/settings.png)

---

## ✨ Key Features

### 🎛️ Solar Stream Deck UI & Live Inspector
- **4×3 Paginated Deck (`UniformGrid`):** Color-coded pads with custom gradient backdrops, accent icons, format/duration badges, shortcut pills, and an animated 13-bar waveform equalizer rendered strictly while a pad is playing.
- **Dedicated Inspector Panel:** Edit sound name, assign category (`Effects`, `Memes`, `Alerts`, or custom), capture a custom shortcut, fine-tune per-sound volume (`0%–100%`), open **Clip Range / Trim** (`Trim...`), pick pad color & icon, toggle Main/Secondary outputs, relink missing files, copy into the managed library folder, or test playback instantly.
- **Non-Destructive Audio Clip / Trim Range:** Set custom **Start** and **End** seconds (or apply quick `3s` / `5s` / `10s` limits) via an interactive waveform preview modal—automatically offered when importing a single new file and editable anytime via Inspector or right-click menu, without modifying the original audio file.
- **Modern Frameless Dark Chrome:** Integrated custom dark title bar with live shortcut status pill, Fluent-style glowing sidebar navbar, and slim dark scrollbars.

### 🔊 Hardened Multi-Sound WASAPI Audio Engine
- **True Overlapping Playback:** Persistent `MixingSampleProvider` (44.1 kHz IEEE Float Stereo) automatically normalizes mono/multi-channel tracks and resamples sample rates (`WdlResamplingSampleProvider`).
- **Bounded 48 MB LRU Cache:** Decoded PCM audio is cached in memory up to `48 MB` for instant zero-decode re-triggers, while large files (`> 8 MB`) stream directly from disk to keep RAM low.
- **Single Sound vs. Overlap Mode:** Enabled **Single Sound Mode** by default so triggering a second pad immediately stops the previous sound cleanly (with a one-click toolbar toggle to switch back to **Overlap Sounds** anytime), plus configurable **Max Simultaneous Voices** (`1–32`) and `StopOldest` / `RejectNew` overflow policies.

### 🎧 Dual Audio Output & Virtual Cable Routing
- **Live WASAPI Enumeration:** Detects active playback endpoints via `MMDeviceEnumerator` and live plug/unplug events (`IMMNotificationClient`) **without ever changing your Windows Default Audio Device**.
- **Three Routing Modes:** Switch seamlessly between **Main Output Only**, **Secondary Output Only**, and **Both Outputs (Main + Secondary)**.
- **Independent Endpoint Fallback:** If your Secondary virtual device disconnects mid-session in **Both** mode, Main continues playing cleanly with a non-blocking status warning.

### ⌨️ Global Keyboard Hook (`WH_KEYBOARD_LL`)
- **Works Everywhere:** Triggers sounds reliably while focused inside Discord, OBS, browsers, or borderless/windowed games.
- **Strict Numpad Accuracy:** Distinguishes **Numpad** keys from top **Number Row** (`1–9`, `0`) and navigation keys across both **NumLock ON** and **NumLock OFF**.
- **Safe Shortcut Capture:** Rejects dangerous OS/typing combinations (`Ctrl+C`, `Alt+Tab`, `Win+*`, bare letter keys), prevents duplicate bindings, and includes a one-click **Pause Shortcuts** toggle for uninterrupted typing.

### 📁 User-Owned Library & Organization
- **Multi-Format Decoder Validation:** Imports **WAV**, **MP3**, and **OGG Vorbis**, verifying real audio readability during import with duplicate detection and partial batch error reporting.
- **Categories & Safe Removal:** Create or delete categories in **Library** (deleting a category keeps all sounds as `Uncategorized`). Removing a pad deletes only Sunboard metadata—**never** your original audio files.
- **Optional Copy-to-Library:** Keep pointing to original folders by default, or enable auto-copy / manual **Copy to Library** (`%LocalAppData%\Sunboard\Sounds\`) with automatic filename collision handling.

### 📥 System Tray & Windows Startup
- **Tray Background Mode (`NotifyIcon`):** Quick right-click tray controls for **Open Sunboard**, **Stop All**, **Mute / Unmute Audio**, **Shortcuts Active / Paused**, and **Exit**.
- **Clean Per-User Startup:** Optional **Minimize to tray**, **Close (X) to tray**, and **Start with Windows** via standard per-user Startup shortcut (`Sunboard.lnk`) with `--minimized` support—no hidden Task Scheduler entries or registry bloat.

---

## ⌨️ Default Numpad Shortcuts

| Key | Action | Default State |
|---|---|---|
| `Num 7` – `Num 9` | Sound Slot 1 – 3 | Enabled |
| `Num 4` – `Num 6` | Sound Slot 4 – 6 | Enabled |
| `Num 1` – `Num 3` | Sound Slot 7 – 9 | Enabled |
| `Num 0` | Stop All | Enabled |
| `Num .` (`Decimal`) | Mute / Unmute | Enabled |
| `Num +` (`Add`) | Master Volume Up (`+5%`) | Enabled |
| `Num -` (`Subtract`) | Master Volume Down (`-5%`) | Enabled |
| `Num Enter` | Random Sound | Disabled (opt-in in Settings) |

### Command-Line Flags
- `--minimized` — Launches directly into the Windows system tray without opening the main window.
- `--hardware-render` — Opts into WPF Direct3D hardware rendering (`RenderMode.Default`). By default, Sunboard uses `RenderMode.SoftwareOnly` so static vector gradients avoid D3D9-on-12 GPU memory commit overhead (`300+ MB` on some Intel drivers).

---

## 🔌 Virtual Audio Device Routing (VB-CABLE Guide)

Sunboard does **not** install or bundle a kernel audio driver. To broadcast sound effects into Discord, OBS, games, or voice meetings alongside your headphones:

```mermaid
flowchart LR
    S["☀️ Sunboard Dual Mixer"] --> M["🎧 Main Output<br/>(Speakers / Headset)"]
    S --> V1["🔊 Secondary Output<br/>(CABLE Input)"]
    V1 --> V2["🎙️ Virtual Mic<br/>(CABLE Output)"]
    V2 --> App["💬 Discord / OBS / Game / Meeting"]
```

1. **Install VB-CABLE** (or another virtual audio cable driver) separately on Windows.
2. In Sunboard **Settings → Audio Output & Dual Routing**, choose your headset/speakers as **Main output**, select the virtual playback endpoint (e.g., `CABLE Input`) as **Secondary output**, and switch mode to **Both Outputs (Main + Secondary)**.
3. In Discord, OBS, or your game, select the matching virtual recording endpoint (`CABLE Output`) as your **Microphone / Input Device**.
4. Adjust Master Volume and per-sound levels until balanced.
5. **Prevent feedback loops:** Do **not** enable Windows *"Listen to this device"* on `CABLE Output` or route your physical mic back into `CABLE Input`.

> **Synchronization note:** Main and Secondary devices run on independent hardware/virtual clocks and buffers, so a minor latency offset between speakers and virtual cable can occur in **Both** mode.

---

## 🛠️ Build, Test, Run & Publish

Prerequisites: **.NET 10 SDK** on Windows 10/11 (`x64`).

```powershell
# 1. Restore dependencies & compile Release build
dotnet restore .\Sunboard.slnx
dotnet build .\Sunboard.slnx -c Release --no-restore

# 2. Run all 46 automated unit tests
dotnet test .\Sunboard.slnx -c Release --no-build --logger "console;verbosity=normal"

# 3. Launch during development
dotnet run --project .\Sunboard\Sunboard.csproj

# 4. Publish standalone win-x64 single-file executable
dotnet publish .\Sunboard\Sunboard.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true
```

Published executable output:
- `Sunboard\bin\Release\net10.0-windows\win-x64\publish\Sunboard.exe`

---

## 🧩 Project Structure & Dependencies

- `Sunboard/` — Main `.NET 10` WPF application (`Models/`, `ViewModels/`, `Views/`, `Services/`, `Converters/`, `Commands/`, `Resources/`)
- `Tests/Sunboard.Tests/` — Automated xUnit test suite covering validation, library persistence, `WH_KEYBOARD_LL` normalization/validation, WASAPI dual routing & fallback, bounded cache/voice limits, startup shortcuts, and categories.

| Package | Version | Project | Purpose |
|---|---|---|---|
| `NAudio` | `2.2.1` | `Sunboard` | WASAPI playback (`WasapiOut`), device enumeration (`MMDeviceEnumerator`), sample mixing/resampling (`MixingSampleProvider`, `WdlResamplingSampleProvider`, `VolumeSampleProvider`), WAV/MP3 decoding (`AudioFileReader`). |
| `NAudio.Vorbis` | `1.5.0` | `Sunboard` | OGG Vorbis decoding (`VorbisWaveReader`) for playback and import validation. |
| `Microsoft.NET.Test.Sdk` | `17.13.0` | `Sunboard.Tests` | Test host and execution runtime. |
| `xunit` | `2.9.3` | `Sunboard.Tests` | Unit testing framework. |
| `xunit.runner.visualstudio` | `3.0.2` | `Sunboard.Tests` | Test discovery and runner adapter for `dotnet test`. |

---

## 📂 Local Data & Startup Locations

| Purpose | Path |
|---|---|
| **Settings JSON (`SchemaVersion = 2`)** | `%AppData%\Sunboard\settings.json` |
| **Rolling Diagnostic Logs** | `%AppData%\Sunboard\logs\sunboard.log` |
| **Managed Library Copies** | `%LocalAppData%\Sunboard\Sounds\` |
| **Per-User Startup Shortcut** | `%AppData%\Microsoft\Windows\Start Menu\Programs\Startup\Sunboard.lnk` |

---

## 📊 Measured Performance & Packaging (`v1.0.0` `win-x64`)

Measured directly on the published self-contained single-file `Sunboard.exe` (`net10.0-windows`, `win-x64` Release, Windows 11 x64, 4 MP3 sounds configured, default software WPF rendering):

| Metric | Measured Result |
|---|---|
| **Published Single-File Size** | `173,971,839` bytes (`165.91 MB`) |
| **Minimized in System Tray (`--minimized`, `t=10s`)** | Working Set `125.81 MB` · Private Memory `59.52 MB` |
| **Visible Window Startup (`MainWindowHandle` ready)** | `4,686 ms` |
| **Visible Window Idle Steady-State (`t=10s → t=15s`)** | Working Set `163.76 MB` · Private Memory `87.17 MB` · Idle CPU delta `0 ms` (`~0%`) |

---

## ⚠️ Known Limitations

- **Windows 10/11 Only:** Built on Win32 `WH_KEYBOARD_LL`, WASAPI (`MMDeviceEnumerator`/`WasapiOut`), WPF, and WinForms `NotifyIcon`.
- **Elevated Foreground Windows (Windows UIPI):** Standard-privilege `WH_KEYBOARD_LL` hooks cannot receive key events while an Administrator-elevated application is in focus unless Sunboard runs with matching elevation.
- **Dual-Output Clock Offset:** Hardware speakers and virtual cable drivers maintain independent audio clocks, so minor latency differences between **Main** and **Secondary** outputs can occur in **Both** mode.
- **No Bundled Virtual Driver:** Requires separate installation of a third-party virtual audio cable (e.g., VB-CABLE) for virtual microphone routing.
- **No Separate Clean-VM Verification Yet:** Single-file `win-x64` publish and startup tests were verified on the build host; testing on a separate clean Windows machine with no .NET runtime pre-installed has not been executed in this environment.
