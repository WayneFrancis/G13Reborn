namespace G13Reborn.Device.Hid;

/// <summary>Readback dialect observed on the 16-key/3-knob K8850, revision 0100.
/// The vendor utility sent 65 bytes, with apparent uninitialized trailing data.
/// We intentionally zero all unspecified bytes. Never replay captured host memory.</summary>
public static class K8850ReadbackProtocol
{
    public const int ReportLength = 65;
    public static byte[] Initialize()
    {
        var report = new byte[ReportLength];
        report[0] = 3; report[1] = 0xfb; report[2] = 0xfb; report[3] = 0xfb;
        return report;
    }

    public static bool IsExpectedIdentity(ReadOnlySpan<byte> report) =>
        report.Length == ReportLength && report[0] == 3 && report[1] == 0xfb &&
        report[2] == 0x10 && report[3] == 3 && report[4] == 0x0a;

    public static byte[] RequestLayer(int layer)
    {
        if (layer is < 1 or > 3) throw new ArgumentOutOfRangeException(nameof(layer));
        var report = new byte[ReportLength];
        report[0] = 3; report[1] = 0xfa; report[2] = 0x19; report[4] = (byte)layer;
        return report;
    }

    public static int ValidateAssignment(ReadOnlySpan<byte> report, int layer)
    {
        if (layer is < 1 or > 3) throw new ArgumentOutOfRangeException(nameof(layer));
        if (report.Length != ReportLength || report[0] != 3 || report[1] != 0xfa ||
            report[2] is < 1 or > 25 || report[3] != layer)
            throw new InvalidDataException("Unexpected K8850 layer response.");
        // Keep unknown types and flags intact rather than silently converting them.
        return report[2];
    }
}
