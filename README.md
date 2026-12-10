# G13Reborn

A replacement configuration and input-routing application for the Logitech G13 Advanced Gameboard on Windows. Also includes a standalone hardware configuration editor for the K8850 16-key, 3-encoder USB macropad.

## Unified device workspace

The left sidebar lists supported device families, reports the result of the last read-only HID scan, and lets you switch between Logitech G13 and K8850 without closing either editor. **Refresh devices** updates the inventory and available interfaces. The family list is not a count of physical devices; the device-specific selector remains authoritative for selecting a particular HID interface.

G13 forwarding can remain active when viewing K8850; its status remains visible in the sidebar. Use the shared sidebar's single **Start forwarding** / **Stop / release** button from either device page. It is disabled during start and stop transitions. Starting is blocked during an in-flight K8850 hardware operation; stopping remains available. K8850 assignments remain hardware-stored and are never automatically uploaded when switching pages. The K8850 workspace is loaded on first selection, retains local edits and undo history during page switches, and saves on normal application close. Switching away or closing during a K8850 hardware operation is blocked.

Family capabilities are described by a common catalog; firmware-specific validation and protocols remain in the existing device implementations. K8850 RGB is experimental, not a detected physical capability.

## K8850 USB macropad

Select **K8850 Macropad** in the device sidebar of G13Reborn.Config to open its editor for the 16-key, three-rotary-encoder CH57x-style macropad. A Logitech G13, vJoy and the virtual HID driver are not required for this editor. The macropad stores assignments in its own firmware and emits ordinary keyboard, mouse and consumer-control reports without G13Reborn running.

**Tested device:** wired USB VID `514C`, PID `8850`, 16 keys, three encoders (counterclockwise, press and clockwise), three physical layers, revision `0100`, vendor interface MI_00, 65-byte input/output reports. Devices sharing these identifiers may have different firmware; compatibility with every variant is not guaranteed.

### Getting started

1. Connect the macropad and close its original configuration utility. Run the Config app using the commands below, then select **K8850 Macropad** in the sidebar.
2. Select the device and click **Read from device...**. On the tested hardware, the editor reads 75 stored assignments across three layers. Review the comparison, optionally save a raw JSON backup, and import decoded assignments as a new local profile. The raw backup is archival, not a hardware restore file.
3. Choose an **editing layer**, click a key or encoder action, and choose an assignment category. Edit the shortcut and modifiers or open the contextual macro/mouse editor. Right-click a slot for copy, paste, swap and other commands; drag to swap or Ctrl+drag to copy.
4. Use **Upload changes...** to review and send changed assignments. **More uploads** offers selected-slot and whole-profile uploads. **Device > Verify after upload** is enabled by default and compares the stored payloads with the intended assignments.
5. Test in a harmless application such as Notepad. Use the physical layer button to change hardware layers; the editor cannot detect the active hardware layer.

Local editing and saving do not write hardware. Unknown/unassigned local slots are not erased or uploaded. Readback verification checks supported payloads, not unidentified flags or every byte of firmware state. A successful USB write alone is not proof that firmware stored the intended value. If an upload is interrupted, read from the device before retrying.

### Assignment examples

| Assignment | Meaning |
| --- | --- |
| `F13`, `Ctrl+F14` | Keyboard keys or chords |
| `International 1`, `Language 3` | Extended HID usages |
| `A,D,B,B,B,B,E` | Hardware keyboard sequence |
| `A@1000,B@1000,C` | Timed sequence; observed delay before the associated key |
| `Volume Up`, `Next Track` | Consumer/media controls |
| `Left Click`, `Wheel Down` | Mouse actions |
| `Mouse: Ctrl+Wheel -3`, `Mouse: Move 10 -10` | Modified scroll and relative movement |
| `hex: 68` | Advanced raw keyboard token sequence |

Hardware keyboard macros have an 18-token budget (modifiers count as tokens). Delay fields are limited by the application to 0–6000 ms per non-modifier key. Exact timing and maximum firmware delay are not established for every variant.

### Profiles and Minecraft

- **Profile**: create, clone, rename, delete, import/export, validate, generate gaming profiles, and print keycap labels/reference sheets.
- **Edit**: undo/redo, assignment and layer copy, macro and mouse configuration.
- **Minecraft**: link the instance's `options.txt`, browse saved keybindings, identify unused gaming keys and suggest action labels. Auto-refresh reads the saved file; it does not modify Minecraft. Vanilla/mod translation data is read from available client/mod JARs.
- **Device > Advanced**: diagnostics and experimental RGB configuration. The tested unit appears to have only a green power indicator and transient blue layer indicators; programmable RGB had no visible effect even in the vendor utility.

Profiles and settings are saved separately from G13 profiles in `%LOCALAPPDATA%\G13Reborn\k8850-profiles.json`. Each replacement retains the previous saved version as `k8850-profiles.json.bak`. If loading fails, close the app, preserve the damaged file, and inspect/copy the backup into place manually; the application does not silently overwrite a corrupt store. Export important profiles separately for longer-term backups. Lighting presets use a separate `k8850-lighting.json` file.

### Known limitations

- Active hardware layer is not exposed by the observed USB reports. Editing-layer selection is independent.
- RGB is experimental, not verified on compatible illuminated hardware, and has no known readback. Do not assume RGB support based on the vendor utility alone.
- Unsupported readback data is not silently converted into ordinary assignments; raw export preserves the assignment reports. Some flags are still unknown.
- Extended key and multimedia support depends on Windows and the target game/application. The tested Minecraft setup recognises F13–F24 and some International/Language keys; not all HID usages are usable in every game.
- No automatic application-based K8850 hardware profile switching or host-side G13 macro forwarding is required or implied by the hardware editor.

Protocol references: [ch57x-keyboard-tool](https://github.com/kriomant/ch57x-keyboard-tool), [matching-device discussion](https://github.com/kriomant/ch57x-keyboard-tool/issues/153), and physical USB captures from the tested device. See [DEVELOPMENT_STATUS.md](DEVELOPMENT_STATUS.md) for verification history and unresolved fields.

## Verified hardware milestone

The physical G13's analog X/Y thumbstick is readable through the existing Windows HID interface, and vJoy reproduces its true analog movement as a DirectInput controller. The G1-G22 keys, thumb buttons, and the thumbstick's push-to-click also work as vJoy buttons. No Logitech driver replacement or HID writes were needed.

## Programs

**G13Reborn.Config** — the new primary configuration application:
- Edit profiles with names, a per-key action table, 0-30% analog deadzone and Y-axis inversion.
- Assign any G-key or thumb button to: Disabled (`None`), a **keyboard chord** such as `Ctrl+Shift+F1`, held left/right/middle **mouse button**, single-step wheel up/down, a **vJoy button 1-32**, or a **named macro**.
- A held physical button holds its keyboard/mouse target down; releasing it releases the corresponding input. Shared modifier keys stay pressed until the last mapped control is released. Mouse-wheel steps trigger only on a new press, not on every HID report.
- Separate **Keyboard & mouse output** and **Virtual joystick output** checkboxes, enabled by default and remembered between sessions. Forwarding remains opt-in. When forwarding stops or the G13 disconnects, the application attempts to release all injected keys/buttons and reset the virtual joystick.
- Create, clone, delete and manually select profiles. Optionally associate executable file names (e.g. `notepad.exe`) with profiles and enable automatic switching based on the foreground application's process name. The selected profile is the fallback whenever no association matches.
- Profiles persist in `%LOCALAPPDATA%\G13Reborn\profiles.json`. This is separate from the earlier diagnostics-only `button-mappings.json`.

**G13Reborn.Diagnostics** — retains HID discovery, read-only report capture, button-bit inspection, and earlier vJoy tests. Use it to troubleshoot the device; don't leave it forwarding simultaneously with the Config app.

## G13 output preferences and Logitech Gaming Software

Keyboard/mouse output (including macros) and virtual joystick output default to enabled. Choices are saved independently of profiles in `%LOCALAPPDATA%\G13Reborn\forwarding-output.json`. Disable either output for testing or when not needed; forwarding never starts automatically. Before starting, the app warns about mapped actions in the selected profile and eligible automatic-switch profiles that cannot execute with the chosen outputs. Enabled mapping layers are included; dormant layers and reserved layer selectors are excluded. The analog thumbstick is also unavailable when virtual joystick output is off.

The workspace checks for the legacy Logitech Gaming Software process `LCore.exe` on startup, every three seconds and immediately before forwarding. A persistent sidebar warning appears if detected, including if LGS starts during forwarding. Starting with LGS running requires explicit confirmation (default No); exit LGS from its notification-area icon to prevent duplicate input and macros. G13Reborn never kills or changes Logitech processes. Process-name detection is best effort and does not prove that LGS is actually emitting input or detect every possible competing input utility.

## Run the configuration app

Requirements: Windows 11, Logitech G13, .NET 10 SDK / Visual Studio 2026 with .NET desktop development workload. vJoy is optional for keyboard/mouse-only mappings.

```powershell
cd D:\Dev\G13Reborn
git pull
dotnet run --project src\G13Reborn.Config
```

1. The first run creates an in-memory **Default** profile. By default G1-G22 map to vJoy buttons 1-22, and the three thumb buttons map to 23-25. Both output types are enabled by default, but **no forwarding starts until you click Start forwarding**.
2. Configure Device 1 in vJoyConf with X/Y axes and 32 buttons, if you want vJoy output.
3. Select a G13 HID interface in the Config app. Choose a profile and edit the mapping table. For a keyboard action, set **Output action = Keyboard** and **Parameter = Ctrl+F1** (or similar).
4. Click **Save profile**, select the **Keyboard & mouse output** and/or **Virtual joystick output** checkboxes, then click **Start forwarding**.
5. Test in Notepad or `joy.cpl`. To edit mappings again, click **Stop / release** first.

### Important limitations

- **Logitech Gaming Software (LGS) might still emit its original programmed keystrokes.** G13Reborn reads HID input separately but cannot suppress LGS output. Disable/unbind conflicting LGS mappings or close LGS when testing to avoid duplicates.
- **Keyboard/mouse injection uses Windows `SendInput`**, so it follows standard desktop input focus and Windows integrity/UIPI protections: it generally cannot control elevated applications from a non-elevated process. This is not a kernel-level remapper.
- Native keyboard/mouse output uses Windows `SendInput`. Macros can type Unicode text, send key/mouse actions and delays; there is no macro recording UI, repeated-while-held behaviour or virtual joystick steps yet. LGS output suppression, window targeting, LCD and backlighting are also not implemented.
- vJoy is a third-party DirectInput virtual joystick; some games accept only XInput. Install the signed upstream driver from https://github.com/BrunnerInnovation/vJoy/releases (do not compile or replace its kernel driver just for this app).
- The Config and Diagnostics processes should not simultaneously acquire vJoy Device 1. Only one feeder can own it.
- The native vJoy DLL stays loaded within each G13Reborn process until exit. Clicking **Stop / release** still resets and relinquishes device #1; retaining the DLL avoids a vJoy hidden-window registration failure when **Start forwarding** is pressed again in the same process.
- Physical button names beyond the G keys/thumb controls have not all been confirmed; the app's mapping list derives from current known report bits. No driver changes are made.

## Repository projects

- `src/G13Reborn.Device`: Windows HID discovery and input report decoding.
- `src/G13Reborn.VirtualController`: vJoy DirectInput backend and analog stick mapping.
- `src/G13Reborn.Mapping`: profiles, chord parsing and deterministic key/mouse event transitions.
- `src/G13Reborn.Config`: WinForms profile editor and input forwarding.
- `src/G13Reborn.Diagnostics`: protocol diagnostics and input capture.
- `tests/G13Reborn.SmokeTests`: no-hardware test runner for report decoding, analog mapping, profile logic and keyboard/mouse transitions.

## Development

```powershell
dotnet build G13Reborn.slnx --configuration Release
dotnet run --configuration Release --project tests\G13Reborn.SmokeTests
```

Protocol background: https://github.com/golgote/G13 and https://github.com/cavefish-dev/g13-driver . Independently implemented without copying their source. Repository licence is not yet selected.

## Automatic profile switching

1. Stop input forwarding.
2. Choose an existing profile, or clone your current profile with **New / Clone...**. Clones intentionally start with no executable associations to avoid ambiguous matches.
3. In **Profile executables**, enter one or more executable file names separated by commas, such as `notepad.exe, kenshi_x64.exe`. Enter **file names only**, not paths or window titles.
4. Tick **Auto-switch by foreground app** and click **Save profile**.
5. Select the **manual fallback profile** in the top-left dropdown, then enable an output type and click **Start forwarding**.
6. Switch to the matching application. **Editing / fallback** remains the selected editor; **Active forwarding** shows the actual profile, thumbstick mode and selection reason. A known unassigned program uses the fallback. G13Reborn windows (including dialogs) and unavailable foreground information retain the current active profile; they do not suspend forwarding.

For Minecraft Java, enter the reserved association **`minecraft-java.exe`** instead of generic `javaw.exe` or `java.exe`. This recognizes Java processes with a Minecraft or All the Mods 10 game-window title and takes precedence over generic Java associations. It is a heuristic, not authenticated process identity; custom titles may need a future rule. Existing generic Java associations are unchanged, so remove them from a Minecraft-only profile if you want it restricted. Select a different manual fallback if you do not want that profile used in unrelated programs.

The app polls about every 300 ms. Associations are case-insensitive, unique across profiles and opt-in. The reserved token uses existing profile storage, with no migration.

**Input safety:** When changing profiles, previously simulated keyboard/mouse
keys are released, macros cancelled, vJoy buttons and axes centred, and any physically held G13
buttons are ignored until released and pressed again. A newly active analog mode waits for a fresh physical neutral sample before forwarding axes. Digital mode uses its existing neutral gate. Minecraft arming remains explicit; switching does not arm or disarm the companion. A last-read analog-arm mismatch warning recommends refreshing and explicitly disarming/re-arming if needed.

## vJoy restart regression check

With Device 1 configured in vJoyConf, run G13Reborn.Config with vJoy output
enabled. Perform **Start forwarding → Stop / release → Start forwarding**
several times without closing the application. Verify that the G13 stick and
buttons resume in `joy.cpl` on every cycle. An earlier implementation unloaded
and reloaded `vJoyInterface.dll` on each cycle, which could leave a native
registered window class behind and cause vJoy's `RegisterClassEx` and dummy
window error dialogs. The DLL is now cached per process; the vJoy device is
still released upon Stop / release and window close.

This vJoy library lifecycle change is a workaround for the existing signed
driver's userspace interface, not a kernel driver modification.


## Text macros and stepped macros

Macros belong to a named profile and are persisted in that profile's
`%LOCALAPPDATA%G13Rebornprofiles.json`.

1. Stop forwarding. Choose your profile, then click **Edit macros...**.
2. Click **New**, enter a unique macro name, and select either **Text** or
   **Steps**.
3. For Text, enter the text to type; for Steps, add actions with **Add step**.
   Available sequence actions: `Delay`, `KeyDown`, `KeyUp`,
   `KeyPress`, `MouseDown`, `MouseUp`, `MouseClick`,
   `MouseDoubleClick`, `WheelUp`, `WheelDown`. Keyboard actions
   take one key name (e.g. `Ctrl`, `A`, `F1`), mouse actions use
   `Left`, `Right`, or `Middle`. Each step can have
   **Delay after (ms)**, from 0 to 60000.
4. Click **Save macros**. In the main mapping grid, select **Macro** for
   the desired G-key and enter the macro's exact name in **Parameter**.
5. Click **Save profile**. Tick **Keyboard & mouse output**, then
   **Start forwarding**. For text macros, test in Notepad first.

Only one macro is active at a time. A macro triggers on a fresh button press,
not on every report while the key is held. Other macro presses while one is
running are intentionally ignored rather than queued. Stop forwarding or
switching active application profiles cancels playback and releases any
macro-held keyboard/mouse buttons. Ordinary mapped keys that remain held are
protected against being released by macros.

Macro text is inserted through Unicode Windows input events. A newline is sent
as Enter and a tab as Tab. Text injection goes to the currently focused
application and, as with all Windows synthetic input, some games or elevated
applications may ignore it. A macro's own key-down events are released at the
end, even if a sequence deliberately omits a matching KeyUp. This first
implementation does not support repeated macros while a key is held.


### Text macro reliability and pacing

Text is sent as paced Unicode key down/up events rather than flooding one
large SendInput batch. The default delay is 25 ms between characters;
configurable from 5 to 100 ms in **Edit macros...**. Older saved profiles
containing `TextDelayMs: 0` use the safe 25 ms default automatically.

While a text macro runs, ordinary mapped G-key actions are deferred and
replayed on successful macro completion. Stop, cancellation or profile
changes discard queued actions to avoid sending stale keystrokes into a
different program. This cannot suppress keystrokes generated separately
by Logitech Gaming Software.



## Recording a keyboard/mouse sequence

**Macro Editor → New → Record / replace steps...** opens a visible
time-limited recorder. The recorder provides a **three-second countdown**
to switch focus to the application you want to record. It captures native
keyboard down/up events, left/right/middle mouse button transitions, mouse
wheel movement, and elapsed delay between actions.

Use **Stop and use recording** to accept the captured sequence, or
**Discard** to throw it away. Only accepted recordings are transferred to
the step editor, where timing and actions can be modified. Then click
**Save macros** and **Save profile** to persist changes to JSON.

**Recording is explicitly started**, shows a visible floating window,
stops after at most 60 seconds or when nearly 200 actions are captured,
and uninstalls both low-level hooks immediately when stopped. It never
swallows or modifies the physical input being recorded and ignores other
software's synthetic input. G13Reborn forwarding must be stopped to edit
macros, so its own mappings cannot be recursively recorded.

**Scope / limitations:** Motion of the mouse cursor, cursor positions and
the target application window are **not** recorded; a replayed mouse click
occurs at the cursor's current position. Recording is system-wide while
active, so do not type passwords or other sensitive data during recording.
This first version represents common left/right modifier keys as generic
Shift/Ctrl/Alt, filters key auto-repeat, and does not capture extra mouse
buttons or wheel horizontal scrolling.

The recording isn't automatically linked to a G-key. After accepting
recording, assign the macro by its name in the G-key mapping grid.


### Inserting recordings and standardizing sequence timing

You can now start recording a **new Steps macro with zero existing steps**.
An empty Steps macro is an acceptable editing draft; it becomes valid for
saving once a recording (or manually added steps) supplies its first action.

In the macro step grid, select a step before clicking
**Record / insert steps...** to insert the recording immediately after it.
If nothing is selected, recording **appends** to the end. A new empty
sequence accepts the recording as its first steps. Existing actions are
preserved, subject to the existing 200-step macro limit. After loading
a macro in the editor, no row is selected by default, so recording
appends unless you intentionally select a row.

The sequence editor also provides two independent timing controls:
- **After KeyDown (ms)** and **Apply key-down**, default 25 ms. Sets
  \`DelayAfterMs\` on *KeyDown* steps only. For a matching KeyUp, this
  delay controls how long the key stays pressed.
- **After KeyUp (ms)** and **Apply key-up**, default 25 ms. Sets
  \`DelayAfterMs\` on *KeyUp* steps only, spacing key releases from the
  next command.

Applying one does not modify the other, and neither changes mouse,
wheel, or Delay-only actions. Both can be applied for approximately
25 ms of key-down time plus 25 ms between presses (roughly a 50 ms
key cycle; operating-system scheduling can affect actual timings).
For \`KeyPress\` steps, playback still uses its own short fixed tap
time; use explicit KeyDown and KeyUp steps if you need these two timing
controls.

Use **Save macros** and then **Save profile** to persist both the
recorded steps and standardized delays.


### Recorder Stop button handling

The recorder ignores mouse events whose screen position is over the
recorder window, even while another application technically still has
foreground focus. This prevents the click on **Stop and use recording** (or
**Discard**) from becoming the final left-mouse down/up action.

Time spent moving the mouse back to the recorder is not added to the end
of the sequence. When an actual key/mouse button is still held at Stop,
the recorder inserts a matching release with at most a 25 ms delay instead
of waiting for the user-interface click time.


## Testing a macro without G13 forwarding

In **Edit macros...**, choose a Text or Steps macro, make changes, and click
**Test macro...**. The test uses the current **unsaved** macro editor values;
it does **not** write JSON, change mappings or require assigning a G-key.
The main forwarding service must be stopped while the editor is open.

A small **Test macro** window provides a three-second countdown. Switch
to a disposable target document such as Notepad. The test waits until
some other application, not G13Reborn, has foreground focus before it
begins sending input. **The test generates real keyboard/mouse events**,
so do not test dangerous shortcuts or click macros in important applications.

Click **Cancel test** (or close the test window) at any time: pending
steps are cancelled, and every key/mouse button held by the test is
released. Playback also releases any held inputs on natural completion or
on an input injection error. A safety timeout ends tests after two
minutes. This is an independent test output channel; normal HID/vJoy
forwarding is not started and profile state is not modified.

Text tests use the existing reliable 25 ms default character pacing,
while sequence tests use their configured delays and step ordering.
Keyboard events in elevated programs and raw-input games may not
respond to Windows SendInput; Notepad is the initial recommended target.


## Manual sequence insertion and playback diagnostics

The Steps editor now has **Add step (after)** and **Insert before**:

- Select a numbered step row before clicking **Add step (after)** to
  insert the new action immediately after it; with no selection the new
  action goes at the end.
- Select a numbered row before clicking **Insert before** to insert
  the new action immediately before it; with no selection the new
  action is added at the very beginning, including in an empty macro.
- The newly inserted row is selected so repeated Add/Insert operations
  stay at the insertion point. Click **Clear selection** to return to
  the prepend/append defaults. Row headers display step numbers and
  a small status line shows the current selection.

The **Test macro...** window now includes a read-only log showing
the currently executing step, its action and parameter, and the
configured delay after it. For text macros the progress line shows
how many UTF-16 code units have been sent, without displaying the
macro's contents in the log. Logs show completion or cancellation.
The recorded sequence itself and the existing safe text playback are
unchanged.


## Multiple-row edits and clipboard shortcuts

In the Steps grid, use **Ctrl+click** or **Shift+click** to select
multiple rows (including disjoint selections). **Remove selected** and
the **Delete** key remove all selected steps, not just the current row.

The grid supports **Ctrl+C** (copy), **Ctrl+X** (cut), and **Ctrl+V**
(paste) for selected steps. Copied steps retain their action type,
parameters, and individual after-delays. Clipboard data uses a private
G13Reborn macro-steps format as well as readable text. This allows
copy/paste between different macros within the app without treating
arbitrary text as executable macro steps.

Paste inserts **after the selected step**, or after the **last selected
row** when several are selected. With no selection it appends. Cut
removes rows only after the clipboard has accepted the content. When
editing text inside an individual grid cell, standard text editing
shortcuts remain available instead.

Recorded sequences have a natural final after-delay of 0 ms. When
**Record / insert steps...** inserts a recording before existing later
steps, the last recorded step now receives the **After KeyUp** spinner's
default join delay (25 ms), rather than immediately playing the next
step. The join is added only if the last recorded step's delay is zero;
a nonzero recorded delay is preserved. Recordings appended at the end
keep their trailing zero delay.


## Macro management and unsaved changes

The Macro Editor now offers **Duplicate** alongside **New** and **Delete**.
Duplication makes a deep copy, including all timing and step actions,
with a unique name such as \`AdvMacro copy\` or \`AdvMacro copy 2\`.
The original macro is unchanged.

Renaming existing macros in the editor now automatically updates matching
G-key **Macro** assignments in the main profile mapping grid when you
accept the edits. Renames are tracked against their original identities
throughout the editor session, including after repeated edits and
duplication. Deleting a macro with assigned G-keys prompts before clearing
those now-invalid assignments. Changing an assigned macro's name no
longer causes a missing-macro validation failure when saving the profile.

**Save macros** accepts edits back to the profile window but does not
write the profile file. **Save profile** is the actual persistence boundary.
Macro changes are staged separately from the saved profile data until
then; choosing **No** at the unsaved-profile prompt safely discards those
staged changes rather than accidentally writing them to disk.

**Cancel** or closing the Macro Editor now warns before discarding
unsaved macro edits, including changes not yet committed from individual
fields or step cells. You can keep editing instead of losing changes.


## Main G-key mapping macro dropdown

In the main **Profiles & Input Mapping** grid, changing **Output action**
to **Macro** changes that row's **Key chord / vJoy # / Macro** cell
into a dropdown. The list includes macro names defined in the **current
profile**, sorted alphabetically. It does not display macros from other
profiles. Existing Macro assignments are displayed as their selected
name; switching from a keyboard mapping to Macro clears its incompatible
old key-chord value.

Create, rename, duplicate or delete macros through **Edit macros...**.
When you accept the editor, the dropdowns are updated immediately from
the staged macro definitions (even before **Save profile**). Renamed
assignments keep their new name; deleted assignments are cleared after
confirmation. If no macro exists, the dropdown has no macro names yet:
create one in **Edit macros...** first. Empty selections remain invalid
for saving a Macro assignment, rather than silently choosing a macro.
All non-Macro actions retain ordinary editable parameter text.


## Experimental G13 hardware LCD and lighting (explicit opt-in)

The main **Profiles & Input Mapping** window now has **LCD / backlight...**
next to the G13 device controls. Open it only while G13 forwarding is
stopped. The diagnostic window enumerates HID collections for device
\`046D:C21C\` separately:

- **RGB / M-key LEDs**: the selected feature-report collection (5-byte
  report or larger) accepts a manually chosen RGB colour and the four
  M1/M2/M3/MR light checkboxes. Press **Apply RGB** or **Apply M LEDs**
  to send an explicit one-shot HID feature report. RGB is report ID
  \`0x07\` with R/G/B bytes; macro LEDs use report ID \`0x05\`, with
  four bit flags.
- **LCD**: the selected output-report collection must advertise exactly
  992 bytes. **Send test pattern** displays a 160×43 monochrome test
  image; **Clear LCD** sends an empty frame. The bitmap starts at byte
  32, with six vertical 8-row bands, one byte per column.

This feature does **not** replace the system HID driver, change
the input-report reader, install new services, save device settings
or automatically overwrite the LCD/background lighting. It sends
nothing until a button is pressed. On Windows, a write-capable HID
interface may be held exclusively by Logitech Gaming Software or
another utility; this will be reported as an error. A working build
and correct byte-level tests do **not** establish that a particular
Windows driver will accept real hardware commands.

Protocol references:
- Linux \`hid-lg-g15\`: https://code.googlesource.com/linux/torvalds/linux/+/de03b17ec046d81c4713bc54306579b9024fc513/drivers/hid/hid-lg-g15.c
- PadForge's monochrome screen report documentation:
  https://padforge.org/docs/reference/keyboard-screens-internals/

Future work after physical confirmation: show selected profile,
time and macro state on the LCD, then allow per-profile backlight
colours with optional apply-on-profile-switch.


### M-key LED readback and coexistence with Logitech Gaming Software

The LCD test pattern, blank frame and RGB backlight have been verified on
real G13 hardware. The M-key indicator LEDs still need testing without
Logitech Gaming Software (LGS) running. When you press M1/M2/M3, LGS can
restore its own LCD picture and change the indicator state.

Quit LGS fully via its **system tray** menu (closing its main window
is not sufficient), then open **LCD / backlight...**. Select M1 only and
press **Apply M LEDs**: the window shows the requested mask and attempts
to read back the device's current 5-byte LED feature report (ID 0x05).
**Read LEDs** queries the same report without writing anything, updates
the four checkbox values and displays the mask in hexadecimal.

Readback success only proves what the device reports at that instant.
A mismatch after writing may indicate another program, such as LGS,
replaced the state, or that an HID collection was selected incorrectly.
If Windows refuses the read command, the dialog distinguishes
"write succeeded, readback unavailable" from an actual write failure.

The checkbox controls do **not** automatically write reports; press
**Apply M LEDs** to send changes. The first G13 LCD and RGB
implementations remain unchanged.


## Macro repeat modes and Delay actions

Macro Editor now includes **Repeat** next to Macro type:

- **Once** (default for existing macros): execute a single pass for each new G-key press.
- **WhileHeld**: repeat the macro until its assigned G-key is released.
- **Toggle**: one press starts repeating, release does not stop it; the next press of the *same physical G-key* stops it.

Only one macro can run at a time. A running loop stops if forwarding
stops, the active profile changes, or its required release/second press
is detected. Each pass releases macro-held keys/mouse buttons before
repeating and has a minimum 25ms repeat gap to avoid uncontrolled
zero-delay loops. A new macro start while another is already running is
ignored rather than queued. **Test macro...** runs one pass, even for
looped macros, so preview cannot start an unattended infinite loop.

**Delay** sequence steps have a blank, disabled **Key / mouse button**
cell; their duration is **Delay after (ms)**. Changing another step
into Delay clears its old parameter. Changing it back permits parameter
editing. Copy/paste, step reorder and recording insertion retain this rule.
These editor changes do not affect the standalone hardware macro
profile protocol; they are supported by software forwarding.


### Macro step parameter editor

In **Macro Editor**, the **Key / mouse button** column adapts to
the selected Action:

- **MouseDown / MouseUp / MouseClick / MouseDoubleClick:** a dropdown
  with **Left**, **Right**, and **Middle**. You cannot enter arbitrary
  mouse-button text. Switching between mouse actions preserves the
  selected button.
- **KeyDown / KeyUp / KeyPress:** the existing editable key-name field.
  Switching from mouse to keyboard clears the mouse-button value so a
  button such as **Left** cannot accidentally become the keyboard's
  left-arrow key.
- **Delay / WheelUp / WheelDown:** blank and read-only, since these actions
  do not require a key or mouse-button argument.

When changing a keyboard step to a mouse step, select the intended
mouse button from the dropdown. The field starts blank deliberately;
saving an incomplete mouse step is rejected. Existing mouse actions
show their saved button, including from recorded and pasted sequences.


## Extended mouse buttons and live hardware display

**XButton1** and **XButton2** (the mouse back/forward thumb buttons)
are now available in the macro editor's mouse button dropdown, recorder
and playback engine. The Windows low-level mouse hook distinguishes the
two buttons from `MSLLHOOKSTRUCT.mouseData`; playback generates
`MOUSEEVENTF_XDOWN`/`MOUSEEVENTF_XUP` with the correct
`MOUSEINPUT.mouseData`. A recording stopped with an X button held
produces the corresponding MouseUp. The main G-key mapping's
**Output action** selector also now offers `MouseXButton1` and
`MouseXButton2`. These use normal Windows SendInput forwarding, subject
to the same game/input restrictions as other mouse buttons.

**Use profile RGB** (default off) saves a colour with each profile.
Click **RGB colour...** to select its colour, then **Save profile**.
If enabled, G13Reborn applies that profile's colour once when forwarding
starts and when automatic executable switching activates that profile.
A failed colour command is reported without stopping normal forwarding.
Colour changes are sent to hardware only when this setting is enabled
and forwarding is started/switched.

**Show LCD status** (default off) is a global setting saved in the
profiles file. When enabled, while forwarding is active, G13Reborn
updates the 160x43 LCD approximately once per second to display
its current local clock, active profile name, and executing macro name.
The text is truncated to fit the display. If the LCD write fails,
status output is suspended until the next forwarding start, while
keyboard, mouse and vJoy forwarding continue unaffected.

Both options use the previously tested G13 HID output reports and are
opt-in to avoid interfering with Logitech Gaming Software or an LCD
applet. Settings are host-side profile preferences; they are not writes
to the G13's persistent onboard memory.


## M1/M2/M3 mapping layers

Each G13Reborn profile now has an **Enable M1/M2/M3 layers** checkbox
(default off for all previously saved profiles). When enabled, use
**Edit mapping layer: M1 / M2 / M3** above the mapping grid to assign
different G-key keyboard, mouse, vJoy and macro outputs for each layer.
The M1 mapping is the existing profile mapping. The first time layers
are enabled, M2 and M3 start as copies of M1 to preserve familiar
assignments. Subsequent changes to M2/M3 are independent and persist
with **Save profile**. Clone profile deep-copies all three layers.

During forwarding, physical M1/M2/M3 button presses select the
corresponding mapping layer; releases do not switch layers. In this
mode, M1/M2/M3 are reserved and cannot themselves be bound to a
key/mouse/vJoy output. On switching, the previous mapping releases all
held keyboard/mouse/vJoy buttons and cancels any active/looping macro.
Any other G-key already held during switching must be physically
released before it can trigger its new-layer mapping. The G13's
M1/M2/M3 indicator LEDs track the selected layer, using the confirmed
0x05 feature report and preserving MR state when readback is available.

Switching foreground-application profiles resets the layer to M1
and prevents held M keys from activating layers until released.
Profiles with this feature off retain their existing M-key behaviour
and mapping data. The LCD active-profile line displays M1/M2/M3
while the feature is enabled. This is host-side layer selection and
does not write layer mappings to the G13's onboard memory.


## Onboard-profile investigation — read-only first

The original G13 was advertised by Logitech as having space for up to
five onboard profiles, but **we do not yet know a verified USB read
protocol for those stored configurations**. The familiar G13 feature
reports `0x05` and `0x07` expose live M-key LED and RGB states, not
the contents of those profiles. Logitech's generic HID++ protocols for
modern mice must **not** be assumed to work on the old G13.

In **LCD / backlight...** there are now two separate, explicit actions:

- **Save read-only HID snapshot...** produces a JSON file containing
  the G13's HID collection paths, VID/PID/version, input/output/feature
  report lengths, usage and usage-page values, and the results of
  **GET-only** requests for feature IDs `0x05` and `0x07`.
  Unsupported reads are recorded as errors. **No HID feature SET,
  output report or unknown report-ID probe is sent.** This snapshot
  is **not** an onboard profile dump, and cannot reveal key assignments.
- **Backup local profiles (ZIP)...** archives the host's
  `%LOCALAPPDATA%\G13Reborn\profiles.json` (and `.bak`)
  and locally stored LGS profiles in
  `%LOCALAPPDATA%\Logitech\Logitech Gaming Software\Profiles`.
  The ZIP includes a scope manifest that explicitly says it is a
  **PC file backup**, not onboard storage. Files are copied without
  altering the originals. Unavailable locations are simply omitted,
  and file-size/count limits prevent accidentally archiving enormous
  directories. Only locations you choose through the Save dialog are
  written.

These operations are meant to establish a safe baseline before any
attempt to reverse-engineer persistent onboard profiles. If you
share a snapshot or local backup, review it first: HID paths may
identify a computer and profile files can contain personal game
paths and macro text. **No on-device memory writes are implemented.**

Primary sources: Logitech's 2008 G13 announcement documents the
onboard-profile claim; Linux `hid-lg-g15` documents G13's known
runtime LED report IDs but not persistent profile access.


## Input source diagnostic: LGS virtual HID versus G13Reborn SendInput

Open **Input source...** in the main G13Reborn window. This is a
separate, **read-only** Raw Input monitor and does not require the
G13Reborn input-forwarding service to be started. It can also run
while forwarding is active.

Click **Start capture** to register for the Windows generic keyboard
HID usage (0x01/0x06). It listens in the background using
RIDEV_INPUTSINK without disabling or suppressing Windows' ordinary
input. The display records **only the K virtual key** (press and
release), timestamp, descriptive device category, and full Raw Input
device path. All other keys are discarded. It neither saves events
to disk nor injects or changes any keyboard/mouse input.
**Stop capture** and closing the window unregister the listener.

To compare input paths, use the same K key in three distinct runs:

1. Press K on a physical keyboard. Expect a keyboard HID path.
2. With LGS configured to output K, press the assigned G13 key.
   If the Logitech virtual keyboard generates the report, the
   Raw Input device path may show VID_046D&PID_C232.
3. With LGS stopped and G13Reborn mapping a G13 key to K, press
   that key. Ordinary SendInput inserts a synthesized event into
   the Windows input stream, not a HID report, so it is not expected
   to appear as a hardware-origin Raw Input event.

The Logitech virtual keyboard PID C232 is shared by LGS and G HUB;
**the VID/PID alone cannot identify which virtual bus generated the
event**. Full raw device paths allow correlation with Windows
Device Manager and the PnP instances. You can click **Copy results**
to copy the displayed table to the clipboard; no automatic export
is performed. Review device paths before sharing them because they
may include machine-specific identifiers.

A *missing* Raw Input K event is informative but not definitive:
the intended application could receive a synthetic keystroke through
a different Windows input path. This monitor does not attribute
GetMessage/WM_KEYDOWN/SendInput origin or determine anti-cheat
compatibility. It is a narrow source-identification diagnostic and
does not install any drivers.


## Experimental virtual HID keyboard backend (source-stage only)

Our Windows Raw Input testing confirmed a difference between LGS and
G13Reborn: an LGS G-key mapped to K produces input from Logitech's
virtual HID keyboard (PID C232); G13Reborn's current SendInput
backend produces K events without a Raw Input device handle.

An independent, experimental Windows KMDF/VHF keyboard source project
is now in [drivers/G13RebornVhid](drivers/G13RebornVhid/README.md).
A separate C# project, `src/G13Reborn.VhfProbe`, encodes the binary
keyboard reports and exposes two explicit actions: `--probe` opens
the control device without injecting input, and `--test-k` requests
one K press and release. The latter is intended ONLY for later
testing in an isolated Windows virtual machine.

**The native WDK compilation now passes in GitHub Actions.** The
separate `Experimental VHF driver build (no installation)` workflow
restores the official Microsoft WDK/SDK 28000.2526 packages and
successfully produces an experimental `G13RebornVhid.sys` kernel
driver binary. The build does not sign it, validate or package the
draft INF, install it, or execute it in a Windows kernel.

The existing G13Reborn WinForms application and default SendInput
behaviour remain unchanged. The normal Windows CI separately builds
and tests the .NET VHF probe and wire-format protocol.

On the main computer, the following is safe and will only build C#
or show an expected device-not-found error:

```powershell
dotnet build G13Reborn.slnx -c Release
dotnet run --project src/G13Reborn.VhfProbe -- --probe
```

Do not enable Windows driver test-signing or alter Secure Boot on the
primary gaming PC to run this prototype. See the native project
notes for the build, security and verification requirements.

### vJoy diagnostics

While forwarding is stopped, select **vJoy diagnostics...** in the sidebar. The same report is offered if vJoy fails to open during Start. The report reads the loaded DLL, vJoy API versions and compatibility, device 1 ownership, axes and button count, Windows kernel service, driver file version, and matching PnP devices. Copy the report for troubleshooting or refresh it after changing Windows settings. No virtual controller is acquired or reset by diagnostics, and no elevated process or repair command is launched. Windows queries use the installed Windows PowerShell with a 20-second timeout; unavailable API values or query failures are shown rather than assumed to indicate a disabled device. If the actual vJoy device reports CM_PROB_DISABLED, the report includes manual Administrator PowerShell scan/enable guidance. Restart G13Reborn normally after repair. Do not substitute an example instance ID for the actual vJoy device ID.

### Game Controllers and assignment reference

Select **Game Controllers...** in the sidebar to launch Windows `joy.cpl` even while G13 forwarding is running. This does not acquire vJoy or elevate G13Reborn. Select vJoy Device > Properties > Test in the Windows dialog.

**Assignment reference...** opens a separate modeless window for a second monitor or optional Always on top display. It remembers window placement, offers G13/K8850 device selection, layer selection, and an Assigned only filter. G13 follows the actual active profile and M-layer while forwarding, or the current editor when stopped. K8850 shows the local editor's profile and selected layer (open the K8850 workspace once first), with all 16 keys and nine knob actions and saved labels. K8850 physical active layer and device contents are not inferred. The reference is read-only and refreshes twice a second without committing edits or writing to hardware. It is an ordinary desktop window, not a game-rendered overlay; exclusive fullscreen games may cover it.


### Offline workspace backup and restore

Save your profile edits, stop G13 forwarding and close every G13Reborn configuration window. From the repository run:

```powershell
dotnet run --project src/G13Reborn.Config -- --profile-maintenance
```

This opens a separate maintenance window instead of loading devices or editors. **Create backup ZIP...** archives saved G13/K8850 profiles, output preferences, local lighting presets and the three known window placement files when present. The two profile .bak files are included for manual recovery only. The archive is a new file, never an overwrite. It may contain private macro text and local Minecraft paths; it does not contain Minecraft files, LGS profiles, driver settings or a device memory image. The older G13/LGS local-profile backup remains separate.

**Inspect and restore ZIP...** validates the archive and lists the primary files before an explicit confirmation (default No). Only present, recognized primary files are replaced; files absent from the archive, unknown files and existing .bak files are left alone. K8850 upload history is cleared because it is not proof of current hardware contents; read from the device before comparing or uploading. Existing target files and their existing profile .bak files are copied to a timestamped sibling recovery folder before any replacement; its manifest identifies previously absent files and retained historical backups. If a replacement fails, completed replacements are rolled back where possible and the recovery location is reported. This is not a single filesystem transaction across all files: after interruption or power loss, inspect the recovery folder before starting the main application. To undo a restore manually, close G13Reborn, copy the preserved originals back, and remove only files listed as previously absent if appropriate.

Both normal and maintenance launches use a shared per-session mutex. Close older builds, other Windows sessions and any external tools that edit these files before maintenance. No hardware upload, forwarding, driver changes or Minecraft file writes occur. Close the maintenance window and launch normally after restoring. Window placements may be ignored if the monitor layout changed. Save important backups outside the settings directory.


### Cross-device assignment conflicts

Select **Assignment conflicts...** in the workspace sidebar. Choose a G13 M-layer and K8850 layer independently, or follow the current active/editor selection. If the K8850 editor has not been opened, its saved active profile is loaded without scanning hardware (layer 1 by default). The report shows the actual profile/layer names, compares configured outputs regardless of forwarding enablement, and lists potential overlapping assignment pairs. Refresh explicitly after changing assignments. G13Reborn-owned dialog focus retains the current active profile; the initial snapshot is captured before showing the window.

Common single keyboard keys, modifier chords, mouse buttons and wheel directions are compared conservatively. Different modifiers and physical modifier-side ambiguity are shown separately; the observed K8850 Language 5/F24 Minecraft alias is not claimed to be Windows equivalence. Raw single-key hex assignments are decoded locally. The comparison is advisory: sharing a key may be intentional; G13 game delivery, K8850 physical active layer, hardware contents, timing and game context are not verified. The coverage pane lists uncomparable assignments such as macros, sequences, vJoy, unsupported keys and invalid drafts. It does not expand macros, detect standalone modifier conflicts, check same-device duplicates, scan all layers automatically or read live Minecraft bindings. No input injection, upload, profile write or automatic edit occurs.


### Minecraft companion prerequisites

In the K8850 editor, link the Minecraft instance options.txt, then choose **Minecraft > Advanced > Instance versions...** and copy the report. It lists recognized literal version fields from CurseForge instance metadata, pack manifest, Prism/MultiMC component metadata and the selected/detected vanilla client JAR's version.json if available. Sources may disagree; the report does not select a loader version, infer one from the pack name, or prove the running game's version. No full paths are included in the report and no game files are changed. Confirm the actual running Minecraft and NeoForge versions before building a version-specific optional client mod. This is metadata inspection only; see the separate companion project below for the experimental live read-only implementation. No live binding edits or vJoy dispatch are implemented.


### Experimental Minecraft companion desktop client

Select **Minecraft companion...** in the shared sidebar. This is the read-only desktop side of the local protocol; the Minecraft mod is built separately. Enter the compatible companion's explicitly displayed loopback port and 64-character pairing token, then choose **Read live actions**. Nothing connects on opening; no background polling, proxy, redirect, automatic reconnection or saved token. Successful responses show reported runtime versions and a searchable snapshot of action IDs, descriptions, input, modifier, category, context and bound state. An unsuccessful request clears previous results rather than presenting them as current. The app does not edit game bindings, dispatch joystick actions or modify Minecraft files. The separately built version-pinned mod described below implements the corresponding server; in-game compatibility still requires testing. See [protocol v1](docs/minecraft-companion-protocol.md) for the required game-thread snapshot and pairing contract.


### Notification-area operation

Select **Hide to tray...** in the shared sidebar to explicitly hide the workspace without ending the application. If G13 forwarding is active, the app asks for confirmation (default No) because the device will continue forwarding with the usual foreground profile switching and release handling. This does not start forwarding, save new settings or upload any K8850 assignments. Hiding is blocked during forwarding transitions or a K8850 hardware operation. Ordinary window minimize and Close retain their normal behaviour; closing does not silently hide the app.

Double-click the G13Reborn notification-area icon (it may appear in the Windows hidden-icons overflow) or choose **Open G13Reborn** to restore the workspace. The menu reports stopped/starting/forwarding/stopping and, when running, the active G13 profile/layer. **Stop / release G13** uses the existing stop path without opening the editor. **Exit G13Reborn** restores the window before closing so existing unsaved-change and operation guards remain visible. There is no Start forwarding command in the tray, no automatic hiding on startup, and no launch-at-login registration. Tray GUI behavior requires manual Windows testing.


### Version-pinned experimental Minecraft client mod

Source is in [minecraft-companion](minecraft-companion/README.md), targeting the supplied ATM10 8.6 manifest (Minecraft 1.21.1 / NeoForge 21.1.266). Build/test via the separate Minecraft companion workflow; no Minecraft dependencies in the Windows solution. Explicit local pairing from the mod configuration screen, read-only game-thread snapshot, no keybinding mutation or joystick dispatch. No mod installed automatically. Test only in a duplicate instance first; consult workflow result before using its JAR.


### Experimental single-key editing (companion 0.2.0)

User verified 0.1.0 launches in ATM10 and reflects changed bindings immediately. The 0.2.0 experiment adds a separate explicitly authorized single-action edit. Stay disconnected at Minecraft's companion config screen, start pairing, then Enable keybinding edits. In the desktop dialog read live actions, select an eligible unmodified mapping, choose Change selected binding..., preview and confirm. Enter an ordinary supported Minecraft key ID (e.g. key.keyboard.f13) or empty for unbound. Both old and new keys must be unique across registered mappings (unbound exempt); server rechecks expected current input and authorization on the game thread. Save is requested through Minecraft Options.save; reread verifies in-memory value, not disk durability. Reverse by selecting original ID. No modifier edits, scancodes, mouse changes, batch edits, joystick dispatch or gameplay edits. Disable edits or leave screen to revoke permission. After timeout, refresh before retrying. Test persistence by restarting game and reverse the test change. No raw file edits.


### Companion 0.3.0 — explicit edit feedback

The user verified F19 → F18 → F19 in Minecraft. The desktop now shows edit permission from the last authenticated snapshot, checks it and the selected assignment again before presenting the editor, and displays an explicit result dialog plus a persistent last-edit line. Disabled permission distinguishes disconnected config screen closed, edit toggle off, or connected world/server. Rejected changes are distinguished from ambiguous network/acknowledgment failures; success requires a new live snapshot matching the requested value. Shared-input rejections list the other actions. Older mods can still be read but must be upgraded to 0.3.0 for desktop edit preflight. No automatic polling or retries; permission can change between checks, so the game thread rechecks it at POST. The original uniqueness restriction and disconnected-only authorization remain. Restart to verify disk persistence.


### Companion grid and key capture

The desktop keeps the selected stable action ID, column sort direction, filters and top visible row across reads and edit preflight/result refreshes. If a changed row moves or is excluded by a filter, the selection is restored when visible; the viewport prioritizes showing the selected action. Filter by any column or all columns, category and bound/unbound; Clear filters restores the full list. Click a column heading to sort and again to reverse. In Change selected binding..., press a programmed keyboard key while the dedicated capture field is focused, or select/type any supported ordinary key (B, .B, F19, full key.keyboard ID, (unbound)). Capture is local to the modal field, accepts one supported unmodified Windows virtual key, does not apply automatically and does not start G13 forwarding. Modifier chords, keypad, scancodes, mouse, joystick and unsupported keys remain outside this editor. The G13 must already be forwarding keyboard output and its active profile must emit the intended key. The 0.3.0 mod is sufficient for these desktop UI changes.


### Companion 0.4.0 — intentional shared assignments

Minecraft allows shared keys, so 0.4.0 adds an explicit review rather than automatically refusing all shared old/new keys. The scrollable review lists other actions, IDs, modifier and context, distinguishing old versus requested key. Cancel is default; Apply anyway changes only the selected action. A deterministic SHA-256 digest of the reviewed shared mappings is sent with the expected original input and checked on the game thread; if any relevant shared assignment changes, reject and refresh. Empty conflict sets also guarded. Existing 0.3.0 mods still support desktop filtering/capture but retain unique-key requirement. No modifier/scancode/joystick support or changes to edit permission. Keep only one companion JAR. Capture ordinary navigation keys only when Windows extended-key flag distinguishes them from keypad aliases.


### K8850 legacy layer recovery

Older local profiles can contain layers 4–16 from experimental support. The verified hardware still has only three physical layers. Upload selected/changes/entire profile now filters legacy bindings before change comparison or packet encoding, lists excluded assignments in upload review, and only writes layers 1–3. The upload changes count reflects supported assignments only. Legacy data is never silently deleted. Profile > Review legacy layers... shows stored assignments, labels and layer names; Create three-layer profile copy... creates a separate saved profile with supported assignments and labels, leaving the original unchanged. Reading/importing the hardware is no longer necessary merely to bypass legacy entries. Invalid binding text on supported layers still blocks the upload before any writes. Existing per-write history and readback verification are retained.


### Companion 0.5.0 — read-only joystick diagnostics

Open Minecraft's Mods > G13Reborn Minecraft Companion > Config > Joystick diagnostics... at the main menu. The screen polls raw GLFW joystick slots on the client thread while open, reports names/GUIDs, raw button/axis/hat counts and mapped-gamepad status, current held buttons and sampled press/release history. Select devices with Previous/Next; Reset seen clears local observations; Copy report copies the full diagnostic text. No pairing or edit permission required, no key or joystick dispatch, no hooks or callback replacement, no persistent device identity. GLFW raw positions are shown one-based for readability, may include hat-derived buttons, and must be correlated with actual vJoy mappings experimentally. A missing device does not prove Windows cannot see it. Hold each test button briefly; short pulses can be missed. Leaving the screen clears history and stops polling. Test with G13 forwarding enabled and a suitable active profile; do not assume all 32 vJoy buttons are visible. Existing desktop app unchanged.


### Companion 0.6.0 — one-shot inventory trial

User confirmed raw buttons 1 and 32 also register. In Minecraft companion joystick diagnostics, select vJoy Device and Arm inventory trial..., choose a raw button number, explicitly arm, return to main menu, enter a disposable private singleplayer world, release the chosen button in focused gameplay, then press and hold briefly. The companion requests opening the vanilla inventory directly, once, without altering the E binding or injecting a keyboard event. This is a narrow action adapter, not general KeyMapping dispatch; normal key binding remains intact. Close the inventory with E. No multiplayer/LAN, no spectator/riding/dead/other-container contexts, no dispatch while a screen is open or unfocused/paused. Device must remain unique by name/GUID and same slot/count; observed disconnect/ambiguity/world change cancels. Menu/focus suspension requires a fresh neutral sample. Arm state is memory-only, one-shot, cancels at shutdown; use Cancel trial from diagnostics before entering a world if desired. A short press may be missed. Do not test in valued worlds. Copy report includes trial result; no changes to desktop protocol. Next validate actual dispatch and then design a general safe action adapter.


### Companion 0.7.0 — repeatable inventory trial and raw button capture

User verified the 0.6.0 button 32 inventory opening and subsequent E keyboard opening. Open Configure inventory trial... in joystick diagnostics, select/capture the raw button (release all buttons first), select repeatable toggle mode, explicitly arm, then enter a disposable private singleplayer world. Each neutral-then-press opens inventory or closes the exact vanilla InventoryScreen; existing E remains usable. One-shot remains default. No action in other menus, unfocused/paused gameplay, non-private worlds or ineligible player states; release required after screen transitions or suspension. Cancel on device/world change or refused screen transition. Status records successful opens/closes. Memory only; no config persistence, generic KeyMapping dispatch, multiplayer or desktop protocol changes. Capture requires one raw button, not keyboard output, and never arms automatically. Leaving the world cancels the trial.


### Companion 0.8.0 — registered camera action trial

User verified repeated inventory open/close with raw button 32. Configure action trial... now includes camera perspective mode. It targets only Options.keyTogglePerspective's click counter via a narrow NeoForge access transformer, rather than simulating F5 or using static KeyMapping.click. On an eligible neutral-then-press, ClientTickEvent.Pre queues one click only if no existing click is pending; Post verifies a camera change and empty queue, cancels on an unverified result (removes at most one leftover count if camera unchanged). This is a sampled private-world experiment; simultaneous keyboard/mod changes can make verification ambiguous. No keyboard binding changes, general mapping selection, held inputs or multiplayer. Existing inventory modes retained. References: https://docs.neoforged.net/docs/1.21.1/advanced/accesstransformers/ and https://mappings.dev/1.21.1/net/minecraft/client/KeyMapping.html.


### Companion 0.9.0 — selectable registered click trial

User verified 0.8.0 camera perspective mode. Configure action trial... now offers Registered action click. Capture/select a raw joystick button, choose a registered action from a searchable paged list (description/category/ID/current input), review the selected ID and explicitly arm. Only unique, unmodified mappings with known IN_GAME or UNIVERSAL context are eligible; recheck the same live mapping object and active context at dispatch. Queue a single click on that mapping at Pre, check its counter at LOWEST Post so ordinary mod Post handlers have an opportunity to consume it. A cleared queue is evidence of input handling, not proof that a mod performed its action. Unconsumed clicks cause cancellation and removal of at most one outstanding count; concurrent keyboard/mod counter changes can make attribution ambiguous. No held state, global key dispatch, keyboard rebinding, GUI context, persistence or multiplayer. Pick harmless click-based actions (e.g. map or HUD toggle) in a disposable private singleplayer world; verify actual effect yourself. Existing inventory and perspective modes retained. See NeoForge 1.21.1 key mapping documentation for consumeClick handling.


### Companion 0.10.0 — opt-in registered screen toggle

User verified JourneyMap fullscreen map opens via raw button 32 and J remains functional, but joystick could not close it while open because registered clicks intentionally suspend in GUI contexts. Registered screen toggle mode is separate from Registered action click. Select a harmless screen-opening action; after a cleared targeted click, remember only the exact eligible non-container/non-chat screen observed at the end of that same tick. A subsequent release-then-press on that exact screen calls its normal onClose, never injects a keyboard event, never forces setScreen(null), and verifies return to gameplay. No general GUI dispatch; other screens and replacements are not adopted. If keyboard opens the screen instead, the trial does not own it; use the keyboard to close. Simultaneous input makes causal attribution uncertain, and asynchronously opened screens or special close handlers may not work. Private-world/focus/player/device checks retained; closing the owned screen may occur while paused. Trial status records observed/closed counts and class. No desktop changes or persistence. JourneyMap docs: https://teamjm.github.io/journeymap-docs/latest/client/full-screen-map/.


### Companion 0.11.0 — multiple registered click assignments

User verified JourneyMap opens with button 32 but 0.10.0 screen close still fails; user accepts GUI limitation and prioritizes ordinary actions. Reconnecting G13 and restarting G13Reborn restored input; Windows Game Controllers properties had to be reopened to observe it. Root cause of stale input not established. In diagnostics choose vJoy Device > Multiple assignments..., select/capture raw button 1–32, Choose action..., repeat for distinct eligible actions, then explicitly Arm local trial. One action per button and one button per action in this experiment. Separate neutral gates allow simultaneous sampled presses, no held/repeat or GUI dispatch. All bindings validated before arm. Each unconsumed click disables only its mapping and removes at most one residual count; counts in Copy report indicate queue cleared, not verified effects. Keyboard assignment untouched. Same private-world/device/focus/context guards as earlier trials, cancel on disconnect/world change, no auto-rearm. Last successfully armed plan is retained in memory for same device identity until Minecraft exit. No disk persistence or desktop assignment editor yet; older single-action trials remain available. JourneyMap may still require J to close; no further screen-specific workaround in this version.


### Companion 0.12.0 — held jump/sneak and inventory toggle in multi-assignment mode

0.11.0 user test: button 1 inventory opened but did not close, button 5 jump and 32 sneak did not work. This is consistent with click-only dispatch; actual raw button detection for the latter two was not established from that test. Multi-assignment mode now automatically classifies the actual Options.keyJump and keyShift objects as hold, keyInventory as inventory, and all other eligible actions as click. A client-only KeyMapping.isDown return mixin adds joystick true only when the native result was false; no setDown, keyboard mutation or global key routing. Overlay is client-thread, private-world, screen-free, focused, eligible-player and tick scoped; cleared before Pre, after Post, and on cancellation, neutral required after suspension. Sneak joystick is momentary even when keyboard toggle sneak is configured. Jump can repeat naturally while held. Exact vanilla InventoryScreen can close via its onClose on a fresh inventory-button press, even if opened by E; no other GUI dispatch. Per-binding report includes observed raw presses, held ticks, closes, click counters and disable reason. No arbitrary mod hold classification, persistence, multiplayer or desktop integration. New mixin runtime compatibility requires actual test with ATM10; CI does not launch the client.


### Companion 0.13.0 — movement and toggle-capable held input

0.12.0 actual user test: raw 1 Inventory, 32 Drop item, 5 Jump work; 6 Sneak and 7 Forward fail. Forward was not classified as HOLD in 0.12.0. NeoForge 1.21.1 ToggleKeyMapping overrides isDown(), so the base KeyMapping return mixin does not necessarily cover Sneak/Sprint. Added separate client-only ToggleKeyMapping.isDown return injection using the same tick-scoped additive overlay; never call setDown, change keyboard toggle state, or inject keys. All seven standard movement objects (keyUp/keyDown/keyLeft/keyRight/keyJump/keyShift/keySprint) automatically classified HOLD; joystick momentary even for native toggle options. Per-binding report now includes concrete mapping class. Existing click and inventory handling retained. No generic mod hold mode, combat hold, persistence or multiplayer. Test sneak/forward and other movement in private disposable singleplayer; actual mixin application and keyboard coexistence require runtime confirmation. References: https://lexxie.dev/neoforge/1.21.1/net/minecraft/client/ToggleKeyMapping.html and https://mappings.dev/1.21.1/net/minecraft/client/Options.html.


### Companion 0.14.0 — persistent multiple assignments, never auto-arm

User requests saving bindings before testing 0.13.0 to avoid repeated entry. Multiple assignments... automatically loads the selected device model's saved plan from the Minecraft instance's config/g13reborn-joystick-bindings/<SHA-256>.txt. Fingerprint is UTF-8 SHA-256 of the exact device header line (name, GUID, raw button/axis/hat counts; excludes transient GLFW slot). Versioned UTF-8 tab-delimited format, bounded 64 KiB, strict IDs/unique buttons/targets, optional BOM and CRLF accepted. Save bindings commits draft without arming; Save + arm validates live mappings then saves and explicitly arms. Empty plan can be saved to clear assignments. Cancel discards unsaved changes. Missing file starts empty; malformed/foreign file retained and load/save error displayed; no automatic overwrite or fallback. Atomic sibling temp replacement; errors prevent arming. Nothing records arm state, device slot, held state or runtime counters. No auto-start on load; explicit arming each local test session remains. Earlier unsaved versions have no disk plan to migrate. 0.13.0 movement changes included. No desktop or multiplayer changes.


### Companion 0.15.0 — selectable input modes

0.14.0 user verifies inventory opens/closes, sneak holds/releases, jump and simultaneous forward+jump work, JourneyMap fullscreen and waypoint open but do not close by joystick (accepted limitation). Multiple assignments now lets the selected row cycle Mode: Auto / Click / Hold. Auto preserves vanilla movement held and inventory toggle classification; all other eligible actions default click. Explicit Click queues one count; explicit Hold adds momentary isDown during eligible ticks, with no queued click or native state changes. Some mods require both or custom raw event handling and may not respond. Choose a different action resets mode to Auto; selecting same preserves it. Existing v1 saved plans load Auto without re-entering, stay v1 when all Auto; explicit overrides save v2 (same fingerprint/path; v1-only older releases cannot read v2, back up before downgrade). Strict validation/atomic save retained, no auto-arm, private singleplayer only, no generic GUI or desktop changes. CI checks v1 and v2, mode rejection and roundtrip; runtime test required.


### Desktop joystick assignment editor (companion 0.15.0)

User confirmed binding and Auto/Click/Hold persistence. In G13Reborn open Minecraft companion, pair manually and Read live actions, then Joystick assignments... (enabled for 0.14.0+ snapshot). Open the existing per-device .txt from the same instance's config/g13reborn-joystick-bindings folder; all buttons, saved modes, translated action descriptions and IDs shown. Choose from eligible registered actions in the last snapshot, search, remove, or change mode. Close Minecraft (and other java/javaw processes) before Save bindings; explicit default-No confirmation, strict v1/v2 parser, fingerprint/path validation, original bytes stale checks, atomic File.Replace with unique .bak, reread verification. No options.txt edits, new binding files, automatic activation, live writes or server changes. Snapshot is not proof of same instance: user selects and confirms matching instance, missing/unsupported mappings visible and retained until explicitly changed. Conservative process-name guard may block unrelated Java apps and is not a cross-process lock. Start Minecraft and arm normally. Companion JAR remains 0.15.0; no rebuild needed.


#### Desktop assignment save diagnostics and window placement

After user reported new button 11 not surviving desktop save/reload, action picker captures the selected action in its explicit Select action callback before closing (double-click also supported); no late row lookup. Dirty state derived from disk baseline vs draft, per-change preview and success dialog include exact IDs, target path, backup, reread verification, Reload same file avoids selecting another instance. File.Replace additionally rereads exact bytes. Actual original failure not reproduced; use preview and reload to isolate. Minecraft companion, joystick editor, action picker and shared-binding review remember position/size using existing WindowPlacement helper; credentials not saved. Companion JAR unchanged.


### Companion 0.16.0 — live desktop joystick saves and readable filenames

User confirmed prior desktop save was blocked by global Java process guard, not disk loss; restart costs ~3 min main menu plus ~3 min world. New live editor uses paired companion snapshot devices and canonical binding revisions; no manual file picking, no Java process check or Minecraft shutdown. At disconnected companion config screen, enable keybinding edits, cancel any armed trial; Read live actions > Joystick assignments... > select device > edit > Save bindings. Server resolves unique currently connected device fingerprint, checks session/permission/disarmed state and expected plan revision on game thread, validates changed action IDs, writes own store and rereads; desktop verifies fresh snapshot. No auto-arm, no remote file paths accepted, no multiplayer/live world changes yet; exiting world still needed between trials but Minecraft/pairing can remain running. Readable names e.g. vjoy-device-6f2e1da207dc.txt (name + 12 fingerprint chars), full identity validated; existing hash-only plans load and migrate on explicit save, named timestamped unique .bak retains original before legacy removal. Old versions cannot discover renamed files; backup before downgrade. Both desktop and companion upgrade required.


#### Desktop pairing reuse

The Minecraft companion window retains the entered port, masked token and last successful action snapshot in the running G13Reborn workspace when closed. Reopening with a complete token refreshes once using the same pairing, and closing the joystick editor refreshes the parent snapshot. Changing credentials clears the snapshot. Failed refresh clears stale actions and prompts for fresh credentials if Minecraft/pairing restarted; no background polling, discovery or persisted credentials. Exiting G13Reborn clears the in-memory session. Companion JAR unchanged.


### Companion 0.17.0 — live replacement of active joystick bindings

User confirmed pairing retention. New separate Enable live joystick edits button on Minecraft companion config screen grants permission for the current local pairing session, remains enabled when leaving screen; revoke by disabling or stopping pairing, revoked on observed LAN/network world, no persistence. Keyboard rebind gate unchanged. Live save available in disconnected menus or suspended private singleplayer (unfocused, screen open, or paused) with grant. Arm multi-assignment plan manually before entering world as before. Desktop discovers devices while in private world, save validates same device/current plan revision, prepares all registered mappings before write, atomically saves then replaces already-armed plan on game thread, clears overlay/gates, requires fresh neutral press, retains world identity, resets diagnostic counters. Rejects pending clicks, other active device or legacy single trial. Empty plan disarms; no remote arming an inactive plan. Save error disarms active plan rather than silently retaining uncertain runtime state. Snapshot activeRevision distinguishes saved vs loaded plan (not proof actions consumed). No multiplayer; no GUI closing changes. Both builds required. Test live save while alt-tabbed, return to same world without reload, changed actions and release behavior; check keyboard unaffected. Pairing and permission must be set once on Minecraft start.


### Companion 0.18.0 — multiplayer multi-assignment input and desktop activation

Multi-assignment plans now work in connected singleplayer, LAN and multiplayer clients, subject to server rules. No server installation or direct packet generation; existing focus, context, neutral, GUI and mapping checks retained. Arm is explicit; disconnect, dimension/world identity change, connection change or device loss stops the plan. Legacy single-action trials remain private-only. Live joystick edit permission remains session-bound, available for connected worlds with suspended gameplay (unfocused/screen/paused); keyboard edits unchanged. Desktop Arm saved bindings / Disarm controls use authenticated joystick-activation route, expected saved revision, client-thread validation, explicit confirmation, reread of active state. No unsaved draft activation, no automatic rearm. Status indicates last read, not continuous polling. Both builds needed; actual server acceptance pending.


### Direct physical G13 Minecraft assignment (desktop, companion 0.18.0)

User confirms in-world editing, multiplayer and desktop arm/disarm work. Stop G13 forwarding, enable virtual joystick output, pair Minecraft, select the desired G13 profile/layer and physical control row, then Assign Minecraft action... . Search registered actions, choose Auto/Click/Hold, review the physical route and confirm. Reuses same action+mode (warns if shared), otherwise prefers the selected unused vJoy route or allocates the first free raw button not in any saved G13 profile/layer or companion plan. Never overwrites another saved action; previous Minecraft bindings retained. Different mode on existing action requires explicit joystick editor change; exhausted slots fail safely. Existing dirty profile must be saved first. Companion save verified before local profile save; two independent stores, not atomic, local failure leaves staged mapping and reports partial result. Requires unique vJoy Device and live permission for new action, no automatic arming/forwarding, no external controller usage discovery. Restart forwarding and arm if needed. Companion JAR remains 0.18.0.

### Companion 0.19.0 — Iron Jetpacks compatibility

Known Ascend/Descend default to Hold in Auto; explicit modes unchanged. Their dedicated keyboard mappings may remain unbound: virtual held ticks temporarily satisfy the bound-key check without saving a keyboard key. The optional Iron Jetpacks adapter uses the mod's existing input handler for its five registered toggle/throttle Click actions only. No generic synthetic keyboard event, direct packets or global keyboard changes. Unsupported mod versions fail visibly in diagnostics; unknown event-driven mods are not covered. Requires equipped jetpack; arm saved bindings as before. Runtime verification pending. Existing desktop build remains compatible.

### Main G13 workspace — saved Minecraft action names and activation

After pairing, the read-only Minecraft action (saved) column displays the last-read unique vJoy plan's registered action name and selected mode for each physical mapping. Refresh Minecraft updates the snapshot; no background polling. Names follow profile/layer/route edits without persisting duplicate labels. Arm saved bindings and Disarm are now also available in the main workspace, including while forwarding. Explicit confirmation and live authorization/revision checks remain; state is verified after acknowledgement. Unknown/unavailable snapshots are not presented as current. Companion 0.19.0 unchanged.

### Direct assignment — profile-aware vJoy allocation

A new Minecraft action preserves the selected physical control's existing vJoy number when it is not assigned in Minecraft or used by another control in the selected layer. Other profiles/layers no longer hard-reserve numbers; sharing is shown explicitly before confirmation because the Minecraft saved plan is global. If the preferred number is unavailable, prefer an unused nonshared number, then a shared number unused by Minecraft and the selected layer. Existing saved actions and modes are preserved; no automatic migration or deletion. Companion 0.19.0 unchanged.

### Companion 0.20.0 — experimental analog player movement

Turn Analog movement: On in the in-game companion config screen, arm saved vJoy bindings and centre the stick before gameplay. Reads vJoy raw axes 1/2 with small residual deadzone and proportional radial movement, merges into vanilla KeyboardInput with normal slowdown and keyboard priority per axis. Neutral required after suspension, world changes disarm as before. Session-only opt-in, off after Minecraft restart. Requires existing multi-action saved plan; vehicles and mod-specific flight not covered. Diagnostics show active samples, not verified motion. Companion 0.20.0 only; desktop unchanged.

### 0.20.1 — simplified companion and analog troubleshooting

Use Allow desktop editing once per pairing; normal keyboard edits remain restricted to the disconnected companion screen, joystick editing retains its existing session permission and suspended-gameplay checks. Legacy trial configuration removed from the diagnostics UI; configure through G13Reborn desktop. Analog overlay now runs on NeoForge's movement input event, reports sampled axes and successful merge counts. Arm does not change saved binding files; desktop attempts a fresh read after failed verification and reports unknown state if unreadable. Runtime regression cause still under investigation. Update both desktop and companion.

### 0.21.0 — desktop-controlled analog movement

Select the Minecraft G13 profile, stop forwarding, check Analog movement in the main workspace and save the profile. Start forwarding, then Arm saved bindings from the main workspace. The explicit arm request includes the analog preference of the effective forwarding profile. Actual armed analog state is displayed after verification. Old profiles default off; no automatic movement activation on pairing or profile change. Disarm and rearm to apply a different preference. Analog setting is no longer in the Minecraft pairing screen; joystick editor retains disarm but arm is centralized in the main G13 workspace for new companions. Requires both updated desktop and companion for this feature. Existing button assignments are unchanged.

### Thumbstick output modes

In Thumbstick..., select Analog joystick (default), Digital WASD or Disabled, apply and save. Digital uses fixed 45% press / 30% release thresholds per axis, allows diagonals, honours Invert Y, and requires keyboard/mouse output. Centre after starting or switching profiles/layers. Stop forwarding releases injected keys. Digital and Disabled centre vJoy axes but keep mapped buttons and stick-click active. Companion Disarm only controls companion actions, not OS keyboard injection; use Stop / release for digital. Sensitivity/curve affect analog only, and the graph shows the analog preview in all modes. Existing Minecraft analog preference applies only with Analog mode. No companion update.

### Unified thumbstick modes

The Thumbstick button now shows the selected mode; Minecraft analog is a separate option in the same selector (vJoy axes plus analog request at explicit Minecraft arm), replacing the main checkbox. Digital directions accept keyboard chords, default W/S/A/D, empty disables a direction. The live monitor reports active profile, output state and direction requests, rather than always plotting the analog preview. Auto-switch can choose another active profile on foreground change. For troubleshooting disable auto-switch, use joy.cpl and Notepad, then test Minecraft. Existing settings retain their meaning.


### Profile-managed Minecraft input (companion 0.22.0)

Opt in on a saved G13 profile with **Manage Minecraft activation** (off for existing and new profiles). In Minecraft, start local pairing and explicitly click **Allow profile-managed input** while disconnected; pair or refresh the desktop, then start forwarding and enter a world. The opted-in active profile and recognized Minecraft Java foreground plus enabled vJoy permit a managed arm of the saved unique vJoy plan. No automatic discovery, plan edits, or takeover of a manual arm. One authorization applies to one pairing/world after first arm; leaving the world, losing the device, stopping pairing, or explicit disarm revokes permission. Focus/profile/forwarding changes suspend input without modifying saved bindings. A 500ms heartbeat renews a 2.5s game-thread monotonic lease; lack of renewal suspends input, including desktop crash. Existing neutral gates apply. The companion also checks actual Minecraft focus and connection. Resume uses the same saved plan and analog option; changing those requires disarm/re-authorization. Manual arms are unchanged; managed mode never arms older companions. On rejection/timeout, refresh after checking permission and focus. Explicit disarm revokes managed permission; to re-enable, grant again while disconnected. This first stage retains manual controls for fallback; the managed status is the last acknowledgment, not real-time proof. A stopped or closed desktop releases physical outputs immediately, while the companion lease may take up to 2.5s after the last accepted renewal to expire (an in-flight request may finish first). If revocation cannot be verified, the running desktop refuses renewal; revoke in Minecraft and refresh or re-pair before continuing.

The shared bottom status panel reports forwarding and companion activation separately, with red (inactive), green (armed/lease active), and amber (waiting, warning or unknown). Managed lease acknowledgments update activation state; manual arming takes precedence over old managed messages. The paired desktop refreshes the read-only action snapshot every four seconds while G13Reborn is foregrounded and no other companion request is in progress; outside that context old snapshots are explicitly unknown. Minecraft pairing... retains the complete native keyboard/vJoy editors. Live raw and commanded vJoy axes and desktop centre-gate indication assist neutral troubleshooting. No change to deadzone thresholds.

### Managed activation — simplified workspace

With a saved opt-in profile and a granted Minecraft session permission, use Start forwarding and Stop / release as the normal controls. The shared status panel and Copy status remain available. The profile checkbox **Manage Minecraft activation** remains editable while stopped. **Minecraft advanced...** opens a menu containing **Refresh Minecraft status**, **Manually arm saved bindings...**, and **Disarm...** (or **Revoke managed permission...** if authorized but not armed). Manual commands retain their original confirmation and authorization checks, and cannot take over managed input. Use Stop / release for immediate local input release; use advanced Disarm to revoke authorization when desired. No pairing workflow or companion protocol changes; the previous historical milestone notes above describe older UI layouts.

### Companion locator utilities (0.23.0)

Independent of pairing/forwarding. In Minecraft Options > Controls > Key Binds > G13Reborn Locator, assign four initially unbound keyboard keys: Find placed block, Find matching dropped item, Find all dropped items, Clear locator search. Hover a real inventory/container slot, or use the main-hand item in gameplay, then press the corresponding key. Find all needs no item. Close inventory to see results. First release: fixed 32-block spherical range, at most 64 closest markers, 60s lifetime or clear/replace/world change. Block search is an incremental snapshot around start position (loaded chunks only, ignores block state variants), removed/unloaded blocks filtered; re-search after moving or placing blocks. Dropped entities refresh every 5 ticks around player, match item type regardless of components, labels include nearest count/distance/coordinates; disappear when removed/untracked. Cyan block outline and amber dropped-item box/vertical marker use ordinary depth-tested world lines; HUD coordinates provide navigation behind walls, no through-wall rendering promise, shaders not tested. No network requests or inventory mutation. JEI, storage contents, recent drop history, adjustable range/duration and advanced overlay settings are later stages. Server rules apply; cannot recover deleted items. Desktop unchanged.

### JEI locator integration (companion 0.24.0) and extended function keys

The same Find placed block / Find matching dropped item bindings now select the hovered item in the JEI ingredient list or bookmarks, even when you do not possess it. JEI plugin receives the runtime via its public API, clears the bridge when runtime disappears, and inventory fallback remains available without JEI; non-item ingredients are not treated as blocks or silently substituted. Works from existing container screens; JEI recipe pages are not part of this stage. No new bindings, dependencies bundled, pairing or storage changes. Desktop F13–F24 keyboard output uses explicit PC set-1 scan codes on press and release (0x64–0x6E, then 0x76) to improve GLFW compatibility; other keys and vJoy unchanged. Actual F-key injection and JEI runtime tests pending. Both desktop rebuild and 0.24.0 companion rebuild required.

### Locator settings and optional through-wall outlines (0.25.0)

Open locator settings via Mods > G13Reborn Minecraft Companion > Config > Locator settings..., or bind the initially unbound Open locator settings key in Controls > G13Reborn Locator. Cycle radius (16/32/48/64 blocks), duration (30/60/120/300 seconds), through-wall outlines (off/on); Save persists client-local settings in config/g13companion-locator.properties and clears current search; Cancel/Escape discards changes. Defaults restores 32/60/off in the draft. Opt in only where server rules permit. Normal depth-tested outlines remain default; through-wall mode uses a dedicated color-only no-depth line RenderType on the existing AFTER_PARTICLES event. Shader pipelines may interfere; use ordinary rendering if needed. 64-block scan may take about 13 seconds at 20 TPS with the unchanged 8192 candidates/tick budget; HUD progress, 64 markers and loaded-data limits remain. No server requests or new data access. Both block and dropped-item searches share settings, JEI unaffected. Companion rebuild only, desktop unchanged.

### 0.25.1 through-wall rendering correction

Optional through-wall mode draws at NeoForge AFTER_LEVEL (after transparency composition, before first-person hand) rather than AFTER_PARTICLES, explicitly binds main framebuffer and scopes the supplied world model-view matrix. Normal outlines remain at their previous stage; settings and keybindings unchanged. HUD identifies `through-wall (late)` or `normal fallback`. This is a targeted render-stage correction for inconsistent occlusion seen especially in the End, not a confirmed root cause; in-game validation needed. No new search data access, companion rebuild only.

### 0.25.2 screen-space through-wall wireframes

Replaces the unsuccessful 0.25.1 late world rendering approach. Through-wall mode samples the world camera matrices at AFTER_LEVEL, projects block/item box corners into HUD coordinates, clips segments against the homogeneous view volume, and draws the wireframe at RenderGuiEvent.Post. No world framebuffer binding or depth-state changes. Normal outlines use the original AFTER_PARTICLES RenderType.lines path. Settings save clears the search; actionbar reminds player to start a new search. HUD identifies `through-wall (HUD)` or `HUD camera unavailable`. Runtime perspective alignment, shader compatibility, and normal-mode regression require physical tests. No new data access. Companion rebuild only.

### 0.25.3 locator compass direction

Nearest-result HUD adds absolute N/NE/E/SE/S/SW/W/NW using Minecraft +X east and +Z south, relative to player position, independent of camera facing. Here means less than one block of horizontal separation; vertical offset and 3D distance still shown. Works for both block and drop search modes, unchanged rendering/settings/keys. Companion rebuild only.

### Drop telemetry foundation (companion 0.26.0)

Explicit per-pairing Allow drop / position telemetry button in companion config; default off, independent of desktop editing, forwarding and managed input. Authenticated local GET `/v1/drop-telemetry?stream=&after=0` returns consent state, stream ID, newest sequence, gap flag, latest player XYZ/world-session/dimension/timestamp (approximately 1 Hz), and only newer drop-intent records. Bounded 256-entry journal; retry-safe, non-destructive reads, new stream on permission change; revocation/stop clears journal. Local held-item drop, inventory THROW, and outside-slot cursor drop attempts captured without altering input; source/count/item name/registry ID, player position and time, not server-confirmed landing or recovery. Creative/mod-specific paths not guaranteed. New connection gets unique session identity; no comparison across connections. Desktop page follows. No external network/requests to Minecraft server, no game-thread wait in telemetry HTTP read. Companion rebuild required.

### Desktop Minecraft Drops page (requires companion 0.26.0)

Open Minecraft companion Config and allow drop / position telemetry for the current pairing, then in desktop sidebar Minecraft Drops check Receive drop / position telemetry. Polls the small authenticated delta feed about once per second when other companion work is idle, independent of forwarding. Sortable read-only grid, item-name/ID filter, quantity, age, distance, absolute compass, vertical delta, XYZ, dimension, status and pin. Delete/Remove selected, Pin/unpin, Mark recovered (manual), Clear recovered and Clear unpinned only affect local history. Pinned rows protected from bulk/automatic eviction; maximum 1000, oldest unpinned evicted first. History and stream cursor persisted locally in %LOCALAPPDATA%/G13Reborn/minecraft-drops.json, no pairing token saved there, deleted rows do not replay. If position stale (>3s), different dimension or connection session, distance/direction unavailable. Drop coordinates are player position at local attempt, not confirmed entity location, and recovery is manual. Telemetry checkbox off at startup; permission per pairing, no auto activation. Observed landing/status updates, valuable-item watchlist and retention by age remain future work. Both desktop and companion rebuild required.

### Companion 0.26.1 — NeoForge patch compatibility

Build target updated to 21.1.268 for the updated ATM10 instance. Runtime NeoForge range `[21.1.266,21.2)` replaces the exact 21.1.266 requirement; Minecraft remains exactly 1.21.1. This is a dependency compatibility correction, not proof that every future patch works. Replace the old companion JAR; desktop unchanged. Stage 4F runtime acceptance still pending.

### Observed storage locator (0.27.0)

Bind Find item in observed storage under G13Reborn Locator. Open nearby ordinary/trapped chests (single/double), barrels or placed vanilla shulker boxes to populate an in-memory current-world cache. A recent successful local block interaction plus matching exact vanilla menu and initial contents synchronization is required; player slots excluded. Double chest one logical result/combined green outline; held/inventory/JEI selection by registry item identity, not item components. Search radius/duration/through-wall settings and compass retained. HUD shows last observed quantity and age, cache size, not live. While open, local menu view refreshes cache; reopening replaces old counts including removals. Unloaded entries not highlighted; changed topology invalidated when loaded. Same-layout replacement/automation/other players can make closed observations stale. No hidden inventory data, automatic opening, server requests or desktop pairing required. Cache bounded to 1024, clears when client level/connection changes (including dimension change), or using new unbound Clear observed storage history key. Modded containers, Ender chests, remote interfaces and persistence deferred. Companion rebuild only.

### 0.28.0 — Sophisticated Storage observed-container adapter

Open ordinary Sophisticated Storage single/double chests or barrels (including upgraded tiers), then use the existing Find item in observed storage key. Adapter is optional, based on 1.21.1 public menu and slot APIs, exact known block/menu classes, direct interaction plus menu's supplied block position matching either half, complete initial content sync, exact variable storage/player slot layout, and verified StorageInventorySlot ancestry. Only finite actual storage stacks count (long totals); player, upgrade, ghost/filter, infinite and linked/remote storage are excluded. Linked group APIs are checked when present. Limited barrels, sophisticated shulker boxes, controllers and other menus deliberately not supported in this stage. No requests to server, no reading closed inventories, no hard dependency on either mod. Unknown/incompatible signatures or menu layouts skipped; reflection failures logged once. Existing cache lifetime, search keys and renderer unchanged; quantities last observed, not live. Companion rebuild only. Tested via pure index/layout/count smoke checks; real modded-menu capture and absence-of-mod runtime require acceptance.

### 0.29.0 — Functional Storage drawers

Use the existing Find item in observed storage key for ordinary 1/2/4-compartment drawers, framed variants, 2/3-form compacting drawers and framed compacting variants. During storage searches only, inspect already-loaded client chunks nearest-first (4 chunks/tick, maximum 4096 block entities/chunk; report scan limited if exceeded). Read the same client-side synchronized drawer getStorage/getStackInSlot data used by Functional Storage's renderer, not capacity, filter templates, upgrades or unopened ordinary chest contents. No new packets, chunk requests, inventory mutations or mandatory dependencies. Normal drawers sum independent same-item compartments; compacting displays quantity available as selected form, never sum equivalent forms. Skip creative/infinite drawers, empty/zero stacks and void sink; controller, ender/remote drawer, fluid drawer and armory cabinet excluded. Separate bounded 1024 transient drawer entries do not evict opened-menu history; drawer observations reset on search clear/change, world changes or new search. Refresh loaded drawers throughout active search, not a guaranteed live server view. Unknown versions/layouts skipped; existing menus, renderer, radius and keys unchanged. Companion rebuild only; installed Functional Storage runtime validation pending.

### 0.30.0 — persistent observed storage history

Previously opened vanilla and Sophisticated Storage containers now retain item-ID quantities and original last-observed timestamps in the instance `config/g13companion-storage/` folder. Separate hashed files per single-player canonical save path or multiplayer entered address, player UUID and dimension; no raw identity/address or credentials in file. LAN/Realms/unknown identity remains session-only. A server reset or proxy world change at the same address/dimension, or local save replacement at same path, cannot be uniquely detected by the client; use Clear observed storage history after a reset. Aliases are separate. Current scope loads on world entry, saves on menu close, periodically while dirty (5s), scope exit and shutdown; versioned validated bounded file, atomic replace, corrupt/unreadable original retained and memory-only until explicit clear. 1024 records per scope (oldest evicted as before), 16 MiB per file, 64 saved scopes maximum; new scopes beyond limit remain memory-only on save failure, no automatic deletion of other scopes. Explicit clear deletes current scope only; clear active search does not delete history. HUD shows saved history/session cache or file error and last-seen age; only existing loaded matching topology highlighted within configured radius. Same-layout replacement or automation can make observations stale. Functional Storage drawers remain transient refreshed display observations, never persisted. No desktop/protocol changes; companion rebuild only.
