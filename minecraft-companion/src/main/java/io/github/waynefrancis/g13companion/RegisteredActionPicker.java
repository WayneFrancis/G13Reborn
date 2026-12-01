package io.github.waynefrancis.g13companion;

import net.minecraft.client.KeyMapping;
import net.minecraft.client.gui.GuiGraphics;
import net.minecraft.client.gui.components.Button;
import net.minecraft.client.gui.components.EditBox;
import net.minecraft.client.gui.screens.Screen;
import net.minecraft.client.resources.language.I18n;
import net.minecraft.network.chat.Component;
import java.util.*;
import java.util.function.Consumer;

/** Search the actual registered mappings. Choosing an action never arms it. */
final class RegisteredActionPicker extends Screen {
    private record Entry(String id, String label, String category, String input) {}
    private final Screen parent;
    private final Consumer<String> select;
    private List<Entry> all = List.of(), filtered = List.of();
    private final List<Button> rows = new ArrayList<>();
    private EditBox search;
    private Button previous, next, choose;
    private int page;
    private Entry selected;
    private String term = "";

    RegisteredActionPicker(Screen parent, Consumer<String> select) {
        super(Component.literal("Choose registered click action"));
        this.parent = parent;
        this.select = select;
    }

    @Override protected void init() {
        var counts = new HashMap<String, Integer>();
        for (KeyMapping mapping : minecraft.options.keyMappings)
            counts.merge(mapping.getName(), 1, Integer::sum);
        var entries = new ArrayList<Entry>();
        for (KeyMapping mapping : minecraft.options.keyMappings) {
            if (counts.get(mapping.getName()) != 1 || !InventoryButtonTrial.supportedMapping(mapping)) continue;
            entries.add(new Entry(mapping.getName(), I18n.get(mapping.getName()), I18n.get(mapping.getCategory()),
                mapping.isUnbound() ? "(unbound)" : mapping.getKey().getName()));
        }
        entries.sort(Comparator.comparing(Entry::category, String.CASE_INSENSITIVE_ORDER)
            .thenComparing(Entry::label, String.CASE_INSENSITIVE_ORDER).thenComparing(Entry::id));
        all = List.copyOf(entries);
        int x = 12, w = Math.max(40, width - 24);
        search = new EditBox(font, x, 40, w, 20, Component.literal("Search actions"));
        search.setMaxLength(160);
        search.setValue(term);
        addRenderableWidget(search);
        rows.clear();
        int count = Math.max(1, Math.min(12, (height - 138) / 22));
        for (int i = 0; i < count; i++) {
            final int index = i;
            rows.add(addRenderableWidget(Button.builder(Component.empty(), b -> {
                int row = page * rows.size() + index;
                if (row < filtered.size()) { selected = filtered.get(row); updateRows(); }
            }).bounds(x, 64 + i * 22, w, 20).build()));
        }
        int center = width / 2;
        previous = addRenderableWidget(Button.builder(Component.literal("Previous"), b -> {
            page--; updateRows();
        }).bounds(center - 144, height - 48, 70, 20).build());
        next = addRenderableWidget(Button.builder(Component.literal("Next"), b -> {
            page++; updateRows();
        }).bounds(center - 72, height - 48, 70, 20).build());
        choose = addRenderableWidget(Button.builder(Component.literal("Select action"), b -> {
            if (selected != null) { select.accept(selected.id()); onClose(); }
        }).bounds(center + 2, height - 48, 100, 20).build());
        addRenderableWidget(Button.builder(Component.literal("Cancel"), b -> onClose())
            .bounds(center + 104, height - 48, 58, 20).build());
        search.setResponder(value -> {
            term = value;
            page = 0;
            selected = null;
            filter();
        });
        filter();
    }

    private void filter() {
        String q = term.trim().toLowerCase(Locale.ROOT);
        filtered = all.stream().filter(e ->
            (e.id() + " " + e.label() + " " + e.category() + " " + e.input()).toLowerCase(Locale.ROOT).contains(q)).toList();
        updateRows();
    }

    private void updateRows() {
        int pages = Math.max(1, (filtered.size() + rows.size() - 1) / rows.size());
        page = Math.max(0, Math.min(page, pages - 1));
        for (int i = 0; i < rows.size(); i++) {
            int index = page * rows.size() + i;
            Button row = rows.get(i);
            row.visible = row.active = index < filtered.size();
            if (!row.visible) continue;
            Entry e = filtered.get(index);
            String label = (e.equals(selected) ? "> " : "") + e.category() + " | " + e.label() + " | " + e.input();
            row.setMessage(Component.literal(font.plainSubstrByWidth(label, Math.max(1, width - 38))));
        }
        previous.active = page > 0;
        next.active = page + 1 < pages;
        choose.active = selected != null && filtered.contains(selected);
    }

    private void line(GuiGraphics g, String text, int y) {
        g.drawString(font, font.plainSubstrByWidth(text, Math.max(1, width - 24)), 12, y, 0xffffff);
    }

    @Override public void render(GuiGraphics g, int mx, int my, float partial) {
        super.render(g, mx, my, partial);
        g.drawCenteredString(font, title, width / 2, 8, 0xffffff);
        line(g, "Click-only, unmodified gameplay/universal mappings. Choose a harmless action.", 21);
        line(g, filtered.size() + " matches / " + all.size() + " eligible | Page " + (page + 1), height - 73);
        line(g, selected == null ? "Select a row to review its ID." : "Selected: " + selected.id(), height - 61);
        line(g, "Selection alone does not arm the trial.", height - 20);
    }

    @Override public void onClose() { minecraft.setScreen(parent); }
}
