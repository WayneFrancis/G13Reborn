using System.Diagnostics;

namespace G13Reborn.Config;

internal sealed class MinecraftJoystickBindingsDialog : Form
{
    private CompanionSnapshot _snapshot;
    private readonly int _port;
    private readonly string _token;
    private CompanionJoystickDevice? _device;
    private bool _busy;
    private readonly ComboBox _devices = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 350 };
    private JoystickBindingFile? _file;
    private readonly SortedDictionary<int, JoystickAssignment> _draft = new();
    private bool _rendering;
    private bool Dirty => _file != null && MinecraftJoystickBindings.Changes(_file, _draft).Count != 0;
    private readonly Label _status = new() { AutoSize = true, MaximumSize = new Size(900, 0) };
    private readonly TextBox _path = new() { Dock = DockStyle.Fill, ReadOnly = true };
    private readonly Button _reload = new() { Text = "Reload live bindings", AutoSize = true };
    private readonly Button _open = new() { Text = "Select device", AutoSize = true };
    private readonly Button _choose = new() { Text = "Choose action...", AutoSize = true };
    private readonly Button _remove = new() { Text = "Remove assignment", AutoSize = true };
    private readonly Button _save = new() { Text = "Save bindings", AutoSize = true };
    private readonly Button _arm = new() { Text = "Arm saved bindings", AutoSize = true };
    private readonly Button _disarm = new() { Text = "Disarm", AutoSize = true };
    private readonly Label _active = new() { AutoSize = true, MaximumSize = new Size(900, 0) };
    private readonly ComboBox _mode = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 100 };
    private readonly DataGridView _grid = new() { Dock = DockStyle.Fill, ReadOnly = true,
        AllowUserToAddRows = false, AllowUserToDeleteRows = false, RowHeadersVisible = false,
        MultiSelect = false, SelectionMode = DataGridViewSelectionMode.FullRowSelect,
        AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill };

    internal MinecraftJoystickBindingsDialog(CompanionSnapshot snapshot, int port, string token)
    {
        _snapshot = snapshot;
        _port = port;
        _token = token;
        Text = "Minecraft joystick assignments — live editor";
        StartPosition = FormStartPosition.CenterParent;
        Size = new Size(1000, 620);
        MinimumSize = new Size(730, 430);
        WindowPlacement.Attach(this, "minecraft-joystick");
        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 6, Padding = new Padding(8) };
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        Controls.Add(root);
        root.Controls.Add(new Label { AutoSize = true, MaximumSize = new Size(900, 0),
            Text = $"Action list from last live snapshot: Minecraft {snapshot.MinecraftVersion}, companion {snapshot.CompanionVersion}.\r\n" +
                (snapshot.LiveJoystickEdits ? "Enable live joystick edits in Minecraft, then edit from G13Reborn. Already-armed plans update on save." :
                    "Keep Minecraft at its companion config screen; enable keybinding edits and cancel any armed trial.") }, 0, 0);
        var bar = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = true };
        _mode.Items.AddRange(Enum.GetValues<JoystickInputMode>().Cast<object>().ToArray());
        bar.Controls.AddRange(new Control[] { _devices, _open, _reload, _choose, _remove, _mode, _save, _arm, _disarm });
        root.Controls.Add(bar, 0, 1);
        root.Controls.Add(_path, 0, 2);
        root.Controls.Add(_status, 0, 3);
        foreach (string name in new[] { "Button", "Action", "Mode", "Action ID" })
            _grid.Columns.Add(name, name);
        _grid.Columns[0].FillWeight = 35;
        _grid.Columns[2].FillWeight = 45;
        foreach (DataGridViewColumn c in _grid.Columns) c.SortMode = DataGridViewColumnSortMode.NotSortable;
        root.Controls.Add(_active, 0, 4);
        root.Controls.Add(_grid, 0, 5);
        _open.Click += (_, _) =>
        {
            if (_devices.SelectedItem is CompanionJoystickDevice d && DiscardConfirmed()) LoadDevice(d, 1);
        };
        _reload.Click += async (_, _) => { if (DiscardConfirmed()) await ReloadAsync(); };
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
        _save.Click += async (_, _) => await SaveFileAsync();
        _arm.Click += async (_, _) => await ActivateAsync(true);
        _disarm.Click += async (_, _) => await ActivateAsync(false);
        _grid.SelectionChanged += (_, _) => { if (!_rendering) UpdateControls(); };
        _mode.SelectedIndexChanged += (_, _) =>
        {
            if (_rendering || SelectedButton() is not int b || !_draft.TryGetValue(b, out var old) ||
                _mode.SelectedItem is not JoystickInputMode mode || mode == old.Mode) return;
            _draft[b] = old with { Mode = mode };
            Render(b);
            DraftStatus($"Button {b}: mode {mode}.");
        };
        FormClosing += (_, e) => { if (_busy || !DiscardConfirmed()) e.Cancel = true; };
        PopulateDevices(null);
        if (_devices.SelectedItem is CompanionJoystickDevice first) LoadDevice(first, 1);
        else _status.Text = "Open Minecraft companion config screen and reload live bindings.";
        UpdateControls();
    }

    private int? SelectedButton() => _grid.SelectedRows.Count == 1 &&
        _grid.SelectedRows[0].Tag is int button ? button : null;

    private bool DiscardConfirmed() => !Dirty ||
        MessageBox.Show(this, "Discard unsaved joystick assignment changes?", Text,
            MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) == DialogResult.Yes;

    private void PopulateDevices(string? selected)
    {
        _devices.Items.Clear();
        foreach (var device in _snapshot.JoystickDevices ?? Array.Empty<CompanionJoystickDevice>())
            _devices.Items.Add(device);
        if (_devices.Items.Count == 0) return;
        int index = -1;
        for (int i = 0; i < _devices.Items.Count; i++)
            if (_devices.Items[i] is CompanionJoystickDevice device && device.Id == selected) index = i;
        if (index < 0 && selected == null)
            for (int i = 0; i < _devices.Items.Count; i++)
                if (_devices.Items[i] is CompanionJoystickDevice candidate && candidate.Name == "vJoy Device")
                {
                    index = i;
                    break;
                }
        _devices.SelectedIndex = index < 0 && selected == null ? 0 : index;
    }

    private void LoadDevice(CompanionJoystickDevice device, int selected)
    {
        if (device.File == null)
        {
            MessageBox.Show(this, device.Error ?? "Cannot load this device.", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        _device = device;
        _file = device.File;
        _draft.Clear();
        foreach (var pair in _file.Assignments) _draft.Add(pair.Key, pair.Value);
        _path.Text = device.Path;
        Render(Math.Clamp(selected, 1, _file.Limit));
        _status.Text = $"{device.Name}: {_draft.Count} saved bindings. " +
            (_snapshot.LiveJoystickEdits ? (device.ActiveRevision.Length == 0 ? "Not armed. " :
                device.ActiveRevision == device.Revision ? "Active plan matches saved bindings. " : "Active plan differs from saved bindings. ") : "") +
            (_snapshot.JoystickEditAllowed ? "Editing permitted." : "Enable live joystick edits (or legacy config-screen edits) before saving.");
    }

    private async Task ReloadAsync()
    {
        if (_busy) return;
        _busy = true; UpdateControls();
        try
        {
            string? previous = _device?.Id;
            _snapshot = await MinecraftCompanionClient.ReadActionsAsync(_port, _token);
            PopulateDevices(previous);
            if (_devices.SelectedItem is CompanionJoystickDevice d && d.File != null) LoadDevice(d, SelectedButton() ?? 1);
            else
            {
                _device = null; _file = null; _draft.Clear(); _grid.Rows.Clear(); _path.Clear();
                _status.Text = "Selected device unavailable or unreadable. Check the companion screen, then reload.";
            }
        }
        catch (Exception e) { _status.Text = "Reload failed: " + e.Message; }
        finally { _busy = false; UpdateControls(); }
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
            _choose.Enabled = !_busy && _file != null && b.HasValue;
            _remove.Enabled = _mode.Enabled = !_busy && value != null;
            _mode.SelectedItem = value?.Mode;
            _reload.Enabled = _open.Enabled = _devices.Enabled = _grid.Enabled = !_busy;
            _save.Enabled = !_busy && Dirty;
            _disarm.Visible = _active.Visible = _snapshot.JoystickActivation;
            _arm.Visible = _snapshot.JoystickActivation && !_snapshot.AnalogArmOption;
            _arm.Enabled = !_busy && _snapshot.JoystickActivation && !_snapshot.JoystickTrialArmed &&
                !Dirty && _file != null && _file.Assignments.Count > 0;
            _disarm.Enabled = !_busy && _snapshot.JoystickActivation && _snapshot.JoystickTrialArmed;
            _active.Text = (_snapshot.JoystickTrialArmed ? "ARMED (last read): " : "NOT ARMED (last read): ") + _snapshot.JoystickTrialStatus;
            if (_snapshot.AnalogArmOption)
                _active.Text += " | Arm from the main G13 workspace to use profile analog settings.";
            _active.ForeColor = _snapshot.JoystickTrialArmed ? Color.DarkGreen : Color.DarkRed;
            Text = "Minecraft joystick assignments — live editor" + (Dirty ? " *" : "");
        }
        finally { _rendering = previous; }
    }

    private void ChooseAction()
    {
        if (_busy || SelectedButton() is not int button) return;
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

    private async Task ActivateAsync(bool arm)
    {
        if (_busy || !_snapshot.JoystickActivation || (arm && (_device == null || Dirty))) return;
        var selected = _device;
        if (MessageBox.Show(this, arm ? "Arm the saved bindings for " + selected!.Name +
            "? Release all joystick buttons before returning to gameplay. Follow the server's input rules." :
            "Disarm the currently active joystick bindings? Saved assignments will be retained.",
            Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
        _busy = true; UpdateControls();
        try
        {
            var fresh = await MinecraftCompanionClient.ReadActionsAsync(_port, _token);
            if (!fresh.JoystickEditAllowed) throw new InvalidOperationException("Enable live joystick edits and switch focus away from Minecraft first.");
            CompanionJoystickDevice? target = null;
            if (arm)
            {
                target = fresh.JoystickDevices?.SingleOrDefault(d => d.Id == selected!.Id);
                if (fresh.JoystickTrialArmed || target?.File == null || target.Revision != selected!.Revision)
                    throw new InvalidOperationException("Device, saved plan or arm state changed. Reload live bindings.");
            }
            await MinecraftCompanionClient.ActivateJoystickAsync(_port, _token, target);
            _snapshot = await MinecraftCompanionClient.ReadActionsAsync(_port, _token);
            bool verified = arm ? target != null && _snapshot.JoystickTrialArmed &&
                _snapshot.JoystickDevices?.Any(d => d.Id == target.Id && d.ActiveRevision == target.Revision) == true :
                !_snapshot.JoystickTrialArmed;
            if (!verified) throw new InvalidDataException("Activation acknowledged but state did not match. Reload before retrying.");
            PopulateDevices(selected?.Id);
            // Disarming must not discard unsaved edits.
            if (!Dirty && _devices.SelectedItem is CompanionJoystickDevice d && d.File != null)
                LoadDevice(d, SelectedButton() ?? 1);
            _status.Text = arm ? "Armed and verified. Release buttons before playing." : "Disarmed and verified. Saved bindings retained.";
        }
        catch (Exception e)
        {
            _status.Text = "Activation not verified: " + e.Message + " — saved bindings were not edited by Arm. Reload live bindings.";
        }
        finally { _busy = false; UpdateControls(); }
    }

    private async Task SaveFileAsync()
    {
        if (_busy || _file == null || _device == null || !Dirty) return;
        var original = _device;
        var expected = new SortedDictionary<int, JoystickAssignment>(_draft);
        var changes = MinecraftJoystickBindings.Changes(_file, expected);
        string details = string.Join("\r\n", changes);
        if (MessageBox.Show(this, $"Save {changes.Count} change(s) through Minecraft?\r\n{original.Path}\r\n\r\n{details}\r\n\r\n" +
            (_snapshot.LiveJoystickEdits ? "An already-armed plan for this device will update. Release joystick buttons before resuming gameplay. Unarmed devices remain inactive." :
                "Keep the companion config screen open, enable keybinding edits and stop any armed trial.") + " An original-file backup is retained.",
            Text, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
        _busy = true; UpdateControls();
        bool acknowledged = false;
        try
        {
            var fresh = await MinecraftCompanionClient.ReadActionsAsync(_port, _token);
            if (!fresh.JoystickEditAllowed)
                throw new InvalidOperationException("Save not sent: enable live joystick edits in Minecraft, then switch focus to G13Reborn; legacy trials must be stopped.");
            var target = fresh.JoystickDevices?.SingleOrDefault(d => d.Id == original.Id);
            if (target?.File == null || target.Revision != original.Revision)
                throw new InvalidOperationException("Save not sent: device or bindings changed. Reload live bindings.");
            await MinecraftCompanionClient.SaveJoystickAsync(_port, _token, original, expected);
            acknowledged = true;
            _snapshot = await MinecraftCompanionClient.ReadActionsAsync(_port, _token);
            var verified = _snapshot.JoystickDevices?.SingleOrDefault(d => d.Id == original.Id);
            if (verified?.File == null || !verified.File.Assignments.OrderBy(x => x.Key).SequenceEqual(expected))
                throw new InvalidDataException("Save acknowledged but live reread did not match. Reload before retrying.");
            PopulateDevices(original.Id);
            LoadDevice(verified, SelectedButton() ?? 1);
            string activeResult = !_snapshot.LiveJoystickEdits ? "Minecraft can remain open." :
                verified.ActiveRevision == verified.Revision ? "Active plan updated; release buttons before resuming." :
                verified.ActiveRevision.Length == 0 ? "Saved only; device is not armed." : "Active plan does not match saved bindings. Inspect before playing.";
            _status.Text = $"Saved and verified {_draft.Count} bindings; {changes.Count} changes. " + activeResult;
            MessageBox.Show(this, _status.Text + "\r\n\r\n" + details, "Joystick bindings saved", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception e)
        {
            _status.Text = (acknowledged ? "Acknowledged; verification failed. " : "Save not verified. ") + e.Message;
            MessageBox.Show(this, _status.Text, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        finally { _busy = false; UpdateControls(); }
    }
}
