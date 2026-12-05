package io.github.waynefrancis.g13companion;

import com.google.gson.*;
import net.minecraft.client.Minecraft;
import org.lwjgl.glfw.GLFW;
import java.io.IOException;
import java.nio.charset.StandardCharsets;
import java.util.*;

final class LiveJoystickBindings {
    private record Device(JoystickObservation.Identity identity, JoystickBindingStore store) {}
    private static List<Device> devices(Minecraft mc) {
        var result = new ArrayList<Device>();
        for (int slot = GLFW.GLFW_JOYSTICK_1; slot <= GLFW.GLFW_JOYSTICK_LAST; slot++) {
            if (!GLFW.glfwJoystickPresent(slot)) continue;
            String name = GLFW.glfwGetJoystickName(slot), guid = GLFW.glfwGetJoystickGUID(slot);
            var buttons = GLFW.glfwGetJoystickButtons(slot);
            int count = buttons == null ? 0 : buttons.remaining();
            var axes = GLFW.glfwGetJoystickAxes(slot);
            int axisCount = axes == null ? 0 : axes.remaining();
            var hats = GLFW.glfwGetJoystickHats(slot);
            int hatCount = hats == null ? 0 : hats.remaining();
            if (name == null || guid == null || count == 0 || !GLFW.glfwJoystickPresent(slot)) continue;
            var id = new JoystickObservation.Identity(slot, name, guid, count, axisCount, hatCount);
            if (InventoryButtonTrial.uniqueSlot(id) != slot) continue;
            try { result.add(new Device(id, new JoystickBindingStore(mc.gameDirectory.toPath(), id))); }
            catch (IllegalArgumentException ignored) {}
        }
        return result;
    }

    static JsonArray snapshot(Minecraft mc, MultiClickTrial trial) {
        var result = new JsonArray();
        for (Device d : devices(mc)) {
            var row = new JsonObject();
            row.addProperty("id", d.store.fingerprint());
            row.addProperty("name", d.identity.name());
            row.addProperty("path", d.store.path().toAbsolutePath().toString());
            try {
                byte[] bytes = d.store.encode(d.store.load());
                row.addProperty("revision", JoystickBindingStore.digest(bytes));
                row.addProperty("content", Base64.getEncoder().encodeToString(bytes));
                row.addProperty("activeRevision", trial.activeRevision(d.identity));
            } catch (IOException | RuntimeException e) {
                row.addProperty("error", "Saved bindings unreadable; original retained.");
            }
            result.add(row);
        }
        return result;
    }

    // Managed commands may run in focused gameplay, but only with an explicit
    // pairing-session grant. They never replace a manual arm or write a plan.
    static int manage(Minecraft mc, InventoryButtonTrial controller, String command) throws IOException {
        var trial = controller.multi();
        var lease = trial.managed();
        if (command.equals("managed-disarm")) {
            if (lease.managed()) controller.cancel("Managed input explicitly disarmed.");
            else lease.revoke();
            return 200;
        }
        if (!lease.granted()) return 403;
        if (command.equals("managed-suspend")) {
            if (lease.managed()) trial.suspendManaged();
            return 200;
        }
        var request = ManagedActivationLease.parseRun(command);
        if (request == null) return 400;
        if (!mc.isWindowActive() || mc.level == null || mc.player == null || mc.getConnection() == null)
            return 409;
        if (lease.managed()) return trial.renewManaged(mc, request) ? 200 : 409;
        if (!lease.canStart() || controller.armed()) return 409;
        for (Device d : devices(mc)) {
            if (!d.store.fingerprint().equals(request.device()) ||
                !d.identity.name().equals("vJoy Device") || (request.analog() && d.identity.axes() < 2)) continue;
            var plan = d.store.load();
            if (plan.isEmpty() || !JoystickBindingStore.digest(d.store.encode(plan)).equals(request.revision())) return 409;
            if (!controller.armSaved(mc, d.identity, plan)) return 409;
            trial.setAnalogEnabled(request.analog());
            if (!lease.start(request, System.nanoTime())) {
                controller.cancel("Managed authorization unavailable.");
                return 409;
            }
            return 200;
        }
        return 409;
    }

    // Activation is intentionally read-only with respect to the binding store.
    // Only the explicit save route may modify persisted assignments.
    static int activate(Minecraft mc, InventoryButtonTrial controller, byte[] body) throws IOException {
        String command = new String(body, StandardCharsets.US_ASCII);
        if (command.equals("disarm")) {
            controller.cancel("Disarmed from G13Reborn.");
            return 200;
        }
        AnalogArmRequest request = AnalogArmRequest.parse(command);
        if (request == null) return 400;
        if (controller.armed()) return 409;
        for (Device d : devices(mc)) {
            if (!d.store.fingerprint().equals(request.device())) continue;
            var plan = d.store.load();
            if (plan.isEmpty() || !JoystickBindingStore.digest(d.store.encode(plan)).equals(request.revision())) return 409;
            if (request.analog() && (!d.identity.name().equals("vJoy Device") || d.identity.axes() < 2)) return 409;
            if (!controller.armSaved(mc, d.identity, plan)) return 409;
            controller.multi().managed().revoke();
            controller.multi().setAnalogEnabled(request.analog());
            return 200;
        }
        return 409;
    }

    static int save(Minecraft mc, MultiClickTrial trial, byte[] body) throws IOException {
        if (body.length < 130 || body[64] != '\n' || body[129] != '\n') return 400;
        String id = new String(body, 0, 64, StandardCharsets.US_ASCII);
        String revision = new String(body, 65, 64, StandardCharsets.US_ASCII);
        if (!id.matches("[0-9a-f]{64}") || !revision.matches("[0-9a-f]{64}")) return 400;
        Device selected = null;
        for (Device d : devices(mc)) if (d.store.fingerprint().equals(id)) {
            if (selected != null) return 409;
            selected = d;
        }
        if (selected == null) return 409;
        var store = selected.store;
        var existing = store.load();
        if (!JoystickBindingStore.digest(store.encode(existing)).equals(revision)) return 409;
        NavigableMap<Integer, ClickAssignmentPlan.Assignment> proposed;
        try { proposed = store.decode(Arrays.copyOfRange(body, 130, body.length)); }
        catch (IOException | IllegalArgumentException e) { return 400; }
        for (var entry : proposed.entrySet()) {
            if (Objects.equals(existing.get(entry.getKey()), entry.getValue())) continue;
            if (!InventoryButtonTrial.supportedMapping(InventoryButtonTrial.findUnique(mc, entry.getValue().id()))) return 409;
        }
        if (trial.armed()) return trial.saveAndReplace(mc, selected.identity, store, proposed);
        store.save(proposed);
        return 200;
    }
}
