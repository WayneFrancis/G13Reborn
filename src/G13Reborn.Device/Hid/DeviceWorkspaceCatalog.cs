namespace G13Reborn.Device.Hid;

public enum DeviceFamily { LogitechG13, K8850 }

[Flags]
public enum DeviceCapability
{
    None = 0,
    HostForwarding = 1 << 0,
    HardwareAssignments = 1 << 1,
    AnalogAxes = 1 << 2,
    Lcd = 1 << 3,
    Rgb = 1 << 4,
    Macros = 1 << 5,
    AssignmentReadback = 1 << 6,
    ActiveLayer = 1 << 7,
    TimedMacros = 1 << 8,
    Multimedia = 1 << 9
}

public sealed record DeviceFamilyDescriptor(DeviceFamily Family, string Name,
    DeviceCapability Capabilities, DeviceCapability ExperimentalCapabilities, int LayerCount)
{
    public bool Supports(DeviceCapability required) => (Capabilities & required) == required;
}

// Counts are usable HID interfaces, not counts of physical devices.
public sealed record DeviceInventoryEntry(DeviceFamilyDescriptor Descriptor, int? InterfaceCount, string? Error)
{
    public bool Detected => InterfaceCount > 0;
}

public static class DeviceWorkspaceCatalog
{
    public static IReadOnlyList<DeviceFamilyDescriptor> Families { get; } = Array.AsReadOnly(new[]
    {
        new DeviceFamilyDescriptor(DeviceFamily.LogitechG13, "Logitech G13",
            DeviceCapability.HostForwarding | DeviceCapability.AnalogAxes | DeviceCapability.Lcd |
            DeviceCapability.Rgb | DeviceCapability.Macros | DeviceCapability.ActiveLayer | DeviceCapability.TimedMacros,
            DeviceCapability.None, 3),
        new DeviceFamilyDescriptor(DeviceFamily.K8850, "K8850 Macropad",
            DeviceCapability.HardwareAssignments | DeviceCapability.Macros | DeviceCapability.AssignmentReadback |
            DeviceCapability.TimedMacros | DeviceCapability.Multimedia, DeviceCapability.Rgb, 3)
    });

    public static DeviceFamilyDescriptor Describe(DeviceFamily family) =>
        Families.Single(x => x.Family == family);

    public static IReadOnlyList<DeviceInventoryEntry> Scan() => Scan(
        () => G13DeviceDiscovery.Enumerate().Count(x => x.InputReportLength > 0),
        () => K8850Device.Discover().Count(x => x.OutputLength is 64 or 65));

    // Separate errors so failure to enumerate one family doesn't hide another.
    // Injectable counters keep the inventory logic testable without hardware.
    public static IReadOnlyList<DeviceInventoryEntry> Scan(Func<int> g13, Func<int> k8850)
    {
        ArgumentNullException.ThrowIfNull(g13);
        ArgumentNullException.ThrowIfNull(k8850);
        return Array.AsReadOnly(new[] { Probe(DeviceFamily.LogitechG13, g13), Probe(DeviceFamily.K8850, k8850) });
    }

    private static DeviceInventoryEntry Probe(DeviceFamily family, Func<int> count)
    {
        var descriptor = Describe(family);
        try
        {
            int result = count();
            if (result < 0) throw new InvalidDataException("Invalid interface count.");
            return new(descriptor, result, null);
        }
        catch (Exception ex) { return new(descriptor, null, ex.Message); }
    }
}
