package io.github.waynefrancis.g13companion;

/** Game-thread-only session permission and renewable, monotonic input lease.
 * Grant is never persisted; expiry/suspension does not create an arm. */
final class ManagedActivationLease {
    static final long DURATION = 2_500_000_000L;
    private boolean granted, running;
    private AnalogArmRequest request;
    private long deadline;

    boolean granted() { return granted; }
    boolean managed() { return request != null; }
    void grant() { revoke(); granted = true; }
    boolean canStart() { return granted && !managed(); }
    boolean start(AnalogArmRequest next, long now) {
        if (!canStart() || next == null) return false;
        request = next;
        return renew(next, now);
    }
    boolean renew(AnalogArmRequest next, long now) {
        if (!granted || !managed() || !request.equals(next)) return false;
        deadline = now + DURATION;
        running = true;
        return true;
    }
    boolean active(long now) { return granted && managed() && running && deadline - now > 0; }
    void suspend() { running = false; }
    void revoke() { granted = running = false; request = null; deadline = 0; }

    static AnalogArmRequest parseRun(String command) {
        if (!command.startsWith("managed-run\n") ||
            !(command.endsWith("\nanalog=on") || command.endsWith("\nanalog=off"))) return null;
        return AnalogArmRequest.parse("arm" + command.substring("managed-run".length()));
    }
}
