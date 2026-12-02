package io.github.waynefrancis.g13companion;

import java.util.*;

/** Immutable one-to-one raw button / action ID plan, independent of Minecraft. */
final class ClickAssignmentPlan {
    static final int MAX_BUTTONS = 32;

    static NavigableMap<Integer, String> validate(Map<Integer, String> assignments, int available) {
        int limit = Math.min(MAX_BUTTONS, available);
        if (assignments.isEmpty() || assignments.size() > limit)
            throw new IllegalArgumentException("Choose at least one supported button assignment.");
        var result = new TreeMap<Integer, String>();
        var ids = new HashSet<String>();
        for (var e : assignments.entrySet()) {
            Integer button = e.getKey();
            String id = e.getValue();
            if (button == null || button < 1 || button > limit ||
                id == null || id.isBlank() || id.length() > 512 ||
                id.chars().anyMatch(Character::isISOControl))
                throw new IllegalArgumentException("Invalid raw button or action ID.");
            if (!ids.add(id)) throw new IllegalArgumentException("An action may be assigned only once in this trial.");
            result.put(button, id);
        }
        return Collections.unmodifiableNavigableMap(result);
    }
}
