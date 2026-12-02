package io.github.waynefrancis.g13companion;

/** A held state is eligible only after a neutral sample in the active context. */
final class NeutralHoldGate {
    private boolean ready;
    boolean sample(boolean eligible, boolean down) {
        if (!eligible) { ready = false; return false; }
        if (!down) { ready = true; return false; }
        return ready;
    }
    void reset() { ready = false; }
}
