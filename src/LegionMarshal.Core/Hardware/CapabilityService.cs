using System.Diagnostics;
using LegionMarshal.Core.Logging;
using LegionMarshal.Core.Util;
using LenovoLegionToolkit.Lib;
using LenovoLegionToolkit.Lib.Controllers;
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

namespace LegionMarshal.Core.Hardware;

/// <summary>
/// Startup compatibility check. Asks every LLT feature whether this machine supports it,
/// each call on the thread pool with a timeout. Read-only: nothing is written to the hardware.
/// </summary>
public sealed class CapabilityService
{
    private static readonly TimeSpan CheckTimeout = TimeSpan.FromSeconds(6);

    public CapabilitySnapshot Current { get; private set; } = CapabilitySnapshot.Empty;

    public async Task<CapabilitySnapshot> RefreshAsync()
    {
        var sw = Stopwatch.StartNew();

        var isLenovo = await AsyncHelpers.TryAsync("Compatibility.CheckBasic",
            Compatibility.CheckBasicCompatibilityAsync, false).ConfigureAwait(false);

        var (device, mi) = await ReadDeviceAsync().ConfigureAwait(false);

        var checks = new Dictionary<Capability, Func<Task<bool>>>
        {
            [Capability.PowerMode] = () => IoCContainer.Resolve<PowerModeFeature>().IsSupportedAsync(),
            [Capability.CustomMode] = () => Task.FromResult(mi?.Properties.SupportsGodMode ?? false),
            [Capability.ExtremeMode] = () => Task.FromResult(mi?.Properties.SupportsExtremeMode ?? false),
            [Capability.GpuMode] = () => IoCContainer.Resolve<HybridModeFeature>().IsSupportedAsync(),
            [Capability.RefreshRate] = () => IoCContainer.Resolve<RefreshRateFeature>().IsSupportedAsync(),
            [Capability.OverDrive] = () => IoCContainer.Resolve<OverDriveFeature>().IsSupportedAsync(),
            [Capability.BatteryMode] = () => IoCContainer.Resolve<BatteryFeature>().IsSupportedAsync(),
            [Capability.FnLock] = () => IoCContainer.Resolve<FnLockFeature>().IsSupportedAsync(),
            [Capability.WinKeyLock] = () => IoCContainer.Resolve<WinKeyFeature>().IsSupportedAsync(),
            [Capability.TouchpadLock] = () => IoCContainer.Resolve<TouchpadLockFeature>().IsSupportedAsync(),
            [Capability.AlwaysOnUsb] = () => IoCContainer.Resolve<AlwaysOnUSBFeature>().IsSupportedAsync(),
            [Capability.InstantBoot] = () => IoCContainer.Resolve<InstantBootFeature>().IsSupportedAsync(),
            [Capability.FlipToStart] = () => IoCContainer.Resolve<FlipToStartFeature>().IsSupportedAsync(),
            [Capability.WhiteKeyboardBacklight] = () => IoCContainer.Resolve<WhiteKeyboardBacklightFeature>().IsSupportedAsync(),
            [Capability.OneLevelWhiteKeyboardBacklight] = () => IoCContainer.Resolve<OneLevelWhiteKeyboardBacklightFeature>().IsSupportedAsync(),
            [Capability.RgbKeyboard] = () => IoCContainer.Resolve<RGBKeyboardBacklightController>().IsSupportedAsync(),
            [Capability.SpectrumKeyboard] = () => IoCContainer.Resolve<SpectrumKeyboardBacklightController>().IsSupportedAsync(),
            [Capability.Sensors] = HasSensorsAsync,
            [Capability.NvidiaGpu] = () => Task.FromResult(HasNvidiaGpu()),
            [Capability.PawnIO] = () => Task.FromResult(PawnIOHelper.IsPawnIOInstalled()),
        };

        var results = await Task.WhenAll(checks.Select(async kv =>
        {
            var (ok, value, error) = await AsyncHelpers.TryWithErrorAsync($"IsSupported {kv.Key}", kv.Value, CheckTimeout).ConfigureAwait(false);
            return (kv.Key, Supported: ok && value, Error: error);
        })).ConfigureAwait(false);

        var snapshot = new CapabilitySnapshot
        {
            IsLenovoGamingDevice = isLenovo,
            Device = device,
            Supported = results.ToDictionary(r => r.Key, r => r.Supported),
            Errors = results.Where(r => r.Error is not null).ToDictionary(r => r.Key, r => r.Error!),
        };

        Current = snapshot;

        Logger.WriteLine($"Device: {device.Vendor} {device.Model} ({device.MachineType}), BIOS {device.Bios}, gen {device.Generation}, God Mode v{device.GodModeVersion}");
        Logger.WriteLine("Supported: " + string.Join(", ", snapshot.Supported.Where(s => s.Value).Select(s => s.Key)));
        Logger.WriteLine("Not supported: " + string.Join(", ", snapshot.Supported.Where(s => !s.Value).Select(s => s.Key)));
        foreach (var (cap, err) in snapshot.Errors)
            Logger.WriteLine($"Capability check error {cap}: {err}");
        Logger.WriteLine($"Compatibility check took {sw.ElapsedMilliseconds} ms");

        return snapshot;
    }

    private static async Task<(DeviceInfo, MachineInformation?)> ReadDeviceAsync()
    {
        var (ok, mi, error) = await AsyncHelpers.TryWithErrorAsync("GetMachineInformation",
            Compatibility.GetMachineInformationAsync, TimeSpan.FromSeconds(15)).ConfigureAwait(false);

        if (!ok)
        {
            Logger.WriteLine($"Machine information unavailable: {error}");
            return (DeviceInfo.Unknown, null);
        }

        var p = mi.Properties;
        var godModeVersion = p.SupportsGodModeV4 ? 4 : p.SupportsGodModeV3 ? 3 : p.SupportsGodModeV2 ? 2 : p.SupportsGodModeV1 ? 1 : 0;

        var device = new DeviceInfo(
            mi.Vendor ?? "",
            mi.MachineType ?? "",
            mi.Model ?? "",
            mi.BiosVersionRaw ?? "",
            mi.Generation,
            mi.LegionSeries.ToString(),
            string.Join(", ", mi.SupportedPowerModes ?? []),
            mi.SmartFanVersion,
            mi.LegionZoneVersion,
            godModeVersion);

        return (device, mi);
    }

    /// <summary>The EC answers at once; LLT's own check also queries the dGPU and ran into the 6 s limit at logon.</summary>
    private static async Task<bool> HasSensorsAsync() =>
        await WMI.LenovoOtherMethod.GetFeatureValueAsync(CapabilityID.CpuCurrentTemperature).ConfigureAwait(false) > 0
        || await IoCContainer.Resolve<SensorsController>().IsSupportedAsync().ConfigureAwait(false);

    internal static bool HasNvidiaGpu() => NvidiaGpu.GetGpu() is not null;
}
