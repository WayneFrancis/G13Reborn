using G13Reborn.Mapping;

namespace G13Reborn.Config;

internal sealed record ConflictAssignment(string Control, string Binding, MappingKind? G13Kind = null);
internal sealed record AssignmentOverlap(string G13, string K8850, string Target, string Classification, string Note);
internal sealed record ConflictReport(IReadOnlyList<AssignmentOverlap> Overlaps,
    IReadOnlyList<string> Uncompared, int G13Comparable, int K8850Comparable);

/// <summary>Conservative, advisory comparison of configured outputs, not a device or game probe.</summary>
internal static class AssignmentConflicts
{
    [Flags]
    private enum Mods { None = 0, Control = 1, Shift = 2, Alt = 4, Win = 8 }
    private sealed record Target(string Key, Mods Modifiers, bool MinecraftAlias = false,
        bool Sided = false, bool Timed = false, bool Mouse = false, bool Wheel = false);
    private sealed record Candidate(ConflictAssignment Assignment, Target Target);

    internal static ConflictReport Compare(IEnumerable<ConflictAssignment> g13,
        IEnumerable<ConflictAssignment> k8850)
    {
        var skipped = new List<string>();
        var left = Collect(g13, true, skipped);
        var right = Collect(k8850, false, skipped);
        var overlaps = new List<AssignmentOverlap>();
        foreach (var g in left)
        foreach (var k in right)
        {
            if (g.Target.Key != k.Target.Key) continue;
            var a = g.Target;
            var b = k.Target;
            string classification = a.MinecraftAlias || b.MinecraftAlias ? "Minecraft alias" :
                a.Modifiers != b.Modifiers ? "Modifier overlap" :
                a.Sided || b.Sided ? "Modifier-side ambiguity" :
                a.Mouse || b.Mouse ? "Shared mouse target" : "Shared key";
            var notes = new List<string>();
            if (classification == "Minecraft alias")
                notes.Add("Observed K8850 Minecraft alias; G13 game recognition not verified.");
            if (a.Modifiers != b.Modifiers)
                notes.Add("Same base input, different modifiers; application context determines overlap.");
            else if (a.Sided || b.Sided)
                notes.Add("Windows generic modifiers and physical HID modifier sides may differ.");
            if (a.Mouse || b.Mouse)
                notes.Add(a.Wheel || b.Wheel ? "Same scroll direction; magnitude may differ." :
                    "Same mouse button; held versus device click behaviour may differ.");
            if (a.Timed || b.Timed) notes.Add("K8850 assignment includes a delay.");
            if (notes.Count == 0) notes.Add("May be intentional; input delivery and game context are not guaranteed.");
            overlaps.Add(new AssignmentOverlap(Display(g.Assignment), Display(k.Assignment),
                a.Key.TrimEnd(':'), classification, string.Join(" ", notes)));
        }
        return new ConflictReport(overlaps, skipped, left.Count, right.Count);
    }

    private static string Display(ConflictAssignment a) => $"{a.Control}: {a.Binding}";

    private static List<Candidate> Collect(IEnumerable<ConflictAssignment> assignments,
        bool g13, List<string> skipped)
    {
        var result = new List<Candidate>();
        foreach (var a in assignments)
        {
            if (g13 ? a.G13Kind == MappingKind.None : string.IsNullOrWhiteSpace(a.Binding)) continue;
            try
            {
                Target? target = g13 ? G13Target(a) : K8850Target(a.Binding);
                if (target != null) result.Add(new Candidate(a, target));
                else skipped.Add($"{(g13 ? "G13" : "K8850")} {Display(a)} — not comparable (macro, joystick, unsupported or unmapped output).");
            }
            catch (Exception ex) when (ex is ArgumentException or FormatException or OverflowException or InvalidOperationException)
            {
                skipped.Add($"{(g13 ? "G13" : "K8850")} {Display(a)} — invalid or unsupported assignment: {ex.Message}");
            }
        }
        return result;
    }

    private static Target? G13Target(ConflictAssignment a)
    {
        if (a.G13Kind == MappingKind.Keyboard)
        {
            int[] codes = KeyboardChord.Parse(a.Binding);
            int primary = codes.Single(k => !KeyboardChord.IsModifier(k));
            Mods mods = Mods.None;
            foreach (int code in codes.Where(KeyboardChord.IsModifier))
                mods |= code switch { 0x11 => Mods.Control, 0x10 => Mods.Shift,
                    0x12 => Mods.Alt, 0x5b => Mods.Win, _ => Mods.None };
            byte usage = WindowsToUsage(primary);
            string? key = usage == 0 ? null : MinecraftBindings.KeyboardUsageSignature(usage);
            return key == null ? null : new Target(key, mods, Sided: mods != Mods.None);
        }
        return a.G13Kind switch
        {
            MappingKind.MouseLeft => new Target("key.mouse.left:", Mods.None, Mouse: true),
            MappingKind.MouseRight => new Target("key.mouse.right:", Mods.None, Mouse: true),
            MappingKind.MouseMiddle => new Target("key.mouse.middle:", Mods.None, Mouse: true),
            MappingKind.WheelUp => new Target("wheel.up", Mods.None, Mouse: true, Wheel: true),
            MappingKind.WheelDown => new Target("wheel.down", Mods.None, Mouse: true, Wheel: true),
            _ => null
        };
    }

    // Only unambiguous, common VK/HID pairs. VK_RETURN cannot distinguish
    // keypad Enter; SendInput here is treated as ordinary Enter, not keypad.
    private static byte WindowsToUsage(int key) => key switch
    {
        >= 0x41 and <= 0x5a => (byte)(4 + key - 0x41),
        >= 0x31 and <= 0x39 => (byte)(0x1e + key - 0x31),
        0x30 => 0x27,
        >= 0x70 and <= 0x7b => (byte)(0x3a + key - 0x70),
        >= 0x7c and <= 0x87 => (byte)(0x68 + key - 0x7c),
        0x0d => 0x28, 0x1b => 0x29, 0x08 => 0x2a, 0x09 => 0x2b, 0x20 => 0x2c,
        0x2c => 0x46, 0x91 => 0x47, 0x13 => 0x48, 0x2d => 0x49, 0x24 => 0x4a,
        0x21 => 0x4b, 0x2e => 0x4c, 0x23 => 0x4d, 0x22 => 0x4e,
        0x27 => 0x4f, 0x25 => 0x50, 0x28 => 0x51, 0x26 => 0x52, 0x90 => 0x53,
        >= 0x61 and <= 0x69 => (byte)(0x59 + key - 0x61),
        0x60 => 0x62, 0x6f => 0x54, 0x6a => 0x55, 0x6d => 0x56,
        0x6b => 0x57, 0x6e => 0x63,
        _ => 0
    };

    private static Mods Modifier(byte code) => code switch
    {
        0xf1 or 0xf5 => Mods.Control, 0xf2 or 0xf6 => Mods.Shift,
        0xf3 or 0xf7 => Mods.Alt, 0xf4 or 0xf8 => Mods.Win, _ => Mods.None
    };

    private static Target? K8850Target(string binding)
    {
        // Encode only to a local byte array. Raw hex and named assignments use
        // the same conservative decoder. Multiple main keys are not flattened.
        byte[] report = K8850Binding.Encode(1, 1, binding);
        if (report[4] == 1)
        {
            int count = report[6];
            if (count < 1) return null;
            Mods mods = Mods.None;
            for (int i = 0; i < count - 1; i++)
            {
                Mods next = Modifier(report[9 + 3*i]);
                if (next == Mods.None) return null;
                mods |= next;
            }
            int offset = 9 + 3*(count - 1);
            byte usage = report[offset];
            if (Modifier(usage) != Mods.None) return null;
            string? key = MinecraftBindings.KeyboardUsageSignature(usage);
            if (key == null) return null;
            return new Target(key, mods, MinecraftAlias: usage == 0x94,
                Sided: mods != Mods.None, Timed: report[offset - 2] != 0 || report[offset - 1] != 0);
        }
        if (report[4] == 3)
        {
            string? key = report[12] switch
            {
                1 => "key.mouse.left:", 2 => "key.mouse.right:", 4 => "key.mouse.middle:", _ => null
            };
            if (key != null) return new Target(key, Modifier(report[9]), Mouse: true);
            sbyte wheel = unchecked((sbyte)report[21]);
            if (wheel != 0) return new Target(wheel > 0 ? "wheel.up" : "wheel.down",
                Modifier(report[9]), Mouse: true, Wheel: true);
        }
        return null;
    }
}
