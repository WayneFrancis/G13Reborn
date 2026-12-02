using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Globalization;

namespace G13Reborn.Config;

internal enum JoystickInputMode { Auto, Click, Hold }
internal sealed record JoystickAssignment(string Id, JoystickInputMode Mode);
internal sealed record JoystickBindingFile(string Path, string Header, string DeviceName,
    int Limit, byte[] Original, IReadOnlyDictionary<int, JoystickAssignment> Assignments);

/// <summary>Offline editor for the companion's exact v1/v2 binding format.
/// Does not discover devices, create arbitrary files or arm the companion.</summary>
internal static class MinecraftJoystickBindings
{
    private const string V1 = "g13reborn-joystick-bindings-v1";
    private const string V2 = "g13reborn-joystick-bindings-v2";
    private const int MaxBytes = 64 * 1024;
    private static readonly UTF8Encoding Utf8 = new(false, true);

    private static byte[] ReadBytes(string path)
    {
        using var stream = File.OpenRead(path);
        if (stream.Length > MaxBytes) throw new InvalidDataException("Binding file exceeds 64 KiB.");
        var bytes = new byte[checked((int)stream.Length)];
        stream.ReadExactly(bytes);
        if (stream.ReadByte() != -1) throw new InvalidDataException("Binding file changed during read.");
        return bytes;
    }

    internal static bool Eligible(CompanionAction action) => action.Modifier.Length == 0 &&
        action.Context is "in_game" or "universal";

    private static bool Field(string value, int max) => !string.IsNullOrWhiteSpace(value) &&
        value.Length <= max && !value.Any(char.IsControl);

    private static void Validate(int limit, IReadOnlyDictionary<int, JoystickAssignment> values)
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (button, value) in values)
            if (button < 1 || button > limit || !Field(value.Id, 512) ||
                !Enum.IsDefined(value.Mode) || !ids.Add(value.Id))
                throw new InvalidDataException("Invalid button, mode, action ID or duplicate action.");
    }

    internal static JoystickBindingFile Load(string path)
    {
        path = System.IO.Path.GetFullPath(path);
        var parent = Directory.GetParent(path);
        if (parent == null || !parent.Name.Equals("g13reborn-joystick-bindings", StringComparison.OrdinalIgnoreCase) ||
            parent.Parent?.Name.Equals("config", StringComparison.OrdinalIgnoreCase) != true)
            throw new InvalidDataException("Select an existing companion file from config\\g13reborn-joystick-bindings.");
        return Parse(path, ReadBytes(path));
    }

    internal static JoystickBindingFile Parse(string path, byte[] bytes)
    {
        if (bytes.Length > MaxBytes) throw new InvalidDataException("Binding file exceeds 64 KiB.");
        string content = Utf8.GetString(bytes);
        if (content.StartsWith('\uFEFF')) content = content[1..];
        string[] lines = content.Replace("\r\n", "\n").Split('\n');
        if (lines.Length < 2 || lines[0] is not (V1 or V2))
            throw new InvalidDataException("Unsupported binding file format.");
        var header = lines[1];
        var fields = header.Split('\t');
        if (fields.Length != 6 || fields[0] != "device" ||
            !Field(fields[1], 256) || !Field(fields[2], 256) ||
            fields[1] == "(unknown)" || fields[2] == "(unknown)" ||
            !Number(fields[3], 1, 512, out int buttons) ||
            !Number(fields[4], 0, 64, out _) || !Number(fields[5], 0, 64, out _))
            throw new InvalidDataException("Invalid device identity header.");
        string hash = Convert.ToHexString(SHA256.HashData(Utf8.GetBytes(header))).ToLowerInvariant();
        string slug = Regex.Replace(fields[1].ToLowerInvariant(), "[^a-z0-9]+", "-").Trim('-');
        if (slug.Length == 0) slug = "joystick";
        if (slug.Length > 40) slug = slug[..40];
        string name = System.IO.Path.GetFileName(path);
        if (name != hash + ".txt" && name != slug + "-" + hash[..12] + ".txt")
            throw new InvalidDataException("File name does not match the device identity fingerprint.");
        int limit = Math.Min(32, buttons);
        var result = new SortedDictionary<int, JoystickAssignment>();
        bool legacy = lines[0] == V1;
        for (int i = 2; i < lines.Length; i++)
        {
            if (i == lines.Length - 1 && lines[i].Length == 0) continue;
            var row = lines[i].Split('\t');
            if (row.Length != (legacy ? 2 : 3) || !Number(row[0], 1, limit, out int button))
                throw new InvalidDataException($"Invalid binding line {i + 1}.");
            var mode = legacy ? JoystickInputMode.Auto : row[2] switch
            {
                "AUTO" => JoystickInputMode.Auto, "CLICK" => JoystickInputMode.Click,
                "HOLD" => JoystickInputMode.Hold,
                _ => throw new InvalidDataException($"Unknown mode on line {i + 1}.")
            };
            if (!result.TryAdd(button, new JoystickAssignment(row[1], mode)))
                throw new InvalidDataException("Duplicate button.");
        }
        Validate(limit, result);
        return new(path, header, fields[1], limit, bytes, result);
    }

    private static bool Number(string text, int min, int max, out int n) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out n) &&
        n >= min && n <= max && text == n.ToString(CultureInfo.InvariantCulture);

    internal static IReadOnlyList<string> Changes(JoystickBindingFile original, IReadOnlyDictionary<int, JoystickAssignment> values)
    {
        var changes = new List<string>();
        foreach (int button in original.Assignments.Keys.Union(values.Keys).OrderBy(b => b))
        {
            original.Assignments.TryGetValue(button, out var old);
            values.TryGetValue(button, out var next);
            if (old == next) continue;
            string Show(JoystickAssignment? a) => a == null ? "(unassigned)" : $"{a.Id} [{a.Mode}]";
            changes.Add($"Button {button}: {Show(old)} → {Show(next)}");
        }
        return changes;
    }

    internal static byte[] Encode(JoystickBindingFile original, IReadOnlyDictionary<int, JoystickAssignment> values)
    {
        Validate(original.Limit, values);
        bool legacy = values.Values.All(v => v.Mode == JoystickInputMode.Auto);
        var text = new StringBuilder(legacy ? V1 : V2).Append('\n').Append(original.Header).Append('\n');
        foreach (var (button, value) in values.OrderBy(x => x.Key))
        {
            text.Append(button.ToString(CultureInfo.InvariantCulture)).Append('\t').Append(value.Id);
            if (!legacy) text.Append('\t').Append(value.Mode.ToString().ToUpperInvariant());
            text.Append('\n');
        }
        var bytes = Utf8.GetBytes(text.ToString());
        if (bytes.Length > MaxBytes) throw new InvalidDataException("Binding file exceeds size limit.");
        return bytes;
    }

    /// <summary>Caller must confirm Minecraft is closed; guard is repeated before replace.
    /// Best-effort stale check, not a cross-process lock. Never changes options.txt.</summary>
    internal static string Save(JoystickBindingFile original, IReadOnlyDictionary<int, JoystickAssignment> values,
        Action requireClosed)
    {
        byte[] bytes = Encode(original, values);
        requireClosed();
        var current = Load(original.Path);
        if (!current.Original.AsSpan().SequenceEqual(original.Original))
            throw new InvalidDataException("Binding file changed since loading. Reopen it before saving.");
        if (bytes.AsSpan().SequenceEqual(current.Original)) return "";
        string suffix = Guid.NewGuid().ToString("N");
        string temp = original.Path + "." + suffix + ".tmp";
        string backup = original.Path + "." + suffix + ".bak";
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(bytes);
                stream.Flush(flushToDisk: true);
            }
            requireClosed();
            if (!ReadBytes(original.Path).AsSpan().SequenceEqual(original.Original))
                throw new InvalidDataException("Binding file changed before save. Reopen it.");
            File.Replace(temp, original.Path, backup);
            if (!ReadBytes(original.Path).AsSpan().SequenceEqual(bytes))
                throw new IOException("Written bytes did not match the requested bindings. Original backup: " + backup);
            return backup;
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}
