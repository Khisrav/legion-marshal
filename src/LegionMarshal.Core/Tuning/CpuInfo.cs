using System.Runtime.Intrinsics.X86;
using Microsoft.Win32;

namespace LegionMarshal.Core.Tuning;

public enum CpuVendor
{
    Other,
    Intel,
    Amd,
}

/// <summary>CPU vendor (CPUID leaf 0, no driver needed) and name (registry).</summary>
public static class CpuInfo
{
    // Declared first: static initializers run in textual order and ReadVendor sets it.
    public static string VendorString { get; private set; } = "";

    public static CpuVendor Vendor { get; } = ReadVendor();

    public static string Name { get; } = ReadName();

    private static CpuVendor ReadVendor()
    {
        if (!X86Base.IsSupported) return CpuVendor.Other;
        var (_, ebx, ecx, edx) = X86Base.CpuId(0, 0);
        Span<byte> bytes = stackalloc byte[12];
        BitConverter.TryWriteBytes(bytes[..4], ebx);
        BitConverter.TryWriteBytes(bytes[4..8], edx);
        BitConverter.TryWriteBytes(bytes[8..], ecx);
        VendorString = System.Text.Encoding.ASCII.GetString(bytes);
        return ParseVendor(VendorString);
    }

    public static CpuVendor ParseVendor(string vendor) => vendor switch
    {
        "GenuineIntel" => CpuVendor.Intel,
        "AuthenticAMD" => CpuVendor.Amd,
        _ => CpuVendor.Other,
    };

    private static string ReadName()
    {
        try
        {
            return (Registry.GetValue(@"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\CentralProcessor\0", "ProcessorNameString", null) as string)?.Trim() ?? "";
        }
        catch
        {
            return "";
        }
    }
}

/// <summary>
/// AMD Curve Optimizer: a documented stub (Phase 3 decision). The target laptop is Intel; porting G-Helper's RyzenSMU
/// path (app/Pawn/RyzenSmu.cs, ~20 KB of per-family SMU mailbox addresses plus the RyzenSMU PawnIO module) can't be
/// tested here, so it is not shipped. On AMD the Advanced tab stays hidden and diagnostics say why.
/// </summary>
public static class AmdCurveOptimizer
{
    public static bool IsAvailable => false;

    public static string Reason => CpuInfo.Vendor == CpuVendor.Amd
        ? "AMD CPU: Curve Optimizer is not implemented yet (needs G-Helper's RyzenSMU port and an AMD test device)."
        : "Not an AMD CPU.";
}
