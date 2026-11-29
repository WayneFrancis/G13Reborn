using G13Reborn.Device.Hid;

namespace G13Reborn.Config;

internal static class K8850ReadbackDecoder
{
    internal sealed record Assignment(int Layer, int Slot, string? Binding, string Note)
    {
        public string Key => $"{Layer}:{Slot}";
    }

    private static readonly Dictionary<byte, string> KeyNames = BuildKeyNames();
    private static Dictionary<byte, string> BuildKeyNames()
    {
        var names = Enumerable.Range(0, 26).Select(i => ((char)('A' + i)).ToString())
            .Concat(Enumerable.Range(0, 10).Select(i => i.ToString()))
            .Concat(Enumerable.Range(1, 24).Select(i => $"F{i}"))
            .Concat(Enumerable.Range(0, 10).Select(i => $"Numpad {i}"))
            .Concat(Enumerable.Range(1, 9).Select(i => $"International {i}"))
            .Concat(Enumerable.Range(1, 9).Select(i => $"Language {i}"))
            .Concat(new[] { "Enter", "Escape", "Backspace", "Tab", "Space", "Delete", "Home", "End",
                "PageUp", "PageDown", "Left", "Right", "Up", "Down", "Numpad Divide", "Numpad Multiply",
                "Numpad Subtract", "Numpad Add", "Numpad Enter", "Numpad Decimal", "Numpad Equals",
                "Num Lock", "Print Screen", "Scroll Lock", "Pause", "Insert", "Non-US Backslash",
                "Application/Menu", "Execute", "Help", "Menu", "Select", "Stop", "Again", "Undo",
                "Cut", "Copy", "Paste", "Find" });
        return names.ToDictionary(n => K8850Binding.Encode(1, 1, n)[9]);
    }

    public static Assignment Decode(byte[] report)
    {
        if (report.Length != 65) throw new InvalidDataException("Invalid readback report length.");
        int layer = report[3], slot = K8850ReadbackProtocol.ValidateAssignment(report, layer);
        Assignment Unsupported(string reason) => new(layer, slot, null, reason);
        string? binding;
        int count = report[6];
        switch (report[4])
        {
            case 1:
                if (report[5] > 1 || count is < 1 or > 18)
                    return Unsupported("Unsupported keyboard flags or token count.");
                var tokens = new List<byte>();
                var delays = new List<int>();
                for (int i = 0; i < count; i++)
                {
                    int offset = 7 + 3 * i;
                    int delay = (report[offset] << 8) | report[offset + 1];
                    byte token = report[offset + 2];
                    if (delay > K8850Protocol.MaxDelayMilliseconds || (delay != 0 && token is >= 0xf1 and <= 0xf8))
                        return Unsupported("Unsupported timing fields; retained in raw backup only.");
                    tokens.Add(token);
                    delays.Add(delay);
                }
                if (tokens.Contains((byte)0)) return Unsupported("Zero key token has unknown semantics.");
                var chords = new List<string>();
                var modifiers = new List<string>();
                string[] modifierNames = { "Ctrl", "Shift", "Alt", "Win", "RCtrl", "RShift", "RAlt", "RWin" };
                bool named = true;
                for (int i = 0; i < tokens.Count; i++)
                {
                    byte token = tokens[i];
                    if (token is >= 0xf1 and <= 0xf8) modifiers.Add(modifierNames[token - 0xf1]);
                    else if (KeyNames.TryGetValue(token, out string? key))
                    {
                        chords.Add(K8850Binding.WithTiming(string.Join("+", modifiers.Append(key)), delays[i]));
                        modifiers.Clear();
                    }
                    else { named = false; break; }
                }
                if (modifiers.Count != 0 && named) return Unsupported("Trailing modifier token.");
                if (!named && delays.Any(d => d != 0)) return Unsupported("Timed unknown key token; raw backup only.");
                binding = named ? string.Join(",", chords) : "hex: " + string.Join(" ", tokens.Select(t => t.ToString("X2")));
                break;
            case 2:
                if (report[5] > 1 || count != 2) return Unsupported("Unsupported media flags/count.");
                ushort usage = (ushort)(report[9] | (report[12] << 8));
                binding = K8850Binding.MediaUsages.FirstOrDefault(p => p.Value == usage).Key;
                if (binding == null) return Unsupported($"Unknown consumer usage {usage:X4}.");
                break;
            case 3:
                // Accept only the exact already-supported mouse packet layout.
                // No physical mouse readback sample has been verified yet.
                if (report[5] != 1 || count != 4)
                    return Unsupported("Unexpected mouse header.");
                try
                {
                    var mouse = new K8850MouseAction(report[12], unchecked((sbyte)report[15]),
                        unchecked((sbyte)report[18]), unchecked((sbyte)report[21]), report[9]);
                    mouse.Encode(slot, layer);
                    binding = mouse.Binding;
                }
                catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
                {
                    return Unsupported("Unsupported mouse action or modifier.");
                }
                break;
            default:
                return Unsupported($"Unknown binding type {report[4]}.");
        }

        // Compare every byte except the read/write command and the observed
        // keyboard/media flag. Do not silently discard unfamiliar data.
        var encoded = K8850Binding.Encode(slot, layer, binding);
        for (int i = 0; i < encoded.Length; i++)
            if (i != 1 && (i != 5 || report[4] == 3) && encoded[i] != report[i])
                return Unsupported($"Unrecognized data at byte {i}; raw backup only.");
        if (report[64] != 0) return Unsupported("Unrecognized final report byte.");
        return new(layer, slot, binding, report[4] == 3
            ? "Mouse payload decoded; physical readback verification pending."
            : report[5] == 1
            ? "Assignment decoded; flag 1 not understood and not preserved by uploads."
            : "Assignment decoded.");
    }

    public static bool Equivalent(Assignment hardware, string? local)
    {
        if (hardware.Binding == null || string.IsNullOrWhiteSpace(local)) return false;
        try
        {
            return K8850Binding.Encode(hardware.Slot, hardware.Layer, hardware.Binding)
                .SequenceEqual(K8850Binding.Encode(hardware.Slot, hardware.Layer, local));
        }
        catch { return false; }
    }
}
