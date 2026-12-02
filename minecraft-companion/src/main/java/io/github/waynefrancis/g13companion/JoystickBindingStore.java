package io.github.waynefrancis.g13companion;

import java.io.IOException;
import java.nio.ByteBuffer;
import java.nio.charset.StandardCharsets;
import java.nio.file.*;
import java.security.MessageDigest;
import java.security.NoSuchAlgorithmException;
import java.util.*;

/** Versioned, bounded, per-device-model bindings. Contains no arm/runtime state. */
final class JoystickBindingStore {
    private static final String V1 = "g13reborn-joystick-bindings-v1";
    private static final String V2 = "g13reborn-joystick-bindings-v2";
    private static final int MAX_BYTES = 64 * 1024;
    private final Path file, legacyFile;
    private final String fingerprint;
    private final String identity;
    private final int buttons;

    JoystickBindingStore(Path gameDirectory, JoystickObservation.Identity device) {
        String name = field(device.name()), guid = field(device.guid());
        if (device.buttons() < 1 || device.buttons() > 512 ||
            device.axes() < 0 || device.axes() > 64 || device.hats() < 0 || device.hats() > 64)
            throw new IllegalArgumentException("Invalid joystick layout.");
        buttons = device.buttons();
        // Slot is temporary. Name/GUID/layout describe a model, not a serial.
        identity = "device\t" + name + "\t" + guid + "\t" + buttons + "\t" +
            device.axes() + "\t" + device.hats();
        fingerprint = digest(identity.getBytes(StandardCharsets.UTF_8));
        String slug = name.toLowerCase(Locale.ROOT).replaceAll("[^a-z0-9]+", "-").replaceAll("^-|-$", "");
        if (slug.isEmpty()) slug = "joystick";
        if (slug.length() > 40) slug = slug.substring(0, 40);
        Path directory = gameDirectory.resolve("config").resolve("g13reborn-joystick-bindings");
        file = directory.resolve(slug + "-" + fingerprint.substring(0, 12) + ".txt");
        legacyFile = directory.resolve(fingerprint + ".txt");
    }

    private static String field(String s) {
        if (s == null || s.isBlank() || s.equals("(unknown)") || s.length() > 256 ||
            s.chars().anyMatch(Character::isISOControl))
            throw new IllegalArgumentException("Missing or invalid joystick identity.");
        return s;
    }

    Path path() { return file; }
    String fingerprint() { return fingerprint; }
    static String digest(byte[] bytes) {
        try { return HexFormat.of().formatHex(MessageDigest.getInstance("SHA-256").digest(bytes)); }
        catch (NoSuchAlgorithmException e) { throw new IllegalStateException(e); }
    }
    private Path source() { return Files.notExists(file) ? legacyFile : file; }

    NavigableMap<Integer, ClickAssignmentPlan.Assignment> load() throws IOException {
        byte[] bytes;
        try (var in = Files.newInputStream(source())) { bytes = in.readNBytes(MAX_BYTES + 1); }
        catch (NoSuchFileException e) { return new TreeMap<>(); }
        return decode(bytes);
    }

    NavigableMap<Integer, ClickAssignmentPlan.Assignment> decode(byte[] bytes) throws IOException {
        if (bytes.length > MAX_BYTES) throw new IOException("Binding file exceeds size limit.");
        String text = StandardCharsets.UTF_8.newDecoder().decode(ByteBuffer.wrap(bytes)).toString();
        // Accept Windows line endings and an optional UTF-8 BOM.
        if (text.startsWith("\uFEFF")) text = text.substring(1);
        String[] lines = text.split("\\r?\\n", -1);
        if (lines.length < 2 || !(V1.equals(lines[0]) || V2.equals(lines[0])) || !identity.equals(lines[1]))
            throw new IOException("Unsupported format or different joystick identity.");
        boolean legacy = V1.equals(lines[0]);
        var result = new TreeMap<Integer, ClickAssignmentPlan.Assignment>();
        for (int i = 2; i < lines.length; i++) {
            if (i == lines.length - 1 && lines[i].isEmpty()) continue;
            String[] fields = lines[i].split("\\t", -1);
            if (fields.length != (legacy ? 2 : 3) || !fields[0].matches("[1-9][0-9]?"))
                throw new IOException("Invalid binding line " + (i + 1) + ".");
            int button = Integer.parseInt(fields[0]);
            ClickAssignmentPlan.Mode mode;
            try { mode = legacy ? ClickAssignmentPlan.Mode.AUTO : ClickAssignmentPlan.Mode.valueOf(fields[2]); }
            catch (IllegalArgumentException e) { throw new IOException("Unknown input mode on line " + (i + 1), e); }
            if (result.putIfAbsent(button, new ClickAssignmentPlan.Assignment(fields[1], mode)) != null)
                throw new IOException("Duplicate button " + button + ".");
        }
        try { return new TreeMap<>(validate(result)); }
        catch (IllegalArgumentException e) { throw new IOException("Invalid bindings: " + e.getMessage(), e); }
    }

    private NavigableMap<Integer, ClickAssignmentPlan.Assignment> validate(Map<Integer, ClickAssignmentPlan.Assignment> bindings) {
        return bindings.isEmpty() ? new TreeMap<>() : ClickAssignmentPlan.validateAssignments(bindings, buttons);
    }

    byte[] encode(Map<Integer, ClickAssignmentPlan.Assignment> bindings) throws IOException {
        var plan = validate(bindings);
        // Keep the original v1 format for Auto-only plans, including empty plans.
        // Explicit overrides use v2. The device fingerprint and path never change.
        boolean legacy = plan.values().stream().allMatch(a -> a.mode() == ClickAssignmentPlan.Mode.AUTO);
        StringBuilder out = new StringBuilder(legacy ? V1 : V2).append('\n').append(identity).append('\n');
        for (var e : plan.entrySet()) {
            out.append(e.getKey()).append('\t').append(e.getValue().id());
            if (!legacy) out.append('\t').append(e.getValue().mode().name());
            out.append('\n');
        }
        byte[] bytes = out.toString().getBytes(StandardCharsets.UTF_8);
        if (bytes.length > MAX_BYTES) throw new IOException("Binding file exceeds size limit.");
        return bytes;
    }

    void save(Map<Integer, ClickAssignmentPlan.Assignment> bindings) throws IOException {
        byte[] bytes = encode(bindings);
        var original = load();
        Path source = source();
        if (source.equals(file) && Arrays.equals(encode(original), bytes)) return;
        Files.createDirectories(file.getParent());
        Path temp = Files.createTempFile(file.getParent(), ".bindings-", ".tmp");
        try {
            Files.write(temp, bytes);
            if (!Files.notExists(source)) {
                String stem = file.getFileName().toString().replaceFirst("\\.txt$", "");
                String stamp = java.time.Instant.now().toString().replace(":", "-");
                Files.copy(source, file.resolveSibling(stem + ".backup-" + stamp + "-" + UUID.randomUUID() + ".bak"));
            }
            Files.move(temp, file, StandardCopyOption.ATOMIC_MOVE, StandardCopyOption.REPLACE_EXISTING);
            if (!load().equals(bindings)) throw new IOException("Saved binding reread did not match.");
            if (source.equals(legacyFile)) Files.deleteIfExists(legacyFile);
        } finally { Files.deleteIfExists(temp); }
    }
}
