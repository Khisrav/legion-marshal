# Changelog

## 0.2.0 (2026-12-23)

### Added
- CPU undervolt for Intel, per mode, with crash recovery (needs PawnIO; some models also need a BIOS setting).
- NVIDIA core and memory offsets and a core clock limit, per mode.
- Power and temperature limits, per mode, within the ranges the firmware reports.
- Fan curves with a real 0 RPM step and a safety guard that takes over when the laptop gets hot.
- Automations: performance mode, GPU mode and refresh rate per power source, and a mode for games.
- Keyboard lighting: effect, colour, speed, direction and brightness, off on battery or during sleep.
- A shortcut that opens the window from anywhere (Ctrl+Shift+F12 by default).
- Probe "What starts the fans at idle: CPU or chipset?", for quieter curves.
- A Windows installer and ready-to-run zips with checksums, and a website.

### Changed
- Fan curves follow the CPU and GPU only. The chipset sensor no longer moves them between the idle steps.
- The log says whose curve is active when the fans start or stop.

### Fixed
- "Keep on top" was partly hidden behind the version label.
- A fresh clone can be built: the change to the Lenovo Legion Toolkit library is now a patch in this repository.

### Known limits
- Tested on one laptop, the Legion Pro 5 16IAX10. Automations and keyboard lighting have had the least testing.
- With "Use native mode" on, that laptop's firmware ignores the fan curve. Leave it off to use a curve.
- Display overdrive may read back Off after it was turned on.
- AMD CPU tuning isn't available, and 4-zone keyboards are untested.

## 0.1.0 (2026-12-22)

First tagged version, source code only.
