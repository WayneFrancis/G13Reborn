package io.github.waynefrancis.g13companion;

/** Explicit, version-compatible arm request. Legacy requests remain button-only. */
record AnalogArmRequest(String device, String revision, boolean analog) {
    static AnalogArmRequest parse(String command) {
        if (!command.matches("arm\\n[0-9a-f]{64}\\n[0-9a-f]{64}(\\nanalog=(on|off))?")) return null;
        String[] fields = command.split("\\n");
        return new AnalogArmRequest(fields[1], fields[2], fields.length == 4 && fields[3].equals("analog=on"));
    }
}
