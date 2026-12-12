using LegionMarshal.Core.Logging;

namespace LegionMarshal.Core.Util;

public static class AsyncHelpers
{
    public static readonly TimeSpan DefaultHardwareTimeout = TimeSpan.FromSeconds(8);

    /// <summary>
    /// Runs <paramref name="action"/> on the thread pool with a timeout. WMI calls can block for
    /// seconds, so nothing hardware-related may run directly on the UI thread.
    /// Returns <paramref name="fallback"/> (and logs) on timeout or error.
    /// </summary>
    public static async Task<T> TryAsync<T>(string name, Func<Task<T>> action, T fallback, TimeSpan? timeout = null)
    {
        var limit = timeout ?? DefaultHardwareTimeout;
        try
        {
            var task = Task.Run(action);
            var completed = await Task.WhenAny(task, Task.Delay(limit)).ConfigureAwait(false);
            if (completed != task)
            {
                Logger.WriteLine($"TIMEOUT {name} after {limit.TotalSeconds:0.#} s");
                ObserveLater(task, name);
                return fallback;
            }
            return await task.ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            Logger.WriteLine($"FAILED {name}: {ex.GetType().Name}: {ex.Message}");
            return fallback;
        }
    }

    /// <summary>Like <see cref="TryAsync{T}"/> but returns the exception message instead of logging silently.</summary>
    public static async Task<(bool ok, T? value, string? error)> TryWithErrorAsync<T>(string name, Func<Task<T>> action, TimeSpan? timeout = null)
    {
        var limit = timeout ?? DefaultHardwareTimeout;
        try
        {
            var task = Task.Run(action);
            var completed = await Task.WhenAny(task, Task.Delay(limit)).ConfigureAwait(false);
            if (completed != task)
            {
                ObserveLater(task, name);
                return (false, default, $"timeout after {limit.TotalSeconds:0.#} s");
            }
            return (true, await task.ConfigureAwait(false), null);
        }
        catch (Exception ex)
        {
            return (false, default, $"{ex.GetType().Name}: {ex.Message}");
        }
    }

    /// <summary>
    /// Runs <paramref name="action"/> on the thread pool with a timeout and lets its exception through
    /// (callers that need to react to a specific exception type, e.g. hardware writes).
    /// Throws <see cref="TimeoutException"/> when the limit passes; the late result is still observed and logged.
    /// </summary>
    public static async Task<T> RunAsync<T>(string name, Func<Task<T>> action, TimeSpan? timeout = null)
    {
        var limit = timeout ?? DefaultHardwareTimeout;
        var task = Task.Run(action);
        if (await Task.WhenAny(task, Task.Delay(limit)).ConfigureAwait(false) != task)
        {
            Logger.WriteLine($"TIMEOUT {name} after {limit.TotalSeconds:0.#} s");
            ObserveLater(task, name);
            throw new TimeoutException($"{name} timed out after {limit.TotalSeconds:0.#} s");
        }
        return await task.ConfigureAwait(false);
    }

    public static Task RunAsync(string name, Func<Task> action, TimeSpan? timeout = null) =>
        RunAsync(name, async () =>
        {
            await action().ConfigureAwait(false);
            return true;
        }, timeout);

    private static void ObserveLater(Task task, string name) =>
        task.ContinueWith(t => Logger.WriteLine($"Late failure of {name}: {t.Exception?.GetBaseException().Message}"),
            TaskContinuationOptions.OnlyOnFaulted);
}
