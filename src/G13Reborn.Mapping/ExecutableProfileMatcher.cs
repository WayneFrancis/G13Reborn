namespace G13Reborn.Mapping;

/// <summary>
/// Pure case-insensitive executable-to-profile matcher. Does not activate
/// profiles by itself; the Windows host supplies the foreground process name.
/// </summary>
public static class ExecutableProfileMatcher
{
    // A reserved association, not the name of the Minecraft launcher.
    public const string MinecraftJavaAssociation = "minecraft-java.exe";

    public static bool IsJavaExecutable(string? executable) =>
        string.Equals(executable, "java.exe", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(executable, "javaw.exe", StringComparison.OrdinalIgnoreCase);

    public static bool IsMinecraftJavaWindow(string? executable, string? title)
    {
        if (!IsJavaExecutable(executable) || string.IsNullOrWhiteSpace(title)) return false;
        string value = title.Trim();
        if (value.StartsWith("Minecraft Launcher", StringComparison.OrdinalIgnoreCase) ||
            value.StartsWith("Minecraft Server", StringComparison.OrdinalIgnoreCase))
            return false;
        return HasTitlePrefix(value, "Minecraft") || HasTitlePrefix(value, "All the Mods 10");
    }

    private static bool HasTitlePrefix(string value, string prefix) =>
        value.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) &&
        (value.Length == prefix.Length || char.IsWhiteSpace(value[prefix.Length]) ||
            value[prefix.Length] is '*' or '-' or ':');

    public static ForegroundProfileDecision ResolveForeground(
        ProfilesDocument document, string fallbackName, string activeName,
        ForegroundApplication foreground, bool automatic)
    {
        MappingProfile fallback = document.Profiles.First(p =>
            string.Equals(p.Name, fallbackName, StringComparison.OrdinalIgnoreCase));
        MappingProfile active = document.Profiles.FirstOrDefault(p =>
            string.Equals(p.Name, activeName, StringComparison.OrdinalIgnoreCase)) ?? fallback;
        if (!automatic) return new(fallback, "Manual fallback (auto-switch off)");
        if (foreground.IsOwnProcess) return new(active, "G13Reborn window; keeping active profile");
        if (string.IsNullOrWhiteSpace(foreground.Executable))
            return new(active, "Foreground unknown; keeping active profile");

        string executable;
        try { executable = NormalizeExecutableName(foreground.Executable); }
        catch (ArgumentException) { return new(active, "Foreground unknown; keeping active profile"); }

        bool minecraft = IsMinecraftJavaWindow(executable, foreground.WindowTitle);
        MappingProfile? Find(string association) => document.Profiles.FirstOrDefault(p =>
            p.ExecutableNames.Any(name => string.Equals(NormalizeExecutableName(name),
                association, StringComparison.OrdinalIgnoreCase)));
        if (minecraft && Find(MinecraftJavaAssociation) is { } game)
            return new(game, "Minecraft Java window matched (" + executable + ")");

        // The reserved token must never match a real executable by filename alone.
        if (executable != MinecraftJavaAssociation && Find(executable) is { } matched)
            return new(matched, IsJavaExecutable(executable)
                ? "Generic Java association matched (" + executable + ")"
                : "Executable matched (" + executable + ")");
        return new(fallback, "No association for " + executable + "; using fallback");
    }

    public static string NormalizeExecutableName(string input)
    {
        string value = (input ?? "").Trim();
        if (value.Length == 0)
            throw new ArgumentException("An executable name cannot be empty.");
        if (!value.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            value += ".exe";
        // Only executable file names, never paths, wildcards or arbitrary regex.
        if (value.Length > 255 ||
            value.Any(c => !(char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '-')) ||
            value.StartsWith('.') || value == ".exe")
            throw new ArgumentException(
                $"Invalid executable name '{input}'. Use a file name such as notepad.exe.");
        return value.ToLowerInvariant();
    }

    public static MappingProfile Resolve(
        ProfilesDocument document, string fallbackName, string? foregroundExecutable,
        bool automatic)
    {
        ArgumentNullException.ThrowIfNull(document);
        MappingProfile fallback = document.Profiles.First(p =>
            string.Equals(p.Name, fallbackName, StringComparison.OrdinalIgnoreCase));
        if (!automatic || string.IsNullOrWhiteSpace(foregroundExecutable))
            return fallback;

        string executable;
        try { executable = NormalizeExecutableName(foregroundExecutable); }
        catch (ArgumentException) { return fallback; }

        return document.Profiles.FirstOrDefault(p => p.ExecutableNames.Any(name =>
            string.Equals(NormalizeExecutableName(name), executable,
                StringComparison.OrdinalIgnoreCase))) ?? fallback;
    }
}

public sealed record ForegroundApplication(string? Executable, string? WindowTitle = null,
    bool IsOwnProcess = false);
public sealed record ForegroundProfileDecision(MappingProfile Profile, string Reason);

/// <summary>
/// A profile switch centres analog output until a fresh physical neutral sample.
/// Startup behavior is unchanged; digital output has its own neutral gate.
/// </summary>
public sealed class AnalogProfileSwitchGate
{
    private bool _blocked;
    public bool WaitingForNeutral => _blocked;
    public void Block() => _blocked = true;
    public void Reset() => _blocked = false;

    public bool Allows(byte rawX, byte rawY, double deadzone)
    {
        if (!_blocked) return true;
        double x = (rawX - 127.5) / 127.5, y = (rawY - 127.5) / 127.5;
        if (Math.Sqrt(x * x + y * y) <= Math.Max(.10, deadzone))
            _blocked = false;
        // The neutral sample itself still commands exact centre.
        return false;
    }
}

/// <summary>
/// On profile change, suppress already-held physical controls until release.
/// Prevents a key held in one app from triggering a new action in another.
/// </summary>
public sealed class ButtonReleaseGate
{
    private readonly HashSet<int> _heldDuringSwitch = new();

    public void BlockCurrentlyHeld(G13Reborn.Device.G13InputReport? lastReport)
    {
        _heldDuringSwitch.Clear();
        if (lastReport is null) return;
        for (int bit = 0; bit < 40; bit++)
            if (lastReport.IsPhysicalBitPressed(bit))
                _heldDuringSwitch.Add(bit);
    }

    public G13Reborn.Device.G13InputReport Filter(G13Reborn.Device.G13InputReport input)
    {
        if (_heldDuringSwitch.Count == 0) return input;

        foreach (int bit in _heldDuringSwitch.ToArray())
            if (!input.IsPhysicalBitPressed(bit))
                _heldDuringSwitch.Remove(bit);

        return _heldDuringSwitch.Count == 0
            ? input
            : input.WithoutButtons(_heldDuringSwitch);
    }

    public void Clear() => _heldDuringSwitch.Clear();
}
