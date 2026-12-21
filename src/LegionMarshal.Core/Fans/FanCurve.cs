namespace LegionMarshal.Core.Fans;

/// <summary>
/// A Lenovo fan table: 10 temperature steps, each with a fan level 0..10 (level n = the n-th RPM of the firmware's
/// RPM table, 0 = off if the firmware allows it). The firmware's own behaviour is the identity table [1..10] (D3).
/// Pure functions, unit-tested.
/// </summary>
public static class FanCurve
{
    public const int Points = 10;
    public const int MaxLevel = 10;

    /// <summary>Firmware default (D3): step n uses level n.</summary>
    public static int[] Default => [1, 2, 3, 4, 5, 6, 7, 8, 9, 10];

    /// <summary>LLT's minimum for God Mode v4. LLT replaces anything below it with the default table.</summary>
    public static int[] LltMinimum => [1, 1, 1, 1, 1, 1, 1, 1, 3, 5];

    /// <summary>Our own validation (replaces LLT's minimum): 10 points, levels 0..10, never decreasing.</summary>
    public static bool IsValid(IReadOnlyList<int>? curve)
    {
        if (curve is null || curve.Count != Points) return false;
        for (var i = 0; i < Points; i++)
        {
            if (curve[i] is < 0 or > MaxLevel) return false;
            if (i > 0 && curve[i] < curve[i - 1]) return false;
        }
        return true;
    }

    /// <summary>Clamps to 0..10 and makes the curve non-decreasing (a later point is raised to the one before).</summary>
    public static int[] Normalize(IReadOnlyList<int> curve)
    {
        var result = new int[Points];
        for (var i = 0; i < Points; i++)
        {
            var v = i < curve.Count ? curve[i] : MaxLevel;
            v = Math.Clamp(v, 0, MaxLevel);
            result[i] = i > 0 ? Math.Max(v, result[i - 1]) : v;
        }
        return result;
    }

    /// <summary>
    /// Dragging one point (G-Helper AdjustAllLevels): the point takes the new level, points to the left that are
    /// higher come down to it, points to the right that are lower go up to it. The result is always valid.
    /// </summary>
    public static int[] SetPoint(IReadOnlyList<int> curve, int index, int level)
    {
        var result = Normalize(curve);
        if (index is < 0 or >= Points) return result;
        level = Math.Clamp(level, 0, MaxLevel);
        result[index] = level;
        for (var i = index - 1; i >= 0; i--) result[i] = Math.Min(result[i], level);
        for (var i = index + 1; i < Points; i++) result[i] = Math.Max(result[i], level);
        return result;
    }

    /// <summary>
    /// How many leading steps neither the CPU nor the GPU can select on its own, because the next step has the same
    /// threshold (16IAX10: CPU 65 °C on steps 1-5, GPU 53 °C on steps 1-6, so 4). Only the chipset (PCH) sensor
    /// tells these steps apart. 0 if there is nothing to merge.
    /// </summary>
    public static int IdleSteps(IReadOnlyList<FanInfo> fans)
    {
        if (fans.Count == 0) return 0;
        return fans.Min(f =>
        {
            var n = 0;
            while (n < Points - 1 && f.Temps[n] is { } t && f.Temps[n + 1] == t) n++;
            return n;
        });
    }

    /// <summary>
    /// Gives every idle step the level of the first one, so the chipset sensor can no longer change the fan speed:
    /// the curve then follows the CPU and GPU only.
    /// </summary>
    public static int[] FlattenIdle(IReadOnlyList<int> curve, int idleSteps)
    {
        var result = Normalize(curve);
        for (var i = 1; i < Math.Min(idleSteps, Points); i++) result[i] = result[0];
        return result;
    }

    /// <summary>Shift+drag: moves every point by the same amount (clamped).</summary>
    public static int[] Shift(IReadOnlyList<int> curve, int delta) =>
        Normalize(curve.Select(v => v + delta).ToArray());

    /// <summary>True if any step runs the fans slower than the firmware would: the safety guard watches these curves.</summary>
    public static bool IsBelowDefault(IReadOnlyList<int> curve)
    {
        var def = Default;
        for (var i = 0; i < Math.Min(Points, curve.Count); i++)
            if (curve[i] < def[i]) return true;
        return false;
    }

    /// <summary>Raises every point to at least <paramref name="minimum"/> (for LLT's store, which rejects lower tables).</summary>
    public static int[] AtLeast(IReadOnlyList<int> curve, IReadOnlyList<int> minimum) =>
        Normalize(curve.Select((v, i) => Math.Max(v, i < minimum.Count ? minimum[i] : 0)).ToArray());

    /// <summary>Probe A curve: never below the default, but clearly higher at idle temperatures.</summary>
    public static int[] HigherOnly(int idleLevel) =>
        Default.Select(v => Math.Max(v, Math.Clamp(idleLevel, 0, MaxLevel))).ToArray();

    public static string Format(IReadOnlyList<int> curve) => string.Join(",", curve);

    /// <summary>Parses "1,2,3,..." from config. Null if missing or invalid (the caller then uses the default).</summary>
    public static int[]? Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var parts = text.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length != Points) return null;
        var values = new int[Points];
        for (var i = 0; i < Points; i++)
            if (!int.TryParse(parts[i], out values[i])) return null;
        return IsValid(values) ? values : null;
    }

    /// <summary>The 64-byte Fan_Set_Table buffer (FSTM=1, FSID, FSTL=0, 10 x ushort levels), as LLT's FanTable builds it.</summary>
    public static byte[] ToFirmwareBytes(IReadOnlyList<int> curve, byte fsid = 0)
    {
        if (!IsValid(curve)) throw new ArgumentException("Invalid fan curve: " + Format(curve), nameof(curve));
        var buffer = new byte[64];
        buffer[0] = 1;    // FSTM
        buffer[1] = fsid; // FSID: 0 = the table for all fans (F3)
        // bytes 2..5: FSTL = 0
        for (var i = 0; i < Points; i++)
            BitConverter.TryWriteBytes(buffer.AsSpan(6 + i * 2, 2), (ushort)curve[i]);
        return buffer;
    }
}
