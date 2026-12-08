using G13Reborn.Config;
using G13Reborn.Device;
using G13Reborn.Device.Hid;
using G13Reborn.VirtualController;
using G13Reborn.Mapping;

static void Check(bool condition, string description)
{
    if (!condition) throw new Exception("FAILED: " + description);
    Console.WriteLine("PASS: " + description);
}

var allKeys = new byte[] { 1, 127, 127, 0xFF, 0xFF, 0x3F, 0, 0 };
Check(G13InputReport.TryParse(allKeys, out var packet) && packet is not null,
    "parse input report");
Check(packet!.PressedGKeys.SequenceEqual(Enumerable.Range(1, 22)),
    "all 22 G keys simultaneously");
Check(!G13InputReport.TryParse(new byte[] { 2, 1, 2, 3, 4, 5, 6, 7 }, out _),
    "reject non-G13 report ID");

var centred = ThumbstickMapper.Map(127, 128);
Check(centred == (0, 0), "center is neutral after deadzone");
var right = ThumbstickMapper.Map(255, 127);
Check(right.X > .99 && Math.Abs(right.Y) < .02, "full-right maps to +X");
var left = ThumbstickMapper.Map(0, 128);
Check(left.X < -.99 && Math.Abs(left.Y) < .02, "full-left maps to -X");
var diagonally = ThumbstickMapper.Map(255, 0);
Check(Math.Sqrt(diagonally.X * diagonally.X + diagonally.Y * diagonally.Y) <= 1.0000001,
    "diagonal movement fits unit circle");
var inverted = ThumbstickMapper.Map(127, 0, invertY: true);
Check(inverted.Y > .99, "invert Y flips direction");
Console.WriteLine("All analog mapping and report parsing smoke tests passed.");

// Physical G13 button mapping: simultaneous keys, shared targets and exclusions.
var map = G13ButtonMappings.CreateDefault();
var twoKeys = new byte[] { 1, 127, 127, 0b0000_0011, 0, 0, 0, 0 };
Check(G13InputReport.TryParse(twoKeys, out var two) && two is not null,
    "two-key packet parses");
Check(two!.IsPhysicalBitPressed(0) && two.IsPhysicalBitPressed(1),
    "raw physical button bit lookup");
Check(map.GetPressedMask(two, 32) == 3u, "two keys map to two vJoy buttons");
Check(map.GetPressedMask(two, 1) == 1u, "unavailable vJoy buttons are ignored");
var duplicateMap = new G13ButtonMappings(
    new Dictionary<int, int> { [0] = 1, [1] = 1 });
Check(duplicateMap.GetPressedMask(two, 32) == 1u, "duplicate mappings are ORed");
var onlySecond = new byte[] { 1, 127, 127, 0b0000_0010, 0, 0, 0, 0 };
G13InputReport.TryParse(onlySecond, out var second);
Check(duplicateMap.GetPressedMask(second!, 32) == 1u,
    "shared virtual button stays pressed while second physical key is held");
Check(new G13ButtonMappings(new Dictionary<int, int>()).GetPressedMask(two, 32) == 0,
    "unmapped buttons do not produce virtual input");
var thumbButtons = new byte[] { 1, 127, 127, 0, 0, 0, 0, 0b0000_1110 };
G13InputReport.TryParse(thumbButtons, out var thumb);
Check(map.GetPressedMask(thumb!, 32) == ((1u << 22) | (1u << 23) | (1u << 24)),
    "three thumb controls map to buttons 23-25");

var stickOnly = new byte[] { 1, 127, 127, 0, 0, 0, 0, 0b0000_1000 };
Check(G13InputReport.TryParse(stickOnly, out var stick) && stick is not null,
    "stick depress packet parses");
Check(stick!.IsPhysicalBitPressed(35), "thumbstick press is physical bit 35");
Check(map.GetAssignment(35) == 25, "default thumbstick press maps to vJoy button 25");
Check(map.GetPressedMask(stick, 32) == (1u << 24), "stick click reaches virtual button 25");
Check(map.GetPressedMask(stick, 24) == 0u, "stick click unavailable if vJoy has only 24 buttons");


// Profiles and keyboard/mouse edge events (these do not invoke SendInput).
var profile = new MappingProfile { Name = "test" };
profile.Buttons[0] = new ButtonAction { Kind = MappingKind.Keyboard, Parameter = "Ctrl+A" };
profile.Buttons[1] = new ButtonAction { Kind = MappingKind.Keyboard, Parameter = "Ctrl+B" };
profile.Buttons[2] = new ButtonAction { Kind = MappingKind.MouseLeft };
profile.Buttons[3] = new ButtonAction { Kind = MappingKind.WheelDown };
profile.Buttons[35] = new ButtonAction { Kind = MappingKind.VJoyButton, Parameter = "25" };
profile.Validate();

var engine = new ButtonTransitionEngine(profile);
G13InputReport.TryParse(new byte[] { 1, 127, 127, 0b0000_0001, 0, 0, 0, 0 }, out var g1);
var firstEvents = engine.Apply(g1!);
Check(firstEvents.SequenceEqual(new[]
{
    new InputEvent(InputEventKind.KeyDown, 0x11),
    new InputEvent(InputEventKind.KeyDown, 0x41)
}), "Ctrl+A emits modifier before A");
Check(engine.Apply(g1!).Count == 0, "held key does not auto-repeat");

G13InputReport.TryParse(new byte[] { 1, 127, 127, 0b0000_0011, 0, 0, 0, 0 }, out var g1g2);
Check(engine.Apply(g1g2!).SequenceEqual(
    new[] { new InputEvent(InputEventKind.KeyDown, 0x42) }),
    "Ctrl+B shares existing Ctrl without duplicate key-down");

G13InputReport.TryParse(new byte[] { 1, 127, 127, 0b0000_0010, 0, 0, 0, 0 }, out var g2);
Check(engine.Apply(g2!).SequenceEqual(
    new[] { new InputEvent(InputEventKind.KeyUp, 0x41) }),
    "releasing G1 releases A but retains Ctrl and B");

Check(engine.ReleaseAll().SequenceEqual(new[]
{
    new InputEvent(InputEventKind.KeyUp, 0x42),
    new InputEvent(InputEventKind.KeyUp, 0x11)
}), "shutdown releases main keys before modifiers");

G13InputReport.TryParse(new byte[] { 1, 127, 127, 0b0000_1100, 0, 0, 0, 0 }, out var mouseWheel);
var mixed = engine.Apply(mouseWheel!);
Check(mixed.Contains(new InputEvent(InputEventKind.MouseDown, (int)MouseControl.Left)),
    "mouse down emitted");
Check(mixed.Contains(new InputEvent(InputEventKind.Wheel, -120)),
    "wheel down emitted once");
Check(engine.Apply(mouseWheel!).Count == 0,
    "held wheel button does not scroll repeatedly");
Check(engine.ReleaseAll().Contains(new InputEvent(InputEventKind.MouseUp, (int)MouseControl.Left)),
    "mouse up emitted on shutdown");

Check(profile.GetVirtualButtons(stick!, 32) == 1u << 24,
    "profile forwards stick click to vJoy button 25");

Check(KeyboardChord.Parse("Alt+Shift+F12").Length == 3,
    "keyboard chord accepts modifiers and function keys");
bool invalidChordRejected = false;
try { KeyboardChord.Parse("Ctrl+Alt"); }
catch (ArgumentException) { invalidChordRejected = true; }
Check(invalidChordRejected, "modifier-only mapping rejected");

var doc = new ProfilesDocument();
doc.Profiles.Add(profile);
doc.SelectedProfile = profile.Name;
ProfileStore.Validate(doc);
Check(profile.Clone("test copy").Buttons[0].Parameter == "Ctrl+A",
    "profile cloning copies mappings");
Console.WriteLine("All profile and key/mouse edge tests passed.");


// Automatic per-executable profile selection, duplicate rejection and button safety.
var fallbackProfile = MappingProfile.CreateDefault("Fallback");
var gameProfile = MappingProfile.CreateDefault("Game");
gameProfile.ExecutableNames.Add("notepad.exe");
var autoprofiles = new ProfilesDocument
{
    SelectedProfile = "Fallback",
    AutoSwitchEnabled = true,
    Profiles = new List<MappingProfile> { fallbackProfile, gameProfile }
};
ProfileStore.Validate(autoprofiles);
Check(ExecutableProfileMatcher.Resolve(autoprofiles, "Fallback", "NOTEPAD.EXE", true).Name == "Game",
    "matching executable selects game profile regardless of case");
Check(ExecutableProfileMatcher.Resolve(autoprofiles, "Fallback", "explorer.exe", true).Name == "Fallback",
    "unmatched executable returns manual fallback");
Check(ExecutableProfileMatcher.Resolve(autoprofiles, "Fallback", "notepad.exe", false).Name == "Fallback",
    "automatic matching is opt-in");
Check(ExecutableProfileMatcher.NormalizeExecutableName("Notepad") == "notepad.exe",
    "normalizing executable name without extension");
Check(gameProfile.Clone("Copy").ExecutableNames.SequenceEqual(gameProfile.ExecutableNames),
    "profile cloning includes executable association");
bool collisionRejected = false;
fallbackProfile.ExecutableNames.Add("NOTEPAD.EXE");
try { ProfileStore.Validate(autoprofiles); }
catch (ArgumentException) { collisionRejected = true; }
Check(collisionRejected, "duplicate executable assignments are rejected");
fallbackProfile.ExecutableNames.Clear();

var heldGate = new ButtonReleaseGate();
heldGate.BlockCurrentlyHeld(g1g2);
Check(!heldGate.Filter(g1g2!).IsPhysicalBitPressed(0) &&
    !heldGate.Filter(g1g2!).IsPhysicalBitPressed(1),
    "held keys suppressed immediately after profile change");
Check(!heldGate.Filter(g2!).IsPhysicalBitPressed(1),
    "still-held key remains suppressed even if another key released");
G13InputReport.TryParse(new byte[] { 1, 127, 127, 0, 0, 0, 0, 0 }, out var emptyReport);
heldGate.Filter(emptyReport!);
Check(heldGate.Filter(g2!).IsPhysicalBitPressed(1),
    "previously held key may trigger once physically released and pressed again");
// Foreground identity is separate from the editor/fallback selection.
var minecraftSwitchProfile = MappingProfile.CreateDefault("Minecraft Java");
minecraftSwitchProfile.ExecutableNames.Add(ExecutableProfileMatcher.MinecraftJavaAssociation);
var genericJavaSwitchProfile = MappingProfile.CreateDefault("Generic Java");
genericJavaSwitchProfile.ExecutableNames.Add("javaw.exe");
autoprofiles.Profiles.Add(minecraftSwitchProfile);
autoprofiles.Profiles.Add(genericJavaSwitchProfile);
ProfileStore.Validate(autoprofiles);
ForegroundProfileDecision SelectForeground(ForegroundApplication foreground, bool auto = true) =>
    ExecutableProfileMatcher.ResolveForeground(autoprofiles, "Fallback", "Game", foreground, auto);
Check(SelectForeground(new("javaw.exe", "Minecraft* 1.21.1 - Multiplayer")).Profile == minecraftSwitchProfile,
    "Minecraft window-specific association precedes generic Java");
Check(SelectForeground(new("JAVA.EXE", "All the Mods 10 - ATM10")).Profile == minecraftSwitchProfile,
    "ATM10 title recognized for Java executable");
Check(SelectForeground(new("javaw.exe", "Other Java application")).Profile == genericJavaSwitchProfile &&
    SelectForeground(new("javaw.exe", "Minecraft Launcher")).Profile == genericJavaSwitchProfile,
    "unrelated Java and launcher do not match Minecraft-specific profile");
Check(SelectForeground(new("notepad.exe", "Minecraft")).Profile == gameProfile,
    "window title alone does not identify Minecraft");
Check(SelectForeground(new("minecraft-java.exe", "Minecraft")).Profile == fallbackProfile,
    "reserved association cannot match a real executable by filename");
Check(SelectForeground(new(null, IsOwnProcess: true)).Profile == gameProfile &&
    SelectForeground(new(null)).Profile == gameProfile,
    "own windows and unavailable foreground preserve active profile");
Check(SelectForeground(new("explorer.exe")).Profile == fallbackProfile &&
    SelectForeground(new("javaw.exe", "Minecraft"), false).Profile == fallbackProfile,
    "known unmatched and manual mode choose fallback");
Check(autoprofiles.SelectedProfile == "Fallback" &&
    SelectForeground(new("notepad.exe")).Reason.Contains("matched"),
    "foreground resolution leaves selected editor unchanged and explains match");
var profileAnalogGate = new AnalogProfileSwitchGate();
Check(profileAnalogGate.Allows(255, 128, .10), "analog startup remains unchanged");
profileAnalogGate.Block();
Check(!profileAnalogGate.Allows(255, 128, .10) && profileAnalogGate.WaitingForNeutral,
    "profile transition blocks deflected analog");
Check(!profileAnalogGate.Allows(127, 128, .10) && !profileAnalogGate.WaitingForNeutral,
    "fresh neutral report clears gate while still commanding centre");
Check(profileAnalogGate.Allows(255, 128, .10), "analog resumes after neutral");
profileAnalogGate.Block();
profileAnalogGate.Reset();
Check(profileAnalogGate.Allows(255, 128, .10), "stop/start resets transition gate");
gameProfile.ManageMinecraftActivation = true;
Check(gameProfile.Clone("Managed copy").ManageMinecraftActivation, "Managed preference survives runtime clone");
Check(!fallbackProfile.ManageMinecraftActivation, "Managed mode defaults off");
var gameForeground = new ForegroundApplication("javaw.exe", "Minecraft 1.21.1");
Check(ManagedMinecraftPolicy.Eligible(gameProfile, true, true, gameForeground) &&
    !ManagedMinecraftPolicy.Eligible(gameProfile, false, true, gameForeground) &&
    !ManagedMinecraftPolicy.Eligible(gameProfile, true, false, gameForeground) &&
    !ManagedMinecraftPolicy.Eligible(fallbackProfile, true, true, gameForeground) &&
    !ManagedMinecraftPolicy.Eligible(gameProfile, true, true, new("notepad.exe")),
    "Managed activation requires opt-in, forwarding, vJoy and recognized Minecraft");
gameProfile.ManageMinecraftActivation = false;
var statusFixture = new CompanionSnapshot("1.21.1", "21.1", "0.22.0", Array.Empty<CompanionAction>(),
    JoystickTrialArmed: true, AnalogMovementEnabled: true);
Check(MinecraftCompanionView.DescribeActivation(statusFixture, true, false, true, true, false,
    "Managed input disarmed").Text.Contains("manual bindings armed"), "Old managed status cannot override manual arm");
Check(MinecraftCompanionView.DescribeActivation(statusFixture with { ManagedArmed = true, ManagedActive = false },
    true, false, true, true, false, "").Tone == MinecraftCompanionView.StatusTone.Warning,
    "Managed suspended is not active");
Check(MinecraftCompanionView.DescribeActivation(statusFixture, true, true, true, true, false, "").Tone
    == MinecraftCompanionView.StatusTone.Warning, "Stale snapshot never shows active green");
Check(MinecraftCompanionView.DescribeActivation(statusFixture, false, false, true, true, false, "").Tone
    == MinecraftCompanionView.StatusTone.Inactive, "No pairing never shows armed");
var permissionOnly = statusFixture with { JoystickTrialArmed = false, ManagedAllowed = true, AnalogMovementEnabled = false };
Check(MinecraftCompanionView.DescribeActivation(permissionOnly, true, false, false, true, false, "").Text.Contains("disarmed"),
    "Permission-only state explicitly disarmed while forwarding stopped");
Check(MinecraftCompanionView.DescribeActivation(statusFixture with { ManagedArmed = true, ManagedActive = true },
    true, false, false, true, false, "").Text.Contains("verify suspension"), "Unexpected active lease while stopped is visible");
Check(MinecraftCompanionClient.SafeDiagnostic("token " + new string('a', 64)) == "token [redacted]",
    "Status diagnostics redact hexadecimal pairing tokens");
ushort[] expectedFunctionScans = [0x64, 0x65, 0x66, 0x67, 0x68, 0x69, 0x6A, 0x6B, 0x6C, 0x6D, 0x6E, 0x76];
Check(Enumerable.Range(0x7C, 12).Select(vk => ExtendedFunctionKeys.ScanCode((ushort)vk)).SequenceEqual(expectedFunctionScans),
    "F13-F24 map to distinct GLFW-compatible set-1 scan codes");
Check(ExtendedFunctionKeys.ScanCode(0x7B) == 0 && ExtendedFunctionKeys.ScanCode(0x88) == 0 &&
    ExtendedFunctionKeys.ScanCode(0x41) == 0 && ExtendedFunctionKeys.ScanCode(0xA3) == 0,
    "Unrelated keyboard inputs keep existing virtual-key path");
Console.WriteLine("Automatic profile switching tests passed.");


// Macro persistence, validation and deterministic execution without Windows injection.
var textMacro = new MacroDefinition
{
    Name = "Greeting", Mode = MacroMode.Text, Text = "Hi!\r\nNext\tcolumn"
};
textMacro.Validate();
var textEvents = new List<InputEvent>();
var textChunks = new List<string>();
await MacroPlayback.ExecuteAsync(textMacro,
    textEvents.Add, textChunks.Add);
Check(string.Concat(textChunks) == "Hi!Nextcolumn",
    "text macro sends Unicode text without keyboard layout translation");
Check(textChunks.Count == "Hi!Nextcolumn".Length &&
      textChunks.All(x => x.Length == 1),
    "text macro emits paced characters rather than flooding one batch");
Check(textEvents.SequenceEqual(new[]
{
    new InputEvent(InputEventKind.KeyDown, 0x0D),
    new InputEvent(InputEventKind.KeyUp, 0x0D),
    new InputEvent(InputEventKind.KeyDown, 0x09),
    new InputEvent(InputEventKind.KeyUp, 0x09)
}), "text macro inserts Enter and Tab events");

var sequence = new MacroDefinition
{
    Name = "Test sequence", Mode = MacroMode.Steps,
    Steps = new()
    {
        new() { Kind = MacroStepKind.KeyDown, Parameter = "Ctrl" },
        new() { Kind = MacroStepKind.Delay, DelayAfterMs = 2 },
        new() { Kind = MacroStepKind.KeyPress, Parameter = "A" },
        new() { Kind = MacroStepKind.KeyUp, Parameter = "Ctrl" },
        new() { Kind = MacroStepKind.MouseClick, Parameter = "Left" },
        new() { Kind = MacroStepKind.MouseDoubleClick, Parameter = "Right" },
        new() { Kind = MacroStepKind.WheelDown }
    }
};
sequence.Validate();
var macroEvents = new List<InputEvent>();
await MacroPlayback.ExecuteAsync(sequence, macroEvents.Add, _ => { });
Check(macroEvents.SequenceEqual(new[]
{
    new InputEvent(InputEventKind.KeyDown, 0x11),
    new InputEvent(InputEventKind.KeyDown, 0x41),
    new InputEvent(InputEventKind.KeyUp, 0x41),
    new InputEvent(InputEventKind.KeyUp, 0x11),
    new InputEvent(InputEventKind.MouseDown, (int)MouseControl.Left),
    new InputEvent(InputEventKind.MouseUp, (int)MouseControl.Left),
    new InputEvent(InputEventKind.MouseDown, (int)MouseControl.Right),
    new InputEvent(InputEventKind.MouseUp, (int)MouseControl.Right),
    new InputEvent(InputEventKind.MouseDown, (int)MouseControl.Right),
    new InputEvent(InputEventKind.MouseUp, (int)MouseControl.Right),
    new InputEvent(InputEventKind.Wheel, -120)
}), "stepped macro emits keys, held modifiers, clicks and scroll in order");

var macroProfile = MappingProfile.CreateDefault("With macros");
macroProfile.Macros.Add(textMacro);
macroProfile.Macros.Add(sequence);
macroProfile.Buttons[0] = new ButtonAction
{
    Kind = MappingKind.Macro, Parameter = "Greeting"
};
macroProfile.Validate();
var cloneWithMacros = macroProfile.Clone("Copy of macro profile");
Check(cloneWithMacros.Macros.Count == 2 &&
      cloneWithMacros.Macros[0].Text == textMacro.Text,
    "macros survive profile clone");
Check(!ReferenceEquals(cloneWithMacros.Macros[0], textMacro),
    "clones do not share macro definitions");
var detector = new MacroTriggerDetector(macroProfile);
Check(detector.Detect(g1!).SequenceEqual(new[] { "Greeting" }),
    "macro triggers on initial physical press");
Check(detector.Detect(g1!).Count == 0,
    "held macro button never retriggers");
Check(detector.Detect(emptyReport!).Count == 0,
    "release arms next macro trigger");
Check(detector.Detect(g1!).SequenceEqual(new[] { "Greeting" }),
    "macro retriggers after release then press");

bool missingMacroRejected = false;
macroProfile.Buttons[0].Parameter = "Missing";
try { macroProfile.Validate(); }
catch (ArgumentException) { missingMacroRejected = true; }
Check(missingMacroRejected, "mapping referring to a missing macro is rejected");
macroProfile.Buttons[0].Parameter = "Greeting";

using var preCancelled = new CancellationTokenSource();
preCancelled.Cancel();
bool cancelled = false;
try
{
    await MacroPlayback.ExecuteAsync(sequence,
        _ => throw new Exception("cancelled macro unexpectedly emitted input"),
        _ => throw new Exception("cancelled macro emitted text"), preCancelled.Token);
}
catch (OperationCanceledException) { cancelled = true; }
Check(cancelled, "pre-cancelled macro emits no output");

var documentWithMacros = new ProfilesDocument
{
    SelectedProfile = macroProfile.Name,
    Profiles = new() { macroProfile }
};
ProfileStore.Validate(documentWithMacros);
string encoded = System.Text.Json.JsonSerializer.Serialize(documentWithMacros);
Check(encoded.Contains("Greeting") && encoded.Contains("Steps"),
    "macro definitions are serialized inside saved profiles");
Console.WriteLine("Macro validation, playback, cancellation and persistence tests passed.");


// Regression: a short greeting MUST NOT be blasted as one huge SendInput
// event array; editors such as Notepad have been observed losing characters.
var greeting = new MacroDefinition
{
    Name = "Burst regression", Mode = MacroMode.Text, Text = "Hello from G13Reborn!!!"
};
var greetingChunks = new List<string>();
await MacroPlayback.ExecuteAsync(greeting, _ => { }, greetingChunks.Add);
Check(string.Concat(greetingChunks) == greeting.Text &&
      greetingChunks.Count == greeting.Text.Length &&
      greetingChunks.All(x => x.Length == 1),
    "text macro emits one character per paced SendInput call");
Check(greeting.TextDelayMs == 25, "new text macros default to 25 ms pacing");

// Legacy macros were serialized without a pacing field, so 0 must still
// provide safe pacing rather than reverting to the old broken bursts.
greeting.TextDelayMs = 0;
greetingChunks.Clear();
await MacroPlayback.ExecuteAsync(greeting, _ => { }, greetingChunks.Add);
Check(greetingChunks.Count == greeting.Text.Length,
    "legacy zero-delay text macros use paced output");
greeting.Text = "A\ud83d\ude00B";
greetingChunks.Clear();
await MacroPlayback.ExecuteAsync(greeting, _ => { }, greetingChunks.Add);
Check(greetingChunks.SequenceEqual(new[] { "A", "\ud83d\ude00", "B" }),
    "Unicode surrogate pair is sent as one paced scalar");
greeting.Text = "A\r\nB\tC";
greetingChunks.Clear();
var greetingKeys = new List<InputEvent>();
await MacroPlayback.ExecuteAsync(greeting, greetingKeys.Add, greetingChunks.Add);
Check(string.Concat(greetingChunks) == "ABC" &&
      greetingKeys.Count == 4,
    "newlines and tab keys are emitted once each");

// While a text macro runs, normal mapped G-key events must not interrupt
// its text. Completed macros replay them; cancelled macros discard them.
var deferred = new DeferredMappedInput();
var bDown = new InputEvent(InputEventKind.KeyDown, 0x42);
var bUp = new InputEvent(InputEventKind.KeyUp, 0x42);
Check(deferred.Receive(bDown).SequenceEqual(new[] { bDown }),
    "outside a macro ordinary mapped input passes immediately");
deferred.Begin();
Check(deferred.Receive(bDown).Count == 0 &&
      deferred.Receive(bUp).Count == 0,
    "ordinary mapped keys cannot interrupt paced macro text");
Check(deferred.End(replay: true).SequenceEqual(new[] { bDown, bUp }),
    "normal mapped keys replay in original order after macro completes");
deferred.Begin();
deferred.Receive(bDown);
Check(deferred.End(replay: false).Count == 0 &&
      deferred.Receive(bUp).SequenceEqual(new[] { bUp }),
    "stop or profile switch discards deferred key actions");
Console.WriteLine("Paced text and input deferral regression tests passed.");


// Macro recorder: input transitions, repeat suppression, timing and safety.
var capture = new MacroRecordingSession();
Check(capture.RecordKeyboard(0x11, true, 10), "recorder captures Ctrl press");
Check(!capture.RecordKeyboard(0x11, true, 20),
    "keyboard auto-repeat is not recorded as a second key-down");
Check(capture.RecordKeyboard(0x53, true, 120), "recorder captures S press");
Check(capture.RecordKeyboard(0x53, false, 190), "recorder captures S release");
Check(capture.RecordKeyboard(0x11, false, 200), "recorder captures Ctrl release");
Check(capture.RecordMouseButton("Left", true, 270),
    "recorder captures mouse down");
Check(capture.RecordMouseButton("Left", false, 300),
    "recorder captures mouse up");
Check(capture.RecordWheel(-120, 400), "recorder captures wheel");
var captureSteps = capture.Finish(410);
Check(captureSteps.Count == 7, "macro recorder captures seven distinct transitions");
Check(captureSteps.Select(x => x.Kind).SequenceEqual(new[]
{
    MacroStepKind.KeyDown, MacroStepKind.KeyDown, MacroStepKind.KeyUp,
    MacroStepKind.KeyUp, MacroStepKind.MouseDown, MacroStepKind.MouseUp,
    MacroStepKind.WheelDown
}), "recorded steps have correct event order");
Check(captureSteps.Select(x => x.DelayAfterMs).SequenceEqual(new[]
{
    110, 70, 10, 70, 30, 100, 0
}), "recorder preserves elapsed time between steps");
Check(!capture.RecordKeyboard(0x41, true, 420),
    "finished recorder ignores subsequent input");
Check(capture.Steps.Count == captureSteps.Count,
    "recorded steps remain available after recording ends");

var unfinished = new MacroRecordingSession();
Check(unfinished.RecordKeyboard(0x11, true, 1),
    "unfinished sequence begins with modifier down");
Check(unfinished.RecordMouseButton("Right", true, 20),
    "unfinished sequence begins with right mouse down");
var balanced = unfinished.Finish(50);
Check(balanced.Select(x => x.Kind).SequenceEqual(new[]
{
    MacroStepKind.KeyDown, MacroStepKind.MouseDown,
    MacroStepKind.KeyUp, MacroStepKind.MouseUp
}), "stopping recorder balances held modifier and mouse button");
Check(unfinished.Finish(60).Count == balanced.Count,
    "recorder Finish is idempotent");
var earlyClose = new MacroRecordingSession();
Check(!earlyClose.RecordKeyboard(0x41, true, 61_000),
    "recorder rejects events after the one-minute recording limit");

var recordedSequence = new MacroDefinition
{
    Name = "Recorded Ctrl+S", Mode = MacroMode.Steps,
    Steps = captureSteps.ToList()
};
recordedSequence.Validate();
var playbackEvents = new List<InputEvent>();
await MacroPlayback.ExecuteAsync(recordedSequence,
    playbackEvents.Add, _ => { });
Check(playbackEvents.Select(x => x.Kind).SequenceEqual(new[]
{
    InputEventKind.KeyDown, InputEventKind.KeyDown,
    InputEventKind.KeyUp, InputEventKind.KeyUp,
    InputEventKind.MouseDown, InputEventKind.MouseUp, InputEventKind.Wheel
}), "recorded control sequence is playable");

var cancellingSequence = new MacroDefinition
{
    Name = "Cancellation", Mode = MacroMode.Steps,
    Steps = new List<MacroStep>
    {
        new() { Kind = MacroStepKind.Delay, DelayAfterMs = 10_000 },
        new() { Kind = MacroStepKind.KeyPress, Parameter = "A" }
    }
};
using var cancelMidDelay = new CancellationTokenSource();
var duringWait = new List<InputEvent>();
Task cancelledTask = MacroPlayback.ExecuteAsync(cancellingSequence,
    duringWait.Add, _ => { }, cancelMidDelay.Token);
cancelMidDelay.Cancel();
bool stoppedDuringDelay = false;
try { await cancelledTask; }
catch (OperationCanceledException) { stoppedDuringDelay = true; }
Check(stoppedDuringDelay && duringWait.Count == 0,
    "cancelling during a long delay prevents later input");
Console.WriteLine("Macro recording and long-sequence cancellation tests passed.");


// Sequence editing regressions: record into a brand-new empty Steps macro,
// insert into an existing macro without replacing its surrounding actions,
// and standardize key-down/key-up delays independently.
var emptyDraft = new MacroDefinition
{
    Name = "AdvMacro", Mode = MacroMode.Steps, Steps = new()
};
bool emptyDraftRejected = false;
try { emptyDraft.Validate(); }
catch (ArgumentException) { emptyDraftRejected = true; }
Check(emptyDraftRejected, "empty Steps macro cannot be saved before recording");
emptyDraft.Validate(allowEmptySteps: true);
Check(true, "empty Steps macro is valid as an editor draft before recording");

var newCapture = new[]
{
    new MacroStep { Kind = MacroStepKind.KeyDown, Parameter = "A", DelayAfterMs = 7 },
    new MacroStep { Kind = MacroStepKind.KeyUp, Parameter = "A", DelayAfterMs = 11 }
};
var built = SequenceEditOperations.InsertRecording(
    emptyDraft.Steps, newCapture, null);
Check(built.Count == 2 && built[0].Kind == MacroStepKind.KeyDown &&
    built[1].Kind == MacroStepKind.KeyUp,
    "new recording can populate empty Steps macro without preexisting actions");
emptyDraft.Steps = built;
emptyDraft.Validate();

var originalSequence = new List<MacroStep>
{
    new() { Kind = MacroStepKind.KeyDown, Parameter = "Ctrl", DelayAfterMs = 20 },
    new() { Kind = MacroStepKind.KeyUp, Parameter = "Ctrl", DelayAfterMs = 30 },
    new() { Kind = MacroStepKind.WheelUp, DelayAfterMs = 40 }
};
var insert = SequenceEditOperations.InsertRecording(
    originalSequence, newCapture, selectedIndex: 0);
Check(insert.Count == 5 &&
    insert.Select(s => s.Kind).SequenceEqual(new[]
    {
        MacroStepKind.KeyDown, MacroStepKind.KeyDown,
        MacroStepKind.KeyUp, MacroStepKind.KeyUp, MacroStepKind.WheelUp
    }), "recording is inserted after selected step and preserves later actions");
Check(originalSequence.Count == 3 && newCapture[0].DelayAfterMs == 7 &&
    !ReferenceEquals(insert[1], newCapture[0]),
    "insertion does not mutate existing or newly recorded steps");
var appended = SequenceEditOperations.InsertRecording(
    originalSequence, newCapture, selectedIndex: null);
Check(appended.Select(s => s.Kind).SequenceEqual(new[]
{
    MacroStepKind.KeyDown, MacroStepKind.KeyUp, MacroStepKind.WheelUp,
    MacroStepKind.KeyDown, MacroStepKind.KeyUp
}), "recording appends when no step is explicitly selected");
bool invalidIndexRejected = false;
try { SequenceEditOperations.InsertRecording(originalSequence, newCapture, 3); }
catch (ArgumentOutOfRangeException) { invalidIndexRejected = true; }
Check(invalidIndexRejected, "invalid insertion indices are rejected");
bool capacityRejected = false;
var atCapacity = Enumerable.Range(0, 200).Select(_ =>
    new MacroStep { Kind = MacroStepKind.Delay }).ToArray();
try { SequenceEditOperations.InsertRecording(atCapacity, newCapture, null); }
catch (ArgumentException) { capacityRejected = true; }
Check(capacityRejected, "recording insertion enforces the 200-step limit");

var standard = insert.Select(x => x.Clone()).ToList();
int downCount = SequenceEditOperations.ApplyKeyboardDelay(
    standard, MacroStepKind.KeyDown, 25);
Check(downCount == 2 &&
    standard[0].DelayAfterMs == 25 &&
    standard[1].DelayAfterMs == 25 &&
    standard[2].DelayAfterMs == 11 &&
    standard[4].DelayAfterMs == 40,
    "KeyDown apply only changes delays after keyboard key-down events");
int upCount = SequenceEditOperations.ApplyKeyboardDelay(
    standard, MacroStepKind.KeyUp, 25);
Check(upCount == 2 &&
    standard[2].DelayAfterMs == 25 &&
    standard[3].DelayAfterMs == 25 &&
    standard[4].DelayAfterMs == 40,
    "KeyUp apply only changes delays after keyboard key-up events");
Check(originalSequence[0].DelayAfterMs == 20,
    "normalizing an inserted macro leaves the original macro unchanged");
Console.WriteLine("Record insertion and independent key timing tests passed.");


// Regression: clicking "Stop and use recording" from another foreground
// application must not capture its own left-mouse down/up transitions.
Check(RecordingEventFilter.ShouldCaptureMouse(true, true, false, false),
    "mouse clicks in the target application are recorded");
Check(!RecordingEventFilter.ShouldCaptureMouse(true, true, true, false),
    "Stop click is rejected even before recorder gains foreground focus");
Check(!RecordingEventFilter.ShouldCaptureMouse(true, false, true, false),
    "recorder window clicks are never captured");
Check(!RecordingEventFilter.ShouldCaptureMouse(true, true, false, true),
    "injected mouse events remain excluded");
Check(!RecordingEventFilter.ShouldCaptureMouse(false, true, false, false),
    "mouse is not recorded once recording is stopped");

// The user may wait several seconds between finishing the actual sequence
// and clicking Stop. This must not create a long final delay or extra actions.
var stopButtonRegression = new MacroRecordingSession();
Check(stopButtonRegression.RecordKeyboard(0x41, true, 10),
    "capture key down before final Stop click");
Check(stopButtonRegression.RecordKeyboard(0x41, false, 40),
    "capture key up before final Stop click");
var cleanStopSteps = stopButtonRegression.Finish(15_000);
Check(cleanStopSteps.Count == 2 &&
      cleanStopSteps[0].DelayAfterMs == 30 &&
      cleanStopSteps[1].DelayAfterMs == 0,
    "finishing after a long idle interval appends no Stop mouse events or final delay");

var pendingKeyRelease = new MacroRecordingSession();
pendingKeyRelease.RecordKeyboard(0x41, true, 10);
var balancedWithoutLongWait = pendingKeyRelease.Finish(12_000);
Check(balancedWithoutLongWait.Count == 2 &&
      balancedWithoutLongWait[0].DelayAfterMs == 25 &&
      balancedWithoutLongWait[1].Kind == MacroStepKind.KeyUp &&
      balancedWithoutLongWait[1].DelayAfterMs == 0,
    "synthetic final release uses at most 25 ms, not time spent clicking Stop");

var pendingMouseRelease = new MacroRecordingSession();
pendingMouseRelease.RecordMouseButton("Left", true, 12);
var shortMouseRelease = pendingMouseRelease.Finish(20_000);
Check(shortMouseRelease.Count == 2 &&
      shortMouseRelease[0].DelayAfterMs == 25 &&
      shortMouseRelease[1].Kind == MacroStepKind.MouseUp,
    "unfinished genuine mouse press releases without long Stop-button delay");
Console.WriteLine("Recorder Stop button isolation and final-delay regressions passed.");


// Editor-driven preview tests. No native Windows input is emitted: the runner
// receives delegates so cancellation and cleanup can be tested deterministically.
var previewOutput = new List<InputEvent>();
var previewText = new List<string>();
var preview = new MacroPreviewRunner(previewOutput.Add, previewText.Add);
var simplePreview = new MacroDefinition
{
    Name = "Preview text", Mode = MacroMode.Text, Text = "Z"
};
await preview.RunAsync(simplePreview);
Check(previewText.SequenceEqual(new[] { "Z" }) &&
      previewOutput.Count == 0 && !preview.IsRunning,
    "editor preview sends text through the injected output callback");
preview.Cancel();
Check(previewOutput.Count == 0,
    "cancelling an already completed preview is a no-op");

// A long KeyDown must be released immediately when the preview is cancelled,
// even though the KeyUp step was never reached.
var heldPreview = new MacroDefinition
{
    Name = "Held Ctrl", Mode = MacroMode.Steps,
    Steps = new()
    {
        new() { Kind = MacroStepKind.KeyDown, Parameter = "Ctrl", DelayAfterMs = 30_000 },
        new() { Kind = MacroStepKind.KeyUp, Parameter = "Ctrl" },
        new() { Kind = MacroStepKind.KeyPress, Parameter = "Z" }
    }
};
previewOutput.Clear();
Task heldTask = preview.RunAsync(heldPreview);
Check(preview.IsRunning &&
      previewOutput.SequenceEqual(new[]
      {
          new InputEvent(InputEventKind.KeyDown, 0x11)
      }), "preview starts with a held Ctrl input");

bool overlapRejected = false;
try { await preview.RunAsync(simplePreview); }
catch (InvalidOperationException) { overlapRejected = true; }
Check(overlapRejected, "concurrent macro tests are rejected");

preview.Cancel();
bool previewCancelled = false;
try { await heldTask; }
catch (OperationCanceledException) { previewCancelled = true; }
Check(previewCancelled && !preview.IsRunning &&
      previewOutput.SequenceEqual(new[]
      {
          new InputEvent(InputEventKind.KeyDown, 0x11),
          new InputEvent(InputEventKind.KeyUp, 0x11)
      }), "cancel during a long key hold immediately releases Ctrl and suppresses later steps");

var mousePreview = new MacroDefinition
{
    Name = "Mouse preview", Mode = MacroMode.Steps,
    Steps = new()
    {
        new() { Kind = MacroStepKind.MouseClick, Parameter = "Left" }
    }
};
previewOutput.Clear();
Task mouseTask = preview.RunAsync(mousePreview);
Check(previewOutput.Count == 1 &&
      previewOutput[0] == new InputEvent(
          InputEventKind.MouseDown, (int)MouseControl.Left),
    "mouse preview emits the button-down before click delay");
preview.Cancel();
bool mouseCancelled = false;
try { await mouseTask; }
catch (OperationCanceledException) { mouseCancelled = true; }
Check(mouseCancelled && previewOutput.Count == 2 &&
      previewOutput[1] == new InputEvent(
          InputEventKind.MouseUp, (int)MouseControl.Left),
    "cancel during mouse click releases the button exactly once");

var unfinishedPreview = new MacroDefinition
{
    Name = "Unbalanced preview", Mode = MacroMode.Steps,
    Steps = new()
    {
        new() { Kind = MacroStepKind.KeyDown, Parameter = "Ctrl" },
        new() { Kind = MacroStepKind.MouseDown, Parameter = "Right" }
    }
};
previewOutput.Clear();
await preview.RunAsync(unfinishedPreview);
Check(previewOutput.Count == 4 &&
      previewOutput[2] == new InputEvent(
          InputEventKind.KeyUp, 0x11) &&
      previewOutput[3] == new InputEvent(
          InputEventKind.MouseUp, (int)MouseControl.Right),
    "normal preview completion releases all deliberately unbalanced held inputs");

var errorOutput = new List<InputEvent>();
var failingPreview = new MacroPreviewRunner(e =>
{
    errorOutput.Add(e);
    if (e.Kind == InputEventKind.KeyDown)
        throw new InvalidOperationException("Simulated injection failure");
}, _ => { });
var errorMacro = new MacroDefinition
{
    Name = "Failing preview", Mode = MacroMode.Steps,
    Steps = new()
    {
        new() { Kind = MacroStepKind.KeyDown, Parameter = "A" }
    }
};
bool errorPropagated = false;
try { await failingPreview.RunAsync(errorMacro); }
catch (InvalidOperationException) { errorPropagated = true; }
Check(errorPropagated && !failingPreview.IsRunning &&
      errorOutput.SequenceEqual(new[]
      {
          new InputEvent(InputEventKind.KeyDown, 0x41),
          new InputEvent(InputEventKind.KeyUp, 0x41)
      }), "output failure still triggers a best-effort key release");
Console.WriteLine("Direct macro preview, cancellation, and held-input cleanup tests passed.");


// Manual insertion regressions. These positions are also used by the
// WinForms button handler, so no-row-selection is never confused with row 1.
Check(SequenceEditOperations.GetInsertionIndex(0, null, before: false) == 0,
    "Add step to an empty macro inserts first step");
Check(SequenceEditOperations.GetInsertionIndex(0, null, before: true) == 0,
    "Insert before on empty macro also inserts first step");
Check(SequenceEditOperations.GetInsertionIndex(4, null, before: false) == 4,
    "Add step with no selection appends after last step");
Check(SequenceEditOperations.GetInsertionIndex(4, null, before: true) == 0,
    "Insert before without selection prepends at start");
Check(SequenceEditOperations.GetInsertionIndex(4, 0, before: false) == 1,
    "Add step with first row selected inserts after first row");
Check(SequenceEditOperations.GetInsertionIndex(4, 0, before: true) == 0,
    "Insert before with first row selected inserts ahead of first row");
Check(SequenceEditOperations.GetInsertionIndex(4, 2, before: false) == 3 &&
      SequenceEditOperations.GetInsertionIndex(4, 2, before: true) == 2,
    "selected middle row supports before and after insertion");
Check(SequenceEditOperations.GetInsertionIndex(4, 3, before: false) == 4 &&
      SequenceEditOperations.GetInsertionIndex(4, 3, before: true) == 3,
    "selected final row supports before and after insertion");

bool wrongManualIndexRejected = false;
try { SequenceEditOperations.GetInsertionIndex(4, 4, before: false); }
catch (ArgumentOutOfRangeException) { wrongManualIndexRejected = true; }
Check(wrongManualIndexRejected, "manual insertion rejects invalid selected row");

bool tooManyManualStepsRejected = false;
try { SequenceEditOperations.GetInsertionIndex(200, null, before: true); }
catch (ArgumentOutOfRangeException) { tooManyManualStepsRejected = true; }
Check(tooManyManualStepsRejected, "manual insertion preserves 200-step macro limit");

// Preview progress reports each step in execution order without changing
// input playback or the cancellation/held-release behaviour.
var progressMacro = new MacroDefinition
{
    Name = "Progress", Mode = MacroMode.Steps,
    Steps = new List<MacroStep>
    {
        new() { Kind = MacroStepKind.KeyDown, Parameter = "A" },
        new() { Kind = MacroStepKind.KeyUp, Parameter = "A" },
        new() { Kind = MacroStepKind.Delay, DelayAfterMs = 1 },
        new() { Kind = MacroStepKind.WheelUp }
    }
};
var progress = new List<int>();
var progressEvents = new List<InputEvent>();
var progressed = new MacroPreviewRunner(progressEvents.Add, _ => { });
await progressed.RunAsync(progressMacro, default,
    (index, step) =>
    {
        progress.Add(index);
        Check(progressMacro.Steps[index].Kind == step.Kind,
            $"preview progress correctly reports action {index + 1}");
    });
Check(progress.SequenceEqual(new[] { 0, 1, 2, 3 }),
    "preview reports every step once in order");
Check(progressEvents.SequenceEqual(new[]
{
    new InputEvent(InputEventKind.KeyDown, 0x41),
    new InputEvent(InputEventKind.KeyUp, 0x41),
    new InputEvent(InputEventKind.Wheel, 120)
}), "progress observers do not affect emitted macro events");
Console.WriteLine("Manual insertion and macro playback progress regressions passed.");


// Multi-row macro editor regressions and clipboard storage.
var sourceRows = new List<MacroStep>
{
    new() { Kind = MacroStepKind.KeyDown, Parameter = "A", DelayAfterMs = 19 },
    new() { Kind = MacroStepKind.KeyUp, Parameter = "A", DelayAfterMs = 31 },
    new() { Kind = MacroStepKind.KeyDown, Parameter = "B", DelayAfterMs = 42 },
    new() { Kind = MacroStepKind.KeyUp, Parameter = "B", DelayAfterMs = 53 },
    new() { Kind = MacroStepKind.MouseClick, Parameter = "Left", DelayAfterMs = 65 }
};
var multiCopied = SequenceEditOperations.CopySelected(
    sourceRows, new[] { 3, 1, 3 });
Check(multiCopied.Count == 2 &&
      multiCopied[0].Parameter == "A" &&
      multiCopied[0].DelayAfterMs == 31 &&
      multiCopied[1].Parameter == "B" &&
      multiCopied[1].DelayAfterMs == 53,
    "Ctrl+C copies disjoint rows in sequence order with exact delays");
Check(!ReferenceEquals(multiCopied[0], sourceRows[1]),
    "copied macro rows are deep copies");

var afterDelete = SequenceEditOperations.RemoveSelected(
    sourceRows, new[] { 3, 1 });
Check(afterDelete.Count == 3 &&
      afterDelete.Select(s => s.Kind).SequenceEqual(new[]
      {
          MacroStepKind.KeyDown,
          MacroStepKind.KeyDown,
          MacroStepKind.MouseClick
      }) &&
      sourceRows.Count == 5,
    "Del and Ctrl+X remove all selected rows without modifying source snapshots");
Check(SequenceEditOperations.RemoveSelected(sourceRows,
    Enumerable.Range(0, sourceRows.Count)).Count == 0,
    "multi-row deletion can temporarily leave an empty editing draft");

var pastedMiddle = SequenceEditOperations.PasteSteps(
    sourceRows, multiCopied, new[] { 0, 2 });
Check(pastedMiddle.Count == 7 &&
      pastedMiddle[3].Kind == MacroStepKind.KeyUp &&
      pastedMiddle[3].Parameter == "A" &&
      pastedMiddle[4].Parameter == "B" &&
      pastedMiddle[5].Kind == MacroStepKind.KeyUp,
    "Ctrl+V pastes after last selected row, preserving following steps");
var pastedAppend = SequenceEditOperations.PasteSteps(
    sourceRows, multiCopied, Array.Empty<int>());
Check(pastedAppend.Count == 7 &&
      pastedAppend[5].DelayAfterMs == 31 &&
      pastedAppend[6].DelayAfterMs == 53,
    "Ctrl+V without selection appends copied rows preserving recorded timing");

bool tooManyPastedRejected = false;
try
{
    SequenceEditOperations.PasteSteps(atCapacity,
        multiCopied, new[] { 0 });
}
catch (ArgumentException) { tooManyPastedRejected = true; }
Check(tooManyPastedRejected, "paste respects 200-step macro maximum");

string stepPayload = MacroStepsClipboardCodec.Serialize(multiCopied);
var decodedSteps = MacroStepsClipboardCodec.Deserialize(stepPayload);
Check(decodedSteps.Count == 2 &&
      decodedSteps[0].Kind == MacroStepKind.KeyUp &&
      decodedSteps[0].Parameter == "A" &&
      decodedSteps[0].DelayAfterMs == 31 &&
      decodedSteps[1].DelayAfterMs == 53,
    "typed clipboard JSON roundtrip preserves step order, action and delays");
bool invalidClipboardRejected = false;
try { MacroStepsClipboardCodec.Deserialize("{not JSON}"); }
catch (ArgumentException) { invalidClipboardRejected = true; }
Check(invalidClipboardRejected, "foreign or corrupt clipboard payload is rejected");
bool maliciousClipboardRejected = false;
try
{
    MacroStepsClipboardCodec.Deserialize(
        "[{\"Kind\":999,\"Parameter\":\"A\",\"DelayAfterMs\":0}]");
}
catch (ArgumentException) { maliciousClipboardRejected = true; }
Check(maliciousClipboardRejected, "invalid clipboard action codes are rejected");

var recordedBlock = new List<MacroStep>
{
    new() { Kind = MacroStepKind.KeyDown, Parameter = "Z", DelayAfterMs = 25 },
    new() { Kind = MacroStepKind.KeyUp, Parameter = "Z", DelayAfterMs = 0 }
};
var spliceInMiddle = SequenceEditOperations.InsertRecording(
    sourceRows, recordedBlock, selectedIndex: 1, joinDelayMs: 25);
Check(spliceInMiddle.Count == 7 &&
      spliceInMiddle[2].DelayAfterMs == 25 &&
      spliceInMiddle[3].DelayAfterMs == 25 &&
      spliceInMiddle[4].Kind == MacroStepKind.KeyDown,
    "recorded block inserted mid-sequence receives a nonzero trailing join delay");
Check(recordedBlock[^1].DelayAfterMs == 0 &&
      sourceRows[2].DelayAfterMs == 42,
    "recording insertion does not mutate original steps");
var appendedBlock = SequenceEditOperations.InsertRecording(
    sourceRows, recordedBlock, selectedIndex: null, joinDelayMs: 25);
Check(appendedBlock[^1].DelayAfterMs == 0,
    "recorded block appended at end retains final zero delay");
var customEnding = recordedBlock.Select(x => x.Clone()).ToList();
customEnding[^1].DelayAfterMs = 80;
var preservedJoin = SequenceEditOperations.InsertRecording(
    sourceRows, customEnding, selectedIndex: 0, joinDelayMs: 25);
Check(preservedJoin[2].DelayAfterMs == 80,
    "user-specified nonzero join delay is preserved");
Console.WriteLine("Macro multi-selection, clipboard and recording-join tests passed.");


// Macro management: deep duplication, stable identities through rename,
// assignment repair and safe staging before Save profile.
var managedOriginal = new MacroDefinition
{
    Name = "AdvMacro", Mode = MacroMode.Steps, Steps = new()
    {
        new() { Kind = MacroStepKind.KeyDown, Parameter = "Ctrl", DelayAfterMs = 25 },
        new() { Kind = MacroStepKind.KeyUp, Parameter = "Ctrl", DelayAfterMs = 25 }
    }
};
var managedSecond = new MacroDefinition
{
    Name = "MouseMacro", Mode = MacroMode.Text, Text = "Click me!"
};
var managedCollection = new List<MacroDefinition> { managedOriginal, managedSecond };
var firstDuplicate = MacroCatalogEdits.Duplicate(managedOriginal, managedCollection);
Check(firstDuplicate.Name == "AdvMacro copy" &&
      firstDuplicate.Steps.Count == 2 &&
      !ReferenceEquals(firstDuplicate.Steps[0], managedOriginal.Steps[0]),
    "Duplicate creates uniquely named deep copy of existing sequence");
firstDuplicate.Steps[0].DelayAfterMs = 70;
Check(managedOriginal.Steps[0].DelayAfterMs == 25,
    "Editing duplicated steps does not mutate the source macro");
var secondDuplicate = MacroCatalogEdits.Duplicate(managedOriginal,
    managedCollection.Append(firstDuplicate));
Check(secondDuplicate.Name == "AdvMacro copy 2",
    "Repeated duplicates receive collision-free numbered names");
var caseDuplicate = MacroCatalogEdits.Duplicate(managedOriginal,
    managedCollection.Append(firstDuplicate).Append(
        new MacroDefinition
        {
            Name = "ADVMACRO COPY 2", Mode = MacroMode.Text, Text = "X"
        }));
Check(caseDuplicate.Name == "AdvMacro copy 3",
    "Duplicate naming uses case-insensitive collision checks");

var editedOriginals = new List<MacroDefinition>
{
    managedOriginal.Clone(), managedSecond.Clone(), firstDuplicate.Clone()
};
editedOriginals[0].Name = "AdvMacro v2";
editedOriginals[1].Name = "Mouse v2";
var identityRenames = MacroCatalogEdits.BuildRenames(
    new string?[] { "AdvMacro", "MouseMacro", null }, editedOriginals);
Check(identityRenames.Count == 2 &&
      identityRenames["AdvMacro"] == "AdvMacro v2" &&
      identityRenames["MouseMacro"] == "Mouse v2",
    "Existing macro renames preserve original identities; duplicates do not rename bindings");

var originalBindings = new Dictionary<int, ButtonAction>
{
    [0] = new() { Kind = MappingKind.Macro, Parameter = "AdvMacro" },
    [1] = new() { Kind = MappingKind.Macro, Parameter = "MouseMacro" },
    [2] = new() { Kind = MappingKind.Keyboard, Parameter = "C" },
    [3] = new() { Kind = MappingKind.Macro, Parameter = "OtherMacro" }
};
var reconciledRenames = MacroCatalogEdits.ReconcileBindings(
    originalBindings, new[] { "AdvMacro", "MouseMacro" },
    editedOriginals, identityRenames);
Check(reconciledRenames.Buttons[0].Parameter == "AdvMacro v2" &&
      reconciledRenames.Buttons[1].Parameter == "Mouse v2" &&
      reconciledRenames.RenamedBits.SequenceEqual(new[] { 0, 1 }),
    "Renaming a macro repairs all matching G-key assignments");
Check(reconciledRenames.Buttons[2].Kind == MappingKind.Keyboard &&
      reconciledRenames.Buttons[3].Parameter == "OtherMacro" &&
      originalBindings[0].Parameter == "AdvMacro",
    "Assignment repairs leave other kinds and original profile untouched");

var deletedManaged = new List<MacroDefinition> { editedOriginals[0] };
var reconciledDeletes = MacroCatalogEdits.ReconcileBindings(
    originalBindings, new[] { "AdvMacro", "MouseMacro" },
    deletedManaged,
    new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    { ["AdvMacro"] = "AdvMacro v2" });
Check(reconciledDeletes.Buttons[0].Parameter == "AdvMacro v2" &&
      reconciledDeletes.Buttons[1].Kind == MappingKind.None &&
      reconciledDeletes.Buttons[1].Parameter == "" &&
      reconciledDeletes.ClearedBits.SequenceEqual(new[] { 1 }),
    "Deleting an assigned macro clears the orphaned mapping safely");
Check(originalBindings[1].Kind == MappingKind.Macro,
    "Staged deletion never mutates persisted binding objects");

var persistedManagedProfile = MappingProfile.CreateDefault("Macro save boundary");
persistedManagedProfile.Macros = managedCollection.Select(m => m.Clone()).ToList();
persistedManagedProfile.Buttons[0] = new ButtonAction
    { Kind = MappingKind.Macro, Parameter = "AdvMacro" };
persistedManagedProfile.Validate();
var stagingProfile = persistedManagedProfile.Clone(persistedManagedProfile.Name);
stagingProfile.Macros = editedOriginals.Select(m => m.Clone()).ToList();
stagingProfile.Buttons[0].Parameter = "AdvMacro v2";
stagingProfile.Validate();
Check(persistedManagedProfile.Macros[0].Name == "AdvMacro" &&
      persistedManagedProfile.Buttons[0].Parameter == "AdvMacro" &&
      stagingProfile.Macros[0].Name == "AdvMacro v2",
    "Editing a cloned pending profile cannot change unsaved persisted macro bindings");
Console.WriteLine("Macro duplication, rename, assignment and staged-save tests passed.");


// Main mapping grid: only Macro actions are dropdown-bound to the current
// profile's macro list; other mappings keep free-form parameter text.
var macroOptions = new List<MacroDefinition>
{
    new() { Name = "Zebra", Mode = MacroMode.Text, Text = "z" },
    new() { Name = "alpha", Mode = MacroMode.Text, Text = "a" },
    new() { Name = "Bravo", Mode = MacroMode.Text, Text = "b" }
};
var sortedMacroNames = MappingParameterChoices.MacroNames(macroOptions);
Check(sortedMacroNames.SequenceEqual(new[] { "alpha", "Bravo", "Zebra" }),
    "macro dropdown sorts only names from current profile");
Check(MappingParameterChoices.ExistingMacroChoice(
    "ALPHA", sortedMacroNames) == "alpha",
    "macro dropdown canonicalizes case-insensitive existing assignments");
Check(MappingParameterChoices.ExistingMacroChoice(
    "macro in different profile", sortedMacroNames) == "",
    "macro dropdown does not allow names from other profiles");
Check(MappingParameterChoices.ExistingMacroChoice(
    "", sortedMacroNames) == "",
    "macro dropdown supports unassigned blank during editing");
Check(MappingParameterChoices.MacroNames(
    Array.Empty<MacroDefinition>()).Length == 0,
    "empty profile has no selectable macro names");
Check(MappingParameterChoices.ParameterAfterKindChange(
    MappingKind.Keyboard, MappingKind.Macro, "Ctrl+A") == "",
    "changing a key chord to Macro clears incompatible parameter text");
Check(MappingParameterChoices.ParameterAfterKindChange(
    MappingKind.Macro, MappingKind.Keyboard, "Zebra") == "",
    "changing Macro to a keyboard mapping clears the old macro name");
Check(MappingParameterChoices.ParameterAfterKindChange(
    MappingKind.Keyboard, MappingKind.Keyboard, "Ctrl+A") == "Ctrl+A",
    "retaining Keyboard keeps its existing chord");
Check(MappingParameterChoices.ParameterAfterKindChange(
    MappingKind.Macro, MappingKind.Macro, "Zebra") == "Zebra",
    "refreshing an existing Macro action preserves its selected name");

var laterEdited = new List<MacroDefinition>
{
    new() { Name = "New name", Mode = MacroMode.Text, Text = "typed" }
};
var laterChoices = MappingParameterChoices.MacroNames(laterEdited);
Check(MappingParameterChoices.ExistingMacroChoice("Old name", laterChoices) == "" &&
      MappingParameterChoices.ExistingMacroChoice("New name", laterChoices) == "New name",
    "macro dropdown refresh removes deleted or renamed names and accepts new names");
Console.WriteLine("Profile macro dropdown option/transition tests passed.");


// G13 output report regressions; these never open a real HID handle.
var hardwareRgb = G13HardwareReports.Rgb(0x12, 0x34, 0x56);
Check(hardwareRgb.SequenceEqual(new byte[] { 0x07, 0x12, 0x34, 0x56, 0x00 }),
    "G13 RGB report uses ID 7 and 5 bytes (R/G/B)");
Check(G13HardwareReports.MacroLeds(true, false, true, true)
    .SequenceEqual(new byte[] { 0x05, 0x0D, 0, 0, 0 }),
    "G13 macro LED report sets M1/M3/MR bits");
Check(G13HardwareReports.MacroLeds(false, false, false, false)[1] == 0,
    "G13 M LED report can explicitly clear all four lights");

var lcdBlank = G13HardwareReports.BlankLcd();
Check(lcdBlank.Length == 992 && lcdBlank[0] == 3 &&
      lcdBlank.Skip(1).All(b => b == 0),
    "empty G13 LCD output has the correct 992-byte header and clear pixels");

var lcdSingle = G13HardwareReports.LcdFrame(
    (x, y) => (x == 0 && y == 0) ||
               (x == 0 && y == 1) ||
               (x == 159 && y == 42) ||
               (x == 83 && y == 15));
Check(lcdSingle.Length == 992 && lcdSingle[0] == 3 &&
      lcdSingle.Skip(1).Take(31).All(b => b == 0),
    "G13 LCD report ID and 31-byte header padding are correct");
Check(lcdSingle[32] == 0x03,
    "LCD top-left pixel uses bit 0 and next row uses bit 1");
Check(lcdSingle[32 + 160 + 83] == 0x80,
    "LCD second-band final row sets bit 7");
Check(lcdSingle[991] == 0x04,
    "LCD last visible pixel (159,42) maps to last byte bit 2");
Check(lcdSingle.Skip(32).Sum(b => System.Numerics.BitOperations.PopCount((uint)b)) == 4,
    "LCD frame packs exactly four selected dark pixels");

var lcdTest = G13HardwareReports.TestPattern();
Check(lcdTest.Length == 992 && lcdTest[32] != 0 &&
      lcdTest[991] != 0 && lcdTest[32 + 2 * 160 + 80] != 0,
    "G13 LCD test pattern includes border and central crosshair");
Console.WriteLine("G13 hardware report encoder tests passed (no device output).");


// G13 M-key LED readback uses the same feature ID and mask layout as
// the write path. No real USB device is accessed in these tests.
Check(G13HardwareReports.ReadMacroLedMask(
    new byte[] { 0x05, 0x0D, 0, 0, 0 }) == 0x0D,
    "M1/M3/MR LED readback uses low four bits of feature report 05");
Check(G13HardwareReports.ReadMacroLedMask(
    new byte[] { 0x05, 0xFF, 0, 0, 0 }) == 0x0F,
    "macro LED readback ignores reserved high bits");
Check(G13HardwareReports.ReadMacroLedMask(
    G13HardwareReports.MacroLeds(false, true, false, true)) == 0x0A,
    "M2/MR write/read mask roundtrip matches bit layout");
bool shortLedReportRejected = false;
try { G13HardwareReports.ReadMacroLedMask(new byte[] { 0x05, 0x01 }); }
catch (ArgumentException) { shortLedReportRejected = true; }
Check(shortLedReportRejected, "LED readback rejects incomplete reports");
bool wrongLedReportRejected = false;
try { G13HardwareReports.ReadMacroLedMask(new byte[] { 0x07, 1, 0, 0, 0 }); }
catch (ArgumentException) { wrongLedReportRejected = true; }
Check(wrongLedReportRejected, "LED readback rejects RGB report IDs");
Console.WriteLine("M-key LED readback decoding tests passed.");


// Macro repeat modes are persisted with each macro; older profiles default
// to Once. The preview remains a deliberate single-pass test.
var loopOnce = new MacroDefinition
{
    Name = "Once on G1", Mode = MacroMode.Steps,
    RepeatMode = MacroRepeatMode.Once,
    Steps = new() { new() { Kind = MacroStepKind.WheelUp } }
};
var loopHeld = loopOnce.Clone();
loopHeld.Name = "Held on G1";
loopHeld.RepeatMode = MacroRepeatMode.WhileHeld;
var loopToggle = loopHeld.Clone();
loopToggle.Name = "Toggle on G1";
loopToggle.RepeatMode = MacroRepeatMode.Toggle;
Check(loopHeld.Clone().RepeatMode == MacroRepeatMode.WhileHeld &&
      loopToggle.Clone().RepeatMode == MacroRepeatMode.Toggle,
    "cloned macros retain repeat mode without changing original");
Check(loopOnce.RepeatMode == MacroRepeatMode.Once,
    "new macro defaults to nonlooping Once");
var oldMacro = System.Text.Json.JsonSerializer.Deserialize<MacroDefinition>(
    """{"Name":"Legacy","Mode":0,"Text":"Hi"}""");
Check(oldMacro is not null && oldMacro.RepeatMode == MacroRepeatMode.Once,
    "old saved macro without RepeatMode loads as Once");
bool badRepeatRejected = false;
try { var broken = loopOnce.Clone();
    broken.RepeatMode = (MacroRepeatMode)99; broken.Validate(); }
catch (ArgumentException) { badRepeatRejected = true; }
Check(badRepeatRejected, "invalid repeat modes are rejected");

Check(MacroRepeatPolicy.OnTransition(MacroRepeatMode.Once, true, false) ==
      MacroRepeatAction.Start &&
      MacroRepeatPolicy.OnTransition(MacroRepeatMode.Once, false, true) ==
      MacroRepeatAction.Ignore,
    "Once triggers on key press, not release");
Check(MacroRepeatPolicy.OnTransition(MacroRepeatMode.WhileHeld, true, false) ==
      MacroRepeatAction.Start &&
      MacroRepeatPolicy.OnTransition(MacroRepeatMode.WhileHeld, false, true) ==
      MacroRepeatAction.Stop &&
      MacroRepeatPolicy.OnTransition(MacroRepeatMode.WhileHeld, false, false) ==
      MacroRepeatAction.Ignore,
    "WhileHeld starts on press and stops only on its owning key release");
Check(MacroRepeatPolicy.OnTransition(MacroRepeatMode.Toggle, true, false) ==
      MacroRepeatAction.Start &&
      MacroRepeatPolicy.OnTransition(MacroRepeatMode.Toggle, false, true) ==
      MacroRepeatAction.Ignore &&
      MacroRepeatPolicy.OnTransition(MacroRepeatMode.Toggle, true, true) ==
      MacroRepeatAction.Stop,
    "Toggle starts on first press and stops on the next press, ignoring release");

var holdProfile = MappingProfile.CreateDefault("Holding");
holdProfile.Macros.Add(loopHeld);
holdProfile.Buttons[0] = new ButtonAction
{
    Kind = MappingKind.Macro, Parameter = loopHeld.Name
};
holdProfile.Validate();
var holdDetector = new MacroTriggerDetector(holdProfile);
Check(holdDetector.DetectTransitions(g1!).Single() ==
      new MacroButtonTransition(0, loopHeld.Name, true),
    "macro G-key press edge reports physical bit and macro name");
Check(holdDetector.DetectTransitions(g1!).Count == 0,
    "repeated HID reports do not produce repeat press edges");
Check(holdDetector.DetectTransitions(emptyReport!).Single() ==
      new MacroButtonTransition(0, loopHeld.Name, false),
    "macro G-key release edge is detected for WhileHeld cancellation");
Check(holdDetector.DetectTransitions(emptyReport!).Count == 0,
    "repeated released HID reports do not produce duplicate stop edges");

var onceEvents = new List<InputEvent>();
int onceReleaseCalls = 0;
await MacroRepeatRunner.ExecuteAsync(loopOnce, onceEvents.Add,
    _ => { }, () => onceReleaseCalls++, CancellationToken.None);
Check(onceEvents.Count == 1 && onceReleaseCalls == 0,
    "Once executes a single pass without repeating");

using var repeatingCancel = new CancellationTokenSource();
var repeatEvents = new List<InputEvent>();
int repeatReleaseCalls = 0;
bool repeatingCancelled = false;
try
{
    await MacroRepeatRunner.ExecuteAsync(loopToggle, action =>
    {
        repeatEvents.Add(action);
        if (repeatEvents.Count >= 3) repeatingCancel.Cancel();
    }, _ => { }, () => repeatReleaseCalls++, repeatingCancel.Token);
}
catch (OperationCanceledException) { repeatingCancelled = true; }
Check(repeatingCancelled && repeatEvents.Count == 3 &&
      repeatReleaseCalls == 2 &&
      MacroRepeatRunner.MinimumRepeatGapMs > 0,
    "Toggle repeats until cancelled, releases between passes and throttles fast loops");

var delayStep = new MacroStep
{
    Kind = MacroStepKind.Delay, Parameter = "", DelayAfterMs = 200
};
delayStep.Validate();
var delayOnly = new MacroDefinition
{
    Name = "Pause", Mode = MacroMode.Steps,
    Steps = new() { delayStep }
};
var delayEvents = new List<InputEvent>();
await MacroPlayback.ExecuteAsync(delayOnly, delayEvents.Add, _ => { });
Check(delayEvents.Count == 0 && delayStep.Parameter == "",
    "Delay-only macro needs no key or mouse parameter and emits no input");
Console.WriteLine("Macro repeat, trigger transitions and Delay regressions passed.");


// Each macro step parameter is edited according to its action. Tests
// exercise the pure policy without starting WinForms or injecting input.
Check(MacroStepParameterChoices.MouseButtons.SequenceEqual(
    new[] { "Left", "Right", "Middle", "XButton1", "XButton2" }),
    "mouse dropdown contains Left/Right/Middle plus XButton1/XButton2");
foreach (var mouseKind in new[]
{
    MacroStepKind.MouseDown, MacroStepKind.MouseUp,
    MacroStepKind.MouseClick, MacroStepKind.MouseDoubleClick
})
{
    Check(MacroStepParameterChoices.TypeFor(mouseKind) ==
          MacroStepParameterType.MouseButton,
        $"{mouseKind} selects a mouse button dropdown");
    Check(MacroStepParameterChoices.ParameterFor(mouseKind, "rIgHt") == "Right",
        $"{mouseKind} loads existing mouse button names case-insensitively");
    Check(MacroStepParameterChoices.ParameterFor(mouseKind, "Ctrl",
        MacroStepKind.KeyDown) == "",
        $"{mouseKind} clears incompatible keyboard parameter on action change");
}
foreach (var keyKind in new[]
{
    MacroStepKind.KeyDown, MacroStepKind.KeyUp, MacroStepKind.KeyPress
})
{
    Check(MacroStepParameterChoices.TypeFor(keyKind) ==
          MacroStepParameterType.Keyboard,
        $"{keyKind} retains an editable text key parameter");
}
foreach (var noParameterKind in new[]
{
    MacroStepKind.Delay, MacroStepKind.WheelUp, MacroStepKind.WheelDown
})
{
    Check(MacroStepParameterChoices.TypeFor(noParameterKind) ==
          MacroStepParameterType.None &&
          MacroStepParameterChoices.ParameterFor(noParameterKind, "Left") == "",
        $"{noParameterKind} has a blank read-only parameter");
}
Check(MacroStepParameterChoices.ParameterFor(
    MacroStepKind.MouseUp, "Middle", MacroStepKind.MouseDown) == "Middle",
    "switching between mouse actions retains the selected mouse button");
Check(MacroStepParameterChoices.ParameterFor(
    MacroStepKind.MouseClick, "invalid") == "" &&
      MacroStepParameterChoices.ParameterFor(
    MacroStepKind.MouseClick, "", MacroStepKind.Delay) == "",
    "mouse dropdown never invents an invalid or default mouse button");
Check(MacroStepParameterChoices.ParameterFor(
    MacroStepKind.KeyUp, "Ctrl", MacroStepKind.KeyDown) == "Ctrl",
    "switching keyboard actions retains the existing key");
Check(MacroStepParameterChoices.ParameterFor(
    MacroStepKind.KeyDown, "Left", MacroStepKind.MouseClick) == "",
    "switching mouse to keyboard clears the mouse button instead of interpreting Left as an arrow key");
foreach (string button in MacroStepParameterChoices.MouseButtons)
{
    var validatedMouseStep = new MacroStep
    {
        Kind = MacroStepKind.MouseDoubleClick, Parameter = button
    };
    validatedMouseStep.Validate();
}
bool missingMouseButtonRejected = false;
try
{
    new MacroStep
    {
        Kind = MacroStepKind.MouseClick, Parameter = ""
    }.Validate();
}
catch (ArgumentException) { missingMouseButtonRejected = true; }
Check(missingMouseButtonRejected,
    "macro validation requires selecting a mouse button before saving");
Console.WriteLine("Macro mouse parameter dropdown policy tests passed.");


// XBUTTON1 / XBUTTON2 are physical mouse back/forward buttons.
// Their codes, recorder messages and outbound MOUSEINPUT mouseData must
// remain distinct, including when a recording is stopped while held.
Check(MouseControl.XButton1 != MouseControl.XButton2 &&
      MacroStep.ParseMouse("XButton1") == (int)MouseControl.XButton1 &&
      MacroStep.ParseMouse("XButton2") == (int)MouseControl.XButton2,
    "XBUTTON1 and XBUTTON2 are distinct macro mouse parameters");
Check(MacroStep.ParseMouse("x1") == (int)MouseControl.XButton1 &&
      MacroStep.ParseMouse("x2") == (int)MouseControl.XButton2,
    "X1 and X2 input aliases map to the proper extended mouse buttons");
Check(MacroStepParameterChoices.MouseButtons.SequenceEqual(
    new[] { "Left", "Right", "Middle", "XButton1", "XButton2" }),
    "macro mouse dropdown contains both X buttons after the original three");
Check(MacroStepParameterChoices.ParameterFor(
    MacroStepKind.MouseClick, "xbutton2", MacroStepKind.MouseDown) == "XButton2",
    "XBUTTON2 is canonicalized and preserved between mouse actions");
Check(MouseExtraButtons.DecodeHookButton(1u << 16) == "XButton1" &&
      MouseExtraButtons.DecodeHookButton(2u << 16) == "XButton2" &&
      MouseExtraButtons.DecodeHookButton(3u << 16) is null,
    "mouse hook high-word discriminates XBUTTON1 and XBUTTON2");
Check(MouseExtraButtons.MouseData(MouseControl.XButton1) == 1 &&
      MouseExtraButtons.MouseData(MouseControl.XButton2) == 2,
    "SendInput uses the documented XBUTTON1/2 mouseData identifiers");
bool regularMouseRejected = false;
try { MouseExtraButtons.MouseData(MouseControl.Left); }
catch (ArgumentOutOfRangeException) { regularMouseRejected = true; }
Check(regularMouseRejected, "extended mouseData helper rejects ordinary buttons");

var xRecorded = new MacroRecordingSession();
Check(xRecorded.RecordMouseButton("XButton1", true, 20) &&
      xRecorded.RecordMouseButton("XButton2", true, 30) &&
      xRecorded.RecordMouseButton("XButton1", false, 60) &&
      !xRecorded.RecordMouseButton("XButton1", false, 70),
    "macro recorder captures distinct X-button edges without duplicates");
var xFinished = xRecorded.Finish(200);
Check(xFinished.Count == 4 &&
      xFinished[0].Parameter == "XButton1" &&
      xFinished[1].Parameter == "XButton2" &&
      xFinished[2].Kind == MacroStepKind.MouseUp &&
      xFinished[3].Parameter == "XButton2" &&
      xFinished[3].Kind == MacroStepKind.MouseUp,
    "stopping recording releases any held X button by its correct name");

var xMacro = new MacroDefinition
{
    Name = "X buttons", Mode = MacroMode.Steps,
    Steps = new()
    {
        new() { Kind = MacroStepKind.MouseDown, Parameter = "XButton1" },
        new() { Kind = MacroStepKind.MouseUp, Parameter = "XButton1" },
        new() { Kind = MacroStepKind.MouseClick, Parameter = "XButton2" }
    }
};
var xEvents = new List<InputEvent>();
await MacroPlayback.ExecuteAsync(xMacro, xEvents.Add, _ => { });
Check(xEvents.Select(x => x.Kind).SequenceEqual(new[]
{
    InputEventKind.MouseDown, InputEventKind.MouseUp,
    InputEventKind.MouseDown, InputEventKind.MouseUp
}) && xEvents.Select(x => x.Code).SequenceEqual(new[]
{
    (int)MouseControl.XButton1, (int)MouseControl.XButton1,
    (int)MouseControl.XButton2, (int)MouseControl.XButton2
}), "macro playback preserves X-button press/release and click semantics");

var xProfile = MappingProfile.CreateDefault("X buttons profile");
xProfile.Buttons[0] = new ButtonAction { Kind = MappingKind.MouseXButton1 };
xProfile.Buttons[1] = new ButtonAction { Kind = MappingKind.MouseXButton2 };
var xEngine = new ButtonTransitionEngine(xProfile);
Check(xEngine.Apply(two!).Count(x =>
      x.Kind == InputEventKind.MouseDown &&
      x.Code is (int)MouseControl.XButton1 or (int)MouseControl.XButton2) == 2,
    "G-key mapping sends both extended mouse buttons independently");
Check(xEngine.ReleaseAll().Count(x => x.Kind == InputEventKind.MouseUp) == 2,
    "all held X buttons release on Stop/profile switch");

var rgbProfile = MappingProfile.CreateDefault("RGB status profile");
rgbProfile.UseProfileRgb = true;
rgbProfile.ProfileRgb = 0x123ABC;
rgbProfile.Validate();
var rgbCloned = rgbProfile.Clone("RGB clone");
Check(rgbCloned.UseProfileRgb && rgbCloned.ProfileRgb == 0x123ABC,
    "profile cloning preserves RGB opt-in and 24-bit colour");
var rgbDocument = new ProfilesDocument
{
    SelectedProfile = rgbProfile.Name,
    LcdStatusEnabled = true,
    Profiles = new() { rgbProfile }
};
string rgbJson = System.Text.Json.JsonSerializer.Serialize(rgbDocument);
var rgbRestored = System.Text.Json.JsonSerializer.Deserialize<ProfilesDocument>(rgbJson);
Check(rgbRestored is not null && rgbRestored.LcdStatusEnabled &&
      rgbRestored.Profiles[0].UseProfileRgb &&
      rgbRestored.Profiles[0].ProfileRgb == 0x123ABC,
    "LCD opt-in and per-profile RGB survive profile serialization");
bool badColourRejected = false;
rgbProfile.ProfileRgb = 0x1000000;
try { rgbProfile.Validate(); }
catch (ArgumentException) { badColourRejected = true; }
Check(badColourRejected, "profile rejects colours outside 24-bit RGB");
Console.WriteLine("X-button input and opt-in RGB/LCD profile tests passed.");


// Physical M1/M2/M3 selectors map to button bits 29/30/31. When
// enabled, changing layers selects a separate, persisted mapping
// and never forwards an M-key as a game input.
var m1Frame = new byte[] { 1, 127, 127, 0, 0, 0, 0b0010_0000, 0 };
var m2Frame = new byte[] { 1, 127, 127, 0, 0, 0, 0b0100_0000, 0 };
var m3Frame = new byte[] { 1, 127, 127, 0, 0, 0, 0b1000_0000, 0 };
bool m1Parsed = G13InputReport.TryParse(m1Frame, out var m1Input);
bool m2Parsed = G13InputReport.TryParse(m2Frame, out var m2Input);
bool m3Parsed = G13InputReport.TryParse(m3Frame, out var m3Input);
Check(m1Parsed && m1Input is not null &&
      m2Parsed && m2Input is not null &&
      m3Parsed && m3Input is not null,
    "all three M-mode selector reports parse");
Check(m1Input!.IsPhysicalBitPressed(G13MappingLayers.M1Bit) &&
      m2Input!.IsPhysicalBitPressed(G13MappingLayers.M2Bit) &&
      m3Input!.IsPhysicalBitPressed(G13MappingLayers.M3Bit),
    "M1/M2/M3 are physical report bits 29/30/31");
Check(G13MappingLayers.SelectorBits.SequenceEqual(new[] { 29, 30, 31 }),
    "mode selectors cover exactly M1/M2/M3 (not MR)");

var modeDetector = new G13LayerSelector();
Check(modeDetector.Detect(m2Input!) == 2,
    "M2 rising edge activates layer 2");
Check(modeDetector.Detect(m2Input!) is null,
    "held M2 does not continually reactivate its layer");
Check(modeDetector.Detect(emptyReport!) is null &&
      modeDetector.Detect(m3Input!) == 3,
    "releasing and pressing M3 activates layer 3");
modeDetector.Seed(m1Input!);
Check(modeDetector.Detect(m1Input!) is null,
    "seeding the detector prevents a held M1 key from reactivating after a profile switch");
Check(modeDetector.Detect(emptyReport!) is null &&
      modeDetector.Detect(m1Input!) == 1,
    "M1 is selectable again after physical release and fresh press");

var mMode = new MappingProfile { Name = "M-layer test", UseMappingLayers = true };
mMode.Buttons[0] = new ButtonAction { Kind = MappingKind.Keyboard, Parameter = "A" };
mMode.Buttons[G13MappingLayers.M2Bit] = new ButtonAction
    { Kind = MappingKind.Keyboard, Parameter = "Z" };
mMode.M2Buttons[0] = new ButtonAction { Kind = MappingKind.Keyboard, Parameter = "B" };
mMode.M3Buttons[0] = new ButtonAction { Kind = MappingKind.VJoyButton, Parameter = "1" };
mMode.Validate();
Check(mMode.ForLayer(1).Buttons[0].Parameter == "A" &&
      mMode.ForLayer(2).Buttons[0].Parameter == "B" &&
      mMode.ForLayer(3).Buttons[0].Kind == MappingKind.VJoyButton,
    "each layer returns its own G-key assignments");
Check(mMode.ForLayer(3).GetVirtualButtons(g1!, 32) == 1 &&
      mMode.ForLayer(2).GetVirtualButtons(g1!, 32) == 0,
    "vJoy assignments follow the effective mapping layer");
var m2Engine = new ButtonTransitionEngine(mMode.ForLayer(2));
Check(m2Engine.Apply(g1!).SequenceEqual(new[]
{
    new InputEvent(InputEventKind.KeyDown, 0x42)
}), "M2 G1 key emits its B mapping");
Check(m2Engine.ReleaseAll().SequenceEqual(new[]
{
    new InputEvent(InputEventKind.KeyUp, 0x42)
}), "layer switching can release the previous layer's held keyboard input");
var noMkeys = G13MappingLayers.WithoutModeKeys(m2Input!);
Check(!noMkeys.IsPhysicalBitPressed(G13MappingLayers.M2Bit) &&
      m2Input!.IsPhysicalBitPressed(G13MappingLayers.M2Bit),
    "input filtering removes M mode controls without modifying the original HID report");
var preservedMr = new byte[] { 1, 127, 127, 0, 0, 0, 0, 0b0000_0001 };
G13InputReport.TryParse(preservedMr, out var mrInput);
Check(G13MappingLayers.WithoutModeKeys(mrInput!).IsPhysicalBitPressed(32),
    "MR remains a normal physical input when M layers are enabled");

var mModeClone = mMode.Clone("M-layer clone");
mModeClone.M2Buttons[0].Parameter = "C";
Check(mMode.M2Buttons[0].Parameter == "B" &&
      mModeClone.M2Buttons[0].Parameter == "C",
    "clone produces independent mapping dictionaries for each M layer");
var mDoc = new ProfilesDocument
{
    SelectedProfile = mMode.Name, Profiles = new() { mMode }
};
string mJson = System.Text.Json.JsonSerializer.Serialize(mDoc);
var mReload = System.Text.Json.JsonSerializer.Deserialize<ProfilesDocument>(mJson);
Check(mReload is not null && mReload.Profiles[0].UseMappingLayers &&
      mReload.Profiles[0].M2Buttons[0].Parameter == "B" &&
      mReload.Profiles[0].M3Buttons[0].Kind == MappingKind.VJoyButton,
    "M2/M3 mapping layers persist through profile serialization");
var legacyProfile = System.Text.Json.JsonSerializer.Deserialize<MappingProfile>(
    """{"Name":"Old single-layer","Buttons":{"0":{"Kind":1,"Parameter":"A"}}}""");
Check(legacyProfile is not null && !legacyProfile.UseMappingLayers &&
      legacyProfile.M2Buttons.Count == 0 && legacyProfile.M3Buttons.Count == 0,
    "existing profiles default to disabled layers without data migration");
var invalidLayer = mMode.Clone("Invalid M2");
invalidLayer.M2Buttons[0].Parameter = "NoSuchKey";
bool invalidM2Rejected = false;
try { invalidLayer.Validate(); }
catch (ArgumentException) { invalidM2Rejected = true; }
Check(invalidM2Rejected, "M2 mappings are validated, not only M1 assignments");
Console.WriteLine("M1/M2/M3 layer selector, edge, forwarding and persistence tests passed.");


// Read-only device research: no unidentified firmware report IDs and
// backup contains PC files only, with an explicit scope manifest.
var fakeDevice = new G13DeviceInfo(
    @"\\?\hid#vid_046d&pid_c21c#test", 0x046D, 0xC21C, 1, 8, 992, 5);
bool blockedUnknownFeature = false;
try { G13OutputDevice.ReadKnownFeature(fakeDevice, 0x41); }
catch (ArgumentOutOfRangeException) { blockedUnknownFeature = true; }
Check(blockedUnknownFeature,
    "read-only diagnostics forbid probing unverified HID feature IDs");

var testDeviceSnapshot = new G13ReadOnlySnapshot(1,
    DateTimeOffset.UtcNow, G13ReadOnlySnapshot.SnapshotScope,
    new[]
    {
        new G13InterfaceSnapshot(fakeDevice.Path, fakeDevice.VendorId,
            fakeDevice.ProductId, fakeDevice.Version, 8, 992, 5, 0xFF00, 1,
            new[]
            {
                new G13KnownFeatureSnapshot("Live RGB backlight", 7,
                    true, "075AFF6E00", null)
            })
    });
var snapshotJson = testDeviceSnapshot.ToJson();
Check(snapshotJson.Contains("READ-ONLY HID") &&
      snapshotJson.Contains("NOT contain stored onboard") &&
      snapshotJson.Contains("075AFF6E00") &&
      !snapshotJson.Contains("firmware memory backup"),
    "device snapshot explains scope and records known feature bytes");

string tempProfiles = Path.Combine(Path.GetTempPath(),
    "G13Reborn-smoke-" + Guid.NewGuid().ToString("N"));
try
{
    Directory.CreateDirectory(tempProfiles);
    string profileFile = Path.Combine(tempProfiles, "profiles.json");
    string lgsDirectory = Path.Combine(tempProfiles, "LGS");
    Directory.CreateDirectory(Path.Combine(lgsDirectory, "Shooter"));
    File.WriteAllText(profileFile, "{\"G13Local\":true}");
    File.WriteAllText(profileFile + ".bak", "previous");
    File.WriteAllText(Path.Combine(lgsDirectory, "Shooter", "game.xml"),
        "<Profile Name=\"Shooter\" />");
    string zipPath = Path.Combine(tempProfiles, "local-backup.zip");
    var copied = G13LocalProfileBackup.Create(
        zipPath, profileFile, lgsDirectory);
    Check(copied.FileCount == 3 && File.Exists(zipPath),
        "backup includes G13Reborn live + previous and local LGS profiles");

    using (var zip = System.IO.Compression.ZipFile.OpenRead(zipPath))
    {
        var entries = zip.Entries.Select(x => x.FullName).ToArray();
        Check(entries.Contains("G13Reborn/profiles.json") &&
              entries.Contains("G13Reborn/profiles.json.bak") &&
              entries.Contains("Logitech Gaming Software/Profiles/Shooter/game.xml") &&
              entries.Contains("backup-manifest.json"),
            "backup includes exactly labelled host-side profile paths and manifest");
        using var manifestReader = new StreamReader(
            zip.GetEntry("backup-manifest.json")!.Open());
        string manifestText = manifestReader.ReadToEnd();
        Check(manifestText.Contains("HOST FILE BACKUP ONLY") &&
              manifestText.Contains("Does NOT contain G13 firmware"),
            "archive manifest expressly disclaims onboard profile data");
    }
}
finally
{
    if (Directory.Exists(tempProfiles))
        Directory.Delete(tempProfiles, recursive: true);
}
Console.WriteLine("Read-only diagnostic and local profile ZIP backup tests passed.");


// Read-only Raw Input diagnostics never assume PID C232 identifies the
// LGS bus rather than the G HUB bus: both use Logitech virtual HID PIDs.
Check(RawKeyboardDeviceLabel.Describe(
    @"\\?\HID#VID_046D&PID_C232#1&abcd") ==
    "Logitech virtual keyboard (C232; LGS/G HUB unknown)",
    "C232 keyboard raw input is classified as virtual, without guessing LGS versus G HUB");
Check(RawKeyboardDeviceLabel.Describe(
    @"\\?\HID#VID_046D&PID_C539#1&abcd") ==
    "Other Logitech HID keyboard",
    "different Logitech keyboard is not mislabeled as a virtual device");
Check(RawKeyboardDeviceLabel.Describe(
    @"\\?\HID#VID_1234&PID_9876#1&abcd") == "Other keyboard" &&
    RawKeyboardDeviceLabel.Describe(null) == "Unidentified keyboard",
    "non-Logitech and missing paths are labeled conservatively");
Console.WriteLine("Read-only Raw Input device classification tests passed.");

// Catch mismatches between the C# IOCTL literal and the kernel CTL_CODE macro.
// FILE_DEVICE_UNKNOWN=0x22, FILE_WRITE_DATA=2, function=0x801, METHOD_BUFFERED=0.
const uint expectedVhfIoctl = (0x22u << 16) | (2u << 14) | (0x801u << 2);
Check(expectedVhfIoctl == 0x0022A004 &&
      VirtualHidKeyboardProtocol.IoctlSendKeyboard == expectedVhfIoctl,
    "Virtual HID keyboard IOCTL matches native FILE_WRITE_DATA CTL_CODE");
var sample = VirtualHidKeyboardProtocol.Encode(VirtualHidKeyboardProtocol.CreateReport(0, VirtualHidKeyboardProtocol.HidUsageK));
Check(Convert.ToHexString(sample) == "564831330100080000000E0000000000", "Virtual HID K key report packet matches the driver contract");
Check(VirtualHidKeyboardProtocol.ReleaseAll().Length == VirtualHidKeyboardProtocol.PacketLength, "Virtual HID release packet length");
Console.WriteLine("Virtual HID protocol packet tests passed.");

// K8850 packet and binding regression tests: no HID device access.
static void K8850Packet(byte[] actual, params (int Offset, byte Value)[] fields)
{
    var expected = new byte[64];
    foreach (var (offset, value) in fields) expected[offset] = value;
    Check(actual.SequenceEqual(expected), "K8850 exact packet: " + Convert.ToHexString(expected));
}
static void K8850Reject<T>(Action action, string description) where T : Exception
{
    bool rejected = false;
    try { action(); } catch (T) { rejected = true; }
    Check(rejected, description);
}
Check(Enumerable.Range(1, 16).All(i => K8850Protocol.Button(i) == i), "K8850 button slots");
for (int knob = 1; knob <= 3; knob++)
    foreach (var action in Enum.GetValues<K8850Protocol.KnobAction>())
        Check(K8850Protocol.Knob(knob, action) == 17 + (knob - 1) * 3 + (int)action, "K8850 encoder slot");
K8850Packet(K8850Protocol.Finish(), (0,3), (1,0xfd), (2,0xfe), (3,0xff));
K8850Packet(K8850Binding.Encode(25,16,"Ctrl+Shift+A"), (0,3),(1,0xfd),(2,25),(3,16),(4,1),(6,3),(9,0xf1),(12,0xf2),(15,4));
K8850Packet(K8850Binding.Encode(1,1,"Volume Up"), (0,3),(1,0xfd),(2,1),(3,1),(4,2),(6,2),(9,0xe9));
K8850Packet(K8850Protocol.Media(1,1,0x192), (0,3),(1,0xfd),(2,1),(3,1),(4,2),(6,2),(9,0x92),(12,1));
K8850Packet(K8850Binding.Encode(1,1,"Wheel Down"), (0,3),(1,0xfd),(2,1),(3,1),(4,3),(5,1),(6,4),(21,0xff));
K8850Packet(K8850Binding.Encode(1,1,"Right Click"), (0,3),(1,0xfd),(2,1),(3,1),(4,3),(5,1),(6,4),(12,2));
for (int i = 1; i <= 24; i++)
{
    byte usage = (byte)(i <= 12 ? 0x3a + i - 1 : 0x68 + i - 13);
    Check(K8850Binding.Encode(1,1,$"F{i}").SequenceEqual(K8850Protocol.Keyboard(1,1,usage)), $"K8850 F{i} usage");
}
for (int i = 1; i <= 9; i++)
{
    Check(K8850Binding.Encode(1,1,$"International {i}")[9] == 0x86+i, $"K8850 International {i}");
    Check(K8850Binding.Encode(1,1,$"Language {i}")[9] == 0x8f+i, $"K8850 Language {i}");
}
Check(K8850Binding.Encode(1,1,"hex: 68").SequenceEqual(K8850Binding.Encode(1,1,"F13")), "K8850 raw hex equals named F13");
Check(K8850Binding.Encode(1,1,"A,B")[12] == 5, "K8850 sequence encoding");
Check(K8850Protocol.Keyboard(1,1,Enumerable.Repeat((byte)4,18).ToArray())[60] == 4, "K8850 maximum token count");
K8850Reject<ArgumentOutOfRangeException>(() => K8850Protocol.Keyboard(0,1,4), "K8850 invalid slot");
K8850Reject<ArgumentOutOfRangeException>(() => K8850Protocol.Keyboard(1,17,4), "K8850 invalid layer");
K8850Reject<ArgumentOutOfRangeException>(() => K8850Protocol.Keyboard(1,1), "K8850 empty tokens");
K8850Reject<ArgumentOutOfRangeException>(() => K8850Protocol.Keyboard(1,1,new byte[19]), "K8850 excessive tokens");
K8850Reject<FormatException>(() => K8850Binding.Encode(1,1,"F25"), "K8850 invalid named key");
K8850Reject<FormatException>(() => K8850Binding.Encode(1,1,"A+B"), "K8850 invalid chord");
K8850Reject<ArgumentException>(() => K8850Protocol.Mouse(1,1,buttons:1,wheel:1), "K8850 mixed mouse actions");
Console.WriteLine("K8850 protocol and binding regression tests passed.");

var minecraftOptionsSample = MinecraftBindings.Parse(new[] {
    "key_key.example.hover:key.keyboard.f13",
    "key_key.example.second:key.keyboard.f13:NONE",
    "key_key.example.modified:key.keyboard.f13:CONTROL",
    "key_key.example.international:scancode.115",
    "key_key.example.language:key.scancode.120",
    "key_key.example.unbound:key.keyboard.unknown",
    "key_key.example.media:scancode.256",
    "key_key.example.click:key.mouse.left",
    "fov:0.5"
});
Check(minecraftOptionsSample.Count == 7, "Minecraft options parsing count");
Check(minecraftOptionsSample.Match("F13").Count == 2, "Minecraft duplicate actions preserved");
Check(minecraftOptionsSample.Match("hex: 68").SequenceEqual(minecraftOptionsSample.Match("F13")), "Minecraft raw HID equivalence");
Check(minecraftOptionsSample.Match("Ctrl+F13").Single() == "key.example.modified", "Minecraft modifier match");
Check(minecraftOptionsSample.Match("International 1").Single() == "key.example.international", "Minecraft international scancode");
Check(minecraftOptionsSample.Match("Language 3").Single() == "key.example.language", "Minecraft alternate scancode prefix");
Check(minecraftOptionsSample.Match("Next Track").SequenceEqual(minecraftOptionsSample.Match("Previous Track")), "Minecraft observed media collision");
Check(minecraftOptionsSample.Match("Left Click").Single() == "key.example.click", "Minecraft mouse match");
Check(minecraftOptionsSample.Match("Ctrl+Shift+F13").Count == 0 && minecraftOptionsSample.Match("A,B").Count == 0, "Minecraft no speculative multi-modifier or sequence matching");
Console.WriteLine("Minecraft options keybinding matcher tests passed.");

string minecraftTestJar = Path.Combine(Path.GetTempPath(), "g13-minecraft-" + Guid.NewGuid().ToString("N") + ".jar");
try
{
    using (var archive = System.IO.Compression.ZipFile.Open(minecraftTestJar, System.IO.Compression.ZipArchiveMode.Create))
    {
        using (var writer = new StreamWriter(archive.CreateEntry("assets/example/lang/en_us.json").Open()))
            writer.Write("{\"key.example.hover\":\"Toggle Hover\",\"key.example.modified\":\"Modified Action\",\"unrelated\":\"Ignored\"}");
        using (var writer = new StreamWriter(archive.CreateEntry("assets/example/lang/de_de.json").Open()))
            writer.Write("{\"key.example.second\":\"Nicht Englisch\"}");
    }
    minecraftOptionsSample.LoadTranslations(new[] { minecraftTestJar });
    Check(minecraftOptionsSample.TranslationCount == 2, "Only relevant English action translations loaded");
    Check(minecraftOptionsSample.Describe("key.example.hover") == "Toggle Hover", "Minecraft translation lookup");
    Check(minecraftOptionsSample.Describe("key.example.second") == "key.example.second", "Unresolved action falls back to identifier");
    Check(minecraftOptionsSample.Entries.Single(e => e.Id == "key.example.hover").SharedCount == 2, "Shared Minecraft input count");
    Check(minecraftOptionsSample.Entries.Single(e => e.Id == "key.example.modified").SharedCount == 1, "Modifier-specific shared count");
    Check(MinecraftBindings.GetSignature("Ctrl+F13") == "key.keyboard.f13:CONTROL", "Minecraft canonical input signature");
}
finally { File.Delete(minecraftTestJar); }
Console.WriteLine("Minecraft language resource and action list tests passed.");

var minecraftUsageSample = MinecraftBindings.Parse(new[] {
    "key_key.example.normal:key.keyboard.f13",
    "key_key.example.chord:key.keyboard.f13:SHIFT",
    "key_key.example.sneak:key.keyboard.left.shift",
    "key_key.example.right:key.keyboard.right.shift",
    "key_key.example.intl:scancode.115"
});
var minecraftShiftUsage = minecraftUsageSample.Inspect("Shift+F13")!;
Check(minecraftShiftUsage.ExactActions.SequenceEqual(new[] { "key.example.chord" }), "Minecraft exact chord action");
Check(minecraftShiftUsage.OtherModifierActions.SequenceEqual(new[] { "key.example.normal" }), "Minecraft same-base action warning");
Check(minecraftShiftUsage.ModifierKeyActions.SequenceEqual(new[] { "key.example.sneak" }), "Minecraft standalone left shift warning");
Check(minecraftUsageSample.Inspect("RShift+F13")!.ModifierKeyActions.SequenceEqual(new[] { "key.example.right" }), "Minecraft standalone right shift warning");
Check(minecraftUsageSample.Inspect("F13")!.OtherModifierActions.SequenceEqual(new[] { "key.example.chord" }), "Minecraft unmodified key detects chord reservation");
Check(minecraftUsageSample.Inspect("F24")!.ExactActions.Count == 0 &&
    minecraftUsageSample.Inspect("F24")!.OtherModifierActions.Count == 0, "Minecraft unused extended candidate");
Check(minecraftUsageSample.Inspect("International 1")!.ExactActions.Count == 1, "Minecraft international reservation");
Check(minecraftUsageSample.Inspect("A,B") == null, "Minecraft sequence availability unknown");
Console.WriteLine("Minecraft gaming key availability and modifier warning tests passed.");

var minecraftReloadFolder = Path.Combine(Path.GetTempPath(), "g13-reload-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(minecraftReloadFolder);
try
{
    var reloadOptions = Path.Combine(minecraftReloadFolder, "options.txt");
    var reloadMods = Directory.CreateDirectory(Path.Combine(minecraftReloadFolder, "mods")).FullName;
    var reloadJar = Path.Combine(reloadMods, "example.jar");
    using (var archive = System.IO.Compression.ZipFile.Open(reloadJar, System.IO.Compression.ZipArchiveMode.Create))
    using (var writer = new StreamWriter(archive.CreateEntry("assets/example/lang/en_us.json").Open()))
        writer.Write("{\"key.example.old\":\"Old action\",\"key.example.unbound\":\"Newly bound action\"}");
    File.WriteAllLines(reloadOptions, new[] {
        "key_key.example.old:key.keyboard.f13",
        "key_key.example.unbound:key.keyboard.unknown"
    });
    var initialMinecraft = MinecraftBindings.Load(reloadOptions);
    Check(initialMinecraft.Count == 1 && initialMinecraft.TranslationCount == 1, "Initial Minecraft bound count");
    File.Delete(reloadJar); // Prove ordinary refresh does not need to reopen the archive.
    File.WriteAllLines(reloadOptions, new[] {
        "key_key.example.old:key.keyboard.f14",
        "key_key.example.unbound:key.keyboard.f15"
    });
    var reloadedMinecraft = initialMinecraft.ReloadOptions(reloadOptions);
    Check(reloadedMinecraft.Match("F13").Count == 0 &&
        reloadedMinecraft.Match("F14").Single() == "key.example.old", "Minecraft reload reflects changed key");
    Check(reloadedMinecraft.Describe("key.example.unbound") == "Newly bound action" &&
        reloadedMinecraft.TranslationCount == 2, "Previously unbound action translation retained");
    Check(initialMinecraft.Match("F13").Count == 1, "Minecraft reload leaves previous snapshot unchanged");
}
finally { Directory.Delete(minecraftReloadFolder, true); }
Console.WriteLine("Minecraft options refresh and translation cache tests passed.");

var minecraftVanillaFolder = Path.Combine(Path.GetTempPath(), "g13-vanilla-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(minecraftVanillaFolder);
try
{
    string vanillaOptions = Path.Combine(minecraftVanillaFolder, "options.txt");
    string vanillaVersion = "1.21.1";
    string vanillaVersionDir = Directory.CreateDirectory(Path.Combine(minecraftVanillaFolder, "versions", vanillaVersion)).FullName;
    string vanillaJar = Path.Combine(vanillaVersionDir, vanillaVersion + ".jar");
    using (var archive = System.IO.Compression.ZipFile.Open(vanillaJar, System.IO.Compression.ZipArchiveMode.Create))
    using (var writer = new StreamWriter(archive.CreateEntry("assets/minecraft/lang/en_us.json").Open()))
        writer.Write("{\"key.jump\":\"Jump\",\"key.sneak\":\"Sneak\"}");
    File.WriteAllText(Path.Combine(minecraftVanillaFolder, "manifest.json"), "{\"minecraft\":{\"version\":\"1.21.1\"}}");
    File.WriteAllLines(vanillaOptions, new[] { "key_key.jump:key.keyboard.space", "key_key.sneak:key.keyboard.left.shift" });
    var vanillaBindings = MinecraftBindings.Load(vanillaOptions);
    Check(vanillaBindings.VanillaClientPath == vanillaJar, "Minecraft client exact version autodetection");
    Check(vanillaBindings.Describe("key.jump") == "Jump", "Vanilla action translation");
    File.Delete(Path.Combine(minecraftVanillaFolder, "manifest.json"));
    Check(MinecraftBindings.FindVanillaClient(vanillaOptions) == null, "No guessing vanilla version without metadata");
    Check(MinecraftBindings.Load(vanillaOptions, vanillaJar).Describe("key.sneak") == "Sneak", "Explicit vanilla client translation");
}
finally { Directory.Delete(minecraftVanillaFolder, true); }
Console.WriteLine("Minecraft vanilla client translation tests passed.");

var historyProfile = new K8850Profile();
var editHistory = new K8850EditHistory();
editHistory.Edit(historyProfile, "Type label", () => historyProfile.Labels["1:1"] = "J", "label:1:1");
editHistory.Edit(historyProfile, "Type label", () => historyProfile.Labels["1:1"] = "Jetpack", "label:1:1");
Check(editHistory.Undo(historyProfile) == "Type label" && historyProfile.Labels.Count == 0 &&
    editHistory.UndoDescription == null, "K8850 history coalesces label typing");
Check(editHistory.Redo(historyProfile) == "Type label" && historyProfile.Labels["1:1"] == "Jetpack",
    "K8850 history redo restores label");
editHistory.Edit(historyProfile, "Bulk edit", () => {
    historyProfile.Bindings["1:1"] = "F13";
    historyProfile.Bindings["2:1"] = "F14";
    historyProfile.LayerNames[2] = "Machines";
});
Check(editHistory.Undo(historyProfile) == "Bulk edit" && historyProfile.Bindings.Count == 0 &&
    historyProfile.LayerNames.Count == 0 && historyProfile.Labels["1:1"] == "Jetpack", "K8850 atomic bulk undo");
Check(editHistory.Redo(historyProfile) == "Bulk edit" && historyProfile.Bindings.Count == 2 &&
    historyProfile.LayerNames[2] == "Machines", "K8850 atomic bulk redo");
editHistory.Undo(historyProfile);
editHistory.Edit(historyProfile, "New edit", () => historyProfile.Bindings["1:1"] = "F24");
Check(editHistory.RedoDescription == null, "K8850 new edit discards redo branch");
editHistory.Edit(historyProfile, "No change", () => historyProfile.Bindings["1:1"] = "F24");
Check(editHistory.UndoDescription == "New edit", "K8850 no-op edit ignored");
var independentProfile = new K8850Profile();
var independentHistory = new K8850EditHistory();
Check(independentHistory.Undo(independentProfile) == null && independentProfile.Bindings.Count == 0,
    "K8850 independent profile history");
try
{
    editHistory.Edit(historyProfile, "Failed edit", () => {
        historyProfile.Bindings["1:1"] = "A";
        throw new InvalidOperationException("test rollback");
    });
    Check(false, "K8850 failed edit throws");
}
catch (InvalidOperationException ex) when (ex.Message == "test rollback") { }
Check(historyProfile.Bindings["1:1"] == "F24" && editHistory.UndoDescription == "New edit",
    "K8850 failed edit restores snapshot");
var boundedHistory = new K8850EditHistory();
var boundedProfile = new K8850Profile();
for (int editIndex = 1; editIndex <= 110; editIndex++)
    boundedHistory.Edit(boundedProfile, "Edit", () => boundedProfile.Labels["1:1"] = editIndex.ToString());
int undoCount = 0;
while (boundedHistory.Undo(boundedProfile) != null) undoCount++;
Check(undoCount == 100 && boundedProfile.Labels["1:1"] == "10", "K8850 history bounded to 100 edits");
Console.WriteLine("K8850 local edit history tests passed.");

var visualMacro = K8850MacroSequence.Parse("Ctrl+C,Shift+F13,Enter");
Check(visualMacro.TokenCount == 5 && visualMacro.Steps.Count == 3, "K8850 macro parses named chords");
visualMacro.Move(2, 0);
visualMacro.Insert(1, "International 1");
visualMacro.Replace(2, "Ctrl+Shift+S");
visualMacro.Remove(3);
Check(visualMacro.Binding == "Enter,International 1,Ctrl+Shift+S" && visualMacro.TokenCount == 5,
    "K8850 visual sequence editing and token count");
Check(K8850Binding.Encode(1, 1, visualMacro.Binding)[6] == visualMacro.TokenCount, "Visual sequence matches wire encoder");
var fullMacro = K8850MacroSequence.Parse(string.Join(",", Enumerable.Repeat("Ctrl+A", 9)));
Check(fullMacro.TokenCount == 18, "K8850 visual macro exact token limit");
K8850Reject<InvalidOperationException>(() => fullMacro.Insert(0, "A"), "K8850 macro overflow rejected");
K8850Reject<InvalidOperationException>(() => fullMacro.Replace(0, "Ctrl+Shift+A"), "K8850 macro replacement overflow");
Check(fullMacro.Steps.Count == 9 && fullMacro.Binding == string.Join(",", Enumerable.Repeat("Ctrl+A", 9)),
    "Rejected macro edit preserves previous sequence");
K8850Reject<FormatException>(() => K8850MacroSequence.Parse("Volume Up"), "K8850 macro rejects media");
K8850Reject<FormatException>(() => K8850MacroSequence.Parse("Left Click"), "K8850 macro rejects mouse");
K8850Reject<FormatException>(() => K8850MacroSequence.Parse("hex: 68"), "K8850 macro preserves raw assignments outside named editor");
K8850Reject<FormatException>(() => visualMacro.Insert(0, "A,B"), "K8850 macro rejects multiple steps in one field");
Console.WriteLine("K8850 visual macro sequence tests passed.");

K8850Packet(K8850Binding.Encode(1,1,"Brightness Up"), (0,3),(1,0xfd),(2,1),(3,1),(4,2),(6,2),(9,0x6f));
K8850Packet(K8850Binding.Encode(25,3,"Calculator"), (0,3),(1,0xfd),(2,25),(3,3),(4,2),(6,2),(9,0x92),(12,0x01));
K8850Packet(K8850Binding.Encode(1,1,"Browser Back"), (0,3),(1,0xfd),(2,1),(3,1),(4,2),(6,2),(9,0x24),(12,0x02));
K8850Packet(K8850Binding.Encode(1,1,"Mouse: Ctrl+Move -128 127"), (0,3),(1,0xfd),(2,1),(3,1),(4,3),(5,1),(6,4),(9,0xf1),(15,0x80),(18,0x7f));
K8850Packet(K8850Binding.Encode(1,1,"Mouse: Alt+Wheel -3"), (0,3),(1,0xfd),(2,1),(3,1),(4,3),(5,1),(6,4),(9,0xf3),(21,0xfd));
K8850Packet(K8850Binding.Encode(1,1,"Mouse: Shift+Left Click"), (0,3),(1,0xfd),(2,1),(3,1),(4,3),(5,1),(6,4),(9,0xf2),(12,1));
foreach (string mouseBinding in new[] { "Left Click", "Right Click", "Middle Click", "Wheel Up", "Wheel Down",
    "Mouse: Ctrl+Move -128 127", "Mouse: Alt+Wheel -3", "Mouse: Shift+Left Click" })
{
    Check(K8850MouseAction.TryParse(mouseBinding, out var parsedMouse), "Mouse action parsed");
    Check(K8850Binding.Encode(2,3,parsedMouse.Binding).SequenceEqual(K8850Binding.Encode(2,3,mouseBinding)), "Mouse action round trip");
}
K8850Reject<FormatException>(() => K8850Binding.Encode(1,1,"Mouse: Move 128 0"), "Mouse overflow rejected");
K8850Reject<FormatException>(() => K8850Binding.Encode(1,1,"Mouse: Ctrl+Alt+Left Click"), "Multiple mouse modifiers rejected");
K8850Reject<ArgumentException>(() => K8850Binding.Encode(1,1,"Mouse: Move 0 0"), "Zero movement rejected");
K8850Reject<ArgumentException>(() => K8850Binding.Encode(1,1,"Mouse: Wheel 0"), "Zero scroll rejected");
Console.WriteLine("K8850 expanded multimedia and mouse action tests passed.");

var readInit = K8850ReadbackProtocol.Initialize();
Check(readInit.Length == 65 && readInit.Take(4).SequenceEqual(new byte[] {3,0xfb,0xfb,0xfb}) &&
    readInit.Skip(4).All(x => x == 0), "K8850 readback initialization zero padding");
for (int readLayer = 1; readLayer <= 3; readLayer++)
{
    var query = K8850ReadbackProtocol.RequestLayer(readLayer);
    Check(query.Length == 65 && query.Take(5).SequenceEqual(new byte[] {3,0xfa,0x19,0,(byte)readLayer}) &&
        query.Skip(5).All(x => x == 0), "K8850 captured layer query");
}
var readIdentity = new byte[65];
new byte[] {3,0xfb,0x10,3,0x0a}.CopyTo(readIdentity,0);
Check(K8850ReadbackProtocol.IsExpectedIdentity(readIdentity), "K8850 captured identity");
readIdentity[2] = 12;
Check(!K8850ReadbackProtocol.IsExpectedIdentity(readIdentity), "K8850 rejects other identity");
var readAssignment = new byte[65];
new byte[] {3,0xfa,1,1,1,0,1,0,0,0x68}.CopyTo(readAssignment,0);
Check(K8850ReadbackProtocol.ValidateAssignment(readAssignment,1) == 1, "K8850 captured F13 response");
K8850Reject<InvalidDataException>(() => K8850ReadbackProtocol.ValidateAssignment(readAssignment,2), "Reject wrong readback layer");
K8850Reject<ArgumentOutOfRangeException>(() => K8850ReadbackProtocol.RequestLayer(4), "Reject unsupported layer query");
Console.WriteLine("K8850 captured readback protocol tests passed.");

byte[] AsReadback(byte[] packet, byte flag = 0)
{
    var result = new byte[65];
    packet.CopyTo(result, 0);
    result[1] = 0xfa;
    result[5] = flag;
    return result;
}
foreach (string binding in new[] { "F13", "A,D,B,B,B,B,E", "Ctrl+F13", "Alt+International 1",
    "Volume Down", "Volume Up", "Calculator", "N", "Z", "M", "hex: 2D" })
{
    var raw = AsReadback(K8850Binding.Encode(1, 1, binding));
    var decoded = K8850ReadbackDecoder.Decode(raw);
    Check(decoded.Binding != null && K8850ReadbackDecoder.Equivalent(decoded, binding),
        "K8850 readback payload round trip: " + binding);
    raw[5] = 1;
    var flagged = K8850ReadbackDecoder.Decode(raw);
    Check(flagged.Binding != null && flagged.Note.Contains("flag 1"), "K8850 unknown flag disclosed");
}
var timedReadback = AsReadback(K8850Binding.Encode(1, 1, "A"));
timedReadback[8] = 50;
Check(K8850ReadbackDecoder.Decode(timedReadback).Binding == "A@50", "K8850 supported timing preserved");
var unknownReadback = AsReadback(K8850Binding.Encode(1, 1, "A"));
unknownReadback[63] = 1;
Check(K8850ReadbackDecoder.Decode(unknownReadback).Binding == null, "K8850 unknown tail not silently discarded");
Console.WriteLine("K8850 readback decoder tests passed.");

foreach (string mouseReadbackBinding in new[] { "Left Click", "Right Click", "Middle Click", "Wheel Up", "Wheel Down",
    "Mouse: Ctrl+Move -128 127", "Mouse: Alt+Wheel -3", "Mouse: Shift+Left Click" })
{
    var rawMouse = AsReadback(K8850Binding.Encode(4, 2, mouseReadbackBinding), 1);
    var decodedMouse = K8850ReadbackDecoder.Decode(rawMouse);
    Check(decodedMouse.Binding != null && K8850ReadbackDecoder.Equivalent(decodedMouse, mouseReadbackBinding),
        "K8850 mouse readback payload round trip: " + mouseReadbackBinding);
    rawMouse[5] = 0;
    Check(K8850ReadbackDecoder.Decode(rawMouse).Binding == null, "K8850 unexpected mouse header rejected");
}
var unsupportedMouse = AsReadback(K8850Binding.Encode(4, 2, "Left Click"), 1);
unsupportedMouse[15] = 10;
Check(K8850ReadbackDecoder.Decode(unsupportedMouse).Binding == null, "K8850 mixed mouse actions not silently imported");
var unknownMouseTail = AsReadback(K8850Binding.Encode(4, 2, "Wheel Up"), 1);
unknownMouseTail[63] = 1;
Check(K8850ReadbackDecoder.Decode(unknownMouseTail).Binding == null, "K8850 unknown mouse data not silently imported");
Check(!K8850ReadbackDecoder.Equivalent(K8850ReadbackDecoder.Decode(
    AsReadback(K8850Binding.Encode(4, 2, "Wheel Up"), 1)), "Wheel Down"), "K8850 changed mouse binding detected");
Console.WriteLine("K8850 mouse readback decoder tests passed.");

var timedMacroPacket = K8850Binding.Encode(1, 1, "A@500,Ctrl+B@1000,Enter");
K8850Packet(timedMacroPacket, (0,3),(1,0xfd),(2,1),(3,1),(4,1),(6,4),
    (7,1),(8,0xf4),(9,4),(10,0),(11,0),(12,0xf1),(13,3),(14,0xe8),(15,5),(18,0x28));
Check(K8850Binding.Encode(1,1,"A@0,Ctrl+B@0").SequenceEqual(K8850Binding.Encode(1,1,"A,Ctrl+B")),
    "Zero delay preserves legacy encoding");
var decodedTimed = K8850ReadbackDecoder.Decode(AsReadback(timedMacroPacket));
Check(decodedTimed.Binding == "A@500,Ctrl+B@1000,Enter" &&
    K8850ReadbackDecoder.Equivalent(decodedTimed, decodedTimed.Binding), "Timed macro readback round trip");
var timedSequence = K8850MacroSequence.Parse("A@500,Ctrl+B@1000,Enter");
timedSequence.Move(0, 2);
Check(timedSequence.TokenCount == 4 && timedSequence.Binding == "Ctrl+B@1000,Enter,A@500", "Timing moves with step");
K8850Reject<FormatException>(() => K8850Binding.Encode(1,1,"A@6001"), "Excessive delay rejected");
K8850Reject<FormatException>(() => K8850Binding.Encode(1,1,"A@-1"), "Negative delay rejected");
K8850Reject<FormatException>(() => K8850Binding.Encode(1,1,"A@50@100"), "Malformed delay rejected");
K8850Reject<ArgumentOutOfRangeException>(() => K8850Protocol.TimedKeyboard(1,1,new byte[]{0xf1,4},new int[]{1,0}),
    "Modifier delay rejected");
var badTimed = AsReadback(timedMacroPacket);
badTimed[7] = 0xff;
Check(K8850ReadbackDecoder.Decode(badTimed).Binding == null, "Unbounded readback delay rejected");
badTimed = AsReadback(timedMacroPacket);
badTimed[11] = 1;
Check(K8850ReadbackDecoder.Decode(badTimed).Binding == null, "Unknown modifier timing rejected");
Console.WriteLine("K8850 experimental timing tests passed.");

var capturedRgb = Convert.FromHexString("8B00000000FFFFFF3000008B00FFFF0000FF8000808B0000FFA500FFFF967DFF00008B8B228B22FF00FFFF6666FFC864");
var rgbReport = K8850Protocol.Lighting(1, 1, capturedRgb);
Check(rgbReport.Length == 65 && rgbReport.SequenceEqual(Convert.FromHexString(
    "03FEB000018B00000000FFFFFF3000008B00FFFF0000FF8000808B0000FFA500FFFF967DFF00008B8B228B22FF00FFFF6666FFC864000000000000000000000000")),
    "K8850 RGB matches entire captured layer 1 packet");
Check(K8850Protocol.Lighting(3,0,capturedRgb)[3] == 2, "RGB zero-based layer on wire");
K8850Reject<ArgumentOutOfRangeException>(() => K8850Protocol.Lighting(4,0,capturedRgb), "Unsupported RGB layer");
K8850Reject<ArgumentOutOfRangeException>(() => K8850Protocol.Lighting(1,6,capturedRgb), "Invalid RGB mode");
K8850Reject<ArgumentException>(() => K8850Protocol.Lighting(1,0,new byte[47]), "Invalid RGB payload length");
Console.WriteLine("K8850 captured RGB packet tests passed.");

var profileTestDir = Path.Combine(Path.GetTempPath(), "G13Reborn-K8850-" + Guid.NewGuid().ToString("N"));
try
{
    var profileTestPath = Path.Combine(profileTestDir, "profiles.json");
    var storeTest = K8850Profiles.LoadFrom(profileTestPath);
    Check(storeTest.Active == "Default" && storeTest.Profiles.Count == 1, "K8850 absent file creates default");
    storeTest.Profiles[0].Bindings["1:1"] = "A@1000,B";
    storeTest.Profiles[0].Bindings["4:25"] = "Legacy unfinished draft";
    storeTest.SaveTo(profileTestPath);
    string originalProfile = File.ReadAllText(profileTestPath);
    storeTest.Profiles[0].Bindings["1:1"] = "F13";
    storeTest.SaveTo(profileTestPath);
    Check(File.ReadAllText(profileTestPath + ".bak") == originalProfile, "K8850 previous-save backup");
    var reloadedStore = K8850Profiles.LoadFrom(profileTestPath);
    Check(reloadedStore.Profiles[0].Bindings["1:1"] == "F13" &&
        reloadedStore.Profiles[0].Bindings["4:25"] == "Legacy unfinished draft",
        "K8850 reload preserves current and legacy local drafts");
    Check(K8850Profiles.ParseSlot("3:25") == (3,25), "K8850 valid slot boundary");
    foreach (var badSlot in new[] { "01:1", "1:01", "0:1", "17:1", "1:26", "1:0", "1:2:3", "abc", " 1:1" })
        K8850Reject<InvalidDataException>(() => K8850Profiles.ParseSlot(badSlot), "K8850 rejects malformed slot " + badSlot);
    string latestProfile = File.ReadAllText(profileTestPath);
    storeTest.Profiles[0].Bindings["1:26"] = "B";
    K8850Reject<InvalidDataException>(() => storeTest.SaveTo(profileTestPath), "Invalid store rejected before replacement");
    Check(File.ReadAllText(profileTestPath) == latestProfile, "Invalid store does not replace good file");
    File.WriteAllText(profileTestPath, "{ broken");
    K8850Reject<InvalidDataException>(() => K8850Profiles.LoadFrom(profileTestPath), "Corrupt K8850 store rejected");
    Check(File.ReadAllText(profileTestPath) == "{ broken" && File.ReadAllText(profileTestPath + ".bak") == originalProfile,
        "Corrupt store and backup remain untouched");
    File.WriteAllText(profileTestPath, """{"Profiles":[],"Active":"Default"}""");
    K8850Reject<InvalidDataException>(() => K8850Profiles.LoadFrom(profileTestPath), "Empty K8850 store rejected");
}
finally
{
    if (Directory.Exists(profileTestDir)) Directory.Delete(profileTestDir, true);
}
Console.WriteLine("K8850 profile storage safety tests passed.");

var g13Family = DeviceWorkspaceCatalog.Describe(DeviceFamily.LogitechG13);
var k8850Family = DeviceWorkspaceCatalog.Describe(DeviceFamily.K8850);
Check(DeviceWorkspaceCatalog.Families.Count == 2 &&
    g13Family.LayerCount == 3 && k8850Family.LayerCount == 3, "Workspace lists both three-layer device families");
Check(g13Family.Supports(DeviceCapability.HostForwarding | DeviceCapability.AnalogAxes | DeviceCapability.Lcd) &&
    !g13Family.Supports(DeviceCapability.HardwareAssignments), "Workspace G13 host-forwarding capabilities");
Check(k8850Family.Supports(DeviceCapability.HardwareAssignments | DeviceCapability.AssignmentReadback | DeviceCapability.TimedMacros) &&
    !k8850Family.Supports(DeviceCapability.HostForwarding | DeviceCapability.AnalogAxes) &&
    !k8850Family.Supports(DeviceCapability.ActiveLayer) &&
    !k8850Family.Supports(DeviceCapability.Rgb) &&
    k8850Family.ExperimentalCapabilities.HasFlag(DeviceCapability.Rgb),
    "Workspace K8850 capabilities distinguish experimental RGB and unknown active layer");
var workspaceInventory = DeviceWorkspaceCatalog.Scan(() => 2, () => 0);
Check(workspaceInventory[0].Detected && workspaceInventory[0].InterfaceCount == 2 &&
    !workspaceInventory[1].Detected && workspaceInventory[1].InterfaceCount == 0,
    "Workspace counts usable interfaces without inventing physical device counts");
workspaceInventory = DeviceWorkspaceCatalog.Scan(() => throw new IOException("test G13 failure"), () => 1);
Check(workspaceInventory[0].InterfaceCount == null && workspaceInventory[0].Error == "test G13 failure" &&
    workspaceInventory[1].Detected, "Workspace discovery isolates family failures");
workspaceInventory = DeviceWorkspaceCatalog.Scan(() => 0, () => -1);
Check(workspaceInventory[1].Error != null && !workspaceInventory[1].Detected,
    "Workspace rejects invalid interface counts");
Console.WriteLine("Device workspace capability and inventory tests passed.");

var outputPrefsDir = Path.Combine(Path.GetTempPath(), "G13Reborn-Outputs-" + Guid.NewGuid().ToString("N"));
try
{
    string outputPrefsPath = Path.Combine(outputPrefsDir, "forwarding-output.json");
    var outputPrefs = ForwardingOutputPreferences.Load(outputPrefsPath);
    Check(outputPrefs.KeyboardMouse && outputPrefs.VirtualJoystick, "Both G13 outputs default enabled");
    outputPrefs.KeyboardMouse = false;
    outputPrefs.Save(outputPrefsPath);
    var savedOutputPrefs = ForwardingOutputPreferences.Load(outputPrefsPath);
    Check(!savedOutputPrefs.KeyboardMouse && savedOutputPrefs.VirtualJoystick, "Output choices persist");
    savedOutputPrefs.KeyboardMouse = true;
    savedOutputPrefs.VirtualJoystick = false;
    savedOutputPrefs.Save(outputPrefsPath);
    Check(ForwardingOutputPreferences.Load(outputPrefsPath).KeyboardMouse &&
        !ForwardingOutputPreferences.Load(outputPrefsPath).VirtualJoystick, "Output preferences replace atomically");
}
finally { if (Directory.Exists(outputPrefsDir)) Directory.Delete(outputPrefsDir, true); }
var warningProfile = new MappingProfile { Name = "Mixed" };
warningProfile.Buttons[0] = new ButtonAction { Kind = MappingKind.Macro, Parameter = "Test" };
warningProfile.Buttons[1] = new ButtonAction { Kind = MappingKind.VJoyButton, Parameter = "1" };
warningProfile.M2Buttons[2] = new ButtonAction { Kind = MappingKind.MouseXButton1 };
Check(ForwardingOutputPolicy.Warnings(new[] { warningProfile }, true, true).Count == 0,
    "No warning when both outputs enabled");
Check(ForwardingOutputPolicy.Warnings(new[] { warningProfile }, false, true).Single().Contains("1 keyboard/mouse"),
    "Disabled keyboard output warns for macros and excludes inactive layers");
warningProfile.UseMappingLayers = true;
warningProfile.M3Buttons[G13MappingLayers.SelectorBits.First()] = new ButtonAction { Kind = MappingKind.Keyboard, Parameter = "A" };
Check(ForwardingOutputPolicy.Warnings(new[] { warningProfile }, false, true).Single().Contains("2 keyboard/mouse"),
    "Enabled layers included, reserved selector excluded");
Check(ForwardingOutputPolicy.Warnings(new[] { warningProfile }, true, false).Single().Contains("1 virtual joystick"),
    "Disabled vJoy output warns for mapped joystick buttons");
Check(ForwardingOutputPolicy.IsLogitechGamingSoftware("LCore") &&
    ForwardingOutputPolicy.IsLogitechGamingSoftware("LCORE.EXE") &&
    !ForwardingOutputPolicy.IsLogitechGamingSoftware("lghub") &&
    !ForwardingOutputPolicy.IsLogitechGamingSoftware("LCoreHelper"), "Recognise legacy LGS without confusing G HUB");
Console.WriteLine("Forwarding preferences and conflict policy tests passed.");

string[] actionFilterValues = { "Open Inventory", "key.keyboard.e", "1:2, 2:3", "2", "key.inventory" };
Check(G13Reborn.Config.MinecraftSavedActionFilter.Matches(actionFilterValues, 2, "inventory",
    new[] { "OPEN", "keyboard.e", "2:3", "2", "key.inventory" }, true, true),
    "Saved actions combine all column filters and global filters");
Check(!G13Reborn.Config.MinecraftSavedActionFilter.Matches(actionFilterValues, 2, "",
    new[] { "", "", "", "1", "" }, false, false), "Shared count filter is exact");
Check(!G13Reborn.Config.MinecraftSavedActionFilter.Matches(actionFilterValues, 2, "",
    new[] { "", "f13", "", "", "" }, false, false), "Saved input column filters independently");
Check(!G13Reborn.Config.MinecraftSavedActionFilter.Matches(actionFilterValues, 2, "",
    new[] { "", "", "", "invalid", "" }, false, false), "Invalid count does not match");
Check(G13Reborn.Config.MinecraftSavedActionFilter.Matches(actionFilterValues, 2, "",
    new[] { "", "", "", "", "" }, false, false), "Clear filters restores rows");


// Offline workspace backup: actual files in a disposable fixture, no device access.
var workspaceFixture = Path.Combine(Path.GetTempPath(), "G13Reborn-workspace-" + Guid.NewGuid().ToString("N"));
try
{
    string original = Path.Combine(workspaceFixture, "original");
    string destination = Path.Combine(workspaceFixture, "destination");
    Directory.CreateDirectory(original);
    Directory.CreateDirectory(destination);
    string archive = Path.Combine(workspaceFixture, "workspace.zip");
    string profilesJson = System.Text.Json.JsonSerializer.Serialize(new ProfilesDocument());
    File.WriteAllText(Path.Combine(original, "profiles.json"), profilesJson);
    File.WriteAllText(Path.Combine(original, "profiles.json.bak"), "historical damaged backup");
    var backupK8850 = new K8850Profiles();
    backupK8850.Profiles[0].Bindings["1:1"] = "F13";
    backupK8850.LastSent["old-hardware"] = "F13";
    backupK8850.SaveTo(Path.Combine(original, "k8850-profiles.json"));
    new ForwardingOutputPreferences { KeyboardMouse = false }.Save(Path.Combine(original, "forwarding-output.json"));
    File.WriteAllText(Path.Combine(original, "main-window.json"),
        """{"X":20,"Y":30,"Width":800,"Height":600,"Maximized":false}""");
    File.WriteAllText(Path.Combine(original, "unknown.json"), "excluded");
    Check(WorkspaceBackup.Export(original, archive) == 5, "Backup includes saved files and historical backup only");
    var plan = WorkspaceBackup.Inspect(archive);
    Check(plan.Files.Count == 4 && !plan.Files.Contains("profiles.json.bak"), "Restore excludes historical backup");
    File.WriteAllText(Path.Combine(destination, "profiles.json"), "original even if corrupt");
    File.WriteAllText(Path.Combine(destination, "profiles.json.bak"), "previous save untouched");
    File.WriteAllText(Path.Combine(destination, "unknown.json"), "untouched");
    File.WriteAllText(Path.Combine(destination, "k8850-window.json"), "absent in archive");
    string recovery = WorkspaceBackup.Restore(destination, plan);
    Check(File.ReadAllText(Path.Combine(recovery, "profiles.json")) == "original even if corrupt" &&
        File.ReadAllText(Path.Combine(recovery, "profiles.json.bak")) == "previous save untouched" &&
        File.Exists(Path.Combine(recovery, "restore-recovery.json")), "Restore preserves originals, historical backups and recovery manifest");
    Check(File.ReadAllText(Path.Combine(destination, "profiles.json")) == profilesJson &&
        File.ReadAllText(Path.Combine(destination, "profiles.json.bak")) == "previous save untouched" &&
        File.ReadAllText(Path.Combine(destination, "unknown.json")) == "untouched" &&
        File.ReadAllText(Path.Combine(destination, "k8850-window.json")) == "absent in archive",
        "Restore replaces only present primary settings");
    var restoredK8850 = K8850Profiles.LoadFrom(Path.Combine(destination, "k8850-profiles.json"));
    Check(restoredK8850.Profiles[0].Bindings["1:1"] == "F13" && restoredK8850.LastSent.Count == 0,
        "K8850 local assignments restored without stale upload history");
    Check(!ForwardingOutputPreferences.Load(Path.Combine(destination, "forwarding-output.json")).KeyboardMouse,
        "Forwarding preferences restored");
    bool existingArchiveRejected = false;
    try { WorkspaceBackup.Export(original, archive); }
    catch (IOException) { existingArchiveRejected = true; }
    Check(existingArchiveRejected && WorkspaceBackup.Inspect(archive).Files.Count == 4,
        "Export cannot replace existing archive");

    string malformed = Path.Combine(workspaceFixture, "malformed.zip");
    File.WriteAllText(Path.Combine(original, "profiles.json"), "{}");
    WorkspaceBackup.Export(original, malformed);
    bool invalidRejected = false;
    try { WorkspaceBackup.Inspect(malformed); }
    catch (InvalidDataException) { invalidRejected = true; }
    Check(invalidRejected && File.ReadAllText(Path.Combine(destination, "profiles.json")) == profilesJson,
        "Malformed primary rejected before restore");
    string traversal = Path.Combine(workspaceFixture, "traversal.zip");
    using (var zip = System.IO.Compression.ZipFile.Open(traversal, System.IO.Compression.ZipArchiveMode.Create))
        zip.CreateEntry("../profiles.json");
    bool traversalRejected = false;
    try { WorkspaceBackup.Inspect(traversal); }
    catch (InvalidDataException) { traversalRejected = true; }
    Check(traversalRejected, "Reject unexpected archive paths without extraction");
    string duplicateArchive = Path.Combine(workspaceFixture, "duplicate.zip");
    using (var zip = System.IO.Compression.ZipFile.Open(duplicateArchive, System.IO.Compression.ZipArchiveMode.Create))
    {
        zip.CreateEntry("profiles.json");
        zip.CreateEntry("profiles.json");
    }
    bool duplicateRejected = false;
    try { WorkspaceBackup.Inspect(duplicateArchive); }
    catch (InvalidDataException) { duplicateRejected = true; }
    Check(duplicateRejected, "Duplicate archive entries rejected");

    string futureArchive = Path.Combine(workspaceFixture, "future.zip");
    using (var zip = System.IO.Compression.ZipFile.Open(futureArchive, System.IO.Compression.ZipArchiveMode.Create))
    using (var writer = new StreamWriter(zip.CreateEntry("workspace-manifest.json").Open()))
        writer.Write("""{"Format":"G13Reborn.WorkspaceBackup","Version":2,"Files":[]}""");
    bool futureRejected = false;
    try { WorkspaceBackup.Inspect(futureArchive); }
    catch (InvalidDataException) { futureRejected = true; }
    Check(futureRejected, "Unknown archive format version rejected");

    // Windows sharing semantics give a deterministic late replacement failure:
    // the target can be copied into recovery but cannot be replaced while open.
    if (OperatingSystem.IsWindows())
    {
        string locked = Path.Combine(workspaceFixture, "locked");
        Directory.CreateDirectory(locked);
        string lockedProfiles = Path.Combine(locked, "profiles.json");
        string lockedOutput = Path.Combine(locked, "forwarding-output.json");
        File.WriteAllText(lockedProfiles, "locked original");
        File.WriteAllText(lockedOutput, "earlier original");
        using (var hold = new FileStream(lockedProfiles, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            bool lockedRejected = false;
            try { WorkspaceBackup.Restore(locked, plan); }
            catch (IOException ex)
            {
                lockedRejected = ex.Message.Contains("Recovery folder:") &&
                    ex.Message.Contains("No completed replacement was left in place.");
            }
            Check(lockedRejected, "Late replacement failure reports recovery and successful rollback");
            Check(File.ReadAllText(lockedOutput) == "earlier original" &&
                File.ReadAllText(lockedProfiles) == "locked original" &&
                !File.Exists(Path.Combine(locked, "k8850-profiles.json")) &&
                !File.Exists(Path.Combine(locked, "main-window.json")),
                "Rollback restores replaced files and removes only newly created files");
        }
    }

    string bomArchive = Path.Combine(workspaceFixture, "bom.zip");
    File.WriteAllText(Path.Combine(original, "profiles.json"), profilesJson, new System.Text.UTF8Encoding(true));
    WorkspaceBackup.Export(original, bomArchive);
    Check(WorkspaceBackup.Inspect(bomArchive).Files.Contains("profiles.json"), "UTF-8 BOM JSON accepted");

    string blocked = Path.Combine(workspaceFixture, "blocked");
    Directory.CreateDirectory(Path.Combine(blocked, "profiles.json"));
    bool blockedRejected = false;
    try { WorkspaceBackup.Restore(blocked, plan); }
    catch (IOException) { blockedRejected = true; }
    Check(blockedRejected && !File.Exists(Path.Combine(blocked, "forwarding-output.json")),
        "Reject blocked target before replacing any file");
}
finally { if (Directory.Exists(workspaceFixture)) Directory.Delete(workspaceFixture, true); }


// Advisory cross-device comparisons, using existing keyboard and HID encoders.
var conflictG13 = new[]
{
    new ConflictAssignment("G1", "F13", MappingKind.Keyboard),
    new ConflictAssignment("G2", "CTRL+F14", MappingKind.Keyboard),
    new ConflictAssignment("G3", "F24", MappingKind.Keyboard),
    new ConflictAssignment("G4", "MouseLeft", MappingKind.MouseLeft),
    new ConflictAssignment("G5", "WheelDown", MappingKind.WheelDown),
    new ConflictAssignment("G6", "1", MappingKind.VJoyButton),
    new ConflictAssignment("G7", "macro", MappingKind.Macro),
    new ConflictAssignment("G8", "not a valid key", MappingKind.Keyboard),
    new ConflictAssignment("G9", "Shift+Ctrl+F15", MappingKind.Keyboard),
    new ConflictAssignment("G10", "NumPad1", MappingKind.Keyboard)
};
var conflictK8850 = new[]
{
    new ConflictAssignment("Key 1", "hex: 68"),
    new ConflictAssignment("Key 2", "F14"),
    new ConflictAssignment("Key 3", "Rctrl+F14"),
    new ConflictAssignment("Key 4", "Language 5"),
    new ConflictAssignment("Key 5", "Left Click"),
    new ConflictAssignment("Key 6", "Mouse: Wheel -3"),
    new ConflictAssignment("Key 7", "F13,A"),
    new ConflictAssignment("Key 8", "garbage"),
    new ConflictAssignment("Key 9", "Ctrl+Shift+F15@100"),
    new ConflictAssignment("Key 10", "NumPad 1"),
    new ConflictAssignment("Key 11", "1"),
    new ConflictAssignment("Key 12", "")
};
var conflictsReport = AssignmentConflicts.Compare(conflictG13, conflictK8850);
Check(conflictsReport.Overlaps.Count == 8, "Cross-device pair count excludes sequences and unrelated namespaces");
Check(conflictsReport.Overlaps.Any(x => x.G13.StartsWith("G1:") && x.K8850.StartsWith("Key 1:") &&
    x.Classification == "Shared key"), "Raw HID F13 matches G13 F13");
Check(conflictsReport.Overlaps.Any(x => x.Classification == "Minecraft alias" && x.K8850.Contains("Language 5")),
    "Observed Language 5 alias distinguished from ordinary key equivalence");
Check(conflictsReport.Overlaps.Any(x => x.Classification == "Modifier overlap") &&
    conflictsReport.Overlaps.Any(x => x.Classification == "Modifier-side ambiguity"),
    "Modifiers distinguished from exact base key matches");
Check(conflictsReport.Overlaps.Any(x => x.G13.StartsWith("G9:") && x.Note.Contains("delay")),
    "Multi-modifier chord order normalized and delay reported");
Check(conflictsReport.Overlaps.Count(x => x.Classification == "Shared mouse target") == 2 &&
    conflictsReport.Overlaps.Any(x => x.Note.Contains("magnitude")), "Mouse click and wheel overlap distinguished");
Check(conflictsReport.Overlaps.Any(x => x.G13.StartsWith("G10:") && x.K8850.StartsWith("Key 10:")) &&
    !conflictsReport.Overlaps.Any(x => x.K8850.StartsWith("Key 11:")), "Keypad and ordinary number distinct");
Check(conflictsReport.Uncompared.Count == 5 && conflictsReport.G13Comparable == 7 &&
    conflictsReport.K8850Comparable == 9, "Skipped invalid, macro, sequence and vJoy outputs counted");
Check(AssignmentConflicts.Compare(Array.Empty<ConflictAssignment>(), conflictK8850).Overlaps.Count == 0,
    "No invented overlaps when device assignments absent");


// Minecraft companion prerequisites: report metadata without assuming one source is authoritative.
var versionFixture = Path.Combine(Path.GetTempPath(), "G13Reborn-versions-" + Guid.NewGuid().ToString("N"));
try
{
    string gameDir = Path.Combine(versionFixture, ".minecraft");
    Directory.CreateDirectory(gameDir);
    string options = Path.Combine(gameDir, "options.txt");
    File.WriteAllText(options, "key_key.inventory:key.keyboard.e");
    File.WriteAllText(Path.Combine(gameDir, "minecraftinstance.json"),
        """{"gameVersion":"1.21.1","baseModLoader":{"name":"neoforge-21.1.200","forgeVersion":"21.1.200"}}""");
    File.WriteAllText(Path.Combine(gameDir, "manifest.json"),
        """{"name":"ATM10 fixture","version":"1.0","minecraft":{"version":"1.21.2","modLoaders":[{"id":"neoforge-21.2.1","primary":true}]}}""");
    File.WriteAllText(Path.Combine(versionFixture, "mmc-pack.json"),
        """{"components":[{"uid":"net.minecraft","version":"1.21.1"},{"uid":"net.neoforged","version":"21.1.201"},{"uid":"unrelated","version":"ignored"}]}""");
    string jar = Path.Combine(versionFixture, "client.jar");
    using (var zip = System.IO.Compression.ZipFile.Open(jar, System.IO.Compression.ZipArchiveMode.Create))
    using (var writer = new StreamWriter(zip.CreateEntry("version.json").Open()))
        writer.Write("""{"id":"1.21.1","name":"1.21.1","world_version":3955}""");
    string versionReport = MinecraftInstanceVersions.Inspect(options, jar);
    Check(versionReport.Contains("CurseForge loader name: neoforge-21.1.200") &&
        versionReport.Contains("Manifest Minecraft version: 1.21.2") &&
        versionReport.Contains("Prism net.neoforged: 21.1.201") &&
        versionReport.Contains("Client JAR version ID: 1.21.1"),
        "Instance report preserves conflicting source versions without choosing one");
    Check(!versionReport.Contains(versionFixture) && !versionReport.Contains("unrelated") &&
        File.ReadAllText(options) == "key_key.inventory:key.keyboard.e",
        "Version report avoids full paths and leaves options unchanged");
    File.WriteAllText(Path.Combine(gameDir, "minecraftinstance.json"), "{bad");
    Check(MinecraftInstanceVersions.Inspect(options, null).Contains("CurseForge instance: unreadable or malformed") &&
        MinecraftInstanceVersions.Inspect(options, null).Contains("Manifest Minecraft version: 1.21.2"),
        "Malformed metadata isolated from other sources");
    string empty = Path.Combine(versionFixture, "empty");
    Directory.CreateDirectory(empty);
    Check(MinecraftInstanceVersions.Inspect(Path.Combine(empty, "options.txt"), null)
        .Contains("No recognized metadata found"), "Missing metadata does not invent versions");
}
finally { if (Directory.Exists(versionFixture)) Directory.Delete(versionFixture, true); }


// Companion v1: parser and actual loopback HTTP transport, with a disposable fake server.
const string companionFixtureJson = """
{"protocol":1,"minecraftVersion":"fixture-game","loaderVersion":"fixture-loader","companionVersion":"0.1",
 "actions":[{"id":"key.inventory","description":"Inventory","category":"Gameplay","input":"key.keyboard.e",
 "modifier":"","context":"in_game","bound":true},{"id":"key.test","description":"Test","category":"Test",
 "input":"","modifier":"","context":"unknown","bound":false}]}
""";
var companionFixture = MinecraftCompanionClient.ParseSnapshot(System.Text.Encoding.UTF8.GetBytes(companionFixtureJson));
Check(companionFixture.Actions.Count == 2 && !companionFixture.Actions[1].Bound &&
    companionFixture.Actions[0].Id == "key.inventory", "Companion v1 parses bound and unbound stable action IDs");
foreach (var bad in new[]
{
    companionFixtureJson.Replace("\"protocol\":1", "\"protocol\":2"),
    companionFixtureJson.Replace("\"protocol\":1", "\"protocol\":1,\"protocol\":1"),
    companionFixtureJson.Replace("\"key.test\"", "\"key.inventory\""),
    companionFixtureJson.Replace("\"bound\":true", "\"bound\":\"true\""),
    companionFixtureJson.Replace("\"key.keyboard.e\"", "\"\""),
    companionFixtureJson.Replace("\"Inventory\"", "\"Inventory\\nInjected\"")
})
{
    bool rejected = false;
    try { MinecraftCompanionClient.ParseSnapshot(System.Text.Encoding.UTF8.GetBytes(bad)); }
    catch (InvalidDataException) { rejected = true; }
    Check(rejected, "Reject unsupported version, duplicate fields/IDs or invalid companion action values");
}
bool badTokenRejected = false;
try { await MinecraftCompanionClient.ReadActionsAsync(37613, "not-a-token"); }
catch (ArgumentException) { badTokenRejected = true; }
Check(badTokenRejected, "Invalid token rejected before opening network connection");

static async Task<(CompanionSnapshot? Snapshot, Exception? Error, string Request)> CompanionHttpFixture(
    string status, string body, string extraHeaders = "")
{
    using var fixtureTimeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
    var listener = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
    listener.Start();
    try
    {
        int port = ((System.Net.IPEndPoint)listener.LocalEndpoint).Port;
        string fixtureToken = new string('a', 64);
        var readTask = MinecraftCompanionClient.ReadActionsAsync(port, fixtureToken, fixtureTimeout.Token);
        using var accepted = await listener.AcceptTcpClientAsync(fixtureTimeout.Token);
        using var stream = accepted.GetStream();
        using var reader = new StreamReader(stream, System.Text.Encoding.ASCII, false, 1024, leaveOpen: true);
        var requestLines = new List<string>();
        while (await reader.ReadLineAsync(fixtureTimeout.Token) is { Length: > 0 } line)
            requestLines.Add(line);
        byte[] payload = System.Text.Encoding.UTF8.GetBytes(body);
        byte[] header = System.Text.Encoding.ASCII.GetBytes(
            $"HTTP/1.1 {status}\r\nContent-Type: application/json\r\nContent-Length: {payload.Length}\r\n" +
            $"Connection: close\r\n{extraHeaders}\r\n");
        await stream.WriteAsync(header, fixtureTimeout.Token);
        await stream.WriteAsync(payload, fixtureTimeout.Token);
        await stream.FlushAsync(fixtureTimeout.Token);
        string captured = string.Join("\n", requestLines);
        try { return (await readTask, null, captured); }
        catch (Exception ex) { return (null, ex, captured); }
    }
    finally { listener.Stop(); }
}

var validCompanionHttp = await CompanionHttpFixture("200 OK", companionFixtureJson);
Check(validCompanionHttp.Snapshot?.Actions.Count == 2 &&
    validCompanionHttp.Request.StartsWith("GET /v1/actions HTTP/1.1") &&
    validCompanionHttp.Request.Contains("Authorization: Bearer " + new string('a', 64), StringComparison.OrdinalIgnoreCase),
    "Actual loopback GET transmits explicit bearer authorization");
var deniedCompanionHttp = await CompanionHttpFixture("401 Unauthorized", "");
Check(deniedCompanionHttp.Error is InvalidDataException && deniedCompanionHttp.Error.Message.Contains("Pairing rejected"),
    "Companion authentication failure is not treated as empty actions");
var redirectCompanionHttp = await CompanionHttpFixture("302 Found", "", "Location: http://127.0.0.1:1/other\r\n");
Check(redirectCompanionHttp.Error is InvalidDataException && redirectCompanionHttp.Error.Message.Contains("302"),
    "Companion client does not follow redirect");
var invalidCompanionHttp = await CompanionHttpFixture("200 OK", "{}");
Check(invalidCompanionHttp.Error is InvalidDataException, "Invalid successful HTTP response is rejected");


// Rebinding client validation: unsupported modifiers, keys and no-op edits never connect.
Check(MinecraftCompanionClient.SupportedInput("key.keyboard.f24") &&
    MinecraftCompanionClient.SupportedInput("key.keyboard.e") &&
    MinecraftCompanionClient.SupportedInput("") &&
    !MinecraftCompanionClient.SupportedInput("key.keyboard.f25") &&
    !MinecraftCompanionClient.SupportedInput("key.keyboard.e\n"), "Restricted rebind input IDs");
bool invalidRebindRejected = false;
try { await MinecraftCompanionClient.RebindAsync(37613, new string('a', 64),
    companionFixture.Actions[0] with { Modifier = "CONTROL" }, "key.keyboard.f13"); }
catch (ArgumentException) { invalidRebindRejected = true; }
Check(invalidRebindRejected, "Modified key rebind rejected before connection");


Check(companionFixture.EditPermission == CompanionEditPermission.Unknown, "Older snapshot has unknown edit permission");
foreach (var (wire, expected) in new[]
{
    ("enabled", CompanionEditPermission.Enabled), ("disabled", CompanionEditPermission.Disabled),
    ("screen_closed", CompanionEditPermission.ScreenClosed), ("connected", CompanionEditPermission.Connected),
    ("future_value", CompanionEditPermission.Unknown)
})
{
    var permissionJson = companionFixtureJson.Replace("\"protocol\":1", $"\"protocol\":1,\"editPermission\":\"{wire}\"");
    var snapshotWithPermission = MinecraftCompanionClient.ParseSnapshot(System.Text.Encoding.UTF8.GetBytes(permissionJson));
    Check(snapshotWithPermission.EditPermission == expected, "Companion permission decoding: " + wire);
}
static async Task<(Exception? Error, string Request)> CompanionEditHttpFixture(string status, string body,
    CompanionAction action)
{
    using var fixtureTimeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
    var listener = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
    listener.Start();
    try
    {
        var task = MinecraftCompanionClient.RebindAsync(((System.Net.IPEndPoint)listener.LocalEndpoint).Port,
            new string('a', 64), action, "key.keyboard.f13", fixtureTimeout.Token);
        using var accepted = await listener.AcceptTcpClientAsync(fixtureTimeout.Token);
        using var stream = accepted.GetStream();
        using var reader = new StreamReader(stream, System.Text.Encoding.ASCII, false, 1024, leaveOpen: true);
        var lines = new List<string>();
        while (await reader.ReadLineAsync(fixtureTimeout.Token) is { Length: > 0 } line) lines.Add(line);
        int length = int.Parse(lines.Single(l => l.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase)).Split(':')[1]);
        var chars = new char[length];
        if (await reader.ReadBlockAsync(chars.AsMemory(), fixtureTimeout.Token) != chars.Length)
            throw new EndOfStreamException("Truncated edit fixture request.");
        var payload = System.Text.Encoding.UTF8.GetBytes(body);
        await stream.WriteAsync(System.Text.Encoding.ASCII.GetBytes(
            $"HTTP/1.1 {status}\r\nContent-Type: application/json\r\nContent-Length: {payload.Length}\r\nConnection: close\r\n\r\n"), fixtureTimeout.Token);
        await stream.WriteAsync(payload, fixtureTimeout.Token);
        await stream.FlushAsync(fixtureTimeout.Token);
        string request = string.Join("\n", lines) + "\n\n" + new string(chars);
        try { await task; return (null, request); }
        catch (Exception ex) { return (ex, request); }
    }
    finally { listener.Stop(); }
}
var editOk = await CompanionEditHttpFixture("200 OK", """{"status":"applied"}""", companionFixture.Actions[0]);
Check(editOk.Error == null && editOk.Request.StartsWith("POST /v1/rebind HTTP/1.1") &&
    editOk.Request.EndsWith("key.inventory\nkey.keyboard.e\nkey.keyboard.f13"), "Acknowledged edit and exact expected-value request");
var editForbidden = await CompanionEditHttpFixture("403 Forbidden", "", companionFixture.Actions[0]);
Check(editForbidden.Error is CompanionEditRejectedException deniedEdit &&
    deniedEdit.StatusCode == System.Net.HttpStatusCode.Forbidden && deniedEdit.Message.Contains("Enable keybinding edits"),
    "Disabled edit gets definitive rejection and actionable guidance");
var editStale = await CompanionEditHttpFixture("409 Conflict", "", companionFixture.Actions[0]);
Check(editStale.Error is CompanionEditRejectedException, "Stale/shared edit explicitly rejected");
var editUnavailable = await CompanionEditHttpFixture("503 Service Unavailable", "", companionFixture.Actions[0]);
Check(editUnavailable.Error is InvalidDataException, "Server failure is not treated as definitive rejection");
var editMalformed = await CompanionEditHttpFixture("200 OK", "{}", companionFixture.Actions[0]);
Check(editMalformed.Error is InvalidDataException, "Malformed acknowledgment is not success");


var filteredCompanionRows = MinecraftCompanionView.FilterAndSort(companionFixture.Actions,
    "inventory", 0, null, 1, 0, false);
Check(filteredCompanionRows.Count == 1 && filteredCompanionRows[0].Id == "key.inventory",
    "Companion column search and bound filter compose");
Check(MinecraftCompanionView.FilterAndSort(companionFixture.Actions, "", -1, "Test", 2, 0, true)
    .Single().Id == "key.test", "Companion category and unbound filter compose");
Check(MinecraftCompanionView.FilterAndSort(companionFixture.Actions, "", -1, null, 0, 0, true)
    .Select(a => a.Id).SequenceEqual(new[] { "key.test", "key.inventory" }), "Companion descending view sort");
Check(MinecraftCompanionView.FromVirtualKey(0x7c) == "key.keyboard.f13" &&
    MinecraftCompanionView.FromVirtualKey(0x87) == "key.keyboard.f24" &&
    MinecraftCompanionView.FromVirtualKey(0x42) == "key.keyboard.b" &&
    MinecraftCompanionView.FromVirtualKey(0x21) == "key.keyboard.page.up" &&
    MinecraftCompanionView.FromVirtualKey(0x61) == null,
    "Companion capture maps Windows ordinary VKs, not keypad/scancode aliases");
Check(MinecraftCompanionView.NormalizeInput(".B") == "key.keyboard.b" &&
    MinecraftCompanionView.NormalizeInput("F19") == "key.keyboard.f19" &&
    MinecraftCompanionView.NormalizeInput("(unbound)") == "" &&
    MinecraftCompanionView.SupportedChoices.Skip(1).All(MinecraftCompanionClient.SupportedInput),
    "Companion typed aliases and complete supported choice list");


var sharedCompanionAction = new CompanionAction("key.other", "Other", "Gameplay", "key.keyboard.f13", "", "in_game", true);
var reviewedConflicts = MinecraftCompanionClient.SharedInputs(companionFixture.Actions.Append(sharedCompanionAction),
    "key.inventory", "key.keyboard.e", "key.keyboard.f13");
Check(reviewedConflicts.Count == 1 && reviewedConflicts[0].Id == "key.other", "Only other old/new shared mappings are reviewed");
string reviewedDigest = MinecraftCompanionClient.ConflictDigest(reviewedConflicts);
Check(reviewedDigest.Length == 64 && MinecraftCompanionClient.ConflictDigest(Array.Empty<CompanionAction>()) ==
    "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855" &&
    reviewedDigest != MinecraftCompanionClient.ConflictDigest(new[] { sharedCompanionAction with { Modifier = "SHIFT" } }),
    "Conflict digest changes when reviewed modifier changes");
Check(!companionFixture.SharedConflictConfirmation &&
    MinecraftCompanionClient.ParseSnapshot(System.Text.Encoding.UTF8.GetBytes(companionFixtureJson.Replace(
        "\"protocol\":1", "\"protocol\":1,\"sharedConflictConfirmation\":true"))).SharedConflictConfirmation,
    "Shared edit capability is explicit and absent for old companion");


// Legacy local K8850 layers must not block supported-layer upload planning.
var legacyK8850 = new K8850Profile
{
    Name = "Old experimental profile",
    Bindings = new() { ["1:1"] = "F13", ["3:25"] = "F24", ["4:1"] = "invalid legacy draft", ["16:25"] = "B" },
    Labels = new() { ["1:1"] = "First", ["4:1"] = "Old", ["6:2"] = "Label only" },
    LayerNames = new() { [1] = "Game", [4] = "Old", [8] = "Name only" }
};
var supportedK8850 = legacyK8850.SupportedBindings();
Check(supportedK8850.Select(x => x.Key).SequenceEqual(new[] { "1:1", "3:25" }) &&
    supportedK8850.All(x => {
        var (layer, slot) = K8850Profiles.ParseSlot(x.Key);
        return K8850Profile.SupportedLayer(K8850Binding.Encode(slot, layer, x.Value)[3]);
    }), "Only supported K8850 assignments are encoded for upload, even with invalid legacy draft");
Check(legacyK8850.LegacyBindings().Select(x => x.Key).SequenceEqual(new[] { "4:1", "16:25" }) &&
    legacyK8850.LegacyLayers().SequenceEqual(new[] { 4, 6, 8, 16 }), "Legacy bindings, labels and layer names remain visible");
var cleanK8850 = legacyK8850.SupportedCopy("Clean copy");
Check(cleanK8850.Name == "Clean copy" && cleanK8850.Bindings.Count == 2 &&
    cleanK8850.Labels.Count == 1 && cleanK8850.LayerNames.Count == 1 &&
    cleanK8850.LegacyLayers().Length == 0 && legacyK8850.Bindings.Count == 4,
    "Three-layer copy preserves original and supported labels/names");
cleanK8850.Bindings["1:1"] = "A";
Check(legacyK8850.Bindings["1:1"] == "F13", "Clean profile has independent dictionaries");
Check(new K8850Profile { Bindings = new() { ["4:1"] = "F13" } }.SupportedBindings().Length == 0,
    "Legacy-only profile has no uploadable assignments");


// Cross-language persisted joystick assignment compatibility and stale write protection.
var joystickTestRoot = Path.Combine(Path.GetTempPath(), "g13-joystick-" + Guid.NewGuid().ToString("N"));
try
{
    var joystickDir = Path.Combine(joystickTestRoot, "config", "g13reborn-joystick-bindings");
    Directory.CreateDirectory(joystickDir);
    const string joystickHeader = "device\tvJoy Device\t0300000034120000adbe000000000000\t32\t9\t0";
    string joystickName = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
        System.Text.Encoding.UTF8.GetBytes(joystickHeader))).ToLowerInvariant() + ".txt";
    string joystickPath = Path.Combine(joystickDir, joystickName);
    string joystickV1 = "g13reborn-joystick-bindings-v1\n" + joystickHeader + "\n1\tkey.inventory\n5\tkey.jump\n";
    File.WriteAllText(joystickPath, joystickV1);
    var joystickLoaded = MinecraftJoystickBindings.Load(joystickPath);
    Check(joystickLoaded.Limit == 32 && joystickLoaded.Assignments[5].Mode == JoystickInputMode.Auto,
        "Desktop reads original companion v1 Auto format");
    var joystickDraft = joystickLoaded.Assignments.ToDictionary(x => x.Key, x => x.Value);
    joystickDraft[5] = new JoystickAssignment("key.jump", JoystickInputMode.Hold);
    joystickDraft[32] = new JoystickAssignment("key.drop", JoystickInputMode.Click);
    joystickDraft[11] = new JoystickAssignment("key.test.toggle_engine", JoystickInputMode.Auto);
    var joystickChanges = MinecraftJoystickBindings.Changes(joystickLoaded, joystickDraft);
    Check(joystickChanges.Count == 3 && joystickChanges.Any(x => x.Contains("Button 11: (unassigned)") &&
        x.Contains("key.test.toggle_engine")), "Preview includes newly assigned button 11");
    Check(MinecraftJoystickBindings.Changes(joystickLoaded, joystickLoaded.Assignments).Count == 0,
        "No changes when draft equals disk");
    int joystickGuards = 0;
    string joystickBackup = MinecraftJoystickBindings.Save(joystickLoaded, joystickDraft, () => joystickGuards++);
    Check(joystickGuards == 2 && File.ReadAllText(joystickBackup) == joystickV1 &&
        MinecraftJoystickBindings.Load(joystickPath).Assignments.OrderBy(x => x.Key).SequenceEqual(joystickDraft.OrderBy(x => x.Key)),
        "Desktop saves v2 modes and retains exact original backup");
    var joystickReload = MinecraftJoystickBindings.Load(joystickPath);
    Check(joystickReload.Assignments[11].Id == "key.test.toggle_engine" &&
        MinecraftJoystickBindings.Changes(joystickReload, joystickDraft).Count == 0,
        "New button 11 survives immediate independent disk reload");
    bool joystickStale = false;
    try { MinecraftJoystickBindings.Save(joystickLoaded, joystickDraft, () => { }); }
    catch (InvalidDataException) { joystickStale = true; }
    Check(joystickStale, "Stale joystick file rejected");
    bool joystickGuard = false;
    var joystickCurrent = MinecraftJoystickBindings.Load(joystickPath);
    try { MinecraftJoystickBindings.Save(joystickCurrent, new Dictionary<int, JoystickAssignment>(), () => throw new InvalidOperationException()); }
    catch (InvalidOperationException) { joystickGuard = true; }
    Check(joystickGuard && File.ReadAllBytes(joystickPath).SequenceEqual(joystickCurrent.Original),
        "Closed-game guard prevents save");
    File.WriteAllText(joystickPath, "g13reborn-joystick-bindings-v2\n" + joystickHeader + "\n5\tkey.jump\tINVALID\n");
    bool joystickInvalid = false;
    try { MinecraftJoystickBindings.Load(joystickPath); } catch (InvalidDataException) { joystickInvalid = true; }
    Check(joystickInvalid, "Unknown mode rejected");
}
finally { Directory.Delete(joystickTestRoot, recursive: true); }


// Physical assignment allocation never replaces an existing Minecraft action.
var physicalFile = new JoystickBindingFile("unused", "device\tvJoy Device\tguid\t32\t2\t0", "vJoy Device", 32,
    Array.Empty<byte>(), new Dictionary<int, JoystickAssignment> { [1] = new("key.inventory", JoystickInputMode.Auto) });
var physicalExisting = MinecraftPhysicalAssignment.Plan(physicalFile, new("key.inventory", JoystickInputMode.Auto),
    7, new HashSet<int> { 1, 2 });
Check(physicalExisting.Button == 1 && !physicalExisting.NeedsCompanionSave && physicalExisting.SharedRoute,
    "Existing action reused with shared-route warning");
var physicalNew = MinecraftPhysicalAssignment.Plan(physicalFile, new("key.jump", JoystickInputMode.Hold),
    7, new HashSet<int> { 2 });
Check(physicalNew.Button == 7 && physicalNew.NeedsCompanionSave && physicalNew.Assignments[1].Id == "key.inventory" &&
    !physicalFile.Assignments.ContainsKey(7), "Preferred free route allocated without mutating original");
var physicalFallback = MinecraftPhysicalAssignment.Plan(physicalFile, new("key.jump", JoystickInputMode.Auto),
    2, new HashSet<int> { 2 });
Check(physicalFallback.Button == 3, "Reserved and existing buttons skipped");
bool physicalModeRejected = false, physicalFullRejected = false;
try { MinecraftPhysicalAssignment.Plan(physicalFile, new("key.inventory", JoystickInputMode.Hold), null, new HashSet<int>()); }
catch (InvalidOperationException) { physicalModeRejected = true; }
try { MinecraftPhysicalAssignment.Plan(physicalFile, new("key.jump", JoystickInputMode.Auto), null,
    Enumerable.Range(1, 32).ToHashSet()); }
catch (InvalidOperationException) { physicalFullRejected = true; }
Check(physicalModeRejected && physicalFullRejected, "Mode conflicts and exhausted routes fail without overwriting");
var physicalProfiles = new[] { MappingProfile.CreateDefault("A"), MappingProfile.CreateDefault("B") };
Check(MinecraftPhysicalAssignment.Reserved(physicalProfiles, "A", 1, 0).Contains(1) &&
    !MinecraftPhysicalAssignment.Reserved(physicalProfiles.Take(1), "A", 1, 0).Contains(1),
    "Other profiles reserve routes; selected physical mapping excluded");

var labelDevice = new CompanionJoystickDevice("fixture", "vJoy Device", "unused", "revision", physicalFile, null);
var labelSnapshot = new CompanionSnapshot("1.21.1", "21.1.266", "0.19.0",
    new[] { new CompanionAction("key.inventory", "Open/Close Inventory", "Inventory", "", "", "in_game", false) },
    JoystickDevices: new[] { labelDevice });
Check(MinecraftCompanionView.SavedJoystickLabel(labelSnapshot, "VJoyButton", "1") == "Open/Close Inventory [Auto]" &&
    MinecraftCompanionView.SavedJoystickLabel(labelSnapshot, "VJoyButton", "2") == "Unassigned" &&
    MinecraftCompanionView.SavedJoystickLabel(null, "VJoyButton", "1") == "Not read" &&
    MinecraftCompanionView.SavedJoystickLabel(labelSnapshot, "Keyboard", "1") == "" &&
    MinecraftCompanionView.SavedJoystickLabel(labelSnapshot with { JoystickDevices = new[] { labelDevice, labelDevice } },
        "VJoyButton", "1") == "vJoy unavailable",
    "Mapping labels reflect unique saved vJoy plan without guessing on unavailable devices");

// Moving manual activation to the advanced menu must not alter authorization gates.
var advancedFixture = labelSnapshot with { JoystickActivation = true };
var advancedManual = MinecraftCompanionView.AdvancedControls(advancedFixture, true, false);
Check(advancedManual.CanRefresh && advancedManual.CanArm && !advancedManual.CanDisarm,
    "Advanced menu preserves explicit manual arm with saved plan");
var advancedPermission = MinecraftCompanionView.AdvancedControls(advancedFixture with { ManagedAllowed = true }, true, false);
Check(advancedPermission.CanRefresh && !advancedPermission.CanArm && advancedPermission.CanDisarm &&
    advancedPermission.DisarmText.StartsWith("Revoke managed permission"),
    "Managed grant blocks manual arm but can be revoked without an active plan");
var advancedArmed = MinecraftCompanionView.AdvancedControls(advancedFixture with
    { JoystickTrialArmed = true, ManagedArmed = true, ManagedAllowed = true }, true, false);
Check(!advancedArmed.CanArm && advancedArmed.CanDisarm && advancedArmed.DisarmText == "Disarm...",
    "Suspended managed bindings retain explicit disarm access");
var advancedLegacy = MinecraftCompanionView.AdvancedControls(advancedFixture with { JoystickTrialArmed = true }, true, false);
Check(!advancedLegacy.CanArm && advancedLegacy.CanDisarm, "Legacy manual arm can be disarmed");
var advancedBusy = MinecraftCompanionView.AdvancedControls(advancedFixture with { ManagedAllowed = true }, false, false);
Check(!advancedBusy.CanRefresh && !advancedBusy.CanArm && !advancedBusy.CanDisarm,
    "Busy or unpaired advanced commands stay disabled");
var advancedUnknown = MinecraftCompanionView.AdvancedControls(null, true, true);
Check(advancedUnknown.CanRefresh && !advancedUnknown.CanArm && advancedUnknown.CanDisarm,
    "Cached managed target preserves disarm access when snapshot unknown");
Check(!MinecraftCompanionView.AdvancedControls(advancedFixture with { JoystickDevices = null }, true, false).CanArm,
    "Advanced manual arm needs unique saved vJoy plan");

// Other profiles/layers are mutually exclusive routes, not hard reservations.
var crossProfileRoutes = new HashSet<int>(Enumerable.Range(1, 25));
var sharedPreferred = MinecraftPhysicalAssignment.Plan(physicalFile, new("key.jump", JoystickInputMode.Hold),
    3, new HashSet<int> { 2 }, crossProfileRoutes);
Check(sharedPreferred.Button == 3 && sharedPreferred.SharedRoute && sharedPreferred.NeedsCompanionSave,
    "Preserve selected free route even if another profile uses it; require shared warning");
var preferUnshared = MinecraftPhysicalAssignment.Plan(physicalFile, new("key.jump", JoystickInputMode.Auto),
    2, new HashSet<int> { 2 }, crossProfileRoutes);
Check(preferUnshared.Button == 26 && !preferUnshared.SharedRoute,
    "If preferred route conflicts, choose unused route without sharing first");
var crossProfileFallback = MinecraftPhysicalAssignment.Plan(physicalFile, new("key.jump", JoystickInputMode.Auto),
    null, new HashSet<int> { 2 }, new HashSet<int>(Enumerable.Range(1, 32)));
Check(crossProfileFallback.Button == 3 && crossProfileFallback.SharedRoute,
    "Other profiles alone cannot exhaust allocation");
Check(!MinecraftPhysicalAssignment.Reserved(physicalProfiles, "A", 1, 0, currentLayerOnly: true).Contains(1),
    "Current-layer reservations exclude other profiles and selected physical key");

var analogProfile = MappingProfile.CreateDefault("Analog fixture");
Check(!analogProfile.MinecraftAnalogMovement, "Existing/default profiles opt out of analog");
analogProfile.MinecraftAnalogMovement = true;
Check(analogProfile.Clone("Clone").MinecraftAnalogMovement && analogProfile.ForLayer(2).MinecraftAnalogMovement,
    "Analog preference survives profile and layer cloning");

// Radial response preserves default behavior and direction.
Check(ThumbstickMapper.Response(.5) == .5 &&
    Math.Abs(ThumbstickMapper.Response(.5, 100, 2) - .25) < 1e-10 &&
    ThumbstickMapper.Response(.5, 100, .5) > .5 &&
    ThumbstickMapper.Response(.75, 200, 1) == 1 &&
    ThumbstickMapper.Response(1, 50, 1) == .5,
    "Linear, progressive, responsive and sensitivity shaping");
var shaped = ThumbstickMapper.Map(255, 0, sensitivityPercent: 200, curveExponent: .5);
Check(Math.Abs(Math.Sqrt(shaped.X * shaped.X + shaped.Y * shaped.Y) - 1) < 1e-9 &&
    shaped.X > 0 && shaped.Y < 0 &&
    ThumbstickMapper.Map(127, 128, sensitivityPercent: 200, curveExponent: .5) == (0, 0),
    "Response preserves radial direction, saturation and neutral");
analogProfile.ThumbstickSensitivityPercent = 75;
analogProfile.ThumbstickCurveExponent = 2;
analogProfile.Validate();
Check(analogProfile.Clone("Shaped").ThumbstickSensitivityPercent == 75 &&
    analogProfile.ForLayer(2).ThumbstickCurveExponent == 2,
    "Thumbstick response survives profile/layer cloning");
bool invalidCurve = false;
try { analogProfile.ThumbstickCurveExponent = double.NaN; analogProfile.Validate(); }
catch (ArgumentException) { invalidCurve = true; }
Check(invalidCurve, "Invalid thumbstick curve rejected");

// Digital thumbstick and ordinary button outputs share one key union.
var digitalProfile = MappingProfile.CreateDefault("Digital fixture");
Check(digitalProfile.ThumbstickMode == ThumbstickOutputMode.Analog, "Legacy/default mode is analog");
digitalProfile.ThumbstickMode = ThumbstickOutputMode.DigitalWasd;
digitalProfile.Buttons[0] = new ButtonAction { Kind = MappingKind.Keyboard, Parameter = "W" };
var digitalEngine = new ButtonTransitionEngine(digitalProfile);
static G13InputReport DigitalReport(byte x, byte y, byte buttons = 0)
{
    if (!G13InputReport.TryParse(new byte[] { 1, x, y, buttons, 0, 0, 0, 0 }, out var report) || report is null)
        throw new Exception("Bad digital fixture");
    return report;
}
Check(digitalEngine.Apply(DigitalReport(128, 0)).Count == 0, "Digital held at start suppressed");
digitalEngine.Apply(DigitalReport(128, 128));
Check(digitalEngine.Apply(DigitalReport(128, 0)).SequenceEqual(new[] { new InputEvent(InputEventKind.KeyDown, 'W') }),
    "Forward emits W after neutral");
Check(digitalEngine.Apply(DigitalReport(128, 80)).Count == 0, "Digital hysteresis holds W");
Check(digitalEngine.Apply(DigitalReport(255, 0, 1)).SequenceEqual(new[] { new InputEvent(InputEventKind.KeyDown, 'D') }),
    "Diagonal and overlapping G-key use key union");
Check(digitalEngine.Apply(DigitalReport(128, 128, 1)).SequenceEqual(new[] { new InputEvent(InputEventKind.KeyUp, 'D') }),
    "Centre releases D but G-key retains W");
Check(digitalEngine.ReleaseAll().SequenceEqual(new[] { new InputEvent(InputEventKind.KeyUp, 'W') }),
    "ReleaseAll releases W");
Check(digitalEngine.Apply(DigitalReport(128, 0)).Count == 0, "Release resets neutral gate");
var disabledProfile = digitalProfile.Clone("Disabled fixture");
disabledProfile.ThumbstickMode = ThumbstickOutputMode.Disabled;
Check(new ButtonTransitionEngine(disabledProfile).Apply(DigitalReport(255, 0)).Count == 0 &&
    digitalProfile.Clone("Copy").ThumbstickMode == ThumbstickOutputMode.DigitalWasd,
    "Disabled ignores axes and mode is cloned");
Check(ForwardingOutputPolicy.Warnings(new[] { digitalProfile }, false, true).Any(s => s.Contains("digital WASD")),
    "Warn when digital output is disabled");

var customDirection = digitalProfile.Clone("Custom direction");
customDirection.ThumbstickForward = "Up";
customDirection.ThumbstickRight = "Ctrl+Right";
customDirection.ThumbstickBackward = "";
var customEngine = new ButtonTransitionEngine(customDirection);
customEngine.Apply(DigitalReport(128, 128));
var customDiagonal = customEngine.Apply(DigitalReport(255, 0));
Check(customDiagonal.Contains(new InputEvent(InputEventKind.KeyDown, 0x26)) &&
    customDiagonal.Contains(new InputEvent(InputEventKind.KeyDown, 0x27)) &&
    customDiagonal.Contains(new InputEvent(InputEventKind.KeyDown, 0x11)),
    "Custom digital directional chords and diagonals");
Check(customEngine.DigitalKeys.Count == 3, "Digital monitor reports engine-requested direction keys");
customEngine.Apply(DigitalReport(128, 128));
Check(customEngine.DigitalKeys.Count == 0 && customEngine.Apply(DigitalReport(128, 255)).Count == 0,
    "Unassigned direction stays inactive");
Check(customDirection.Clone("Copy custom").ThumbstickRight == "Ctrl+Right",
    "Custom directions cloned");

// Drop telemetry cursor, local deletion and direction/dimension isolation.
var dropStream = Guid.NewGuid().ToString();
var dropWorld = Guid.NewGuid().ToString();
var dropAt = new DropPosition(dropWorld,"minecraft:overworld",10,72,-10,10000);
var dropEvent = new DropEvent(1,10000,dropAt,"minecraft:stone","Stone",1,"held");
var dropBatch = new DropBatch(true,dropStream,1,false,new DropPosition(dropWorld,"minecraft:overworld",0,64,0,10000),[dropEvent]);
var dropHistory = new MinecraftDropHistory();
Check(dropHistory.Accept(MinecraftDropHistory.Parse(System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(dropBatch))) &&
    dropHistory.Rows.Count==1 && dropHistory.Cursor==1,"Drop feed accepted");
var dropRelative = MinecraftDropHistory.Relative(dropHistory.Position,dropAt);
Check(dropRelative.HasValue && dropRelative.Value.Direction=="NE" && dropRelative.Value.Vertical==8 &&
    Math.Abs(dropRelative.Value.Distance-Math.Sqrt(264))<0.001,"Drop relative compass and distance");
Check(MinecraftDropHistory.Relative(dropHistory.Position,dropAt with { Dimension="minecraft:the_nether" })==null &&
    MinecraftDropHistory.Relative(dropHistory.Position,dropAt with { World=Guid.NewGuid().ToString() })==null,
    "No cross-session or dimension distance");
var dropIds = dropHistory.Rows.Select(r=>r.Id).ToHashSet();
dropHistory.Pin(dropIds); dropHistory.ClearUnpinned();
Check(dropHistory.Rows.Count==1 && dropHistory.Rows[0].Pinned,"Pin protects record from bulk clearing");
dropHistory.Recover(dropIds); dropHistory.ClearRecovered();
Check(dropHistory.Rows[0].Recovered,"Pinned recovered record retained");
dropHistory.Remove(dropIds);
Check(!dropHistory.Accept(dropBatch) && dropHistory.Rows.Count==0,"Deleted records never replay");
var dropFile = Path.Combine(Path.GetTempPath(), "g13-drops-"+Guid.NewGuid().ToString("N")+".json");
try {
    dropHistory.Save(dropFile);
    var restoredDrops = new MinecraftDropHistory(); restoredDrops.Load(dropFile);
    Check(restoredDrops.Cursor==1 && !restoredDrops.Accept(dropBatch) && restoredDrops.Rows.Count==0,"Persisted cursor prevents replay after restart");
    var newStream = dropBatch with { Stream=Guid.NewGuid().ToString() };
    Check(restoredDrops.Accept(newStream) && restoredDrops.Rows.Count==1,"New consent stream starts new cursor");
    Check(restoredDrops.Fresh(11000) && !restoredDrops.Fresh(14000),"Stale position suppressed");
} finally { File.Delete(dropFile); }

// Background polls must not affect pairing-button eligibility. Actual
// operations and a reserved/open dialog remain mutually exclusive.
Check(MinecraftCompanionView.CanOpenPairing(false, false, false, false),
    "Pairing available during background polling");
Check(!MinecraftCompanionView.CanOpenPairing(true, false, false, false) &&
    !MinecraftCompanionView.CanOpenPairing(false, true, false, false) &&
    !MinecraftCompanionView.CanOpenPairing(false, false, true, false) &&
    !MinecraftCompanionView.CanOpenPairing(false, false, false, true),
    "Pairing blocked for dialog reservation, explicit edit, forwarding transition or hardware operation");
