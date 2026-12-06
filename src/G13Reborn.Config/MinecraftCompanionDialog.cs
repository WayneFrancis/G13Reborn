namespace G13Reborn.Config;

/// <summary>Local credentials are encrypted for the Windows user; snapshots are memory-only.</summary>
internal sealed class MinecraftCompanionSession
{
    internal int Port { get; set; } = 37613;
    internal string Token { get; set; } = "";
    private CompanionSnapshot? _snapshot;
    internal DateTime SnapshotReadUtc { get; private set; } = DateTime.MinValue;
    internal CompanionSnapshot? Snapshot
    {
        get => _snapshot;
        set { _snapshot = value; SnapshotReadUtc = value == null ? DateTime.MinValue : DateTime.UtcNow; }
    }
    internal MinecraftCompanionSession()
    {
        var saved = MinecraftPairingStore.Load();
        if (saved is { } value) { Port = value.Port; Token = value.Token; }
    }
}

/// <summary>Explicit local pairing; one refresh on reopening a known pairing, no background polling.</summary>
internal sealed class MinecraftCompanionDialog : Form
{
    private readonly NumericUpDown _port = new() { Minimum = 1024, Maximum = 65535, Value = 37613, Width = 90 };
    private readonly TextBox _token = new() { UseSystemPasswordChar = true, Width = 285, MaxLength = 64,
        PlaceholderText = "64-character pairing token" };
    private readonly Button _forget = new() { Text = "Forget pairing", AutoSize = true };
    private readonly Button _read = new() { Text = "Connect / refresh", AutoSize = true };
    private readonly Button _edit = new() { Text = "Change selected binding...", AutoSize = true, Enabled = false };
    private readonly Button _joystick = new() { Text = "Joystick assignments...", AutoSize = true, Enabled = false };
    private readonly TextBox _search = new() { Width = 220, PlaceholderText = "Filter text" };
    private readonly ComboBox _searchColumn = new() { Width = 125, DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly ComboBox _category = new() { Width = 180, DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly ComboBox _bound = new() { Width = 95, DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly Button _clearFilters = new() { Text = "Clear filters", AutoSize = true };
    private bool _rendering;
    private int _sortColumn = -1;
    private bool _descending;
    private string? _selectedId;
    private string? _topId;
    private int _topIndex;
    private int _currentColumn;
    private sealed record CategoryFilter(string? Value)
    {
        public override string ToString() => Value ?? "All categories";
    }
    private readonly Label _status = new() { AutoSize = true, Padding = new Padding(4),
        Text = "Not connected. Requires the separately built compatible Minecraft companion mod." };
    private readonly Label _permission = new() { AutoSize = true, Padding = new Padding(4),
        Text = "Edit permission: not checked." };
    private readonly Label _result = new() { AutoSize = true, Padding = new Padding(4),
        MaximumSize = new Size(950, 0), Text = "Last edit: none." };
    private readonly DataGridView _grid = new()
    {
        Dock = DockStyle.Fill, ReadOnly = true, AllowUserToAddRows = false, AllowUserToDeleteRows = false,
        RowHeadersVisible = false, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
        SelectionMode = DataGridViewSelectionMode.FullRowSelect
    };
    private CancellationTokenSource? _pending;
    private CompanionSnapshot? _snapshot;
    private readonly MinecraftCompanionSession _session;

    public MinecraftCompanionDialog(MinecraftCompanionSession session)
    {
        _session = session;
        _port.Value = Math.Clamp(session.Port, 1024, 65535);
        _token.Text = session.Token;
        _snapshot = session.Snapshot;
        Text = "G13Reborn — Minecraft pairing and bindings";
        Size = new Size(1080, 650);
        MinimumSize = new Size(750, 430);
        StartPosition = FormStartPosition.CenterParent;
        WindowPlacement.Attach(this, "minecraft-companion");
        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 7, Padding = new Padding(8) };
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        Controls.Add(root);
        root.Controls.Add(new Label { AutoSize = true, Text =
            "Connect to the local companion, or manage native keyboard and saved joystick bindings." }, 0, 0);
        var bar = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = true };
        bar.Controls.AddRange(new Control[] { new Label { Text = "Port", AutoSize = true, Margin = new Padding(3, 8, 3, 0) },
            _port, new Label { Text = "Token", AutoSize = true, Margin = new Padding(3, 8, 3, 0) },
            _token, _read, _forget, _edit, _joystick });
        root.Controls.Add(bar, 0, 1);
        _searchColumn.Items.AddRange(new object[] { "All columns", "Action", "Category", "Input", "Modifier", "Context", "Bound", "Action ID" });
        _searchColumn.SelectedIndex = 0;
        _category.Items.Add(new CategoryFilter(null));
        _category.SelectedIndex = 0;
        _bound.Items.AddRange(new object[] { "All", "Bound", "Unbound" });
        _bound.SelectedIndex = 0;
        var filters = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = true };
        filters.Controls.AddRange(new Control[] { _searchColumn, _search, _category, _bound, _clearFilters });
        root.Controls.Add(filters, 0, 2);
        root.Controls.Add(_status, 0, 3);
        root.Controls.Add(_permission, 0, 4);
        root.Controls.Add(_result, 0, 5);
        foreach (var name in new[] { "Action", "Category", "Input", "Modifier", "Context", "Bound", "Action ID" })
            _grid.Columns.Add(name, name);
        _grid.Columns[0].FillWeight = 150;
        _grid.Columns[6].FillWeight = 170;
        foreach (DataGridViewColumn column in _grid.Columns)
            column.SortMode = DataGridViewColumnSortMode.Programmatic;
        root.Controls.Add(_grid, 0, 6);
        _read.Click += async (_, _) => await ReadAsync();
        _forget.Click += (_, _) =>
        {
            if (_pending != null) return;
            try { MinecraftPairingStore.Forget(); }
            catch (Exception) { _status.Text = "Could not remove saved pairing."; return; }
            _session.Token = "";
            _session.Snapshot = null;
            _token.Clear();
            _status.Text = "Saved pairing forgotten.";
        };
        _edit.Click += async (_, _) => await EditAsync();
        _joystick.Click += async (_, _) =>
        {
            if (_pending != null || _snapshot == null) return;
            using (var dialog = new MinecraftJoystickBindingsDialog(_snapshot, (int)_port.Value, _token.Text))
                dialog.ShowDialog(this);
            // The child may have saved bindings. Refresh before presenting the parent snapshot again.
            if (!IsDisposed) await ReadAsync();
        };
        _grid.MultiSelect = false;
        _grid.SelectionChanged += (_, _) =>
        {
            if (_rendering) return;
            if (SelectedAction() is { } selected) _selectedId = selected.Id;
            UpdateEditState();
        };
        _grid.ColumnHeaderMouseClick += (_, e) =>
        {
            if (e.ColumnIndex < 0) return;
            _descending = _sortColumn == e.ColumnIndex && !_descending;
            _sortColumn = e.ColumnIndex;
            Render();
        };
        _port.ValueChanged += (_, _) => ResetPairing();
        _token.TextChanged += (_, _) => ResetPairing();
        _search.TextChanged += (_, _) => Render();
        _searchColumn.SelectedIndexChanged += (_, _) => Render();
        _category.SelectedIndexChanged += (_, _) => Render();
        _bound.SelectedIndexChanged += (_, _) => Render();
        _clearFilters.Click += (_, _) =>
        {
            _rendering = true;
            try { _search.Clear(); _searchColumn.SelectedIndex = _category.SelectedIndex = _bound.SelectedIndex = 0; }
            finally { _rendering = false; }
            Render();
        };
        Shown += async (_, _) =>
        {
            if (_token.Text.Length == 64 && _token.Text.All(Uri.IsHexDigit))
            {
                if (_snapshot != null) Render();
                await ReadAsync();
            }
        };
        FormClosing += (_, _) =>
        {
            _session.Port = (int)_port.Value;
            _session.Token = _token.Text;
            // A cancelled request may have changed bindings; never retain an uncertain snapshot.
            _session.Snapshot = _pending == null ? _snapshot : null;
            _pending?.Cancel();
            _token.Clear();
        };
    }

    private void ResetPairing()
    {
        InvalidateSnapshot();
        _selectedId = _topId = null;
        _topIndex = _currentColumn = 0;
        _result.Text = "Last edit: none for this pairing.";
        _result.ForeColor = SystemColors.ControlText;
    }

    private void InvalidateSnapshot()
    {
        RememberView();
        _snapshot = null;
        _rendering = true;
        try { _grid.Rows.Clear(); }
        finally { _rendering = false; }
        _edit.Enabled = _joystick.Enabled = false;
        _status.Text = "No current snapshot. Read live actions to refresh.";
        _permission.Text = "Edit permission: not checked.";
        _permission.ForeColor = SystemColors.ControlText;
    }

    private CompanionAction? SelectedAction() =>
        _grid.SelectedRows.Count == 1 ? _grid.SelectedRows[0].Tag as CompanionAction : null;

    private void UpdateEditState()
    {
        var action = SelectedAction();
        _joystick.Enabled = _pending == null && _snapshot != null &&
            _snapshot.JoystickBindingEdits;
        _edit.Enabled = _pending == null && _snapshot != null &&
            Version.TryParse(_snapshot.CompanionVersion, out var version) && version >= new Version(0, 2, 0) &&
            action != null && action.Modifier.Length == 0 &&
            MinecraftCompanionClient.SupportedInput(action.Bound ? action.Input : "");
    }

    private void ShowOutcome(string message, MessageBoxIcon icon)
    {
        _result.Text = "Last edit: " + message;
        _result.ForeColor = icon == MessageBoxIcon.Information ? SystemColors.ControlText : Color.DarkRed;
        MessageBox.Show(this, message, "Minecraft keybinding change", MessageBoxButtons.OK, icon);
    }

    private static string DisplayInput(string value) => value.Length == 0 ? "(unbound)" : value;

    private async Task EditAsync()
    {
        if (_pending != null || _snapshot == null || SelectedAction() is not { } action) return;
        string old = action.Bound ? action.Input : "";
        using var cts = new CancellationTokenSource();
        _pending = cts;
        _read.Enabled = _port.Enabled = _token.Enabled = _edit.Enabled = _search.Enabled = false;
        SetViewEnabled(false);
        _status.Text = "Checking current Minecraft edit permission and bindings...";
        _permission.Text = "Edit permission: checking...";
        bool sent = false;
        bool acknowledged = false;
        string replacement = "";
        try
        {
            // Always query before showing the editor: the user may have left
            // the config screen or enabled edits since the previous snapshot.
            var fresh = await MinecraftCompanionClient.ReadActionsAsync((int)_port.Value, _token.Text, cts.Token);
            if (IsDisposed || cts.IsCancellationRequested) return;
            _snapshot = fresh;
            Render();
            var current = fresh.Actions.FirstOrDefault(a => a.Id == action.Id);
            if (fresh.EditPermission != CompanionEditPermission.Enabled)
            {
                ShowOutcome("Not applied. " + MinecraftCompanionClient.PermissionMessage(fresh.EditPermission),
                    MessageBoxIcon.Warning);
                return;
            }
            if (current == null || current.Bound != action.Bound || current.Input != action.Input ||
                current.Modifier != action.Modifier || current.Modifier.Length != 0)
            {
                ShowOutcome("Not applied. The selected action changed since the last read. Select it again from the refreshed list.",
                    MessageBoxIcon.Warning);
                return;
            }

            using var dialog = new CompanionKeyCaptureDialog(action);
            if (dialog.ShowDialog(this) != DialogResult.OK) return;
            replacement = dialog.Replacement;
            if (!MinecraftCompanionClient.SupportedInput(replacement) || replacement == old)
            {
                ShowOutcome("Not applied. Choose a different supported key ID (e.g. key.keyboard.f13, key.keyboard.a, or empty).", MessageBoxIcon.Warning);
                return;
            }
            var shared = MinecraftCompanionClient.SharedInputs(fresh.Actions, action.Id, old, replacement);
            string? conflictDigest = fresh.SharedConflictConfirmation ? MinecraftCompanionClient.ConflictDigest(shared) : null;
            if (shared.Count > 0)
            {
                if (!fresh.SharedConflictConfirmation)
                {
                    string names = string.Join("\r\n", shared.Take(8).Select(a => $"{a.Input}: {a.Description} ({a.Id})"));
                    ShowOutcome("Not applied. This older companion requires unique keys. Upgrade to 0.4.0 to confirm shared inputs.\r\n" + names +
                        (shared.Count > 8 ? $"\r\n...and {shared.Count - 8} more." : ""), MessageBoxIcon.Warning);
                    return;
                }
                if (!ConfirmShared(action, old, replacement, shared)) return;
            }
            else if (MessageBox.Show(this, $"Action: {action.Description}\r\nOld: {DisplayInput(old)}\r\nNew: {DisplayInput(replacement)}\r\n\r\nApply and request Minecraft to save?",
                "Confirm Minecraft keybinding change", MessageBoxButtons.YesNo, MessageBoxIcon.Warning,
                MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            InvalidateSnapshot();
            _status.Text = "Applying confirmed change...";
            sent = true;
            await MinecraftCompanionClient.RebindAsync((int)_port.Value, _token.Text, action, replacement, cts.Token,
                conflictDigest);
            acknowledged = true;
            fresh = await MinecraftCompanionClient.ReadActionsAsync((int)_port.Value, _token.Text, cts.Token);
            if (IsDisposed || cts.IsCancellationRequested) return;
            _snapshot = fresh;
            Render();
            var actual = fresh.Actions.FirstOrDefault(a => a.Id == action.Id);
            bool verified = actual != null && actual.Modifier.Length == 0 &&
                (actual.Bound ? actual.Input : "") == replacement;
            ShowOutcome(verified
                ? $"Succeeded: {action.Description}\r\n{DisplayInput(old)} → {DisplayInput(replacement)}\r\nMinecraft acknowledged and reread confirmed the live change. Save was requested; restart to verify persistence."
                : $"Not verified: Minecraft acknowledged the edit, but the reread did not match {DisplayInput(replacement)}. Original: {DisplayInput(old)}. Inspect live actions before retrying.",
                verified ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
        }
        catch (Exception ex)
        {
            if (IsDisposed || cts.IsCancellationRequested) return;
            InvalidateSnapshot();
            if (!sent)
                ShowOutcome("Not applied. Could not check current permission/bindings: " + ex.Message, MessageBoxIcon.Warning);
            else if (ex is CompanionEditRejectedException rejected)
            {
                if (rejected.StatusCode == System.Net.HttpStatusCode.Forbidden)
                {
                    _permission.Text = "Edit permission: Minecraft rejected the request. Enable edits and read again.";
                    _permission.ForeColor = Color.DarkRed;
                }
                ShowOutcome("Not applied. " + rejected.Message, MessageBoxIcon.Warning);
            }
            else
                ShowOutcome((acknowledged ? "Edit acknowledged, but verification failed. " :
                    "Outcome unknown: Minecraft may have applied the change. ") + ex.Message +
                    $"\r\nOriginal: {DisplayInput(old)}. Requested: {DisplayInput(replacement)}. Read live actions before retrying.",
                    MessageBoxIcon.Warning);
        }
        finally
        {
            _pending = null;
            if (!IsDisposed && !cts.IsCancellationRequested)
            {
                _read.Enabled = _port.Enabled = _token.Enabled = _search.Enabled = true;
                SetViewEnabled(true);
                UpdateEditState();
            }
        }
    }

    private bool ConfirmShared(CompanionAction action, string oldInput, string replacement,
        IReadOnlyList<CompanionAction> shared)
    {
        using var dialog = new Form { Text = "Review shared Minecraft keybindings", Size = new Size(780, 460),
            MinimumSize = new Size(600, 340), StartPosition = FormStartPosition.CenterParent,
            MinimizeBox = false, MaximizeBox = true };
        WindowPlacement.Attach(dialog, "minecraft-shared-bindings");
        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Padding = new Padding(10) };
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.Controls.Add(new Label { AutoSize = true, MaximumSize = new Size(700, 0), Text =
            $"Action: {action.Description}\r\n{DisplayInput(oldInput)} → {DisplayInput(replacement)}\r\n" +
            "Other bindings will NOT be changed. Shared keys may trigger multiple actions, depending on context and modifiers." }, 0, 0);
        var details = new TextBox { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true,
            ScrollBars = ScrollBars.Both, WordWrap = false, Text = string.Join("\r\n",
                shared.Select(a => $"{(a.Input == replacement ? "NEW KEY" : "OLD KEY")} | {a.Input} | {a.Description} | {a.Id} | {a.Modifier} | {a.Context}")) };
        root.Controls.Add(details, 0, 1);
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true };
        var cancel = new Button { Text = "Cancel", AutoSize = true, DialogResult = DialogResult.Cancel };
        var apply = new Button { Text = "Apply anyway (keep other bindings)", AutoSize = true, DialogResult = DialogResult.OK };
        buttons.Controls.AddRange(new Control[] { cancel, apply });
        root.Controls.Add(buttons, 0, 2);
        dialog.Controls.Add(root);
        dialog.CancelButton = cancel;
        dialog.AcceptButton = cancel;
        return dialog.ShowDialog(this) == DialogResult.OK;
    }

    private async Task ReadAsync()
    {
        if (_pending != null) return;
        using var cts = new CancellationTokenSource();
        _pending = cts;
        _read.Enabled = _port.Enabled = _token.Enabled = _edit.Enabled = false;
        SetViewEnabled(false);
        // Keep rows in place during the request; stale rows are disabled and
        // removed only if reading fails. This avoids losing the viewport.
        _status.Text = "Reading local companion snapshot...";
        try
        {
            var snapshot = await MinecraftCompanionClient.ReadActionsAsync((int)_port.Value, _token.Text, cts.Token);
            if (cts.IsCancellationRequested || IsDisposed) return;
            _snapshot = snapshot;
            Render();
            try { MinecraftPairingStore.Save((int)_port.Value, _token.Text); }
            catch (Exception) { _status.Text += " | Could not remember pairing on disk."; }
        }
        catch (Exception ex)
        {
            if (!cts.IsCancellationRequested && !IsDisposed)
            {
                InvalidateSnapshot();
                _status.Text = "Read failed: " + (ex is System.Text.Json.JsonException
                    ? "Invalid JSON returned by companion." :
                    ex is System.Net.Http.HttpRequestException || ex is IOException
                    ? "Could not read the local companion. Check that it is running on the entered port."
                    : ex.Message) + " If Minecraft or local pairing has restarted, enter the new port and token. Otherwise retry Read live actions.";
            }
        }
        finally
        {
            _pending = null;
            if (!IsDisposed && !cts.IsCancellationRequested)
            {
                _read.Enabled = _port.Enabled = _token.Enabled = true;
                SetViewEnabled(true);
                UpdateEditState();
            }
        }
    }

    private void SetViewEnabled(bool enabled)
    {
        if (!enabled) _joystick.Enabled = false;
        _grid.Enabled = _search.Enabled = _searchColumn.Enabled = _category.Enabled =
            _bound.Enabled = _clearFilters.Enabled = enabled;
    }

    private void RememberView()
    {
        if (_rendering || _grid.Rows.Count == 0) return;
        if (SelectedAction() is { } selected) _selectedId = selected.Id;
        if (_grid.CurrentCell is { } cell) _currentColumn = cell.ColumnIndex;
        int top = _grid.FirstDisplayedScrollingRowIndex;
        if (top >= 0 && top < _grid.Rows.Count)
        {
            _topIndex = top;
            _topId = (_grid.Rows[top].Tag as CompanionAction)?.Id;
        }
    }

    private void UpdateCategories()
    {
        string? selected = (_category.SelectedItem as CategoryFilter)?.Value;
        var categories = _snapshot!.Actions.Select(a => a.Category).Distinct(StringComparer.Ordinal)
            .OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToArray();
        var current = _category.Items.Cast<CategoryFilter>().Skip(1).Select(x => x.Value);
        if (current.SequenceEqual(categories)) return;
        _category.Items.Clear();
        _category.Items.Add(new CategoryFilter(null));
        foreach (var category in categories) _category.Items.Add(new CategoryFilter(category));
        int index = Array.IndexOf(categories, selected);
        _category.SelectedIndex = index < 0 ? 0 : index + 1;
    }

    private void Render()
    {
        if (_snapshot == null || _rendering) return;
        RememberView();
        _rendering = true;
        _grid.SuspendLayout();
        try
        {
            UpdateCategories();
            var rows = MinecraftCompanionView.FilterAndSort(_snapshot.Actions, _search.Text,
                _searchColumn.SelectedIndex - 1, (_category.SelectedItem as CategoryFilter)?.Value,
                _bound.SelectedIndex, _sortColumn, _descending);
            _grid.Rows.Clear();
            int selectedIndex = -1, topIndex = -1;
            foreach (var row in rows)
            {
                int index = _grid.Rows.Add(row.Description, row.Category, row.Input, row.Modifier, row.Context,
                    row.Bound ? "Yes" : "No", row.Id);
                _grid.Rows[index].Tag = row;
                if (row.Id == _selectedId) selectedIndex = index;
                if (row.Id == _topId) topIndex = index;
            }
            foreach (DataGridViewColumn column in _grid.Columns)
                column.HeaderCell.SortGlyphDirection = column.Index == _sortColumn
                    ? (_descending ? SortOrder.Descending : SortOrder.Ascending) : SortOrder.None;
            _grid.CurrentCell = null;
            _grid.ClearSelection();
            if (selectedIndex >= 0)
            {
                _grid.CurrentCell = _grid.Rows[selectedIndex].Cells[Math.Clamp(_currentColumn, 0, _grid.Columns.Count - 1)];
                _grid.Rows[selectedIndex].Selected = true;
            }
            if (rows.Count > 0)
            {
                int desired = topIndex >= 0 ? topIndex : Math.Clamp(_topIndex, 0, rows.Count - 1);
                int visible = Math.Max(1, _grid.DisplayedRowCount(false));
                if (selectedIndex >= 0 && (selectedIndex < desired || selectedIndex >= desired + visible))
                    desired = Math.Max(0, selectedIndex - Math.Min(visible / 2, selectedIndex));
                _grid.FirstDisplayedScrollingRowIndex = desired;
            }
            _permission.Text = "Edit permission (last read): " + MinecraftCompanionClient.PermissionMessage(_snapshot.EditPermission);
            _permission.ForeColor = _snapshot.EditPermission == CompanionEditPermission.Enabled ? SystemColors.ControlText : Color.DarkRed;
            _status.Text = $"Snapshot: Minecraft {_snapshot.MinecraftVersion} | loader {_snapshot.LoaderVersion} | " +
                $"companion {_snapshot.CompanionVersion} | {rows.Count}/{_snapshot.Actions.Count} actions. Read again to refresh.";
        }
        finally
        {
            _grid.ResumeLayout();
            _rendering = false;
            UpdateEditState();
        }
    }
}
