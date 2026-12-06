namespace G13Reborn.Mapping;

/// <summary>PC set-1 scan codes for F13–F24, as recognized by GLFW on Windows.
/// Zero means keep the existing virtual-key output path.
/// </summary>
public static class ExtendedFunctionKeys
{
    public static ushort ScanCode(ushort virtualKey) => virtualKey switch
    {
        >= 0x7C and <= 0x86 => (ushort)(0x64 + virtualKey - 0x7C),
        0x87 => 0x76,
        _ => 0
    };
}
