using System.Text.Json;

namespace G13Reborn.Mapping;

public sealed class ForwardingOutputPreferences
{
    public bool KeyboardMouse { get; set; } = true;
    public bool VirtualJoystick { get; set; } = true;

    public static string FilePath => Path.Combine(Environment.GetFolderPath(
        Environment.SpecialFolder.LocalApplicationData), "G13Reborn", "forwarding-output.json");

    public static ForwardingOutputPreferences Load(string path)
    {
        if (!File.Exists(path)) return new();
        return JsonSerializer.Deserialize<ForwardingOutputPreferences>(File.ReadAllText(path))
            ?? throw new InvalidDataException("Invalid forwarding preferences.");
    }

    public void Save(string path)
    {
        path = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temp, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
            File.Move(temp, path, true);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}

public static class ForwardingOutputPolicy
{
    public static IReadOnlyList<string> Warnings(IEnumerable<MappingProfile> profiles,
        bool keyboardMouse, bool virtualJoystick)
    {
        var warnings = new List<string>();
        foreach (var profile in profiles)
        {
            int keyboardCount = 0, joystickCount = 0;
            foreach (var bindings in profile.UseMappingLayers
                ? new[] { profile.Buttons, profile.M2Buttons, profile.M3Buttons }
                : new[] { profile.Buttons })
            foreach (var (bit, action) in bindings)
            {
                if (profile.UseMappingLayers && G13MappingLayers.SelectorBits.Contains(bit)) continue;
                if (action.Kind == MappingKind.VJoyButton) joystickCount++;
                else if (action.Kind is MappingKind.Keyboard or MappingKind.Macro or MappingKind.MouseLeft
                    or MappingKind.MouseRight or MappingKind.MouseMiddle or MappingKind.MouseXButton1
                    or MappingKind.MouseXButton2 or MappingKind.WheelUp or MappingKind.WheelDown)
                    keyboardCount++;
            }
            if (!keyboardMouse && profile.ThumbstickMode == ThumbstickOutputMode.DigitalWasd)
                warnings.Add($"{profile.Name}: digital WASD thumbstick requires keyboard/mouse output.");
            if (!virtualJoystick && profile.ThumbstickMode == ThumbstickOutputMode.Analog && profile.MinecraftAnalogMovement)
                warnings.Add($"{profile.Name}: Minecraft analog thumbstick requires virtual joystick output.");
            if (!keyboardMouse && keyboardCount > 0)
                warnings.Add($"{profile.Name}: {keyboardCount} keyboard/mouse or macro assignment(s) will not run.");
            if (!virtualJoystick && joystickCount > 0)
                warnings.Add($"{profile.Name}: {joystickCount} virtual joystick button assignment(s) will not run.");
        }
        return warnings;
    }

    // LCore is the legacy Logitech Gaming Software application, not G HUB.
    public static bool IsLogitechGamingSoftware(string processName) =>
        string.Equals(processName, "LCore", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(processName, "LCore.exe", StringComparison.OrdinalIgnoreCase);
}
