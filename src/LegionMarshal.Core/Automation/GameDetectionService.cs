using LegionMarshal.Core.Logging;
using LenovoLegionToolkit.Lib.AutoListeners;
using LenovoLegionToolkit.Lib.Settings;

namespace LegionMarshal.Core.Automation;

/// <summary>
/// "A game is running" from LLT's <see cref="GameAutoListener"/>: games Windows knows (GameConfigStore) and Windows Game
/// Mode. LLT's third source (any process on the dGPU) is switched off: it polls NVAPI, which keeps the dGPU awake, and
/// counts browsers as games. Listens only while a game rule is set.
/// </summary>
public sealed class GameDetectionService(GameAutoListener listener, ApplicationSettings settings)
{
    private readonly SemaphoreSlim _lock = new(1, 1);
    private bool _listening;

    /// <summary>Raised on a thread-pool thread, never under LLT's locks.</summary>
    public event EventHandler<bool>? Changed;

    public bool Listening => _listening;

    public bool Running { get; private set; }

    public async Task SetListeningAsync(bool on)
    {
        await _lock.WaitAsync().ConfigureAwait(false);
        try
        {
            if (on == _listening) return;
            if (on)
            {
                settings.Store.GameDetection.UseDiscreteGPU = false; // in memory, and only in our own LLT data folder
                await listener.SubscribeChangedAsync(OnChanged).ConfigureAwait(false);
            }
            else
            {
                await listener.UnsubscribeChangedAsync(OnChanged).ConfigureAwait(false);
            }
            _listening = on;
            Logger.WriteLine($"Game detection {(on ? "on" : "off")}");
        }
        catch (Exception ex)
        {
            Logger.Error("Game detection", ex);
        }
        finally
        {
            _lock.Release();
        }
        if (!on && Running) Report(false);
    }

    private void OnChanged(object? sender, GameAutoListener.ChangedEventArgs e) => Report(e.Running);

    private void Report(bool running)
    {
        if (Running == running) return;
        Running = running;
        Logger.WriteLine(running ? "Game started" : "Game ended");
        _ = Task.Run(() =>
        {
            try { Changed?.Invoke(this, running); }
            catch (Exception ex) { Logger.Error("Game handler", ex); }
        });
    }
}
