package io.github.waynefrancis.g13companion;

import java.nio.ByteBuffer;
import java.nio.charset.*;

/** Strict three-line v1 request: action ID, expected input, replacement input. */
record RebindRequest(String id, String expected, String replacement) {
    static RebindRequest parse(byte[] bytes) {
        if (bytes.length == 0 || bytes.length > 4096) throw new IllegalArgumentException("Length");
        final String text;
        try {
            text = StandardCharsets.UTF_8.newDecoder().decode(ByteBuffer.wrap(bytes)).toString();
        } catch (CharacterCodingException e) { throw new IllegalArgumentException("UTF-8", e); }
        String[] parts = text.split("\n", -1);
        if (parts.length != 3 || parts[0].isBlank() || parts[0].length() > 512 ||
            parts[0].chars().anyMatch(Character::isISOControl) ||
            !supported(parts[1]) || !supported(parts[2]) || parts[1].equals(parts[2]))
            throw new IllegalArgumentException("Invalid rebind");
        return new RebindRequest(parts[0], parts[1], parts[2]);
    }
    static boolean supported(String key) {
        return key.isEmpty() || key.matches("key\\.keyboard\\.([a-z0-9]|f([1-9]|1[0-9]|2[0-4])|space|tab|enter|escape|backspace|insert|delete|home|end|page\\.up|page\\.down|up|down|left|right)");
    }
}
