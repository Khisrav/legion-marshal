# Legion Marshal

A lightweight tray utility for Lenovo Legion laptops. It looks and behaves like
[G-Helper](https://github.com/seerge/g-helper); hardware control comes from the
[Lenovo Legion Toolkit](https://github.com/XKaguya/LenovoLegionToolkit) library.

> **Not affiliated with Lenovo.** Legion Marshal is an independent community project. It is not
> endorsed or supported by Lenovo. "Lenovo" and "Legion" are trademarks of Lenovo.

**Status: Phase 2 (Fans + Power) built, awaiting test on the laptop.** Phase 1 (modes, GPU, screen,
battery, Extra toggles) has had a first test round. Undervolting comes in Phase 3. See [PLAN.md](PLAN.md)
for the roadmap and [TESTING.md](TESTING.md) for test steps.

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
| Optional: switch performance mode with the power source (remembers one mode for AC, one for battery) | Phase 1 |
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
| NVIDIA clock offsets, Intel/AMD CPU undervolt | Phase 3 |
| Automations (AC/battery, games, resume) | Phase 4 |
| Keyboard backlight / RGB | Phase 5 |

## Requirements

- Windows 11 (Windows 10 2004+ should work), x64
- Administrator rights: the app asks for elevation at start. Lenovo's WMI methods, the autostart
  task and PawnIO all need it.
- [.NET 9 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/9.0) (or the SDK to build)
- [PawnIO](https://pawnio.eu) for sensors and undervolting (Phase 3). Never WinRing0.
- Quit Lenovo Legion Toolkit while using Legion Marshal: both drive the same firmware interface.

## Build and run

```powershell
git submodule update --init
dotnet build -c Release
.\src\LegionMarshal.App\bin\Release\net9.0-windows10.0.26100.0\win-x64\LegionMarshal.exe
```

Command-line options:

| Option | What it does |
|---|---|
| `--diag` | Writes the diagnostics report and exits (prints the path in a console) |
| `--autostart` | Used by the autostart task: starts hidden in the tray |
| `--trace` | Also enables the LLT library's verbose trace log (`%AppData%\LegionMarshal\llt\log`) |
| `--render-ui <file.png> [--render-all]` | Developer aid: draws the main window to a PNG without showing it. `--render-all` shows every section with a sample state (no hardware access) and also writes `<file>-extra.png` and `<file>-fans.png` for the Extra and Fans + Power windows |

## Files

Everything lives in `%AppData%\LegionMarshal`:

| Path | Contents |
|---|---|
| `config.json` | Settings (one JSON file, per-profile keys like `pl1_turbo`). Phase 1 keys: `auto_mode_switch`, `mode_ac`, `mode_battery`, `allow_all_modes_on_battery`, `screen_auto` (all off/absent by default). Phase 2 keys per mode: `fan_curve_<mode>`, `fan_apply_<mode>`, `power_apply_<mode>`, `pl1_<mode>` etc., `native_<mode>`; `probe_*` results, `guard_cpu` / `guard_gpu` (default 95 / 85), `virtual_profile` |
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
```

## Credits

- [G-Helper](https://github.com/seerge/g-helper) by seerge: UI, controls and behaviour this app copies
- [Lenovo Legion Toolkit](https://github.com/BartoszCichecki/LenovoLegionToolkit) by Bartosz Cichecki
- [Lenovo Legion Toolkit fork](https://github.com/XKaguya/LenovoLegionToolkit) by XKaguya: the hardware library
- Icons by [Icons8](https://icons8.com), via G-Helper

Details in [NOTICE](NOTICE).

## License

GPL-3.0-or-later, like both upstream projects. See [LICENSE](LICENSE).
