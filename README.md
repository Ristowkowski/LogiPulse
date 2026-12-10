# LogiPulse V2

![LogiPulse V2](logipulse-v2-screenshot.png)

A lightweight, transparent **Windows 11 desktop battery widget** in a Gaming-Neon style for wireless **Logitech G peripherals** (mouse, keyboard, headset, gamepad, and more), powered by **Logitech G HUB** with automatic **USB HID++ 2.0** fallback. Built with **.NET 8** and **Avalonia UI 11**.

## What's New in V2

- **English Default + Live German (`DE`) Toggle**: Launches in English by default with instant live switching between **English** and **Deutsch** in Settings (widget, tray menu, settings, diagnostics, and status messages).
- **Vertical Liquid-Fill Battery (`LiquidBatteryControl`)**:
  - Vertical battery indicator with smooth interpolated liquid fill and preserved neon color coding: Green (`60–100%`), Yellow (`30–59%`), Orange (`> threshold to 29%`), Red (`≤ threshold`), Cyan (`Charging`), Gray (`Offline`).
  - Animated rising bubbles, sine-wave surface meniscus, and charging bolt **only while charging** — runs on a shared 20-FPS timer that stops completely when idle (`0%` idle animation CPU).
- **Larger, Clearer Device Icons & Side-by-Side Card Layout**:
  - Upgraded `46×46 px` icon badge with bold `34×34 px` vector silhouettes paired side-by-side with the vertical liquid battery.
- **English Voice Announcements (Critical & Full Charge)**:
  - Built-in English voice clips announce which device type reached **Critical Battery** (optionally preceded by the alert chime) and when a device reaches **100% Full Charge**.
  - Drop custom `.wav` or `.mp3` clips into an `Audio/` folder next to `LogiPulse.exe` (e.g. `critical_mouse.wav`, `full_mouse.wav`, `critical_keyboard.wav`, `full_keyboard.wav`) to override the built-in voice.
- **RAM & CPU Optimizations**:
  - Persistent G HUB WebSocket connection (`ws://localhost:9010`) with reusable receive buffers instead of reconnecting every poll.
  - Pre-cached brushes/shadows per severity, strict dirty-checking on UI updates, configurable polling interval (default `15s`), lazy diagnostic snapshots, workstation GC tuning, and native Windows 11 system fonts (removed bundled Inter font).

## Download & Run (Windows 11)

1. Download **`LogiPulse.exe`** from the [Latest Release](../../releases/latest).
2. Run `LogiPulse.exe` (no separate .NET runtime installation required).
3. Right-click the widget or system tray icon to open **Settings**, switch **English / Deutsch**, toggle **Demo Mode**, or configure alerts & autostart.

## Build & Test from Source

```powershell
dotnet test tests\LogiPulse.Tests\LogiPulse.Tests.csproj -c Release
dotnet publish src\LogiPulse\LogiPulse.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o dist\win-x64
```
