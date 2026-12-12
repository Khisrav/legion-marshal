using System.Diagnostics;

namespace LegionMarshal.Core.Logging;

/// <summary>
/// Every risky hardware write goes through here so the log always shows what was written,
/// what was read back and how long it took. This is how hardware problems get debugged remotely.
/// </summary>
public static class HardwareWriteLog
{
    public static async Task<TRead?> WriteAndVerifyAsync<TRead>(
        string target,
        object written,
        Func<Task> write,
        Func<Task<TRead>>? readBack,
        Func<TRead, bool>? matches = null)
    {
        var sw = Stopwatch.StartNew();
        try
        {
            await write().ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            Logger.WriteLine($"HW WRITE FAILED target={target} wrote={written} after={sw.ElapsedMilliseconds}ms error={ex.GetType().Name}: {ex.Message}");
            throw;
        }

        if (readBack is null)
        {
            Logger.WriteLine($"HW WRITE target={target} wrote={written} read=<no read-back available> ({sw.ElapsedMilliseconds} ms)");
            return default;
        }

        try
        {
            var value = await readBack().ConfigureAwait(false);
            var ok = matches?.Invoke(value);
            var verdict = ok switch { true => "match", false => "MISMATCH", null => "unchecked" };
            Logger.WriteLine($"HW WRITE target={target} wrote={written} read={value} {verdict} ({sw.ElapsedMilliseconds} ms)");
            return value;
        }
        catch (Exception ex)
        {
            Logger.WriteLine($"HW WRITE target={target} wrote={written} read-back FAILED {ex.GetType().Name}: {ex.Message} ({sw.ElapsedMilliseconds} ms)");
            return default;
        }
    }
}
