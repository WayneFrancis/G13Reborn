namespace G13Reborn.Config;

/// <summary>Pure view and key-ID helpers; independent of WinForms and device state.</summary>
internal static class MinecraftCompanionView
{
    internal static CompanionJoystickDevice? UniqueVJoy(CompanionSnapshot? snapshot)
    {
        var devices = snapshot?.JoystickDevices?.Where(d => d.Name == "vJoy Device").ToArray();
        return devices?.Length == 1 ? devices[0] : null;
    }

    internal static string SavedJoystickLabel(CompanionSnapshot? snapshot, string kind, string parameter)
    {
        if (kind != "VJoyButton") return "";
        if (!int.TryParse(parameter, out int button) || button < 1 || button > 32) return "Invalid vJoy button";
        if (snapshot == null) return "Not read";
        var file = UniqueVJoy(snapshot)?.File;
        if (file == null) return "vJoy unavailable";
        if (button > file.Limit) return "Outside device range";
        if (!file.Assignments.TryGetValue(button, out var binding)) return "Unassigned";
        var action = snapshot.Actions.FirstOrDefault(a => a.Id == binding.Id);
        return (action?.Description ?? binding.Id + " (not registered)") + " [" + binding.Mode + "]";
    }

    internal static string ColumnValue(CompanionAction action, int column) => column switch
    {
        0 => action.Description, 1 => action.Category, 2 => action.Input,
        3 => action.Modifier, 4 => action.Context, 5 => action.Bound ? "Yes" : "No",
        6 => action.Id, _ => ""
    };

    internal static IReadOnlyList<CompanionAction> FilterAndSort(IEnumerable<CompanionAction> actions,
        string search, int searchColumn, string? category, int boundFilter, int sortColumn, bool descending)
    {
        string term = search.Trim();
        var rows = actions.Where(a =>
            (category == null || string.Equals(a.Category, category, StringComparison.Ordinal)) &&
            (boundFilter == 0 || a.Bound == (boundFilter == 1)) &&
            (term.Length == 0 || (searchColumn < 0
                ? Enumerable.Range(0, 7).Any(i => ColumnValue(a, i).Contains(term, StringComparison.OrdinalIgnoreCase))
                : ColumnValue(a, searchColumn).Contains(term, StringComparison.OrdinalIgnoreCase))));
        if (sortColumn < 0) return rows.ToArray();
        var ordered = descending
            ? rows.OrderByDescending(a => ColumnValue(a, sortColumn), StringComparer.OrdinalIgnoreCase)
            : rows.OrderBy(a => ColumnValue(a, sortColumn), StringComparer.OrdinalIgnoreCase);
        return ordered.ThenBy(a => a.Id, StringComparer.Ordinal).ToArray();
    }

    internal static IReadOnlyList<string> SupportedChoices { get; } = new[] { "(unbound)" }
        .Concat(Enumerable.Range(1, 24).Select(i => "key.keyboard.f" + i))
        .Concat(Enumerable.Range('a', 26).Select(i => "key.keyboard." + (char)i))
        .Concat(Enumerable.Range(0, 10).Select(i => "key.keyboard." + i))
        .Concat(new[] { "space", "tab", "enter", "escape", "backspace", "insert", "delete", "home",
            "end", "page.up", "page.down", "up", "down", "left", "right" }.Select(s => "key.keyboard." + s))
        .ToArray();

    internal static string NormalizeInput(string input)
    {
        string s = input.Trim().ToLowerInvariant();
        if (s == "" || s == "(unbound)") return "";
        if (s.StartsWith("key.keyboard.", StringComparison.Ordinal)) return s;
        return "key.keyboard." + s.TrimStart('.');
    }

    // Windows virtual-key codes; intentionally no inference for OEM, scancode,
    // keypad or extended keys with different Minecraft IDs.
    internal static string? FromVirtualKey(int vk)
    {
        if (vk >= 0x41 && vk <= 0x5a) return "key.keyboard." + (char)(vk + 32);
        if (vk >= 0x30 && vk <= 0x39) return "key.keyboard." + (char)vk;
        if (vk >= 0x70 && vk <= 0x87) return "key.keyboard.f" + (vk - 0x70 + 1);
        string? suffix = vk switch
        {
            0x08 => "backspace", 0x09 => "tab", 0x0d => "enter", 0x1b => "escape",
            0x20 => "space", 0x21 => "page.up", 0x22 => "page.down", 0x23 => "end",
            0x24 => "home", 0x25 => "left", 0x26 => "up", 0x27 => "right", 0x28 => "down",
            0x2d => "insert", 0x2e => "delete", _ => null
        };
        return suffix == null ? null : "key.keyboard." + suffix;
    }
}
