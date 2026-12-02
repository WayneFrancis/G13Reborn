package io.github.waynefrancis.g13companion;

/** Pure permission predicate. A legacy screen grant remains menu-only.
 * Session grant is separate from keyboard edits and requires a ready world. */
final class LiveJoystickEditGate {
    static boolean allows(boolean pairing, boolean grant, boolean screenGrant,
                          boolean level, boolean connection, boolean readyWorld,
                          boolean suspendedInput) {
        if (!pairing) return false;
        if (!level) return !connection && (grant || screenGrant);
        return grant && connection && readyWorld && suspendedInput;
    }
}
