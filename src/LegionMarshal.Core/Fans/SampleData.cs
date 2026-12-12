namespace LegionMarshal.Core.Fans;

/// <summary>
/// Firmware data read from the Legion Pro 5 16IAX10 (BIOS Q6CN82WW, 2026-12-11): LENOVO_CAPABILITY_DATA_01 power-limit
/// rows and LENOVO_FAN_TABLE_DATA for the Custom mode. Used by unit tests and the --render-ui preview, never to
/// drive hardware.
/// </summary>
public static class SampleData
{
    public static IReadOnlyList<CapabilityRow> Legion16Iax10Capabilities { get; } = Build();

    public static IReadOnlyList<(int Mode, int FanId, int SensorId, ushort[] Rpm, ushort[] Temps)> Legion16Iax10FanTables { get; } =
    [
        (255, 1, 1, [1700, 1900, 2100, 2400, 2400, 3200, 3400, 3800, 4300, 5100], [37, 41, 44, 47, 127, 127, 127, 127, 127, 127]),
        (255, 1, 4, [1700, 1900, 2100, 2400, 2400, 3200, 3400, 3800, 4300, 5100], [65, 65, 65, 65, 65, 68, 71, 75, 80, 90]),
        (255, 2, 5, [1700, 1900, 2100, 2100, 2600, 3200, 3400, 3800, 4300, 5100], [53, 53, 53, 53, 53, 53, 56, 59, 65, 77]),
    ];

    public static IReadOnlyList<FanInfo> Legion16Iax10Fans => FanControlService.BuildFans(Legion16Iax10FanTables);

    private static IReadOnlyList<CapabilityRow> Build()
    {
        var rows = new List<CapabilityRow>();
        // id base (mode byte 00), step, min, max, defaults for Quiet / Balance / Performance / Extreme / Custom.
        Add(0x01010000, 1, 60, 195, 65, 125, 185, 190, 125); // PL2
        Add(0x01020000, 1, 50, 135, 55, 70, 120, 130, 70);    // PL1
        Add(0x01040000, 1, 85, 105, 103, 103, 103, 103, 103); // CPU temp limit
        Add(0x01060000, 1, 30, 90, 35, 65, 65, 85, 65);       // cross-loading
        Add(0x01070000, 0, 0, 0, 56, 56, 56, 56, 56);         // PL1 tau (fixed)
        Add(0x02010000, 0, 0, 0, 10, 15, 15, 15, 15);         // GPU power boost (fixed)
        Add(0x02020000, 0, 0, 0, 50, 80, 100, 100, 80);       // cTGP (fixed)
        Add(0x02030000, 1, 75, 87, 87, 87, 87, 87, 87);       // GPU temp limit
        Add(0x02040000, 1, 10, 105, 25, 55, 85, 105, 55);     // GPU TPP offset
        Add(0x020B0000, 0, 0, 0, 10, 10, 0, 0, 10);           // GPU to CPU dynamic boost (fixed)
        return rows;

        void Add(uint id, int step, int min, int max, params int[] defaults)
        {
            uint[] modes = [0x01, 0x02, 0x03, 0xE0, 0xFF];
            for (var i = 0; i < modes.Length; i++)
                rows.Add(new CapabilityRow(id | (modes[i] << 8), defaults[i], min, max, step));
        }
    }
}
