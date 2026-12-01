package io.github.waynefrancis.g13companion;

/** A single deliberate rising edge after observing a released state.
 * Suspending, disconnecting or changing context requires a fresh neutral sample. */
final class NeutralPressGate {
    private boolean ready;

    boolean sample(boolean eligible, boolean down) {
        if (!eligible) { ready = false; return false; }
        if (!down) { ready = true; return false; }
        if (!ready) return false;
        ready = false;
        return true;
    }
    void reset() { ready = false; }
}
