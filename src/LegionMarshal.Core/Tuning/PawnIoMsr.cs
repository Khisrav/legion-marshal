// PawnIO device access adapted from G-Helper (https://github.com/seerge/g-helper, app/Pawn/PawnIOWrapper.cs), GPL-3.0.
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace LegionMarshal.Core.Tuning;

public enum PawnIoOpenResult
{
    Ok,
    NotInstalled,
    AccessDenied,
    ModuleRejected,
    OtherError,
}

/// <summary>
/// MSR access through the PawnIO driver and the signed IntelMSR module (embedded resource, the copy G-Helper ships).
/// The module only allows a fixed list of MSRs (0x150 and 0x198 among them, F7); everything else is denied by the
/// driver. Each call is pinned to CPU 0 so a mailbox command and its read-back happen on the same core.
/// Opening the device needs administrator rights.
/// </summary>
public sealed class PawnIoMsr : IMsrAccess, IDisposable
{
    private const int FunctionNameLength = 32;
    private const uint DeviceType = 41394u << 16;
    private const uint LoadCode = DeviceType | (0x821 << 2);
    private const uint ExecuteCode = DeviceType | (0x841 << 2);
    public const string ModuleResource = "PawnIO.IntelMSR.bin";

    private readonly object _lock = new();
    private SafeFileHandle? _handle;

    private PawnIoMsr(SafeFileHandle handle) => _handle = handle;

    /// <summary>Opens \Device\PawnIO and loads the IntelMSR module. The module refuses to load on non-Intel CPUs.</summary>
    public static PawnIoOpenResult TryOpen(out PawnIoMsr? msr, out string detail)
    {
        msr = null;
        var handle = CreateFile(@"\\?\GLOBALROOT\Device\PawnIO", 0xC0000000u, 0x3, IntPtr.Zero, 3, 0, IntPtr.Zero);
        if (handle.IsInvalid)
        {
            var error = Marshal.GetLastWin32Error();
            handle.Dispose();
            detail = $"open \\Device\\PawnIO failed (Win32 error {error})";
            return error switch
            {
                2 or 3 => PawnIoOpenResult.NotInstalled,
                5 => PawnIoOpenResult.AccessDenied,
                _ => PawnIoOpenResult.OtherError,
            };
        }

        byte[] module;
        using (var stream = typeof(PawnIoMsr).Assembly.GetManifestResourceStream(ModuleResource))
        {
            if (stream is null)
            {
                handle.Dispose();
                detail = $"embedded resource {ModuleResource} missing";
                return PawnIoOpenResult.OtherError;
            }
            using var ms = new MemoryStream();
            stream.CopyTo(ms);
            module = ms.ToArray();
        }

        if (!DeviceIoControl(handle, LoadCode, module, (uint)module.Length, null, 0, out _, IntPtr.Zero))
        {
            var error = Marshal.GetLastWin32Error();
            handle.Dispose();
            detail = $"IntelMSR module load refused (Win32 error {error}; not an Intel CPU, or an unsigned/outdated module)";
            return PawnIoOpenResult.ModuleRejected;
        }

        msr = new PawnIoMsr(handle);
        detail = $"IntelMSR module loaded ({module.Length} bytes)";
        return PawnIoOpenResult.Ok;
    }

    public bool TryRead(uint msr, out ulong value)
    {
        var output = new ulong[1];
        var ok = Pinned(() => Execute("ioctl_read_msr", [msr], output));
        value = ok ? output[0] : 0;
        return ok;
    }

    public bool TryWrite(uint msr, ulong value) => Pinned(() => Execute("ioctl_write_msr", [msr, value], null));

    private bool Execute(string function, ulong[] input, ulong[]? output)
    {
        lock (_lock)
        {
            if (_handle is null || _handle.IsInvalid) return false;
            var buffer = new byte[FunctionNameLength + input.Length * 8];
            var name = Encoding.ASCII.GetBytes(function);
            Buffer.BlockCopy(name, 0, buffer, 0, Math.Min(name.Length, FunctionNameLength - 1));
            Buffer.BlockCopy(input, 0, buffer, FunctionNameLength, input.Length * 8);

            var outBytes = output is null ? null : new byte[output.Length * 8];
            var ok = DeviceIoControl(_handle, ExecuteCode, buffer, (uint)buffer.Length, outBytes, (uint)(outBytes?.Length ?? 0), out var returned, IntPtr.Zero);
            if (ok && output is not null && outBytes is not null && returned > 0)
                Buffer.BlockCopy(outBytes, 0, output, 0, (int)Math.Min(returned, (uint)outBytes.Length));
            return ok;
        }
    }

    /// <summary>Runs on CPU 0 (the OC mailbox is per package; one core keeps command and read-back together).</summary>
    private static T Pinned<T>(Func<T> action)
    {
        Thread.BeginThreadAffinity();
        var thread = GetCurrentThread();
        var previous = SetThreadAffinityMask(thread, 1);
        try
        {
            return action();
        }
        finally
        {
            if (previous != UIntPtr.Zero) SetThreadAffinityMask(thread, previous);
            Thread.EndThreadAffinity();
        }
    }

    public void Dispose()
    {
        lock (_lock)
        {
            _handle?.Dispose();
            _handle = null;
        }
    }

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr security, uint disposition, uint flags, IntPtr template);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool DeviceIoControl(SafeFileHandle device, uint code, byte[]? input, uint inputSize,
        byte[]? output, uint outputSize, out uint returned, IntPtr overlapped);

    [DllImport("kernel32.dll")]
    private static extern IntPtr GetCurrentThread();

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern UIntPtr SetThreadAffinityMask(IntPtr thread, UIntPtr mask);

    private static UIntPtr SetThreadAffinityMask(IntPtr thread, int mask) => SetThreadAffinityMask(thread, (UIntPtr)mask);
}
