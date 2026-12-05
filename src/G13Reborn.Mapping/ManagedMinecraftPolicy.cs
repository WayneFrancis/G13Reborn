namespace G13Reborn.Mapping;

/// <summary>Only an explicitly opted-in active profile with a live vJoy feeder
/// and a recognized foreground Minecraft Java window may request managed input.</summary>
public static class ManagedMinecraftPolicy
{
    public static bool Eligible(MappingProfile? active, bool forwarding, bool virtualJoystick,
        ForegroundApplication foreground) =>
        forwarding && virtualJoystick && active?.ManageMinecraftActivation == true &&
        !foreground.IsOwnProcess &&
        ExecutableProfileMatcher.IsMinecraftJavaWindow(foreground.Executable, foreground.WindowTitle);

    public static bool Analog(MappingProfile profile) =>
        profile.ThumbstickMode == ThumbstickOutputMode.Analog && profile.MinecraftAnalogMovement;
}
