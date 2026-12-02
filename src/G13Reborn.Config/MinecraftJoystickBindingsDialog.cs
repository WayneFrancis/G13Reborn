using System.Diagnostics;

namespace G13Reborn.Config;

internal sealed class MinecraftJoystickBindingsDialog : Form
{
    private readonly CompanionSnapshot _snapshot;
    private JoystickBindingFile? _file;
    private readonly SortedDictionary<int, JoystickAssignment> _draft = new();
    private bool _rendering;
    private bool Dirty => _file != null && MinecraftJoystickBindings.Changes(_file, _draft).Count != 0;
    private readonly Label _status = new() { AutoSize = true, MaximumSize = new Size(900, 0) };
    private readonly TextBox _path = new() { Dock = DockStyle.Fill, ReadOnly = true };
    private readonly Button _reload = new() { Text = "Reload same file", AutoSize = true };
    private readonly Button _open = new() { Text = "Open saved bindings...", AutoSize = true };
    private readonly Button _choose = new() { Text = "Choose action...", AutoSize = true };
    private readonly Button _remove = new() { Text = "Remove assignment", AutoSize = true };
    private readonly Button _save = new() { Text = "Save bindings", AutoSize = true };
    private readonly ComboBox _mode = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 100 };
    private readonly DataGridView _grid = new() { Dock = DockStyle.Fill, ReadOnly = true,
        AllowUserToAddRows = false, AllowUserToDeleteRows = false, RowHeadersVisible = false,
        MultiSelect = false, SelectionMode = DataGridViewSelectionMode.FullRowSelect,
        AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill };

    internal MinecraftJoystickBindingsDialog(CompanionSnapshot snapshot)
    {
        _snapshot = snapshot;
        Text = "Minecraft joystick assignments — offline editor";
        StartPosition = FormStartPosition.CenterParent;
        Size = new Size(1000, 620);
        MinimumSize = new Size(730, 430);
        WindowPlacement.Attach(this, "minecraft-joystick");
        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5, Padding = new Padding(8) };
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        Controls.Add(root);
        root.Controls.Add(new Label { AutoSize = true, MaximumSize = new Size(900, 0),
            Text = $"Action list from last live snapshot: Minecraft {snapshot.MinecraftVersion}, companion {snapshot.CompanionVersion}.\r\n" +
                "Close Minecraft before saving. Select the saved file from the SAME instance. No changes to keyboard bindings or armed state." }, 0, 0);
        var bar = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = true };
        _mode.Items.AddRange(Enum.GetValues<JoystickInputMode>().Cast<object>().ToArray());
        bar.Controls.AddRange(new Control[] { _open, _reload, _choose, _remove, _mode, _save });
        root.Controls.Add(bar, 0, 1);
        root.Controls.Add(_path, 0, 2);
        root.Controls.Add(_status, 0, 3);
        foreach (string name in new[] { "Button", "Action", "Mode", "Action ID" })
            _grid.Columns.Add(name, name);
        _grid.Columns[0].FillWeight = 35;
        _grid.Columns[2].FillWeight = 45;
        foreach (DataGridViewColumn c in _grid.Columns) c.SortMode = DataGridViewColumnSortMode.NotSortable;
        root.Controls.Add(_grid, 0, 4);
        _open.Click += (_, _) => OpenFile();
        _reload.Click += (_, _) =>
        {
            if (_file != null && DiscardConfirmed()) LoadFile(_file.Path, SelectedButton() ?? 1);
        };
        _choose.Click += (_, _) => ChooseAction();
        _grid.CellDoubleClick += (_, e) => { if (e.RowIndex >= 0) ChooseAction(); };
        _remove.Click += (_, _) =>
        {
            if (SelectedButton() is int b && _draft.Remove(b))
            {
                Render(b);
                DraftStatus($"Button {b} removed.");
            }
        };
        _save.Click += (_, _) => SaveFile();
        _grid.SelectionChanged += (_, _) => { if (!_rendering) UpdateControls(); };
        _mode.SelectedIndexChanged += (_, _) =>
        {
            if (_rendering || SelectedButton() is not int b || !_draft.TryGetValue(b, out var old) ||
                _mode.SelectedItem is not JoystickInputMode mode || mode == old.Mode) return;
            _draft[b] = old with { Mode = mode };
            Render(b);
            DraftStatus($"Button {b}: mode {mode}.");
        };
        FormClosing += (_, e) => { if (!DiscardConfirmed()) e.Cancel = true; };
        _status.Text = "Open a saved companion binding file to begin.";
        UpdateControls();
    }

    private int? SelectedButton() => _grid.SelectedRows.Count == 1 &&
        _grid.SelectedRows[0].Tag is int button ? button : null;

    private bool DiscardConfirmed() => !Dirty ||
        MessageBox.Show(this, "Discard unsaved joystick assignment changes?", Text,
            MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) == DialogResult.Yes;

    private void OpenFile()
    {
        if (!DiscardConfirmed()) return;
        using var dialog = new OpenFileDialog { Filter = "Companion binding files (*.txt)|*.txt",
            CheckFileExists = true, Multiselect = false, Title = "Select existing saved joystick bindings" };
        if (_file != null) dialog.InitialDirectory = Path.GetDirectoryName(_file.Path);
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        LoadFile(dialog.FileName, 1);
    }

    private void LoadFile(string path, int selected)
    {
        try
        {
            var loaded = MinecraftJoystickBindings.Load(path);
            _file = loaded;
            _draft.Clear();
            foreach (var pair in loaded.Assignments) _draft.Add(pair.Key, pair.Value);
            _path.Text = loaded.Path;
            Render(Math.Clamp(selected, 1, loaded.Limit));
            _status.Text = $"{loaded.DeviceName}: loaded {loaded.Assignments.Count} bindings from disk. No unsaved changes.";
        }
        catch (Exception e) { MessageBox.Show(this, e.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning); }
    }

    private void DraftStatus(string message)
    {
        int count = _file == null ? 0 : MinecraftJoystickBindings.Changes(_file, _draft).Count;
        _status.Text = $"{message} {count} unsaved change(s); {_draft.Count} assigned.";
    }

    private void Render(int selected)
    {
        _rendering = true;
        try
        {
            _grid.Rows.Clear();
            if (_file == null) return;
            for (int b = 1; b <= _file.Limit; b++)
            {
                _draft.TryGetValue(b, out var value);
                var action = value == null ? null : _snapshot.Actions.FirstOrDefault(a => a.Id == value.Id);
                string label = value == null ? "(unassigned)" : action == null ? "(missing from snapshot)" :
                    MinecraftJoystickBindings.Eligible(action) ? action.Description : action.Description + " (unsupported)";
                int row = _grid.Rows.Add(b, label, value?.Mode.ToString() ?? "", value?.Id ?? "");
                _grid.Rows[row].Tag = b;
            }
            if (selected >= 1 && selected <= _grid.Rows.Count)
            {
                _grid.CurrentCell = _grid.Rows[selected - 1].Cells[0];
                _grid.Rows[selected - 1].Selected = true;
            }
        }
        finally { _rendering = false; UpdateControls(); }
    }

    private void UpdateControls()
    {
        bool previous = _rendering;
        _rendering = true;
        try
        {
            var b = SelectedButton();
            JoystickAssignment? value = b.HasValue && _draft.TryGetValue(b.Value, out var a) ? a : null;
            _choose.Enabled = _file != null && b.HasValue;
            _remove.Enabled = _mode.Enabled = value != null;
            _mode.SelectedItem = value?.Mode;
            _reload.Enabled = _file != null;
            _save.Enabled = Dirty;
            Text = "Minecraft joystick assignments — offline editor" + (Dirty ? " *" : "");
        }
        finally { _rendering = previous; }
    }

    private void ChooseAction()
    {
        if (SelectedButton() is not int button) return;
        using var dialog = new Form { Text = $"Choose registered action for button {button}",
            Size = new Size(850, 500), MinimumSize = new Size(620, 340), StartPosition = FormStartPosition.CenterParent };
        WindowPlacement.Attach(dialog, "minecraft-joystick-action-picker");
        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Padding = new Padding(8) };
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        var search = new TextBox { Dock = DockStyle.Top, PlaceholderText = "Search action, category, ID or input" };
        var list = new DataGridView { Dock = DockStyle.Fill, ReadOnly = true, AllowUserToAddRows = false,
            AllowUserToDeleteRows = false, RowHeadersVisible = false, MultiSelect = false,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill };
        foreach (string col in new[] { "Action", "Category", "Input", "Action ID" }) list.Columns.Add(col, col);
        CompanionAction? chosen = null;
        var select = new Button { Text = "Select action", AutoSize = true, Enabled = false };
        void AcceptSelection()
        {
            if (list.SelectedRows.Count != 1 || list.SelectedRows[0].Tag is not CompanionAction action) return;
            // Capture the selection while the dialog is still active.
            chosen = action;
            dialog.DialogResult = DialogResult.OK;
            dialog.Close();
        }
        select.Click += (_, _) => AcceptSelection();
        list.CellDoubleClick += (_, e) => { if (e.RowIndex >= 0) AcceptSelection(); };
        var cancel = new Button { Text = "Cancel", AutoSize = true, DialogResult = DialogResult.Cancel };
        var footer = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true };
        footer.Controls.AddRange(new Control[] { select, cancel });
        root.Controls.Add(search, 0, 0); root.Controls.Add(list, 0, 1); root.Controls.Add(footer, 0, 2);
        dialog.Controls.Add(root); dialog.CancelButton = cancel;
        void Filter()
        {
            list.Rows.Clear();
            var used = _draft.Where(x => x.Key != button).Select(x => x.Value.Id).ToHashSet(StringComparer.Ordinal);
            foreach (var action in _snapshot.Actions.Where(MinecraftJoystickBindings.Eligible)
                .Where(a => !used.Contains(a.Id) &&
                    (a.Description + " " + a.Category + " " + a.Id + " " + a.Input)
                    .Contains(search.Text.Trim(), StringComparison.OrdinalIgnoreCase))
                .OrderBy(a => a.Category, StringComparer.OrdinalIgnoreCase).ThenBy(a => a.Description, StringComparer.OrdinalIgnoreCase))
                list.Rows[list.Rows.Add(action.Description, action.Category, action.Input, action.Id)].Tag = action;
            list.ClearSelection(); select.Enabled = false;
        }
        list.SelectionChanged += (_, _) => select.Enabled = list.SelectedRows.Count == 1;
        search.TextChanged += (_, _) => Filter();
        Filter();
        if (dialog.ShowDialog(this) != DialogResult.OK || chosen == null) return;
        if (!_draft.TryGetValue(button, out var old) || old.Id != chosen.Id)
        {
            _draft[button] = new JoystickAssignment(chosen.Id, JoystickInputMode.Auto);
            Render(button);
            DraftStatus($"Button {button}: {chosen.Description} ({chosen.Id}).");
        }
    }

    private static void RequireJavaClosed()
    {
        // Conservative: do not inspect command lines or guess which Java process owns the file.
        foreach (string name in new[] { "java", "javaw", "Minecraft.Windows" })
        {
            var processes = Process.GetProcessesByName(name);
            try
            {
                if (processes.Length != 0)
                    throw new InvalidOperationException("Close Minecraft and other Java processes before saving. No process will be stopped automatically.");
            }
            finally { foreach (var process in processes) process.Dispose(); }
        }
    }

    private void SaveFile()
    {
        if (_file == null || !Dirty) return;
        var original = _file;
        var expected = new SortedDictionary<int, JoystickAssignment>(_draft);
        var changes = MinecraftJoystickBindings.Changes(original, expected);
        string details = string.Join("\r\n", changes);
        if (MessageBox.Show(this, $"Save {changes.Count} change(s) to:\r\n{original.Path}\r\n\r\n{details}\r\n\r\n" +
            "Confirm Minecraft is closed and this is the same instance as the action snapshot. An original-file backup will be retained.",
            Text, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
        {
            DraftStatus("Save cancelled.");
            return;
        }
        try
        {
            string backup = MinecraftJoystickBindings.Save(original, expected, RequireJavaClosed);
            var verified = MinecraftJoystickBindings.Load(original.Path);
            if (!verified.Assignments.OrderBy(x => x.Key).SequenceEqual(expected))
                throw new InvalidDataException("Save could not be verified. Reopen the file before retrying.");
            _file = verified;
            _draft.Clear();
            foreach (var pair in verified.Assignments) _draft.Add(pair.Key, pair.Value);
            Render(SelectedButton() ?? 1);
            _status.Text = $"Saved and reread {verified.Assignments.Count} bindings; {changes.Count} changes verified.";
            MessageBox.Show(this, _status.Text + "\r\n\r\n" + details + "\r\n\r\nFile: " + original.Path +
                "\r\nBackup: " + backup, "Joystick bindings saved", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception e)
        {
            _status.Text = "Save not verified: " + e.Message;
            MessageBox.Show(this, _status.Text, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }
}
