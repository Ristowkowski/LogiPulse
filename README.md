# LogiPulse

A lightweight, transparent **Windows 11 desktop widget** in a Gaming-Neon style that displays real-time battery levels for wireless **Logitech G peripherals** (mouse, keyboard, headset, gamepad, and more).

Made with AI

<img width="196" height="376" alt="grafik" src="https://github.com/user-attachments/assets/56691639-1071-433e-b941-22ee5986d8b5" />

## How It Works
- **Hybrid Device Discovery:** Queries **Logitech G HUB** (`ws://localhost:9010`) for exact model names, device types, and battery percentages. Automatically falls back to direct **USB HID++ 2.0** (`HidSharp`) if G HUB is unavailable, while deduplicating devices across both sources.
- **Dynamic Visuals & Animations:**
  - Color-coded neon bars: Green (`60–100%`), Yellow (`30–59%`), Orange (`> threshold to 29%`), Red (`≤ threshold`, default `10%`).
  - Animated charging lightning + shimmer wave when plugged in, and a pulsing red glow when critical.
- **Desktop Widget Controls:**
  - Drag freely across monitors (position persisted in `%APPDATA%\LogiPulse\config.json`).
  - Right-click menu & system tray icon for **Horizontal/Vertical layout**, **position lock**, **desktop-pinning** (behind normal windows / Always-on-Top), **Windows autostart**, **Test/Demo mode**, and **Diagnostics log**.
- **Configurable Audio Alerts:** Built-in synth alert `.wav` or custom `.wav`/`.mp3` file when a device drops below the configurable threshold (`5–50%`).

## Repository Layout
- `V1/` – Complete .NET 8 / Avalonia UI 11 source code (`src/LogiPulse`), xUnit tests (`tests/LogiPulse.Tests`), and build configuration.

## Build & Run (Windows 11)
```bash
cd V1
dotnet test
dotnet publish src/LogiPulse/LogiPulse.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o dist/win-x64
```
