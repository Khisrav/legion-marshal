namespace LegionMarshal.Core.Fans;

/// <summary>One 2 s sample of the fan-start probe.</summary>
public sealed record FanStartSample(int Cpu, int? Pch, bool Running);

/// <summary>
/// Decides which sensor started the fans from the samples taken since they stopped. Pure, unit-tested.
/// CPU and chipset normally warm up together, so a start with both warm proves nothing by itself: the chipset is
/// only named when the CPU was already that hot for a while, with a cold chipset, and the fans stayed off.
/// </summary>
public static class FanStartVerdict
{
    /// <summary>Cold-chipset samples with a warm CPU needed to rule the CPU out (10 s).</summary>
    public const int ProofSamples = 5;

    /// <summary>The CPU's own first threshold must stay this far away, or the curve itself may start the fans.</summary>
    public const int CpuMargin = 3;

    public const string Cpu = "CPU";
    public const string Chipset = "chipset";
    public const string Unclear = "unclear";
    public const string NoStart = "no start";

    public static string Decide(IReadOnlyList<FanStartSample> samples, int pchStep, int cpuStep)
    {
        var start = -1;
        for (var i = 0; i < samples.Count && start < 0; i++)
            if (samples[i].Running) start = i;
        if (start < 0) return NoStart;

        // The sample before counts too: the start happened somewhere between the two.
        var around = samples.Skip(Math.Max(0, start - 1)).Take(start == 0 ? 1 : 2).ToList();
        if (around.Any(s => s.Pch is null)) return Unclear;

        // Any earlier sample near the CPU threshold can have started them with a delay.
        if (samples.Take(start + 1).Any(s => s.Cpu > cpuStep - CpuMargin)) return Unclear;

        if (around.Max(s => s.Pch!.Value) < pchStep) return Cpu;

        var cpuAtStart = around.Max(s => s.Cpu);
        return ColdProof(samples.Take(start), pchStep, cpuAtStart) ? Chipset : Unclear;
    }

    /// <summary>True if the CPU was at least this warm for <see cref="ProofSamples"/> in a row while the chipset was cold and the fans off.</summary>
    public static bool ColdProof(IEnumerable<FanStartSample> samples, int pchStep, int cpuTemp)
    {
        var run = 0;
        foreach (var s in samples)
        {
            run = !s.Running && s.Pch < pchStep && s.Cpu >= cpuTemp ? run + 1 : 0;
            if (run >= ProofSamples) return true;
        }
        return false;
    }
}

/// <summary>A light, adjustable CPU load: two low-priority threads that are busy for a part of every 20 ms.</summary>
internal sealed class LightCpuLoad : IDisposable
{
    private const int PeriodMs = 20;
    private volatile int _percent;
    private volatile bool _stop;

    public LightCpuLoad()
    {
        for (var i = 0; i < 2; i++)
            new Thread(Run) { IsBackground = true, Priority = ThreadPriority.BelowNormal, Name = "Fan-start probe load" }.Start();
    }

    public int Percent
    {
        get => _percent;
        set => _percent = Math.Clamp(value, 0, 90);
    }

    public void Dispose() => _stop = true;

    private void Run()
    {
        while (!_stop)
        {
            var busy = PeriodMs * _percent / 100;
            var until = Environment.TickCount64 + busy;
            while (busy > 0 && !_stop && Environment.TickCount64 < until) Thread.SpinWait(200);
            Thread.Sleep(Math.Max(1, PeriodMs - busy));
        }
    }
}
