using LegionMarshal.Core.Logging;
using LegionMarshal.Core.Util;
using LenovoLegionToolkit.Lib;
using LenovoLegionToolkit.Lib.Features;
using LenovoLegionToolkit.Lib.Features.FlipToStart;
using LenovoLegionToolkit.Lib.Features.InstantBoot;
using LenovoLegionToolkit.Lib.Features.WhiteKeyboardBacklight;

namespace LegionMarshal.Core.Services;

/// <summary>
/// The Extra window's device toggles (Fn Lock, Win key, touchpad, Always-On USB, Instant Boot, Flip to Start,
/// white keyboard backlight), each over its LLT feature. Values travel as LLT enum names so the UI stays LLT-free.
/// </summary>
public sealed class TogglesService
{
    private interface IAdapter
    {
        Task<bool> IsSupportedAsync();
        Task<string[]> GetAllAsync();
        Task<string> GetAsync();
        Task SetAsync(string value);
    }

    private sealed class Adapter<T>(IFeature<T> feature) : IAdapter where T : struct, Enum
    {
        public Task<bool> IsSupportedAsync() => feature.IsSupportedAsync();
        public async Task<string[]> GetAllAsync() => (await feature.GetAllStatesAsync().ConfigureAwait(false)).Select(s => s.ToString()).ToArray();
        public async Task<string> GetAsync() => (await feature.GetStateAsync().ConfigureAwait(false)).ToString();
        public Task SetAsync(string value) => feature.SetStateAsync(Enum.Parse<T>(value));
    }

    private readonly Dictionary<ToggleId, IAdapter> _adapters;

    public TogglesService(FnLockFeature fnLock, WinKeyFeature winKey, TouchpadLockFeature touchpad,
        AlwaysOnUSBFeature alwaysOnUsb, InstantBootFeature instantBoot, FlipToStartFeature flipToStart,
        WhiteKeyboardBacklightFeature whiteBacklight, OneLevelWhiteKeyboardBacklightFeature oneLevelBacklight)
    {
        _adapters = new Dictionary<ToggleId, IAdapter>
        {
            [ToggleId.FnLock] = new Adapter<FnLockState>(fnLock),
            [ToggleId.WinKeyLock] = new Adapter<WinKeyState>(winKey),
            [ToggleId.TouchpadLock] = new Adapter<TouchpadLockState>(touchpad),
            [ToggleId.AlwaysOnUsb] = new Adapter<AlwaysOnUSBState>(alwaysOnUsb),
            [ToggleId.InstantBoot] = new Adapter<InstantBootState>(instantBoot),
            [ToggleId.FlipToStart] = new Adapter<FlipToStartState>(flipToStart),
            [ToggleId.WhiteBacklight] = new Adapter<WhiteKeyboardBacklightState>(whiteBacklight),
            [ToggleId.OneLevelWhiteBacklight] = new Adapter<OneLevelWhiteKeyboardBacklightState>(oneLevelBacklight),
        };
    }

    /// <summary>Reads options and current value. Null if the read fails (e.g. not elevated) or the toggle is unsupported.</summary>
    public async Task<DeviceToggleState?> GetAsync(ToggleId id)
    {
        var adapter = _adapters[id];
        var (ok, state, error) = await AsyncHelpers.TryWithErrorAsync($"Toggle.Get {id}", async () =>
        {
            var all = await adapter.GetAllAsync().ConfigureAwait(false);
            var current = await adapter.GetAsync().ConfigureAwait(false);
            return new DeviceToggleState(id, all, all.Select(ModeMapping.ToggleLabel).ToArray(), Array.IndexOf(all, current));
        }).ConfigureAwait(false);

        if (ok) return state;
        Logger.WriteLine($"Toggle {id} read failed: {error}");
        return null;
    }

    public async Task<bool> SetAsync(ToggleId id, string value)
    {
        var adapter = _adapters[id];
        try
        {
            await AsyncHelpers.RunAsync($"Toggle.Set {id}={value}", () => HardwareWriteLog.WriteAndVerifyAsync(
                $"toggle.{id}", value,
                () => adapter.SetAsync(value),
                adapter.GetAsync,
                v => v == value)).ConfigureAwait(false);
            return true;
        }
        catch (Exception ex)
        {
            Logger.WriteLine($"Set {id}={value} failed: {ex.GetType().Name}: {ex.Message}");
            return false;
        }
    }

    /// <summary>For diagnostics: every toggle with support flag, value and options.</summary>
    public async Task<IReadOnlyList<string>> DescribeAllAsync()
    {
        var lines = new List<string>();
        foreach (var id in _adapters.Keys)
        {
            var supported = await AsyncHelpers.TryAsync($"Toggle.IsSupported {id}", _adapters[id].IsSupportedAsync, false).ConfigureAwait(false);
            if (!supported)
            {
                lines.Add($"{id}: not supported");
                continue;
            }
            var state = await GetAsync(id).ConfigureAwait(false);
            lines.Add(state is null
                ? $"{id}: <read failed>"
                : $"{id}: {(state.Index >= 0 ? state.Values[state.Index] : "?")} (options: {string.Join(", ", state.Values)})");
        }
        return lines;
    }
}
