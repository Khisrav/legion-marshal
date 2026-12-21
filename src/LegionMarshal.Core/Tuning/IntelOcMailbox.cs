namespace LegionMarshal.Core.Tuning;

/// <summary>Voltage planes of the Intel overclocking mailbox (MSR 0x150).</summary>
public enum VoltagePlane
{
    Core = 0,
    Gpu = 1,
    Cache = 2,
    SystemAgent = 3,
    AnalogIo = 4,
}

/// <summary>Read and write access to model-specific registers (PawnIO on the laptop, a fake in tests).</summary>
public interface IMsrAccess
{
    bool TryRead(uint msr, out ulong value);
    bool TryWrite(uint msr, ulong value);
}

/// <summary>
/// Encoding of the Intel OC mailbox (MSR 0x150), as used by intel-undervolt, ThrottleStop and undervolt.py:
/// bit 63 = run/busy, bits 42:40 = plane, bits 39:32 = command (0x10 read offset, 0x11 write offset; on completion the
/// firmware puts a status code there, 0 = success), bits 31:21 = voltage offset, 11-bit signed, in 1/1024 V.
/// Pure and unit-tested.
/// </summary>
public static class IntelOcMailbox
{
    public const uint MailboxMsr = 0x150;
    public const uint PerfStatusMsr = 0x198;

    public const ulong Busy = 1UL << 63;
    public const byte ReadOffsetCommand = 0x10;
    public const byte WriteOffsetCommand = 0x11;

    /// <summary>11-bit signed field: −1024..+1023 units of 1/1024 V (about −1000..+999 mV).</summary>
    private const int MinUnits = -1024;
    private const int MaxUnits = 1023;

    /// <summary>mV to mailbox units (1/1024 V), rounded like undervolt.py.</summary>
    public static int ToUnits(int millivolts) => Math.Clamp((int)Math.Round(millivolts * 1.024, MidpointRounding.AwayFromZero), MinUnits, MaxUnits);

    /// <summary>Mailbox units back to whole mV.</summary>
    public static int ToMillivolts(int units) => (int)Math.Round(units / 1.024, MidpointRounding.AwayFromZero);

    public static ulong EncodeRead(VoltagePlane plane) =>
        Busy | ((ulong)plane << 40) | ((ulong)ReadOffsetCommand << 32);

    public static ulong EncodeWrite(VoltagePlane plane, int millivolts) =>
        Busy | ((ulong)plane << 40) | ((ulong)WriteOffsetCommand << 32) | ((ulong)(ToUnits(millivolts) & 0x7FF) << 21);

    /// <summary>The offset in bits 31:21 of a mailbox value, in mV.</summary>
    public static int DecodeOffsetMillivolts(ulong value)
    {
        var units = (int)((value >> 21) & 0x7FF);
        if (units >= 0x400) units -= 0x800;
        return ToMillivolts(units);
    }

    /// <summary>Status code (bits 39:32) of a completed command. 0 = success.</summary>
    public static byte DecodeStatus(ulong value) => (byte)(value >> 32);

    public static bool IsBusy(ulong value) => (value & Busy) != 0;

    /// <summary>Plane field (bits 42:40).</summary>
    public static VoltagePlane DecodePlane(ulong value) => (VoltagePlane)((value >> 40) & 0x7);

    /// <summary>Status names as documented by the community (intel-undervolt, ThrottleStop); not an Intel spec.</summary>
    public static string StatusName(byte status) => status switch
    {
        0 => "success",
        1 => "OC locked",
        2 => "invalid plane",
        3 => "max ratio exceeded",
        4 => "max voltage exceeded",
        5 => "OC not supported",
        6 => "write failed",
        7 => "read failed",
        _ => $"status 0x{status:X2}",
    };

    /// <summary>Core voltage (VID) from IA32_PERF_STATUS (MSR 0x198) bits 47:32, units of 1/8192 V. Returns mV.</summary>
    public static double DecodeVidMillivolts(ulong perfStatus) => ((perfStatus >> 32) & 0xFFFF) / 8192.0 * 1000.0;
}

/// <summary>Result of one mailbox command.</summary>
public sealed record MailboxResult(bool Ok, byte Status, int OffsetMv, ulong Raw, string? Error = null)
{
    /// <summary>Status 1: the firmware locked the overclocking mailbox.</summary>
    public bool IsLocked => !Ok && Status == 1;

    public string Describe() => Error ?? (Ok ? $"{OffsetMv} mV" : $"{IntelOcMailbox.StatusName(Status)} (raw 0x{Raw:X16})");
}

/// <summary>Mailbox commands over an <see cref="IMsrAccess"/>: write the command to 0x150, poll until bit 63 clears.</summary>
public sealed class OcMailboxClient(IMsrAccess msr)
{
    private const int PollAttempts = 20;

    public MailboxResult ReadOffset(VoltagePlane plane) => Run(IntelOcMailbox.EncodeRead(plane));

    public MailboxResult WriteOffset(VoltagePlane plane, int millivolts) => Run(IntelOcMailbox.EncodeWrite(plane, millivolts));

    private MailboxResult Run(ulong command)
    {
        if (!msr.TryWrite(IntelOcMailbox.MailboxMsr, command))
            return new MailboxResult(false, 0xFF, 0, command, "MSR 0x150 write refused by the driver");

        for (var i = 0; i < PollAttempts; i++)
        {
            if (!msr.TryRead(IntelOcMailbox.MailboxMsr, out var value))
                return new MailboxResult(false, 0xFF, 0, 0, "MSR 0x150 read refused by the driver");
            if (!IntelOcMailbox.IsBusy(value))
            {
                var status = IntelOcMailbox.DecodeStatus(value);
                return new MailboxResult(status == 0, status, IntelOcMailbox.DecodeOffsetMillivolts(value), value);
            }
            Thread.Sleep(1);
        }

        return new MailboxResult(false, 0xFE, 0, 0, "mailbox stayed busy");
    }
}
