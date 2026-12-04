namespace G13Reborn.Config;

/// <summary>One explicitly reviewed companion save, followed by a local profile
/// edit by MainForm. Never silently overwrites another action or arms a device.</summary>
internal sealed class MinecraftPhysicalAssignmentDialog : Form
{
    private readonly MinecraftCompanionSession _session;
    private readonly string _control;
    private readonly string _old;
    private readonly int? _preferred;
    private readonly IReadOnlySet<int> _reserved;
    private readonly IReadOnlySet<int> _allRoutes;
    private CompanionSnapshot? _snapshot;
    private CompanionJoystickDevice? _device;
    private bool _busy;
    private readonly TextBox _search = new() { Dock = DockStyle.Fill, PlaceholderText = "Search action, category, ID or keyboard input" };
    private readonly ListBox _actions = new() { Dock = DockStyle.Fill };
    private readonly ComboBox _mode = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 100 };
    private readonly Label _status = new() { AutoSize = true, MaximumSize = new Size(820, 0) };
    private readonly Button _apply = new() { Text = "Assign and save...", AutoSize = true, Enabled = false };
    private readonly Button _reload = new() { Text = "Reload live actions", AutoSize = true };
    private readonly Button _cancel = new() { Text = "Cancel", AutoSize = true, DialogResult = DialogResult.Cancel };
    private sealed record Choice(CompanionAction Action)
    {
        public override string ToString() => $"{Action.Description}  |  {Action.Category}  |  {Action.Id}";
    }
    internal int? ResultButton { get; private set; }
    internal string? ResultAction { get; private set; }

    internal MinecraftPhysicalAssignmentDialog(MinecraftCompanionSession session, string control,
        string old, int? preferred, IReadOnlySet<int> reserved, IReadOnlySet<int> allRoutes)
    {
        _session = session; _control = control; _old = old; _preferred = preferred; _reserved = reserved; _allRoutes = allRoutes;
        Text = "Assign Minecraft action to G13";
        StartPosition = FormStartPosition.CenterParent;
        Size = new Size(950, 570);
        MinimumSize = new Size(650, 390);
        WindowPlacement.Attach(this, "minecraft-physical-assignment");
        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5, Padding = new Padding(8) };
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.Controls.Add(new Label { AutoSize = true, Text = $"{control} | current: {old}\r\n" +
            "Select a registered action and mode. Existing actions are preserved; any shared route is shown before saving." }, 0, 0);
        root.Controls.Add(_search, 0, 1);
        root.Controls.Add(_actions, 0, 2);
        root.Controls.Add(_status, 0, 3);
        var bar = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true };
        _mode.Items.AddRange(Enum.GetValues<JoystickInputMode>().Cast<object>().ToArray());
        _mode.SelectedItem = JoystickInputMode.Auto;
        bar.Controls.AddRange(new Control[] { new Label { Text = "Input mode", AutoSize = true }, _mode, _reload, _apply, _cancel });
        root.Controls.Add(bar, 0, 4);
        Controls.Add(root);
        CancelButton = _cancel;
        _search.TextChanged += (_, _) => Filter();
        _actions.SelectedIndexChanged += (_, _) => UpdateControls();
        _reload.Click += async (_, _) => await ReloadAsync();
        _apply.Click += async (_, _) => await ApplyAsync();
        Shown += async (_, _) => await ReloadAsync();
        FormClosing += (_, e) => { if (_busy) e.Cancel = true; };
    }

    private void UpdateControls()
    {
        _apply.Enabled = !_busy && _device?.File != null && _actions.SelectedItem is Choice;
        _search.Enabled = _actions.Enabled = _mode.Enabled = _reload.Enabled = _cancel.Enabled = !_busy;
    }

    private void Filter()
    {
        _actions.BeginUpdate();
        try
        {
            _actions.Items.Clear();
            foreach (var action in (_snapshot?.Actions ?? Array.Empty<CompanionAction>())
                .Where(MinecraftJoystickBindings.Eligible)
                .Where(a => (a.Description + " " + a.Category + " " + a.Id + " " + a.Input)
                    .Contains(_search.Text.Trim(), StringComparison.OrdinalIgnoreCase))
                .OrderBy(a => a.Category, StringComparer.OrdinalIgnoreCase)
                .ThenBy(a => a.Description, StringComparer.OrdinalIgnoreCase))
                _actions.Items.Add(new Choice(action));
        }
        finally { _actions.EndUpdate(); UpdateControls(); }
    }

    private async Task ReloadAsync()
    {
        if (_busy) return;
        _busy = true; UpdateControls();
        _device = null; _snapshot = null; _actions.Items.Clear();
        _status.Text = "Reading paired Minecraft instance...";
        try
        {
            _snapshot = await MinecraftCompanionClient.ReadActionsAsync(_session.Port, _session.Token);
            _session.Snapshot = _snapshot;
            var devices = (_snapshot.JoystickDevices ?? Array.Empty<CompanionJoystickDevice>())
                .Where(d => d.Name == "vJoy Device").ToArray();
            if (devices.Length != 1 || devices[0].File == null)
                throw new InvalidOperationException("A single readable vJoy Device must be visible in Minecraft. Check the driver and companion version.");
            _device = devices[0];
            _status.Text = $"vJoy: {_device.File!.Limit} buttons; {_device.File.Assignments.Count} saved actions. " +
                (_snapshot.JoystickEditAllowed ? "Live editing allowed." : "Enable live joystick edits before adding an action.");
            Filter();
        }
        catch (Exception e) { _session.Snapshot = null; _status.Text = "Read failed: " + e.Message; }
        finally { _busy = false; UpdateControls(); }
    }

    private async Task ApplyAsync()
    {
        if (_busy || _device?.File == null || _actions.SelectedItem is not Choice chosen ||
            _mode.SelectedItem is not JoystickInputMode mode) return;
        var original = _device;
        MinecraftPhysicalPlan plan;
        try { plan = MinecraftPhysicalAssignment.Plan(original.File!, new(chosen.Action.Id, mode), _preferred, _reserved, _allRoutes); }
        catch (Exception e) { _status.Text = e.Message; return; }
        string preview = $"{_control}\r\nCurrent: {_old}\r\nNew: vJoy button {plan.Button} → {chosen.Action.Description} [{mode}]\r\n" +
            $"Action ID: {chosen.Action.Id}\r\n\r\n" +
            (plan.NeedsCompanionSave ? "Add the Minecraft assignment and verify it before saving the G13 profile." :
                "Reuse the existing Minecraft assignment; its mode and other mappings will not change.") +
            (plan.SharedRoute ? "\r\nThis vJoy button is also used elsewhere in G13 profiles/layers. When Minecraft bindings are armed, those controls will invoke the same action. Other profiles and layers share Minecraft's saved vJoy plan." : "") +
            "\r\nPrevious Minecraft actions are retained. This does not arm the controller.";
        if (MessageBox.Show(this, preview, "Confirm physical G13 assignment", MessageBoxButtons.YesNo,
            MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
        _busy = true; UpdateControls();
        bool sent = false;
        try
        {
            var fresh = await MinecraftCompanionClient.ReadActionsAsync(_session.Port, _session.Token);
            var target = fresh.JoystickDevices?.SingleOrDefault(d => d.Id == original.Id);
            if (target?.File == null || target.Revision != original.Revision ||
                !fresh.Actions.Any(a => a.Id == chosen.Action.Id && MinecraftJoystickBindings.Eligible(a)))
                throw new InvalidOperationException("Device, bindings or action list changed. Reload and review the plan.");
            if (plan.NeedsCompanionSave)
            {
                if (!fresh.JoystickEditAllowed)
                    throw new InvalidOperationException("Enable live joystick edits and switch focus away from Minecraft.");
                sent = true;
                await MinecraftCompanionClient.SaveJoystickAsync(_session.Port, _session.Token, target, plan.Assignments);
                fresh = await MinecraftCompanionClient.ReadActionsAsync(_session.Port, _session.Token);
                target = fresh.JoystickDevices?.SingleOrDefault(d => d.Id == original.Id);
                if (target?.File == null || !target.File.Assignments.OrderBy(x => x.Key)
                    .SequenceEqual(plan.Assignments.OrderBy(x => x.Key)))
                    throw new InvalidDataException("Companion save not verified; reload before retrying.");
            }
            _session.Snapshot = fresh;
            ResultButton = plan.Button;
            ResultAction = chosen.Action.Description;
            _busy = false;
            DialogResult = DialogResult.OK;
            Close();
        }
        catch (Exception e)
        {
            _session.Snapshot = null;
            _status.Text = (sent ? "Minecraft save may have occurred; G13 profile unchanged. Reload before retrying. " :
                "No G13 profile change. ") + e.Message;
        }
        finally { _busy = false; if (!IsDisposed) UpdateControls(); }
    }
}
