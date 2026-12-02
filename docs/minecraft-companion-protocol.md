
# Experimental Minecraft companion protocol v1 (read-only)

This contract now has a tested desktop client and an experimental version-pinned Java implementation in minecraft-companion (Minecraft 1.21.1 / NeoForge 21.1.266). Runtime compatibility and actual game action enumeration remain unverified until game testing.

## Local pairing and lifecycle

- Client-only mod, independently opt-in. No dedicated-server mod or server-facing network protocol. Do not start a listener automatically until the player explicitly enables it.
- Bind only IPv4 loopback 127.0.0.1, never all interfaces. Use an available unprivileged port (1024–65535); display the actual port and let the local player explicitly copy a cryptographically random 32-byte (64 hex character) bearer token. Rotate token on each listener start. Stop listener and invalidate token on disable/game exit. No saved pairing secrets, logging of credentials, automatic discovery or external service.
- Require exact bearer authentication on every request, reject absent/invalid credentials, use constant-time token comparison, restrict the Host header to the local bound endpoint, reject browser Origin requests, do not enable CORS, limit concurrent requests and header sizes, apply timeouts, and reject unsupported methods/routes. No unauthenticated action enumeration.
- Local HTTP is not encrypted and is not a defense against hostile software running on the same computer. Do not expose through proxies, tunnels or forwarded ports.
- The WinForms dialog sends only an explicitly requested GET, never auto-connects, retries, redirects or uses a proxy, and does not store credentials. Five-second deadline includes body reading. The token stays in dialog/process memory until closed; no claim of secure memory erasure.

## GET /v1/actions

Request headers: Authorization: Bearer <64 hex characters>, Accept: application/json. Response: HTTP 200, uncompressed application/json (UTF-8). Return 401/403 on authentication failure, 503 if game thread cannot complete the snapshot in time. Do not put credentials in the response. Snapshot construction must run on the Minecraft client game thread; network workers must not read mutable game collections directly. Marshal an immutable copy back to the request worker, bound the wait, and discard late results. Do not manipulate the player's current screen or trigger inputs.

Example fixture (illustrative versions only):

```json
{
  "protocol": 1,
  "minecraftVersion": "1.21.1",
  "loaderVersion": "neoforge-21.1.example",
  "companionVersion": "0.1.0",
  "actions": [
    {
      "id": "key.inventory",
      "description": "Inventory",
      "category": "Gameplay",
      "input": "key.keyboard.e",
      "modifier": "",
      "context": "in_game",
      "bound": true
    }
  ]
}
```

Use exact stable action IDs, not localized text as identifiers; include unbound actions with bound=false and empty input allowed. Distinguish input identifiers, modifier and conflict context, using an explicit "unknown" where the game API cannot establish a value. Do not infer hardware state from this list. Duplicate IDs are rejected in v1: detect ambiguity and fail the snapshot explicitly rather than silently selecting an action. Fields are required, strings must be single-line and bounded (versions 100 characters, ID/category/input/context 512, description 1024, modifier 128). At most 10,000 actions, at most 2 MiB encoded response. Reject unsupported protocol versions. The desktop treats each result as a point-in-time snapshot, not a live stream.

## Remaining verification and later milestones

1. The manifest-pinned client-only mod now exists; verify its build, running game/loader versions, pairing, game-thread enumeration, unbound/modded actions, disable and shutdown on a disposable instance first.
2. Design a separate authenticated mutation contract with explicit user approval, stable IDs, expected-current-value/stale guards, supported input validation, conflict preview, game-thread mutations, persistence through game APIs and reversible changes. Never repurpose the GET endpoint.
3. Independently enumerate actual DirectInput/GLFW-visible controllers and buttons, verify vJoy 1–32 on the user's machine, and design context-aware held/release dispatch with disconnect/focus cleanup. Do not infer that vJoy is exposed or that every Minecraft action supports synthetic dispatch.

No Minecraft file edits, server mod, automatic forwarding, joystick dispatch or game binding changes are part of protocol v1.


## Restricted rebind extension (companion 0.2.0)

POST /v1/rebind is a separate opt-in endpoint; GET remains read-only. Exact same Host, bearer, origin and deadline checks; Content-Type text/plain; charset=utf-8 and Content-Length 1–4096 required. Strict UTF-8 body of exactly three LF-separated fields, no trailing newline except that needed for an empty replacement: action ID, expected current input, replacement input. Empty input represents unbound. No modifier field: only unmodified actions and ordinary letters, digits, F1–F24 and a narrow set of common keyboard IDs. No scancodes or mouse targets. Reject unchanged values. Game-thread checks: current listener/session, config screen still open, explicit edit permission, no world/network connection, exact unique action ID and expected input, no other mapping sharing old or requested input. HTTP 400 invalid request, 403 disabled, 409 stale/shared/unsupported current mapping, 503 execution failure/timeout, 200 JSON {"status":"applied"} after game API calls. Request Minecraft Options.save and reset key lookup via KeyMapping.resetMapping. Acknowledgment does not prove disk durability; refresh verifies in-memory mapping, restart verifies persistence. If connection fails or times out after sending, outcome may be unknown; never retry automatically. Reverse through the same endpoint by selecting the original value; stale or shared inputs still refused. Edit mode is disabled when leaving companion screen or restarting pairing. No automatic inputs or server-side gameplay changes.


## 0.3.0 permission feedback extension

GET /v1/actions additionally returns editPermission: enabled, disabled (toggle off), screen_closed, or connected. The game-thread authorization gate also supplies the status. Missing/unrecognized values are unknown and never interpreted as enabled. Read remains backward-compatible; the new desktop requires enabled permission to start an edit preview, rechecking the action's expected value in the same fresh snapshot. Permission is point-in-time, not a guarantee for POST; the server still checks actual permission and listener identity at mutation. Explicit 400/401/403/404/409 are reported as rejected; 503, network failures and malformed acknowledgments are uncertain, not automatic retry triggers. Success is shown only on 200 applied followed by a matching live reread. No disk durability claim.


## 0.4.0 shared conflict confirmation

Snapshot advertises sharedConflictConfirmation: true. POST supports optional fourth LF-separated field, lowercase 64-character SHA-256 of sorted (ordinal UTF-16) rows joined with LF, encoded UTF-8 without BOM or trailing newline. Each row is stable ID TAB input TAB modifier TAB context for every other bound mapping sharing old or new input. Empty set uses SHA-256 of empty bytes. The desktop presents all such rows and explicitly confirms intentional sharing before sending; the game recomputes the digest from current mappings and rejects mismatch with 409. A legacy three-field POST still requires no shared mappings. This is a stale-preview guard, not auth, nor a complete runtime conflict analysis; exact input, modifier and context are recorded but unknown mod-specific contexts remain unknown. No other mapping changed; edit permission and selected action expected-value checks retained.


## 0.16.0 saved joystick binding edit extension

GET actions advertises joystickBindingEdits, joystickEditAllowed, joystickDevices (only while companion config screen open), each unique raw device: full SHA256 id, name, informational target path, canonical UTF-8 v1/v2 file as base64 content, SHA256 revision; unreadable file yields error instead. POST /v1/joystick-bindings text/plain UTF-8: 64 lowercase hex device fingerprint LF 64 lowercase hex expected revision LF full versioned plan. Max 65792 bytes. Same bearer/Host/origin/deadline guards. Game thread requires matching session, disconnected config screen with edit permission and no armed trial; resolves current unique device, verifies canonical revision and strict plan header, validates changed IDs against actual eligible mappings. No desktop-supplied path, no arm. 200 applied, 400 malformed, 403 gate, 409 stale/device/mapping, 503 failure. Desktop refreshes before and after, no automatic retries. Permission lost on screen exit, pairing may remain. Existing keyboard rebind untouched.


## 0.17.0 live active-plan replacement

Snapshot adds liveJoystickEdits capability, liveJoystickEditsEnabled session grant and optional activeRevision per device (canonical loaded plan digest, empty when inactive). Same authenticated POST route and stale saved revision. Grant independent of keyboard rebind, opt-in only on disconnected companion screen, session-scoped, revoked on observed LAN/network world or pairing stop. In private world mutation requires suspended gameplay input (unfocused, screen open or paused). Armed multi-plan only replaced for exact same identity and world, no pending queued clicks; all target mappings revalidated before persistence, then replace on client thread and reset held overlay/neutral gates. Empty plan stops, inactive plan not armed, failed write disarms active plan. Legacy single-action trial blocks writes. Device snapshot only disconnected or private world. No network world writes.


## 0.18.0 connected worlds and activation

Live grant no longer revoked on LAN/server entry; mutation requires ready connected world and suspended gameplay or authorized disconnected menu. Snapshot adds joystickActivation, joystickTrialArmed, joystickTrialStatus. POST /v1/joystick-activation bounded 134 bytes, UTF-8 text/plain, same bearer/session/game-thread permission. Body exact disarm or arm LF device fingerprint LF canonical saved revision; arm only when inactive, validates nonempty saved plan and all mappings. Disarm clears overlay/pending gates and retains files. Legacy trial blocks mutation. No auto arm. World/connection change cancels multi plan. Desktop rereads after acknowledgment; status is last read.
