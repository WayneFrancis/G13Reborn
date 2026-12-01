package io.github.waynefrancis.g13companion;

/** A screen-toggle trial may close only the exact screen instance observed
 * immediately after its own queued click. Never adopt a later replacement. */
final class OpenedScreenTracker<T> {
    private T opened;
    void remember(T screen) { opened = screen; }
    boolean owns(T current) { return opened != null && opened == current; }
    void observe(T current) { if (opened != current) opened = null; }
    void clear() { opened = null; }
}
