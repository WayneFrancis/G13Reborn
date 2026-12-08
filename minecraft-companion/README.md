
# G13Reborn Minecraft Companion (experimental)

Target: ATM10 8.6 manifest, Minecraft 1.21.1, NeoForge 21.1.266, Java 21. Exact dependency ranges deliberately limit this initial experiment. No repository license has been chosen; the required mod metadata license field is a placeholder, not a grant.

Build with JDK 21 and Gradle 9.2.1:

```powershell
cd minecraft-companion
gradle --no-daemon build
```

Alternatively use the JAR artifact from a successful **Minecraft companion build** workflow on the feature branch. The artifact is an experimental client mod, not a tested release. Do not install it on a dedicated server. Copy the JAR into a duplicate/test instance's mods directory with the game closed; keep the original instance unchanged. Launch and verify the versions first.

In Minecraft's Mods screen, select **G13Reborn Minecraft Companion** > **Config**. Click **Start local pairing**, note the displayed port, and click **Copy pairing token**. In G13Reborn choose **Minecraft companion...**, enter the port, paste the token, and choose **Read live actions**. Return to the same Minecraft config screen and **Stop local pairing** when finished. Closing the config screen alone leaves pairing active; the game shutdown event stops it. Clear clipboard contents if desired. The token is not saved or logged by this mod.

Read-only snapshot of the client's registered Options.keyMappings array; not all mod-specific actions are necessarily registered there. Unknown conflict contexts are explicitly unknown. Duplicate stable action IDs or invalid/oversized metadata fail the snapshot rather than choosing a mapping. No game bindings, files, inputs or joystick states are changed. No automatic listener or dedicated-server integration. The protocol test uses a fake snapshot provider, not the game.

References: [official NeoForge 1.21.1 MDK](https://github.com/NeoForgeMDKs/MDK-1.21.1-ModDevGradle), [NeoForge key mappings](https://docs.neoforged.net/docs/1.21.1/misc/keymappings/), [1.21.1 API reference](https://lexxie.dev/neoforge/1.21.1/net/minecraft/client/KeyMapping.html), [protocol contract](../docs/minecraft-companion-protocol.md).


## 0.2.0 single-action editing experiment

Build with the locally generated wrapper (`./gradlew.bat build` on Windows) or installed Gradle. The wrapper files are not yet tracked in this repository; if you generated them locally, review and commit them separately. Close Minecraft and replace the old 0.1.0 JAR with the 0.2.0 JAR, never keep both. Start pairing in the mod config screen while disconnected and click Enable keybinding edits. Keep this screen open while using the desktop editor. Preview a single supported unmodified key, confirm, refresh, and reverse using the original ID. Shared old or new keys are refused. Minecraft saves via its own Options API; verify persistence separately. Leaving the screen disables edits, not read-only pairing. See the protocol document for restrictions and ambiguous timeout handling.


## 0.3.0 feedback

Replace 0.2.0 with 0.3.0 (never keep both JARs). The desktop permission line is refreshed with Read live actions and immediately before the edit preview. If permission is disabled, follow the message; if it changes before POST, Minecraft rejects the request. A success dialog requires the acknowledged edit and a matching reread. The last edit line survives filtering and ordinary reads; uncertain outcomes require a manual refresh before retry. Older mod snapshots are readable but editing from the updated desktop requires reported enabled permission.


## 0.4.0 shared-key review

Replace 0.3.0 with only 0.4.0 to allow intentional shared assignments. Review the full list of other mappings and explicitly Apply anyway; nothing is automatically unbound. A stale conflict preview is refused on the game thread. All existing permission and key restrictions remain. Grid filters and keyboard capture are desktop features also usable with 0.3.0. Capture is a Windows key-ID interpretation, not a Minecraft scancode or joystick capture.


## 0.5.0 joystick discovery experiment

Replace 0.4.0 with only 0.5.0. Open Joystick diagnostics... in the companion configuration screen. No server connection or local pairing needed. Select the vJoy-named device if present, hold and release configured G13 joystick buttons, observe held/seen counts, move thumbstick and copy report. If no device appears, check Windows joy.cpl and compare; do not install another driver based solely on the GLFW result. Raw buttons may include hat directions; numbers are raw positions plus one, not proven vJoy IDs. Only sampled states, not input events; no actions are invoked. No changes to editing protocol or desktop app. Return with Done to stop observations.


## 0.6.0 one-shot trial

Replace 0.5.0 with only 0.6.0. At main menu open companion joystick diagnostics, select vJoy Device, choose Arm inventory trial... and select the raw button. Arm explicitly, enter a disposable private local world, release the button with no screen open, then press it. It should open vanilla inventory once and disarm; keyboard E remains unchanged. No arbitrary action dispatch, persistence, multiplayer/LAN, synthetic key events or held action. Cancel from diagnostics before entering world. Copy report includes status; check that no action occurs without a neutral-then-press and that E still works. Client tick sampling can miss brief pulses.


## 0.7.0 repeatable inventory test

Install only 0.7.0. Select vJoy Device in diagnostics, Configure inventory trial..., Capture joystick button, release all then press desired raw button (e.g. 32), switch Mode to repeatable toggle, arm explicitly, enter disposable private singleplayer. Release and press to open/close; verify holding does not repeat, E remains available, pause/chat/focus changes suspend dispatch and release required afterward. Leaving the world cancels. One-shot mode remains available. No generic mod action support yet.


## 0.8.0 registered action trial

Install only 0.8.0. Select vJoy in diagnostics, Configure action trial..., capture raw button 32, cycle Mode to camera perspective, arm, enter disposable private singleplayer world. Release and press repeatedly; normal camera cycle should occur, F5 still works. Hold does not repeat. Menu/focus/world/device guards remain. Copy report after leaving world for verified perspective count. Inventory once/toggle modes retained. This first direct registered mapping experiment uses an access transformer for the per-mapping click counter. No generic mod action selection or held semantics yet.


## 0.9.0 registered action selection

Replace 0.8.0 with only 0.9.0. In diagnostics select vJoy, Configure action trial..., capture button, cycle to Registered action click, Choose registered action..., search and select a harmless click-based action. Arm explicitly then enter a disposable private local world. Press/release and verify actual visible effect. Copy report after exiting world for counter-cleared count or cancellation reason. The counter alone cannot prove the mod executed its action, and handlers relying on held state, raw input events, GUI or custom conflict contexts are not supported by this trial. Normal keyboard assignment remains unchanged. No persistence or desktop changes.


## 0.10.0 screen-toggle test

Install only 0.10.0. Select vJoy, Configure action trial..., capture button 32, select Mode: registered screen toggle, choose JourneyMap's fullscreen map action and arm. In private local test world open map with joystick, release, press again; it should close via the screen's own onClose. Repeat and confirm J still works. Other GUI screens are not eligible; a map opened using J is not owned by the trial. Copy report after exiting for last observed screen class and open/close counts. If the screen did not appear in the click tick or has a special close handler, the trial may not close it; do not force a screen transition. No general GUI input or multiplayer.


## 0.11.0 multiple assignments

Install only 0.11.0. Select vJoy Device in diagnostics, Multiple assignments..., select or capture a raw button, choose its registered action, repeat for other buttons, and arm the local trial. Test several harmless click actions in a disposable private singleplayer world, including concurrent presses, keyboard coexistence and menu suppression. Use J to close JourneyMap. Copy report after leaving the world for per-binding queue-cleared/skipped/disabled counts. Last armed plan available in memory for same device; no disk persistence, held controls, multiplayer, or desktop integration. Unconsumed clicks disable only affected bindings.


## 0.12.0 held-state test

Replace 0.11.0 with only 0.12.0. In Multiple assignments... set raw button 1 Inventory, 5 Jump, 32 Sneak. Modes show inventory/hold/hold. Arm and enter a disposable private singleplayer world. Hold/release jump and sneak separately and together; test Space/Shift independently and overlapping joystick input. Open/close vanilla inventory with button 1; gameplay held input suppressed in menus, on focus loss, and after disconnect. Release before resuming. Copy report after leaving world if any action fails; raw press counters separate detection from handling. New client-only isDown mixin is experimental; if startup fails, provide crash log and revert to 0.11.0.


## 0.13.0 movement trial

Install only 0.13.0. Repeat the five-button configuration from 0.12.0: 1 Inventory, 32 Drop item, 5 Jump, 6 Sneak, 7 Forward. Movement rows should show hold. Test hold/release, forward+sneak and forward+jump, keyboard overlap. Use a disposable item for drop tests. Back/left/right/sprint are now hold too. Copy report after leaving world if failure, including concrete mapping class, raw presses and held ticks. New ToggleKeyMapping mixin is version-pinned to NeoForge 21.1.266; revert to 0.12.0 and provide crash report if startup fails.


## 0.14.0 persistent bindings

Install only 0.14.0 (includes 0.13.0 movement fixes). Multiple assignments... loads saved assignments for selected unique device model. Save bindings without activating; Save + arm saves validated plan and arms explicitly. After restart, reopen editor and verify same assignments, inactive until arm. Files in instance config/g13reborn-joystick-bindings/; slot-independent fingerprint; corrupt files retained, do not silently replace. Cancel discards unsaved changes; empty Save clears. Prior releases kept mappings only in memory. Test restart and 5-button movement setup.


## 0.15.0 selectable input mode

Existing 0.14.0 saved assignments load Auto. Select a row, cycle Mode: Auto / Click / Hold, Save + arm. Auto preserves known movement and inventory behavior. Click is one queued press; Hold is momentary isDown only, no click. Try a harmless mod action requiring a held state; not all mods use compatible APIs. Save persists modes; older releases cannot read v2 files containing overrides. No auto-arm or multiplayer yet.


## 0.16.0 live saves

Keep Minecraft open at the disconnected companion config screen. Start pairing, enable keybinding edits, cancel armed trial. Desktop Read live actions > Joystick assignments..., select vJoy Device, edit and save. Companion performs save and desktop verifies reread; no arbitrary Java-process check, no manual file browsing, no game restart. After save arm in Minecraft as before. Pairing listener remains active while leaving config screen, but edit permission must be re-enabled on returning. No world-connected edits yet. Old hash-only plans are read and moved to readable device-name/short-fingerprint filenames on successful save; original timestamped .bak retained.


## 0.17.0 in-world joystick edits

At main menu open companion config, start pairing and click Enable live joystick edits (separate from keyboard edits). Arm multi-assignment plan as usual, enter private singleplayer, switch focus to G13Reborn, Read live actions / Joystick assignments, change an assignment and Save. Active plan updates without leaving world. Release buttons before returning to game. Inactive plans save only; deleting all disarms. Legacy single-action trials must be stopped; LAN/network excluded. Disable grant in companion config or stop pairing. No saved grant or auto-arm. Old keyboard edit permission unchanged.


## 0.18.0 multiplayer and desktop arm/disarm

Enable live joystick edits once at disconnected config screen. Use Multiple assignments Save + arm before entering a world, or G13Reborn Joystick assignments > Arm saved bindings while alt-tabbed from a loaded world. Server/LAN support is client-side normal action mapping; observe server rules. Save replaces active plan as before. Disarm retains saved settings. Disconnect or world/connection change disarms; rearm from desktop. No auto arm; legacy single-action trials remain private-only. Keyboard edit restriction unchanged.

### NeoForge patch updates (0.26.1)

The companion now builds against NeoForge 21.1.268 and declares runtime compatibility `[21.1.266,21.2)` with Minecraft exactly 1.21.1. This avoids rejecting later 21.1 patch releases merely because their version differs; compatibility with every patch is not guaranteed. Replace the previous companion JAR rather than installing both. No desktop or protocol changes.
