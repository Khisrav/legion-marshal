using LegionMarshal.Core.Config;
using LegionMarshal.Core.Logging;
using LegionMarshal.Core.Util;
using Xunit;

namespace LegionMarshal.Core.Tests;

// AppConfig and Logger are static: run these tests one at a time.
[Collection("static-state")]
public sealed class FoundationTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "lm-tests-" + Guid.NewGuid().ToString("N"));

    public FoundationTests()
    {
        Directory.CreateDirectory(_dir);
        Logger.SetLogFile(Path.Combine(_dir, "log.txt"));
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch { /* best effort */ }
    }

    [Fact]
    public void Config_round_trips_values()
    {
        var path = Path.Combine(_dir, "config.json");
        AppConfig.Load(path);

        AppConfig.Set("fan_auto_apply", true);
        AppConfig.Set(AppConfig.ProfileKey("pl1", "turbo"), 120);
        AppConfig.Set("ui_mode", "dark");

        AppConfig.Load(path);
        Assert.True(AppConfig.Is("fan_auto_apply"));
        Assert.Equal(120, AppConfig.Get("pl1_turbo"));
        Assert.Equal("dark", AppConfig.GetString("ui_mode"));
        Assert.Equal(-1, AppConfig.Get("missing"));
        Assert.False(File.Exists(path + ".tmp"));
    }

    [Fact]
    public void Config_remove_deletes_key()
    {
        var path = Path.Combine(_dir, "config.json");
        AppConfig.Load(path);
        AppConfig.Set("x", 1);
        AppConfig.Remove("x");
        AppConfig.Load(path);
        Assert.False(AppConfig.Exists("x"));
    }

    [Fact]
    public void Corrupt_config_is_moved_aside_and_defaults_used()
    {
        var path = Path.Combine(_dir, "config.json");
        File.WriteAllText(path, "{ this is not json");

        AppConfig.Load(path);

        Assert.Equal(-1, AppConfig.Get("anything"));
        Assert.Single(Directory.GetFiles(_dir, "config.json.corrupt-*"));
    }

    [Fact]
    public void Logger_appends_lines_and_tail_returns_last()
    {
        for (var i = 0; i < 5; i++) Logger.WriteLine($"line {i}");

        var tail = Logger.Tail(2);

        Assert.Equal(2, tail.Length);
        Assert.EndsWith("line 3", tail[0]);
        Assert.EndsWith("line 4", tail[1]);
    }

    [Fact]
    public async Task TryAsync_returns_fallback_on_timeout()
    {
        var result = await AsyncHelpers.TryAsync("slow", async () =>
        {
            await Task.Delay(5000);
            return 1;
        }, fallback: -1, timeout: TimeSpan.FromMilliseconds(50));

        Assert.Equal(-1, result);
        Assert.Contains(Logger.Tail(5), l => l.Contains("TIMEOUT slow"));
    }

    [Fact]
    public async Task TryAsync_returns_fallback_on_exception()
    {
        var result = await AsyncHelpers.TryAsync<int>("boom", () => throw new InvalidOperationException("nope"), fallback: 7);
        Assert.Equal(7, result);
    }

    [Fact]
    public async Task TryWithErrorAsync_reports_error_text()
    {
        var (ok, _, error) = await AsyncHelpers.TryWithErrorAsync<int>("boom", () => throw new InvalidOperationException("nope"));
        Assert.False(ok);
        Assert.Contains("nope", error);
    }

    [Fact]
    public async Task HardwareWriteLog_logs_written_and_read_back_values()
    {
        var value = 0;
        var read = await HardwareWriteLog.WriteAndVerifyAsync("test.pl1", 120,
            () => { value = 120; return Task.CompletedTask; },
            () => Task.FromResult(value),
            v => v == 120);

        Assert.Equal(120, read);
        Assert.Contains(Logger.Tail(1), l => l.Contains("HW WRITE target=test.pl1 wrote=120 read=120 match"));
    }
}
