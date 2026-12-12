using LegionMarshal.Core.Logging;
using LegionMarshal.Core.Util;
using LenovoLegionToolkit.Lib;
using LenovoLegionToolkit.Lib.System.Management;

namespace LegionMarshal.Core.Services;

/// <summary>
/// Header sensor line: CPU/GPU temperature and fan RPM from the EC through Lenovo WMI, battery rate from Windows.
/// Deliberately does not use LLT's SensorsController: its GetDataAsync starts LLT's GPUController polling loop and
/// queries NVAPI, which can keep the dGPU awake. Everything here is EC/WMI only, so Eco mode stays Eco.
/// The WMI methods need admin rights; without them every value is null.
/// </summary>
public sealed class SensorService
{
    private enum Source
    {
        Unknown,
        /// <summary>LENOVO_OTHER_METHOD GetFeatureValue (LLT SensorsController V3-V5, gen 7+ incl. 16IAX10).</summary>
        FeatureValue,
        /// <summary>LENOVO_FAN_METHOD sensor 3/4, fan 0/1 (LLT SensorsController V1/V2, older models).</summary>
        FanMethod,
        None,
    }

    private static readonly TimeSpan ReadTimeout = TimeSpan.FromSeconds(4);

    private readonly SemaphoreSlim _lock = new(1, 1);
    private Source _source = Source.Unknown;
    private bool? _hasMidFan;
    private int _failures;

    public string SourceName => _source.ToString();

    /// <summary>Reads one sample. Never throws; returns nulls for anything unavailable.</summary>
    public async Task<SensorReading> ReadAsync()
    {
        if (!await _lock.WaitAsync(0).ConfigureAwait(false)) return SensorReading.Empty; // previous read still running
        try
        {
            return await AsyncHelpers.TryAsync("Sensors.Read", ReadUnlockedAsync, SensorReading.Empty,
                TimeSpan.FromSeconds(8)).ConfigureAwait(false);
        }
        finally
        {
            _lock.Release();
        }
    }

    private async Task<SensorReading> ReadUnlockedAsync()
    {
        var battery = BatteryService.ReadStatus();

        if (_source == Source.Unknown) _source = await DetectAsync().ConfigureAwait(false);
        if (_source == Source.None) return SensorReading.Empty with { Battery = battery };

        int? cpuTemp, gpuTemp, cpuFan, gpuFan, midFan = null, pchTemp = null;
        if (_source == Source.FeatureValue)
        {
            cpuTemp = Temp(await Feature(CapabilityID.CpuCurrentTemperature).ConfigureAwait(false));
            gpuTemp = Temp(await Feature(CapabilityID.GpuCurrentTemperature).ConfigureAwait(false));
            pchTemp = Temp(await Feature(CapabilityID.PchCurrentTemperature).ConfigureAwait(false));
            cpuFan = Rpm(await Feature(CapabilityID.CpuCurrentFanSpeed).ConfigureAwait(false));
            gpuFan = Rpm(await Feature(CapabilityID.GpuCurrentFanSpeed).ConfigureAwait(false));

            _hasMidFan ??= await AsyncHelpers.TryAsync("FanTable(4,4)", () => WMI.LenovoFanTableData.ExistsAsync(4, 4), false, ReadTimeout).ConfigureAwait(false);
            if (_hasMidFan == true) midFan = Rpm(await Feature(CapabilityID.PchCurrentFanSpeed).ConfigureAwait(false));
        }
        else
        {
            cpuTemp = Temp(await Read(() => WMI.LenovoFanMethod.FanGetCurrentSensorTemperatureAsync(3)).ConfigureAwait(false));
            gpuTemp = Temp(await Read(() => WMI.LenovoFanMethod.FanGetCurrentSensorTemperatureAsync(4)).ConfigureAwait(false));
            cpuFan = Rpm(await Read(() => WMI.LenovoFanMethod.FanGetCurrentFanSpeedAsync(0)).ConfigureAwait(false));
            gpuFan = Rpm(await Read(() => WMI.LenovoFanMethod.FanGetCurrentFanSpeedAsync(1)).ConfigureAwait(false));
        }

        // Without admin every call fails: stop asking after a few rounds instead of hammering WMI every 2 s.
        if (cpuTemp is null && cpuFan is null)
        {
            if (++_failures == 3)
            {
                Logger.WriteLine("Sensors: no readings in 3 attempts (not elevated?), sensor polling reduced to battery only");
                _source = Source.None;
            }
        }
        else
        {
            _failures = 0;
        }

        return new SensorReading(cpuTemp, gpuTemp, cpuFan, gpuFan, midFan, battery, pchTemp);
    }

    private static async Task<Source> DetectAsync()
    {
        var (ok, _, error) = await AsyncHelpers.TryWithErrorAsync("Sensors.Detect",
            () => WMI.LenovoOtherMethod.GetFeatureValueAsync(CapabilityID.CpuCurrentTemperature), ReadTimeout).ConfigureAwait(false);
        if (ok)
        {
            Logger.WriteLine("Sensors: LENOVO_OTHER_METHOD feature values");
            return Source.FeatureValue;
        }

        var (ok2, _, error2) = await AsyncHelpers.TryWithErrorAsync("Sensors.Detect2",
            () => WMI.LenovoFanMethod.FanGetCurrentSensorTemperatureAsync(3), ReadTimeout).ConfigureAwait(false);
        if (ok2)
        {
            Logger.WriteLine("Sensors: LENOVO_FAN_METHOD sensors 3/4");
            return Source.FanMethod;
        }

        Logger.WriteLine($"Sensors unavailable: {error} / {error2}");
        return Source.None;
    }

    private static Task<int?> Feature(CapabilityID id) => Read(() => WMI.LenovoOtherMethod.GetFeatureValueAsync(id));

    private static async Task<int?> Read(Func<Task<int>> read)
    {
        var (ok, value, _) = await AsyncHelpers.TryWithErrorAsync("Sensor", read, ReadTimeout).ConfigureAwait(false);
        return ok ? value : null;
    }

    /// <summary>0 or nonsense = no reading (e.g. GPU temperature while the dGPU is off in Eco mode).</summary>
    internal static int? Temp(int? value) => value is > 0 and < 127 ? value : null;

    internal static int? Rpm(int? value) => value is >= 0 and < 20000 ? value : null;
}
