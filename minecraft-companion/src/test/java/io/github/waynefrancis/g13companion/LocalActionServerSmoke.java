package io.github.waynefrancis.g13companion;

import java.io.*;
import java.net.*;
import java.nio.charset.StandardCharsets;
import java.util.concurrent.*;
import java.util.concurrent.atomic.AtomicInteger;

public final class LocalActionServerSmoke {
    public static void main(String[] args) throws Exception {
        var observation = new JoystickObservation(new JoystickObservation.Identity(0, "fixture", "guid", 32, 2, 0));
        var buttons = new java.util.BitSet();
        buttons.set(0); buttons.set(31);
        observation.sample(buttons);
        check(observation.seen().cardinality() == 2 && JoystickObservation.numbers(observation.held()).equals("1, 32"),
            "Raw joystick observation includes first and 32nd positions");
        buttons.clear(0);
        observation.sample(buttons);
        check(observation.released().get(0) && !observation.held().get(0) && observation.seen().get(0),
            "Release tracked independently of seen press");
        observation.reset();
        check(observation.seen().isEmpty() && observation.released().isEmpty(), "Reset observation history");
        check(ModActionPolicy.autoHold("keybind.ironjetpacks.ascend") &&
            ModActionPolicy.autoHold("keybind.ironjetpacks.descend") &&
            !ModActionPolicy.autoHold("keybind.ironjetpacks.hover"),
            "Known dedicated flight controls default to Hold");
        check(ModActionPolicy.eventClick("keybind.ironjetpacks.hover") &&
            ModActionPolicy.eventClick("keybind.ironjetpacks.engine") &&
            !ModActionPolicy.eventClick("key.inventory") &&
            !ModActionPolicy.eventClick("keybind.ironjetpacks.descend"),
            "Narrow event adapter allowlist excludes ordinary and held actions");
        String arm = "arm\n" + "a".repeat(64) + "\n" + "b".repeat(64);
        check(AnalogArmRequest.parse(arm) != null && !AnalogArmRequest.parse(arm).analog(),
            "Legacy arm request is button only");
        check(AnalogArmRequest.parse(arm + "\nanalog=on").analog() &&
            !AnalogArmRequest.parse(arm + "\nanalog=off").analog(),
            "Explicit analog arm option");
        check(AnalogArmRequest.parse(arm + "\nanalog=maybe") == null &&
            AnalogArmRequest.parse(arm + "\nanalog=on\n") == null,
            "Reject invalid analog option and trailing fields");
        var managedLease = new ManagedActivationLease();
        var managedRequest = ManagedActivationLease.parseRun("managed-run" + arm.substring(3) + "\nanalog=on");
        check(managedRequest != null && managedRequest.analog() &&
            ManagedActivationLease.parseRun("managed-run" + arm.substring(3)) == null,
            "Managed run requires explicit valid analog mode");
        check(!managedLease.start(managedRequest, 0) && !managedLease.renew(managedRequest, 0),
            "No lease without explicit grant");
        managedLease.grant();
        check(managedLease.start(managedRequest, 10) && managedLease.active(11),
            "Grant permits one managed start");
        check(!managedLease.active(10 + ManagedActivationLease.DURATION),
            "Lease expires without heartbeat");
        check(!managedLease.renew(AnalogArmRequest.parse(arm), 12),
            "A different mode/plan cannot renew");
        check(managedLease.renew(managedRequest, 20) && managedLease.active(21),
            "Existing authorized plan can resume");
        managedLease.suspend();
        check(!managedLease.active(21) && managedLease.managed(), "Suspend retains authorization but blocks input");
        managedLease.revoke();
        check(!managedLease.granted() && !managedLease.renew(managedRequest, 22) &&
            !managedLease.start(managedRequest, 22), "Revocation prevents reactivation");
        var analog = new AnalogMovementGate();
        check(analog.sample(true, 0, -1).forward() == 0, "Analog requires neutral before movement");
        check(analog.sample(true, 0, 0).forward() == 0 && !analog.requiresNeutral(), "Analog neutral unlocks");
        var partial = analog.sample(true, 0, -0.5f);
        check(partial.forward() > 0.4f && partial.forward() < 0.5f, "Forward proportional to stick travel");
        var diagonal = analog.sample(true, 1, -1);
        check(diagonal.left() < 0 && diagonal.forward() > 0 &&
            Math.abs(Math.hypot(diagonal.left(), diagonal.forward()) - 1) < 0.0001,
            "Right/forward diagonal bounded to unit circle");
        check(analog.sample(false, 1, 0).left() == 0 &&
            analog.sample(true, 1, 0).left() == 0, "Suspension requires neutral again");
        analog.sample(true, 0, 0);
        check(analog.sample(true, Float.NaN, 0).left() == 0 && analog.requiresNeutral(),
            "Invalid sample clears analog gate");
        var gate = new NeutralPressGate();
        check(!gate.sample(true, true), "Held at arm does not dispatch");
        check(!gate.sample(true, false) && gate.sample(true, true) && !gate.sample(true, true),
            "Neutral then rising edge fires only once while held");
        check(!gate.sample(false, false) && !gate.sample(true, true),
            "Suspension requires new neutral sample");
        check(!gate.sample(true, false) && gate.sample(true, true), "Fresh released-then-pressed edge");
        gate.reset();
        check(!gate.sample(true, true), "Reset suppresses held input");
        var capture = new SingleButtonCapture();
        var captureBits = new java.util.BitSet();
        captureBits.set(31);
        check(capture.sample(captureBits) == 0, "Capture ignores pre-held button");
        captureBits.clear();
        check(capture.sample(captureBits) == 0, "Capture requires neutral");
        captureBits.set(0); captureBits.set(31);
        check(capture.sample(captureBits) == 0, "Multiple buttons not captured");
        captureBits.clear(0);
        check(capture.sample(captureBits) == 0, "Releasing only one of multiple buttons is not capture");
        captureBits.clear(); capture.sample(captureBits); captureBits.set(31);
        check(capture.sample(captureBits) == 32 && capture.sample(captureBits) == 0,
            "Button 32 captured once following neutral");
        var tracker = new OpenedScreenTracker<String>();
        String screen = new String("map");
        String different = new String("map");
        check(!tracker.owns(screen) && !tracker.owns(null), "Unobserved screen cannot close");
        tracker.remember(screen);
        check(tracker.owns(screen) && !tracker.owns(different), "Only exact observed screen instance can close");
        tracker.observe(different);
        check(!tracker.owns(screen) && !tracker.owns(different), "Replacement invalidates ownership");
        tracker.remember(screen);
        tracker.observe(null);
        check(!tracker.owns(screen), "Returning to gameplay forgets original screen");
        tracker.remember(screen);
        tracker.clear();
        check(!tracker.owns(screen), "Explicit clear invalidates ownership");
        var draftPlan = new java.util.TreeMap<Integer, String>();
        draftPlan.put(32, "key.map"); draftPlan.put(1, "key.camera");
        var validatedPlan = ClickAssignmentPlan.validate(draftPlan, 32);
        check(validatedPlan.firstKey() == 1 && validatedPlan.lastKey() == 32,
            "Multiple button assignment boundaries and deterministic order");
        draftPlan.clear();
        check(validatedPlan.size() == 2, "Armed plan independent of draft edits");
        boolean duplicateRejected = false;
        try { ClickAssignmentPlan.validate(java.util.Map.of(1, "key.map", 32, "key.map"), 32); }
        catch (IllegalArgumentException e) { duplicateRejected = true; }
        check(duplicateRejected, "Reject duplicate target mapping");
        boolean rangeRejected = false;
        try { ClickAssignmentPlan.validate(java.util.Map.of(32, "key.map"), 8); }
        catch (IllegalArgumentException e) { rangeRejected = true; }
        check(rangeRejected, "Reject unavailable button");
        var gateA = new NeutralPressGate();
        var gateB = new NeutralPressGate();
        gateA.sample(true, false); gateB.sample(true, false);
        check(gateA.sample(true, true) && gateB.sample(true, true) &&
            !gateA.sample(true, true) && !gateB.sample(true, true),
            "Independent simultaneous rising edges do not repeat");
        var holdGate = new NeutralHoldGate();
        check(!holdGate.sample(true, true), "Held input at arm is suppressed");
        check(!holdGate.sample(true, false) && holdGate.sample(true, true) &&
            holdGate.sample(true, true), "Held input stays active across ticks");
        check(!holdGate.sample(true, false), "Release clears held input");
        holdGate.sample(true, true);
        check(!holdGate.sample(false, true) && !holdGate.sample(true, true),
            "Context loss requires fresh release");
        holdGate.sample(true, false);
        check(holdGate.sample(true, true), "Held input resumes after new neutral");
        holdGate.reset();
        check(!holdGate.sample(true, true), "Reset suppresses held input");
        var storeDir = java.nio.file.Files.createTempDirectory("g13-bindings-smoke");
        try {
            var id1 = new JoystickObservation.Identity(1, "vJoy Device", "test-guid", 32, 9, 0);
            var id2 = new JoystickObservation.Identity(7, "vJoy Device", "test-guid", 32, 9, 0);
            var other = new JoystickObservation.Identity(1, "Other", "test-guid", 32, 9, 0);
            var store = new JoystickBindingStore(storeDir, id1);
            var moved = new JoystickBindingStore(storeDir, id2);
            check(store.load().isEmpty(), "Missing binding file loads empty");
            var autoPlan = java.util.Map.of(1, ClickAssignmentPlan.Assignment.auto("key.inventory"),
                32, ClickAssignmentPlan.Assignment.auto("key.drop"), 5, ClickAssignmentPlan.Assignment.auto("key.jump"));
            store.save(autoPlan);
            var oldName = store.path().resolveSibling(store.fingerprint() + ".txt");
            java.nio.file.Files.move(store.path(), oldName);
            check(store.load().equals(autoPlan), "Hash-only legacy file still loads");
            store.save(autoPlan);
            check(java.nio.file.Files.exists(store.path()) && !java.nio.file.Files.exists(oldName) &&
                store.path().getFileName().toString().startsWith("vjoy-device-"), "Legacy file migrates to readable name on save");
            try (var backups = java.nio.file.Files.list(store.path().getParent())) {
                check(backups.anyMatch(path -> path.getFileName().toString().startsWith("vjoy-device-") &&
                    path.getFileName().toString().endsWith(".bak")), "Readable original backup retained");
            }
            check(moved.path().equals(store.path()) && moved.load().equals(autoPlan),
                "Binding roundtrip ignores temporary slot; v1 loads Auto");
            String legacyText = java.nio.file.Files.readString(store.path());
            check(legacyText.startsWith("g13reborn-joystick-bindings-v1\n"), "Auto-only plan stays v1");
            var modesPlan = java.util.Map.of(1, ClickAssignmentPlan.Assignment.auto("key.inventory"),
                32, new ClickAssignmentPlan.Assignment("key.drop", ClickAssignmentPlan.Mode.CLICK),
                5, new ClickAssignmentPlan.Assignment("key.jump", ClickAssignmentPlan.Mode.HOLD));
            store.save(modesPlan);
            check(moved.load().equals(modesPlan), "All three modes survive v2 roundtrip");
            check(java.nio.file.Files.readString(store.path()).startsWith("g13reborn-joystick-bindings-v2\n"),
                "Explicit modes use v2");
            java.nio.file.Files.writeString(store.path(), java.nio.file.Files.readString(store.path()).replace("\tHOLD\n", "\tINVALID\n"));
            boolean invalidMode = false;
            try { store.load(); } catch (java.io.IOException e) { invalidMode = true; }
            check(invalidMode, "Unknown persisted mode rejected");
            java.nio.file.Files.writeString(store.path(), legacyText);
            check(store.load().equals(autoPlan), "Original v1 plan remains readable");
            check(new JoystickBindingStore(storeDir, other).load().isEmpty(), "Different model isolated");
            String savedText = java.nio.file.Files.readString(store.path());
            check(!savedText.contains("armed"), "No runtime arm state saved");
            store.save(java.util.Map.of());
            check(store.load().isEmpty(), "Explicitly clearing saved bindings");
            java.nio.file.Files.writeString(store.path(), "corrupt");
            boolean badFile = false;
            try { store.save(java.util.Map.of(1, ClickAssignmentPlan.Assignment.auto("key.inventory"))); }
            catch (java.io.IOException e) { badFile = true; }
            check(badFile && java.nio.file.Files.readString(store.path()).equals("corrupt"),
                "Corrupt file preserved on save");
            java.nio.file.Files.writeString(store.path(), savedText + "1\tkey.other\n");
            boolean duplicateFile = false;
            try { store.load(); } catch (java.io.IOException e) { duplicateFile = true; }
            check(duplicateFile, "Duplicate button file rejected");
        } finally {
            try (var files = java.nio.file.Files.walk(storeDir)) {
                for (var path : files.sorted(java.util.Comparator.reverseOrder()).toList())
                    java.nio.file.Files.deleteIfExists(path);
            }
        }
        check(!LiveJoystickEditGate.allows(false, true, true, false, false, false, true),
            "No pairing denies all live edits");
        check(LiveJoystickEditGate.allows(true, false, true, false, false, false, false),
            "Legacy menu permission retained");
        check(LiveJoystickEditGate.allows(true, true, false, false, false, false, false),
            "Session permission persists outside config screen");
        check(!LiveJoystickEditGate.allows(true, true, true, false, true, false, true),
            "Connecting state denied");
        check(!LiveJoystickEditGate.allows(true, false, true, true, true, true, true),
            "Screen-only grant cannot edit connected world");
        check(!LiveJoystickEditGate.allows(true, true, true, true, true, false, true),
            "Incomplete world denied");
        check(!LiveJoystickEditGate.allows(true, true, false, true, true, true, false),
            "Focused gameplay denies live edit");
        check(LiveJoystickEditGate.allows(true, true, false, true, true, true, true),
            "Explicit grant permits suspended connected-world edit");
        check(!LiveJoystickEditGate.allows(true, true, false, true, false, true, true),
            "Missing connection denied even with world flag");
        var ledger = new DropLedger();
        var pos = new DropLedger.Position("world", "minecraft:overworld", 1, 2, 3, 123);
        ledger.add(pos, "minecraft:stone", "Stone", 1, "held");
        check(!ledger.read("", 0).allowed() && ledger.read("", 0).drops().isEmpty(), "Telemetry denied by default");
        ledger.grant();
        ledger.position(pos);
        for (int i=0;i<257;i++) ledger.add(pos, "minecraft:stone", "Stone", 1, "held");
        var batch = ledger.read("",0);
        check(batch.gap() && batch.drops().size()==256 && batch.latest()==257 &&
            batch.drops().getFirst().sequence()==2, "Bounded telemetry and gap detection");
        check(ledger.read(batch.stream(),257).drops().isEmpty(), "Cursor avoids repeat delivery");
        check(ledger.read(batch.stream(),256).drops().size()==1, "Retry is non-destructive");
        ledger.revoke();
        check(!ledger.read(batch.stream(),257).allowed() && ledger.read(batch.stream(),257).position()==null,
            "Revocation clears telemetry");
        ledger.grant();
        check(!ledger.read("",0).stream().equals(batch.stream()), "New consent rotates stream");
        var telemetryCalls = new AtomicInteger();
        try (var telemetry = new LocalActionServer(() -> CompletableFuture.completedFuture(new byte[0]),
                null, null, null, (stream, after) -> {
                    telemetryCalls.incrementAndGet();
                    check(stream.isEmpty() && after==7, "Telemetry route cursor");
                    return "{}".getBytes(StandardCharsets.UTF_8);
                })) {
            check(request(telemetry, "GET /v1/drop-telemetry?stream=&after=7", "bad", "", true).startsWith("HTTP/1.1 401"),
                "Telemetry authentication required");
            check(request(telemetry, "GET /v1/drop-telemetry?stream=&after=7", telemetry.token(), "Origin: http://example.invalid\r\n", true).startsWith("HTTP/1.1 403"),
                "Telemetry browser origin rejected");
            check(request(telemetry, "GET /v1/drop-telemetry?stream=&after=7", telemetry.token(), "", true).startsWith("HTTP/1.1 200") &&
                telemetryCalls.get()==1, "Authenticated telemetry reaches handler");
        }
        var calls = new AtomicInteger();
        String oldToken;
        try (var server = new LocalActionServer(() -> {
            calls.incrementAndGet();
            return CompletableFuture.completedFuture("{\"protocol\":1}".getBytes(StandardCharsets.UTF_8));
        })) {
            oldToken = server.token();
            check(server.port() >= 1024 && oldToken.matches("[0-9a-f]{64}"), "Generated port and token");
            check(request(server, "GET", oldToken, "").startsWith("HTTP/1.1 200"), "Authenticated read");
            check(request(server, "GET", "bad", "").startsWith("HTTP/1.1 401"), "Invalid token rejected");
            check(request(server, "GET", oldToken, "Origin: http://example.invalid\r\n").startsWith("HTTP/1.1 403"), "Browser origin rejected");
            check(request(server, "GET", oldToken, "Host: another.invalid\r\n").startsWith("HTTP/1.1 400"), "Duplicate header rejected");
            check(request(server, "POST", oldToken, "").startsWith("HTTP/1.1 404"), "Mutation method rejected");
            check(request(server, "GET", oldToken, "Content-Length: 1\r\n").startsWith("HTTP/1.1 403"), "Request body rejected");
            check(calls.get() == 1, "Only authorized read reaches snapshot provider");
            server.close();
            check(!server.running(), "Explicit stop closes listener");
        }
        String sharedRow = "key.other\tkey.keyboard.f13\t\tin_game";
        String digest = RebindRequest.digest(java.util.List.of(sharedRow));
        String basic = "key.inventory\nkey.keyboard.e\nkey.keyboard.f13";
        var legacy = RebindRequest.parse(basic.getBytes(StandardCharsets.UTF_8));
        var confirmed = RebindRequest.parse((basic + "\n" + digest).getBytes(StandardCharsets.UTF_8));
        check(legacy.permits(java.util.List.of()) && !legacy.permits(java.util.List.of(sharedRow)),
            "Legacy clients cannot bypass shared-key restriction");
        check(confirmed.permits(java.util.List.of(sharedRow)) && !confirmed.permits(java.util.List.of()) &&
            !confirmed.permits(java.util.List.of(sharedRow, "another")),
            "Reviewed conflict set matches exactly; changed set rejected");
        check(RebindRequest.digest(java.util.List.of()).equals(
            "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855"),
            "Known SHA-256 canonical empty digest");
        var rebindCalls = new AtomicInteger();
        try (var editable = new LocalActionServer(() -> CompletableFuture.completedFuture(new byte[0]), (session, bytes) -> {
            rebindCalls.incrementAndGet();
            try { RebindRequest.parse(bytes); return CompletableFuture.completedFuture(200); }
            catch (IllegalArgumentException e) { return CompletableFuture.completedFuture(400); }
        })) {
            String valid = "key.inventory\nkey.keyboard.e\nkey.keyboard.f13";
            check(post(editable, "bad", valid).startsWith("HTTP/1.1 401"), "Unauthenticated edit rejected");
            check(post(editable, editable.token(), valid).startsWith("HTTP/1.1 200"), "Authenticated rebind route");
            check(post(editable, editable.token(), "key.inventory\nkey.keyboard.e\nkey.mouse.left").startsWith("HTTP/1.1 400"), "Unsupported input rejected");
            check(post(editable, editable.token(), valid + "\nextra").startsWith("HTTP/1.1 400"), "Extra fields rejected");
            check(post(editable, editable.token(), valid + "\n" + digest).startsWith("HTTP/1.1 200"),
                "Four-field confirmed request accepted");
            check(rebindCalls.get() == 4, "Unauthorized edit never reaches handler");
        }
        try (var restarted = new LocalActionServer(() -> new CompletableFuture<>())) {
            check(!oldToken.equals(restarted.token()), "Token rotates");
            check(request(restarted, "GET", oldToken, "").startsWith("HTTP/1.1 401"), "Old token invalid");
            check(request(restarted, "GET", restarted.token(), "").startsWith("HTTP/1.1 503"), "Snapshot deadline");
        }
    }
    private static String post(LocalActionServer server, String token, String body) throws IOException {
        try (var socket = new Socket("127.0.0.1", server.port())) {
            socket.setSoTimeout(6000);
            byte[] bytes = body.getBytes(StandardCharsets.UTF_8);
            socket.getOutputStream().write(("POST /v1/rebind HTTP/1.1\r\nHost: 127.0.0.1:" + server.port() +
                "\r\nAuthorization: Bearer " + token + "\r\nContent-Type: text/plain; charset=utf-8\r\nContent-Length: " +
                bytes.length + "\r\n\r\n").getBytes(StandardCharsets.US_ASCII));
            socket.getOutputStream().write(bytes);
            return new String(socket.getInputStream().readAllBytes(), StandardCharsets.UTF_8);
        }
    }
    private static String request(LocalActionServer server, String method, String token, String extra) throws IOException {
        return request(server, method + " /v1/actions", token, extra, true);
    }
    private static String request(LocalActionServer server, String route, String token, String extra, boolean raw) throws IOException {
        try (var socket = new Socket("127.0.0.1", server.port())) {
            socket.setSoTimeout(6000);
            socket.getOutputStream().write((route + " HTTP/1.1\r\nHost: 127.0.0.1:" + server.port() +
                "\r\nAuthorization: Bearer " + token + "\r\n" + extra + "\r\n").getBytes(StandardCharsets.US_ASCII));
            return new String(socket.getInputStream().readAllBytes(), StandardCharsets.UTF_8);
        }
    }
    private static void check(boolean ok, String label) {
        if (!ok) throw new AssertionError(label);
        System.out.println("PASS: " + label);
    }
}
