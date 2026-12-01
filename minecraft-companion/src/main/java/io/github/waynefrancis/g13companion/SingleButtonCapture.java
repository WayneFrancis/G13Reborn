package io.github.waynefrancis.g13companion;

import java.util.BitSet;

/** Require all buttons released before accepting exactly one held raw position. */
final class SingleButtonCapture {
    private boolean ready;
    int sample(BitSet down) {
        if (down.isEmpty()) { ready = true; return 0; }
        if (!ready || down.cardinality() != 1) { ready = false; return 0; }
        ready = false;
        return down.nextSetBit(0) + 1;
    }
    void reset() { ready = false; }
}
