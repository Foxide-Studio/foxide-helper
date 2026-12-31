# Foxide Helper

*[Русская версия](README.ru.md)*

A portable utility for Windows 10/11: disks (health, speed, wipe, partitioning), memory (modules, testing) and CPU / GPU stress tests.
It can fully wipe a disk, removing **all** partitions including EFI, MSR, OEM and recovery partitions that Disk Management refuses to delete.

> **AI-assisted development.** Foxide Helper is developed by Foxide Studio with the help of AI coding tools (Claude by Anthropic);
> the design, testing and every release are done and reviewed by people.

[![Support on Patreon](https://img.shields.io/badge/Patreon-support-f96854?logo=patreon)](https://www.patreon.com/cw/FoxideStudio)

## Screenshots
The hardware in the pictures is invented.

| | |
|---|---|
| **Home**<br>![Home](docs/screenshots/01-home.png) | **Disk health**<br>![Disk health](docs/screenshots/02-disk-health.png) |
| **Speed test**<br>![Speed test](docs/screenshots/03-disk-speed.png) | **Full wipe**<br>![Full wipe](docs/screenshots/04-disk-wipe.png) |
| **CPU stress test**<br>![CPU stress test](docs/screenshots/05-cpu-stress.png) | **GPU stress test**<br>![GPU stress test](docs/screenshots/06-gpu-stress.png) |
| **Fan curves**<br>![Fan curves](docs/screenshots/07-fan-curves.png) | **Lighting**<br>![Lighting](docs/screenshots/08-lighting.png) |

## Getting started
Download `FoxideHelper.exe` from [Releases](https://github.com/Foxide-Studio/foxide-helper/releases) and run it — no installation needed
(it uses the .NET Framework 4.x built into Windows). The program asks for administrator rights: without them Windows does not expose SMART
data and does not allow repartitioning. Settings and pending reports are kept in `Documents\Foxide Helper` (or `%AppData%\Foxide Helper` if Documents is not writable) —
nothing is written next to the exe. Files of older versions are moved there automatically.

The interface is available in **English**, **Russian** and **Serbian** (Latin script) — Settings → Appearance → Language.

## Getting around
- **Sidebar** — sections by task: Home, Disks (every disk has its own page), Computer, Devices, Program. It collapses to icons and can be resized with the mouse.
- **Search** (`Ctrl+F`) finds sections, disks by model or letter, disk pages and single settings, and opens them right at the row you need.
- **Back / Forward** — the arrows at the top of the page, `Alt+←` / `Alt+→` or the side buttons of the mouse.
- `F5` — refresh, `Ctrl+1…4` — disk tabs, `Ctrl+,` — settings, `Ctrl+B` — collapse the sidebar.
- **Right-click** a disk: health, speed test, open a volume, copy the model or serial number, eject safely.
- Settings apply at once. Anything that deletes data first shows exactly what will be lost and asks for confirmation.
- Light, dark or system theme and an accent colour — the one from Windows or your own.

## Features
### Home
The start page shows every module as a widget with its current state — disks (health, hottest disk), memory load, CPU and GPU
temperature, battery, cooling, background mode, updates and statistics. Click a widget to open the module.
**My sensors:** pin any sensor from the component pages (a core temperature, a fan speed, GPU power…) as a live tile on Home.

Every component page (CPU, GPU, memory, cooling, battery) ends with a foldable **All sensors** table: each value with its minimum
and maximum since the program started.

### Disks
- **All disks** in one list with a filter by type: SSD (incl. NVMe), HDD, USB drives and memory cards, other / virtual. Every disk is also in the sidebar.
- **Overview:** model, serial number, firmware, interface, partition style, sectors, partition map and used space.
- **Health:** Windows health status, SMART failure prediction, all SMART / NVMe attributes with explanations, live temperature chart,
  SSD wear, power-on hours, read/write errors, latency.
- **Speed:** sequential read/write (1 MB) and random 4K, bypassing the cache. The temporary file is deleted after the test.
- **Wipe:** `diskpart clean` (or `clean all`, writing zeros) → GPT/MBR → a single NTFS / exFAT / FAT32 partition (FAT32 also on disks over 32 GB).
  The system disk is locked. You must type the disk number to start, and the program re-checks that it is still the same disk.
- Safe removal of USB drives, changing drive letters.
- **Problem disks** are flagged in the list and fixed right on the Overview, without Disk Management: offline, read-only,
  not initialized (GPT / MBR, then a volume at once), unallocated space (create a volume or extend the neighbouring one),
  a volume without a letter, a partition without a file system (RAW), a BitLocker-locked volume. Every action asks first;
  the system disk is never initialized or formatted.

### Computer
- **Memory:** usage, modules (manufacturer, size, speed, slots), a quick in-Windows test (MemTest-style patterns over the memory available
  to the process) and scheduling the full Windows Memory Diagnostic on reboot.
- **Processor:** CPU stress test on all cores with load, clock, temperature, GFLOPS and computation-error checks.
- **Graphics card:** every adapter is detected — model, video memory, driver version and date, display mode, PCIe link,
  power limit, max clocks and VBIOS (NVIDIA); OpenGL stress test with load, temperature, clock and power.
- **Cooling:** CPU, GPU and memory temperatures and fans that Windows and the graphics drivers expose; NVIDIA GPU fan speed
  control where the driver allows it (fans return to automatic on exit). No drivers are installed — motherboard and case fans
  and memory temperature usually need the motherboard vendor's software.

### Devices
- **Gamepad:** Xbox / XInput controllers as a layout — buttons, D-pad, triggers with travel, sticks with their path and range,
  stick drift at rest, rumble test of each motor, wireless battery level; other controllers with their axes and buttons.
- **Keyboard:** a full-size layout — held keys light up, tested ones turn green, chatter is marked; how many keys go through at once,
  key and scan codes. Keys are read only while the program's window is active and are never blocked.
- **Mouse:** all five buttons with counters, the wheel in four directions, false double clicks (a worn switch), double-click interval
  and polling rate in Hz.
- **Lighting:** a colour, brightness and effects (breathing, colour cycle, rainbow, colour by temperature) for each device or for all at once.
  Keyboards, mice and other devices with Windows Dynamic Lighting (HID LampArray) and NVIDIA cards that open their lighting to the driver work
  directly; motherboards, memory and other graphics cards work through a running [OpenRGB](https://openrgb.org/) with its SDK server on
  (this computer only). Devices you have not chosen an effect for are never touched.
- **Battery** (laptops): health and wear (full charge vs. design capacity), charge cycles, power draw, voltage, temperature,
  and a discharge test under CPU / CPU+GPU load that measures average and peak power, runtime and real capacity.

### Background and notifications
- Start with Windows (a Task Scheduler task, no UAC prompt), tray icon. Its menu shows disk, CPU, GPU and memory temperatures
  and battery charge / health (each can be turned off in Background & alerts).
- Disk overheating notifications with separate thresholds for SSD and HDD.
- The disk list refreshes when USB devices are plugged in; high-DPI support.

## Extended sensors (optional PawnIO driver)
Windows does not let ordinary programs read CPU registers, the motherboard monitoring chip or the memory bus. For accurate CPU
core temperatures and power, motherboard fan speeds, fan control and temperatures, and memory module temperature, Foxide Helper
uses **[PawnIO](https://pawnio.eu)** — an open-source, digitally signed driver also used by LibreHardwareMonitor and FanControl.

- Nothing is installed automatically. The Cooling page (and Settings → Extended sensors) offers **Install the PawnIO driver**: the official installer is downloaded
  from [GitHub](https://github.com/namazso/PawnIO.Setup/releases), its SHA-256 and Authenticode signature are checked, then it runs.
  It can be removed with **Remove the PawnIO driver** in Settings (or in Windows Settings → Apps); the program can also just stop using it.
- The program talks to the driver only through its DeviceIoControl interface and loads the official signed modules
  ([PawnIO.Modules](https://github.com/namazso/PawnIO.Modules), LGPL-2.1, shipped unmodified in [`third_party/pawnio-modules`](third_party/pawnio-modules)).
  A module can only do what its signed code allows.
- **CPU:** Intel package / per-core temperature (TjMax) and RAPL power; AMD Zen (Ryzen) Tctl/Tdie, CCD temperatures, package and core power, core clocks.
- **Motherboard:** Nuvoton NCT677x/679x and ITE IT86xx/IT87xx chips — fan speeds, PWM, board temperatures, a few voltages;
  manual fan speed with the original mode restored when you choose "automatic" or exit. Dell laptops via Dell SMM (read-only).
- **Memory:** DDR4 temperature sensors (TSE2004) and DDR5 SPD hub (SPD5118) over SMBus, read-only. Many consumer modules have no sensor.
- Bus access is serialized with the standard global mutexes used by HWiNFO / LibreHardwareMonitor, so they can run side by side.
- Parts of the register maps were studied from [LibreHardwareMonitor](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor);
  files with ported tables (`src/Pawn/SuperIo*.cs`, `src/Pawn/PawnCpu.cs`) carry an MPL-2.0 header.

### Sensors over the network (service mode)
`FoxideHelper.exe --sensors [port]` (as administrator, no window; default port 8085) serves readings over HTTP in the
LibreHardwareMonitor format: `/data.json`, sensor read and fan speed via `/Sensor`, status at `/ping`. There is no password — use the
firewall to keep the port closed to other addresses. To stop it, send `POST /shutdown` from the same PC; fans go back to board control.
Safety: if the CPU reaches 95 °C, fans with a manual speed are set to 100 % until it cools below 80 °C (`fan_guard` in `/ping`);
`stale` lists sensor groups that stopped answering.

## Updates
The program checks [GitHub Releases](https://github.com/Foxide-Studio/foxide-helper/releases) at start and shows a bar with an
**Update** button; the cross hides the bar until the next start, the “…” menu lets you skip this version or stop checking. The Updates section has a manual check,
the switch for the check at start and the version history with full release notes.
A release is offered when its tag `vX.Y.Z` is newer than the running version and it has a `FoxideHelper.exe` asset. Before installing,
the download is checked against the asset size and its SHA-256 (the `digest` GitHub reports for the asset, or a `FoxideHelper.exe.sha256` asset).
The running exe is renamed to `.old`, the new one takes its place and starts; leftovers are removed on the next start.

## Privacy: anonymous statistics and crash reports
Unless turned off in About → Statistics and crash reports, once a day the program sends to Foxide Studio
(`hub.foxidestudio.com/api/foxidehelper/`): a random id created on first start (not tied to the hardware), program and Windows version,
interface language and Windows locale, number of launches, which sections, tabs and features were used (e.g. "speed test", "CPU stress test"), which options are
switched on (theme, temperature alerts, autostart, tray items…) and a general hardware summary (how many SSD / HDD / USB disks,
GPU vendor, amount of RAM, whether there is a battery). After a crash it sends the error type,
message and stack trace, with the user profile path, user name and PC name masked.
**No PC name, user name, device models, serial numbers or disk contents are sent, and the server does not store IP addresses.**
The code is in [`src/Telemetry.cs`](src/Telemetry.cs).

## Building
```powershell
.\build.ps1
```
Only `csc.exe` from `C:\Windows\Microsoft.NET\Framework64\v4.0.30319` is needed. `-Test` additionally builds `obj\FoxideDisk.test.exe`
without the administrator prompt for diagnostics (`--dump file.txt`, `--shot file.png <section> <tab> <theme> [disk]`; add `--demo` for invented hardware, `--w= --h= --scale= --lang=` for window size, scale and language).
`FH_DATA_DIR` sets a separate data folder, so a check does not touch the settings of the installed program.

### Translations
Source strings are Russian and are wrapped in `L.T("…")` / `L.F("… {0}", x)`; English pairs live in `src/lang/En.*.cs`, Serbian ones in `src/lang/Sr.*.cs` (written in Cyrillic, shown in Latin script).
`python tools/check_lang.py` lists strings without a translation and Russian literals that are not wrapped.

## Releasing a new version
1. Bump the version in `src/Program.cs` (`AssemblyVersion` and `AssemblyFileVersion`, `X.Y.Z.0`).
2. `.\build.ps1 -Out dist` — builds `dist\FoxideHelper.exe` and `dist\FoxideHelper.exe.sha256`.
3. Update the screenshots if the interface has changed: `.\build.ps1 -Out dist -Test`, then `.\tools\screenshots.ps1`.
4. Create a GitHub release with the tag `vX.Y.Z`, describe the changes (the text is shown in the update dialog) and attach both files.

## Contributing
Issues and pull requests are welcome — see [CONTRIBUTING.md](CONTRIBUTING.md). Security issues: [SECURITY.md](SECURITY.md).

## Support
Foxide Helper is free. If it helped you, please support the development on [Patreon](https://www.patreon.com/cw/FoxideStudio).

## License
[MIT](LICENSE) © 2026 Foxide Studio. The software is provided "as is", without warranty of any kind — the disk wipe deletes data
irreversibly, double-check the selected disk.
