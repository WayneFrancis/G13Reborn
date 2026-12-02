using G13Reborn.Mapping;

namespace G13Reborn.Config;

internal sealed record MinecraftPhysicalPlan(int Button, bool NeedsCompanionSave, bool SharedRoute,
    IReadOnlyDictionary<int, JoystickAssignment> Assignments);

/// <summary>Plan a G13 route without replacing another saved Minecraft action or
/// allocating a button already used by another local G13 mapping.</summary>
internal static class MinecraftPhysicalAssignment
{
    internal static HashSet<int> Reserved(IEnumerable<MappingProfile> profiles, string profileName,
        int layer, int bit)
    {
        var result = new HashSet<int>();
        foreach (var profile in profiles)
        {
            var maps = new[] { profile.Buttons, profile.M2Buttons, profile.M3Buttons };
            for (int i = 0; i < maps.Length; i++)
            foreach (var entry in maps[i])
            {
                if (string.Equals(profile.Name, profileName, StringComparison.OrdinalIgnoreCase) &&
                    i + 1 == layer && entry.Key == bit) continue;
                if (entry.Value.Kind == MappingKind.VJoyButton &&
                    int.TryParse(entry.Value.Parameter, out int n) && n is >= 1 and <= 32)
                    result.Add(n);
            }
        }
        return result;
    }

    internal static MinecraftPhysicalPlan Plan(JoystickBindingFile file, JoystickAssignment action,
        int? preferred, IReadOnlySet<int> reserved)
    {
        var assignments = new SortedDictionary<int, JoystickAssignment>(
            file.Assignments.ToDictionary(x => x.Key, x => x.Value));
        foreach (var entry in assignments)
        {
            if (entry.Value.Id != action.Id) continue;
            if (entry.Value.Mode != action.Mode)
                throw new InvalidOperationException("This Minecraft action already has a different mode. Choose its existing mode or change it in Joystick assignments first.");
            return new(entry.Key, false, reserved.Contains(entry.Key), assignments);
        }
        bool Free(int n) => n >= 1 && n <= file.Limit && !reserved.Contains(n) && !assignments.ContainsKey(n);
        int button = preferred is int existing && Free(existing) ? existing :
            Enumerable.Range(1, file.Limit).FirstOrDefault(Free);
        if (button == 0)
            throw new InvalidOperationException("No unused vJoy button is available. Review existing G13 profiles/layers and Minecraft joystick assignments; nothing was changed.");
        assignments.Add(button, action);
        // Use the existing strict validator before showing a plan.
        MinecraftJoystickBindings.Encode(file, assignments);
        return new(button, true, false, assignments);
    }
}
