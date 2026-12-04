package io.github.waynefrancis.g13companion;

/** Neutral-to-active gate and bounded proportional X/Y conversion. */
final class AnalogMovementGate {
    record Movement(float left, float forward) {}
    private static final Movement ZERO = new Movement(0, 0);
    private static final double CENTER = 0.03; // desktop already applies its configured deadzone
    private boolean neutral;
    boolean requiresNeutral() { return !neutral; }
    void reset() { neutral = false; }

    Movement sample(boolean eligible, float x, float y) {
        if (!eligible || !Float.isFinite(x) || !Float.isFinite(y) ||
            Math.abs(x) > 1.001f || Math.abs(y) > 1.001f) {
            reset();
            return ZERO;
        }
        double magnitude = Math.hypot(x, y);
        if (magnitude <= CENTER) { neutral = true; return ZERO; }
        if (!neutral) return ZERO;
        double scale = (Math.min(1, magnitude) - CENTER) / ((1 - CENTER) * magnitude);
        // GLFW positive X is right, positive Y down. Minecraft positive is left/forward.
        return new Movement((float)(-x * scale), (float)(-y * scale));
    }
}
