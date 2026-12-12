namespace LegionMarshal.Core.Fans;

public enum GuardAction
{
    None,
    /// <summary>Too hot under a custom curve: firmware default curve + fans at full speed.</summary>
    Engage,
    /// <summary>Cooled down: fans back to normal, custom curve restored.</summary>
    Release,
}

/// <summary>
/// Fan safety guard decision (pure state machine): sampled every 2 s while a custom curve that runs the fans slower
/// than the firmware is active. Two hot samples in a row engage it; it releases only after two samples at least
/// <see cref="Hysteresis"/> °C below the limits. Watches CPU, GPU and the chipset (PCH), which also drives the CPU fan.
/// </summary>
public sealed class SafetyGuardPolicy(int cpuHot = 95, int gpuHot = 85, int hysteresis = 10, int samples = 2, int pchHot = 80)
{
    private int _hot;
    private int _cool;

    public int CpuHot { get; } = cpuHot;
    public int GpuHot { get; } = gpuHot;
    public int PchHot { get; } = pchHot;
    public int Hysteresis { get; } = hysteresis;
    public bool Engaged { get; private set; }

    public GuardAction Next(int? cpuTemp, int? gpuTemp, int? pchTemp = null)
    {
        if (!Engaged)
        {
            var hot = cpuTemp >= CpuHot || gpuTemp >= GpuHot || pchTemp >= PchHot;
            _hot = hot ? _hot + 1 : 0;
            if (_hot < samples) return GuardAction.None;
            Engaged = true;
            _hot = _cool = 0;
            return GuardAction.Engage;
        }

        // Missing readings keep the guard engaged: never release on no data.
        var cool = cpuTemp is not null && cpuTemp <= CpuHot - Hysteresis
                   && (gpuTemp is null || gpuTemp <= GpuHot - Hysteresis)
                   && (pchTemp is null || pchTemp <= PchHot - Hysteresis);
        _cool = cool ? _cool + 1 : 0;
        if (_cool < samples) return GuardAction.None;
        Engaged = false;
        _hot = _cool = 0;
        return GuardAction.Release;
    }

    public void Reset()
    {
        Engaged = false;
        _hot = _cool = 0;
    }
}
