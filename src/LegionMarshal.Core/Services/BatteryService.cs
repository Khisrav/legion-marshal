using LegionMarshal.Core.Logging;
using LegionMarshal.Core.Util;
using LenovoLegionToolkit.Lib;
using LenovoLegionToolkit.Lib.Features;
using LenovoLegionToolkit.Lib.System;

namespace LegionMarshal.Core.Services;

/// <summary>Battery charge mode (Conservation / Normal / Rapid Charge, <see cref="BatteryFeature"/>) and charge rate.</summary>
public sealed class BatteryService(BatteryFeature feature)
{
    public async Task<BatteryChargeMode?> GetModeAsync()
    {
        var (ok, state, error) = await AsyncHelpers.TryWithErrorAsync("Battery.GetState", feature.GetStateAsync).ConfigureAwait(false);
        if (ok) return ModeMapping.FromLenovo(state);
        Logger.WriteLine($"Battery mode read failed: {error}");
        return null;
    }

    public async Task<bool> SetModeAsync(BatteryChargeMode mode)
    {
        var target = ModeMapping.ToLenovo(mode);
        try
        {
            await AsyncHelpers.RunAsync($"SetBatteryMode {mode}", () => HardwareWriteLog.WriteAndVerifyAsync(
                "battery_mode", target,
                () => feature.SetStateAsync(target),
                feature.GetStateAsync,
                s => s == target)).ConfigureAwait(false);
            return true;
        }
        catch (Exception ex)
        {
            Logger.WriteLine($"Set battery mode {mode} failed: {ex.GetType().Name}: {ex.Message}");
            return false;
        }
    }

    /// <summary>Charge % and rate from Windows' battery driver (IOCTL, no admin needed). Fast; call off the UI thread anyway.</summary>
    public static BatteryStatus ReadStatus()
    {
        var onAc = PowerSourceService.ReadOnAc();
        try
        {
            var b = Battery.GetBatteryInformation();
            return new BatteryStatus(b.BatteryPercentage is >= 0 and <= 100 ? b.BatteryPercentage : null,
                ToWatts(b.DischargeRate), onAc);
        }
        catch (Exception ex)
        {
            Logger.WriteLine($"Battery status read failed: {ex.Message}");
            return BatteryStatus.Unknown with { OnAc = onAc };
        }
    }

    /// <summary>BATTERY_STATUS.Rate in mW (positive = charging) to W; 0x80000000 means unknown.</summary>
    internal static double? ToWatts(int rateMilliwatts) =>
        rateMilliwatts == int.MinValue ? null : Math.Round(rateMilliwatts / 1000.0, 1);
}
