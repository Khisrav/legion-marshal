# Testing on the laptop

Each phase adds a section. Run the steps on the Legion Pro 5 16IAX10 and paste back the
diagnostics file plus anything that differs from "Expected".

## Phase 0: foundation

### Before you start

1. Quit Lenovo Legion Toolkit (tray icon → Exit). Leave it installed.
2. Build: `dotnet build -c Release` in the repo folder.
3. The app is `src\LegionMarshal.App\bin\Release\net9.0-windows10.0.26100.0\win-x64\LegionMarshal.exe`.

Phase 0 never writes to the hardware. **If you test Phase 0 with the Phase 1 build**, the controls are live:
don't click mode/GPU/screen/battery buttons during the Phase 0 steps (T0.1 still holds: starting the app changes
nothing). In the Phase 1 build the fourth mode button is named **Custom** (not Fans + Power), the title reads
`Mode: <current mode>`, and Extra opens the Extra window instead of a note.

### T0.1 First launch changes nothing

1. Note the power-button LED colour and roughly how loud the fans are.
2. Start `LegionMarshal.exe`, accept the UAC prompt.

**Expected:** an orange shield tray icon appears and the window opens docked above the tray
(bottom right). The LED colour and fan behaviour don't change.
`%AppData%\LegionMarshal\log.txt` starts with `----- Legion Marshal v0.1.0 starting ... elevated: True`
and lists `Supported: ...`.

### T0.2 Window and sections

**Expected,** top to bottom, like G-Helper:
- **Performance Mode:** Silent, Balanced, Turbo, and Fans + Power if Custom (God Mode) is supported
- **GPU Mode:** Eco, Standard, Optimized, Ultimate (if the GPU mode switch is supported)
- **Laptop Screen:** Auto, 60Hz, Max Hz, Overdrive
- **Laptop Keyboard:** FN-Lock, the Extra button, and a line "Spectrum per-key RGB keyboard detected"
- **Battery Charging:** a 3-position slider
- Run on Startup, version link, then About | Diagnostics | Quit

Tell me about any section that is missing or shouldn't be there. Clicking Extra shows a "Phase 1" note.

### T0.3 Tray behaviour

1. Left-click the tray icon: the window toggles.
2. With the window open, click the desktop: the window hides.
3. Right-click the tray icon: menu with Open, Conflicting software..., Diagnostics, Open log, About, Quit.

### T0.4 Single instance

With the app running, start `LegionMarshal.exe` again.

**Expected:** no second tray icon; the existing window opens.

### T0.5 Theme

Windows Settings → Personalization → Colors → switch between Dark and Light.

**Expected:** the window and tray menu recolour within a second or two.

### T0.6 Conflicting software

1. Start Lenovo Legion Toolkit, then start Legion Marshal.

   **Expected:** a prompt says Lenovo Legion Toolkit is running. "Yes" opens the list.
2. Tray menu → Conflicting software...

   **Expected:** Lenovo Vantage and Lenovo Hotkeys show "Disabled" with a Re-enable button
   (they are already disabled on your machine). Legion Space and Legion Zone show "Not installed".
   Don't click Re-enable unless you want those services back.
3. Quit LLT again before continuing.

"Cancel" in the startup prompt stops it from appearing again (config key `conflicts_dont_ask`).

### T0.7 Autostart

1. Tick **Run on Startup**.

   **Expected:** Task Scheduler (taskschd.msc) → Task Scheduler Library has a task
   `LegionMarshal_S-1-5-...`, "Run with highest privileges", trigger "At log on".
2. Sign out and back in.

   **Expected:** the tray icon appears without a UAC prompt; the window stays hidden.
3. Untick Run on Startup: the task disappears.

### T0.8 Diagnostics

1. Click **Diagnostics** in the footer.

   **Expected:** a balloon "Collecting diagnostics...", then the report opens in your text editor
   within about 10 s.
2. From an **elevated** terminal: `LegionMarshal.exe --diag`.

   **Expected:** it prints `diagnostics written to ...\diag\diag_<time>.txt` and exits.

The report has no `!! NOT ELEVATED` line. These sections should have real values:
Machine (God Mode version, supported power modes), Current state, Power limits, Fan tables,
Sensors, NVIDIA (unless in Eco mode), PawnIO.

**Please paste this file back.**

### T0.9 Crash safety

1. End `LegionMarshal.exe` in Task Manager.
2. Start it again.

**Expected:** it starts normally; `log.txt` is intact and readable.

## Phase 1: main window

Phase 1 writes to the hardware, but **only when you click something**. Every write is logged in
`%AppData%\LegionMarshal\log.txt` as one line:
`HW WRITE target=<what> wrote=<value> read=<read-back> match` (or `MISMATCH` / `FAILED`). Please paste
those lines back for anything that looks wrong.

### Before you start

1. **Quit the running Legion Marshal** (tray icon → Quit). While it runs, the build can't replace its files
   (`MSB3021 ... being used by another process`).
2. Quit Lenovo Legion Toolkit (tray icon → Exit).
3. Build: `dotnet build -c Release`.
4. Have a charger connected unless a step says to unplug.

Handy: to watch the log live, in a PowerShell window run

```powershell
Get-Content "$env:APPDATA\LegionMarshal\log.txt" -Wait -Tail 20
```

Power-button LED colours on Legion laptops: Silent = blue, Balanced = white, Turbo = red, Custom = purple
(Extreme: usually red/pink).

### T1.1 First launch changes nothing

1. Before starting: note the LED colour, the refresh rate (Settings → System → Display → Advanced display),
   and whether the dGPU shows in Task Manager → Performance.
2. Start `LegionMarshal.exe`, accept UAC.

**Expected:** the window opens with the **current** state highlighted (mode, GPU mode, refresh rate, battery
slider position). LED, refresh rate and dGPU don't change. The log since this start has **no** `HW WRITE` lines:

```powershell
Select-String -Path "$env:APPDATA\LegionMarshal\log.txt" -Pattern "starting|HW WRITE" | Select-Object -Last 5
```

The last line should be the `----- Legion Marshal v0.1.0 starting` line.

### T1.2 Layout

**Expected,** top to bottom:
- **Mode: Balanced** (or the current mode) with CPU temperature and fan RPM on the right, e.g. `CPU: 52°C  2300 RPM`.
  Buttons Silent, Balanced, Turbo, Extreme (only if the firmware reports Extreme), Custom.
- **GPU Mode: ...** with `GPU: 45°C  2100 RPM` on the right. Buttons Eco, Standard, Optimized, Ultimate
  (any the firmware doesn't offer are hidden).
- **Laptop Screen: 165Hz** with Auto, 60Hz, 165Hz, Overdrive (Overdrive only if supported).
- **Laptop Keyboard:** FN-Lock (blue when on), Extra.
- **Battery Charging: Normal/Conservation/Rapid Charge** with `Charging: 58.6W` / `Discharging: 18.4W` on the right;
  the slider below; `Charge: 80%` right of Run on Startup.
- The sensor numbers update about every 2 s.

Tell me which buttons are missing (especially Extreme and Custom) and whether the GPU temperature looks plausible.

### T1.3 Performance modes

Click Silent, Balanced, Turbo, Custom (and Extreme if shown), waiting a few seconds each.

**Expected:** the clicked button gets the coloured border at once, the title reads `Mode: <name>`, the LED changes
colour, and the log shows `HW WRITE target=power_mode wrote=Quiet read=Quiet match` (Balance, Performance,
GodMode, Extreme for the others).

Custom: in Phase 1 Custom uses the LLT library's default Custom preset, which is built from the values the
firmware currently reports (so limits stay where they are). Editing fans and power limits comes in Phase 2.
Finish this step on **Balanced**.

### T1.4 Fn+Q stays in sync

1. With the window open, press Fn+Q a few times.

   **Expected:** within about a second the highlighted button follows the LED; the log shows
   `Performance mode changed outside the app (... event, e.g. Fn+Q): <mode>`.
2. Close the window, press Fn+Q, open it again.

   **Expected:** it shows the new mode.

### T1.5 Tray menu

Right-click the tray icon.

**Expected:** on top a greyed "Performance Mode" title with the modes (current one ticked), a separator, "GPU Mode"
with the GPU modes (current one ticked), then Open, Conflicting software..., Diagnostics, Open log, About, Quit.
Picking a mode from the menu switches it like the button (LED + log line). After Fn+Q the tick follows.
Hovering the tray icon shows `Legion Marshal: <mode> · <GPU mode>` and, after the window was open, the sensor lines.

### T1.6 Turbo on battery

1. Unplug the charger. Click **Turbo**.

   **Expected:** a question that Lenovo limits Turbo to AC power by default. Answer **No**: the previous mode
   stays highlighted, nothing is written (log: `Turbo refused on battery`).
2. Click Turbo again, answer **Yes**.

   **Expected:** Turbo is applied (LED red, `HW WRITE target=power_mode wrote=Performance ...`), and
   Extra → Other → "Allow Turbo / Extreme / Custom on battery" is ticked.
3. Untick that box again in Extra, switch back to Balanced, plug the charger back in.

### T1.7 Auto-switch performance mode with the power source (off by default)

Replaced in Phase 4 by Extra → Automations: see T4.2. An old `auto_mode_switch: 1` still works as "Last used" on both sources.

### T1.8 GPU modes

Do this with nothing heavy open. Task Manager → Performance shows the dGPU as "GPU 1" while it is connected.

1. Click **Eco**. **Expected:** `GPU Mode: iGPU only`, log `HW WRITE target=gpu_mode wrote=OnIGPUOnly ...`,
   within ~10 s the NVIDIA GPU disappears from Task Manager. If an app is still using the dGPU you get a message
   that it disconnects once no app uses it.
2. Leave the window open for 30 s in Eco. **Expected:** the dGPU does **not** come back (the sensor polling
   never touches NVIDIA). The GPU temperature may go blank; that's expected.
3. Click **Standard**. **Expected:** the dGPU comes back in Task Manager.
4. Click **Optimized**. **Expected:** `GPU Mode: Auto (dGPU off on battery)`; on AC the dGPU stays; unplugged and
   idle it disconnects after a short while.
5. Click **Ultimate**. **Expected:** a question with Yes (switch and restart now) / No (restart later) / Cancel.
   Click **Cancel**: nothing changes. Click Ultimate again, choose **No**: the label under the buttons reads
   "Ultimate takes effect after a restart", log `wrote=Off`. Click **Standard** and choose **No** again to undo
   before restarting. (Testing a real Ultimate restart is optional; if you do, check after the restart that
   Ultimate is highlighted, then switch back the same way.)

### T1.9 Screen

1. Click **60Hz**. **Expected:** the screen switches to 60 Hz (Settings → Display → Advanced display confirms),
   title `Laptop Screen: 60Hz`, log `HW WRITE target=refresh_rate wrote=60Hz read=60 match`.
2. Click **165Hz**. **Expected:** back to 165 Hz.
3. Click **Auto**. **Expected:** Auto highlighted; on AC it stays at 165 Hz. Unplug: within a few seconds 60 Hz
   (log `Screen Auto (power source changed): battery -> 60 Hz`). Plug in: 165 Hz.
4. Clicking 60Hz or 165Hz turns Auto off again (like G-Helper).
5. **Overdrive** (if shown): click it. **Expected:** highlighted, title ends in `+ Overdrive`,
   log `target=overdrive wrote=On`. Click again to turn it off.

### T1.10 Battery charging mode

1. Drag the slider to the left. **Expected:** title `Battery Charging: Conservation`, log
   `HW WRITE target=battery_mode wrote=Conservation read=Conservation match`. The battery stops charging around 80%.
2. Drag it to the right: `Rapid Charge`. The charge rate on the right should rise while below ~80%.
3. Back to your usual setting.

### T1.11 Sensors only while the window is open

1. Open the window: CPU/GPU values update every ~2 s.
2. Hide it (click the desktop) and watch `LegionMarshal.exe` in Task Manager → Details for a minute.

**Expected:** CPU stays at 0 while hidden (no polling). Opening the window starts the updates again at once.

### T1.12 FN-Lock and the Extra window

1. Click **FN-Lock**. **Expected:** the button turns blue (on) or grey (off); F1–F12 behave accordingly;
   log `target=toggle.FnLock`. Press Fn+Esc, close and reopen the window: the button follows.
2. Click **Extra**. **Expected:** "Extra Settings" opens to the left of the main window with grey section
   headers like G-Helper: **Keyboard** (Fn Lock, plus Windows key / touchpad only if supported), **Power**
   (Always-On USB, Instant Boot, Flip to Start, whichever are supported), **Other** (the two mode options).
   Clicking the desktop hides both windows.
3. Change **Always-On USB** to another option and back. **Expected:** log `target=toggle.AlwaysOnUsb wrote=... match`.
4. Change **Instant Boot** / **Flip to Start** (if shown) and set them back.

Tell me which rows appear and which show greyed/unknown (that would mean the read failed).

### T1.13 Diagnostics

Click **Diagnostics**. **Expected:** the report has a new section `Main window state (Legion Marshal services,
read-only)` listing mode + buttons, GPU mode + buttons, screen rates, battery, header sensors (source should be
`FeatureValue` with real numbers) and every Extra toggle.

**Please paste the report and the `HW WRITE` lines from the log back.**

## Phase 2: Fans + Power

Phase 2 writes fan tables and power limits, again **only after a click**. Log lines to look for:
`HW WRITE target=limit.pl1 wrote=120 read=120 match`, `HW WRITE target=fan_table wrote=[...] fsid=0 read=<no read-back
available>` (the firmware has no read for the fan table), `Apply <mode> (...)`, `PROBE ...`, `FAN SAFETY GUARD ...`.

Changes to Phase 1: the fifth mode button is **Fans + Power** again (like G-Helper) and opens the new window.
Custom is selected in that window's mode combo, in the tray menu, or with Fn+Q; while Custom is active the
Fans + Power button gets the orange border. Overdrive now re-reads after 1.5 s; if it still says Off, the log adds
`Overdrive still reads Off ...`.

### Before you start

1. Quit Legion Marshal (tray → Quit) and LLT, then `dotnet build -c Release`, then start
   `src\LegionMarshal.App\bin\Release\net9.0-windows10.0.26100.0\win-x64\LegionMarshal.exe`.
2. Have the charger connected and let the laptop idle for a minute (the probes need it cool).
3. Keep the log open: `Get-Content "$env:APPDATA\LegionMarshal\log.txt" -Wait -Tail 20`

### T2.1 Window and layout

Click **Fans + Power**.

**Expected:** "Fans and Power" opens left of the main window (Extra closes if it was open). Left: Power Limits with six
sliders (CPU Sustained (PL1), CPU Boost (PL2), CPU when GPU busy, CPU Temp Limit, GPU Temp Limit, GPU Total Power),
"Apply Power Limits", a Profile section with "Use native mode (stay in firmware <mode>)", the fan safety guard line,
and Probes... / Reset all profiles. Right: "Fan Curve" with the mode combo set to the current mode, a CPU chart
(X: 65° 65° 65° 65° 65° 68° 71° 75° 80° 90°) and a GPU chart (X: 53°... 65° 77°), Y labelled in RPM, both showing the
straight default line, then Factory Defaults and "Apply Custom Fan Curve".
Opening it writes nothing (no `HW WRITE` lines).

### T2.2 The combo switches the mode

Pick **Custom** in the combo. **Expected:** the mode switches to Custom (LED purple, main window: Fans + Power has the
orange border, title `Mode: Custom`). The log shows `Set performance mode Custom by user: firmware GodMode, fans [1,...,10],
pl1=70 pl2=125 ...`, then `power_mode wrote=GodMode ... match`, six `limit.* ... match` lines and one `fan_table` line.
(Custom now always writes a complete set: the ticked values, otherwise the firmware's Custom defaults.)

### T2.3 Fan curve in Custom

Stay in Custom.
1. Drag the first point (65°) of the CPU chart **up** to level 6. **Expected:** points to the right follow up, the GPU
   chart moves the same way, the tip shows `65°C: level 6, 3200 RPM`.
2. Tick **Apply Custom Fan Curve**. **Expected:** within about a second "Applied to Custom at ..." and
   `HW WRITE target=fan_table wrote=[6,6,6,6,6,6,7,8,9,10]`; the fans speed up audibly at idle.
3. Drag it back down to level 1 (or click Factory Defaults). **Expected:** fans calm down again.
4. Optional, quieter-than-default: drag the first points to 0. The safety guard line should then say "watching".

### T2.4 Power limits in Custom

1. Move **CPU Sustained (PL1)** to 60 W and tick **Apply Power Limits**.
   **Expected:** `HW WRITE target=limit.pl1 wrote=60 read=60 match` (each limit gets a line).
2. Optional check under load (e.g. Cinebench): CPU package power settles around 60 W (HWiNFO), not the default 70 W.
3. Untick Apply Power Limits. **Expected:** the limits go back to the Custom defaults (`wrote=70`).

### T2.5 Curves on a firmware mode: virtual profile (B) and native mode (A)

1. Pick **Silent** in the combo. Leave "Use native mode" **unticked**. Drag a point up and tick Apply Custom Fan Curve.
   **Expected:** the main window still shows **Silent** highlighted, but the LED turns purple (Custom underneath). The log
   shows `firmware GodMode (virtual profile)` with Quiet's limits (`pl1=55 pl2=65 ...`).
2. Press Fn+Q once, then pick Silent again in the main window. **Expected:** after Fn+Q the window follows the firmware;
   picking Silent goes back to the virtual profile.
3. Now tick **Use native mode**. **Expected:** the firmware switches to real Silent (LED blue), then
   `fan_table` is written on top. Whether the fans actually follow is what probe A (T2.8) measures.
4. Untick Apply Custom Fan Curve. **Expected:** `fan curve back to default` in the log.

### T2.6 Reset

1. Factory Defaults: **Expected:** this mode's curve back to the straight line, sliders back to the firmware defaults,
   both Apply boxes unticked; if it's the active mode, the defaults are written.
2. Reset all profiles (confirm): **Expected:** the same for every mode.

### T2.7 Fan safety guard (optional, needs load)

Only if you want to: in Custom, set a curve with 0 on the first five points, tick Apply, then run a heavy load
(Cinebench + a game). **Expected:** when CPU ≥ 95 °C or GPU ≥ 85 °C twice in a row (4 s), the log shows
`FAN SAFETY GUARD ENGAGED` and the fans go to full speed; the guard line in the window turns red. After it is
10 °C cooler for 4 s: `Fan safety guard released` and your curve comes back.

### T2.8 Probes (please run all three; they answer the open questions in PLAN.md)

Fans + Power → **Probes...** Each one explains itself and asks first. They restore the previous fan table at the end.
Let the laptop idle (below 60–70 °C) before each.

1. **A** (select Silent, Balanced or Turbo first, e.g. Balanced). Fans get louder for about 30 s.
   **Expected result:** `kept`, `reverted`, `ignored` or `inconclusive`. If `kept`, "Use native mode" becomes the
   default for every mode.
2. **Fan level 0** (select Custom first). About 16 s. **Expected:** `stops`, `clamped`, `rejected` or `aborted`.
3. **FSID** (any mode). About 40 s. **Expected:** e.g. `FSID 1: CPU fan only; FSID 2: GPU fan only` (separate curves
   possible) or `no effect`.

**Please paste the three `PROBE` lines and the diagnostics report back.** The report has a new section
"Fans + Power profiles, probes, safety guard".

### T2.8b What starts the fans at idle?

1. Fans + Power → Silent: untick **Use native mode**, keep "Apply Custom Fan Curve" ticked. (With native mode on, the
   firmware ignores the curve and runs its own, so its fan starts say nothing about yours.)
2. Let the laptop cool down until the header shows PCH 35 °C or less. Close heavy programs.
3. Probes... → **What starts the fans at idle**. Leave the laptop alone, up to 10 minutes.

**Expected:** `chipset`, `CPU`, `no start` or `unclear`. The previous fan table is back afterwards.
**Paste the `PROBE FanStart` lines back.**

### T2.9 Sleep with a custom curve

In Custom with a raised curve applied, sleep the laptop (Start → Power → Sleep), wake it after a minute.
**Expected:** about 4 s after waking, the log shows `Apply Custom (re-apply after resume)` and the curve is active
again; the window shows Custom (not Balanced). Same for a virtual Silent profile.

## Phase 2, round 2 (2026-12-12)

Changes after your report:
- The CPU fan follows **two** sensors: the CPU (thresholds 65…90 °C) and the chipset/PCH (37, 41, 44, 47 °C on steps
  1–4 only). The fan runs at the highest step either sensor reached. That is why `[0,0,3,4,…]` spun the fans at
  CPU 45–48 °C: the PCH was at 44–47 °C (steps 3–4 = levels 3–4).
- The CPU chart now labels each step with both temperatures (CPU on top, PCH below); hovering a point says e.g.
  `Step 3 (CPU ≥ 65°C or PCH ≥ 44°C): level 3, 2100 RPM`. The header shows `PCH: 46°C` (right of Laptop Screen).
- The fan safety guard also watches the PCH (≥ 80 °C, config `guard_pch`).
- The fan-level-0 probe now watches each fan for 40 s.
- The window stays open when you click another window. "Hide the window when it loses focus" (Extra → Other) brings
  back the G-Helper behaviour. New **Keep on top** button next to the version link.

### T2.10 Fans off until 65 °C

**Superseded 2026-12-22:** steps 1-4 are now one idle point. Set it to 0, idle until the fans have stopped and started
again by themselves, then look for the `FANS STARTED` line in the log: it shows the CPU, GPU and PCH temperatures.

1. Custom (or a virtual profile): drag the **4th** point to 0 (the first three follow) and keep the 5th point at 3 or more,
   e.g. `[0,0,0,0,3,6,7,8,9,10]`, Apply ticked. (The CPU thresholds for steps 1-5 are all 65 °C, so step 5 is where the CPU starts the fan; steps 1-4 are where the PCH could.)
2. Idle for a few minutes, watching the header (CPU, GPU, PCH, fan RPM).

**Expected:** fans stay at 0 RPM until the CPU reaches 65 °C (or the GPU 53 °C for the GPU fan). The PCH no longer starts them.
If they still ramp, note the CPU / GPU / PCH temperatures shown at that moment.

### T2.11 Fan level 0 probe again

Fans + Power → Probes... → Fan level 0 (in Custom, idle). **Expected:** about 40 s, then e.g. `stops` or
`CPU fan stops, GPU fan clamped`, with per-fan RPM in the details.

### T2.12 Window stays open, Keep on top

1. Open the window, click another app. **Expected:** the window stays where it is (it may go behind the other app).
2. Click the tray icon. **Expected:** it comes to the front. Click the tray icon again: it hides.
3. Click **Keep on top** (turns blue). **Expected:** the window (and Extra / Fans + Power when open) stays above other
   windows. Click again to turn it off. The setting survives a restart.
4. Extra → Other → tick "Hide the window when it loses focus". **Expected:** the old G-Helper behaviour is back.

### T2.13 Diagnostics

Click Diagnostics and paste the report back. The Sensors section now lists `Feature value CpuCurrentTemperature`,
`PchCurrentTemperature` and `GpuCurrentTemperature` next to `WMI sensor 1/3/4/5 temperature`: that confirms which
fan-table sensor is the PCH.

## Phase 3: undervolt and GPU tuning

Phase 3 adds two tabs to Fans + Power: **GPU** (NVIDIA clock offsets, clock limit) and **Advanced** (Intel undervolt).
Both are per mode, like the fan curve, and write only after you tick their Apply box. Log lines to look for:
`HW WRITE target=uv.core wrote=-20 mV read=-20 match`, `UNDERVOLT TRIAL ...`, `... confirmed (persistent)`,
`HW WRITE target=gpu.offsets wrote=core 100 MHz, memory 200 MHz read=core 100 MHz, memory 200 MHz match`,
`nvidia-smi -lgc 0,1500: exit 0`, `PROBE UndervoltLock: ...`, `PROBE NvapiRange: ...`.

Undervolting can crash the laptop if a value is too low. Every new value goes through a **30-second trial**: a crash
flag file (`%AppData%\LegionMarshal\undervolt-trial.txt`) is written before the MSR write and deleted after 30 s
without a crash. If the app starts and finds the flag, it resets to stock, unticks Apply for that mode and tells you.
Stay at -10 to -30 mV for this test round; nothing here needs a big undervolt.

### Before you start

1. Quit Legion Marshal (tray → Quit) and LLT, then `dotnet build -c Release`, then start
   `src\LegionMarshal.App\bin\Release\net9.0-windows10.0.26100.0\win-x64\LegionMarshal.exe`.
2. Charger connected, GPU mode **Standard** or **Optimized** (not Eco) unless a step says otherwise.
3. Optional: HWiNFO (sensors only) to watch core VID / GPU clock.
4. Keep the log open: `Get-Content "$env:APPDATA\LegionMarshal\log.txt" -Wait -Tail 20`

### T3.1 Start changes nothing, tabs appear

Start the app and open **Fans + Power**.

**Expected:** no `uv.` or `gpu.` `HW WRITE` lines. The left column has three buttons at the top: **CPU** (the power
limits, as before), **GPU** and **Advanced**. GPU shows "RTX 5070 Laptop GPU" with Core Clock Offset (-500…+500 MHz),
Memory Clock Offset (-1000…+1000 MHz) and Core Clock Limit ("Default"), all at 0 / Default. Advanced shows
"Undervolting (Ultra 7 255HX)", a red warning, two sliders (CPU Core, CPU Cache) that are **greyed out**, a greyed
"Apply Undervolt", the line "Run the lock probe once before the first undervolt..." and the buttons Reset to stock /
Run lock probe.

### T3.2 Diagnostics before the probe

Click **Diagnostics**. **Expected:** a section "Undervolt (Intel OC mailbox via PawnIO, read-only)" with
`PawnIO IntelMSR: Ok: IntelMSR module loaded (5292 bytes)` and lines for `MSR 0x150` and `MSR 0x198 VID`.
If it says `ModuleRejected` or `AccessDenied`, stop here and paste the section. There is also "GPU tuning profiles".

### T3.3 Lock probe (answers the open question in PLAN.md)

Let the laptop idle. Advanced → **Run lock probe** (or Probes... → "Intel undervolt lock"). About 5 s.

**Expected:** a result box with `unlocked`, `locked` or `inconclusive` and details: a read of each voltage plane, the
0 mV write + read-back, the -10 mV write + read-back, and VID at 0 and -10 mV. The log ends with
`PROBE UndervoltLock: restored core 0 mV, cache 0 mV`.
- `unlocked`: the sliders and Apply Undervolt become active.
- `locked`: the Advanced tab stays, with the sliders disabled and a hint. On the 16IAX10, turn on **Legion Optimization** in the
  BIOS (F2 at start), restart, and run the probe again.
- **Please paste the whole result box** (or the `PROBE UndervoltLock` log line) either way.

### T3.4 First undervolt (only if unlocked)

1. Main window: select **Balanced**. Fans + Power → Advanced.
2. Move CPU Core and CPU Cache to **-20 mV**, tick **Apply Undervolt**.

**Expected:** within a second: `UNDERVOLT TRIAL core -20 mV, cache -20 mV in Balanced: crash flag written`, then
`HW WRITE target=uv.core wrote=-20 mV read=-20 match` and the same for `uv.cache`. The status under the box counts
down ("becomes persistent in 29 s"). After 30 s: log `... ran 30 s without a crash: confirmed (persistent)`, status
"Confirmed for Balanced (ran 30 s without a crash): core -20 mV, cache -20 mV". The file `undervolt-trial.txt` exists
only during the countdown. Optional: HWiNFO's core VID at the same clock is about 20 mV lower than before.

### T3.5 Crash recovery (simulated, no real crash)

1. Still in Balanced, move both sliders to **-25 mV**. A new countdown starts.
2. Within 30 s, kill the app from an **admin** PowerShell: `Stop-Process -Name LegionMarshal -Force`
3. Start the app again.

**Expected:** a warning box "The last session ended within 30 seconds of applying an undervolt (core -25 mV, cache
-25 mV, Balanced)…", a tray balloon, and in the log `UNDERVOLT CRASH RECOVERY ...` followed by
`HW WRITE target=uv.core wrote=0 mV read=0 match` (and cache). Advanced (Balanced): Apply Undervolt unticked, sliders
at **-20 mV** (the last confirmed value).

### T3.6 Quit during the trial is not a crash

Tick Apply again (Balanced, -20 mV is confirmed, so no trial). Move to -25 mV and **Quit** (tray → Quit) within 30 s.
**Expected:** log `Undervolt trial ... interrupted by Quit: not confirmed, crash flag cleared`. Start again: no warning
box; the app writes -25 mV again at start as a new trial (`UNDERVOLT TRIAL` at startup) and confirms it after 30 s.

### T3.7 Per mode

1. Turbo: Advanced → -30 / -30, Apply ticked. Silent: Apply unticked.
2. Switch Turbo → Silent → Turbo (main window, then once with Fn+Q).

**Expected:** each switch logs `Undervolt <mode> (mode change): ...`: Silent writes `0 mV` on both planes, Turbo
writes -30 (trial the first time, confirmed afterwards, so no second trial).

### T3.8 Sleep and AC

1. With Turbo -30 active, sleep the laptop, wake it after a minute.
   **Expected:** about 12 s after waking: `Undervolt verified after resume: core -30 mV, cache -30 mV`, or
   `Undervolt lost after resume ... Writing again` followed by `HW WRITE ... match` (tell me which one).
2. Unplug the charger, plug it back. **Expected:** `Undervolt verified after power source change` each time.

### T3.9 Reset to stock

Advanced → **Reset to stock**. **Expected:** `HW WRITE target=uv.core wrote=0 mV read=0 match` (and cache), status
"Stock voltages written...", Apply Undervolt unticked (check Turbo and Balanced in the combo).

### T3.10 NVIDIA ranges probe and GPU clocks

1. Probes... → **NVIDIA clock offset ranges (read-only)**. **Expected:** `core -1000..1000 MHz, memory -1000..3000 MHz`
   (the values your 12-11 diagnostics showed). Paste it if different.
2. Turbo → GPU tab: Core +100, Memory +200, tick **Apply GPU Clocks**.
   **Expected:** `GPU clocks Turbo (GPU tab): core +100 MHz, memory +200 MHz, max clock default` and
   `HW WRITE target=gpu.offsets wrote=core 100 MHz, memory 200 MHz read=core 100 MHz, memory 200 MHz match`.
   Under a game / benchmark the GPU clock runs about 100 MHz higher at the same voltage (HWiNFO).
3. Core Clock Limit → 1500 MHz. **Expected:** `nvidia-smi -lgc 0,1500: exit 0 ...` and a `gpu.max_clock` line. Its
   read-back uses G-Helper's reading of the NVAPI boost lock and may say MISMATCH: please paste that line. Under load
   the GPU clock stays at or below 1500 MHz.
4. Drag the limit to the far right ("Default"). **Expected:** `nvidia-smi -rgc: exit 0`.
5. Switch to Silent (GPU Apply unticked there). **Expected:** offsets written back to 0 (`wrote=core 0 MHz, memory 0 MHz`).

### T3.11 Eco never touches the dGPU

1. Switch back to Turbo (its offsets are written again), then switch the GPU mode to **Eco**.
2. Open Fans + Power. **Expected:** no GPU button. Switch performance mode to Silent, then back to Turbo: log
   `GPU clocks for Silent (mode change) deferred: dGPU is off (Eco or disconnected)` once; no NVAPI lines.
3. Switch the GPU mode back to Standard / Optimized. **Expected:** `dGPU connected`, then a few seconds later either
   `GPU offsets verified after dGPU connected` or `GPU offsets lost after dGPU connected ... Writing again` followed by
   `HW WRITE target=gpu.offsets ... match` (tell me which).

### T3.12 Factory Defaults and Reset all

Factory Defaults (in Turbo) also resets Turbo's GPU clocks and undervolt (sliders 0, both Apply boxes unticked, stock
written). Reset all profiles does the same for every mode.

### T3.13 Diagnostics

Click Diagnostics and paste the report back. New sections: "Undervolt (Intel OC mailbox via PawnIO, read-only)" (CPU,
lock probe result and details, per-mode values, crash flag, MSR 0x150 / 0x198) and "GPU tuning profiles".

## Phase 4: automations

Automations live in **Extra → Automations**: one rule plugged in, one on battery. Everything starts as "Don't change",
except the refresh rate, which shows what the screen's Auto button does. Before you start: quit LLT and the running
Legion Marshal, then `dotnet build -c Release`.

### T4.1 Start applies the saved curve

1. In Turbo with "Apply" ticked for fans or limits: Quit, start the app again.
   **Expected:** log lines for Turbo's curve / limits with reason `startup`, each read back as a match.
2. In a mode with nothing ticked: Quit, start. **Expected:** no fan or limit writes.

### T4.2 Power source rules

1. Performance mode: Plugged in = Turbo, On battery = Silent. GPU mode on battery = Eco (save your work first: apps on the
   dGPU are affected). Refresh rate: Highest / 60Hz.
2. Unplug, wait 5 s. **Expected:** log order mode, GPU, screen; the window shows Silent, Eco, 60Hz.
3. Plug in. **Expected:** Turbo and 165Hz. The GPU stays in Eco unless "Plugged in" has a GPU rule too.
4. Unplug and plug in within a second. **Expected:** at most one round of changes, for the final state.
5. Performance mode = Last used on both: pick Balanced on battery, plug in, unplug. **Expected:** Balanced is back.
6. With the GPU in Ultimate: **expected** no GPU change from the rule.

### T4.3 Games

1. While a game runs, Plugged in = Turbo. Switch to Balanced, start a game Windows knows.
   **Expected:** log `Game started`, then Turbo. Quit the game: `Game ended`, back to Balanced.
2. Start it again and pick Silent by hand while playing. **Expected:** Silent stays, also after the game ends.
3. Unplug while playing. **Expected:** the battery game rule, or the mode from before if there is none.
4. Note any game that isn't detected, and any other program that is.

### T4.4 Fn+Q with custom profiles

With "Fn+Q also applies custom fans and power limits" ticked and a custom curve on Silent and Turbo:

1. Press Fn+Q once, wait 2 s, repeat. **Expected:** Silent, Balanced, Turbo, Silent. About a second after a press into a
   custom profile the power LED changes to Custom's colour and the log shows `Fn+Q: firmware ... -> ...`.
2. Press it three times quickly. **Expected:** one write, for the last mode.
3. Untick the box. **Expected:** the plain firmware modes, no extra write.

### T4.5 Sleep and monitors

1. In Turbo with a custom curve: sleep for a minute, wake, wait 15 s. **Expected:** log `After resume: ...` with `Rewrite` or
   `SelectAgain`, curve and limits read back, undervolt verified; the window never drops to Balanced.
2. Press Fn+Q right after waking. **Expected:** the app ends up showing the mode the firmware is in.
3. Plug in an external monitor. **Expected:** `Monitors changed: ...`; the panel's Auto rate is restored if Windows changed it.
4. Change the rate in Windows' display settings. **Expected:** the app follows and doesn't change it back.

### T4.6 Undervolt lock notice (only if it happens again)

If the BIOS lost Legion Optimization: **expected** one tray message, one `UNDERVOLT LOCKED` log line, and a hint in Advanced.
After turning it on again, restart, start the app and run the lock probe once.

## Phase 5: keyboard lighting

Effect and colour are in the main window under **Laptop Keyboard**, the rest in **Extra → Keyboard**. The keyboard stores six
profiles (Fn+Space); an effect you pick replaces the one in the current profile. Every write logs a `keyboard.` line.

### T5.1 Start changes nothing

1. Start the app. **Expected:** the light stays as it was, and the window shows the current effect and colour.
2. Press Fn+Space through all profiles with the window open. **Expected:** the window follows. In profile 6 it shows **Off**.
   If the window doesn't follow, reopen it and note whether the log has `Fn key event` lines.

### T5.2 Effect, colour, brightness

1. In profile 5 pick **Color** and choose red. **Expected:** the whole keyboard turns red, with no dark zone (look right of
   the middle, where LLT misses one). Log: `keyboard.effect (profile 5) ... match`.
2. Breathe, then speed Slow and Fast. Rainbow wave, then both directions.
3. Drag the brightness slider from 9 to 0 and back.
4. Fn+Space to profile 6 (off), then pick Static. **Expected:** the app switches to the last lit profile. Profile 6 stays off.

### T5.3 Which effects does this keyboard play?

Try all 12 effects. For Ripple and Typing press some keys; for the Audio effects play music. Note the ones that do nothing.

### T5.4 Off on battery

1. Tick **Keyboard light off on battery**, unplug. **Expected:** the light goes off. Plug in: the same brightness is back.
2. Unplug and turn the light on with the slider or Fn key. **Expected:** it stays on until you plug in and unplug again.
3. Unplug (light off) and Quit the app. **Expected:** the light comes back.

### T5.5 Off while asleep

Tick **Keyboard light off while asleep**, sleep for a minute, wake. **Expected:** dark while asleep; the brightness is back within
a few seconds of waking (log: `Keyboard light (going to sleep)` and `(resume)`).
