using LegionMarshal.Core.Config;
using LegionMarshal.Core.Logging;
using LenovoLegionToolkit.Lib.Listeners;

namespace LegionMarshal.Core.Services;

/// <summary>
/// A user-chosen Fn combination that opens the window. Windows never sees Fn itself: only the combinations the
/// firmware reports (LENOVO_UTILITY_EVENT, a numeric code per key) can be used, so the key is learned by pressing it.
/// </summary>
public sealed class OpenKeyService
{
    private readonly object _lock = new();
    private TaskCompletionSource<int>? _learning;
    private long _lastPress;

    /// <summary>The chosen key was pressed (thread-pool thread).</summary>
    public event EventHandler? Pressed;

    public OpenKeyService(SpecialKeyListener listener)
    {
        listener.Changed += (_, e) => OnKey(e.RawValue);
    }

    /// <summary>Firmware code of the chosen key, or null if none is set.</summary>
    public int? Code => AppConfig.Exists(ConfigKeys.OpenKey) ? AppConfig.Get(ConfigKeys.OpenKey) : null;

    public static string Describe(int code) => code switch
    {
        42 => "Fn+N",
        1 => "Fn+F9",
        16 or 0x0041002A => "Fn+R",
        4 or 45 => "Fn+PrtSc",
        _ => $"Fn key (code {code})",
    };

    /// <summary>Waits for the next Fn key the firmware reports and saves it. Null if none arrived in time.</summary>
    public async Task<int?> LearnAsync(TimeSpan timeout)
    {
        var source = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (_lock)
        {
            _learning?.TrySetCanceled();
            _learning = source;
        }

        try
        {
            var code = await source.Task.WaitAsync(timeout).ConfigureAwait(false);
            AppConfig.Set(ConfigKeys.OpenKey, code);
            Logger.WriteLine($"Open key set: {Describe(code)}");
            return code;
        }
        catch (TimeoutException)
        {
            Logger.WriteLine("Open shortcut: nothing usable was pressed");
            return null;
        }
        catch (OperationCanceledException)
        {
            return null; // cancelled, or a normal shortcut was typed
        }
        finally
        {
            lock (_lock)
            {
                if (_learning == source) _learning = null;
            }
        }
    }

    /// <summary>Ends a running <see cref="LearnAsync"/>, which then returns null.</summary>
    public void CancelLearning()
    {
        lock (_lock) _learning?.TrySetCanceled();
    }

    public void Clear()
    {
        if (Code is null) return;
        AppConfig.Remove(ConfigKeys.OpenKey);
        Logger.WriteLine("Open key cleared");
    }

    private void OnKey(int code)
    {
        Logger.WriteLine($"Fn key event: code {code}");
        lock (_lock)
        {
            if (_learning is { } learning && learning.TrySetResult(code)) return;
        }

        if (code != Code) return;
        var now = Environment.TickCount64;
        if (now - Interlocked.Exchange(ref _lastPress, now) < 400) return;
        Pressed?.Invoke(this, EventArgs.Empty);
    }
}
