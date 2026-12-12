using System.Management;
using LegionMarshal.Core.Logging;
using NvAPIWrapper;
using NvAPIWrapper.GPU;
using NvAPIWrapper.Native.Exceptions;
using NvAPIWrapper.Native.GPU;

namespace LegionMarshal.Core.Hardware;

/// <summary>
/// Our own NVAPI access (LLT's NVAPI helper is internal, and its overclock controller only allows
/// positive offsets). Uses the same NvAPIWrapper package LLT ships. Before touching NVAPI it checks
/// through WMI that the dGPU is present and enabled, so Eco mode (dGPU disabled) never initialises it.
/// </summary>
public static class NvidiaGpu
{
    private static readonly object Lock = new();
    private static bool _initialized;

    /// <summary>True if an NVIDIA GPU is present and enabled in Device Manager. Pure WMI, does not wake the GPU.</summary>
    public static bool? IsActive()
    {
        try
        {
            using var searcher = new ManagementObjectSearcher("SELECT PNPDeviceID, ConfigManagerErrorCode, Status FROM Win32_VideoController");
            using var collection = searcher.Get();
            var foundInactive = false;
            foreach (var item in collection)
            {
                var pnp = item["PNPDeviceID"]?.ToString()?.ToUpperInvariant();
                if (pnp is null || !pnp.Contains("VEN_10DE")) continue;
                var error = Convert.ToUInt32(item["ConfigManagerErrorCode"] ?? 0u);
                if (error != 0 || item["Status"]?.ToString() != "OK")
                {
                    foundInactive = true;
                    continue;
                }
                return true;
            }
            return foundInactive ? null : false;
        }
        catch (Exception ex)
        {
            Logger.WriteLine($"NVIDIA presence check failed: {ex.Message}");
            return null;
        }
    }

    /// <summary>Returns the laptop dGPU, or null if it is absent, disabled (Eco) or NVAPI fails.</summary>
    public static PhysicalGPU? GetGpu()
    {
        if (IsActive() != true) return null;

        lock (Lock)
        {
            try
            {
                if (!_initialized)
                {
                    NVIDIA.Initialize();
                    _initialized = true;
                }
                return PhysicalGPU.GetPhysicalGPUs().FirstOrDefault(g => g.SystemType == SystemType.Laptop);
            }
            catch (NVIDIAApiException ex)
            {
                Logger.WriteLine($"NVAPI unavailable: {ex.Status}");
                _initialized = false;
                return null;
            }
            catch (Exception ex)
            {
                Logger.WriteLine($"NVAPI error: {ex.Message}");
                return null;
            }
        }
    }
}
