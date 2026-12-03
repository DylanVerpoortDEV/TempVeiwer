# TempViewer

A tiny, tray-only hardware monitor for Windows. No window, no dashboard: just one icon next to your clock that cycles through the numbers you care about.

![Tray icon cycling through CPU, GPU, SSD, SSD hotspot and RAM](docs/cycle.png)

<sub>Actual tray icons, rendered at 20 × 20 px and enlarged 8×.</sub>

- **CPU**, **GPU**, **two SSD sensors** of your choice and **RAM used**, one every 3 seconds
- Numbers change colour when they cross thresholds you set
- Hover for all five values in a tooltip; right-click for the menu
- Starts with Windows, elevated, without a UAC prompt
- Roughly 10–15 MB working set and **zero disk writes** while running

## Colour thresholds

![Threshold colours: white below warn, yellow at warn, red at hot, grey dashes when there is no reading](docs/thresholds.png)

Every value has its own `Warn` and `Hot` limit in `TempViewer.ini`. The colours are configurable too.

## Requirements

| | |
|---|---|
| OS | Windows 10 or 11, x64 |
| Runtime | .NET Framework 4.8 (built into Windows 10 1903+ and 11) |
| Rights | Administrator. The app asks via UAC; the autostart task runs it elevated without a prompt |
| Driver | [PawnIO](https://pawnio.eu) **2.0 or newer**, for CPU temperature only |

### Why PawnIO?

TempViewer uses [LibreHardwareMonitorLib](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor) 0.9.6. Since 0.9.5 the library reads CPU sensors through the signed **PawnIO** driver instead of the old WinRing0 driver, which Microsoft Defender now blocks as vulnerable (CVE-2020-14979). The NuGet package does **not** include the driver, so install it once from [pawnio.eu](https://pawnio.eu) or [namazso/PawnIO.Setup](https://github.com/namazso/PawnIO.Setup).

| Reading | Source | Needs PawnIO |
|---|---|:---:|
| CPU temperature | MSR / SMU via PawnIO | ✅ |
| GPU temperature | NVAPI / ADL / IGCL from your display driver | – |
| SSD temperatures | NVMe / SMART queries (admin) | – |
| RAM used | `GlobalMemoryStatusEx` | – |

Without PawnIO the app still runs. CPU shows `--`, and a one-time notification tells you what's missing.

## Getting started

1. Download or build `TempViewer.exe` and keep it in a **permanent folder**. Windows remembers tray-icon visibility and autostart by exe path.
2. Run it and accept the UAC prompt.
3. On first run it creates two files next to the exe:
   - **`sensors.txt`**: every storage temperature sensor it found, with identifiers and current values
   - **`TempViewer.ini`**: settings, pre-filled with the first two storage sensors
4. Pick your two SSD sensors from `sensors.txt`, put their identifiers in the ini, then use **Reload config** from the tray menu.
5. Windows 11 hides new tray icons. Drag the icon out of the `^` overflow onto the taskbar, or turn it on under *Settings → Personalization → Taskbar → Other system tray icons*.

### Choosing SSD sensors

NVMe drives usually expose several temperature sensors. The common layout is:

```text
drive                    | sensor                | identifier             | current
Example NVMe SSD 1TB     | Composite Temperature | /nvme/0/temperature/0  | 43 C   <- NAND / memory chips
Example NVMe SSD 1TB     | Temperature #1        | /nvme/0/temperature/1  | 58 C   <- often controller
Example NVMe SSD 1TB     | Temperature #2        | /nvme/0/temperature/2  | 51 C
Example NVMe SSD 1TB     | Warning Temperature   | /nvme/0/temperature/10 | 84 C   <- fixed limit, not a reading
```

What each `Temperature #n` means varies by drive. Compare the values under load and check the drive's spec sheet. Ignore the *Warning* and *Critical* entries, which are the drive's fixed limits.

## Configuration

`TempViewer.ini` lives next to the exe. Lines starting with `#` are comments; put them on their own line, not after a value. Missing keys fall back to defaults.

```ini
# Storage sensors (identifiers from sensors.txt)
ssd1=/nvme/0/temperature/0
ssd1Label=SSD
ssd2=/nvme/0/temperature/2
ssd2Label=HOT

# Optional: force a CPU / GPU sensor (empty = automatic)
cpu=
gpu=

# Thresholds: value >= Warn -> colorWarn, value >= Hot -> colorHot (°C, RAM in GB)
cpuWarn=70
cpuHot=85
gpuWarn=70
gpuHot=83
ssdWarn=55
ssdHot=70
# RAM defaults: 75 % / 90 % of installed RAM
ramWarn=24
ramHot=28.8

# Colours (#RRGGBB)
colorOk=#FFFFFF
colorWarn=#FFC800
colorHot=#FF3B30
colorLabel=#BEBEBE

# Icon style
# showLabel=false: number only, larger digits (the label stays in the tooltip)
# iconFont empty: Bahnschrift SemiBold Condensed
showLabel=true
iconFont=

# Timing (ms)
pollMs=2000
cycleMs=3000
```

To list sensors again (for example after adding a drive), delete `sensors.txt` and restart the app.

## Tray menu

| Item | What it does |
|---|---|
| **Start with Windows** | Creates or removes a Task Scheduler logon task (`TempViewer`) that runs with highest privileges, also on battery, with no time limit |
| **Reload config** | Re-reads `TempViewer.ini` without restarting |
| **Open config folder** | Opens the folder containing the exe, ini and `sensors.txt` |
| **Exit** | Removes the icon and closes the hardware handles |

## How it works

```mermaid
flowchart LR
    subgraph Every_2_s["every 2 s"]
        LHM["LibreHardwareMonitorLib<br/>(CPU · GPU · Storage only)"]
        MEM["GlobalMemoryStatusEx"]
    end
    LHM -->|"update only the hardware<br/>that owns the 4 chosen sensors"| VAL["5 cached values"]
    MEM --> VAL
    VAL --> TIP["Tooltip<br/>(all five)"]
    VAL --> CYC{{"every 3 s<br/>next slot"}}
    CYC --> R["IconRenderer<br/>reused 20 px bitmap"]
    R -->|"new HICON → tray,<br/>then DestroyIcon(old)"| TRAY(("Tray icon"))
```

### Designed to stay out of the way

- **Small footprint.** Only the CPU, GPU and storage groups are enabled, and each poll updates only the hardware that owns a displayed sensor. Workstation, non-concurrent GC; the start-up working set is trimmed once.
- **No GDI leaks.** One bitmap and graphics object are reused for the app's lifetime. The icon is redrawn only when the label, value or colour changes, and every `HICON` is destroyed once the tray holds its replacement.
- **SSD-friendly.** In normal running the app writes nothing to disk; measured: 0 write operations over 2 minutes. Files are written only on first run, when you toggle autostart, and to a size-capped `error.log` (each distinct error once per run, max 10, max 64 KB).
- **Crisp at any scale.** The icon is sized from the system DPI (16 px at 100 %, 20 px at 125 %, 24 px at 150 %). Text is drawn as paths so digits fill the available height, with a thin outline for light taskbars.

## Building

Requires the [.NET SDK](https://dotnet.microsoft.com/download) (8 or newer). The .NET Framework 4.8 reference assemblies are restored from NuGet automatically, so Visual Studio isn't needed.

```powershell
dotnet build src\TempViewer\TempViewer.csproj -c Release
```

The output is in `src\TempViewer\bin\Release\net48\`: `TempViewer.exe` plus its DLLs. Copy the whole folder.

**VS Code:** `Ctrl+Shift+B` builds. Debugging (`F5`) uses the `clr` debugger from the C# extension, and VS Code must be started **as administrator** because the app's manifest requires elevation.

**Regenerating the README images:**

```powershell
dotnet build src\TempViewer\TempViewer.csproj -c Release -o src\TempViewer\bin\docs
powershell -ExecutionPolicy Bypass -File tools\render-docs.ps1
```

## Project layout

```text
src/TempViewer/
├── Program.cs         single-instance entry point, capped error log
├── TrayContext.cs     NotifyIcon, menu, poll + cycle timers, tooltip
├── SensorReader.cs    LibreHardwareMonitor wrapper, sensor resolution, sensors.txt
├── IconRenderer.cs    label-over-value icon drawing, HICON lifetime
├── MemoryInfo.cs      GlobalMemoryStatusEx P/Invoke
├── Config.cs          TempViewer.ini parsing and defaults
├── Autostart.cs       Task Scheduler logon task (schtasks + XML)
└── app.manifest       requireAdministrator, PerMonitorV2 DPI
tools/render-docs.ps1  renders docs/*.png from the real IconRenderer
```

## Troubleshooting

| Symptom | Fix |
|---|---|
| CPU shows `--` | Install PawnIO 2.0+ and restart TempViewer |
| SSD shows `--` | The identifier in the ini doesn't match `sensors.txt`. Copy it exactly |
| A value looks impossibly high | That sensor may not be what its name suggests. Pick another identifier |
| Icon keeps disappearing into the overflow | Pin it (see Getting started) and don't move the exe |
| Doesn't start at logon | Toggle *Start with Windows* off and on, then check `schtasks /Query /TN TempViewer /V` |
| Something else | Look for `error.log` next to the exe |

## Credits

- [LibreHardwareMonitor](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor) (MPL-2.0) for the hardware access
- [PawnIO](https://pawnio.eu) by namazso for the kernel driver
