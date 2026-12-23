# Legion Marshal — Plan

A G-Helper-style tray utility for Lenovo Legion laptops. The UI is ported from
[seerge/G-Helper](https://github.com/seerge/g-helper); hardware control comes from
`LenovoLegionToolkit.Lib` ([XKaguya fork](https://github.com/XKaguya/LenovoLegionToolkit)).
Primary target: **Legion Pro 5 16IAX10** (MTM 83F3, Core Ultra 7 255HX, RTX 5070 Laptop).

Plan approved 2026-12-11. Estimates are Claude build time; "Test rounds" are your runs on the laptop.
Tick **Done** only after the item has been verified on the 16IAX10 (or verified hidden on unsupported hardware).

---

## 1. Firmware findings (read-only probes on the 16IAX10, 2026-12-11)

| # | Finding | Consequence |
|---|---|---|
| F1 | LLT 2.38 is installed; LLT's `Folders.AppData` is hardcoded to `%LocalAppData%\LenovoLegionToolkit` | PATCH-001 redirects the library's data folder. Quit LLT while testing. |
| F2 | `LENOVO_FAN_TABLE_DATA` is identical for modes 1/2/3/224/255 | No per-mode default curve in the firmware. Reset = identity table `[1..10]` (decision D3). |
| F3 | One `FanTable` (`FSID = 0`) drives both fans | CPU and GPU charts are linked unless the FSID probe proves otherwise. |
| F4 | Threshold temps have duplicates (CPU sensor 4: 65×5, 68, 71, 75, 80, 90; sensor 1: 37, 41, 44, 47; GPU sensor 5: 53×6, 56, 59, 65, 77). RPM 1700–5100, no 0 RPM row | X axis = step 1–10 labelled with thresholds (decision D5). |
| F5 | Adjustable: PL2 60–195, PL1 50–135, cross-load 30–90, CPU temp 85–105, GPU temp 75–87, GPU TPP offset 10–105. Fixed (step 0): cTGP, Dynamic Boost, GPU→CPU boost, PL1 tau. No peak PL | Fixed limits are hidden. |
| F6 | Firmware Extreme mode (224) exists | Turbo = Performance; Extreme optional (decision D1). |
| F7 | Signed PawnIO.Modules 0.2.9 `IntelMSR` allows writes to 0x150; 0x194 is not readable | Intel undervolt possible through PawnIO; lock detection via mailbox status + read-back. |
| F8 | LLT `GPUOverclockController` clamps core offset to 0…+500 MHz | Own NVAPI adapter in Core (same `NvAPIWrapper.Net-Modified` package). |
| F9 | G-Helper targets `net10.0-windows` | Copied code downgraded to net9. |
| F10 | Keyboard ITE `048D:C195` (Spectrum family); 16IAX10 flagged `HasSpectrumProfileSwitchingBug` | Phase 5 targets Spectrum. |

## 2. Decisions (defaults taken from the plan's recommendations)

| # | Question | Decision |
|---|---|---|
| D1 | Turbo = Performance or Extreme? | Turbo = Performance. Extreme shown as an optional fifth button if `SupportsExtremeMode`. |
| D2 | Native override (A) vs virtual profiles (B) | Probe A first (higher-curve-only probe); fall back to B. |
| D3 | Meaning of "firmware default" curve | Identity table `[1..10]`; optional "learn native curve" probe later. |
| D4 | Per-fan curves | Linked charts until the FSID probe proves per-fan tables work. |
| D5 | Fan chart X axis | Step 1–10, labels = firmware threshold temps per fan; drag on Y only. |
| D6 | Coexistence with LLT | Keep LLT installed, quit it (and its autostart) while testing; Legion Marshal warns if it is running. No preset import for now. |
| D7 | Toolchain | .NET 9 SDK installed via winget; Claude builds and runs read-only `--diag` locally. All hardware writes are user-clicked. |

## 3. Architecture

```
LegionMarshal.App (WinForms, G-Helper UI)  →  LegionMarshal.Core (services, adapters)  →  LenovoLegionToolkit.Lib (submodule)
```

- The UI never calls WMI or LLT directly.
- Library changes go into Core adapters first; unavoidable submodule patches are listed in `PATCHES.md`.
- Settings: `%AppData%\LegionMarshal\config.json`. Log: `%AppData%\LegionMarshal\log.txt`. LLT library data: `%AppData%\LegionMarshal\llt\`.
- Every risky write logs value written + value read back.
- First launch writes nothing to hardware.

## 4. Feature checklist

### Phase 0 — Foundation (est. 4–6 h, 1–2 test rounds)

Status: **built 2026-12-11, awaiting your test round** (TESTING.md, Phase 0). Release build: 0 warnings
from our projects (2 come from upstream LLT). Unit tests: 8/8 pass. Claude verified non-elevated only: boot,
`--diag`, tray mode start-up, offscreen render of the window.

| Done | Feature | Est. | Notes |
|:---:|---|---:|---|
| [ ] | Solution scaffold, LLT submodule, Autofac boot, `requireAdministrator` manifest, single instance, crash-safe logging | 1.5 h | Built. PATCH-001 for the LLT data folder. Test: T0.1, T0.4, T0.9 |
| [ ] | Tray icon + G-Helper-style main window shell (empty sections), theme follows Windows | 1.5 h | Built (controls greyed until Phase 1). Test: T0.2, T0.3, T0.5 |
| [ ] | Autostart via Task Scheduler (elevated, at logon) | 0.5 h | Built. Test: T0.7 |
| [ ] | Compatibility check on startup; unsupported features hidden | 0.5 h | Built. Test: T0.2 |
| [ ] | Detect Vantage / Legion Space / Legion Zone / Fn keys / LLT; offer to disable via `SoftwareDisabler` | 0.5 h | Built (with re-enable). Test: T0.6 |
| [ ] | Diagnostics dump (menu item + `--diag`) | 1 h | Built. Test: T0.8 |
| [ ] | README, TESTING (Phase 0), NOTICE, PATCHES, LICENSE | 0.5 h | Written |

**Learned while building Phase 0** (affects later phases):

- LLT's `IoCModule` auto-starts listeners that act on events. `PowerModeListener` re-applies LLT's own
  God Mode preset whenever the mode becomes Custom; `PowerStateListener` re-applies the power mode after
  resume. Phases 1–2 must keep LLT's (redirected) `GodModeSettings` in sync, or override right after it.
- Lenovo WMI *methods* (fan speeds, temps, God Mode version, Get/SetFeatureValue) return "Access denied"
  without admin; WMI *data classes* (fan tables, capability data) are readable without it.
- Idle footprint (tray mode, window hidden): about 25 MB private, 80 MB working set. G-Helper's "few MB" is
  not reachable with .NET plus the LLT library. Next lever if needed: a trimmed IoC module that starts
  only the listeners we use.

### Phase 1 — Main window (est. 6–8 h, 2–3 test rounds)

Status: **built 2026-12-11; first test round 2026-12-11 17:12** (your verdict: "a lot of stuff is working").
The log of that round shows read-back **match** for: Silent / Balanced / Turbo / Custom, battery Conservation /
Normal / Rapid, GPU Eco (dGPU disconnected) / Optimized / Standard, 165 Hz + Auto on/off, Fn Lock, touchpad lock.
**Overdrive: wrote On, read Off (MISMATCH)**: Phase 2 build re-reads after 1.5 s to tell "slow" from "refused".
Not yet seen in a log: Fn+Q sync, auto-switch on AC/battery, Ultimate, 60 Hz, Extreme, Always-On USB, Instant Boot.
Elevated capability check: God Mode v4; supported PowerMode, Custom, Extreme, GpuMode, RefreshRate, OverDrive,
BatteryMode, FnLock, WinKeyLock, TouchpadLock, AlwaysOnUsb, InstantBoot, FlipToStart, Spectrum, Sensors.
Release build: 0 warnings from our projects (2 upstream LLT).

Code: Core services in `src/LegionMarshal.Core/Services/` (`PowerSourceService`, `PowerModeService`,
`GpuModeService`, `ScreenService`, `BatteryService`, `SensorService`, `TogglesService`; pure logic in
`ModeMapping`, `AutoSwitchPolicy`; our types in `Models.cs`), UI in `MainForm.cs`, `ExtraForm.cs`, `TrayContext.cs`.

| Done | Feature | Est. | Notes |
|:---:|---|---:|---|
| [x] | Performance modes Silent / Balanced / Turbo / Custom, synced with Fn+Q both ways | 1.5 h | Verified 2026-12-11 (all modes read back; Fn+Q followed in the log). Built. `PowerModeService` over `PowerModeFeature`; sync via `PowerModeListener` + `ThermalModeListener`. Extreme button only if `SupportsExtremeMode` (D1). Tray menu lists modes. Turbo/Extreme/Custom on battery: prompt, config `allow_all_modes_on_battery`. (Phase 2: the button is "Fans + Power" again; Custom is picked in that window.) Test: T1.2–T1.6 |
| [ ] | Auto-switch profile on AC / battery | 0.5 h | Built, off by default (Extra → Other). G-Helper behaviour: remembers the last mode picked on each source (`mode_ac`, `mode_battery`); firmware changes within 10 s of a source change aren't remembered. Test: T1.7 |
| [ ] | GPU modes Eco / Standard / Optimized / Ultimate + restart prompt | 1.5 h | Built. `GpuModeService` over `HybridModeFeature` (OnIGPUOnly / On / OnAuto / Off); buttons not in `GetAllStatesAsync()` hidden; Yes/No/Cancel restart prompt for Ultimate; `IGPUModeChangeException` = "dGPU in use" message. Tray menu lists GPU modes. Test: T1.8 |
| [ ] | Screen: Auto / 60 Hz / max, Overdrive, auto refresh on AC/battery | 1 h | Built. `ScreenService`; Auto (config `screen_auto`, off by default) = max on AC, 60 Hz on battery; a manual rate turns Auto off. Panel offers 60/75/100/120/165 Hz. Test: T1.9 |
| [x] | Battery: Conservation / Normal / Rapid + charge rate in W | 0.5 h | Verified 2026-12-11 (all three modes read back). Built. 400 ms debounce on the slider. W in the battery title row, charge % in `labelCharge` (G-Helper layout). Test: T1.10 |
| [ ] | Header sensor line (CPU/GPU temp, fan RPM, battery W) | 1 h | Built. `SensorService` reads EC values via WMI (`GetFeatureValue` Cpu/GpuCurrentTemperature/FanSpeed), never NVAPI, so Eco stays Eco. 2 s timer runs only while the window is visible. Test: T1.8, T1.11 |
| [ ] | Extra toggles: Fn Lock, Win key, touchpad lock, Always-On USB, Instant Boot / Flip-to-Start, white backlight | 1.5 h | Built. `ExtraForm` (G-Helper Extra look: header strips + rows), unsupported rows hidden; white backlight only without RGB. FN-Lock button in the main window. Test: T1.12 |
| [ ] | Quit, About, Open log, Diagnostics | 0.5 h | Built (Phase 0); diagnostics gained "Main window state". Test: T1.13 |

**Learned while building Phase 1** (affects later phases):

- Without admin, `MachineInformation` can't read the God Mode / Extreme / G-Sync / iGPU-mode flags, so Custom,
  Extreme and the GPU buttons only show elevated (the app always runs elevated; only `--diag`/`--render-ui` by
  Claude are not). Refresh rate and battery mode read fine without admin.
- Selecting Custom makes LLT's `PowerModeListener` apply LLT's God Mode preset. With no saved preset LLT builds one
  from the values the firmware currently reports, so nothing jumps. Those writes happen inside LLT and are not in
  our `HW WRITE` log; Phase 2 owns the Custom values and must write them itself (or update LLT's store first).
- LLT's `SensorsController.GetDataAsync` starts LLT's `GPUController` polling loop and NVAPI queries (keeps the dGPU
  awake). We read the EC directly instead; Phase 2's fan window should do the same.
- LLT blocks Performance / Extreme / God Mode on battery (`AllowAllPowerModesOnBattery`); the firmware does not.
- While Legion Marshal runs, `dotnet build` can't overwrite its files: quit it before rebuilding.

### Phase 2 — Fans + Power window (est. 8–12 h, 3–4 test rounds)

| Done | Feature | Est. | Notes |
|:---:|---|---:|---|
Status: **built 2026-12-11, awaiting your test round** (TESTING.md, Phase 2). Unit tests: 100/100 pass (37 new:
curve validation/dragging/bytes vs LLT's `FanTable`, power-limit parsing from the 16IAX10's capability data, apply
plans, safety guard, probe verdicts). Claude verified non-elevated only: build, tests, `--diag` (new "Fans + Power"
section with real ranges and fan steps), offscreen render of the Fans window. No hardware write was made by Claude.

Code: `src/LegionMarshal.Core/Fans/` (`FanCurve`, `PowerLimits`, `FanProfiles` + `ApplyPlan`, `SafetyGuardPolicy`,
`FanControlService`, `FanProbeService`, `SampleData`), `PowerModeService` (plans on every switch, virtual profiles,
sleep handling), UI `Forms/FansForm(.Designer).cs`.

| Done | Feature | Est. | Notes |
|:---:|---|---:|---|
| [ ] | Fans window port + 10-point chart with fixed X (D5) | 1.5 h | Built. G-Helper layout: limits left, CPU + GPU charts right (linked, D4), X = firmware step temps (CPU sensor 4, GPU sensor 5), Y = level with RPM labels. Main window button is "Fans + Power" again (G-Helper); Custom is picked in the window's mode combo, the tray menu or Fn+Q, and the button gets the Custom border. Test: T2.1–T2.3 |
| [ ] | Probes: native override (A), fan level 0, FSID per-fan | 1.5 h | Built (Fans window → Probes...). Each checks temps first, writes only fan tables, restores in `finally`. Results: log `PROBE`, config `probe_*`, diagnostics. Test: T2.8 |
| [ ] | Custom fan curves on every profile (A or virtual profiles B, "use native mode" checkbox) | 3 h | Built. "Use native mode" ticked = A (firmware mode + curve/limits on top; default on only after probe A says "kept"); unticked = B (firmware Custom with the mode's own firmware limits; the window still shows the mode, the LED shows Custom; cTGP stays at the Custom value). Test: T2.4, T2.5 |
| [ ] | 0% allowed; own validation (0–10, non-decreasing) | 0.5 h | Built. Fan_Set_Table written by us after LLT applies its preset (LLT's store gets the curve raised to its minimum). Test: T2.3, T2.8 |
| [ ] | Reset per profile + Reset all | 0.5 h | Built: "Factory Defaults" (this mode) and "Reset all profiles": identity curve, firmware limits, nothing applied (D3). Test: T2.6 |
| [ ] | Power limits per profile with min/max/step from capability data | 2 h | Built. Only adjustable ones (PL1, PL2, cross-load, CPU/GPU temp limit, GPU TPP offset); defaults per mode from CAPABILITY_DATA_01; `SetFeatureValue` + read-back per limit. Custom always writes a complete set (ticked values or Custom defaults). Test: T2.4 |
| [ ] | Fan safety guard (always on) | 1.5 h | Built. Runs whenever the active curve is below the firmware default (window open or not): 2 s samples, 2 hot samples (CPU ≥ 95 °C or GPU ≥ 85 °C; config `guard_cpu`, `guard_gpu`) → default curve + full speed; release after 2 samples 10 °C lower. Test: T2.7 |
| [ ] | Apply / Auto-apply checkboxes | 0.5 h | Built as G-Helper's "Apply Custom Fan Curve" / "Apply Power Limits": ticked = written now (if that mode is active) and on every switch to it. Edits apply after 0.8 s. Test: T2.3, T2.4 |

**Learned while building Phase 2** (affects later phases):

- LLT's sleep handling switches Custom → Balance before sleep and back after resume; LLT re-applies its God Mode
  preset on AC plug-in and resume. We ignore mode events from suspend until 10 s after resume, then re-read the
  mode and re-write our fan table / limits.
- The firmware has no read for the active fan table: fan-table writes log `read=<no read-back available>`.
- Custom's GPU cTGP / Dynamic Boost are fixed (step 0); LLT writes Extreme's defaults for them. Virtual profiles
  therefore can't reproduce Quiet's 50 W cTGP; approach A (if probe A says "kept") can.
- **The CPU fan follows two sensors** (2026-12-12, your report "fans ramp at CPU 45-48 °C"): sensor 4 (CPU,
  65 65 65 65 65 68 71 75 80 90) and sensor 1 (chipset/PCH, 37 41 44 47 on steps 1-4 only). The fan runs at the
  highest step either sensor reached, so with `[0,0,3,4,...]` a PCH at 44-47 °C gives level 3-4. Sensor naming
  follows LLT's feature ids (0x0501 PCH, 0x0504 CPU, 0x0505 GPU); the diagnostics report now prints both so this
  can be confirmed. The header shows PCH, and the safety guard also watches PCH ≥ 80 °C (`guard_pch`).
- **Curves follow CPU and GPU only** (2026-12-22, your request): steps 1-4 share one CPU and one GPU threshold, so only
  the PCH tells them apart. They are written with one common level (`FanCurve.FlattenIdle`) and shown as one idle point.
- **Fans at 0 RPM jump to 1700 at idle in Custom** (2026-12-22, your report). Found: LLT applies its preset (minimum
  table, level 1) on the mode event in parallel with our write; our table is now written again 4 s later. Suspected,
  not proven: once the PCH reaches step 1 (37 °C), the EC runs level 0 as level 1. Both `clamped` probes fit (PCH 40 °C
  in the second), and so does the report (PCH 37 °C, CPU 43 °C). The log now has `FANS STARTED` / `FANS STOPPED` lines;
  the first one: 0 -> 1700 RPM at PCH 38 -> 39 °C, CPU 46 °C, dGPU off, 66 s after our last table write.
- **Correction (2026-12-23):** of the seven `FANS STARTED` lines of 2026-12-22, only the first (04:37) was in firmware Custom. The
  other six were with "Use native mode" on, where the firmware ignores our table: 0 -> 1700 RPM cycles every 8 minutes
  or so are how firmware Quiet behaves by itself. The log line now says whose curve is active, and the probe
  "What starts the fans" (T2.8b) separates CPU from chipset in Custom. Not run yet.
- Probe A said "ignored" and FSID said "no effect": curves on Silent/Balanced/Turbo/Extreme work only as virtual
  profiles, and both fans share one curve.
- Window behaviour (your request): the window no longer hides when another window gets focus (`auto_hide`, opt-in
  under Extra → Other); "Keep on top" button (`topmost`); a tray click brings a covered window to the front.

### Phase 3 — Undervolting / GPU tuning (est. 6–10 h, 2–3 test rounds)

Status 2026-12-22: **undervolt, power / temperature limits and GPU offsets work** (your report and the log: −70 / −60 mV
confirmed in Turbo and Silent, GPU +250 / +500 MHz, all limits read back as matching). Not seen in the log yet: core clock
limit, crash recovery (T3.5), Eco (T3.11). See "Found in the log" below.

Built 2026-12-12. Release build: 0 warnings from
our projects (2 upstream LLT). Unit tests: 128/128 pass (26 new: OC mailbox encoding incl. intel-undervolt's known
-100 mV value and every 0..-150 mV round trip, mailbox client and lock-probe verdicts on a fake MSR, crash-flag state
machine and file, per-mode undervolt / GPU plans in config, DeltaRange capping, clock-limit normalisation). Claude
verified non-elevated only: build, tests, `--diag` (Undervolt section: Intel detected, "NotProbed", PawnIO open denied
without admin as expected; dGPU was off, so no NVAPI call), offscreen render of the three Fans + Power tabs. No MSR or
NVAPI write was made by Claude.

Code: `src/LegionMarshal.Core/Tuning/` (`IntelOcMailbox` encoding + `OcMailboxClient`, `PawnIoMsr` (PawnIO driver +
bundled signed IntelMSR module), `Undervolt` (values, per-mode profiles, `UndervoltSafety`, `CrashFlagStore`),
`UndervoltService`, `GpuTuning` + `GpuTuningService`, `CpuInfo` + `AmdCurveOptimizer` stub), UI
`Forms/FansForm.Tuning.cs` + designer (CPU / GPU / Advanced navigation), startup / Quit hooks in `TrayContext`.

| Done | Feature | Est. | Notes |
|:---:|---|---:|---|
| [ ] | NVIDIA core / memory offset + max clock per profile | 2 h | Built. `GpuTuningService` over NvAPIWrapper (`SetPerformanceStates20` on P0, read-back `GetPerformanceStates20`); offered range = driver P0 `DeltaRange` ∩ our caps (2x G-Helper: core ±500, memory ±1000, config `min/max_gpu_core`, `min/max_gpu_memory`), 5 MHz steps. Clock limit via `nvidia-smi -lgc 0,N` / `-rgc` (G-Helper), read-back from the NVAPI boost lock (unverified on this driver). Per mode (`gpu_*_<mode>`, "Apply GPU Clocks"); written on mode change, verified after resume / AC change. dGPU off (Eco, WMI check) = no NVAPI call, the write waits for `dGPU connected`. GPU tab hidden in Eco. Test: T3.1, T3.10–T3.12 |
| [ ] | Intel CPU undervolt (core + cache, 0 to −150 mV) with lock probe | 3 h | Built. `PawnIoMsr` loads the signed IntelMSR module (bundled, the copy G-Helper ships; allowlist has 0x150 R/W and 0x198 R), calls pinned to CPU 0; `OcMailboxClient` writes the command, polls bit 63, checks the status byte. Per mode (`uv_*_<mode>`, "Apply Undervolt"), 5 mV steps. Lock probe: per-plane read, 0 mV write + read-back, −10 mV core + cache with read-back and VID (0x198) average, previous offsets restored; "locked" hides the Advanced tab; until "unlocked" the sliders are disabled. Test: T3.2–T3.4, T3.7 |
| [ ] | AMD Curve Optimizer (behind capability check) | 2 h | **Documented stub, not ported**: `AmdCurveOptimizer.IsAvailable = false`; CPU vendor from CPUID. G-Helper's RyzenSMU path (~20 KB of per-family SMU addresses + RyzenSMU module) can't be tested on the Intel target, so it was disproportionate. Advanced stays hidden on AMD; diagnostics say why. |
| [ ] | Undervolt safety: +30 s apply, crash flag, reset to stock, re-apply + verify after resume / mode change | 1.5 h | Built. A new non-stock value writes `undervolt-trial.txt` (write-through, flushed) before the MSR write; after 30 s it becomes the mode's confirmed value (`uv_ok_<mode>`) and the flag is deleted. Flag at start = crash: 0 mV written, Apply unticked for that mode, sliders = last confirmed, message box. Quit during a trial clears the flag without confirming. Reset to stock: 0 mV + Apply unticked everywhere. Mode change applies the mode's target; resume (+12 s) and AC change (+4 s) read back and re-write on mismatch. Test: T3.4–T3.9 |

**Learned while building Phase 3** (affects later phases):

- LibreHardwareMonitor (bundled with LLT) ships a read-only IntelMSR module (`ioctl_read_msr` only); the module with
  `ioctl_write_msr` is the newer PawnIO.Modules build G-Helper ships. Its allowlist (upstream `IntelMSR.p`): reads include
  0x150, 0x198, 0x1A2, 0x610, 0x611; writes only 0x150, 0x1A2, 0x1A4, 0x1AD, 0x601, 0x607, 0x608, 0x610, 0x620, 0x650.
  That is why 0x194 was not readable (F7). (Allowlist read from upstream `main`; the bundled binary carries no version stamp.)
- LLT's `GPUOverclockController` listens for display-device arrival and re-applies LLT's own overclock store; we never
  resolve it, and our redirected LLT store has overclocking disabled, so it can't fight our offsets.
- NVAPI works without admin (the 12-11 non-elevated diagnostics read the DeltaRange); PawnIO needs admin.
- In Eco the dGPU is not on the bus at all (WMI finds no `VEN_10DE` controller), so `NvidiaGpu.IsActive()` is false, not null.

**Found in the log (12-12 to 12-22), fixed with Phase 4:**

- The OC mailbox is locked until **Legion Optimization** is on in the BIOS. After the battery ran flat in sleep (12-16/17) it
  was locked again, so every undervolt write from 12-17 to 12-21 was refused without any notice. Probably the BIOS setting
  was reset (inference). Now: one tray message, a hint in Advanced, no more retries. The tab no longer disappears.
- The saved fan curve and limits were not applied at app start, so the fan safety guard wasn't running either. Now they are.
- Fn+Q into a mode with a custom profile didn't apply it. Now it does (`fnq_apply`).
- The Sensors capability check could time out (6 s) at start. It now asks the EC first.
- GPU offset read-back failed once with `NVAPI_GPU_NOT_POWERED`. It is now retried once.

### Phase 4 — Automations (est. 3–4 h, 1–2 test rounds)

Status: **built 2026-12-22, awaiting your test round** (TESTING.md, Phase 4, T4.1–T4.6). 157/157 unit tests pass. Claude
verified without admin rights only: build, tests, `--diag`, offscreen render. No automation has run on the hardware yet.

Code: `src/LegionMarshal.Core/Automation/` (`AutomationRules` = tested decisions and settings, `AutomationService` = events,
debounce, order mode → GPU → screen, `GameDetectionService`), UI `Forms/ExtraForm.Automations.cs`.

| Done | Feature | Est. | Notes |
|:---:|---|---:|---|
| [ ] | Per power source: profile + GPU mode + refresh rate | 1 h | Built. Mode: don't change / last used / fixed. GPU: Eco, Standard, Optimized; Ultimate is never entered or left (restart). Rates sit behind screen Auto. Test: T4.1, T4.2 |
| [ ] | Optional game profile (start / revert) | 1 h | Built on `GameAutoListener` without its dGPU-process source (that polls NVAPI and keeps the dGPU awake). A mode picked by hand while playing wins. Test: T4.3 |
| [ ] | Re-apply after resume, display change, Fn+Q | 1.5 h | Built. Resume +11 s, monitors +3 s, Fn+Q +1 s, each with read-back. Leaving a custom profile with Fn+Q means "next mode", because the firmware always goes from Custom to Balance. Test: T4.4, T4.5 |

### Phase 5 — Keyboard backlight / RGB (est. 6–8 h, 2 test rounds)

Status: **built 2026-12-22, awaiting your test round** (TESTING.md, Phase 5, T5.1–T5.5). 191/191 unit tests pass. Claude
only read from the keyboard; no effect, brightness or profile has been written yet.

Code: `src/LegionMarshal.Core/Lighting/` (`LightingRules` = tested decisions, `LightingBackends` = Spectrum and 4-zone over
LLT's controllers, `LightingService`), UI `Forms/MainForm.Keyboard.cs` and `Forms/ExtraForm.Keyboard.cs`.

**Read from the 16IAX10 keyboard (2026-12-22, read-only):**

- 24 zones, codes 01–18 hex. LLT's zone picker misses zone 15.
- An effect read can return the answer for the profile asked before. Reads repeat until the right profile answers.
- Profiles: 1 rainbow wave, 2 breathe, 3 audio bounce, 4 color cycle, 5 static `158DDD`, 6 empty. Profile 6 is taken as the
  "off" step of Fn+Space, so picking an effect there switches to the last lit profile first (default 5).
- The "current colours" report follows the last profile asked for, not the lights. It isn't used.

| Done | Feature | Est. | Notes |
|:---:|---|---:|---|
| [ ] | Detect white / 4-zone / Spectrum | 1 h | Built. Spectrum detection seen on the 16IAX10. White keyboards keep the Extra toggle. 4-zone can't be tested here |
| [ ] | Aura-style section: mode, colour, speed, brightness | 3 h | Built. Effect and colour in the main window, the rest in Extra. Each write is read back. Test: T5.1, T5.2 |
| [ ] | Spectrum basic effects | 2 h | Built: 12 effects. Per-key editor and screen sync (Aurora) out of scope. Which ones this 24-zone keyboard plays is open. Test: T5.3 |
| [ ] | Off on battery / off on sleep | 1 h | Built for RGB keyboards, both off by default. The brightness taken away is kept in config.json, so a crash can't leave the keyboard dark. Test: T5.4, T5.5 |

## 5. Open probes (Fans + Power window → Probes...; results also in the diagnostics report, go into this file)

| Done | Probe | Result |
|:---:|---|---|
| [x] | Supported power modes / Fn+Q cycle / `GodModeFnQSwitchable` | 2026-12-11 log: Fn+Q cycles Silent → Balanced → Turbo → Extreme (Custom reached via the app); Extreme supported |
| [x] | A: EC keeps our table outside Custom (higher curve only) | **ignored** (2026-12-11 17:42, Balance): fans stayed at 0 RPM with a level-6 table. Curves on firmware modes need virtual profiles (B) |
| [x] | Fan level 0: rejected / clamped / stops | **clamped** in the 2026-12-12 re-run: both fans stayed at 1700 RPM for 40 s (CPU 48 °C, chipset 40 °C). You reported 0 RPM up to 65 °C, so the EC may stop them only under other conditions |
| [x] | FSID 1/2: per-fan tables | **no effect** for FSID 1 and 2 (2026-12-11 17:41): one table for both fans (F3, D4 linked charts stay) |
| [x] | Intel OC mailbox: per-plane read, 0 mV write + read-back, −10 mV VID check | **locked** 2026-12-12, **unlocked** 2026-12-13 after turning on Legion Optimization in the BIOS |
| [x] | NVAPI `DeltaRange` on RTX 5070 Laptop | 2026-12-11 17:30 diagnostics (driver 616.56, non-elevated): **P0 Graphics −1000..+1000 MHz, P0 Memory −1000..+3000 MHz**, editable; P0 Video and all other P-states 0..0, not editable. The GPU tab offers core −250..+250, memory −500..+500 (G-Helper caps). Re-check with Probes... → NVIDIA ranges (T3.10) |
