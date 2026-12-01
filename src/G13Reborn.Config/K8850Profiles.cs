using System.Text.Json;
using G13Reborn.Device.Hid;

namespace G13Reborn.Config;

internal sealed class K8850Profile
{
    public string Name { get; set; } = "Default";
    public Dictionary<string, string> Bindings { get; set; } = new();
    public Dictionary<int, string> LayerNames { get; set; } = new();
    public Dictionary<string, string> Labels { get; set; } = new();

    internal static bool SupportedLayer(int layer) => layer is >= 1 and <= 3;
    internal static bool SupportedSlot(string key) => SupportedLayer(K8850Profiles.ParseSlot(key).Layer);

    // Filter before comparing or encoding any legacy bindings. Keep original
    // local data intact, including invalid draft text on unsupported layers.
    internal KeyValuePair<string, string>[] SupportedBindings() =>
        Bindings.Where(x => SupportedSlot(x.Key)).ToArray();

    internal KeyValuePair<string, string>[] LegacyBindings() =>
        Bindings.Where(x => !SupportedSlot(x.Key)).OrderBy(x => K8850Profiles.ParseSlot(x.Key).Layer)
            .ThenBy(x => K8850Profiles.ParseSlot(x.Key).Slot).ToArray();

    internal int[] LegacyLayers() => Bindings.Keys.Concat(Labels.Keys)
        .Select(k => K8850Profiles.ParseSlot(k).Layer).Concat(LayerNames.Keys)
        .Where(n => !SupportedLayer(n)).Distinct().OrderBy(n => n).ToArray();

    internal K8850Profile SupportedCopy(string name) => new()
    {
        Name = name,
        Bindings = SupportedBindings().ToDictionary(x => x.Key, x => x.Value),
        Labels = Labels.Where(x => SupportedSlot(x.Key)).ToDictionary(x => x.Key, x => x.Value),
        LayerNames = LayerNames.Where(x => SupportedLayer(x.Key)).ToDictionary(x => x.Key, x => x.Value)
    };
}

internal sealed class K8850Profiles
{
    public List<K8850Profile> Profiles { get; set; } = new() { new() };
    public string Active { get; set; } = "Default";
    public string? MinecraftOptionsPath { get; set; }
    public string? MinecraftClientJarPath { get; set; }
    public bool AutoRefreshMinecraft { get; set; } = true;
    public bool VerifyK8850Uploads { get; set; } = true;
    public Dictionary<string, string> LastSent { get; set; } = new();
    private static string FilePath => Path.Combine(Environment.GetFolderPath(
        Environment.SpecialFolder.LocalApplicationData), "G13Reborn", "k8850-profiles.json");

    public static K8850Profiles Load() => LoadFrom(FilePath);

    internal static K8850Profiles LoadFrom(string path)
    {
        if (!File.Exists(path)) return new();
        try
        {
            return Deserialize(File.ReadAllText(path));
        }
        catch (Exception ex) when (ex is JsonException or InvalidDataException)
        {
            throw new InvalidDataException($"Cannot load '{path}'. The original file was not changed. " +
                $"Check the file or its previous-save backup '{path}.bak'. " + ex.Message, ex);
        }
    }

    internal static K8850Profiles Deserialize(string json)
    {
        var store = JsonSerializer.Deserialize<K8850Profiles>(json)
            ?? throw new InvalidDataException("Invalid K8850 profile file.");
        store.ValidateStructure();
        return store;
    }

    private void ValidateStructure()
    {
        if (Profiles == null || Profiles.Count == 0 || LastSent == null)
            throw new InvalidDataException("Profiles or upload history missing.");
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var profile in Profiles)
        {
            if (profile == null || string.IsNullOrWhiteSpace(profile.Name) || !names.Add(profile.Name) ||
                profile.Bindings == null || profile.Labels == null || profile.LayerNames == null ||
                profile.Bindings.Values.Any(v => v == null) || profile.Labels.Values.Any(v => v == null) ||
                profile.LayerNames.Values.Any(v => v == null))
                throw new InvalidDataException("Invalid or duplicate profile, or missing assignment data.");
            foreach (var key in profile.Bindings.Keys.Concat(profile.Labels.Keys))
                ParseSlot(key);
        }
        if (!Profiles.Any(p => p.Name == Active))
            throw new InvalidDataException("The active profile does not exist.");
    }

    // Preserve older profiles with layers 4–16 for inspection; hardware uploads exclude those layers.
    // Binding text can be an unfinished local edit and is validated before upload, not at load.
    internal static (int Layer, int Slot) ParseSlot(string key)
    {
        var parts = key.Split(':');
        if (parts.Length != 2 || !int.TryParse(parts[0], out int layer) ||
            !int.TryParse(parts[1], out int slot) || layer is < 1 or > 16 || slot is < 1 or > 25 ||
            key != $"{layer}:{slot}")
            throw new InvalidDataException($"Invalid layer:slot identifier '{key}'.");
        return (layer, slot);
    }

    public void Save() => SaveTo(FilePath);

    internal void SaveTo(string path)
    {
        ValidateStructure();
        path = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temp, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
            // Atomically replace the previous file and retain one prior version.
            if (File.Exists(path)) File.Replace(temp, path, path + ".bak");
            else File.Move(temp, path);
        }
        finally
        {
            if (File.Exists(temp)) File.Delete(temp);
        }
    }
}

internal static class K8850Binding
{
    internal static IReadOnlyDictionary<string, ushort> MediaUsages { get; } =
        new Dictionary<string, ushort>(StringComparer.OrdinalIgnoreCase)
        {
            ["Volume Up"] = 0xe9, ["Volume Down"] = 0xea, ["Mute"] = 0xe2,
            ["Play/Pause"] = 0xcd, ["Next Track"] = 0xb5, ["Previous Track"] = 0xb6,
            ["Stop Media"] = 0xb7, ["Brightness Up"] = 0x6f, ["Brightness Down"] = 0x70,
            ["Favorites"] = 0x182, ["Calculator"] = 0x192, ["Screen Lock"] = 0x19e,
            ["Browser Home"] = 0x223, ["Browser Back"] = 0x224, ["Browser Forward"] = 0x225
        };

    public static byte[] Encode(int slot, int layer, string value)
    {
        var s = value.Trim();
        if (s.StartsWith("hex:", StringComparison.OrdinalIgnoreCase))
            return K8850Protocol.Keyboard(slot, layer, s[4..].Split(' ', StringSplitOptions.RemoveEmptyEntries)
                .Select(x => Convert.ToByte(x, 16)).ToArray());
        if (MediaUsages.TryGetValue(s, out ushort usage))
            return K8850Protocol.Media(slot, layer, usage);
        if (K8850MouseAction.TryParse(s, out var mouse))
            return mouse.Encode(slot, layer);
        var tokens = new List<byte>();
        var delays = new List<int>();
        foreach (var chord in s.Split(','))
        {
            var (shortcut, delay) = SplitTiming(chord);
            var parts = shortcut.Split('+', StringSplitOptions.TrimEntries);
            for (int i = 0; i < parts.Length; i++)
            {
                var p = parts[i].ToUpperInvariant();
                byte modifier = p switch { "CTRL" => 0xf1, "SHIFT" => 0xf2, "ALT" => 0xf3,
                    "WIN" => 0xf4, "RCTRL" => 0xf5, "RSHIFT" => 0xf6, "RALT" => 0xf7, "RWIN" => 0xf8, _ => 0 };
                if (i < parts.Length - 1)
                {
                    if (modifier == 0) throw new FormatException("Only modifiers may precede the final key.");
                    tokens.Add(modifier);
                    delays.Add(0);
                }
                else { tokens.Add(Key(p)); delays.Add(delay); }
            }
        }
        return K8850Protocol.TimedKeyboard(slot, layer, tokens.ToArray(), delays.ToArray());
    }

    internal static (string Shortcut, int Delay) SplitTiming(string step)
    {
        var parts = step.Split('@', StringSplitOptions.TrimEntries);
        if (parts.Length == 1) return (parts[0], 0);
        if (parts.Length != 2 || !int.TryParse(parts[1], System.Globalization.NumberStyles.None,
            System.Globalization.CultureInfo.InvariantCulture, out int delay) ||
            delay < 0 || delay > K8850Protocol.MaxDelayMilliseconds || parts[0].Length == 0)
            throw new FormatException("Use shortcut@milliseconds (0–6000).");
        return (parts[0], delay);
    }

    internal static string WithTiming(string shortcut, int delay) =>
        delay == 0 ? shortcut : FormattableString.Invariant($"{shortcut}@{delay}");

    private static byte Key(string p)
    {
        if (p.Length == 1 && p[0] is >= 'A' and <= 'Z') return (byte)(4 + p[0] - 'A');
        if (p.Length == 1 && p[0] is >= '1' and <= '9') return (byte)(0x1e + p[0] - '1');
        if (p == "0") return 0x27;
        if (p.StartsWith("F") && int.TryParse(p[1..], out int f) && f is >= 1 and <= 24)
            return (byte)(f <= 12 ? 0x3a + f - 1 : 0x68 + f - 13);
        if (p.StartsWith("NUMPAD ") && p.Length == 8 && p[7] is >= '0' and <= '9')
            return (byte)(p[7] == '0' ? 0x62 : 0x59 + p[7] - '1');
        if (p.StartsWith("INTERNATIONAL ") && int.TryParse(p[14..], out int international) && international is >= 1 and <= 9)
            return (byte)(0x87 + international - 1);
        if (p.StartsWith("LANGUAGE ") && int.TryParse(p[9..], out int language) && language is >= 1 and <= 9)
            return (byte)(0x90 + language - 1);
        return p switch {
            "NUMPAD DIVIDE" => 0x54, "NUMPAD MULTIPLY" => 0x55, "NUMPAD SUBTRACT" => 0x56,
            "NUMPAD ADD" => 0x57, "NUMPAD ENTER" => 0x58, "NUMPAD DECIMAL" => 0x63,
            "NUMPAD EQUALS" => 0x67, "NUM LOCK" => 0x53, "PRINT SCREEN" => 0x46,
            "SCROLL LOCK" => 0x47, "PAUSE" => 0x48, "INSERT" => 0x49,
            "NON-US BACKSLASH" => 0x64, "APPLICATION/MENU" => 0x65,
            "EXECUTE" => 0x74, "HELP" => 0x75, "MENU" => 0x76, "SELECT" => 0x77,
            "STOP" => 0x78, "AGAIN" => 0x79, "UNDO" => 0x7a, "CUT" => 0x7b,
            "COPY" => 0x7c, "PASTE" => 0x7d, "FIND" => 0x7e,
            "ENTER" => 0x28, "ESC" or "ESCAPE" => 0x29, "BACKSPACE" => 0x2a,
            "TAB" => 0x2b, "SPACE" => 0x2c, "DELETE" => 0x4c, "HOME" => 0x4a, "END" => 0x4d,
            "PAGEUP" => 0x4b, "PAGEDOWN" => 0x4e, "RIGHT" => 0x4f, "LEFT" => 0x50,
            "DOWN" => 0x51, "UP" => 0x52, _ => throw new FormatException("Unknown key: " + p) };
    }
}
