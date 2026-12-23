# Legion Marshal

A lightweight tray utility for Lenovo Legion laptops. It looks and behaves like
[G-Helper](https://github.com/seerge/g-helper); hardware control comes from the
[Lenovo Legion Toolkit](https://github.com/XKaguya/LenovoLegionToolkit) library.

> **Not affiliated with Lenovo.** Legion Marshal is an independent community project. It is not
> endorsed or supported by Lenovo. "Lenovo" and "Legion" are trademarks of Lenovo.

![Legion Marshal main window: performance modes, GPU modes, screen, keyboard and battery](website/img/legion-marshal-main-window.png)

**[Download the latest release](https://github.com/Khisrav/legion-marshal/releases/latest)** · [Changelog](CHANGELOG.md)

**Status: early version, tested on one laptop.** Undervolt, power / temperature limits and GPU offsets work on the test
device. Automations and keyboard lighting are new and less tested. See [PLAN.md](PLAN.md) for the roadmap and
[TESTING.md](TESTING.md) for test steps.

## Install

1. Download `LegionMarshal-<version>-setup.exe` from the [releases page](https://github.com/Khisrav/legion-marshal/releases/latest)
   and run it. .NET is included.
   Without an installer: unpack `-win-x64.zip` to a folder you keep. The `-win-x64-dotnet9.zip` is smaller but needs the
   [.NET 9 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/9.0).
2. Quit Lenovo Legion Toolkit if you use it, then start Legion Marshal and allow administrator rights.
3. Windows may warn about an unknown publisher, because the app isn't code-signed. You can compare the file with
   `SHA256SUMS.txt` on the releases page: `Get-FileHash <file>`.

To remove it, quit the app and uninstall it in Windows Settings → Apps. With the zip, untick **Run on Startup** first and
delete the folder. Your settings stay in `%AppData%\LegionMarshal` until you delete that folder.

Primary test device: Legion Pro 5 16IAX10 (Core Ultra 7 255HX, RTX 5070 Laptop). Other Legion,
LOQ and IdeaPad Gaming models work as far as the LLT library supports them; anything a model
doesn't support is hidden.

## Features

| Feature | Status |
|---|---|
| Tray icon, window docked above the tray, hides when it loses focus | Phase 0 |
| Dark/light theme following Windows | Phase 0 |
| Autostart at logon (Task Scheduler, elevated, no UAC prompt) | Phase 0 |
| Compatibility check: unsupported sections hidden | Phase 0 |
| Detect and disable Lenovo Vantage / Legion Space / Legion Zone / Lenovo Hotkeys; warn if LLT runs | Phase 0 |
| Diagnostics report (menu, footer button, `--diag`) | Phase 0 |
| Performance modes Silent / Balanced / Turbo / Custom (+ Extreme where the firmware has it), synced with Fn+Q | Phase 1 |
| Tray menu with performance and GPU modes (G-Helper style) | Phase 1 |
| GPU modes Eco / Standard / Optimized / Ultimate, restart prompt for Ultimate | Phase 1 |
| Screen: Auto (max on AC, 60 Hz on battery) / 60 Hz / max Hz, Overdrive | Phase 1 |
| Battery: Conservation / Normal / Rapid Charge slider, charge rate in W | Phase 1 |
| Header sensors: CPU/GPU temperature and fan RPM (EC only, never wakes the dGPU), polled only while the window is open | Phase 1 |
| Extra window: Fn Lock, Windows key, touchpad, Always-On USB, Instant Boot, Flip to Start, white backlight (whatever the model supports) | Phase 1 |
| Fans + Power window (G-Helper style): 10-step fan curve per mode, 0% allowed, Factory Defaults / Reset all | Phase 2 |
| Power limits per mode (PL1, PL2, cross-load, CPU/GPU temperature limit, GPU total power) with firmware ranges, read back after writing | Phase 2 |
| Custom curves on Silent/Balanced/Turbo/Extreme: on top of the firmware mode ("Use native mode") or as a virtual profile running as Custom | Phase 2 |
| Fan safety guard: full speed if CPU ≥ 95 °C, GPU ≥ 85 °C or chipset ≥ 80 °C under a curve slower than the firmware's | Phase 2 |
| Window stays open when another window gets focus (G-Helper auto-hide optional), Keep on top button | Phase 2 |
| Firmware probes (native override, fan level 0, per-fan tables), self-reverting | Phase 2 |
| Fans + Power window: CPU / GPU / Advanced tabs (G-Helper navigation); unsupported tabs hidden | Phase 3 |
| NVIDIA core / memory clock offset and core clock limit per mode (ranges from the driver, capped like G-Helper); never touches the dGPU in Eco | Phase 3 |
| Intel CPU undervolt per mode, core + cache 0 to -150 mV (PawnIO IntelMSR, OC mailbox 0x150), with a lock probe | Phase 3 |
| Undervolt safety: new values persistent only after 30 s without a crash, crash flag resets to stock on the next start, Reset to stock, re-apply + verify after resume / mode / AC change | Phase 3 |
| AMD Curve Optimizer | Not implemented (documented stub; hidden) |
| Automations (Extra window): performance mode, GPU mode and refresh rate per power source; a mode while a game runs | Phase 4 |
| Custom fans and limits re-applied at start, after sleep and after Fn+Q | Phase 4 |
| Shortcut to open the window from anywhere (Ctrl+Shift+F12, change it in Extra → Other; an Fn key works if the firmware reports it) | Phase 5 |
| Keyboard lighting (Spectrum and 4-zone RGB): effect, colour, speed, direction, brightness, profile; light off on battery or while asleep. 4-zone is untested | Phase 5 |

## Requirements

- Windows 11 (Windows 10 2004+ should work), x64
- Administrator rights: the app asks for elevation at start. Lenovo's WMI methods, the autostart
  task and PawnIO all need it.
- [.NET 9 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/9.0) for the `-dotnet9` zip, or the .NET 9 SDK to build
- For undervolting on the 16IAX10: **Legion Optimization** turned on in the BIOS. Without it the CPU refuses voltage offsets.
- [PawnIO](https://pawnio.eu) for Intel undervolting (Phase 3). The signed IntelMSR module is bundled (from
  PawnIO.Modules, the copy G-Helper ships); the driver itself must be installed. Never WinRing0.
- Quit Lenovo Legion Toolkit while using Legion Marshal: both drive the same firmware interface.

## Build and run

```powershell
git submodule update --init
powershell -ExecutionPolicy Bypass -File tools\apply-patches.ps1
dotnet build -c Release
.\src\LegionMarshal.App\bin\Release\net9.0-windows10.0.26100.0\win-x64\LegionMarshal.exe
```

The second step applies our small change to the Lenovo Legion Toolkit library ([PATCHES.md](PATCHES.md)). Without it the
build fails with `'Folders' does not contain a definition for 'AppDataOverride'`.

### Making a release

1. Set `<Version>` in `Directory.Build.props` and date the section in `CHANGELOG.md`.
2. Push a matching tag, e.g. `v0.2.0`. GitHub Actions tests, builds the installer and zips and creates a **draft** release.
3. Check the draft and publish it.

`tools\publish.ps1` builds the same files locally into `publish\`. The installer needs [Inno Setup 6](https://jrsoftware.org/isinfo.php).

Command-line options:

| Option | What it does |
|---|---|
| `--diag` | Writes the diagnostics report and exits (prints the path in a console) |
| `--autostart` | Used by the autostart task: starts hidden in the tray |
| `--trace` | Also enables the LLT library's verbose trace log (`%AppData%\LegionMarshal\llt\log`) |
| `--render-ui <file.png> [--render-all]` | Developer aid: draws the main window to a PNG without showing it. `--render-all` shows every section with a sample state (no hardware access) and also writes `<file>-extra.png`, `<file>-fans.png`, `<file>-fans-gpu.png` and `<file>-fans-uv.png` for the Extra window and the three tabs of Fans + Power |

## Files

Everything lives in `%AppData%\LegionMarshal` (or the folder in the `LEGIONMARSHAL_DATA` environment variable, for development):

| Path | Contents |
|---|---|
| `config.json` | Settings (one JSON file, per-profile keys like `pl1_turbo`). Phase 1 keys: `auto_mode_switch`, `mode_ac`, `mode_battery`, `allow_all_modes_on_battery`, `screen_auto` (all off/absent by default). Phase 2 keys per mode: `fan_curve_<mode>`, `fan_apply_<mode>`, `power_apply_<mode>`, `pl1_<mode>` etc., `native_<mode>`; `probe_*` results, `guard_cpu` / `guard_gpu` (default 95 / 85), `virtual_profile`. Phase 3 keys per mode: `gpu_core_<mode>`, `gpu_memory_<mode>`, `gpu_clock_limit_<mode>`, `gpu_apply_<mode>`, `uv_core_<mode>`, `uv_cache_<mode>`, `uv_apply_<mode>`, `uv_ok_<mode>` (last value that ran 30 s without a crash); `probe_uv_lock`, `probe_nv_range`; optional caps `min_gpu_core` / `max_gpu_core` (default -500 / 500), `min_gpu_memory` / `max_gpu_memory` (-1000 / 1000), `min_gpu_clock` (400). Phase 4 keys, each with `_ac` and `_battery`: `auto_mode` (`none`, `last` or a mode), `auto_gpu` (`none`, `eco`, `standard`, `optimized`), `auto_screen` (`none`, `max`, `low` or Hz; used while `screen_auto` is 1), `game_mode`; `fnq_apply` (default 1). Phase 5 keys: `kb_off_battery`, `kb_off_sleep` (default 0), `kb_color` (last colour), `kb_lit_profile`, `kb_saved_brightness` (only while the light is held off). Shortcut: `open_hotkey` (e.g. `Ctrl+Alt+L`), `open_key` (Fn key code) |
| `undervolt-trial.txt` | Crash flag: exists only during the 30 s after a new undervolt is written. Found at start = the last run crashed: stock voltages, Apply unticked |
| `log.txt` | Log, G-Helper style. Every hardware write logs the value written and read back |
| `diag\diag_*.txt` | Diagnostics reports |
| `llt\` | The LLT library's own settings and trace logs (kept apart from an installed LLT) |

No telemetry and no network calls.

## Project layout

```
src/LegionMarshal.App    WinForms UI (G-Helper port). Talks only to Core.
src/LegionMarshal.Core   Services and adapters over the LLT library
external/LenovoLegionToolkit   LLT fork as a git submodule (local patches: PATCHES.md)
tests/LegionMarshal.Core.Tests  Unit tests (no hardware)
patches, tools, installer  Library patches, build and release scripts
website                  Source of legion-marshal.github.io
```

## Credits

- [G-Helper](https://github.com/seerge/g-helper) by seerge: UI, controls and behaviour this app copies
- [Lenovo Legion Toolkit](https://github.com/BartoszCichecki/LenovoLegionToolkit) by Bartosz Cichecki
- [Lenovo Legion Toolkit fork](https://github.com/XKaguya/LenovoLegionToolkit) by XKaguya: the hardware library
- Icons by [Icons8](https://icons8.com), via G-Helper

Details in [NOTICE](NOTICE).

## License

GPL-3.0-or-later, like both upstream projects. See [LICENSE](LICENSE).
