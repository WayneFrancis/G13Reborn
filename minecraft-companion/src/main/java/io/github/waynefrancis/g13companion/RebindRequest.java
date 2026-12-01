package io.github.waynefrancis.g13companion;

import java.nio.ByteBuffer;
import java.nio.charset.*;
import java.security.MessageDigest;
import java.security.NoSuchAlgorithmException;
import java.util.*;

/** Three-line legacy request, or four lines including reviewed conflict digest. */
record RebindRequest(String id, String expected, String replacement, String conflictDigest) {
    static RebindRequest parse(byte[] bytes) {
        if (bytes.length == 0 || bytes.length > 4096) throw new IllegalArgumentException("Length");
        final String text;
        try {
            text = StandardCharsets.UTF_8.newDecoder().decode(ByteBuffer.wrap(bytes)).toString();
        } catch (CharacterCodingException e) { throw new IllegalArgumentException("UTF-8", e); }
        String[] parts = text.split("\n", -1);
        if ((parts.length != 3 && parts.length != 4) ||
            (parts.length == 4 && !parts[3].matches("[0-9a-f]{64}")) ||
            parts[0].isBlank() || parts[0].length() > 512 ||
            parts[0].chars().anyMatch(Character::isISOControl) ||
            !supported(parts[1]) || !supported(parts[2]) || parts[1].equals(parts[2]))
            throw new IllegalArgumentException("Invalid rebind");
        return new RebindRequest(parts[0], parts[1], parts[2], parts.length == 4 ? parts[3] : null);
    }
    // The digest is a stale-preview guard, not an authentication secret.
    // Both clients use ordinal UTF-16 sort and UTF-8 encoding of LF-joined
    // rows: stable ID TAB input TAB modifier TAB context.
    static String digest(Collection<String> rows) {
        try {
            var ordered = new ArrayList<>(rows);
            Collections.sort(ordered);
            return HexFormat.of().formatHex(MessageDigest.getInstance("SHA-256")
                .digest(String.join("\n", ordered).getBytes(StandardCharsets.UTF_8)));
        } catch (NoSuchAlgorithmException e) { throw new IllegalStateException(e); }
    }

    boolean permits(Collection<String> rows) {
        return conflictDigest == null ? rows.isEmpty() : conflictDigest.equals(digest(rows));
    }

    static boolean supported(String key) {
        return key.isEmpty() || key.matches("key\\.keyboard\\.([a-z0-9]|f([1-9]|1[0-9]|2[0-4])|space|tab|enter|escape|backspace|insert|delete|home|end|page\\.up|page\\.down|up|down|left|right)");
    }
}
