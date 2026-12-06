package io.github.waynefrancis.g13companion.locator;

import java.io.*;
import java.nio.file.*;
import java.util.Properties;

/** Bounded, client-local settings. No game or renderer dependencies. */
public record LocatorSettings(int radius, int seconds, boolean throughWalls) {
    public static final LocatorSettings DEFAULT = new LocatorSettings(32, 60, false);
    public static final int MAX_RADIUS = 64;
    private static final int[] RADII = {16, 32, 48, 64};
    private static final int[] DURATIONS = {30, 60, 120, 300};

    public LocatorSettings {
        if (!allowed(RADII, radius) || !allowed(DURATIONS, seconds))
            throw new IllegalArgumentException("Unsupported locator settings");
    }

    private static boolean allowed(int[] values, int value) {
        for (int n : values) if (n == value) return true;
        return false;
    }

    private static int next(int[] values, int value) {
        for (int i = 0; i < values.length; i++)
            if (values[i] == value) return values[(i + 1) % values.length];
        throw new IllegalArgumentException("Unsupported locator setting");
    }

    public LocatorSettings nextRadius() { return new LocatorSettings(next(RADII, radius), seconds, throughWalls); }
    public LocatorSettings nextDuration() { return new LocatorSettings(radius, next(DURATIONS, seconds), throughWalls); }
    public LocatorSettings toggleWalls() { return new LocatorSettings(radius, seconds, !throughWalls); }
    public long lifetimeNanos() { return seconds * 1_000_000_000L; }

    public static LocatorSettings load(Path file) throws IOException {
        if (!Files.exists(file)) return DEFAULT;
        if (Files.size(file) > 8192) throw new IOException("Locator settings too large");
        Properties p = new Properties();
        try (Reader reader = Files.newBufferedReader(file)) { p.load(reader); }
        int radius = parse(p.getProperty("radius"), RADII, DEFAULT.radius);
        int seconds = parse(p.getProperty("seconds"), DURATIONS, DEFAULT.seconds);
        // Only the explicit true value opts into through-wall rendering.
        return new LocatorSettings(radius, seconds, "true".equals(p.getProperty("throughWalls")));
    }

    private static int parse(String text, int[] choices, int fallback) {
        try {
            int value = Integer.parseInt(text);
            return allowed(choices, value) ? value : fallback;
        } catch (NumberFormatException e) { return fallback; }
    }

    public void save(Path file) throws IOException {
        file = file.toAbsolutePath();
        Files.createDirectories(file.getParent());
        Path temp = Files.createTempFile(file.getParent(), "g13-locator-", ".tmp");
        try {
            Properties p = new Properties();
            p.setProperty("radius", Integer.toString(radius));
            p.setProperty("seconds", Integer.toString(seconds));
            p.setProperty("throughWalls", Boolean.toString(throughWalls));
            try (Writer writer = Files.newBufferedWriter(temp)) { p.store(writer, "G13Reborn client locator"); }
            try { Files.move(temp, file, StandardCopyOption.REPLACE_EXISTING, StandardCopyOption.ATOMIC_MOVE); }
            catch (AtomicMoveNotSupportedException e) { Files.move(temp, file, StandardCopyOption.REPLACE_EXISTING); }
        } finally { Files.deleteIfExists(temp); }
    }
}
