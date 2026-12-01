
# Experimental Minecraft companion protocol v1 (read-only)

This is a proposed contract and a tested desktop-client implementation, not a shipped Minecraft mod. The exact installed Minecraft and loader versions must be confirmed before selecting Java/NeoForge APIs. No runtime compatibility or actual game action enumeration is established by the desktop tests.

## Local pairing and lifecycle

- Client-only mod, independently opt-in. No dedicated-server mod or server-facing network protocol. Do not start a listener automatically until the player explicitly enables it.
- Bind only IPv4 loopback 127.0.0.1, never all interfaces. Use an available unprivileged port (1024–65535); display the actual port and a cryptographically random 32-byte (64 hex character) bearer token to the local player. Rotate token on each listener start. Stop listener and invalidate token on disable/game exit. No saved pairing secrets, logging of credentials, automatic discovery or external service.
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

## Later milestones (not implemented)

1. Verify the real game/loader versions. Build the smallest optional client-only mod, test pairing, game-thread enumeration, unbound/modded actions, disable and shutdown. Run on a disposable instance first.
2. Design a separate authenticated mutation contract with explicit user approval, stable IDs, expected-current-value/stale guards, supported input validation, conflict preview, game-thread mutations, persistence through game APIs and reversible changes. Never repurpose the GET endpoint.
3. Independently enumerate actual DirectInput/GLFW-visible controllers and buttons, verify vJoy 1–32 on the user's machine, and design context-aware held/release dispatch with disconnect/focus cleanup. Do not infer that vJoy is exposed or that every Minecraft action supports synthetic dispatch.

No Minecraft file edits, server mod, automatic forwarding, joystick dispatch or game binding changes are part of protocol v1.
