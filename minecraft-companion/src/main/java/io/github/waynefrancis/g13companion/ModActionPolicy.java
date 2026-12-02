package io.github.waynefrancis.g13companion;

import java.util.Set;

/** Explicit compatibility allowlist. Unknown mod actions retain ordinary dispatch. */
public final class ModActionPolicy {
    private static final Set<String> HOLD = Set.of(
        "keybind.ironjetpacks.ascend", "keybind.ironjetpacks.descend");
    private static final Set<String> EVENT = Set.of(
        "keybind.ironjetpacks.engine", "keybind.ironjetpacks.hover",
        "keybind.ironjetpacks.hud", "keybind.ironjetpacks.increment_throttle",
        "keybind.ironjetpacks.decrement_throttle");

    private ModActionPolicy() {}
    public static boolean autoHold(String id) { return HOLD.contains(id); }
    static boolean eventClick(String id) { return EVENT.contains(id); }
    static Set<String> eventIds() { return EVENT; }
}
