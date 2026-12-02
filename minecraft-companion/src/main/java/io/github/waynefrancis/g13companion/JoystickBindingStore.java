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
    private static final String HEADER = "g13reborn-joystick-bindings-v1";
    private static final int MAX_BYTES = 64 * 1024;
    private final Path file;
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
        try {
            String hash = HexFormat.of().formatHex(MessageDigest.getInstance("SHA-256")
                .digest(identity.getBytes(StandardCharsets.UTF_8)));
            file = gameDirectory.resolve("config").resolve("g13reborn-joystick-bindings").resolve(hash + ".txt");
        } catch (NoSuchAlgorithmException e) { throw new IllegalStateException(e); }
    }

    private static String field(String s) {
        if (s == null || s.isBlank() || s.equals("(unknown)") || s.length() > 256 ||
            s.chars().anyMatch(Character::isISOControl))
            throw new IllegalArgumentException("Missing or invalid joystick identity.");
        return s;
    }

    Path path() { return file; }

    NavigableMap<Integer, String> load() throws IOException {
        byte[] bytes;
        try (var in = Files.newInputStream(file)) { bytes = in.readNBytes(MAX_BYTES + 1); }
        catch (NoSuchFileException e) { return new TreeMap<>(); }
        if (bytes.length > MAX_BYTES) throw new IOException("Binding file exceeds size limit.");
        String text = StandardCharsets.UTF_8.newDecoder().decode(ByteBuffer.wrap(bytes)).toString();
        // Accept Windows line endings and an optional UTF-8 BOM.
        if (text.startsWith("\uFEFF")) text = text.substring(1);
        String[] lines = text.split("\\r?\\n", -1);
        if (lines.length < 2 || !HEADER.equals(lines[0]) || !identity.equals(lines[1]))
            throw new IOException("Unsupported format or different joystick identity.");
        var result = new TreeMap<Integer, String>();
        for (int i = 2; i < lines.length; i++) {
            if (i == lines.length - 1 && lines[i].isEmpty()) continue;
            String[] fields = lines[i].split("\\t", -1);
            if (fields.length != 2 || !fields[0].matches("[1-9][0-9]?"))
                throw new IOException("Invalid binding line " + (i + 1) + ".");
            int button = Integer.parseInt(fields[0]);
            if (result.putIfAbsent(button, fields[1]) != null)
                throw new IOException("Duplicate button " + button + ".");
        }
        try { return new TreeMap<>(validate(result)); }
        catch (IllegalArgumentException e) { throw new IOException("Invalid bindings: " + e.getMessage(), e); }
    }

    private NavigableMap<Integer, String> validate(Map<Integer, String> bindings) {
        return bindings.isEmpty() ? new TreeMap<>() : ClickAssignmentPlan.validate(bindings, buttons);
    }

    void save(Map<Integer, String> bindings) throws IOException {
        var plan = validate(bindings);
        // Never silently replace a corrupt or foreign-format file.
        load();
        StringBuilder out = new StringBuilder(HEADER).append('\n').append(identity).append('\n');
        for (var e : plan.entrySet()) out.append(e.getKey()).append('\t').append(e.getValue()).append('\n');
        byte[] bytes = out.toString().getBytes(StandardCharsets.UTF_8);
        if (bytes.length > MAX_BYTES) throw new IOException("Binding file exceeds size limit.");
        Files.createDirectories(file.getParent());
        Path temp = Files.createTempFile(file.getParent(), ".bindings-", ".tmp");
        try {
            Files.write(temp, bytes);
            // Fail rather than falling back to an in-place partial overwrite.
            Files.move(temp, file, StandardCopyOption.ATOMIC_MOVE, StandardCopyOption.REPLACE_EXISTING);
        } finally { Files.deleteIfExists(temp); }
    }
}
