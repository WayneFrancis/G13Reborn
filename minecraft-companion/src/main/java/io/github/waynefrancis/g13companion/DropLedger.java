package io.github.waynefrancis.g13companion;

import java.util.*;

/** Bounded sequence journal. Read copies contain no mutable game objects. */
final class DropLedger {
    static final int CAPACITY = 256;
    record Position(String world, String dimension, double x, double y, double z, long sampledAt) {}
    record Drop(long sequence, long time, Position position, String item, String name, int count, String source) {}
    record Batch(boolean allowed, String stream, long latest, boolean gap, Position position, List<Drop> drops) {}
    private final ArrayDeque<Drop> events = new ArrayDeque<>();
    private String stream = UUID.randomUUID().toString();
    private boolean allowed;
    private long latest;
    private Position position;

    synchronized boolean allowed() { return allowed; }
    synchronized void grant() { reset(); allowed = true; }
    synchronized void revoke() { reset(); allowed = false; }
    private void reset() {
        events.clear(); latest = 0; position = null; stream = UUID.randomUUID().toString();
    }
    synchronized void position(Position sample) { if (allowed) position = sample; }
    synchronized void add(Position at, String item, String name, int count, String source) {
        if (!allowed || at == null || count <= 0) return;
        if (events.size() == CAPACITY) events.removeFirst();
        events.addLast(new Drop(++latest, at.sampledAt(), at, item, name, count, source));
    }
    synchronized Batch read(String requestedStream, long after) {
        if (!allowed) return new Batch(false, stream, 0, false, null, List.of());
        long cursor = stream.equals(requestedStream) && after <= latest ? after : 0;
        long first = events.isEmpty() ? latest + 1 : events.getFirst().sequence();
        return new Batch(true, stream, latest, cursor < first - 1, position,
            events.stream().filter(e -> e.sequence() > cursor).toList());
    }
}
