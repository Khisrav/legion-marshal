using LegionMarshal.Core.Logging;
using LenovoLegionToolkit.Lib.Listeners;

namespace LegionMarshal.Core.Services;

/// <summary>
/// AC / battery state. Change notifications come from LLT's <see cref="PowerStateListener"/>; the state itself is
/// read from Windows (GetSystemPowerStatus), which needs no admin rights and no Lenovo WMI call.
/// </summary>
public sealed class PowerSourceService
{
    private readonly object _lock = new();
    private bool _onAc;

    /// <summary>Raised on a thread-pool thread with the new state (true = on AC). Only real changes are raised.</summary>
    public event EventHandler<bool>? Changed;

    public PowerSourceService(PowerStateListener listener)
    {
        _onAc = ReadOnAc();

        // Directly from Windows as well: LLT's listener reports Suspend only after its own suspend handling, which
        // already switched Custom to Balance. This handler runs while LLT's is still awaiting its first WMI call.
        Microsoft.Win32.SystemEvents.PowerModeChanged += (_, e) =>
        {
            if (e.Mode == Microsoft.Win32.PowerModes.Suspend) MarkSleeping();
            // Before LLT's resume handling restores Custom: those mode events are not the user's either.
            if (e.Mode == Microsoft.Win32.PowerModes.Resume) _transitionUntil = DateTime.Now + SleepTransition;
        };

        listener.Changed += (_, e) =>
        {
            Check();
            if (e.PowerStateEvent == LenovoLegionToolkit.Lib.PowerStateEvent.Suspend) MarkSleeping();
            if (e.PowerStateEvent == LenovoLegionToolkit.Lib.PowerStateEvent.Resume)
            {
                _sleeping = false;
                _transitionUntil = DateTime.Now + SleepTransition;
                Logger.WriteLine("Resumed from sleep");
                try { Resumed?.Invoke(this, EventArgs.Empty); }
                catch (Exception ex) { Logger.Error("Resume handler", ex); }
            }
        };
    }

    /// <summary>Raised once per sleep, on Windows' event thread: handlers must finish within about a second.</summary>
    public event EventHandler? Suspending;

    /// <summary>Raised (thread-pool thread) after resume from sleep, once LLT's own resume handling has run.</summary>
    public event EventHandler? Resumed;

    /// <summary>How long after resume LLT may still be switching modes by itself.</summary>
    public static readonly TimeSpan SleepTransition = TimeSpan.FromSeconds(10);

    private volatile bool _sleeping;
    private DateTime _sleepingSince = DateTime.MinValue;
    private DateTime _transitionUntil = DateTime.MinValue;

    /// <summary>
    /// True from suspend until 10 s after resume. LLT drops Custom to Balance before sleep and restores it after;
    /// those mode changes are not the user's. Expires after 2 minutes in case no resume event ever arrives.
    /// </summary>
    public bool InSleepTransition =>
        (_sleeping && DateTime.Now - _sleepingSince < TimeSpan.FromMinutes(2)) || DateTime.Now < _transitionUntil;

    private void MarkSleeping()
    {
        if (_sleeping && DateTime.Now - _sleepingSince < TimeSpan.FromMinutes(2)) return;
        _sleepingSince = DateTime.Now;
        _sleeping = true;
        Logger.WriteLine("Going to sleep");
        try { Suspending?.Invoke(this, EventArgs.Empty); }
        catch (Exception ex) { Logger.Error("Suspend handler", ex); }
    }

    public bool OnAc
    {
        get { lock (_lock) return _onAc; }
    }

    /// <summary>When the power source last changed while the app was running (null = not since start).</summary>
    public DateTime? LastChange { get; private set; }

    /// <summary>Re-reads the power source and raises <see cref="Changed"/> if it differs (also used after resume).</summary>
    public void Check()
    {
        bool now;
        lock (_lock)
        {
            now = ReadOnAc();
            if (now == _onAc) return;
            _onAc = now;
            LastChange = DateTime.Now;
        }

        Logger.WriteLine($"Power source: {(now ? "AC" : "battery")}");
        try
        {
            Changed?.Invoke(this, now);
        }
        catch (Exception ex)
        {
            Logger.Error("Power source handler", ex);
        }
    }

    /// <summary>Unknown status (e.g. no battery) counts as AC.</summary>
    public static bool ReadOnAc() => SystemInformation.PowerStatus.PowerLineStatus != PowerLineStatus.Offline;
}
