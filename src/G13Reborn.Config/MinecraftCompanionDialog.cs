namespace G13Reborn.Config;

/// <summary>Explicit one-shot experimental client. No connection on opening or in the background.</summary>
internal sealed class MinecraftCompanionDialog : Form
{
    private readonly NumericUpDown _port = new() { Minimum = 1024, Maximum = 65535, Value = 37613, Width = 90 };
    private readonly TextBox _token = new() { UseSystemPasswordChar = true, Width = 285, MaxLength = 64,
        PlaceholderText = "64-character pairing token" };
    private readonly Button _read = new() { Text = "Read live actions", AutoSize = true };
    private readonly Button _edit = new() { Text = "Change selected binding...", AutoSize = true, Enabled = false };
    private readonly TextBox _search = new() { Width = 285, PlaceholderText = "Filter actions" };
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

    public MinecraftCompanionDialog()
    {
        Text = "G13Reborn — Minecraft companion (experimental client)";
        Size = new Size(1080, 650);
        MinimumSize = new Size(750, 430);
        StartPosition = FormStartPosition.CenterParent;
        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 6, Padding = new Padding(8) };
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        Controls.Add(root);
        root.Controls.Add(new Label { AutoSize = true, Text =
            "Manual local pairing. Edits require a disconnected Minecraft client and explicit permission in its companion screen." }, 0, 0);
        var bar = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = true };
        bar.Controls.AddRange(new Control[] { new Label { Text = "Port", AutoSize = true, Margin = new Padding(3, 8, 3, 0) },
            _port, new Label { Text = "Token", AutoSize = true, Margin = new Padding(3, 8, 3, 0) },
            _token, _read, _edit, _search });
        root.Controls.Add(bar, 0, 1);
        root.Controls.Add(_status, 0, 2);
        root.Controls.Add(_permission, 0, 3);
        root.Controls.Add(_result, 0, 4);
        foreach (var name in new[] { "Action", "Category", "Input", "Modifier", "Context", "Bound", "Action ID" })
            _grid.Columns.Add(name, name);
        _grid.Columns[0].FillWeight = 150;
        _grid.Columns[6].FillWeight = 170;
        root.Controls.Add(_grid, 0, 5);
        _read.Click += async (_, _) => await ReadAsync();
        _edit.Click += async (_, _) => await EditAsync();
        _grid.MultiSelect = false;
        _grid.SelectionChanged += (_, _) => UpdateEditState();
        _port.ValueChanged += (_, _) => ResetPairing();
        _token.TextChanged += (_, _) => ResetPairing();
        _search.TextChanged += (_, _) => Render();
        FormClosing += (_, _) => { _pending?.Cancel(); _token.Clear(); };
    }

    private void ResetPairing()
    {
        InvalidateSnapshot();
        _result.Text = "Last edit: none for this pairing.";
        _result.ForeColor = SystemColors.ControlText;
    }

    private void InvalidateSnapshot()
    {
        _snapshot = null;
        _grid.Rows.Clear();
        _edit.Enabled = false;
        _status.Text = "No current snapshot. Read live actions to refresh.";
        _permission.Text = "Edit permission: not checked.";
        _permission.ForeColor = SystemColors.ControlText;
    }

    private CompanionAction? SelectedAction() =>
        _grid.SelectedRows.Count == 1 ? _grid.SelectedRows[0].Tag as CompanionAction : null;

    private void UpdateEditState()
    {
        var action = SelectedAction();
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

            using var dialog = new Form { Text = "Preview single keybinding change", Size = new Size(600, 250),
                StartPosition = FormStartPosition.CenterParent, MinimizeBox = false, MaximizeBox = false };
            var layout = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, Padding = new Padding(10) };
            var choices = new ComboBox { Width = 530, DropDownStyle = ComboBoxStyle.DropDown };
            choices.Items.AddRange(Enumerable.Range(13, 12).Select(i => (object)$"key.keyboard.f{i}").ToArray());
            choices.Text = old;
            var confirm = new Button { Text = "Apply change...", AutoSize = true, DialogResult = DialogResult.OK };
            var cancel = new Button { Text = "Cancel", AutoSize = true, DialogResult = DialogResult.Cancel };
            var buttons = new FlowLayoutPanel { AutoSize = true };
            buttons.Controls.AddRange(new Control[] { confirm, cancel });
            layout.Controls.AddRange(new Control[] { new Label { Text = $"{action.Description} ({action.Id})", AutoSize = true, MaximumSize = new Size(530, 0) },
                new Label { Text = "Current: " + DisplayInput(old), AutoSize = true },
                new Label { Text = "New Minecraft input ID (empty = unbound)", AutoSize = true }, choices, buttons });
            dialog.Controls.Add(layout);
            dialog.CancelButton = cancel;
            if (dialog.ShowDialog(this) != DialogResult.OK) return;
            replacement = choices.Text.Trim().ToLowerInvariant();
            if (!MinecraftCompanionClient.SupportedInput(replacement) || replacement == old)
            {
                ShowOutcome("Not applied. Choose a different supported key ID (e.g. key.keyboard.f13, key.keyboard.a, or empty).", MessageBoxIcon.Warning);
                return;
            }
            var shared = fresh.Actions.Where(a => a.Id != action.Id && a.Bound &&
                (a.Input == old || a.Input == replacement)).ToArray();
            if (shared.Length > 0)
            {
                string names = string.Join("\r\n", shared.Take(8).Select(a =>
                    $"{a.Input}: {a.Description} ({a.Id})"));
                ShowOutcome("Not applied. The original or requested key is shared with:\r\n" + names +
                    (shared.Length > 8 ? $"\r\n...and {shared.Length - 8} more." : "") +
                    "\r\nThis experimental mode still requires both keys to be unique.", MessageBoxIcon.Warning);
                return;
            }
            if (MessageBox.Show(this, $"Action: {action.Description}\r\nOld: {DisplayInput(old)}\r\nNew: {DisplayInput(replacement)}\r\n\r\nApply and request Minecraft to save?",
                "Confirm Minecraft keybinding change", MessageBoxButtons.YesNo, MessageBoxIcon.Warning,
                MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            InvalidateSnapshot();
            _status.Text = "Applying confirmed change...";
            sent = true;
            await MinecraftCompanionClient.RebindAsync((int)_port.Value, _token.Text, action, replacement, cts.Token);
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
                UpdateEditState();
            }
        }
    }

    private async Task ReadAsync()
    {
        if (_pending != null) return;
        using var cts = new CancellationTokenSource();
        _pending = cts;
        _read.Enabled = _port.Enabled = _token.Enabled = _edit.Enabled = false;
        InvalidateSnapshot();
        _status.Text = "Reading local companion snapshot...";
        try
        {
            var snapshot = await MinecraftCompanionClient.ReadActionsAsync((int)_port.Value, _token.Text, cts.Token);
            if (cts.IsCancellationRequested || IsDisposed) return;
            _snapshot = snapshot;
            Render();
        }
        catch (Exception ex)
        {
            if (!cts.IsCancellationRequested && !IsDisposed)
                _status.Text = "Read failed: " + (ex is System.Text.Json.JsonException
                    ? "Invalid JSON returned by companion." :
                    ex is System.Net.Http.HttpRequestException || ex is IOException
                    ? "Could not read the local companion. Check that it is running on the entered port."
                    : ex.Message);
        }
        finally
        {
            _pending = null;
            if (!IsDisposed && !cts.IsCancellationRequested)
            {
                _read.Enabled = _port.Enabled = _token.Enabled = true;
                UpdateEditState();
            }
        }
    }

    private void Render()
    {
        if (_snapshot == null) return;
        var rows = _snapshot.Actions.Where(a => string.IsNullOrWhiteSpace(_search.Text) ||
            new[] { a.Id, a.Description, a.Category, a.Input, a.Modifier, a.Context }
                .Any(x => x.Contains(_search.Text.Trim(), StringComparison.OrdinalIgnoreCase))).ToArray();
        _grid.Rows.Clear();
        foreach (var row in rows)
        {
            int index = _grid.Rows.Add(row.Description, row.Category, row.Input, row.Modifier, row.Context,
                row.Bound ? "Yes" : "No", row.Id);
            _grid.Rows[index].Tag = row;
        }
        _grid.ClearSelection();
        _permission.Text = "Edit permission (last read): " + MinecraftCompanionClient.PermissionMessage(_snapshot.EditPermission);
        _permission.ForeColor = _snapshot.EditPermission == CompanionEditPermission.Enabled ? SystemColors.ControlText : Color.DarkRed;
        _status.Text = $"Snapshot: Minecraft {_snapshot.MinecraftVersion} | loader {_snapshot.LoaderVersion} | " +
            $"companion {_snapshot.CompanionVersion} | {rows.Length}/{_snapshot.Actions.Count} actions. Read again to refresh.";
    }
}
