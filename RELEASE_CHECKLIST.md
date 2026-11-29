# K8850 integration — pre-merge acceptance checklist

Branch: `feature/k8850-macropad`. Run on Windows 11 with .NET 10 and the physical devices. The automated smoke tests require no HID hardware; passing them is not a substitute for the manual checks below.

## Before testing

- [ ] Pull the feature branch with `git pull --ff-only`.
- [ ] Export important K8850 profiles and read all three hardware layers into a separate backup profile. Keep the raw readback JSON for reference; it is archival, not a direct restore file.
- [ ] Back up existing G13 profiles and macros before changing test mappings. Use temporary/cloned profiles for tests.
- [ ] Close vendor configuration utilities and other input forwarders.

## Automated checks

```powershell
dotnet build G13Reborn.slnx --configuration Release
dotnet run --configuration Release --no-build --project tests/G13Reborn.SmokeTests
```

- [ ] Windows Release build passes.
- [ ] Existing G13 and new K8850 smoke tests pass.
- [ ] GitHub Actions is green on the final branch commit.

## G13 regression checks

| Check | Expected result |
| --- | --- |
| Open Config and select G13 | Original device detection and profile editor work |
| Start keyboard/mouse forwarding using a test mapping | Press and release match physical input |
| Analog thumbstick and buttons in joy.cpl (if vJoy installed) | Full analog movement, return to centre, button transitions |
| Macro playback with a short delay | Correct sequence, no stuck inputs |
| Stop / release and restart forwarding | Outputs released, restart succeeds |
| Disconnect G13 while forwarding; reconnect | Output released; device can be selected and restarted |
| Profile save, close and reopen | Mappings persist |
| LCD, RGB, M1/M2/M3/MR using known settings | Existing controls behave as before |
| Open/close K8850 editor | Main window remains usable, G13 profiles unchanged |

Use Notepad and joy.cpl, not an application where accidental input could cause loss. If the G13 has existing test profiles, use those rather than altering normal mappings.

## K8850 acceptance checks

| Check | Expected result |
| --- | --- |
| Open editor with G13 disconnected | K8850 is independently selectable |
| Create/clone/rename a temporary local profile | No hardware writes |
| Select, right-click, drag, Ctrl+drag, undo/redo | Correct selected slot and local edits |
| Save, restart, reopen | Local profile and window placement persist |
| Import/export profile | Separate named local profile; no automatic upload |
| Read from device | 75 assignments on supported revision, unsupported payloads clearly indicated |
| Upload one spare slot, with verification | Review precedes write; verify or explicitly report mismatch |
| Upload changes on spare slots | Only intended changes sent |
| Whole-profile upload | Review lists all intended entries; do only with a backup and disposable test profile |
| Hardware layer switch | Physical layer changes; UI editing layer remains independent |
| Timed macro, modifier chord, mouse and media | Expected physical output in appropriate applications |
| Minecraft options link and refresh | Existing binding tooltips/actions update; Minecraft file unchanged |
| Restore spare assignments | Original test-slot behavior restored, then readback checked |

Do not deliberately unplug during writes unless prepared to recover the device and restore assignments. An interrupted write is not a safe default acceptance test. RGB physical control and active-layer detection are not release requirements for the tested non-RGB unit.

## Merge decision

- [ ] Review failures or untested items and document exceptions.
- [ ] Check current main/feature file differences and final CI.
- [ ] Owner approves merge.
- [ ] Merge only after approval; rerun CI on main.

The repository has not yet selected a license. Public redistribution or packaged release should wait for an explicit licensing decision by the owner. Internal feature-branch testing can continue.
