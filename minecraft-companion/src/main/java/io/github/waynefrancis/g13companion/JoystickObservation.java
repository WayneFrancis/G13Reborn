package io.github.waynefrancis.g13companion;

import java.util.*;

/** In-memory, screen-local observations. No dispatch or persistent identity. */
final class JoystickObservation {
    record Identity(int slot, String name, String guid, int buttons, int axes, int hats) {}
    private final Identity identity;
    private final BitSet held = new BitSet();
    private final BitSet seen = new BitSet();
    private final BitSet released = new BitSet();

    JoystickObservation(Identity identity) { this.identity = identity; }
    Identity identity() { return identity; }

    void sample(BitSet current) {
        if (current.length() > identity.buttons()) throw new IllegalArgumentException("Button index");
        BitSet up = (BitSet) held.clone();
        up.andNot(current);
        released.or(up);
        held.clear();
        held.or(current);
        seen.or(current);
    }

    BitSet held() { return (BitSet) held.clone(); }
    BitSet seen() { return (BitSet) seen.clone(); }
    BitSet released() { return (BitSet) released.clone(); }
    void reset() { held.clear(); seen.clear(); released.clear(); }

    static String numbers(BitSet bits) {
        if (bits.isEmpty()) return "none";
        StringJoiner values = new StringJoiner(", ");
        for (int i = bits.nextSetBit(0); i >= 0; i = bits.nextSetBit(i + 1))
            values.add(Integer.toString(i + 1));
        return values.toString();
    }
}
