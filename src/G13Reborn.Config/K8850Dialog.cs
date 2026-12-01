using G13Reborn.Device.Hid;

namespace G13Reborn.Config;

internal sealed class K8850Dialog : Form
{
    private readonly ComboBox _devices = new() { Width = 530, DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly Label _status = new() { AutoSize = true, MaximumSize = new Size(570, 0) };
    private readonly Label _legacyLayers = new() { AutoSize = true, MaximumSize = new Size(800, 0),
        ForeColor = Color.DarkOrange, Visible = false };
    private readonly NumericUpDown _slot = new() { Minimum = 1, Maximum = 25, Value = 1 };
    private readonly NumericUpDown _layer = new() { Minimum = 1, Maximum = 3, Value = 1 };
    private readonly TextBox _layerName = new() { Width = 190, PlaceholderText = "Optional layer name", MaxLength = 60 };
    private readonly TextBox _actionLabel = new() { Width = 240, PlaceholderText = "Optional action label", MaxLength = 100 };
    private readonly ToolTip _tooltips = new() { AutoPopDelay = 30000 };
    private sealed record DragAssignment(K8850Profile Profile, int Layer, int Slot);
    private DragAssignment? _dragAssignment;
    private const string SlotDragFormat = "G13Reborn.K8850.LocalSlot";
    private MinecraftBindings? _minecraftBindings;
    private readonly System.Windows.Forms.Timer _minecraftTimer = new() { Interval = 1500 };
    private readonly ToolStripMenuItem _autoMinecraft = new() { Text = "Auto-refresh Minecraft", CheckOnClick = true };
    private readonly Label _minecraftStatus = new() { AutoSize = true, MaximumSize = new Size(850, 0) };
    private readonly record struct OptionsStamp(long Length, DateTime LastWriteUtc);
    private OptionsStamp? _loadedOptionsStamp, _pendingOptionsStamp;
    private bool _minecraftStale;
    private static OptionsStamp GetOptionsStamp(string path)
    {
        var info = new FileInfo(path);
        return new OptionsStamp(info.Length, info.LastWriteTimeUtc);
    }
    private (K8850Profile Profile, string Key, string Binding, string Label)? _copied;
    private readonly ToolStripMenuItem _copy = new() { Text = "Copy assignment" };
    private readonly ToolStripMenuItem _paste = new() { Text = "Paste assignment" };
    private readonly ToolStripMenuItem _swap = new() { Text = "Swap with copied slot" };
    private readonly ToolStripMenuItem _undo = new() { Text = "Undo", Enabled = false };
    private readonly ToolStripMenuItem _redo = new() { Text = "Redo", Enabled = false };
    private readonly Dictionary<K8850Profile, K8850EditHistory> _histories = new();
    private K8850EditHistory History
    {
        get
        {
            if (!_histories.TryGetValue(_profile, out var history))
                _histories[_profile] = history = new K8850EditHistory();
            return history;
        }
    }
    private readonly ComboBox _tokens = new() { Width = 300, DropDownStyle = ComboBoxStyle.DropDown };
    private readonly ComboBox _category = new() { Width = 175, DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly FlowLayoutPanel _modifiers = new() { AutoSize = true };
    private readonly CheckBox[] _modifierChecks = new[] { "Ctrl", "Shift", "Alt", "Win", "RCtrl", "RShift", "RAlt", "RWin" }
        .Select(name => new CheckBox { Text = name, AutoSize = true }).ToArray();
    private readonly Button _capture = new() { Text = "Capture shortcut...", AutoSize = true };
    private static readonly string[] Media = K8850Binding.MediaUsages.Keys.ToArray();
    private static readonly string[] MouseActions = { "Left Click", "Right Click", "Middle Click", "Wheel Up", "Wheel Down" };
    private static readonly string[] Keyboard = Enumerable.Range(0, 26).Select(i => ((char)('A' + i)).ToString())
        .Concat(Enumerable.Range(0, 10).Select(i => i.ToString()))
        .Concat(Enumerable.Range(1, 24).Select(i => $"F{i}"))
        .Concat(new[] { "Enter", "Escape", "Backspace", "Tab", "Space", "Delete", "Home", "End", "PageUp", "PageDown", "Left", "Right", "Up", "Down", "Ctrl+C", "Ctrl+V", "Ctrl+X", "Ctrl+Z", "Ctrl+A", "Ctrl+S" }).ToArray();
    private static readonly string[] ExtendedKeyboard = Enumerable.Range(13, 12).Select(i => $"F{i}")
        .Concat(Enumerable.Range(0, 10).Select(i => $"Numpad {i}"))
        .Concat(new[] { "Numpad Divide", "Numpad Multiply", "Numpad Subtract", "Numpad Add",
            "Numpad Enter", "Numpad Decimal", "Numpad Equals", "Num Lock", "Print Screen",
            "Scroll Lock", "Pause", "Insert", "Non-US Backslash", "Application/Menu",
            "Execute", "Help", "Menu", "Select", "Stop", "Again", "Undo", "Cut", "Copy", "Paste", "Find" })
        .Concat(Enumerable.Range(1, 9).Select(i => $"International {i}"))
        .Concat(Enumerable.Range(1, 9).Select(i => $"Language {i}")).ToArray();
    private const string GamingCategory = "Gaming / Extended keys";
    private static readonly string[] GamingKeys = Enumerable.Range(13, 12).Select(i => $"F{i}")
        .Concat(Enumerable.Range(1, 6).Select(i => $"International {i}"))
        .Concat(new[] { "Language 3", "Language 4" }).ToArray();
    private static readonly string[] GamingLabels = GamingKeys.Take(12)
        .Concat(GamingKeys.Skip(12).Zip(new[] { 115, 112, 125, 121, 123, 92, 120, 119 },
            (key, scan) => $"{key} (scancode.{scan})")).ToArray();
    private readonly ToolStripMenuItem _upload = new() { Text = "Upload selected binding" };
    private readonly ToolStripMenuItem _refresh = new() { Text = "Refresh devices" };
    private bool _busy, _loading;
    private K8850Profiles _store = new();
    private K8850Profile _profile = new();
    private readonly ComboBox _profiles = new() { Width = 200, DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly Label _selectedSlot = new() { AutoSize = true, Font = new Font(SystemFonts.MessageBoxFont!, FontStyle.Bold) };
    private readonly Button _configureAction = new() { Text = "Edit macro...", AutoSize = true };
    private readonly Button _readDevice = new() { Text = "Read from device...", AutoSize = true };
    private readonly Dictionary<int, Button> _buttons = new();
    private readonly Button _modified = new() { Text = "Upload changes...", AutoSize = true };
    private readonly ToolStripMenuItem _all = new() { Text = "Upload entire profile..." };
    private string BindingKey => $"{_layer.Value}:{_slot.Value}";
    private string SentKey(string key) => ((Choice?)_devices.SelectedItem)?.Device.Path + "|" + key;
    private readonly Dictionary<string, K8850ReadbackDecoder.Assignment> _lastRead = new();
    private bool Changed(string key, string value)
    {
        if (_lastRead.TryGetValue(SentKey(key), out var actual))
            return !K8850ReadbackDecoder.Equivalent(actual, value);
        return !_store.LastSent.TryGetValue(SentKey(key), out var sent) || sent != value;
    }
    private string AssignmentStatus(string key, string value) =>
        _lastRead.TryGetValue(SentKey(key), out var actual)
            ? (K8850ReadbackDecoder.Equivalent(actual, value) ? " [read match]" : " *")
            : (Changed(key, value) ? " *" : " [sent]");

    private sealed record Choice(K8850Device.Interface Device)
    {
        public override string ToString() => $"K8850 — {Device.OutputLength} bytes — {Device.Path}";
    }

    public K8850Dialog(bool embedded = false)
    {
        Text = "K8850 Macropad — experimental";
        Size = new Size(1000, 700);
        MinimumSize = new Size(720, 520);
        StartPosition = FormStartPosition.CenterParent;
        if (embedded)
        {
            TopLevel = false;
            FormBorderStyle = FormBorderStyle.None;
            Dock = DockStyle.Fill;
            MinimumSize = Size.Empty;
        }
        else WindowPlacement.Attach(this, "k8850");
        var root = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown,
            WrapContents = false, AutoScroll = true, Padding = new Padding(12) };
        Controls.Add(root);
        _store = K8850Profiles.Load();
        // Commands are grouped by purpose rather than consuming permanent screen space.
        var menu = new MenuStrip { Dock = DockStyle.Top, ShowItemToolTips = true };
        var profileMenu = new ToolStripMenuItem("&Profile");
        var editMenu = new ToolStripMenuItem("&Edit");
        var deviceMenu = new ToolStripMenuItem("&Device");
        var minecraftMenu = new ToolStripMenuItem("&Minecraft");
        var helpMenu = new ToolStripMenuItem("&Help");
        menu.Items.AddRange(new ToolStripItem[] { profileMenu, editMenu, deviceMenu, minecraftMenu, helpMenu });
        MainMenuStrip = menu;
        ToolStripMenuItem Add(ToolStripMenuItem parent, string title, Action action)
        {
            var item = new ToolStripMenuItem(title);
            item.Click += (_, _) => {
                if (_busy) return;
                try { action(); } catch (Exception ex) { MessageBox.Show(this, ex.Message); }
            };
            parent.DropDownItems.Add(item);
            return item;
        }
        void Separator(ToolStripMenuItem parent) => parent.DropDownItems.Add(new ToolStripSeparator());

        Add(profileMenu, "&New...", () => CreateProfile(false));
        Add(profileMenu, "&Clone...", () => CreateProfile(true));
        Add(profileMenu, "&Rename...", () => {
            string? name = NewName(_profile.Name);
            if (name == null) return;
            _profile.Name = name; _store.Active = name; Save(); ReloadProfiles();
        });
        Add(profileMenu, "&Delete...", () => {
            if (_store.Profiles.Count <= 1) throw new InvalidOperationException("Keep at least one profile.");
            if (MessageBox.Show(this, "Delete local profile?", "Confirm", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
            _histories.Remove(_profile);
            if (_copied is { } copy && ReferenceEquals(copy.Profile, _profile)) _copied = null;
            _store.Profiles.Remove(_profile); _store.Active = _store.Profiles[0].Name; Save(); ReloadProfiles();
        });
        Add(profileMenu, "&Save", Save).ShortcutKeys = Keys.Control | Keys.S;
        Separator(profileMenu);
        Add(profileMenu, "Import profile...", ImportProfile);
        Add(profileMenu, "Export profile...", ExportProfile);
        Add(profileMenu, "Validate profile...", ValidateProfile);
        Add(profileMenu, "Review legacy layers...", ReviewLegacyLayers);
        Add(profileMenu, "Create three-layer profile copy...", CreateSupportedCopy);
        Add(profileMenu, "Generate gaming profile...", GenerateGamingProfile);
        Add(profileMenu, "Print layout / keycap labels...", () => K8850PrintLayout.Show(this, _profile, (int)_layer.Value, _minecraftBindings, _minecraftStale));

        editMenu.DropDownItems.AddRange(new ToolStripItem[] { _undo, _redo, new ToolStripSeparator(), _copy, _paste, _swap });
        _undo.ShortcutKeyDisplayString = "Ctrl+Z";
        _redo.ShortcutKeyDisplayString = "Ctrl+Y";
        _undo.Click += (_, _) => ReplayEdit(false);
        _redo.Click += (_, _) => ReplayEdit(true);
        Separator(editMenu);
        Add(editMenu, "Copy layer...", CopyLayer);
        Add(editMenu, "Edit macro sequence...", EditMacroSequence);
        Add(editMenu, "Configure mouse action...", EditMouseAction);
        Add(editMenu, "Forget local assignment", () => {
            EditLocal("Forget assignment", () => SetLocalAssignment(_profile, BindingKey, null, null)); ShowBinding();
        });

        deviceMenu.DropDownItems.Add(_refresh);
        var readMenu = new ToolStripMenuItem("Read from device...");
        readMenu.Click += async (_, _) => await ReadDeviceProfileAsync();
        deviceMenu.DropDownItems.Add(readMenu);
        deviceMenu.DropDownItems.Add(_upload);
        var modifiedMenu = new ToolStripMenuItem("Upload changes...");
        modifiedMenu.Click += async (_, _) => await UploadAsync(1);
        deviceMenu.DropDownItems.Add(modifiedMenu);
        deviceMenu.DropDownItems.Add(_all);
        var verify = new ToolStripMenuItem("Verify after upload") { CheckOnClick = true, Checked = _store.VerifyK8850Uploads };
        verify.CheckedChanged += (_, _) => _store.VerifyK8850Uploads = verify.Checked;
        deviceMenu.DropDownItems.Add(verify);
        Separator(deviceMenu);
        var advanced = new ToolStripMenuItem("Advanced");
        deviceMenu.DropDownItems.Add(advanced);
        Add(advanced, "Readback diagnostics...", () => K8850Diagnostics.Show(this, (_devices.SelectedItem as Choice)?.Device));
        Add(advanced, "RGB lighting (experimental)...", () => K8850LightingDialog.Show(this, (_devices.SelectedItem as Choice)?.Device, (int)_layer.Value));
        deviceMenu.DropDownOpening += (_, _) => {
            readMenu.Enabled = _readDevice.Enabled;
            modifiedMenu.Enabled = _modified.Enabled;
        };
        Add(helpMenu, "Layer help / test...", ShowLayerHelp);

        var profiles = new FlowLayoutPanel { AutoSize = true, WrapContents = false };
        profiles.Controls.AddRange(new Control[] { new Label { Text = "Profile", AutoSize = true, Margin = new Padding(3, 8, 3, 0) },
            _profiles, new Label { Text = "Device", AutoSize = true, Margin = new Padding(12, 8, 3, 0) }, _devices });
        _devices.Width = 380;
        root.Controls.Add(profiles);
        var selection = new FlowLayoutPanel { AutoSize = true, WrapContents = false };
        selection.Controls.AddRange(new Control[] { new Label { Text = "Editing layer", AutoSize = true, Margin = new Padding(3, 8, 3, 0) },
            _layer, _layerName });
        root.Controls.Add(selection);
        root.Controls.Add(_legacyLayers);
        root.Controls.Add(new Label { Text = "Select to edit, right-click for actions, drag to swap or Ctrl+drag to copy.", AutoSize = true });
        var layout = new TableLayoutPanel { ColumnCount = 7, RowCount = 4, AutoSize = true };
        for (int i = 1; i <= 16; i++)
        {
            int slot = i;
            var button = new Button { Text = $"K{i}", Width = 100, Height = 83 };
            _buttons[slot] = button;
            ConfigureSlotButton(button, slot);
            layout.Controls.Add(button, (i-1)%4, (i-1)/4);
        }
        for (int n = 0; n < 3; n++)
        for (int a = 0; a < 3; a++)
        {
            int slot = 17 + n*3 + a;
            var button = new Button { Text = $"R{n+1} {new[] { "CCW", "Press", "CW" }[a]}", Width = 100, Height = 83 };
            _buttons[slot] = button;
            ConfigureSlotButton(button, slot);
            layout.Controls.Add(button, 4+a, n);
        }
        root.Controls.Add(layout);
        // Select the clicked slot before resolving the context commands.
        var slotMenu = new ContextMenuStrip { ShowItemToolTips = true };
        var contextCopy = new ToolStripMenuItem("Copy assignment");
        var contextPaste = new ToolStripMenuItem("Paste assignment");
        var contextSwap = new ToolStripMenuItem("Swap with copied slot");
        var contextMacro = new ToolStripMenuItem("Edit macro sequence...");
        var contextMouse = new ToolStripMenuItem("Configure mouse action...");
        var contextForget = new ToolStripMenuItem("Forget local assignment");
        var contextUpload = new ToolStripMenuItem("Upload selected binding...");
        contextCopy.Click += (_, _) => _copy.PerformClick();
        contextPaste.Click += (_, _) => _paste.PerformClick();
        contextSwap.Click += (_, _) => _swap.PerformClick();
        contextMacro.Click += (_, _) => { try { EditMacroSequence(); } catch (Exception ex) { MessageBox.Show(this, ex.Message); } };
        contextMouse.Click += (_, _) => { try { EditMouseAction(); } catch (Exception ex) { MessageBox.Show(this, ex.Message); } };
        contextForget.Click += (_, _) => {
            EditLocal("Forget assignment", () => SetLocalAssignment(_profile, BindingKey, null, null)); ShowBinding();
        };
        contextUpload.Click += async (_, _) => await UploadAsync(0);
        slotMenu.Items.AddRange(new ToolStripItem[] { contextCopy, contextPaste, contextSwap, new ToolStripSeparator(),
            contextMacro, contextMouse, contextForget, new ToolStripSeparator(), contextUpload });
        foreach (var (slot, button) in _buttons)
        {
            button.Tag = slot;
            button.ContextMenuStrip = slotMenu;
        }
        slotMenu.Opening += (_, e) => {
            if (_busy || slotMenu.SourceControl is not Button { Tag: int slot }) { e.Cancel = true; return; }
            _slot.Value = slot;
            contextCopy.Enabled = _copy.Enabled;
            contextPaste.Enabled = _paste.Enabled;
            contextSwap.Enabled = _swap.Enabled;
            contextForget.Enabled = _profile.Bindings.ContainsKey(BindingKey) || _profile.Labels.ContainsKey(BindingKey);
            contextUpload.Enabled = _upload.Enabled;
        };
        Disposed += (_, _) => slotMenu.Dispose();
        var selectedRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false };
        selectedRow.Controls.AddRange(new Control[] { _selectedSlot, new Label { Text = "Slot", AutoSize = true }, _slot,
            new Label { Text = "Action label", AutoSize = true }, _actionLabel });
        root.Controls.Add(selectedRow);
        var editor = new FlowLayoutPanel { AutoSize = true, MaximumSize = new Size(900, 0) };
        _category.Items.AddRange(new object[] { "Keyboard", GamingCategory, "Extended keyboard", "Multimedia", "Mouse", "Advanced / hex" });
        editor.Controls.AddRange(new Control[] { _category, _tokens, _capture, _configureAction });
        _configureAction.Click += (_, _) => {
            if (_busy) return;
            try { if (_category.Text == "Mouse") EditMouseAction(); else EditMacroSequence(); }
            catch (Exception ex) { MessageBox.Show(this, ex.Message); }
        };
        root.Controls.Add(editor);
        _modifiers.Controls.Add(new Label { Text = "Modifiers:", AutoSize = true });
        foreach (var check in _modifierChecks)
        {
            _modifiers.Controls.Add(check);
            check.CheckedChanged += (_, _) => { if (!_loading) StoreEditorBinding(); };
        }
        root.Controls.Add(_modifiers);
        Add(minecraftMenu, "Link Minecraft options...", SelectMinecraftOptions);
        Add(minecraftMenu, "Refresh bindings", RefreshMinecraftBindings);
        Add(minecraftMenu, "Browse actions...", BrowseMinecraftActions);
        Add(minecraftMenu, "Find unused gaming keys...", FindUnusedGamingKeys);
        Add(minecraftMenu, "Suggest action labels...", SuggestMinecraftLabels);
        Separator(minecraftMenu);
        minecraftMenu.DropDownItems.Add(_autoMinecraft);
        var minecraftAdvanced = new ToolStripMenuItem("Advanced");
        minecraftMenu.DropDownItems.Add(minecraftAdvanced);
        Add(minecraftAdvanced, "Instance versions...", ShowMinecraftInstanceVersions);
        Add(minecraftAdvanced, "Select client JAR...", SelectMinecraftClient);
        Add(minecraftAdvanced, "Auto-detect client JAR", () => {
            _store.MinecraftClientJarPath = null; Save(); RefreshMinecraftBindings();
        });
        Add(minecraftAdvanced, "Clear Minecraft link", () => {
            _store.MinecraftOptionsPath = null; _store.MinecraftClientJarPath = null; _minecraftBindings = null; _loadedOptionsStamp = _pendingOptionsStamp = null;
            _minecraftStale = false; _minecraftStatus.Text = "Minecraft not linked."; Save(); RefreshLabels();
            _status.Text = "Minecraft keybinding link cleared.";
        });
        _autoMinecraft.Checked = _store.AutoRefreshMinecraft;
        _autoMinecraft.CheckedChanged += (_, _) => {
            _store.AutoRefreshMinecraft = _autoMinecraft.Checked;
            _pendingOptionsStamp = null;
            _minecraftTimer.Enabled = _autoMinecraft.Checked;
        };
        root.Controls.Add(_minecraftStatus);
        _minecraftStatus.Text = "Minecraft not linked.";
        _minecraftTimer.Tick += (_, _) => PollMinecraftOptions();
        _minecraftTimer.Enabled = _autoMinecraft.Checked;
        _layerName.TextChanged += (_, _) => {
            if (_loading) return;
            int layer = (int)_layer.Value;
            EditLocal("Edit layer name", () => {
                if (string.IsNullOrWhiteSpace(_layerName.Text)) _profile.LayerNames.Remove(layer);
                else _profile.LayerNames[layer] = _layerName.Text.Trim();
            }, $"layer-name:{layer}");
        };
        _actionLabel.TextChanged += (_, _) => {
            if (_loading) return;
            EditLocal("Edit action label", () => {
                if (string.IsNullOrWhiteSpace(_actionLabel.Text)) _profile.Labels.Remove(BindingKey);
                else _profile.Labels[BindingKey] = _actionLabel.Text.Trim();
            }, $"label:{BindingKey}");
            RefreshLabels();
        };
        foreach (Control control in new Control[] { _layerName, _actionLabel, _tokens })
            control.Leave += (_, _) => History.BreakGroup();
        _copy.Click += (_, _) => CopyAssignment();
        _paste.Click += (_, _) => PasteAssignment(false);
        _swap.Click += (_, _) => PasteAssignment(true);
        Disposed += (_, _) => { _minecraftTimer.Stop(); _minecraftTimer.Dispose(); _tooltips.Dispose(); };
        _category.SelectionChangeCommitted += (_, _) => {
            History.BreakGroup();
            _loading = true;
            ConfigureEditor(_category.Text, "");
            _loading = false;
            // Browsing categories does not erase the existing binding.
        };
        _capture.Click += (_, _) => CaptureShortcut();
        // Keep the two routine hardware operations and status pinned below the editor.
        var footer = new TableLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1, RowCount = 2, Padding = new Padding(12, 4, 12, 6) };
        var uploads = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, WrapContents = false };
        var uploadOptions = new Button { Text = "More uploads ▾", AutoSize = true };
        var uploadMenu = new ContextMenuStrip();
        var selectedUpload = new ToolStripMenuItem("Upload selected binding...");
        var allUpload = new ToolStripMenuItem("Upload entire profile...");
        selectedUpload.Click += async (_, _) => await UploadAsync(0);
        allUpload.Click += async (_, _) => await UploadAsync(2);
        uploadMenu.Items.AddRange(new ToolStripItem[] { selectedUpload, allUpload });
        uploadMenu.Opening += (_, _) => {
            selectedUpload.Enabled = _upload.Enabled;
            allUpload.Enabled = _all.Enabled;
        };
        uploadOptions.Click += (_, _) => uploadMenu.Show(uploadOptions, new Point(0, uploadOptions.Height));
        Disposed += (_, _) => uploadMenu.Dispose();
        uploads.Controls.AddRange(new Control[] { _readDevice, _modified, uploadOptions });
        _readDevice.Click += async (_, _) => await ReadDeviceProfileAsync();
        footer.Controls.Add(uploads, 0, 0);
        _status.MaximumSize = new Size(900, 0);
        footer.Controls.Add(_status, 0, 1);
        Controls.Add(footer);
        Controls.Add(menu);
        _refresh.Click += (_, _) => RefreshDevices();
        _upload.Click += async (_, _) => await UploadAsync(0);
        _modified.Click += async (_, _) => await UploadAsync(1);
        _all.Click += async (_, _) => await UploadAsync(2);
        _slot.ValueChanged += (_, _) => { History.BreakGroup(); ShowBinding(); };
        _layer.ValueChanged += (_, _) => { History.BreakGroup(); ShowBinding(); };
        _tokens.TextChanged += (_, _) => {
            if (_loading || _category.Text == GamingCategory) return;
            if (IsKeyboardCategory(_category.Text))
            {
                StoreEditorBinding();
                return;
            }
            if (string.IsNullOrWhiteSpace(_tokens.Text)) return;
            else
            {
                var value = _tokens.Text.Trim();
                if (_category.Text == "Advanced / hex" && !value.StartsWith("hex:", StringComparison.OrdinalIgnoreCase))
                    value = "hex: " + value;
                EditLocal("Edit assignment", () => _profile.Bindings[BindingKey] = value, $"binding:{BindingKey}");
            }
            RefreshLabels();
        };
        _tokens.SelectionChangeCommitted += (_, _) => {
            if (_loading || _tokens.SelectedItem is not string value) return;
            if (_category.Text == GamingCategory)
            {
                int index = Array.IndexOf(GamingLabels, value);
                if (index < 0) return;
                value = GamingKeys[index];
            }
            if (IsKeyboardCategory(_category.Text))
            {
                StoreEditorBinding();
                return;
            }
            EditLocal("Select assignment", () => _profile.Bindings[BindingKey] = value);
            RefreshLabels();
        };
        _profiles.SelectedIndexChanged += (_, _) => {
            if (_loading || _profiles.SelectedItem is not K8850Profile p) return;
            History.BreakGroup();
            _profile = p; _store.Active = p.Name; History.BreakGroup(); ShowBinding();
        };
        ReloadProfiles();
        _devices.SelectedIndexChanged += (_, _) => RefreshLabels();
        FormClosing += (_, e) => { if (!TrySaveForWorkspaceClose()) e.Cancel = true; };
        RefreshDevices();
        if (!string.IsNullOrWhiteSpace(_store.MinecraftOptionsPath))
        {
            try { RefreshMinecraftBindings(); }
            catch (Exception ex) { MarkMinecraftStale(ex.Message); }
        }
    }

    internal bool IsBusy => _busy;

    internal bool TrySaveForWorkspaceClose()
    {
        if (_busy) return false;
        try { Save(); return true; }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "K8850 profiles"); return false; }
    }

    internal ReferenceSnapshot AssignmentSnapshot(int requestedLayer)
    {
        int layer = requestedLayer == 0 ? (int)_layer.Value : requestedLayer;
        return ProfileAssignmentSnapshot(_profile, layer);
    }

    internal static ReferenceSnapshot ProfileAssignmentSnapshot(K8850Profile profile, int layer)
    {
        string layerName = profile.LayerNames.GetValueOrDefault(layer, "");
        var rows = Enumerable.Range(1, 25).Select(slot =>
        {
            string key = $"{layer}:{slot}";
            string control = slot <= 16 ? $"Key {slot}" :
                $"Knob {(slot - 17) / 3 + 1} {new[] { "CCW", "Press", "CW" }[(slot - 17) % 3]}";
            return new ReferenceAssignment(control, profile.Bindings.GetValueOrDefault(key, ""),
                profile.Labels.GetValueOrDefault(key, ""));
        }).ToArray();
        return new ReferenceSnapshot($"K8850 — {profile.Name} — Layer {layer}" +
            (string.IsNullOrWhiteSpace(layerName) ? "" : $" ({layerName})"),
            "Local editor assignments, not verified device contents. Physical active layer cannot be detected; select it manually.", rows);
    }

    internal void RefreshWorkspaceDevices()
    {
        if (!_busy) RefreshDevices();
    }

    private void SelectMinecraftOptions()
    {
        using var dialog = new OpenFileDialog { Filter = "Minecraft options (options.txt)|options.txt|Text files (*.txt)|*.txt",
            FileName = "options.txt", CheckFileExists = true };
        if (!string.IsNullOrWhiteSpace(_store.MinecraftOptionsPath))
            dialog.InitialDirectory = Path.GetDirectoryName(_store.MinecraftOptionsPath);
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        string path = dialog.FileName;
        var stamp = GetOptionsStamp(path);
        bool sameInstance = string.Equals(path, _store.MinecraftOptionsPath, StringComparison.OrdinalIgnoreCase);
        var bindings = MinecraftBindings.Load(path, sameInstance ? _store.MinecraftClientJarPath : null);
        if (GetOptionsStamp(path) != stamp)
            throw new IOException("Minecraft saved options during reading. Please try again.");
        if (!sameInstance) _store.MinecraftClientJarPath = null;
        _store.MinecraftOptionsPath = path;
        AcceptMinecraftSnapshot(bindings, stamp);
        Save();
    }

    private void ShowMinecraftInstanceVersions()
    {
        if (string.IsNullOrWhiteSpace(_store.MinecraftOptionsPath))
        {
            MessageBox.Show(this, "Link the Minecraft instance options.txt first.");
            return;
        }
        string? client = _store.MinecraftClientJarPath ?? _minecraftBindings?.VanillaClientPath ??
            MinecraftBindings.FindVanillaClient(_store.MinecraftOptionsPath);
        var report = MinecraftInstanceVersions.Inspect(_store.MinecraftOptionsPath, client);
        using var dialog = new Form { Text = "Minecraft instance versions — read only",
            Size = new Size(720, 520), MinimumSize = new Size(460, 320), StartPosition = FormStartPosition.CenterParent };
        var body = new TextBox { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true,
            ScrollBars = ScrollBars.Both, WordWrap = false, Text = report };
        var bar = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, Padding = new Padding(5) };
        var copy = new Button { Text = "Copy report", AutoSize = true };
        copy.Click += (_, _) =>
        {
            try { Clipboard.SetText(report); }
            catch (Exception ex) { MessageBox.Show(dialog, ex.Message, "Copy report"); }
        };
        var close = new Button { Text = "Close", AutoSize = true };
        close.Click += (_, _) => dialog.Close();
        bar.Controls.AddRange(new Control[] { copy, close });
        dialog.Controls.Add(body);
        dialog.Controls.Add(bar);
        dialog.ShowDialog(this);
    }

    private void SelectMinecraftClient()
    {
        if (string.IsNullOrWhiteSpace(_store.MinecraftOptionsPath))
        {
            MessageBox.Show(this, "Link the Minecraft instance options.txt first.");
            return;
        }
        using var dialog = new OpenFileDialog { Filter = "Minecraft client JAR (*.jar)|*.jar",
            CheckFileExists = true, Title = "Select the matching vanilla Minecraft client JAR" };
        if (!string.IsNullOrWhiteSpace(_store.MinecraftClientJarPath))
            dialog.InitialDirectory = Path.GetDirectoryName(_store.MinecraftClientJarPath);
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        // Validate this archive contains the vanilla English resource before accepting it.
        using (var archive = System.IO.Compression.ZipFile.OpenRead(dialog.FileName))
            if (archive.GetEntry("assets/minecraft/lang/en_us.json") == null)
                throw new InvalidDataException("This JAR does not contain the vanilla English language resource.");
        string path = _store.MinecraftOptionsPath!;
        var stamp = GetOptionsStamp(path);
        var bindings = MinecraftBindings.Load(path, dialog.FileName);
        if (GetOptionsStamp(path) != stamp) throw new IOException("Minecraft saved options during reading. Try again.");
        _store.MinecraftClientJarPath = dialog.FileName;
        AcceptMinecraftSnapshot(bindings, stamp);
        Save();
    }

    private void RefreshMinecraftBindings()
    {
        if (string.IsNullOrWhiteSpace(_store.MinecraftOptionsPath))
        {
            SelectMinecraftOptions();
            return;
        }
        try
        {
            string path = _store.MinecraftOptionsPath!;
            var stamp = GetOptionsStamp(path);
            var bindings = MinecraftBindings.Load(path, _store.MinecraftClientJarPath); // Explicit refresh also rescans mod translations.
            if (GetOptionsStamp(path) != stamp) throw new IOException("Minecraft saved options during reading.");
            AcceptMinecraftSnapshot(bindings, stamp);
        }
        catch (Exception ex)
        {
            MarkMinecraftStale(ex.Message);
            throw;
        }
    }

    private void AcceptMinecraftSnapshot(MinecraftBindings bindings, OptionsStamp stamp)
    {
        _minecraftBindings = bindings;
        _loadedOptionsStamp = stamp;
        _pendingOptionsStamp = null;
        _minecraftStale = false;
        _minecraftStatus.Text = $"Minecraft refreshed {DateTime.Now:HH:mm:ss}: {bindings.Count} saved bindings; " +
            $"{bindings.TranslationCount} translated IDs; {bindings.UnreadableArchives} unreadable archives." +
            (bindings.VanillaClientPath == null ? " Vanilla client not located." : $" Vanilla client: {Path.GetFileName(bindings.VanillaClientPath)}.");
        RefreshLabels();
    }

    private void MarkMinecraftStale(string reason)
    {
        _minecraftStatus.Text = "Minecraft options unavailable or changing: " + reason +
            (_minecraftBindings != null ? " (showing last successful snapshot)" : "");
        if (!_minecraftStale)
        {
            _minecraftStale = true;
            RefreshLabels();
        }
    }

    private void PollMinecraftOptions()
    {
        if (_busy || IsDisposed || !_autoMinecraft.Checked || string.IsNullOrWhiteSpace(_store.MinecraftOptionsPath)) return;
        try
        {
            string path = _store.MinecraftOptionsPath!;
            var stamp = GetOptionsStamp(path);
            if (!_minecraftStale && _loadedOptionsStamp == stamp)
            {
                _pendingOptionsStamp = null;
                return;
            }
            if (_pendingOptionsStamp != stamp)
            {
                _pendingOptionsStamp = stamp;
                MarkMinecraftStale("waiting for the saved file to settle");
                return;
            }
            var snapshot = _minecraftBindings?.ReloadOptions(path) ?? MinecraftBindings.Load(path, _store.MinecraftClientJarPath);
            if (GetOptionsStamp(path) != stamp)
            {
                _pendingOptionsStamp = null;
                MarkMinecraftStale("file changed while reading");
                return;
            }
            AcceptMinecraftSnapshot(snapshot, stamp);
        }
        catch (Exception ex)
        {
            _pendingOptionsStamp = null;
            MarkMinecraftStale(ex.Message);
        }
    }

    private void FindUnusedGamingKeys()
    {
        if (_minecraftBindings is not { } bindings || _minecraftStale)
        {
            MessageBox.Show(this, "Link or refresh Minecraft options.txt and wait for a successful read first.");
            return;
        }
        using var dialog = new Form { Text = "Find unused gaming keys", Size = new Size(1100, 650),
            StartPosition = FormStartPosition.CenterParent, MinimumSize = new Size(750, 420) };
        var modifier = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 105 };
        modifier.Items.AddRange(new object[] { "None", "Ctrl", "Shift", "Alt", "RCtrl", "RShift", "RAlt" });
        modifier.SelectedIndex = 0;
        var onlyFree = new CheckBox { Text = "Only unused candidates", Checked = true, AutoSize = true };
        var includeOtherLayers = new CheckBox { Text = "Reserve keys on all layers", Checked = true, AutoSize = true };
        var header = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 72, Padding = new Padding(5) };
        header.Controls.AddRange(new Control[] { new Label { Text = "Modifier", AutoSize = true },
            modifier, onlyFree, includeOtherLayers });
        var summary = new Label { Dock = DockStyle.Top, Height = 62, Padding = new Padding(5) };
        var grid = new DataGridView { Dock = DockStyle.Fill, ReadOnly = true, AllowUserToAddRows = false,
            AllowUserToDeleteRows = false, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
            RowHeadersVisible = false, MultiSelect = false, SelectionMode = DataGridViewSelectionMode.FullRowSelect };
        foreach (var title in new[] { "Candidate", "Status", "Saved game actions", "Other modifiers / modifier key actions", "Other profile slots" })
            grid.Columns.Add(title, title);
        var footer = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 48 };
        var apply = new Button { Text = "Assign to selected macropad slot", AutoSize = true, Enabled = false };
        var cancel = new Button { Text = "Close", AutoSize = true, DialogResult = DialogResult.Cancel };
        footer.Controls.AddRange(new Control[] { apply, cancel });
        string destination = BindingKey;
        int destinationLayer = (int)_layer.Value;
        string? selectedBinding = null;
        void Refresh()
        {
            grid.Rows.Clear();
            int available = 0;
            var profileKeys = _profile.Bindings.Where(e => e.Key != destination &&
                (includeOtherLayers.Checked || e.Key.StartsWith(destinationLayer + ":", StringComparison.Ordinal)))
                .Select(e => (e.Key, Signature: MinecraftBindings.GetSignature(e.Value)))
                .Where(e => e.Signature != null).ToArray();
            string prefix = modifier.SelectedIndex == 0 ? "" : modifier.Text + "+";
            foreach (string key in GamingKeys)
            {
                string candidate = prefix + key;
                var usage = bindings.Inspect(candidate);
                if (usage == null) continue;
                var sameSlots = profileKeys.Where(e => string.Equals(e.Signature, usage.Signature, StringComparison.OrdinalIgnoreCase))
                    .Select(e => e.Key).ToArray();
                bool free = usage.ExactActions.Count == 0 && usage.OtherModifierActions.Count == 0 &&
                    usage.ModifierKeyActions.Count == 0 && sameSlots.Length == 0;
                if (free) available++;
                if (onlyFree.Checked && !free) continue;
                string state = free ? "Unused in saved data" :
                    usage.ExactActions.Count > 0 || sameSlots.Length > 0 ? "Already assigned" : "Possible conflict";
                string other = string.Join("; ", usage.OtherModifierActions.Select(bindings.Describe)
                    .Concat(usage.ModifierKeyActions.Select(id => "Modifier key: " + bindings.Describe(id))));
                int index = grid.Rows.Add(candidate, state, string.Join("; ", usage.ExactActions.Select(bindings.Describe)),
                    other, string.Join(", ", sameSlots));
                grid.Rows[index].Tag = candidate;
            }
            summary.Text = $"{available} of {GamingKeys.Length} candidates unused in saved data for this modifier. Destination: {destination}.\n" +
                "Saved options and local profile only; game contexts, unsupported macros and unknown hardware may differ.";
            apply.Enabled = grid.SelectedRows.Count == 1;
        }
        modifier.SelectedIndexChanged += (_, _) => Refresh();
        onlyFree.CheckedChanged += (_, _) => Refresh();
        includeOtherLayers.CheckedChanged += (_, _) => Refresh();
        grid.SelectionChanged += (_, _) => apply.Enabled = grid.SelectedRows.Count == 1;
        apply.Click += (_, _) =>
        {
            if (grid.SelectedRows.Count != 1 || grid.SelectedRows[0].Tag is not string candidate) return;
            string state = Convert.ToString(grid.SelectedRows[0].Cells[1].Value) ?? "";
            if ((_profile.Bindings.ContainsKey(destination) || state != "Unused in saved data") &&
                MessageBox.Show(dialog, $"Assign {candidate} to {destination}? Existing assignment will be replaced if present. Review any conflicts first.",
                    "Confirm local assignment", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
            selectedBinding = candidate;
            dialog.DialogResult = DialogResult.OK;
        };
        dialog.Controls.Add(grid);
        dialog.Controls.Add(footer);
        dialog.Controls.Add(summary);
        dialog.Controls.Add(header);
        dialog.CancelButton = cancel;
        Refresh();
        if (dialog.ShowDialog(this) != DialogResult.OK || selectedBinding == null) return;
        K8850Binding.Encode((int)_slot.Value, destinationLayer, selectedBinding);
        EditLocal("Assign gaming key", () => _profile.Bindings[destination] = selectedBinding);
        ShowBinding();
        _status.Text = $"Assigned {selectedBinding} locally to {destination}. Existing action label retained; configure Minecraft separately and upload when ready.";
    }

    private void BrowseMinecraftActions()
    {
        if (_minecraftBindings is not { } bindings || _minecraftStale)
        {
            MessageBox.Show(this, "Link or refresh Minecraft options.txt and wait for a successful read first.");
            return;
        }
        using var dialog = new Form { Text = "Minecraft saved actions", Size = new Size(1100, 650),
            MinimumSize = new Size(760, 360), StartPosition = FormStartPosition.CenterParent };
        var search = new TextBox { Width = 245, PlaceholderText = "Search action, key or ID" };
        var conflicts = new CheckBox { Text = "Shared saved keys only", AutoSize = true };
        var assigned = new CheckBox { Text = "On this macropad profile only", AutoSize = true };
        var clear = new Button { Text = "Clear filters", AutoSize = true };
        var header = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 65, Padding = new Padding(5) };
        header.Controls.AddRange(new Control[] { search, conflicts, assigned, clear });
        var filterBar = new Panel { Dock = DockStyle.Top, Height = 32 };
        var resultCount = new Label { Dock = DockStyle.Bottom, Height = 26, TextAlign = ContentAlignment.MiddleLeft,
            Padding = new Padding(5, 0, 0, 0) };
        var grid = new DataGridView { Dock = DockStyle.Fill, ReadOnly = true, AllowUserToAddRows = false,
            AllowUserToDeleteRows = false, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
            RowHeadersVisible = false, SelectionMode = DataGridViewSelectionMode.FullRowSelect };
        string[] titles = { "Action", "Saved input", "Macropad slots", "Shared count", "Translation ID" };
        string[] hints = { "Filter action", "Filter input", "Filter slots", "Count", "Filter ID" };
        float[] weights = { 30, 19, 15, 11, 25 };
        var filters = new TextBox[titles.Length];
        for (int i = 0; i < titles.Length; i++)
        {
            grid.Columns.Add(titles[i], titles[i]);
            grid.Columns[i].FillWeight = weights[i];
            grid.Columns[i].SortMode = DataGridViewColumnSortMode.Automatic;
            filters[i] = new TextBox { PlaceholderText = hints[i], AccessibleName = "Filter " + titles[i] };
            filterBar.Controls.Add(filters[i]);
        }
        var slots = _profile.Bindings.Select(e => (e.Key, Signature: MinecraftBindings.GetSignature(e.Value)))
            .Where(e => e.Signature != null)
            .ToLookup(e => e.Signature!, e => e.Key, StringComparer.OrdinalIgnoreCase);
        var entries = bindings.Entries.OrderBy(e => e.Description, StringComparer.OrdinalIgnoreCase).ToArray();
        foreach (var entry in entries)
            grid.Rows.Add(entry.Description, entry.Input, string.Join(", ", slots[entry.Signature]),
                entry.SharedCount, entry.Id);

        void AlignFilters()
        {
            if (!grid.IsHandleCreated) return;
            for (int i = 0; i < filters.Length; i++)
            {
                Rectangle column = grid.GetColumnDisplayRectangle(i, true);
                filters[i].Visible = column.Width > 4;
                if (column.Width > 4)
                    filters[i].SetBounds(column.Left + 2, 3, column.Width - 4, filters[i].PreferredHeight);
            }
        }
        bool clearing = false;
        void Refresh()
        {
            if (clearing) return;
            grid.CurrentCell = null;
            grid.ClearSelection();
            string query = search.Text.Trim();
            string[] columnQueries = filters.Select(f => f.Text.Trim()).ToArray();
            int shown = 0;
            foreach (DataGridViewRow row in grid.Rows)
            {
                string[] values = row.Cells.Cast<DataGridViewCell>()
                    .Select(c => Convert.ToString(c.Value, System.Globalization.CultureInfo.InvariantCulture) ?? "").ToArray();
                int sharedCount = (int)row.Cells[3].Value!;
                bool matches = MinecraftSavedActionFilter.Matches(values, sharedCount, query, columnQueries,
                    conflicts.Checked, assigned.Checked);
                row.Visible = matches;
                if (matches) shown++;
            }
            resultCount.Text = $"Showing {shown:N0} of {entries.Length:N0} saved actions";
            AlignFilters();
        }
        search.TextChanged += (_, _) => Refresh();
        conflicts.CheckedChanged += (_, _) => Refresh();
        assigned.CheckedChanged += (_, _) => Refresh();
        foreach (var filter in filters) filter.TextChanged += (_, _) => Refresh();
        clear.Click += (_, _) =>
        {
            clearing = true;
            try
            {
                search.Clear();
                conflicts.Checked = false;
                assigned.Checked = false;
                foreach (var filter in filters) filter.Clear();
            }
            finally { clearing = false; }
            Refresh();
        };
        grid.ColumnWidthChanged += (_, _) => AlignFilters();
        grid.Scroll += (_, _) => AlignFilters();
        grid.SizeChanged += (_, _) => AlignFilters();
        dialog.Controls.Add(grid);
        dialog.Controls.Add(resultCount);
        dialog.Controls.Add(filterBar);
        dialog.Controls.Add(header);
        dialog.Shown += (_, _) => { AlignFilters(); search.Focus(); };
        Refresh();
        dialog.ShowDialog(this);
    }

    private void SuggestMinecraftLabels()
    {
        if (_minecraftBindings is not { } bindings || _minecraftStale)
        {
            MessageBox.Show(this, "Link or refresh Minecraft options.txt and wait for a successful read first.");
            return;
        }
        var suggestions = new List<(string Key, string Label, string Binding)>();
        foreach (var entry in _profile.Bindings)
        {
            if (!string.IsNullOrWhiteSpace(_profile.Labels.GetValueOrDefault(entry.Key))) continue;
            var matches = bindings.Match(entry.Value);
            if (matches.Count != 1) continue;
            string description = bindings.Describe(matches[0]);
            if (description == matches[0]) continue; // Do not replace a blank label with an unresolved identifier.
            suggestions.Add((entry.Key, description.Length > 100 ? description[..100] : description, entry.Value));
        }
        if (suggestions.Count == 0)
        {
            MessageBox.Show(this, "No empty labels have a single translated Minecraft match.");
            return;
        }
        using var dialog = new Form { Text = "Suggest Minecraft labels", Size = new Size(680, 500),
            StartPosition = FormStartPosition.CenterParent };
        var list = new CheckedListBox { Dock = DockStyle.Fill, CheckOnClick = true, HorizontalScrollbar = true };
        foreach (var item in suggestions)
            list.Items.Add($"{item.Key} ({item.Binding}): {item.Label}", true);
        var footer = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 45 };
        var apply = new Button { Text = "Apply checked labels locally", AutoSize = true, DialogResult = DialogResult.OK };
        var cancel = new Button { Text = "Cancel", AutoSize = true, DialogResult = DialogResult.Cancel };
        footer.Controls.AddRange(new Control[] { apply, cancel });
        dialog.Controls.Add(list);
        dialog.Controls.Add(footer);
        dialog.CancelButton = cancel;
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        EditLocal("Apply Minecraft label suggestions", () => {
            foreach (int index in list.CheckedIndices)
            {
                var item = suggestions[index];
                _profile.Labels[item.Key] = item.Label;
            }
        });
        ShowBinding();
        _status.Text = $"Applied {list.CheckedIndices.Count} local labels. No hardware or Minecraft files changed.";
    }

    private void Save() { History.BreakGroup(); _store.Save(); }
    private string? NewName(string initial = "")
    {
        using var dialog = new Form { Text = "Profile name", Size = new Size(420, 150),
            FormBorderStyle = FormBorderStyle.FixedDialog, StartPosition = FormStartPosition.CenterParent,
            MinimizeBox = false, MaximizeBox = false };
        var panel = new FlowLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(12) };
        var name = new TextBox { Width = 365, Text = initial, MaxLength = 100 };
        var ok = new Button { Text = "OK", AutoSize = true };
        var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, AutoSize = true };
        panel.Controls.AddRange(new Control[] { name, ok, cancel });
        dialog.Controls.Add(panel);
        dialog.AcceptButton = ok;
        dialog.CancelButton = cancel;
        ok.Click += (_, _) => {
            if (string.IsNullOrWhiteSpace(name.Text) || _store.Profiles.Any(p =>
                p.Name.Equals(name.Text.Trim(), StringComparison.OrdinalIgnoreCase)))
            {
                MessageBox.Show(dialog, "Enter a unique profile name.");
                return;
            }
            dialog.DialogResult = DialogResult.OK;
        };
        name.SelectAll();
        return dialog.ShowDialog(this) == DialogResult.OK ? name.Text.Trim() : null;
    }
    private void CreateProfile(bool clone)
    {
        string? name = NewName(clone ? _profile.Name + " copy" : "");
        if (name == null) return;
        var p = new K8850Profile { Name = name, Bindings = clone ? new(_profile.Bindings) : new(),
            LayerNames = clone ? new(_profile.LayerNames) : new(), Labels = clone ? new(_profile.Labels) : new() };
        _store.Profiles.Add(p); _store.Active = p.Name; Save(); ReloadProfiles();
    }
    private void ReviewLegacyLayers()
    {
        var layers = _profile.LegacyLayers();
        if (layers.Length == 0)
        {
            MessageBox.Show(this, "This profile contains only supported layers 1–3.", "Legacy layers");
            return;
        }
        using var dialog = new Form { Text = "Legacy local profile layers", Size = new Size(780, 500),
            StartPosition = FormStartPosition.CenterParent };
        var info = new Label { Dock = DockStyle.Top, Height = 76, Text =
            $"Profile: {_profile.Name}\r\nLegacy layers: {string.Join(", ", layers)}. These entries are retained locally but never uploaded.\r\n" +
            "Use Profile > Create three-layer profile copy... if you want a clean copy. The original remains unchanged." };
        var grid = new DataGridView { Dock = DockStyle.Fill, ReadOnly = true, AllowUserToAddRows = false,
            AllowUserToDeleteRows = false, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
            RowHeadersVisible = false };
        foreach (var name in new[] { "Layer:slot", "Layer name", "Assignment", "Action label" })
            grid.Columns.Add(name, name);
        foreach (int layer in layers)
        {
            var keys = _profile.Bindings.Keys.Concat(_profile.Labels.Keys).Distinct()
                .Where(k => K8850Profiles.ParseSlot(k).Layer == layer)
                .OrderBy(k => K8850Profiles.ParseSlot(k).Slot).ToArray();
            if (keys.Length == 0) grid.Rows.Add($"{layer}:—", _profile.LayerNames.GetValueOrDefault(layer, ""), "", "");
            else foreach (var key in keys)
                grid.Rows.Add(key, _profile.LayerNames.GetValueOrDefault(layer, ""),
                    _profile.Bindings.GetValueOrDefault(key, ""), _profile.Labels.GetValueOrDefault(key, ""));
        }
        dialog.Controls.Add(grid);
        dialog.Controls.Add(info);
        dialog.ShowDialog(this);
    }

    private void CreateSupportedCopy()
    {
        if (_profile.LegacyLayers().Length == 0)
        {
            MessageBox.Show(this, "This profile already contains only supported layers 1–3.", "Three-layer profile");
            return;
        }
        string? name = NewName(_profile.Name + " (layers 1-3)");
        if (name == null) return;
        var copy = _profile.SupportedCopy(name);
        if (MessageBox.Show(this, $"Create '{name}' with {copy.Bindings.Count} supported assignments?\r\n" +
            $"The original profile '{_profile.Name}', including legacy data, will be retained. No hardware will be written.",
            "Create local three-layer copy", MessageBoxButtons.YesNo, MessageBoxIcon.Question,
            MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
        string previous = _store.Active;
        _store.Profiles.Add(copy);
        _store.Active = copy.Name;
        try { Save(); }
        catch { _store.Profiles.Remove(copy); _store.Active = previous; throw; }
        ReloadProfiles();
        _status.Text = $"Created '{name}' with layers 1–3 only. Original retained; hardware unchanged.";
    }

    private void CopyLayer()
    {
        using var dialog = new Form { Text = "Copy hardware layer", Size = new Size(460, 250),
            StartPosition = FormStartPosition.CenterParent };
        var panel = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown,
            WrapContents = false, Padding = new Padding(12) };
        dialog.Controls.Add(panel);
        int source = (int)_layer.Value;
        var destination = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 350 };
        var targets = Enumerable.Range(1, 3).Where(n => n != source).ToArray();
        foreach (int n in targets) destination.Items.Add($"Layer {n}: {_profile.LayerNames.GetValueOrDefault(n, "")}");
        destination.SelectedIndex = 0;
        panel.Controls.Add(new Label { Text = $"Copy layer {source} to:", AutoSize = true });
        panel.Controls.Add(destination);
        var replace = new CheckBox { Text = "Replace existing local destination assignments", AutoSize = true };
        var copyName = new CheckBox { Text = "Copy layer name", AutoSize = true };
        panel.Controls.Add(replace);
        panel.Controls.Add(copyName);
        var ok = new Button { Text = "Copy locally", DialogResult = DialogResult.OK, AutoSize = true };
        var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, AutoSize = true };
        panel.Controls.Add(ok);
        panel.Controls.Add(cancel);
        dialog.AcceptButton = ok;
        dialog.CancelButton = cancel;
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        int target = targets[destination.SelectedIndex];
        var entries = Enumerable.Range(1, 25).Select(slot => (Slot: slot, Key: $"{source}:{slot}"))
            .Where(x => _profile.Bindings.ContainsKey(x.Key))
            .Select(x => (x.Slot, Binding: _profile.Bindings[x.Key], Label: _profile.Labels.GetValueOrDefault(x.Key, "")))
            .Where(x => replace.Checked || !_profile.Bindings.ContainsKey($"{target}:{x.Slot}")).ToArray();
        foreach (var entry in entries) K8850Binding.Encode(entry.Slot, target, entry.Binding);
        if (replace.Checked && entries.Any(x => _profile.Bindings.ContainsKey($"{target}:{x.Slot}")) &&
            MessageBox.Show(this, $"Replace overlapping assignments on layer {target}? Unknown source slots will not erase destination slots.",
                "Confirm layer copy", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
        EditLocal("Copy layer", () => {
            foreach (var entry in entries)
                SetLocalAssignment(_profile, $"{target}:{entry.Slot}", entry.Binding, entry.Label);
            if (copyName.Checked)
            {
                if (_profile.LayerNames.TryGetValue(source, out var name)) _profile.LayerNames[target] = name;
                else _profile.LayerNames.Remove(target);
            }
        });
        _layer.Value = target;
        ShowBinding();
        _status.Text = $"Copied {entries.Length} local assignments from layer {source} to {target}. No hardware written.";
    }

    private void GenerateGamingProfile()
    {
        using var dialog = new Form { Text = "Generate gaming profile", Size = new Size(530, 430),
            StartPosition = FormStartPosition.CenterParent };
        var panel = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown,
            WrapContents = false, AutoScroll = true, Padding = new Padding(12) };
        dialog.Controls.Add(panel);
        var name = new TextBox { Width = 300, Text = "Gaming" };
        var layer = new NumericUpDown { Minimum = 1, Maximum = 3, Value = _layer.Value };
        panel.Controls.Add(new Label { Text = "New profile name", AutoSize = true });
        panel.Controls.Add(name);
        panel.Controls.Add(new Label { Text = "Target layer", AutoSize = true });
        panel.Controls.Add(layer);
        panel.Controls.Add(new Label { Text = "Choose one optional modifier for five additional encoder actions:", AutoSize = true });
        var choices = new[] { "Ctrl", "Shift", "Alt", "Win", "RCtrl", "RShift", "RAlt", "RWin" }
            .Select(m => new CheckBox { Text = m, AutoSize = true }).ToArray();
        var row = new FlowLayoutPanel { Width = 460, AutoSize = true };
        row.Controls.AddRange(choices);
        panel.Controls.Add(row);
        var preview = new Label { AutoSize = true, MaximumSize = new Size(460, 0) };
        panel.Controls.Add(preview);
        string? Modifier() => choices.FirstOrDefault(c => c.Checked)?.Text;
        void Preview() => preview.Text = "K1–K12: F13–F24\nK13–K16: International 1–4\\n" +
            "R1 CCW / Press / CW: International 5 / 6 / Language 3\nR2 CCW: Language 4\\n" +
            (Modifier() is string m ? $"Remaining five actions: {m}+F13 through {m}+F17 (game chord support not guaranteed)." :
                "Remaining five actions: unknown / not written.") +
            "\nCreates a new local profile only. Existing profiles and hardware are unchanged.";
        foreach (var choice in choices) choice.CheckedChanged += (_, _) => {
            if (choice.Checked)
                foreach (var other in choices.Where(c => c != choice)) other.Checked = false;
            Preview();
        };
        Preview();
        var create = new Button { Text = "Create local profile", AutoSize = true };
        var cancel = new Button { Text = "Cancel", AutoSize = true, DialogResult = DialogResult.Cancel };
        panel.Controls.Add(create);
        panel.Controls.Add(cancel);
        dialog.CancelButton = cancel;
        create.Click += (_, _) =>
        {
            string title = name.Text.Trim();
            if (title.Length == 0 || _store.Profiles.Any(p => p.Name.Equals(title, StringComparison.OrdinalIgnoreCase)))
            {
                MessageBox.Show(dialog, "Enter a unique profile name.");
                return;
            }
            dialog.DialogResult = DialogResult.OK;
        };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        var profile = new K8850Profile { Name = name.Text.Trim() };
        int targetLayer = (int)layer.Value;
        for (int i = 0; i < GamingKeys.Length; i++)
            profile.Bindings[$"{targetLayer}:{i + 1}"] = GamingKeys[i];
        if (Modifier() is string modifier)
            for (int i = 0; i < 5; i++)
                profile.Bindings[$"{targetLayer}:{21 + i}"] = $"{modifier}+F{13 + i}";
        foreach (var entry in profile.Bindings)
            K8850Binding.Encode(int.Parse(entry.Key.Split(':')[1]), targetLayer, entry.Value);
        _store.Profiles.Add(profile);
        _store.Active = profile.Name;
        Save();
        ReloadProfiles();
        _layer.Value = targetLayer;
        _status.Text = $"Created {profile.Bindings.Count} local gaming assignments. Review before uploading.";
    }

    private void ShowLayerHelp()
    {
        MessageBox.Show(this,
            "This 4x4/3-knob device has three usable hardware layers (75 actions).\r\n\r\n" +
            "Edit layer selects the programming target. Use the physical layer button to cycle the active hardware layer. " +
            "The application cannot currently read or switch the active layer.\r\n\r\n" +
            "Older local profiles may contain experimental layers above 3. These are preserved and excluded from upload. " +
            "Use Profile > Review legacy layers... or create a three-layer copy. " +
            "RGB configuration and the additional hardware switch remain under investigation.",
            "Hardware layers", MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    private void ExportProfile()
    {
        using var dialog = new SaveFileDialog { Filter = "K8850 profile (*.json)|*.json", DefaultExt = "json",
            AddExtension = true, FileName = "k8850-profile.json" };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        File.WriteAllText(dialog.FileName, System.Text.Json.JsonSerializer.Serialize(_profile,
            new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
        _status.Text = "Exported local profile.";
    }

    private void ImportProfile()
    {
        using var dialog = new OpenFileDialog { Filter = "K8850 profile (*.json)|*.json", CheckFileExists = true };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        var profile = System.Text.Json.JsonSerializer.Deserialize<K8850Profile>(File.ReadAllText(dialog.FileName))
            ?? throw new InvalidDataException("Invalid profile file.");
        if (string.IsNullOrWhiteSpace(profile.Name) || profile.Bindings == null)
            throw new InvalidDataException("Profile name or bindings missing.");
        foreach (var entry in profile.Bindings)
        {
            var (layer, slot) = K8850Profiles.ParseSlot(entry.Key);
            K8850Binding.Encode(slot, layer, entry.Value);
        }
        profile.LayerNames ??= new();
        profile.Labels ??= new();
        foreach (var key in profile.Labels.Keys) K8850Profiles.ParseSlot(key);
        if (profile.Labels.Values.Any(v => v == null) || profile.LayerNames.Values.Any(v => v == null))
            throw new InvalidDataException("Profile contains null labels.");
        string original = profile.Name.Trim();
        profile.Name = original;
        for (int i = 2; _store.Profiles.Any(p => p.Name.Equals(profile.Name, StringComparison.OrdinalIgnoreCase)); i++)
            profile.Name = $"{original} ({i})";
        if (MessageBox.Show(this, $"Import {profile.Bindings.Count} assignments as '{profile.Name}'? No hardware will be written.",
            "Import profile", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
        _store.Profiles.Add(profile);
        _store.Active = profile.Name;
        Save();
        ReloadProfiles();
        _status.Text = "Imported local profile. Review before uploading.";
    }

    private void ValidateProfile()
    {
        var issues = new List<string>();
        var packets = new Dictionary<string, List<string>>();
        var gaming = new Dictionary<string, List<string>>();
        foreach (var entry in _profile.Bindings)
        {
            try
            {
                var (layer, slot) = K8850Profiles.ParseSlot(entry.Key);
                var report = K8850Binding.Encode(slot, layer, entry.Value);
                string label = $"Layer {layer}, slot {slot}: {entry.Value}";
                if (layer > 3) issues.Add("Unsupported hardware layer: " + label);
                report[2] = 0; // Ignore slot, but keep layer and action bytes.
                string signature = Convert.ToHexString(report);
                if (!packets.TryGetValue(signature, out var matches))
                    packets[signature] = matches = new();
                matches.Add(label);
                // Observed Minecraft aliases, not general Windows equivalence.
                if (report[4] == 1 && report[6] == 1 && report[9] is 0x73 or 0x94)
                {
                    string alias = $"{layer}:F24";
                    if (!gaming.TryGetValue(alias, out var aliases)) gaming[alias] = aliases = new();
                    aliases.Add(label);
                }
                if (report[4] == 2 && report[9] is 0xb5 or 0xb6 && report[12] == 0)
                {
                    string alias = $"{layer}:MediaTrack";
                    if (!gaming.TryGetValue(alias, out var aliases)) gaming[alias] = aliases = new();
                    aliases.Add(label);
                }
            }
            catch (Exception ex) { issues.Add($"Invalid {entry.Key}: {entry.Value} — {ex.Message}"); }
        }
        foreach (var matches in packets.Values.Where(v => v.Count > 1))
            issues.Add("Duplicate encoded assignment: " + string.Join("; ", matches));
        foreach (var matches in gaming.Values.Where(v => v.Count > 1))
            issues.Add("Possible Minecraft input collision: " + string.Join("; ", matches));
        using var dialog = new Form { Text = "Profile validation", Size = new Size(720, 460),
            StartPosition = FormStartPosition.CenterParent };
        var output = new TextBox { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true,
            ScrollBars = ScrollBars.Vertical, WordWrap = true,
            Text = $"Profile: {_profile.Name}\r\nConfigured assignments: {_profile.Bindings.Count}\r\n" +
                (issues.Count == 0 ? "No encoding errors or known duplicate assignments found." :
                    string.Join("\r\n\r\n", issues)) +
                "\r\n\r\nValidation is local only. Unknown hardware slots and game-specific modifier conflicts cannot be checked." };
        dialog.Controls.Add(output);
        dialog.ShowDialog(this);
    }

    private void ReloadProfiles()
    {
        _loading = true;
        _profiles.Items.Clear();
        _profiles.DisplayMember = nameof(K8850Profile.Name);
        foreach (var p in _store.Profiles) _profiles.Items.Add(p);
        _profile = _store.Profiles.First(p => p.Name == _store.Active);
        _profiles.SelectedItem = _profile;
        _loading = false;
        ShowBinding();
    }
    private void ShowBinding()
    {
        _loading = true;
        _layerName.Text = _profile.LayerNames.GetValueOrDefault((int)_layer.Value, "");
        _actionLabel.Text = _profile.Labels.GetValueOrDefault(BindingKey, "");
        var value = _profile.Bindings.GetValueOrDefault(BindingKey, "");
        var baseKey = SplitModifiers(value).Key;
        var category = Media.Contains(value, StringComparer.OrdinalIgnoreCase) ? "Multimedia" :
            (MouseActions.Contains(value, StringComparer.OrdinalIgnoreCase) || value.StartsWith("Mouse:", StringComparison.OrdinalIgnoreCase)) ? "Mouse" :
            value.StartsWith("hex:", StringComparison.OrdinalIgnoreCase) ? "Advanced / hex" :
            GamingKeys.Contains(baseKey, StringComparer.OrdinalIgnoreCase) ? GamingCategory :
            ExtendedKeyboard.Contains(baseKey, StringComparer.OrdinalIgnoreCase) ? "Extended keyboard" : "Keyboard";
        ConfigureEditor(category, value);
        _loading = false;
        RefreshLabels();
    }
    private static bool IsKeyboardCategory(string category) =>
        category is "Keyboard" or "Extended keyboard" or GamingCategory;

    private static (string Key, string[] Modifiers) SplitModifiers(string value)
    {
        if (value.Contains(',')) return (value, Array.Empty<string>());
        var parts = value.Split('+', StringSplitOptions.TrimEntries);
        var known = new[] { "Ctrl", "Shift", "Alt", "Win", "RCtrl", "RShift", "RAlt", "RWin" };
        if (parts.Length > 1 && parts.Take(parts.Length - 1).All(p => known.Contains(p, StringComparer.OrdinalIgnoreCase)))
            return (parts[^1], parts[..^1]);
        return (value, Array.Empty<string>());
    }

    private void StoreEditorBinding()
    {
        if (!IsKeyboardCategory(_category.Text)) return;
        string key = _tokens.Text.Trim();
        if (_category.Text == GamingCategory)
        {
            int index = _tokens.SelectedIndex;
            if (index < 0) return;
            key = GamingKeys[index];
        }
        if (key.Length == 0) return;
        var modifiers = _modifierChecks.Where(c => c.Checked).Select(c => c.Text).ToArray();
        if (modifiers.Length > 0 && (key.Contains('+') || key.Contains(',')))
        {
            _status.Text = "Use modifier checkboxes with a single key, or clear them to enter a shortcut or sequence.";
            return;
        }
        EditLocal("Edit keyboard assignment", () => _profile.Bindings[BindingKey] = string.Join("+", modifiers.Append(key)),
            _tokens.ContainsFocus && _tokens.DropDownStyle != ComboBoxStyle.DropDownList ? $"binding:{BindingKey}" : null);
        RefreshLabels();
    }

    private void ConfigureEditor(string category, string value)
    {
        _category.SelectedItem = category;
        bool keyboard = IsKeyboardCategory(category);
        var split = keyboard ? SplitModifiers(value) : (Key: value, Modifiers: Array.Empty<string>());
        _modifiers.Enabled = keyboard;
        foreach (var check in _modifierChecks)
            check.Checked = split.Modifiers.Contains(check.Text, StringComparer.OrdinalIgnoreCase);
        value = split.Key;
        _tokens.Items.Clear();
        bool fixedList = category is "Multimedia" or "Mouse" or GamingCategory;
        _tokens.DropDownStyle = fixedList ? ComboBoxStyle.DropDownList : ComboBoxStyle.DropDown;
        _tokens.Items.AddRange(category switch {
            GamingCategory => GamingLabels, "Multimedia" => Media, "Mouse" => MouseActions, "Keyboard" => Keyboard, "Extended keyboard" => ExtendedKeyboard, _ => Array.Empty<string>()
        });
        if (fixedList)
        {
            int index = Array.FindIndex(category == GamingCategory ? GamingKeys : category == "Multimedia" ? Media : MouseActions,
                x => x.Equals(value, StringComparison.OrdinalIgnoreCase));
            if (category == "Mouse" && index < 0 && value.StartsWith("Mouse:", StringComparison.OrdinalIgnoreCase))
                index = _tokens.Items.Add(value);
            _tokens.SelectedIndex = index;
        }
        else _tokens.Text = category == "Advanced / hex" && value.StartsWith("hex:", StringComparison.OrdinalIgnoreCase)
            ? value[4..].Trim() : value;
        _capture.Enabled = category is "Keyboard" or "Extended keyboard";
        _capture.Visible = _capture.Enabled;
        _configureAction.Visible = keyboard || category == "Mouse";
        _configureAction.Text = category == "Mouse" ? "Configure mouse..." : "Edit macro...";
        _modifiers.Visible = keyboard;
    }

    private void EditMouseAction()
    {
        string? binding = K8850MouseDialog.Edit(this, _profile.Bindings.GetValueOrDefault(BindingKey));
        if (binding == null) return;
        K8850Binding.Encode((int)_slot.Value, (int)_layer.Value, binding);
        EditLocal("Configure mouse action", () => _profile.Bindings[BindingKey] = binding);
        ShowBinding();
        _status.Text = "Mouse action edited locally. Review before uploading.";
    }

    private void EditMacroSequence()
    {
        string? binding = K8850MacroDialog.Edit(this, _profile.Bindings.GetValueOrDefault(BindingKey),
            Keyboard.Concat(ExtendedKeyboard));
        if (binding == null) return;
        K8850Binding.Encode((int)_slot.Value, (int)_layer.Value, binding);
        EditLocal("Edit macro sequence", () => _profile.Bindings[BindingKey] = binding);
        ShowBinding();
        _status.Text = "Keyboard macro edited locally. Review before uploading.";
    }

    private void CaptureShortcut()
    {
        using var dialog = new Form { Text = "Capture keyboard shortcut", Size = new Size(420, 150),
            StartPosition = FormStartPosition.CenterParent, KeyPreview = true };
        dialog.Controls.Add(new Label { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter,
            Text = "Press a key or shortcut. Close this window to cancel." });
        string? captured = null;
        dialog.KeyDown += (_, e) => {
            e.Handled = e.SuppressKeyPress = true;
            if (e.KeyCode is Keys.ControlKey or Keys.ShiftKey or Keys.Menu or Keys.LWin or Keys.RWin) return;
            string key = e.KeyCode switch {
                >= Keys.D0 and <= Keys.D9 => ((int)e.KeyCode - (int)Keys.D0).ToString(),
                Keys.Return => "Enter", Keys.Prior => "PageUp", Keys.Next => "PageDown",
                _ => e.KeyCode.ToString()
            };
            var chord = (e.Control ? "Ctrl+" : "") + (e.Shift ? "Shift+" : "") +
                (e.Alt ? "Alt+" : "") + key;
            try { K8850Binding.Encode((int)_slot.Value, (int)_layer.Value, chord); }
            catch (Exception ex) { MessageBox.Show(dialog, ex.Message); return; }
            captured = chord;
            dialog.DialogResult = DialogResult.OK;
        };
        if (dialog.ShowDialog(this) == DialogResult.OK && captured != null)
        {
            EditLocal("Capture shortcut", () => _profile.Bindings[BindingKey] = captured);
            ShowBinding();
        }
    }

    private void ConfigureSlotButton(Button button, int slot)
    {
        Point? dragStart = null;
        button.Click += (_, _) => _slot.Value = slot;
        button.AllowDrop = true;
        button.MouseDown += (_, e) => dragStart = e.Button == MouseButtons.Left ? e.Location : null;
        button.MouseUp += (_, _) => dragStart = null;
        button.MouseMove += (_, e) =>
        {
            if (_busy || dragStart is not Point start || e.Button != MouseButtons.Left) return;
            var size = SystemInformation.DragSize;
            var threshold = new Rectangle(start.X - size.Width / 2, start.Y - size.Height / 2, size.Width, size.Height);
            if (threshold.Contains(e.Location)) return;
            dragStart = null;
            if (!_profile.Bindings.ContainsKey($"{_layer.Value}:{slot}")) return;
            _dragAssignment = new DragAssignment(_profile, (int)_layer.Value, slot);
            try
            {
                var data = new DataObject();
                data.SetData(SlotDragFormat, false, "slot");
                button.DoDragDrop(data, DragDropEffects.Copy | DragDropEffects.Move);
            }
            finally { _dragAssignment = null; }
        };
        void UpdateEffect(DragEventArgs e)
        {
            e.Effect = DragDropEffects.None;
            if (_busy || e.Data?.GetDataPresent(SlotDragFormat, false) != true || _dragAssignment is not { } drag ||
                !ReferenceEquals(drag.Profile, _profile) || drag.Layer != (int)_layer.Value || drag.Slot == slot ||
                !_profile.Bindings.ContainsKey($"{drag.Layer}:{drag.Slot}")) return;
            bool copy = (e.KeyState & 8) != 0 || !_profile.Bindings.ContainsKey($"{drag.Layer}:{slot}");
            e.Effect = copy ? DragDropEffects.Copy : DragDropEffects.Move;
        }
        button.DragEnter += (_, e) => UpdateEffect(e);
        button.DragOver += (_, e) => UpdateEffect(e);
        button.DragDrop += (_, e) =>
        {
            UpdateEffect(e);
            if (e.Effect == DragDropEffects.None || e.Data?.GetDataPresent(SlotDragFormat, false) != true || _dragAssignment is not { } drag) return;
            string source = $"{drag.Layer}:{drag.Slot}", destination = $"{drag.Layer}:{slot}";
            bool copy = e.Effect == DragDropEffects.Copy;
            try
            {
                string binding = _profile.Bindings[source];
                string? label = _profile.Labels.GetValueOrDefault(source);
                string? previous = _profile.Bindings.GetValueOrDefault(destination);
                string? previousLabel = _profile.Labels.GetValueOrDefault(destination);
                K8850Binding.Encode(slot, drag.Layer, binding);
                if (!copy && previous != null) K8850Binding.Encode(drag.Slot, drag.Layer, previous);
                if (previous != null && MessageBox.Show(this,
                    copy ? "Replace destination assignment and label?" : "Swap the two assignments and labels?",
                    "Confirm local drag edit", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
                EditLocal(copy ? "Drag copy assignment" : "Drag swap assignments", () => {
                    if (!copy) SetLocalAssignment(_profile, source, previous, previousLabel);
                    SetLocalAssignment(_profile, destination, binding, label);
                });
                _slot.Value = slot;
                ShowBinding();
                _status.Text = copy ? "Copied local assignment by dragging. Review before uploading." :
                    "Swapped local assignments by dragging. Review before uploading.";
            }
            catch (Exception ex) { MessageBox.Show(this, ex.Message); }
        };
    }

    private void CopyAssignment()
    {
        if (!_profile.Bindings.TryGetValue(BindingKey, out var binding)) return;
        _copied = (_profile, BindingKey, binding, _profile.Labels.GetValueOrDefault(BindingKey, ""));
        _status.Text = $"Copied {_profile.Name} / {BindingKey}: {binding}. Select a destination.";
        RefreshLabels();
    }

    private static void SetLocalAssignment(K8850Profile profile, string key, string? binding, string? label)
    {
        if (binding is null) profile.Bindings.Remove(key);
        else profile.Bindings[key] = binding;
        if (string.IsNullOrWhiteSpace(label)) profile.Labels.Remove(key);
        else profile.Labels[key] = label;
    }

    private void PasteAssignment(bool swap)
    {
        if (_copied is not { } copy) return;
        string destination = BindingKey;
        if (swap && (!ReferenceEquals(copy.Profile, _profile) || copy.Key == destination ||
            !_profile.Bindings.ContainsKey(copy.Key) || !_profile.Bindings.ContainsKey(destination))) return;
        try
        {
            var binding = swap ? _profile.Bindings[copy.Key] : copy.Binding;
            K8850Binding.Encode((int)_slot.Value, (int)_layer.Value, binding);
            string label = swap ? _profile.Labels.GetValueOrDefault(copy.Key, "") : copy.Label;
            if (swap)
            {
                var parts = copy.Key.Split(':');
                K8850Binding.Encode(int.Parse(parts[1]), int.Parse(parts[0]), _profile.Bindings[destination]);
            }
            if (_profile.Bindings.ContainsKey(destination) &&
                MessageBox.Show(this, swap ? "Swap the two local assignments and labels?" : "Replace the destination local assignment and label?",
                    "Confirm local edit", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
            EditLocal(swap ? "Swap assignments" : "Paste assignment", () => {
                if (swap)
                    SetLocalAssignment(_profile, copy.Key, _profile.Bindings[destination], _profile.Labels.GetValueOrDefault(destination));
                SetLocalAssignment(_profile, destination, binding, label);
            });
            if (swap) _copied = null;
            ShowBinding();
            _status.Text = swap ? "Swapped local assignments. Review before uploading." : "Pasted local assignment. Review before uploading.";
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message); }
    }

    private void EditLocal(string description, Action change, string? group = null)
    {
        History.Edit(_profile, description, change, group);
        UpdateHistoryButtons();
    }

    private void UpdateHistoryButtons()
    {
        var undo = History.UndoDescription;
        var redo = History.RedoDescription;
        _undo.Enabled = !_busy && undo != null;
        _redo.Enabled = !_busy && redo != null;
        _undo.ToolTipText = undo == null ? "No local edits to undo" : "Undo: " + undo + " (Ctrl+Z)";
        _redo.ToolTipText = redo == null ? "No local edits to redo" : "Redo: " + redo + " (Ctrl+Y)";
    }

    private void ReplayEdit(bool redo)
    {
        if (_busy) return;
        string? description = redo ? History.Redo(_profile) : History.Undo(_profile);
        if (description == null) return;
        ShowBinding();
        _status.Text = (redo ? "Redid: " : "Undid: ") + description +
            ". Local profile only; previously uploaded hardware is unchanged. Unknown slots are not cleared.";
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (!_busy && !_slot.ContainsFocus && !_layer.ContainsFocus)
        {
            if (keyData == (Keys.Control | Keys.Z))
            {
                ReplayEdit(false);
                return true;
            }
            if (keyData == (Keys.Control | Keys.Y) || keyData == (Keys.Control | Keys.Shift | Keys.Z))
            {
                ReplayEdit(true);
                return true;
            }
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    private void RefreshLabels()
    {
        int selected = (int)_slot.Value;
        _selectedSlot.Text = selected <= 16 ? $"Editing K{selected}" : $"Editing R{(selected-17)/3+1} {new[] { "CCW", "Press", "CW" }[(selected-17)%3]}";
        foreach (var (slot, button) in _buttons)
        {
            button.FlatStyle = FlatStyle.Flat;
            button.FlatAppearance.BorderSize = slot == selected ? 3 : 1;
            button.FlatAppearance.BorderColor = slot == selected ? SystemColors.Highlight : SystemColors.ControlDark;
            var key = $"{_layer.Value}:{slot}";
            var label = slot <= 16 ? $"K{slot}" : $"R{(slot-17)/3+1} {new[] { "CCW", "Press", "CW" }[(slot-17)%3]}";
            var custom = _profile.Labels.GetValueOrDefault(key, "");
            string assignment = _profile.Bindings.TryGetValue(key, out var value)
                ? value + AssignmentStatus(key, value) : "Unknown";
            button.Text = label + "\n" + (string.IsNullOrWhiteSpace(custom) ? assignment : custom + "\n" + assignment);
            var matches = value != null ? _minecraftBindings?.Match(value) : null;
            string tooltip = button.Text;
            if (_lastRead.TryGetValue(SentKey(key), out var actual))
                tooltip += "\n\nLast hardware read: " + (actual.Binding ?? "Unsupported") + "\n" + actual.Note;
            if (_minecraftStale && _minecraftBindings != null) tooltip += "\n\nMinecraft data: last successful snapshot (stale).";
            if (matches is { Count: > 0 })
                tooltip += "\n\nMinecraft saved bindings:\n" + string.Join("\n", matches.Select(id => _minecraftBindings!.Describe(id)));
            if (value != null && _minecraftBindings?.Inspect(value) is { } usage)
            {
                if (usage.OtherModifierActions.Count > 0)
                    tooltip += "\n\nSame key with other modifiers:\n" + string.Join("\n", usage.OtherModifierActions.Select(_minecraftBindings.Describe));
                if (usage.ModifierKeyActions.Count > 0)
                    tooltip += "\n\nModifier itself may trigger:\n" + string.Join("\n", usage.ModifierKeyActions.Select(_minecraftBindings.Describe));
            }
            _tooltips.SetToolTip(button, tooltip);
        }
        _copy.Enabled = _profile.Bindings.ContainsKey(BindingKey);
        _paste.Enabled = _copied.HasValue;
        _swap.Enabled = _copied is { } copy && ReferenceEquals(copy.Profile, _profile) &&
            copy.Key != BindingKey && _profile.Bindings.ContainsKey(copy.Key) && _profile.Bindings.ContainsKey(BindingKey);
        UpdateHistoryButtons();
        UpdateUpload();
    }
    private void UpdateUpload()
    {
        bool ready = !_busy && _devices.SelectedItem is Choice c && c.Device.OutputLength is 64 or 65;
        _readDevice.Enabled = ready;
        _upload.Enabled = ready && _profile.Bindings.ContainsKey(BindingKey);
        var supported = _profile.SupportedBindings();
        var legacy = _profile.LegacyBindings();
        var layers = _profile.LegacyLayers();
        _legacyLayers.Visible = layers.Length != 0;
        _legacyLayers.Text = $"Legacy local layers: {string.Join(", ", layers)}. {legacy.Length} assignment(s) excluded from upload. " +
            "Profile > Review legacy layers... or Create three-layer profile copy...";
        int changes = supported.Count(x => Changed(x.Key, x.Value));
        _modified.Enabled = ready && changes > 0;
        _modified.Text = changes > 0 ? $"Upload changes ({changes})..." : "Upload changes...";
        _all.Enabled = ready && supported.Length > 0;
    }

    private void RememberReadback(IEnumerable<K8850ReadbackDecoder.Assignment> assignments)
    {
        foreach (var item in assignments)
        {
            string key = SentKey(item.Key);
            _lastRead[key] = item;
            if (_store.LastSent.TryGetValue(key, out var previous) &&
                !K8850ReadbackDecoder.Equivalent(item, previous))
                _store.LastSent.Remove(key);
        }
    }

    private async Task ReadDeviceProfileAsync()
    {
        if (_busy || _devices.SelectedItem is not Choice choice) return;
        if (MessageBox.Show(this, "Close the manufacturer utility first. Read all three layers? No assignments will be written.",
            "Read hardware configuration", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
        _busy = true;
        foreach (Control control in Controls) control.Enabled = false;
        try
        {
            foreach (var key in _lastRead.Keys.Where(k => k.StartsWith(choice.Device.Path + "|", StringComparison.OrdinalIgnoreCase)).ToArray())
                _lastRead.Remove(key);
            var snapshot = await K8850Device.ReadConfigurationAsync(choice.Device);
            var assignments = snapshot.Assignments.Select(K8850ReadbackDecoder.Decode).ToArray();
            RememberReadback(assignments);
            string? name = K8850ReadbackReview.Show(this, _profile, assignments, snapshot);
            if (name != null)
            {
                string unique = name;
                for (int i = 2; _store.Profiles.Any(p => p.Name.Equals(unique, StringComparison.OrdinalIgnoreCase)); i++)
                    unique = $"{name} ({i})";
                var imported = new K8850Profile { Name = unique };
                foreach (var item in assignments.Where(a => a.Binding != null))
                {
                    imported.Bindings[item.Key] = item.Binding!;
                    if (K8850ReadbackDecoder.Equivalent(item, _profile.Bindings.GetValueOrDefault(item.Key)) &&
                        _profile.Labels.TryGetValue(item.Key, out var label))
                        imported.Labels[item.Key] = label;
                }
                _store.Profiles.Add(imported);
                _store.Active = imported.Name;
                Save();
                ReloadProfiles();
                _status.Text = $"Imported {imported.Bindings.Count} decoded assignments into '{unique}'. Hardware unchanged.";
            }
            else _status.Text = $"Read {assignments.Length} assignments. No profile changes.";
        }
        catch (OperationCanceledException) { _status.Text = "Readback timed out. No profile changes."; }
        catch (Exception ex) { _status.Text = "Read/import failed: " + ex.Message; }
        finally
        {
            _busy = false;
            foreach (Control control in Controls) control.Enabled = true;
            RefreshLabels();
        }
    }

    private void RefreshDevices()
    {
        string? previous = (_devices.SelectedItem as Choice)?.Device.Path;
        _lastRead.Clear();
        _devices.Items.Clear();
        try
        {
            foreach (var device in K8850Device.Discover()) _devices.Items.Add(new Choice(device));
            var selected = _devices.Items.Cast<Choice>().FirstOrDefault(c => c.Device.Path.Equals(previous, StringComparison.OrdinalIgnoreCase));
            if (selected != null) _devices.SelectedItem = selected;
            else if (_devices.Items.Count == 1) _devices.SelectedIndex = 0;
            _status.Text = $"Found {_devices.Items.Count} configuration interface(s). No device data written.";
        }
        catch (Exception ex) { _status.Text = ex.Message; }
        UpdateUpload();
    }

    private bool ReviewUpload(KeyValuePair<string, string>[] entries, KeyValuePair<string, string>[] excluded, string warning)
    {
        using var dialog = new Form { Text = "Review hardware upload", Size = new Size(850, 500),
            StartPosition = FormStartPosition.CenterParent };
        var grid = new DataGridView { Dock = DockStyle.Fill, ReadOnly = true, AllowUserToAddRows = false,
            AllowUserToDeleteRows = false, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
            RowHeadersVisible = false };
        foreach (var title in new[] { "Layer:slot", "Action label", "Last read or sent", "New assignment" })
            grid.Columns.Add(title, title);
        foreach (var entry in entries.OrderBy(x => int.Parse(x.Key.Split(':')[0])).ThenBy(x => int.Parse(x.Key.Split(':')[1])))
            grid.Rows.Add(entry.Key, _profile.Labels.GetValueOrDefault(entry.Key, ""),
                _lastRead.TryGetValue(SentKey(entry.Key), out var actual) ? (actual.Binding ?? "Unsupported") + " [read]" :
                    _store.LastSent.GetValueOrDefault(SentKey(entry.Key), "Unknown") + " [sent history]", entry.Value);
        foreach (var entry in excluded)
        {
            int index = grid.Rows.Add(entry.Key, _profile.Labels.GetValueOrDefault(entry.Key, ""),
                "NOT WRITTEN — unsupported layer", entry.Value);
            grid.Rows[index].DefaultCellStyle.ForeColor = Color.DarkOrange;
        }
        var footer = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 48 };
        var upload = new Button { Text = "Confirm hardware upload", AutoSize = true, DialogResult = DialogResult.OK };
        var cancel = new Button { Text = "Cancel", AutoSize = true, DialogResult = DialogResult.Cancel };
        footer.Controls.AddRange(new Control[] { upload, cancel });
        var info = new Label { Dock = DockStyle.Top, Height = excluded.Length == 0 ? 85 : 125,
            Text = $"Write {entries.Length} configured assignment(s) on supported layers 1–3. Unknown slots are not written. Last sent values are local history, not hardware readback." +
                (excluded.Length == 0 ? "" : $"\r\n{excluded.Length} legacy assignment(s) below are EXCLUDED. They remain in your local profile.") + warning };
        dialog.Controls.Add(grid);
        dialog.Controls.Add(footer);
        dialog.Controls.Add(info);
        dialog.CancelButton = cancel;
        dialog.AcceptButton = cancel;
        return dialog.ShowDialog(this) == DialogResult.OK;
    }

    private async Task UploadAsync(int mode)
    {
        if (_busy || _devices.SelectedItem is not Choice choice) return;
        int completed = 0, total = 0;
        string? attempted = null;
        try
        {
            var excluded = _profile.LegacyBindings();
            var entries = _profile.SupportedBindings().Where(x => mode == 0 ? x.Key == BindingKey :
                mode == 1 ? Changed(x.Key, x.Value) : true).ToArray();
            var reports = entries.Select(x => {
                var (layer, slot) = K8850Profiles.ParseSlot(x.Key);
                return K8850Binding.Encode(slot, layer, x.Value);
            }).ToArray();
            total = reports.Length;
            if (total == 0)
            {
                _status.Text = "No supported assignments to upload." +
                    (excluded.Length == 0 ? "" : $" {excluded.Length} legacy assignments excluded; local profile unchanged.");
                return;
            }
            // Defense in depth: no report outside verified hardware layers can
            // ever reach the confirmation/write loop.
            if (reports.Any(r => !K8850Profile.SupportedLayer(r[3])))
                throw new InvalidOperationException("An invalid hardware layer reached the upload plan. No bindings were written.");
            string layerWarning = reports.Any(r => r[3] != 1)
                ? "\r\n\r\nIncludes layers 2 or 3. Use the physical layer button to activate them." : "";
            if (_store.VerifyK8850Uploads) layerWarning += "\r\n\r\nAfter writing, read all three layers to verify uploaded payloads.";
            if (!ReviewUpload(entries, excluded, layerWarning)) return;
            _busy = true;
            foreach (Control control in Controls) control.Enabled = false;
            for (int i = 0; i < reports.Length; i++)
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                attempted = entries[i].Key;
                _status.Text = $"Uploading {i + 1}/{total}: {attempted}...";
                _lastRead.Remove(SentKey(attempted));
                // Persist invalidation before sending so a failed write cannot leave
                // a previously saved value falsely marked as sent after restart.
                if (_store.LastSent.Remove(SentKey(attempted))) Save();
                await K8850Device.UploadAsync(choice.Device, reports[i], timeout.Token);
                completed++;
                _store.LastSent[SentKey(attempted)] = entries[i].Value;
                Save();
                attempted = null;
            }
            string excludedNote = excluded.Length == 0 ? "" : $" {excluded.Length} legacy assignment(s) excluded; retained locally.";
            _status.Text = $"Sent {reports.Length} binding(s). Use Read from device to verify." + excludedNote;
            if (_store.VerifyK8850Uploads)
            {
                try
                {
                    var snapshot = await K8850Device.ReadConfigurationAsync(choice.Device);
                    var actual = snapshot.Assignments.Select(K8850ReadbackDecoder.Decode).ToArray();
                    RememberReadback(actual);
                    var byKey = actual.ToDictionary(a => a.Key);
                    var mismatches = entries.Where(e => !byKey.TryGetValue(e.Key, out var a) ||
                        !K8850ReadbackDecoder.Equivalent(a, e.Value)).Select(e => e.Key).ToArray();
                    Save();
                    _status.Text = mismatches.Length == 0
                        ? $"Sent {reports.Length} binding(s); all uploaded payloads match hardware readback."
                        : $"Sent {reports.Length}; {mismatches.Length} could not be verified: {string.Join(", ", mismatches)}. No automatic retry.";
                    _status.Text += excludedNote;
                    if (mismatches.Length != 0)
                        MessageBox.Show(this, _status.Text, "Upload verification", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
                catch (Exception ex)
                {
                    _status.Text = $"Sent {reports.Length} binding(s); readback verification failed: {ex.Message}. No automatic retry." + excludedNote;
                }
            }
        }
        catch (Exception ex)
        {
            _status.Text = completed == 0 && attempted == null
                ? "Upload did not start: " + ex.Message
                : $"Completed {completed}/{total} USB writes; {(attempted == null ? "" : $"last attempted slot {attempted}. ")}" +
                    "Hardware state may differ. Read from device before retrying. " + ex.Message;
        }
        finally
        {
            _busy = false;
            foreach (Control control in Controls) control.Enabled = true;
            RefreshLabels();
        }
    }
}
