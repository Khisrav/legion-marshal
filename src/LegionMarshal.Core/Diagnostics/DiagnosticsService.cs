using System.Diagnostics;
using System.Globalization;
using System.Management;
using System.Security.Principal;
using System.Text;
using LegionMarshal.Core.Config;
using LegionMarshal.Core.Hardware;
using LegionMarshal.Core.Logging;
using LegionMarshal.Core.Services;
using LenovoLegionToolkit.Lib;
using LenovoLegionToolkit.Lib.Controllers.GodMode;
using LenovoLegionToolkit.Lib.Controllers.Sensors;
using LenovoLegionToolkit.Lib.Features;
using LenovoLegionToolkit.Lib.Features.FlipToStart;
using LenovoLegionToolkit.Lib.Features.Hybrid;
using LenovoLegionToolkit.Lib.Features.InstantBoot;
using LenovoLegionToolkit.Lib.Features.OverDrive;
using LenovoLegionToolkit.Lib.Features.WhiteKeyboardBacklight;
using LenovoLegionToolkit.Lib.System;
using LenovoLegionToolkit.Lib.System.Management;
using LenovoLegionToolkit.Lib.Utils;
using Registry = Microsoft.Win32.Registry;
using NvAPIWrapper;
using NvAPIWrapper.Native;
using NvAPIWrapper.Native.GPU;

namespace LegionMarshal.Core.Diagnostics;

/// <summary>
/// Builds one plain-text report covering everything the app knows about the machine.
/// Strictly read-only: no WMI Set* methods, no MSR writes, no NVAPI writes.
/// Each section has its own timeout so one hung WMI call can't block the whole dump.
/// </summary>
public sealed class DiagnosticsService(
    CapabilityService capabilities,
    ConflictService conflicts,
    StartupService startup,
    PowerSourceService power,
    PowerModeService powerModes,
    GpuModeService gpuModes,
    ScreenService screenService,
    BatteryService batteryService,
    SensorService sensors,
    TogglesService toggles,
    Fans.FanControlService fans,
    Tuning.UndervoltService undervolt,
    Tuning.GpuTuningService gpuTuning,
    Automation.AutomationService automations,
    Lighting.LightingService lighting)
{
    private static readonly TimeSpan SectionTimeout = TimeSpan.FromSeconds(20);

    public async Task<string> WriteReportAsync()
    {
        var sw = Stopwatch.StartNew();
        Logger.WriteLine("Diagnostics: collecting...");

        // Dot decimals regardless of the Windows locale (flows into every section via the execution context).
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

        var sb = new StringBuilder();
        sb.AppendLine($"===== {AppInfo.Name} diagnostics =====");
        sb.AppendLine("Paste this whole file back when reporting a problem. It contains no passwords;");
        sb.AppendLine("the serial number is masked.");
        if (!IsElevated())
            sb.AppendLine("!! NOT ELEVATED: Lenovo WMI methods are denied without admin rights, so many values below are missing.");
        sb.AppendLine();

        await Section(sb, "App", AppSection).ConfigureAwait(false);
        await Section(sb, "Machine", MachineSection).ConfigureAwait(false);
        await Section(sb, "Capabilities (what the UI shows)", CapabilitySection).ConfigureAwait(false);
        await Section(sb, "Current state (read-only)", StateSection).ConfigureAwait(false);
        await Section(sb, "Main window state (Legion Marshal services, read-only)", ServicesSection).ConfigureAwait(false);
        await Section(sb, "Automations", part => { part.Append(automations.DiagnosticsText()); return Task.CompletedTask; }).ConfigureAwait(false);
        await Section(sb, "Fans + Power profiles, probes, safety guard", FansSection).ConfigureAwait(false);
        await Section(sb, "Power limits: LENOVO_CAPABILITY_DATA_01", PowerLimitSection).ConfigureAwait(false);
        await Section(sb, "God Mode defaults (LLT)", GodModeSection).ConfigureAwait(false);
        await Section(sb, "Capability flags: LENOVO_CAPABILITY_DATA_00 / DISCRETE_DATA", CapabilityDataSection).ConfigureAwait(false);
        await Section(sb, "Fan tables: LENOVO_FAN_TABLE_DATA", FanTableSection).ConfigureAwait(false);
        await Section(sb, "Sensors", SensorSection).ConfigureAwait(false);
        await Section(sb, "Battery", BatterySection).ConfigureAwait(false);
        await Section(sb, "NVIDIA / NVAPI", NvidiaSection).ConfigureAwait(false);
        await Section(sb, "PawnIO", PawnIOSection).ConfigureAwait(false);
        await Section(sb, "Undervolt (Intel OC mailbox via PawnIO, read-only)", UndervoltSection).ConfigureAwait(false);
        await Section(sb, "GPU tuning profiles (NVIDIA clocks)", GpuTuningSection).ConfigureAwait(false);
        await Section(sb, "Keyboard / HID", KeyboardSection).ConfigureAwait(false);
        await Section(sb, "Conflicting software", ConflictSection).ConfigureAwait(false);
        await Section(sb, "Autostart", StartupSection).ConfigureAwait(false);
        await Section(sb, "config.json", ConfigSection).ConfigureAwait(false);
        await Section(sb, "log.txt (last 150 lines)", LogSection).ConfigureAwait(false);

        sb.AppendLine($"===== end ({sw.ElapsedMilliseconds} ms) =====");

        Directory.CreateDirectory(Paths.DiagnosticsDir);
        var path = Path.Combine(Paths.DiagnosticsDir, $"diag_{DateTime.Now:yyyyMMdd_HHmmss}.txt");
        await File.WriteAllTextAsync(path, sb.ToString()).ConfigureAwait(false);
        Logger.WriteLine($"Diagnostics written to {path} ({sw.ElapsedMilliseconds} ms)");
        return path;
    }

    private static async Task Section(StringBuilder sb, string title, Func<StringBuilder, Task> body)
    {
        sb.AppendLine($"--- {title} ---");
        var part = new StringBuilder();
        try
        {
            var task = Task.Run(() => body(part));
            if (await Task.WhenAny(task, Task.Delay(SectionTimeout)).ConfigureAwait(false) != task)
                part.AppendLine($"!! section timed out after {SectionTimeout.TotalSeconds} s");
            else
                await task.ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            part.AppendLine($"!! section failed: {ex.GetType().Name}: {ex.Message}");
        }
        lock (part) sb.Append(part);
        sb.AppendLine();
    }

    private static async Task Line(StringBuilder sb, string label, Func<Task<object?>> read)
    {
        // Resolve the value before touching sb: AppendLine($"...{await x}") appends the label first,
        // so a throwing await would leave a half-written line behind.
        string text;
        try
        {
            var task = read();
            text = await Task.WhenAny(task, Task.Delay(TimeSpan.FromSeconds(6))).ConfigureAwait(false) != task
                ? "<timeout>"
                : Format(await task.ConfigureAwait(false));
        }
        catch (Exception ex)
        {
            text = $"<error {ex.GetType().Name}: {ex.Message}>";
        }
        sb.AppendLine($"{label}: {text}");
    }

    private static bool IsElevated()
    {
        using var identity = WindowsIdentity.GetCurrent();
        return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
    }

    private static string Format(object? value) => value switch
    {
        null => "<null>",
        string s => s,
        System.Collections.IEnumerable e => "[" + string.Join(", ", e.Cast<object?>().Select(Format)) + "]",
        _ => value.ToString() ?? "",
    };

    // ---------------------------------------------------------------------------------------

    private static Task AppSection(StringBuilder sb)
    {
        using var identity = WindowsIdentity.GetCurrent();
        var elevated = new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
        sb.AppendLine($"Version: {AppInfo.VersionString} ({AppInfo.Version})");
        sb.AppendLine($"Time: {DateTime.Now:yyyy-MM-dd HH:mm:ss zzz}");
        sb.AppendLine($"OS: {Environment.OSVersion} ({RuntimeInfo()})");
        sb.AppendLine($".NET: {Environment.Version}");
        sb.AppendLine($"Elevated: {elevated}");
        sb.AppendLine($"Exe: {AppInfo.ExecutablePath}");
        sb.AppendLine($"Data folder: {Paths.AppDataDir}");
        sb.AppendLine($"LLT library data folder: {Folders.AppData}");
        sb.AppendLine($"LLT trace logging: {Log.Instance.IsTraceEnabled}");
        return Task.CompletedTask;

        static string RuntimeInfo()
        {
            var build = Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion", "DisplayVersion", "")?.ToString();
            var ubr = Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion", "UBR", "")?.ToString();
            return $"{build}, UBR {ubr}";
        }
    }

    private static async Task MachineSection(StringBuilder sb)
    {
        var mi = await Compatibility.GetMachineInformationAsync().ConfigureAwait(false);
        sb.AppendLine($"Vendor: {mi.Vendor}");
        sb.AppendLine($"Machine type (MTM): {mi.MachineType}");
        sb.AppendLine($"Model: {mi.Model}");
        sb.AppendLine($"Serial: {Mask(mi.SerialNumber)}");
        sb.AppendLine($"BIOS: {mi.BiosVersionRaw} (parsed {mi.BiosVersion?.Prefix} {mi.BiosVersion?.Version})");
        sb.AppendLine($"Generation: {mi.Generation}, series: {mi.LegionSeries}");
        sb.AppendLine($"Supported power modes: {Format(mi.SupportedPowerModes)}");
        sb.AppendLine($"SmartFan version: {mi.SmartFanVersion}, LegionZone version: {mi.LegionZoneVersion}");
        sb.AppendLine($"Feature data source: {mi.Features.Source}");
        sb.AppendLine($"Feature capabilities: {Format(mi.Features.All.Select(c => $"{c}(0x{(uint)c:X8})"))}");
        sb.AppendLine("Properties:");
        foreach (var prop in mi.Properties.GetType().GetProperties())
            sb.AppendLine($"  {prop.Name} = {Format(prop.GetValue(mi.Properties))}");
        await Line(sb, "Basic compatibility (LENOVO_GAMEZONE_DATA present)", async () => await Compatibility.CheckBasicCompatibilityAsync().ConfigureAwait(false)).ConfigureAwait(false);
    }

    private Task CapabilitySection(StringBuilder sb)
    {
        var snap = capabilities.Current;
        sb.AppendLine($"Lenovo gaming device: {snap.IsLenovoGamingDevice}");
        foreach (var (cap, ok) in snap.Supported.OrderBy(kv => kv.Key))
            sb.AppendLine($"  {cap,-32} {(ok ? "supported" : "-")}{(snap.Errors.TryGetValue(cap, out var e) ? $"  (error: {e})" : "")}");
        return Task.CompletedTask;
    }

    /// <summary>What the main window and Extra window see, through the same services they use.</summary>
    private async Task ServicesSection(StringBuilder sb)
    {
        sb.AppendLine($"Power source: {(power.OnAc ? "AC" : "battery")} (last change this session: {power.LastChange?.ToString("HH:mm:ss") ?? "none"})");

        var mode = await powerModes.GetAsync().ConfigureAwait(false);
        var modes = await powerModes.GetAvailableAsync().ConfigureAwait(false);
        sb.AppendLine($"Performance mode: {mode?.ToString() ?? "<unreadable>"}   (buttons: {string.Join(", ", modes)})");

        sb.AppendLine($"  Allow Turbo/Extreme/Custom on battery: {powerModes.AllowAllModesOnBattery}");

        var gpu = await gpuModes.GetAsync().ConfigureAwait(false);
        var gpus = await gpuModes.GetAvailableAsync().ConfigureAwait(false);
        sb.AppendLine($"GPU mode: {gpu?.ToString() ?? "<unreadable>"}   (buttons: {string.Join(", ", gpus)}; pending after restart: {gpuModes.PendingAfterRestart?.ToString() ?? "-"})");

        var screen = await screenService.GetAsync(withOverdrive: true).ConfigureAwait(false);
        sb.AppendLine($"Screen: {screen.CurrentHz} Hz, rates [{string.Join(", ", screen.AvailableHz)}], low={screen.LowHz} max={screen.MaxHz}, " +
                      $"Auto={screen.Auto}, Overdrive={screen.Overdrive?.ToString() ?? "n/a"}");

        var batteryMode = await batteryService.GetModeAsync().ConfigureAwait(false);
        var status = BatteryService.ReadStatus();
        sb.AppendLine($"Battery mode: {batteryMode?.ToString() ?? "<unreadable>"}, charge {status.Percent?.ToString() ?? "?"}%, " +
                      $"rate {status.Watts?.ToString("0.0") ?? "?"} W, on AC {status.OnAc}");

        var reading = await sensors.ReadAsync().ConfigureAwait(false);
        sb.AppendLine($"Header sensors (source {sensors.SourceName}): CPU {reading.CpuTempC?.ToString() ?? "-"} C / {reading.CpuFanRpm?.ToString() ?? "-"} RPM, " +
                      $"GPU {reading.GpuTempC?.ToString() ?? "-"} C / {reading.GpuFanRpm?.ToString() ?? "-"} RPM, PCH {reading.PchTempC?.ToString() ?? "-"} C, mid fan {reading.MidFanRpm?.ToString() ?? "-"} RPM");

        sb.AppendLine("Extra window toggles:");
        foreach (var line in await toggles.DescribeAllAsync().ConfigureAwait(false))
            sb.AppendLine("  " + line);
    }

    private async Task FansSection(StringBuilder sb)
    {
        foreach (var kind in Enum.GetValues<Fans.ProbeKind>())
            sb.AppendLine($"Probe {kind}: {Fans.FanProbeService.LastResult(kind) ?? "not run"}");
        sb.AppendLine($"Virtual profile running as Custom: {powerModes.VirtualProfile?.ToString() ?? "-"}");
        sb.AppendLine($"Applied now: {(fans.Applied is { } a ? Fans.FanControlService.Describe(a) : "nothing beyond the firmware mode")}");
        sb.AppendLine($"Safety guard: {(fans.GuardWatching ? "watching" : "idle")}{(fans.GuardEngaged ? ", ENGAGED" : "")}");

        foreach (var f in await fans.GetFansAsync().ConfigureAwait(false))
            sb.AppendLine($"Chart {f.Name}: fan {f.FanId}, rpm [{string.Join(",", f.Rpm)}], steps " + string.Join("; ", f.Sensors.Select(s => $"{s.Name} (sensor {s.SensorId}) [{string.Join(",", s.Temps.Select(t => t?.ToString() ?? "-"))}]")));

        var ranges = await fans.GetRangesAsync().ConfigureAwait(false);
        foreach (var r in ranges)
            sb.AppendLine($"Limit {r.Name}: {r.Min}..{r.Max} step {r.Step} {r.Unit}, defaults {string.Join(" ", r.Defaults.Select(d => $"{d.Key}={d.Value}"))}");

        foreach (var mode in await powerModes.GetAvailableAsync().ConfigureAwait(false))
        {
            var p = await fans.LoadProfileAsync(mode).ConfigureAwait(false);
            var plan = Fans.FanProfiles.Plan(p, ranges);
            sb.AppendLine($"Profile {mode}: fans {(p.ApplyFans ? "on" : "off")} [{Fans.FanCurve.Format(p.Curve)}], limits {(p.ApplyPower ? "on" : "off")}, " +
                          $"native {p.UseNativeMode} -> {Fans.FanControlService.Describe(plan)}");
        }
    }

    private static async Task StateSection(StringBuilder sb)
    {
        await Feature(sb, "Power mode", IoCContainer.Resolve<PowerModeFeature>()).ConfigureAwait(false);
        await Line(sb, "Raw smart fan mode (GameZone)", async () => await WMI.LenovoGameZoneData.GetSmartFanModeAsync().ConfigureAwait(false)).ConfigureAwait(false);
        await Feature(sb, "GPU (hybrid) mode", IoCContainer.Resolve<HybridModeFeature>()).ConfigureAwait(false);
        await Feature(sb, "Battery mode", IoCContainer.Resolve<BatteryFeature>()).ConfigureAwait(false);
        await Feature(sb, "Refresh rate", IoCContainer.Resolve<RefreshRateFeature>()).ConfigureAwait(false);
        await Feature(sb, "OverDrive", IoCContainer.Resolve<OverDriveFeature>()).ConfigureAwait(false);
        await Feature(sb, "Fn Lock", IoCContainer.Resolve<FnLockFeature>()).ConfigureAwait(false);
        await Feature(sb, "Win key", IoCContainer.Resolve<WinKeyFeature>()).ConfigureAwait(false);
        await Feature(sb, "Touchpad lock", IoCContainer.Resolve<TouchpadLockFeature>()).ConfigureAwait(false);
        await Feature(sb, "Always-on USB", IoCContainer.Resolve<AlwaysOnUSBFeature>()).ConfigureAwait(false);
        await Feature(sb, "Instant boot", IoCContainer.Resolve<InstantBootFeature>()).ConfigureAwait(false);
        await Feature(sb, "Flip to start", IoCContainer.Resolve<FlipToStartFeature>()).ConfigureAwait(false);
        await Feature(sb, "White keyboard backlight", IoCContainer.Resolve<WhiteKeyboardBacklightFeature>()).ConfigureAwait(false);
        await Feature(sb, "One-level white backlight", IoCContainer.Resolve<OneLevelWhiteKeyboardBacklightFeature>()).ConfigureAwait(false);
    }

    private static async Task Feature<T>(StringBuilder sb, string name, IFeature<T> feature) where T : struct
    {
        try
        {
            var supported = await WithTimeout(feature.IsSupportedAsync()).ConfigureAwait(false);
            if (!supported)
            {
                sb.AppendLine($"{name}: not supported");
                return;
            }
            var state = await WithTimeout(feature.GetStateAsync()).ConfigureAwait(false);
            var all = await WithTimeout(feature.GetAllStatesAsync()).ConfigureAwait(false);
            sb.AppendLine($"{name}: {state}   (options: {Format(all)})");
        }
        catch (Exception ex)
        {
            sb.AppendLine($"{name}: <error {ex.GetType().Name}: {ex.Message}>");
        }
    }

    private static async Task<T> WithTimeout<T>(Task<T> task)
    {
        if (await Task.WhenAny(task, Task.Delay(TimeSpan.FromSeconds(6))).ConfigureAwait(false) != task)
            throw new TimeoutException("timeout after 6 s");
        return await task.ConfigureAwait(false);
    }

    private static async Task PowerLimitSection(StringBuilder sb)
    {
        var data = (await WMI.LenovoCapabilityData01.ReadAsync().ConfigureAwait(false)).ToArray();
        sb.AppendLine("Mode byte: 01 Quiet, 02 Balance, 03 Performance, E0 Extreme, FF Custom. Step 0 = fixed (not adjustable).");
        foreach (var group in data.GroupBy(d => (uint)d.Id & 0xFFFF00FF).OrderBy(g => g.Key))
        {
            var baseId = (CapabilityID)(group.Key | 0x0000FF00);
            var name = Enum.IsDefined(baseId) ? baseId.ToString() : "?";
            sb.AppendLine($"0x{group.Key | 0x0000FF00:X8} {name}");
            foreach (var d in group.OrderBy(d => ((uint)d.Id >> 8) & 0xFF))
                sb.AppendLine($"    mode {((uint)d.Id >> 8) & 0xFF:X2}: default={d.DefaultValue} min={d.Min} max={d.Max} step={d.Step}");
        }
    }

    private static async Task GodModeSection(StringBuilder sb)
    {
        var controller = IoCContainer.Resolve<GodModeController>();
        await Line(sb, "Minimum fan table (LLT validation)", async () => (await controller.GetMinimumFanTableAsync().ConfigureAwait(false)).GetTable()).ConfigureAwait(false);
        var defaults = await controller.GetDefaultsInOtherPowerModesAsync().ConfigureAwait(false);
        foreach (var (mode, d) in defaults)
        {
            sb.AppendLine($"{mode}:");
            foreach (var prop in d.GetType().GetProperties())
                sb.AppendLine($"    {prop.Name} = {Format(prop.GetValue(d) is FanTable ft ? ft.GetTable() : prop.GetValue(d))}");
        }
    }

    private static async Task CapabilityDataSection(StringBuilder sb)
    {
        var cap00 = await WMI.LenovoCapabilityData00.ReadAsync().ConfigureAwait(false);
        sb.AppendLine("DATA_00: " + string.Join(", ", cap00.Select(c => $"{(Enum.IsDefined(c) ? c.ToString() : "?")}(0x{(uint)c:X8})")));
        var discrete = await WMI.LenovoDiscreteData.ReadAsync().ConfigureAwait(false);
        foreach (var group in discrete.GroupBy(d => d.Id))
            sb.AppendLine($"DISCRETE 0x{(uint)group.Key:X8} {(Enum.IsDefined(group.Key) ? group.Key.ToString() : "?")}: {string.Join(", ", group.Select(g => g.Value))}");
    }

    private static async Task FanTableSection(StringBuilder sb)
    {
        var data = await WMI.LenovoFanTableData.ReadAsync().ConfigureAwait(false);
        sb.AppendLine("mode: 1 Quiet, 2 Balance, 3 Performance, 224 Extreme, 255 Custom. Temps of 127 = step unused by that sensor.");
        foreach (var d in data.OrderBy(d => d.mode).ThenBy(d => d.fanId).ThenBy(d => d.sensorId))
            sb.AppendLine($"mode={d.mode,3} fan={d.fanId} sensor={d.sensorId} rpm=[{string.Join(",", d.fanTableData)}] temps=[{string.Join(",", d.sensorTableData)}]");
    }

    private static async Task SensorSection(StringBuilder sb)
    {
        foreach (var sensorId in new[] { 1, 3, 4, 5 })
            await Line(sb, $"WMI sensor {sensorId} temperature", async () => await WMI.LenovoFanMethod.FanGetCurrentSensorTemperatureAsync(sensorId).ConfigureAwait(false)).ConfigureAwait(false);
        // Which fan-table sensor is which: compare these with the sensor readings above (expected 1 = PCH, 4 = CPU, 5 = GPU).
        foreach (var id in new[] { CapabilityID.CpuCurrentTemperature, CapabilityID.PchCurrentTemperature, CapabilityID.GpuCurrentTemperature })
            await Line(sb, $"Feature value {id} (0x{(uint)id:X8})", async () => await WMI.LenovoOtherMethod.GetFeatureValueAsync(id).ConfigureAwait(false)).ConfigureAwait(false);
        foreach (var fanId in new[] { 1, 2 })
            await Line(sb, $"WMI fan {fanId} speed (RPM)", async () => await WMI.LenovoFanMethod.FanGetCurrentFanSpeedAsync(fanId).ConfigureAwait(false)).ConfigureAwait(false);
        await Line(sb, "Fan full speed", async () => await WMI.LenovoFanMethod.FanGetFullSpeedAsync().ConfigureAwait(false)).ConfigureAwait(false);

        var sensors = IoCContainer.Resolve<SensorsController>();
        var controller = await sensors.GetControllerAsync().ConfigureAwait(false);
        sb.AppendLine($"LLT sensors controller: {controller?.GetType().Name ?? "<none>"}");
        if (controller is null) return;
        await sensors.PrepareAsync().ConfigureAwait(false);
        await Task.Delay(500).ConfigureAwait(false);
        await Line(sb, "LLT sensors", async () => await sensors.GetDataAsync().ConfigureAwait(false)).ConfigureAwait(false);
    }

    private static Task BatterySection(StringBuilder sb)
    {
        var b = Battery.GetBatteryInformation();
        sb.AppendLine($"Charge: {b.BatteryPercentage}%  charging={b.IsCharging}  rate={b.DischargeRate} mW (min {b.MinDischargeRate}, max {b.MaxDischargeRate})");
        sb.AppendLine($"Capacity: full {b.FullChargeCapacity} / design {b.DesignCapacity} mWh ({b.BatteryHealth}%), cycles {b.CycleCount}, temp {b.BatteryTemperatureC:0.0} C");
        sb.AppendLine($"Power line: {SystemInformation.PowerStatus.PowerLineStatus}");
        return Task.CompletedTask;
    }

    private static async Task NvidiaSection(StringBuilder sb)
    {
        await Line(sb, "GPU OC supported by firmware (GameZone)", async () => await WMI.LenovoGameZoneData.IsSupportGpuOCAsync().ConfigureAwait(false)).ConfigureAwait(false);

        var gpu = NvidiaGpu.GetGpu();
        if (gpu is null)
        {
            sb.AppendLine("No active NVIDIA GPU (Eco mode, or the dGPU is asleep / absent).");
            return;
        }

        sb.AppendLine($"GPU: {gpu.FullName}");
        sb.AppendLine($"Driver: {NVIDIA.DriverVersion} (branch {NVIDIA.DriverBranchVersion})");

        var states = GPUApi.GetPerformanceStates20(gpu.Handle);
        sb.AppendLine($"P-states editable: {states.IsEditable}");
        foreach (var (stateId, clocks) in states.Clocks)
        {
            foreach (var clock in clocks)
            {
                var delta = clock.FrequencyDeltaInkHz;
                sb.AppendLine($"  {stateId} {clock.DomainId}: delta={delta.DeltaValue / 1000} MHz range=[{delta.DeltaRange.Minimum / 1000} .. {delta.DeltaRange.Maximum / 1000}] MHz editable={clock.IsEditable}");
            }
        }
    }

    private static Task PawnIOSection(StringBuilder sb)
    {
        sb.AppendLine($"Installed: {PawnIOHelper.IsPawnIOInstalled()}");
        const string key = @"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\PawnIO";
        sb.AppendLine($"Version: {Registry.GetValue(key, "DisplayVersion", null) ?? "<unknown>"}");
        sb.AppendLine($"Location: {Registry.GetValue(key, "InstallLocation", null) ?? "<unknown>"}");
        sb.AppendLine("MSR module load test and mailbox state: see the Undervolt section.");
        return Task.CompletedTask;
    }

    private Task UndervoltSection(StringBuilder sb)
    {
        sb.Append(undervolt.DiagnosticsText());
        return Task.CompletedTask;
    }

    private Task GpuTuningSection(StringBuilder sb)
    {
        sb.Append(gpuTuning.DiagnosticsText());
        return Task.CompletedTask;
    }

    private async Task KeyboardSection(StringBuilder sb)
    {
        using var searcher = new ManagementObjectSearcher("root\\CIMV2",
            "SELECT DeviceID, Name FROM Win32_PnPEntity WHERE DeviceID LIKE 'HID\\\\VID_048D%'");
        var ids = searcher.Get().Cast<ManagementObject>()
            .Select(o => o["DeviceID"]?.ToString() ?? "")
            .Select(id => id.Split('\\').ElementAtOrDefault(1) ?? id)
            .Distinct()
            .OrderBy(s => s);
        foreach (var id in ids)
            sb.AppendLine($"ITE device: {id}");

        sb.Append(await lighting.DiagnosticsTextAsync().ConfigureAwait(false));

        // Only LLT's "get" requests: no effect, brightness or profile is changed.
        var spectrum = IoCContainer.Resolve<LenovoLegionToolkit.Lib.Controllers.SpectrumKeyboardBacklightController>();
        if (!await spectrum.IsSupportedAsync().ConfigureAwait(false)) return;
        await Line(sb, "Layout", async () =>
        {
            var (layout, keyboard, keys) = await spectrum.GetKeyboardLayoutAsync().ConfigureAwait(false);
            return $"{layout}, {keyboard}, {keys.Count} light codes: {string.Join(" ", keys.Order().Select(k => k.ToString("X2")))}";
        }).ConfigureAwait(false);

        // The current profile last: the keyboard's colour report follows the last profile asked for.
        var current = lighting.Last?.Profile ?? 6;
        foreach (var profile in Enumerable.Range(1, 6).OrderBy(p => p == current))
        {
            await Line(sb, $"Profile {profile}", async () =>
            {
                var effects = await Lighting.SpectrumBackend.ReadEffectsAsync(spectrum, profile).ConfigureAwait(false);
                return (effects.Length == 0 ? "no effects" : string.Join(" | ", effects.Select(e =>
                    $"{e.Type} speed={e.Speed} dir={e.Direction}/{e.ClockwiseDirection} colors=[{string.Join(" ", e.Colors.Select(c => $"{c.R:X2}{c.G:X2}{c.B:X2}"))}] keys={e.Keys.Length}")));
            }).ConfigureAwait(false);
        }

    }

    private async Task ConflictSection(StringBuilder sb)
    {
        foreach (var c in await conflicts.GetStatusAsync().ConfigureAwait(false))
            sb.AppendLine($"{c.Name}: {c.State}");
    }

    private Task StartupSection(StringBuilder sb)
    {
        sb.AppendLine($"Legion Marshal autostart task: {(startup.IsScheduled() ? "scheduled" : "not scheduled")}");
        foreach (var t in startup.FindOtherLegionTasks())
            sb.AppendLine($"Other task: {t}");
        return Task.CompletedTask;
    }

    private static Task ConfigSection(StringBuilder sb)
    {
        sb.AppendLine(AppConfig.Dump());
        return Task.CompletedTask;
    }

    private static Task LogSection(StringBuilder sb)
    {
        foreach (var line in Logger.Tail(150))
            sb.AppendLine(line);
        return Task.CompletedTask;
    }

    private static string Mask(string? serial) =>
        string.IsNullOrEmpty(serial) || serial.Length <= 4 ? "****" : new string('*', serial.Length - 4) + serial[^4..];
}
