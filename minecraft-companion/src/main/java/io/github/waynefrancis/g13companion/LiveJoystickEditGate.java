package io.github.waynefrancis.g13companion;

/** Pure permission predicate. A legacy screen grant remains menu-only.
 * Session grant is separate from keyboard edits; never authorizes network worlds. */
final class LiveJoystickEditGate {
    static boolean allows(boolean pairing, boolean grant, boolean screenGrant,
                          boolean level, boolean connection, boolean privateWorld,
                          boolean suspendedInput) {
        if (!pairing) return false;
        if (!level) return !connection && (grant || screenGrant);
        return grant && privateWorld && suspendedInput;
    }
}
