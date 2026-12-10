using G13Reborn.Device;
using G13Reborn.Device.Hid;
using G13Reborn.Mapping;
using G13Reborn.VirtualController;

namespace G13Reborn.Config;

/// <summary>
/// G13 configuration and opt-in input forwarding. The diagnostics app remains
/// separate for protocol capture and troubleshooting.
/// </summary>
public sealed class MainForm : Form
{
    private readonly ComboBox _profiles = new() { Width = 190, DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly Button _addProfile = new() { Text = "New / Clone...", AutoSize = true };
    private readonly Button _deleteProfile = new() { Text = "Delete", AutoSize = true };
    private readonly Button _saveProfile = new() { Text = "Save profile", AutoSize = true };
    private readonly Button _editMacros = new() { Text = "Edit macros...", AutoSize = true };
    private readonly Button _minecraftAction = new() { Text = "Assign Minecraft action...", AutoSize = true };
    private readonly CheckBox _autoSwitch = new() { Text = "Auto-switch by foreground app", AutoSize = true };
    private readonly TextBox _associatedExecutables = new()
    {
        Width = 295, PlaceholderText = "notepad.exe, minecraft-java.exe"
    };
    private readonly Label _activeProfileInfo = new()
    {
        AutoSize = false, AutoEllipsis = true, Text = "Active forwarding: stopped"
    };
    private readonly ComboBox _devices = new() { Width = 330, DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly Button _refresh = new() { Text = "Refresh", AutoSize = true };
    private readonly Button _hardware = new()
    {
        Text = "LCD / backlight...", AutoSize = true
    };
    private readonly Button _rawInput = new()
    {
        Text = "Input source...", AutoSize = true
    };
    private readonly Button _forwardingButton = new() { Text = "Start forwarding", Width = 174, Height = 32 };
    private readonly Button _vJoyDiagnostics = new() { Text = "vJoy diagnostics...", Width = 174, Height = 30 };
    private readonly CheckBox _keyboardMouse = new()
    {
        Text = "Keyboard & mouse output", AutoSize = true, Checked = true, UseMnemonic = false
    };
    private readonly CheckBox _vJoyEnabled = new()
    {
        Text = "Virtual joystick output", AutoSize = true, Checked = true
    };
    private readonly NumericUpDown _deadzone = new()
    {
        Minimum = 0, Maximum = 30, Value = 10, Width = 48
    };
    private readonly Button _thumbstick = new() { Text = "Thumbstick...", AutoSize = true };
    private int _thumbstickSensitivity = 100;
    private double _thumbstickCurve = 1;
    private ThumbstickOutputMode _thumbstickMode = ThumbstickOutputMode.Analog;
    private readonly CheckBox _invertY = new() { Text = "Invert Y", AutoSize = true };
    private readonly CheckBox _useRgb = new()
    {
        Text = "Use profile RGB", AutoSize = true
    };
    private readonly Button _pickRgb = new()
    {
        Text = "RGB colour...", AutoSize = true,
        BackColor = Color.FromArgb(0x5A, 0xFF, 0x6E)
    };
    private readonly CheckBox _lcdStatus = new()
    {
        Text = "Show LCD status", AutoSize = true
    };
    private readonly CheckBox _enableLayers = new()
    {
        Text = "Enable M1/M2/M3 layers", AutoSize = true
    };
    private readonly ComboBox _editLayer = new()
    {
        Width = 90, DropDownStyle = ComboBoxStyle.DropDownList
    };
    private readonly DataGridView _grid = new();
    private readonly Label _status = new() { AutoSize = true, Text = "Stopped." };
    private readonly Label _activity = new() { AutoSize = true, Text = "No input yet." };
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 100 };
    private readonly object _gate = new();
    private readonly Panel _workspace = new() { Dock = DockStyle.Fill };
    private readonly Dictionary<DeviceFamily, Button> _deviceNavigation = new();
    private readonly Dictionary<DeviceFamily, Label> _deviceAvailability = new();
    private readonly Label _scanStatus = new() { AutoSize = true, MaximumSize = new Size(180, 0) };
    private readonly Label _forwardingLed = new() { Text = "●", AutoSize = true, ForeColor = Color.Firebrick };
    private readonly Label _lgsWarning = new() { AutoSize = true, ForeColor = Color.DarkGoldenrod, Visible = false };
    private readonly Label _outputWarning = new() { AutoSize = true, ForeColor = Color.DarkGoldenrod, Visible = false };
    private DateTime _nextLgsPoll = DateTime.MinValue;
    private bool _startingForwarding;
    private bool _stoppingForwarding;
    private AssignmentReferenceWindow? _assignmentReference;
    private readonly MinecraftCompanionSession _minecraftSession = new();
    private readonly MinecraftDropsPage _dropsPage = new() { Visible = false };
    private readonly Button _dropsNavigation = new() { Text = "Minecraft Drops", Width = 174, Height = 36, FlatStyle = FlatStyle.Flat };
    private bool _dropsBusy;
    private DateTime _nextDropsRead = DateTime.MinValue;
    private readonly CheckBox _manageMinecraft = new() { Text = "Manage Minecraft activation", AutoSize = true };
    private readonly Button _minecraftAdvanced = new() { Text = "Minecraft advanced...", AutoSize = true };
    private readonly ContextMenuStrip _minecraftAdvancedMenu = new();
    private readonly ToolStripMenuItem _minecraftRefresh = new("Refresh Minecraft status");
    private readonly ToolStripMenuItem _minecraftArm = new("Manually arm saved bindings...");
    private readonly ToolStripMenuItem _minecraftDisarm = new("Disarm...");
    private bool _minecraftAnalog;
    private string _stickForward = "W", _stickBackward = "S", _stickLeft = "A", _stickRight = "D";
    private readonly Label _minecraftState = new() { AutoSize = false, AutoEllipsis = true, Text = "Minecraft: not read" };
    private readonly Label _minecraftLed = new() { Text = "●", AutoSize = true, ForeColor = Color.Firebrick };
    private readonly Button _pairingButton = new() { Text = "Minecraft pairing...", Width = 174, Height = 30 };
    private readonly Button _copyStatus = new() { Text = "Copy status", AutoSize = true };
    private string _lastReadFailure = "";
    private bool _statusReadBusy;
    private DateTime _nextStatusRead = DateTime.MinValue;
    private bool _minecraftBusy;
    private bool _managedBusy, _managedBlocked, _managedMayBeActive, _managedExplicitlyStopped;
    private CompanionJoystickDevice? _managedDevice;
    private bool _managedAnalog;
    private string _managedToken = "";
    private int _managedPort;
    private DateTime _nextManagedPoll = DateTime.MinValue;
    private string _managedStatus = "";
    private bool _companionDialogOpen;
    private readonly Button _hideToTray = new() { Text = "Hide to tray...", Width = 174, Height = 30 };
    private NotifyIcon? _trayIcon;
    private ContextMenuStrip? _trayMenu;
    private ToolStripMenuItem? _trayState;
    private ToolStripMenuItem? _trayWarning;
    private ToolStripMenuItem? _trayStop;
    private ToolStripMenuItem? _trayExit;
    private Control? _g13Workspace;
    private K8850Dialog? _k8850Workspace;
    private DeviceFamily _selectedFamily = DeviceFamily.LogitechG13;

    private ProfilesDocument _document = new();
    private string _currentName = "Default";
    private bool _loading;
    private bool _dirty;
    // Editor changes are staged separately from the persisted profile.
    // Discarding a dirty profile must not silently save unsaved macros.
    private List<MacroDefinition>? _pendingMacros;
    private Dictionary<int, Dictionary<int, ButtonAction>> _pendingLayerMaps = new();
    private int _editingLayer = 1;
    private int _activeLayer = 1;
    private readonly G13LayerSelector _layerSelector = new();
    private bool _layerLedWarningShown;
    private bool _running;
    private bool _nativeOutputEnabled;
    private MappingProfile? _activeProfile;
    private MappingProfile? _effectiveProfile;
    private int _pendingLayerLedUpdate;
    private ButtonTransitionEngine? _engine;
    private MacroTriggerDetector? _macroDetector;
    private readonly InputOutputRouter _output = new();
    private readonly DeferredMappedInput _deferredNormal = new();
    private CancellationTokenSource? _macroCancel;
    private Task? _macroTask;
    private string? _playingMacro;
    private int _playingMacroBit = -1;
    private readonly ButtonReleaseGate _releaseGate = new();
    private G13InputReport? _lastReport;
    private DateTime _nextForegroundPoll = DateTime.MinValue;
    private string _profileReason = "Forwarding stopped";
    private readonly AnalogProfileSwitchGate _analogSwitchGate = new();
    private G13InputReader? _reader;
    private G13DeviceInfo? _rgbOutputDevice;
    private G13DeviceInfo? _lcdOutputDevice;
    private DateTime _nextLcdWrite = DateTime.MinValue;
    private bool _lcdBusy;
    private bool _lcdFailed;
    private VJoyDevice? _vJoy;
    private CancellationTokenSource? _cancellation;
    private Task? _readTask;
    private long _inputReports;
    private long _forwardedReports;
    private int _lastX;
    private int _lastY;
    private int _pressedCount;

    private sealed record DeviceChoice(G13DeviceInfo Info)
    {
        public override string ToString() =>
            $"G13 input {Info.InputReportLength} bytes — " +
            (Info.Path.Length > 34 ? Info.Path[^34..] : Info.Path);
    }

    public MainForm()
    {
        Text = "G13Reborn — Device workspace";
        Size = new Size(1260, 820);
        MinimumSize = new Size(1080, 600);
        StartPosition = FormStartPosition.CenterScreen;
        WindowPlacement.Attach(this, "main");

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 7,
            Padding = new Padding(12)
        };
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 78));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        _g13Workspace = root;
        _workspace.Controls.Add(root);
        BuildWorkspaceShell();

        var profileBar = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false };
        profileBar.Controls.AddRange(new Control[]
        {
            TextLabel("Editing / fallback"), _profiles, _addProfile, _deleteProfile,
            _saveProfile, _editMacros
        });
        root.Controls.Add(profileBar, 0, 0);

        var associationBar = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill, WrapContents = false
        };
        associationBar.Controls.AddRange(new Control[]
        {
            _autoSwitch, TextLabel("Profile executables"), _associatedExecutables
        });
        root.Controls.Add(associationBar, 0, 1);

        var deviceBar = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false };
        deviceBar.Controls.AddRange(new Control[]
        {
            TextLabel("G13 HID"), _devices, _refresh, _hardware, _rawInput
        });
        root.Controls.Add(deviceBar, 0, 2);

        var optionsBar = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = true };
        optionsBar.Controls.AddRange(new Control[]
        {
            _vJoyEnabled, _keyboardMouse, TextLabel("Deadzone %"), _deadzone,
            _invertY, _thumbstick, _useRgb, _pickRgb, _lcdStatus
        });
        root.Controls.Add(optionsBar, 0, 3);

        var layersBar = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill, WrapContents = false
        };
        _editLayer.Items.AddRange(new object[] { "M1", "M2", "M3" });
        _editLayer.SelectedIndex = 0;
        layersBar.Controls.AddRange(new Control[]
        {
            _enableLayers, TextLabel("Edit mapping layer"), _editLayer, _minecraftAction,
            TextLabel("M keys select a layer when forwarding; active G-keys are released on switch.")
        });
        root.Controls.Add(layersBar, 0, 4);
        var minecraftBar = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = true };
        minecraftBar.Controls.AddRange(new Control[] { _manageMinecraft, _minecraftAdvanced });
        root.Controls.Add(minecraftBar, 0, 5);
        _minecraftAdvancedMenu.Items.AddRange(new ToolStripItem[]
        {
            _minecraftRefresh, new ToolStripSeparator(), _minecraftArm, _minecraftDisarm
        });
        _minecraftAdvancedMenu.Opening += (_, _) => UpdateMinecraftControls();
        _minecraftAdvanced.Click += (_, _) =>
            _minecraftAdvancedMenu.Show(_minecraftAdvanced, new Point(0, _minecraftAdvanced.Height));
        Disposed += (_, _) => _minecraftAdvancedMenu.Dispose();
        _minecraftRefresh.Click += async (_, _) => await RefreshMinecraftAsync();
        _minecraftArm.Click += async (_, _) => await ActivateMinecraftAsync(true);
        _minecraftDisarm.Click += async (_, _) => await ActivateMinecraftAsync(false);

        _grid.Dock = DockStyle.Fill;
        _grid.AllowUserToAddRows = false;
        _grid.AllowUserToDeleteRows = false;
        _grid.AllowUserToResizeRows = false;
        _grid.RowHeadersVisible = false;
        _grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        _grid.EditMode = DataGridViewEditMode.EditOnEnter;
        _grid.SelectionMode = DataGridViewSelectionMode.CellSelect;
        _grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "Physical", HeaderText = "Physical G13 control",
            ReadOnly = true, FillWeight = 45
        });
        _grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "Bit", HeaderText = "HID bit", ReadOnly = true, FillWeight = 17
        });
        var actions = new DataGridViewComboBoxColumn
        {
            Name = "Kind", HeaderText = "Output action",
            FlatStyle = FlatStyle.Flat, FillWeight = 42
        };
        foreach (string kind in Enum.GetNames<MappingKind>())
            actions.Items.Add(kind);
        _grid.Columns.Add(actions);
        _grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "Parameter", HeaderText = "Key chord / vJoy # / Macro",
            FillWeight = 72
        });
        _grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "Minecraft", HeaderText = "Minecraft action (saved)",
            ReadOnly = true, SortMode = DataGridViewColumnSortMode.NotSortable, FillWeight = 105
        });
        _grid.CurrentCellDirtyStateChanged += (_, _) =>
        {
            if (_grid.IsCurrentCellDirty)
                _grid.CommitEdit(DataGridViewDataErrorContexts.Commit);
        };
        _grid.CellValueChanged += (_, e) => MappingCellChanged(e);
        _grid.EditingControlShowing += (_, e) =>
        {
            if (_grid.CurrentCell?.OwningColumn?.Name == "Parameter" &&
                e.Control is DataGridViewComboBoxEditingControl macroEditor)
            {
                // A Macro parameter is a chosen profile-owned macro, not
                // arbitrary text. A missing macro must be added in Edit macros.
                macroEditor.DropDownStyle = ComboBoxStyle.DropDownList;
            }
        };
        _grid.DataError += (_, e) =>
        {
            e.ThrowException = false;
            _status.Text = "Invalid cell value: " + e.Exception?.Message;
        };
        root.Controls.Add(_grid, 0, 6);

        _profiles.SelectionChangeCommitted += (_, _) => ProfileSelected();
        _addProfile.Click += (_, _) => CloneProfile();
        _deleteProfile.Click += (_, _) => DeleteProfile();
        _saveProfile.Click += (_, _) => SaveCurrentProfile();
        _editMacros.Click += (_, _) => EditMacrosClicked();
        _minecraftAction.Click += (_, _) => AssignMinecraftAction();
        _refresh.Click += (_, _) => RefreshDevices();
        _hardware.Click += (_, _) =>
        {
            if (_running) return;
            using var dialog = new G13HardwareDialog();
            dialog.ShowDialog(this);
        };
        _rawInput.Click += (_, _) =>
        {
            using var dialog = new RawInputDiagnosticDialog();
            dialog.ShowDialog(this);
        };
        _forwardingButton.Click += async (_, _) =>
        {
            if (_startingForwarding || _stoppingForwarding) return;
            if (_running) await StopForwardingAsync();
            else StartForwarding();
        };
        _deadzone.ValueChanged += (_, _) => MarkDirty();
        _invertY.CheckedChanged += (_, _) => MarkDirty();
        _thumbstick.Click += (_, _) => ShowThumbstickSettings();
        _manageMinecraft.CheckedChanged += (_, _) => MarkDirty();
        _autoSwitch.CheckedChanged += (_, _) => MarkDirty();
        _associatedExecutables.TextChanged += (_, _) => MarkDirty();
        _enableLayers.CheckedChanged += (_, _) =>
        {
            if (_loading) return;
            if (_editingLayer != 1 && !_enableLayers.Checked)
            {
                CaptureLayerGrid();
                _editingLayer = 1;
                _editLayer.SelectedIndex = 0;
                LoadLayerGrid();
            }
            UpdateControlState();
            RefreshSelectorRows();
            MarkDirty();
        };
        _editLayer.SelectionChangeCommitted += (_, _) =>
        {
            if (_running || _loading || !_enableLayers.Checked) return;
            CaptureLayerGrid();
            _editingLayer = _editLayer.SelectedIndex + 1;
            LoadLayerGrid();
        };
        _useRgb.CheckedChanged += (_, _) => MarkDirty();
        _lcdStatus.CheckedChanged += (_, _) => MarkDirty();
        _pickRgb.Click += (_, _) =>
        {
            if (_running) return;
            using var picker = new ColorDialog
            {
                Color = _pickRgb.BackColor,
                FullOpen = true
            };
            if (picker.ShowDialog(this) == DialogResult.OK)
            {
                _pickRgb.BackColor = picker.Color;
                MarkDirty();
            }
        };

        try
        {
            _document = ProfileStore.Load();
        }
        catch (Exception ex)
        {
            _document = new ProfilesDocument();
            MessageBox.Show(this,
                "Failed to load profiles. In-memory defaults will be used.\r\n" +
                "The existing profile file has not been overwritten.\r\n\r\n" + ex.Message,
                "G13Reborn profiles", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        _currentName = _document.SelectedProfile;
        UpdateProfileList();
        LoadProfile(_currentName);
        RefreshDevices();
        UpdateControlState();
        LoadOutputPreferences();
        _keyboardMouse.CheckedChanged += (_, _) => SaveOutputPreferences();
        _vJoyEnabled.CheckedChanged += (_, _) => SaveOutputPreferences();
        RefreshLgsWarning();
        _timer.Tick += (_, _) => RefreshStatus();
        _timer.Start();
        RefreshWorkspaceInventory();
        SelectWorkspace(DeviceFamily.LogitechG13);
    }

    private void BuildWorkspaceShell()
    {
        var shell = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 2,
            Margin = Padding.Empty, Padding = Padding.Empty };
        shell.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 205));
        shell.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        shell.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        shell.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        var sidebar = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown,
            WrapContents = false, AutoScroll = true, Padding = new Padding(10),
            BackColor = SystemColors.Control };
        sidebar.Controls.Add(new Label { Text = "G13Reborn", AutoSize = true,
            Font = new Font(SystemFonts.MessageBoxFont!, FontStyle.Bold), Margin = new Padding(3, 3, 3, 14) });
        sidebar.Controls.Add(new Label { Text = "DEVICES", AutoSize = true, ForeColor = SystemColors.GrayText });
        foreach (var descriptor in DeviceWorkspaceCatalog.Families)
        {
            var family = descriptor.Family;
            var button = new Button { Text = descriptor.Name, Width = 174, Height = 36,
                FlatStyle = FlatStyle.Flat, TextAlign = ContentAlignment.MiddleLeft };
            button.Click += (_, _) => SelectWorkspace(family);
            _deviceNavigation[family] = button;
            sidebar.Controls.Add(button);
            var availability = new Label { AutoSize = true, MaximumSize = new Size(174, 0),
                Text = "Not scanned", Margin = new Padding(6, 0, 3, 12) };
            _deviceAvailability[family] = availability;
            sidebar.Controls.Add(availability);
        }
        var refresh = new Button { Text = "Refresh devices", Width = 174, AutoSize = false, Height = 30 };
        refresh.Click += (_, _) => {
            if (_k8850Workspace?.IsBusy == true || _startingForwarding || _stoppingForwarding) return;
            RefreshDevices();
            _k8850Workspace?.RefreshWorkspaceDevices();
            RefreshWorkspaceInventory();
        };
        sidebar.Controls.Add(refresh);
        sidebar.Controls.Add(_scanStatus);
        sidebar.Controls.Add(new Label { Text = "G13 FORWARDING", AutoSize = true,
            ForeColor = SystemColors.GrayText, Margin = new Padding(3, 24, 3, 3) });
        sidebar.Controls.Add(_forwardingButton);
        _hideToTray.Click += (_, _) => HideWorkspaceToTray();
        sidebar.Controls.Add(_hideToTray);
        _vJoyDiagnostics.Click += (_, _) => ShowVJoyDiagnostics();
        sidebar.Controls.Add(_vJoyDiagnostics);
        var gameControllers = new Button { Text = "Game Controllers...", Width = 174, Height = 30 };
        gameControllers.Click += (_, _) => OpenGameControllers();
        sidebar.Controls.Add(gameControllers);
        var reference = new Button { Text = "Assignment reference...", Width = 174, Height = 30 };
        reference.Click += (_, _) => ShowAssignmentReference();
        sidebar.Controls.Add(reference);
        var conflicts = new Button { Text = "Assignment conflicts...", Width = 174, Height = 30 };
        conflicts.Click += (_, _) => ShowAssignmentConflicts();
        sidebar.Controls.Add(conflicts);
        _pairingButton.Click += async (_, _) => await OpenMinecraftPairingAsync();
        sidebar.Controls.Add(_pairingButton);
        sidebar.Controls.Add(new Label { Text = "MINECRAFT", AutoSize = true,
            ForeColor = SystemColors.GrayText, Margin = new Padding(3, 16, 3, 3) });
        _dropsNavigation.Click += (_,_) => SelectDropsWorkspace();
        sidebar.Controls.Add(_dropsNavigation);
        _workspace.Controls.Add(_dropsPage);
        shell.Controls.Add(sidebar, 0, 0);
        shell.Controls.Add(_workspace, 1, 0);
        // Shared status panel stays visible even when editing the K8850.
        var statusPanel = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true,
            ColumnCount = 2, Padding = new Padding(8), BorderStyle = BorderStyle.FixedSingle,
            Margin = new Padding(8, 0, 8, 8) };
        statusPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 26));
        statusPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        _activeProfileInfo.Dock = DockStyle.Fill;
        _minecraftState.Dock = DockStyle.Fill;
        statusPanel.RowStyles.Add(new RowStyle(SizeType.Absolute, 22));
        statusPanel.RowStyles.Add(new RowStyle(SizeType.Absolute, 22));
        statusPanel.Controls.Add(_forwardingLed, 0, 0);
        statusPanel.Controls.Add(_activeProfileInfo, 1, 0);
        statusPanel.Controls.Add(_minecraftLed, 0, 1);
        statusPanel.Controls.Add(_minecraftState, 1, 1);
        statusPanel.ColumnCount = 3;
        statusPanel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        statusPanel.Controls.Add(_copyStatus, 2, 0);
        statusPanel.SetRowSpan(_copyStatus, 2);
        _copyStatus.Click += (_, _) => CopyWorkspaceStatus();
        foreach (var label in new[] { _lgsWarning, _outputWarning, _status, _activity })
        {
            label.Dock = DockStyle.Fill;
            label.AutoSize = true;
            statusPanel.Controls.Add(label);
            statusPanel.SetColumnSpan(label, 3);
        }
        shell.Controls.Add(statusPanel, 0, 1);
        shell.SetColumnSpan(statusPanel, 2);
        Controls.Add(shell);
    }

    private void RefreshWorkspaceInventory()
    {
        foreach (var entry in DeviceWorkspaceCatalog.Scan())
        {
            var label = _deviceAvailability[entry.Descriptor.Family];
            label.Text = entry.Error != null ? "Scan failed: " + entry.Error
                : entry.Detected ? "Interface detected" : "No usable interface detected";
            label.ForeColor = entry.Detected ? SystemColors.ControlText : SystemColors.GrayText;
        }
        _scanStatus.Text = $"Last scanned: {DateTime.Now:HH:mm:ss}";
    }

    private void SelectDropsWorkspace()
    {
        if (_k8850Workspace?.IsBusy == true) return;
        _g13Workspace!.Visible = false;
        if (_k8850Workspace != null) _k8850Workspace.Visible = false;
        _dropsPage.Visible = true; _dropsPage.BringToFront(); _dropsPage.RefreshView();
        foreach (var button in _deviceNavigation.Values)
        {
            button.BackColor = SystemColors.Control;
            button.ForeColor = SystemColors.ControlText;
            button.FlatAppearance.BorderColor = SystemColors.ControlDark;
        }
        _dropsNavigation.BackColor = SystemColors.Highlight;
        _dropsNavigation.ForeColor = SystemColors.HighlightText;
        Text = "G13Reborn — Minecraft Drops";
    }

    private void SelectWorkspace(DeviceFamily family)
    {
        if (_k8850Workspace?.IsBusy == true && family != _selectedFamily)
        {
            MessageBox.Show(this, "Finish the K8850 hardware operation before switching devices.");
            return;
        }
        if (family == DeviceFamily.K8850 && _k8850Workspace == null)
        {
            try
            {
                var editor = new K8850Dialog(embedded: true);
                try { _workspace.Controls.Add(editor); editor.Show(); }
                catch { editor.Dispose(); throw; }
                _k8850Workspace = editor;
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Cannot open the K8850 editor:\\r\\n\\r\\n" + ex.Message,
                    "K8850 Macropad", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
        }
        _selectedFamily = family;
        _dropsPage.Visible = false;
        _dropsNavigation.BackColor = SystemColors.Control;
        _dropsNavigation.ForeColor = SystemColors.ControlText;
        _g13Workspace!.Visible = family == DeviceFamily.LogitechG13;
        if (_k8850Workspace != null) _k8850Workspace.Visible = family == DeviceFamily.K8850;
        if (family == DeviceFamily.K8850) _k8850Workspace!.BringToFront();
        else _g13Workspace.BringToFront();
        foreach (var (device, button) in _deviceNavigation)
        {
            bool selected = device == family;
            button.BackColor = selected ? SystemColors.Highlight : SystemColors.Control;
            button.ForeColor = selected ? SystemColors.HighlightText : SystemColors.ControlText;
            button.FlatAppearance.BorderColor = selected ? SystemColors.Highlight : SystemColors.ControlDark;
        }
        var descriptor = DeviceWorkspaceCatalog.Describe(family);
        Text = "G13Reborn — " + descriptor.Name;
    }

    private static Label TextLabel(string text) => new()
    {
        Text = text, AutoSize = true, Padding = new Padding(4, 7, 4, 0)
    };

    private MappingProfile Current() =>
        _document.Profiles.Single(p => string.Equals(
            p.Name, _currentName, StringComparison.OrdinalIgnoreCase));

    private void UpdateProfileList()
    {
        _loading = true;
        try
        {
            _profiles.Items.Clear();
            foreach (var p in _document.Profiles.OrderBy(p => p.Name))
                _profiles.Items.Add(p.Name);
            _profiles.SelectedItem = _currentName;
        }
        finally { _loading = false; }
    }

    private void LoadProfile(string name)
    {
        _loading = true;
        try
        {
            _currentName = name;
            _pendingMacros = null;
            var profile = Current();
            _profiles.SelectedItem = profile.Name;
            _deadzone.Value = profile.DeadzonePercent;
            _invertY.Checked = profile.InvertY;
            _thumbstickSensitivity = profile.ThumbstickSensitivityPercent;
            _thumbstickCurve = profile.ThumbstickCurveExponent;
            _thumbstickMode = profile.ThumbstickMode;
            _minecraftAnalog = profile.MinecraftAnalogMovement;
            _manageMinecraft.Checked = profile.ManageMinecraftActivation;
            _stickForward = profile.ThumbstickForward; _stickBackward = profile.ThumbstickBackward;
            _stickLeft = profile.ThumbstickLeft; _stickRight = profile.ThumbstickRight;
            UpdateThumbstickCaption();
            _useRgb.Checked = profile.UseProfileRgb;
            _pickRgb.BackColor = Color.FromArgb(
                (int)((profile.ProfileRgb >> 16) & 0xFF),
                (int)((profile.ProfileRgb >> 8) & 0xFF),
                (int)(profile.ProfileRgb & 0xFF));
            _lcdStatus.Checked = _document.LcdStatusEnabled;
            _associatedExecutables.Text = string.Join(", ", profile.ExecutableNames);
            _autoSwitch.Checked = _document.AutoSwitchEnabled;
            _pendingLayerMaps = new()
            {
                [1] = MappingProfile.CloneButtons(profile.Buttons),
                [2] = MappingProfile.CloneButtons(
                    !profile.UseMappingLayers && profile.M2Buttons.Count == 0
                        ? profile.Buttons : profile.M2Buttons),
                [3] = MappingProfile.CloneButtons(
                    !profile.UseMappingLayers && profile.M3Buttons.Count == 0
                        ? profile.Buttons : profile.M3Buttons)
            };
            _editingLayer = 1;
            _enableLayers.Checked = profile.UseMappingLayers;
            _editLayer.SelectedIndex = 0;
            LoadLayerGrid();
            _dirty = false;
            _status.Text = $"Profile '{profile.Name}' loaded. Input output is stopped.";
            UpdateControlState();
        }
        finally { _loading = false; }
    }

    private Dictionary<int, ButtonAction> ReadGridBindings(bool commitEdit = true)
    {
        if (commitEdit) _grid.EndEdit();
        var result = new Dictionary<int, ButtonAction>();
        foreach (DataGridViewRow row in _grid.Rows)
        {
            int bit = (int)row.Tag!;
            result[bit] = new ButtonAction
            {
                Kind = Enum.Parse<MappingKind>(
                    row.Cells["Kind"].Value?.ToString() ?? "None"),
                Parameter = row.Cells["Parameter"].Value?.ToString()?.Trim() ?? ""
            };
        }
        return result;
    }

    private void CaptureLayerGrid()
    {
        if (_grid.Rows.Count > 0)
            _pendingLayerMaps[_editingLayer] = ReadGridBindings();
    }

    private void LoadLayerGrid()
    {
        bool previousLoading = _loading;
        _loading = true;
        try
        {
            _grid.Rows.Clear();
            var bindings = _pendingLayerMaps[_editingLayer];
            foreach (var button in G13ButtonMappings.PhysicalButtons)
            {
                ButtonAction mapping = bindings.GetValueOrDefault(button.Bit) ??
                    new ButtonAction { Kind = MappingKind.None };
                int index = _grid.Rows.Add(button.Name, button.Bit,
                    mapping.Kind.ToString(), mapping.Parameter);
                DataGridViewRow row = _grid.Rows[index];
                row.Tag = button.Bit;
                row.Cells["Kind"].Tag = mapping.Kind;
                SetParameterCell(row, mapping.Kind, mapping.Parameter);
            }
            RefreshSelectorRows();
        }
        finally { _loading = previousLoading; }
    }

    private void RefreshSelectorRows()
    {
        bool reserved = _enableLayers.Checked;
        foreach (DataGridViewRow row in _grid.Rows)
        {
            int bit = (int)row.Tag!;
            bool selector = reserved &&
                G13MappingLayers.SelectorBits.Contains(bit);
            row.Cells["Kind"].ReadOnly = selector;
            row.Cells["Parameter"].ReadOnly = selector;
            row.Cells["Physical"].Value =
                G13ButtonMappings.PhysicalButtons
                    .First(x => x.Bit == bit).Name +
                (selector ? " (layer selector)" : "");
            row.DefaultCellStyle.BackColor = selector
                ? SystemColors.Control : _grid.DefaultCellStyle.BackColor;
        }
        RenderMinecraftState();
    }

    /// <summary>
    /// Per-row parameter editor: macro actions use a dropdown of names in
    /// this profile; every other action retains its ordinary text entry.
    /// Rows must have their Kind and Tag initialized before calling this.
    /// </summary>
    private void SetParameterCell(
        DataGridViewRow row, MappingKind kind, string? parameter)
    {
        int index = _grid.Columns["Parameter"]?.Index ??
            throw new InvalidOperationException(
                "The mapping grid is missing its Parameter column.");
        if (kind == MappingKind.Macro)
        {
            string[] names = MappingParameterChoices.MacroNames(
                _pendingMacros ?? Current().Macros);
            var cell = new DataGridViewComboBoxCell
            {
                FlatStyle = FlatStyle.Flat,
                DisplayStyle = DataGridViewComboBoxDisplayStyle.DropDownButton,
                DisplayStyleForCurrentCellOnly = false,
                ToolTipText = names.Length == 0
                    ? "Create a macro using Edit macros before assigning it."
                    : "Select a macro defined in this profile."
            };
            // Blank is deliberately allowed while configuring a mapping;
            // profile validation requires a real macro before saving.
            cell.Items.Add("");
            foreach (string name in names)
                cell.Items.Add(name);
            row.Cells[index] = cell;
            cell.Value = MappingParameterChoices.ExistingMacroChoice(
                parameter, names);
        }
        else
        {
            var cell = new DataGridViewTextBoxCell
            {
                Value = parameter ?? ""
            };
            row.Cells[index] = cell;
        }
    }

    private void MappingCellChanged(DataGridViewCellEventArgs e)
    {
        if (_loading || e.RowIndex < 0 ||
            e.ColumnIndex == _grid.Columns["Minecraft"]?.Index) return;
        if (e.ColumnIndex == (_grid.Columns["Kind"]?.Index ??
            throw new InvalidOperationException(
                "The mapping grid is missing its Kind column.")))
        {
            DataGridViewRow row = _grid.Rows[e.RowIndex];
            if (Enum.TryParse<MappingKind>(
                row.Cells["Kind"].Value?.ToString(), out var newKind))
            {
                MappingKind oldKind = row.Cells["Kind"].Tag is MappingKind old
                    ? old : MappingKind.None;
                string existing = row.Cells["Parameter"].Value?.ToString() ?? "";
                string next = MappingParameterChoices.ParameterAfterKindChange(
                    oldKind, newKind, existing);
                _loading = true;
                try
                {
                    SetParameterCell(row, newKind, next);
                    row.Cells["Kind"].Tag = newKind;
                }
                finally { _loading = false; }
                if (newKind == MappingKind.Macro &&
                    MappingParameterChoices.MacroNames(
                        _pendingMacros ?? Current().Macros).Length == 0)
                    _status.Text = "No macros defined. Use Edit macros to create one.";
            }
        }
        RenderMinecraftRow(_grid.Rows[e.RowIndex]);
        MarkDirty();
    }

    private void MarkDirty()
    {
        if (_loading || _running) return;
        _dirty = true;
        _status.Text = $"Profile '{_currentName}' has unsaved changes.";
    }

    private bool MinecraftPaired => _minecraftSession.Token.Length == 64 &&
        _minecraftSession.Token.All(Uri.IsHexDigit);

    private void RenderMinecraftRow(DataGridViewRow row)
    {
        bool selector = _enableLayers.Checked && row.Tag is int bit &&
            G13MappingLayers.SelectorBits.Contains(bit);
        var cell = row.Cells["Minecraft"];
        cell.Value = MinecraftCompanionView.SavedJoystickLabel(_minecraftSession.Snapshot,
            selector ? "" : row.Cells["Kind"].Value?.ToString() ?? "",
            row.Cells["Parameter"].Value?.ToString() ?? "");
        cell.ToolTipText = "Last read Minecraft saved vJoy assignment; not proof of active input. Minecraft advanced > Refresh Minecraft status to update.";
        cell.ReadOnly = true;
    }

    private void RenderMinecraftState()
    {
        foreach (DataGridViewRow row in _grid.Rows) RenderMinecraftRow(row);
        RenderActivationStatus();
        UpdateMinecraftControls();
    }

    private void CopyWorkspaceStatus()
    {
        string report;
        lock (_gate)
        {
            var snapshot = _minecraftSession.Snapshot;
            var device = MinecraftCompanionView.UniqueVJoy(snapshot);
            var axes = _vJoy?.LastCommandedAxes ?? (0.0, 0.0);
            report = string.Join(Environment.NewLine, new[]
            {
                "G13Reborn status — " + DateTime.UtcNow.ToString("u"),
                _activeProfileInfo.Text, _minecraftState.Text, _status.Text, _activity.Text,
                _lgsWarning.Visible ? _lgsWarning.Text : "", _outputWarning.Visible ? _outputWarning.Text : "",
                "",
                $"Forwarding={_running}; Starting={_startingForwarding}; Stopping={_stoppingForwarding}; vJoy acquired={_vJoy != null}",
                $"Editing profile={_currentName}; Active profile={_activeProfile?.Name ?? "(none)"}; Auto-switch={_autoSwitch.Checked}",
                $"Managed preference (editor)={_manageMinecraft.Checked}; Active managed preference={_activeProfile?.ManageMinecraftActivation}",
                $"Deadzone={_activeProfile?.DeadzonePercent ?? (int)_deadzone.Value}%; Desktop waiting for centre={_analogSwitchGate.WaitingForNeutral}; Raw X/Y={_lastReport?.X}/{_lastReport?.Y}; Commanded vJoy X/Y={axes.Item1:F3}/{axes.Item2:F3}",
                $"Pairing credentials present={MinecraftPaired}; port={_minecraftSession.Port}; Snapshot UTC={(_minecraftSession.SnapshotReadUtc == DateTime.MinValue ? "none" : _minecraftSession.SnapshotReadUtc.ToString("u"))}",
                snapshot == null ? "Companion snapshot: unavailable" :
                    $"Companion={snapshot.CompanionVersion}; World ready={snapshot.ManagedWorldReady}; Joystick edit allowed={snapshot.JoystickEditAllowed}; Live editing enabled={snapshot.LiveJoystickEditsEnabled}",
                snapshot == null ? "" :
                    $"Bindings armed={snapshot.JoystickTrialArmed}; Managed supported={snapshot.ManagedActivation}; Managed permission granted={snapshot.ManagedAllowed}; Managed armed={snapshot.ManagedArmed}; Managed lease active={snapshot.ManagedActive}; Analog enabled={snapshot.AnalogMovementEnabled}",
                device == null ? "Unique vJoy snapshot: unavailable" :
                    $"vJoy saved assignments={device.File?.Assignments.Count}; Active revision present={device.ActiveRevision.Length != 0}; Active matches saved={device.ActiveRevision.Length != 0 && device.ActiveRevision == device.Revision}",
                $"Managed worker: busy={_managedBusy}; blocked={_managedBlocked}; may be active={_managedMayBeActive}; explicit stop={_managedExplicitlyStopped}; target cached={_managedDevice != null}",
                $"Advanced manual arm enabled={_minecraftArm.Enabled}; {_minecraftDisarm.Text} enabled={_minecraftDisarm.Enabled}; Refresh enabled={_minecraftRefresh.Enabled}",
                "Last read failure: " + (_lastReadFailure.Length == 0 ? "(none recorded)" : _lastReadFailure),
                "Managed detail: " + _managedStatus,
                "Companion trial status: " + (snapshot?.JoystickTrialStatus ?? "(unknown)"),
                "", "Local companion request history:", MinecraftCompanionClient.DiagnosticReport()
            });
        }
        try
        {
            Clipboard.SetText(MinecraftCompanionClient.SafeDiagnostic(report));
            _status.Text = "Status copied to clipboard.";
        }
        catch (Exception e) { _status.Text = "Could not copy status: " + e.Message; }
    }

    private void RenderActivationStatus()
    {
        var snapshot = _minecraftSession.Snapshot;
        bool stale = DateTime.UtcNow - _minecraftSession.SnapshotReadUtc > TimeSpan.FromSeconds(8);
        var status = MinecraftCompanionView.DescribeActivation(snapshot, MinecraftPaired, stale, _running,
            _activeProfile?.ManageMinecraftActivation == true || (!_running && _manageMinecraft.Checked),
            _minecraftBusy, _managedStatus);
        _minecraftState.Text = status.Text + (snapshot == null && _lastReadFailure.Length != 0
            ? " | " + _lastReadFailure : "");
        _minecraftLed.ForeColor = status.Tone switch
        {
            MinecraftCompanionView.StatusTone.Active => Color.ForestGreen,
            MinecraftCompanionView.StatusTone.Warning => Color.DarkGoldenrod,
            _ => Color.Firebrick
        };
    }

    // Read only while the main application is foregrounded and no other
    // companion operation is running. Avoid competing with managed heartbeat
    // or repeatedly fetching ATM10's full action list during gameplay.
    private async Task ReadDropTelemetryAsync()
    {
        if (IsDisposed || _dropsBusy || DateTime.UtcNow < _nextDropsRead) return;
        _nextDropsRead = DateTime.UtcNow.AddSeconds(1);
        if (!_dropsPage.Receive) return;
        if (!MinecraftPaired) { _dropsPage.Unavailable("Pair with Minecraft first."); return; }
        if (_minecraftBusy || _managedBusy || _statusReadBusy || _companionDialogOpen)
        {
            _dropsPage.RefreshView(); return;
        }
        int port = _minecraftSession.Port;
        string token = _minecraftSession.Token;
        _dropsBusy = true;
        try
        {
            var batch = await MinecraftCompanionClient.ReadDropsAsync(port, token, _dropsPage.Stream, _dropsPage.TelemetryCursor);
            if (!IsDisposed && _dropsPage.Receive && port == _minecraftSession.Port && token == _minecraftSession.Token)
                _dropsPage.Accept(batch);
        }
        catch (Exception e)
        {
            if (!IsDisposed && _dropsPage.Receive && port == _minecraftSession.Port && token == _minecraftSession.Token)
                _dropsPage.Unavailable("Drop telemetry unavailable: " + MinecraftCompanionClient.SafeDiagnostic(e.Message));
        }
        finally { _dropsBusy = false; }
    }

    private async Task ReadIdleMinecraftStatusAsync()
    {
        if (!MinecraftPaired || _statusReadBusy || _minecraftBusy || _managedBusy || _dropsBusy || _companionDialogOpen ||
            _minecraftAdvancedMenu.Visible || IsDisposed || DateTime.UtcNow < _nextStatusRead || Form.ActiveForm != this ||
            !ForegroundExecutable.Capture().IsOwnProcess)
            return;
        _nextStatusRead = DateTime.UtcNow.AddSeconds(4);
        _statusReadBusy = true;
        UpdateMinecraftControls();
        int port = _minecraftSession.Port;
        string token = _minecraftSession.Token;
        try
        {
            var fresh = await MinecraftCompanionClient.ReadActionsAsync(port, token);
            if (IsDisposed || port != _minecraftSession.Port || token != _minecraftSession.Token) return;
            bool previouslyAllowed = _minecraftSession.Snapshot?.ManagedAllowed == true;
            _lastReadFailure = "";
            _minecraftSession.Snapshot = fresh;
            if (!fresh.ManagedArmed) { _managedDevice = null; _managedMayBeActive = false; }
            if (!fresh.ManagedAllowed) _managedExplicitlyStopped = false;
            else if (!previouslyAllowed && !_managedExplicitlyStopped) ResetManagedAttempt();
            if (fresh.JoystickTrialArmed && !fresh.ManagedArmed) _managedStatus = "";
            RenderMinecraftState();
        }
        catch (Exception e)
        {
            if (!IsDisposed && port == _minecraftSession.Port && token == _minecraftSession.Token)
            {
                _lastReadFailure = MinecraftCompanionClient.SafeDiagnostic(e.GetType().Name + ": " + e.Message);
                _minecraftSession.Snapshot = null;
            }
        }
        finally
        {
            _statusReadBusy = false;
            if (!IsDisposed) { RenderActivationStatus(); UpdateMinecraftControls(); }
        }
    }

    private bool CanOpenMinecraftPairing() => MinecraftCompanionView.CanOpenPairing(
        _companionDialogOpen, _minecraftBusy, _startingForwarding || _stoppingForwarding,
        _k8850Workspace?.IsBusy == true);

    private async Task OpenMinecraftPairingAsync()
    {
        if (IsDisposed || Disposing || !CanOpenMinecraftPairing()) return;

        // Reserve the dialog before yielding: all three periodic readers
        // check this flag, so existing requests can drain without new ones.
        _companionDialogOpen = true;
        _pairingButton.Text = "Opening pairing...";
        UpdateMinecraftControls();
        var elapsed = System.Diagnostics.Stopwatch.StartNew();
        try
        {
            while (_statusReadBusy || _managedBusy || _dropsBusy)
            {
                if (IsDisposed || Disposing) return;
                if (elapsed.Elapsed >= TimeSpan.FromSeconds(12))
                {
                    _status.Text = "Minecraft pairing: existing request did not finish. Try again.";
                    return;
                }
                await Task.Delay(50);
            }
            if (IsDisposed || Disposing) return;
            if (_minecraftBusy || _startingForwarding || _stoppingForwarding || _k8850Workspace?.IsBusy == true)
                return;
            using var dialog = new MinecraftCompanionDialog(_minecraftSession);
            dialog.ShowDialog(this);
            if (IsDisposed || Disposing) return;
            ResetManagedAttempt();
            _managedStatus = "";
            _lastReadFailure = "";
            _nextStatusRead = DateTime.MinValue;
        }
        catch (Exception e)
        {
            if (!IsDisposed && !Disposing)
                _status.Text = "Minecraft pairing: " + MinecraftCompanionClient.SafeDiagnostic(e.Message);
        }
        finally
        {
            _companionDialogOpen = false;
            if (!IsDisposed && !Disposing)
            {
                _pairingButton.Text = "Minecraft pairing...";
                RenderMinecraftState();
            }
        }
    }

    private void UpdateMinecraftControls()
    {
        bool ready = !_companionDialogOpen && !_minecraftBusy && !_statusReadBusy && !_startingForwarding && !_stoppingForwarding && MinecraftPaired;
        var controls = MinecraftCompanionView.AdvancedControls(_minecraftSession.Snapshot, ready && !_managedBusy,
            _managedDevice != null);
        _minecraftRefresh.Enabled = controls.CanRefresh;
        _pairingButton.Enabled = CanOpenMinecraftPairing();
        _minecraftAction.Enabled = !_companionDialogOpen && !_minecraftBusy && !_managedBusy && !_statusReadBusy && !_running && !_startingForwarding && !_stoppingForwarding;
        _minecraftArm.Enabled = controls.CanArm;
        _minecraftDisarm.Text = controls.DisarmText;
        _minecraftDisarm.Enabled = controls.CanDisarm;
    }

    private async Task RefreshMinecraftAsync()
    {
        if (_minecraftBusy || _managedBusy || _statusReadBusy || !MinecraftPaired) return;
        _minecraftBusy = true; RenderMinecraftState();
        try
        {
            var fresh = await MinecraftCompanionClient.ReadActionsAsync(_minecraftSession.Port, _minecraftSession.Token);
            _lastReadFailure = "";
            _minecraftSession.Snapshot = fresh;
            if (!fresh.ManagedArmed) { _managedDevice = null; _managedMayBeActive = false; }
            if (!fresh.ManagedAllowed) _managedExplicitlyStopped = false;
            ResetManagedAttempt();
            _status.Text = "Minecraft refreshed (read-only).";
        }
        catch (Exception e)
        {
            _minecraftSession.Snapshot = null;
            _lastReadFailure = MinecraftCompanionClient.SafeDiagnostic(e.GetType().Name + ": " + e.Message);
            _status.Text = "Minecraft refresh failed: " + _lastReadFailure;
        }
        finally { _minecraftBusy = false; RenderMinecraftState(); }
    }

    private async Task ActivateMinecraftAsync(bool arm)
    {
        if (_minecraftBusy || _managedBusy || _statusReadBusy || !MinecraftPaired) return;
        if (!arm && (_managedDevice != null || _minecraftSession.Snapshot?.ManagedAllowed == true ||
            _minecraftSession.Snapshot?.ManagedArmed == true))
        {
            await DisarmManagedAsync();
            return;
        }
        var original = _minecraftSession.Snapshot;
        var selected = MinecraftCompanionView.UniqueVJoy(original);
        if (original?.JoystickActivation != true ||
            (arm && (selected?.File == null || original.JoystickTrialArmed))) return;
        // Use the effective forwarding profile, not a different selected profile.
        bool wasRunning = _running;
        string reviewedProfile = _running ? _activeProfile?.Name ?? _currentName : _currentName;
        bool analog = _running ? _effectiveProfile?.MinecraftAnalogMovement == true &&
            _effectiveProfile.ThumbstickMode == ThumbstickOutputMode.Analog :
            _minecraftAnalog && _thumbstickMode == ThumbstickOutputMode.Analog;
        if (arm && analog && !original.AnalogArmOption)
        {
            MessageBox.Show(this, "Desktop-controlled analog movement requires companion 0.21.0 or newer.");
            return;
        }
        if (MessageBox.Show(this, arm ? $"Arm saved vJoy bindings for profile '{reviewedProfile}'? " +
            (original.AnalogArmOption ? (analog ? "Analog movement ON. " : "Analog movement OFF. ") : "") +
            "Release buttons and centre the stick before returning to gameplay. Follow server input rules." :
            "Disarm the active joystick bindings? Saved assignments are retained.",
            "Minecraft activation", MessageBoxButtons.YesNo, MessageBoxIcon.Question,
            MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
        _minecraftBusy = true; RenderMinecraftState();
        try
        {
            var fresh = await MinecraftCompanionClient.ReadActionsAsync(_minecraftSession.Port, _minecraftSession.Token);
            if (!fresh.JoystickEditAllowed || !fresh.JoystickActivation)
                throw new InvalidOperationException("Enable live joystick edits and switch focus away from Minecraft.");
            CompanionJoystickDevice? target = null;
            if (arm)
            {
                target = MinecraftCompanionView.UniqueVJoy(fresh);
                if (target?.File == null || target.Id != selected!.Id ||
                    target.Revision != selected.Revision || fresh.JoystickTrialArmed)
                    throw new InvalidOperationException("Device, saved plan or arm state changed. Refresh and review.");
            }
            if (arm && fresh.AnalogArmOption != original.AnalogArmOption)
                throw new InvalidOperationException("Companion capability changed. Refresh before arming.");
            if (arm && (_running != wasRunning || _startingForwarding || _stoppingForwarding ||
                !string.Equals(reviewedProfile, _running ? _activeProfile?.Name : _currentName,
                    StringComparison.OrdinalIgnoreCase)))
                throw new InvalidOperationException("Forwarding profile changed during review. Review and arm again.");
            await MinecraftCompanionClient.ActivateJoystickAsync(_minecraftSession.Port, _minecraftSession.Token, target,
                analog: arm && fresh.AnalogArmOption ? analog : null);
            var verified = await MinecraftCompanionClient.ReadActionsAsync(_minecraftSession.Port, _minecraftSession.Token);
            if (arm ? !verified.JoystickTrialArmed ||
                verified.JoystickDevices?.Any(d => d.Id == target!.Id && d.ActiveRevision == target.Revision) != true ||
                (fresh.AnalogArmOption && (!verified.AnalogArmOption || verified.AnalogMovementEnabled != analog)) :
                verified.JoystickTrialArmed)
                throw new InvalidDataException("Activation acknowledged but not verified. Refresh before retrying.");
            _minecraftSession.Snapshot = verified;
            _managedStatus = "";
            _managedDevice = null;
            _managedMayBeActive = false;
            _status.Text = arm ? "Minecraft armed and verified. Release buttons and centre stick before playing." :
                "Minecraft disarmed and verified. Saved bindings retained.";
        }
        catch (Exception e)
        {
            try
            {
                _minecraftSession.Snapshot = await MinecraftCompanionClient.ReadActionsAsync(
                    _minecraftSession.Port, _minecraftSession.Token);
            }
            catch { _minecraftSession.Snapshot = null; }
            _status.Text = "Minecraft activation not verified: " + e.Message +
                " | " + (_minecraftSession.Snapshot?.JoystickTrialStatus ?? "Read failed; saved data unknown, not deleted.");
        }
        finally { _minecraftBusy = false; RenderMinecraftState(); }
    }

    private void ResetManagedAttempt()
    {
        _managedBlocked = false;
        _nextManagedPoll = DateTime.MinValue;
    }

    private MappingProfile? ManagedCandidate()
    {
        MappingProfile? active;
        lock (_gate) active = _activeProfile;
        if (!_running || _startingForwarding || _stoppingForwarding || _vJoy == null ||
            active?.ManageMinecraftActivation != true) return null;
        var foreground = ForegroundExecutable.Capture();
        if (!ManagedMinecraftPolicy.Eligible(active, true, true, foreground)) return null;
        // Do not authorize the previous profile in the interval before the
        // foreground-switch polling tick catches up with the new window.
        if (_autoSwitch.Checked && !string.Equals(active.Name,
            ExecutableProfileMatcher.ResolveForeground(_document, _currentName, active.Name, foreground, true).Profile.Name,
            StringComparison.OrdinalIgnoreCase)) return null;
        return active;
    }

    private async Task DisarmManagedAsync()
    {
        if (MessageBox.Show(this, "Revoke profile-managed Minecraft authorization? To enable it again, grant permission in Minecraft's pairing screen while disconnected.",
            "Minecraft managed activation", MessageBoxButtons.YesNo, MessageBoxIcon.Question,
            MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
        _managedBlocked = true;
        _managedExplicitlyStopped = true;
        _minecraftBusy = true;
        RenderMinecraftState();
        try
        {
            await MinecraftCompanionClient.ManageJoystickAsync(_minecraftSession.Port, _minecraftSession.Token, "managed-disarm");
            _managedDevice = null;
            _managedMayBeActive = false;
            var fresh = await MinecraftCompanionClient.ReadActionsAsync(_minecraftSession.Port, _minecraftSession.Token);
            _minecraftSession.Snapshot = fresh;
            if (fresh.ManagedAllowed || fresh.ManagedArmed) throw new InvalidDataException("Managed revocation not verified.");
            _managedExplicitlyStopped = false; // server now prevents any managed reactivation
            _managedStatus = "Managed input disarmed; permission revoked.";
        }
        catch (Exception e) { _managedStatus = "Disarm not verified; no renewal; lease expires. " + e.Message; }
        finally { _minecraftBusy = false; RenderMinecraftState(); }
    }

    // UI-thread serial worker. No background discovery: use only the user's
    // saved pairing and only the explicitly opted-in active forwarding profile.
    private async Task RefreshManagedMinecraftAsync()
    {
        if (_managedBusy || _minecraftBusy || _statusReadBusy || _companionDialogOpen || IsDisposed ||
            DateTime.UtcNow < _nextManagedPoll) return;
        _nextManagedPoll = DateTime.UtcNow.AddMilliseconds(500);
        if (_managedPort != _minecraftSession.Port || _managedToken != _minecraftSession.Token)
        {
            _managedPort = _minecraftSession.Port;
            _managedToken = _minecraftSession.Token;
            _managedDevice = null;
            _managedMayBeActive = false;
            _managedBlocked = false;
            _managedExplicitlyStopped = false;
            _managedStatus = "";
        }
        var candidate = ManagedCandidate();
        if (candidate == null && !_managedMayBeActive) return;
        if (!MinecraftPaired)
        {
            _managedStatus = "Managed input: pair with Minecraft first.";
            return;
        }
        if ((_managedBlocked || _managedExplicitlyStopped) && !_managedMayBeActive) return;
        _managedBusy = true;
        UpdateMinecraftControls();
        int port = _managedPort;
        string token = _managedToken;
        try
        {
            if (candidate == null || _managedBlocked || _managedExplicitlyStopped ||
                (_managedDevice != null && _managedAnalog != ManagedMinecraftPolicy.Analog(candidate)))
            {
                if (_managedMayBeActive)
                {
                    // Never issue a renewal following a failed suspend. The
                    // last accepted lease will expire without further input.
                    _managedMayBeActive = false;
                    await MinecraftCompanionClient.ManageJoystickAsync(port, token, "managed-suspend");
                    if (_minecraftSession.Snapshot is { ManagedArmed: true } suspended)
                        _minecraftSession.Snapshot = suspended with { ManagedActive = false };
                }
                if (!_managedBlocked && !_managedExplicitlyStopped)
                    _managedStatus = candidate == null ? "Managed input suspended." :
                        "Managed input suspended: analog mode differs; disarm and authorize again.";
                return;
            }
            if (_managedDevice == null)
            {
                var snapshot = await MinecraftCompanionClient.ReadActionsAsync(port, token);
                if (IsDisposed) return;
                _minecraftSession.Snapshot = snapshot;
                RenderMinecraftState();
                if (!snapshot.ManagedActivation || !snapshot.ManagedAllowed)
                {
                    _managedBlocked = true;
                    _managedStatus = snapshot.ManagedActivation ?
                        "Managed input: allow profile-managed input in Minecraft, then refresh status." :
                        "Managed input requires companion 0.22.0.";
                    return;
                }
                if (!snapshot.ManagedWorldReady)
                {
                    _managedStatus = "Managed input: waiting for a Minecraft world.";
                    _nextManagedPoll = DateTime.UtcNow.AddSeconds(2);
                    return;
                }
                var device = MinecraftCompanionView.UniqueVJoy(snapshot);
                if (device?.File?.Assignments.Count is not > 0 ||
                    (snapshot.JoystickTrialArmed && !snapshot.ManagedArmed))
                {
                    _managedBlocked = true;
                    _managedStatus = "Managed input needs saved vJoy bindings and no manual arm; refresh after correction.";
                    return;
                }
                if (snapshot.ManagedArmed && (device.ActiveRevision != device.Revision ||
                    snapshot.AnalogMovementEnabled != ManagedMinecraftPolicy.Analog(candidate)))
                {
                    _managedBlocked = true;
                    _managedStatus = "Managed plan differs; disarm and authorize again.";
                    return;
                }
                _managedDevice = device;
                _managedAnalog = ManagedMinecraftPolicy.Analog(candidate);
            }
            // The read may have completed after a foreground or forwarding change.
            var current = ManagedCandidate();
            var target = _managedDevice;
            if (current == null || target == null || _managedBlocked || _managedExplicitlyStopped ||
                _managedAnalog != ManagedMinecraftPolicy.Analog(current) ||
                port != _minecraftSession.Port || token != _minecraftSession.Token || IsDisposed) return;
            _managedMayBeActive = true; // even a lost acknowledgment may have started a lease
            await MinecraftCompanionClient.ManageJoystickAsync(port, token,
                MinecraftCompanionClient.ManagedRunCommand(target, _managedAnalog));
            // Acknowledgment confirms the lease and exact requested plan.
            if (_minecraftSession.Snapshot is { } acknowledged)
                _minecraftSession.Snapshot = acknowledged with { ManagedAllowed = true, ManagedArmed = true,
                    ManagedActive = true, JoystickTrialArmed = true, AnalogMovementEnabled = _managedAnalog };
            _managedStatus = ManagedCandidate() == null ? "Managed input: suspending..." :
                "Managed input active (last acknowledged).";
        }
        catch (CompanionEditRejectedException e)
        {
            // A window switch between sampling and the server check is
            // expected, not a revoked grant. Do not retry until eligible.
            if (e.StatusCode == System.Net.HttpStatusCode.Conflict && ManagedCandidate() == null)
                _managedStatus = "Managed input: suspending...";
            else
            {
                _managedBlocked = true;
                _managedStatus = "Managed input rejected; refresh after checking permission, plan and focus.";
                _minecraftSession.Snapshot = null;
            }
        }
        catch (Exception e)
        {
            _managedBlocked = true;
            _managedStatus = "Managed input not verified; lease expires. " + e.Message;
            _minecraftSession.Snapshot = null;
        }
        finally
        {
            _managedBusy = false;
            // Next UI tick handles suspension if an in-flight command completed after stop.
            if (!IsDisposed) UpdateMinecraftControls();
        }
    }

    private void AssignMinecraftAction()
    {
        if (_minecraftBusy || _managedBusy || _statusReadBusy || _running || _startingForwarding || _stoppingForwarding) return;
        if (_grid.CurrentRow?.Tag is not int bit) return;
        if (_enableLayers.Checked && G13MappingLayers.SelectorBits.Contains(bit))
        {
            MessageBox.Show(this, "That control is reserved for layer selection.");
            return;
        }
        if (!_vJoyEnabled.Checked)
        {
            MessageBox.Show(this, "Enable virtual joystick output first.");
            return;
        }
        if (_minecraftSession.Token.Length != 64 || !_minecraftSession.Token.All(Uri.IsHexDigit))
        {
            MessageBox.Show(this, "Pair with Minecraft through Minecraft pairing... first.");
            return;
        }
        CaptureLayerGrid();
        if (_dirty)
        {
            if (MessageBox.Show(this, "Save existing profile changes before assigning a Minecraft action?",
                "Save current profile", MessageBoxButtons.YesNo, MessageBoxIcon.Question,
                MessageBoxDefaultButton.Button2) != DialogResult.Yes || !SaveCurrentProfile()) return;
        }
        int layer = _editingLayer;
        var old = _pendingLayerMaps[layer].GetValueOrDefault(bit) ?? new ButtonAction();
        int? preferred = old.Kind == MappingKind.VJoyButton && int.TryParse(old.Parameter, out int n) ? n : null;
        var reserved = MinecraftPhysicalAssignment.Reserved(_document.Profiles, _currentName, layer, bit, currentLayerOnly: true);
        var allRoutes = MinecraftPhysicalAssignment.Reserved(_document.Profiles, _currentName, layer, bit);
        string control = G13ButtonMappings.PhysicalButtons.First(x => x.Bit == bit).Name;
        using var dialog = new MinecraftPhysicalAssignmentDialog(_minecraftSession,
            $"{_currentName} / M{layer} / {control}", $"{old.Kind} {old.Parameter}", preferred, reserved, allRoutes);
        DialogResult result;
        _companionDialogOpen = true;
        try { result = dialog.ShowDialog(this); }
        finally { _companionDialogOpen = false; }
        RenderMinecraftState();
        if (result != DialogResult.OK || dialog.ResultButton is not int button) return;
        _pendingLayerMaps[layer][bit] = new ButtonAction { Kind = MappingKind.VJoyButton,
            Parameter = button.ToString(System.Globalization.CultureInfo.InvariantCulture) };
        LoadLayerGrid();
        MarkDirty();
        if (SaveCurrentProfile())
            _status.Text = $"{control} → {dialog.ResultAction} (vJoy {button}). Profile saved. Start forwarding; arm saved bindings if needed.";
        else
        {
            _status.Text = "Minecraft assignment verified; G13 profile save failed. Local change remains staged.";
            MessageBox.Show(this, "Minecraft bindings were verified, but the G13 profile could not be saved. The local change remains staged; retry Save profile. No automatic rollback was attempted.",
                "Partial assignment", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void EditMacrosClicked()
    {
        if (_running) return;
        var previousMacros = _pendingMacros ?? Current().Macros;
        using var editor = new MacroEditorDialog(previousMacros);
        if (editor.ShowDialog(this) != DialogResult.OK || editor.Result is null)
            return;

        CaptureLayerGrid();
        var updatedMacros = editor.Result.Select(m => m.Clone()).ToList();
        var renames = editor.Renames ??
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var updatedLayers = new Dictionary<int, Dictionary<int, ButtonAction>>();
        int renamed = 0;
        int cleared = 0;
        foreach (int layer in new[] { 1, 2, 3 })
        {
            BindingReconciliation mapped = MacroCatalogEdits.ReconcileBindings(
                _pendingLayerMaps[layer],
                previousMacros.Select(m => m.Name).ToArray(),
                updatedMacros, renames);
            updatedLayers[layer] = mapped.Buttons;
            renamed += mapped.RenamedBits.Count;
            cleared += mapped.ClearedBits.Count;
        }

        if (cleared > 0 &&
            MessageBox.Show(this,
                $"Deleting macros will remove {cleared} G-key layer " +
                "assignment(s). Continue?",
                "Remove assigned macros", MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning) != DialogResult.Yes)
            return;

        _pendingMacros = updatedMacros;
        _pendingLayerMaps = updatedLayers;
        LoadLayerGrid();
        MarkDirty();
        _status.Text = "Macro changes staged. Save profile to persist them. " +
            $"Updated {renamed} layer assignment(s); " +
            $"cleared {cleared} deleted-macro layer assignment(s).";
    }

    private void UpdateThumbstickCaption() => _thumbstick.Text = "Thumbstick: " + ModeName(_thumbstickMode, _minecraftAnalog) + "...";

    private static string ModeName(ThumbstickOutputMode mode, bool minecraft) => mode switch
    {
        ThumbstickOutputMode.DigitalWasd => "Digital keys", ThumbstickOutputMode.Disabled => "Disabled",
        _ => minecraft ? "Minecraft analog" : "Analog joystick"
    };

    private void ShowThumbstickSettings()
    {
        if (_startingForwarding || _stoppingForwarding) return;
        bool monitoring = _running;
        int sensitivity = _thumbstickSensitivity;
        double curve = _thumbstickCurve;
        var mode = _thumbstickMode;
        bool minecraft = _minecraftAnalog;
        string forward = _stickForward, backward = _stickBackward, left = _stickLeft, right = _stickRight;
        if (monitoring)
        {
            lock (_gate)
            {
                if (_activeProfile is not null)
                {
                    sensitivity = _activeProfile.ThumbstickSensitivityPercent;
                    curve = _activeProfile.ThumbstickCurveExponent;
                    mode = _activeProfile.ThumbstickMode;
                    minecraft = _activeProfile.MinecraftAnalogMovement;
                    forward = _activeProfile.ThumbstickForward; backward = _activeProfile.ThumbstickBackward;
                    left = _activeProfile.ThumbstickLeft; right = _activeProfile.ThumbstickRight;
                }
            }
        }
        using var dialog = new ThumbstickSettingsDialog(sensitivity, curve, mode, minecraft, forward, backward, left, right, monitoring, () =>
        {
            lock (_gate)
            {
                if (!_running || _lastReport is not { } report || _activeProfile is not { } profile)
                    return null;
                var mapped = _vJoy?.LastCommandedAxes ?? (X: 0.0, Y: 0.0);
                bool axes = _vJoy is not null && profile.ThumbstickMode == ThumbstickOutputMode.Analog;
                var digital = _nativeOutputEnabled ? _engine?.DigitalKeys ?? Array.Empty<int>() : Array.Empty<int>();
                return new ThumbstickMonitorSample(profile.Name, report.X, report.Y, mapped.X, mapped.Y,
                    profile.ThumbstickSensitivityPercent, profile.ThumbstickCurveExponent, profile.ThumbstickMode,
                    profile.MinecraftAnalogMovement, profile.ThumbstickForward, profile.ThumbstickBackward,
                    profile.ThumbstickLeft, profile.ThumbstickRight, ThumbstickSettingsDialog.KeyNames(digital),
                    _vJoy is null ? "vJoy off" : axes ? (_analogSwitchGate.WaitingForNeutral ? "Waiting for physical centre" : "vJoy last command") : "vJoy centred");
            }
        }, monitoring ? null : (_devices.SelectedItem as DeviceChoice)?.Info,
            (double)_deadzone.Value / 100, _invertY.Checked);
        if (dialog.ShowDialog(this) == DialogResult.OK && !monitoring)
        {
            _thumbstickSensitivity = dialog.Sensitivity;
            _thumbstickCurve = dialog.CurveExponent;
            _thumbstickMode = dialog.OutputMode;
            _minecraftAnalog = dialog.MinecraftAnalog;
            _stickForward = dialog.Forward; _stickBackward = dialog.Backward;
            _stickLeft = dialog.LeftKey; _stickRight = dialog.RightKey;
            UpdateThumbstickCaption();
            MarkDirty();
        }
    }

    private bool SaveCurrentProfile()
    {
        if (_running) return false;
        try
        {
            CaptureLayerGrid();
            var replacement = Current().Clone(_currentName);
            replacement.UseMappingLayers = _enableLayers.Checked;
            replacement.Buttons = MappingProfile.CloneButtons(_pendingLayerMaps[1]);
            replacement.M2Buttons = MappingProfile.CloneButtons(_pendingLayerMaps[2]);
            replacement.M3Buttons = MappingProfile.CloneButtons(_pendingLayerMaps[3]);
            if (_pendingMacros is not null)
                replacement.Macros = _pendingMacros.Select(m => m.Clone()).ToList();
            replacement.DeadzonePercent = (int)_deadzone.Value;
            replacement.InvertY = _invertY.Checked;
            replacement.ThumbstickSensitivityPercent = _thumbstickSensitivity;
            replacement.ThumbstickCurveExponent = _thumbstickCurve;
            replacement.ThumbstickMode = _thumbstickMode;
            replacement.MinecraftAnalogMovement = _minecraftAnalog;
            replacement.ManageMinecraftActivation = _manageMinecraft.Checked;
            replacement.ThumbstickForward = _stickForward; replacement.ThumbstickBackward = _stickBackward;
            replacement.ThumbstickLeft = _stickLeft; replacement.ThumbstickRight = _stickRight;
            replacement.UseProfileRgb = _useRgb.Checked;
            Color chosen = _pickRgb.BackColor;
            replacement.ProfileRgb =
                ((uint)chosen.R << 16) | ((uint)chosen.G << 8) | chosen.B;
            replacement.ExecutableNames = _associatedExecutables.Text
                .Split(new[] { ',', ';', '\r', '\n' },
                    StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
                .Select(ExecutableProfileMatcher.NormalizeExecutableName)
                .ToList();
            replacement.Validate();

            int index = _document.Profiles.FindIndex(p => string.Equals(
                p.Name, _currentName, StringComparison.OrdinalIgnoreCase));
            var previous = _document.Profiles[index];
            _document.Profiles[index] = replacement;
            _document.SelectedProfile = _currentName;
            bool previousAutoSwitch = _document.AutoSwitchEnabled;
            bool previousLcdStatus = _document.LcdStatusEnabled;
            _document.AutoSwitchEnabled = _autoSwitch.Checked;
            _document.LcdStatusEnabled = _lcdStatus.Checked;
            try { ProfileStore.Save(_document); }
            catch
            {
                _document.Profiles[index] = previous;
                _document.AutoSwitchEnabled = previousAutoSwitch;
                _document.LcdStatusEnabled = previousLcdStatus;
                throw;
            }
            _pendingMacros = null;
            _dirty = false;
            _status.Text = $"Saved '{_currentName}' to {ProfileStore.FilePath}";
            return true;
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Could not save profile",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return false;
        }
    }

    private bool ResolveUnsavedChanges()
    {
        if (!_dirty) return true;
        var response = MessageBox.Show(this,
            $"Save changes to '{_currentName}'?", "Unsaved profile",
            MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
        if (response == DialogResult.Cancel) return false;
        if (response == DialogResult.Yes) return SaveCurrentProfile();
        return true;
    }

    private void ProfileSelected()
    {
        if (_loading) return;
        string next = _profiles.SelectedItem?.ToString() ?? _currentName;
        if (_running || !ResolveUnsavedChanges())
        {
            _profiles.SelectedItem = _currentName;
            return;
        }
        if (next == _currentName) return;
        _document.SelectedProfile = next;
        try
        {
            ProfileStore.Save(_document);
            LoadProfile(next);
        }
        catch (Exception ex)
        {
            _document.SelectedProfile = _currentName;
            _profiles.SelectedItem = _currentName;
            MessageBox.Show(this, ex.Message, "Could not select profile");
        }
    }

    private void CloneProfile()
    {
        if (_running || !ResolveUnsavedChanges()) return;
        string? name = AskForName();
        if (name is null) return;
        if (string.IsNullOrWhiteSpace(name) ||
            _document.Profiles.Any(p => string.Equals(p.Name, name,
                StringComparison.OrdinalIgnoreCase)))
        {
            MessageBox.Show(this, "Enter a unique profile name.", "Invalid name");
            return;
        }

        var clone = Current().Clone(name.Trim());
        // Profiles may not compete for the same foreground executable.
        clone.ExecutableNames.Clear();
        clone.ManageMinecraftActivation = false; // a new profile requires its own opt-in
        _document.Profiles.Add(clone);
        _document.SelectedProfile = clone.Name;
        try
        {
            ProfileStore.Save(_document);
            _currentName = clone.Name;
            UpdateProfileList();
            LoadProfile(_currentName);
        }
        catch (Exception ex)
        {
            _document.Profiles.Remove(clone);
            _document.SelectedProfile = _currentName;
            MessageBox.Show(this, ex.Message, "Could not create profile");
        }
    }

    private void DeleteProfile()
    {
        if (_running || _document.Profiles.Count <= 1) return;
        if (MessageBox.Show(this, $"Delete profile '{_currentName}'?",
            "Delete profile", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) !=
            DialogResult.Yes) return;
        var old = Current();
        _document.Profiles.Remove(old);
        _document.SelectedProfile = _document.Profiles[0].Name;
        try
        {
            ProfileStore.Save(_document);
            _currentName = _document.SelectedProfile;
            UpdateProfileList();
            LoadProfile(_currentName);
        }
        catch (Exception ex)
        {
            _document.Profiles.Add(old);
            _document.SelectedProfile = old.Name;
            MessageBox.Show(this, ex.Message, "Could not delete profile");
        }
    }

    private string? AskForName()
    {
        using var dialog = new Form
        {
            Text = "New profile", StartPosition = FormStartPosition.CenterParent,
            FormBorderStyle = FormBorderStyle.FixedDialog,
            ClientSize = new Size(400, 116), MaximizeBox = false, MinimizeBox = false
        };
        var name = new TextBox { Left = 14, Top = 15, Width = 369, Text = _currentName + " copy" };
        var ok = new Button
        {
            Text = "Create", Left = 205, Top = 61, Width = 83,
            DialogResult = DialogResult.OK
        };
        var cancel = new Button
        {
            Text = "Cancel", Left = 296, Top = 61, Width = 83,
            DialogResult = DialogResult.Cancel
        };
        dialog.Controls.AddRange(new Control[] { name, ok, cancel });
        dialog.AcceptButton = ok;
        dialog.CancelButton = cancel;
        return dialog.ShowDialog(this) == DialogResult.OK ? name.Text : null;
    }

    private void RefreshDevices()
    {
        if (_running) return;
        try
        {
            string? previous = (_devices.SelectedItem as DeviceChoice)?.Info.Path;
            _devices.Items.Clear();
            foreach (var device in G13DeviceDiscovery.Enumerate()
                .Where(i => i.InputReportLength > 0))
                _devices.Items.Add(new DeviceChoice(device));
            var selected = _devices.Items.Cast<DeviceChoice>().FirstOrDefault(c => c.Info.Path.Equals(previous, StringComparison.OrdinalIgnoreCase));
            if (selected != null) _devices.SelectedItem = selected;
            else if (_devices.Items.Count > 0) _devices.SelectedIndex = 0;
            _status.Text = _devices.Items.Count == 0
                ? "No readable G13 HID interface detected."
                : "G13 interface detected. Select outputs and click Start forwarding.";
        }
        catch (Exception ex)
        {
            _status.Text = "G13 enumeration failed: " + ex.Message;
        }
        UpdateControlState();
    }

    private void LoadOutputPreferences()
    {
        try
        {
            var preferences = ForwardingOutputPreferences.Load(ForwardingOutputPreferences.FilePath);
            _keyboardMouse.Checked = preferences.KeyboardMouse;
            _vJoyEnabled.Checked = preferences.VirtualJoystick;
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Could not load output preferences. Both outputs default to enabled; forwarding is still stopped. " + ex.Message,
                "Output preferences", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void SaveOutputPreferences()
    {
        try
        {
            new ForwardingOutputPreferences { KeyboardMouse = _keyboardMouse.Checked,
                VirtualJoystick = _vJoyEnabled.Checked }.Save(ForwardingOutputPreferences.FilePath);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Could not remember output settings: " + ex.Message,
                "Output preferences", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private bool? RefreshLgsWarning()
    {
        _nextLgsPoll = DateTime.UtcNow.AddSeconds(3);
        bool? detected = null;
        try
        {
            var processes = System.Diagnostics.Process.GetProcessesByName("LCore");
            try { detected = processes.Any(p => ForwardingOutputPolicy.IsLogitechGamingSoftware(p.ProcessName)); }
            finally { foreach (var process in processes) process.Dispose(); }
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception
            or System.Security.SecurityException or NotSupportedException)
        {
            // A failed scan is not evidence that LGS is absent.
        }
        _lgsWarning.Text = detected switch
        {
            true => "Warning: Logitech Gaming Software is running. Both apps may send G13 macros. Exit LGS.",
            false => "",
            null => "Could not check whether Logitech Gaming Software is running."
        };
        _lgsWarning.Visible = detected != false;
        return detected;
    }

    private void HideWorkspaceToTray()
    {
        if (_startingForwarding || _stoppingForwarding || _k8850Workspace?.IsBusy == true) return;
        if (_running && MessageBox.Show(this,
            "G13 forwarding will continue while the workspace is hidden. " +
            "Use the G13Reborn notification-area icon to stop forwarding or reopen the workspace.\r\n\r\nHide now?",
            "Hide to tray", MessageBoxButtons.YesNo, MessageBoxIcon.Information,
            MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
        try
        {
            EnsureTrayIcon();
            RefreshTrayState();
            _trayIcon!.Visible = true;
            Hide();
        }
        catch (Exception ex)
        {
            if (_trayIcon != null) _trayIcon.Visible = false;
            Show();
            MessageBox.Show(this, ex.Message, "Could not hide to tray", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void EnsureTrayIcon()
    {
        if (_trayIcon != null) return;
        _trayMenu = new ContextMenuStrip();
        _trayState = new ToolStripMenuItem("G13 stopped") { Enabled = false };
        _trayWarning = new ToolStripMenuItem("See workspace for warnings") { Enabled = false, Visible = false };
        var open = new ToolStripMenuItem("Open G13Reborn");
        open.Click += (_, _) => RestoreWorkspaceFromTray();
        _trayStop = new ToolStripMenuItem("Stop / release G13");
        _trayStop.Click += async (_, _) =>
        {
            if (!_running || _startingForwarding || _stoppingForwarding) return;
            try { await StopForwardingAsync(); }
            catch (Exception ex)
            {
                RestoreWorkspaceFromTray();
                MessageBox.Show(this, ex.Message, "Stop forwarding", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        };
        _trayExit = new ToolStripMenuItem("Exit G13Reborn");
        _trayExit.Click += (_, _) =>
        {
            if (_startingForwarding || _stoppingForwarding) return;
            // Restore first so any existing unsaved-change or busy-operation
            // confirmation is visible, and cancellation leaves a usable window.
            RestoreWorkspaceFromTray();
            Close();
        };
        _trayMenu.Items.AddRange(new ToolStripItem[] { _trayState, _trayWarning,
            new ToolStripSeparator(), open, _trayStop, new ToolStripSeparator(), _trayExit });
        _trayMenu.Opening += (_, _) => RefreshTrayState();
        _trayIcon = new NotifyIcon { Icon = SystemIcons.Application,
            Text = "G13Reborn", ContextMenuStrip = _trayMenu };
        _trayIcon.DoubleClick += (_, _) => RestoreWorkspaceFromTray();
    }

    private void RestoreWorkspaceFromTray()
    {
        if (IsDisposed || Disposing) return;
        Show();
        if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
        Activate();
        if (_trayIcon != null) _trayIcon.Visible = false;
    }

    private void RefreshTrayState()
    {
        if (_trayIcon == null || _trayState == null || _trayStop == null ||
            _trayExit == null || _trayWarning == null) return;
        bool transitioning = _startingForwarding || _stoppingForwarding;
        string text = _startingForwarding ? "G13 starting" : _stoppingForwarding ? "G13 stopping" :
            _running ? "G13 forwarding" : "G13 stopped";
        string tooltip = "G13Reborn — " + text;
        if (_trayIcon.Text != tooltip) _trayIcon.Text = tooltip;
        string profile;
        lock (_gate)
        {
            profile = _running && _activeProfile != null
                ? ": " + _activeProfile.Name + (_activeProfile.UseMappingLayers ? $" M{_activeLayer}" : "")
                : "";
        }
        _trayState.Text = text + profile.Replace("&", "&&");
        // Control.Visible includes ancestor visibility. While the workspace is
        // hidden it cannot tell us whether a warning would otherwise be shown.
        _trayWarning.Visible = !string.IsNullOrWhiteSpace(_lgsWarning.Text) ||
            (_running && !string.IsNullOrWhiteSpace(_outputWarning.Text));
        _trayStop.Enabled = _running && !transitioning;
        _trayExit.Enabled = !transitioning;
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        if (_trayIcon != null)
        {
            _trayIcon.Visible = false;
            _trayIcon.Dispose();
            _trayIcon = null;
        }
        _trayMenu?.Dispose();
        _trayMenu = null;
        base.OnFormClosed(e);
    }

    private void OpenGameControllers()
    {
        try
        {
            var info = new System.Diagnostics.ProcessStartInfo(
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "control.exe"),
                "joy.cpl") { UseShellExecute = true };
            using var process = System.Diagnostics.Process.Start(info);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Game Controllers", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void ShowAssignmentReference()
    {
        if (_assignmentReference is { IsDisposed: false })
        {
            if (_assignmentReference.WindowState == FormWindowState.Minimized)
                _assignmentReference.WindowState = FormWindowState.Normal;
            _assignmentReference.Activate();
            return;
        }
        _assignmentReference = new AssignmentReferenceWindow(GetReferenceSnapshot,
            _selectedFamily == DeviceFamily.K8850);
        _assignmentReference.FormClosed += (_, _) => _assignmentReference = null;
        _assignmentReference.Show(this);
    }

    private void ShowAssignmentConflicts()
    {
        using var dialog = new AssignmentConflictDialog(
            layer => GetReferenceSnapshot(false, layer, includeOutputStatus: false),
            layer =>
            {
                if (_k8850Workspace != null) return _k8850Workspace.AssignmentSnapshot(layer);
                var store = K8850Profiles.Load();
                var snapshot = K8850Dialog.ProfileAssignmentSnapshot(
                    store.Profiles.First(p => p.Name == store.Active), layer == 0 ? 1 : layer);
                return snapshot with { Note = "Saved local profile (editor not loaded); layer 1 if following editor. Hardware not verified." };
            });
        dialog.ShowDialog(this);
    }

    private ReferenceSnapshot GetReferenceSnapshot(bool k8850, int requestedLayer) =>
        GetReferenceSnapshot(k8850, requestedLayer, includeOutputStatus: true);

    private ReferenceSnapshot GetReferenceSnapshot(bool k8850, int requestedLayer, bool includeOutputStatus)
    {
        if (k8850)
            return _k8850Workspace?.AssignmentSnapshot(requestedLayer) ??
                new ReferenceSnapshot("K8850 — editor not loaded",
                    "Open the K8850 page once to load its local profile.", Array.Empty<ReferenceAssignment>());

        MappingProfile? active;
        int layer;
        lock (_gate)
        {
            active = _running ? _activeProfile : null;
            layer = requestedLayer == 0 ? (active != null ? _activeLayer : _editingLayer) : requestedLayer;
        }
        bool layered = active?.UseMappingLayers ?? _enableLayers.Checked;
        if (!layered) layer = 1;
        IReadOnlyDictionary<int, ButtonAction> bindings;
        if (active != null)
            bindings = layer switch { 2 => active.M2Buttons, 3 => active.M3Buttons, _ => active.Buttons };
        else if (layer == _editingLayer)
            bindings = ReadGridBindings(commitEdit: false);
        else
            bindings = _pendingLayerMaps.GetValueOrDefault(layer) ?? new Dictionary<int, ButtonAction>();
        var rows = G13ButtonMappings.PhysicalButtons.Select(button =>
        {
            if (layered && G13MappingLayers.SelectorBits.Contains(button.Bit))
                return new ReferenceAssignment(button.Name, "Layer selector", "");
            var action = bindings.GetValueOrDefault(button.Bit);
            if (action == null || action.Kind == MappingKind.None)
                return new ReferenceAssignment(button.Name, "", "");
            string detail = action.Parameter;
            if (includeOutputStatus && active != null && action.Kind == MappingKind.VJoyButton && _vJoy == null)
                detail += " (output disabled)";
            else if (includeOutputStatus && active != null && action.Kind != MappingKind.VJoyButton && !_nativeOutputEnabled)
                detail += " (output disabled)";
            return new ReferenceAssignment(button.Name, action.Kind.ToString(), detail);
        }).ToList();
        if (_vJoyEnabled.Checked)
            rows.Add(new ReferenceAssignment("Thumbstick", "Virtual joystick X/Y", active == null ? "Configured" : "Forwarding"));
        return new ReferenceSnapshot($"G13 — {active?.Name ?? _currentName}" +
            (layered ? $" — M{layer}" : ""),
            active != null
                ? (requestedLayer == 0 ? "Live active profile and layer." : "Selected layer of the active profile; may not be the current physical layer.")
                : "Local editor reference. Forwarding is stopped; assignments may be unsaved.",
            rows);
    }

    private void ShowVJoyDiagnostics()
    {
        if (_running || _startingForwarding || _stoppingForwarding) return;
        using var dialog = new VJoyDiagnosticsDialog();
        dialog.ShowDialog(this);
    }

    private void StartForwarding()
    {
        if (_running || _startingForwarding || _stoppingForwarding) return;
        if (_k8850Workspace?.IsBusy == true)
        {
            MessageBox.Show(this, "Finish the K8850 hardware operation before starting G13 forwarding.");
            return;
        }
        _startingForwarding = true;
        UpdateControlState();
        try { StartForwardingCore(); }
        finally { _startingForwarding = false; UpdateControlState(); }
    }

    private void StartForwardingCore()
    {
        if (_running) return;
        if (_devices.SelectedItem is not DeviceChoice device)
        {
            MessageBox.Show(this, "Select a G13 HID interface.");
            return;
        }
        if (!_vJoyEnabled.Checked && !_keyboardMouse.Checked)
        {
            MessageBox.Show(this, "Enable at least one output type.");
            return;
        }
        if (!SaveCurrentProfile()) return;
        var applicableProfiles = _autoSwitch.Checked
            ? _document.Profiles.Where(p => p == Current() || p.ExecutableNames.Count > 0)
            : new[] { Current() }.AsEnumerable();
        var warnings = ForwardingOutputPolicy.Warnings(applicableProfiles,
            _keyboardMouse.Checked, _vJoyEnabled.Checked);
        if (warnings.Count > 0 && MessageBox.Show(this,
            string.Join(Environment.NewLine, warnings) +
            "\r\n\r\nContinue with those assignments disabled?",
            "Output configuration", MessageBoxButtons.YesNo, MessageBoxIcon.Warning,
            MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
        bool? lgs = RefreshLgsWarning();
        if (lgs != false && MessageBox.Show(this,
            (lgs == true
                ? "Logitech Gaming Software (LCore.exe) is running. It can execute its own G13 mappings and macros alongside G13Reborn. Exit Logitech Gaming Software from its notification-area icon first."
                : "Unable to check whether Logitech Gaming Software is running.") +
            "\r\n\r\nStart forwarding anyway?",
            "Logitech Gaming Software conflict", MessageBoxButtons.YesNo, MessageBoxIcon.Warning,
            MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;

        try
        {
            var profile = Current().Clone(Current().Name);
            var effectiveProfile = profile.UseMappingLayers ? profile.ForLayer(1) : profile;
            var engine = new ButtonTransitionEngine(effectiveProfile);
            // Enumerate output-capable HID collections only if hardware
            // status/colour output was explicitly enabled by the user.
            var outputs = profile.UseProfileRgb || _document.LcdStatusEnabled ||
                _document.Profiles.Any(p => p.UseMappingLayers)
                ? G13DeviceDiscovery.Enumerate()
                : Array.Empty<G13DeviceInfo>();
            G13DeviceInfo? rgb = outputs.FirstOrDefault(x =>
                x.FeatureReportLength is >= G13HardwareReports.FeatureLength and <= 4096);
            G13DeviceInfo? lcd = outputs.FirstOrDefault(x =>
                x.OutputReportLength == G13HardwareReports.LcdReportLength);
            // Open vJoy first, so a driver failure never starts keyboard injection.
            VJoyDevice? vjoy = null;
            if (_vJoyEnabled.Checked)
            {
                try { vjoy = VJoyDevice.Open(1); }
                catch (Exception ex)
                {
                    _status.Text = "Could not start vJoy: " + ex.Message;
                    if (MessageBox.Show(this, ex.Message + "\r\n\r\nOpen vJoy diagnostics?",
                        "vJoy unavailable", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes)
                    {
                        using var dialog = new VJoyDiagnosticsDialog();
                        dialog.ShowDialog(this);
                    }
                    return;
                }
            }
            G13InputReader reader;
            try { reader = G13InputReader.Open(device.Info); }
            catch { vjoy?.Dispose(); throw; }

            var cancellation = new CancellationTokenSource();
            lock (_gate)
            {
                _activeProfile = profile;
                _effectiveProfile = effectiveProfile;
                _activeLayer = 1;
                _layerSelector.Reset();
                Interlocked.Exchange(ref _pendingLayerLedUpdate, 0);
                _engine = engine;
                _macroDetector = new MacroTriggerDetector(effectiveProfile);
                _lastReport = null;
                _releaseGate.Clear();
                _analogSwitchGate.Reset();
                _vJoy = vjoy;
                _reader = reader;
                _rgbOutputDevice = rgb;
                _lcdOutputDevice = lcd;
                _lcdFailed = false;
                _nextLcdWrite = DateTime.MinValue;
                _layerLedWarningShown = false;
                _nativeOutputEnabled = _keyboardMouse.Checked;
                _cancellation = cancellation;
            }
            _running = true;
            ResetManagedAttempt();
            _profileReason = "Starting with selected fallback";
            _nextForegroundPoll = DateTime.MinValue;
            _readTask = Task.Run(() => RunReaderAsync(reader, cancellation.Token));
            _status.Text = "Running: " + profile.Name +
                " — press Stop / release before modifying profiles.";
            ApplyProfileRgb(profile);
            if (profile.UseMappingLayers) ApplyLayerLeds(1);
            UpdateControlState();
        }
        catch (Exception ex)
        {
            _status.Text = "Could not start: " + ex.Message;
            MessageBox.Show(this, ex.Message, "Could not start forwarding",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private async Task RunReaderAsync(G13InputReader reader, CancellationToken token)
    {
        try
        {
            await reader.ReadAsync(ProcessReport, token);
        }
        catch (Exception) when (token.IsCancellationRequested) { }
        catch (Exception ex)
        {
            if (IsDisposed || !IsHandleCreated) return;
            try
            {
                BeginInvoke((MethodInvoker)(async () =>
                {
                    if (IsDisposed) return;
                    await StopForwardingAsync();
                    _status.Text = "Forwarding stopped: " + ex.Message;
                }));
            }
            catch (InvalidOperationException) { }
        }
    }

    private void ProcessReport(byte[] bytes)
    {
        if (!G13InputReport.TryParse(bytes, out var report) || report is null)
            return;

        Interlocked.Increment(ref _inputReports);
        Volatile.Write(ref _lastX, report.X);
        Volatile.Write(ref _lastY, report.Y);
        int count = report.PressedGKeys.Count() + report.PressedAuxiliaryKeys.Count();
        Volatile.Write(ref _pressedCount, count);

        lock (_gate)
        {
            // Stop / release must prevent new input even if one last USB
            // report arrives before cancellation closes the HID stream.
            if (!Volatile.Read(ref _running))
                return;
            _lastReport = report;
            if (_activeProfile is null || _engine is null ||
                _effectiveProfile is null)
                return;
            if (_activeProfile.UseMappingLayers)
            {
                int? selected = _layerSelector.Detect(report);
                if (selected.HasValue && selected.Value != _activeLayer)
                    SwitchActiveLayerLocked(selected.Value, report);
                // Reserved physical M keys never become user mappings
                // while M-layer mode is enabled.
                report = G13MappingLayers.WithoutModeKeys(report);
            }
            // Held controls cannot produce a second press in the new layer
            // until they have physically been released.
            G13InputReport safeReport = _releaseGate.Filter(report);
            if (_vJoy is not null)
            {
                if (_activeProfile.ThumbstickMode == ThumbstickOutputMode.Analog &&
                    _analogSwitchGate.Allows(report.X, report.Y, _activeProfile.DeadzonePercent / 100.0))
                    _vJoy.Update(report.X, report.Y, _activeProfile.DeadzonePercent / 100.0,
                        _activeProfile.InvertY, _activeProfile.ThumbstickSensitivityPercent,
                        _activeProfile.ThumbstickCurveExponent);
                else _vJoy.Update(127, 128, .10, false); // centre axes; keep buttons
                _vJoy.UpdateButtons(_effectiveProfile.GetVirtualButtons(
                    safeReport, _vJoy.ButtonCount));
            }
            if (_nativeOutputEnabled)
            {
                foreach (var action in _engine.Apply(safeReport))
                    foreach (var allowed in _deferredNormal.Receive(action))
                        _output.ApplyNormal(allowed);

                // Process BOTH press and release edges. A while-held
                // macro stops immediately on release; toggle stops on its
                // next fresh press. Repeated HID reports do not retrigger.
                // Only one macro can own the output at a time.
                if (_macroDetector is not null)
                    foreach (MacroButtonTransition transition in
                             _macroDetector.DetectTransitions(safeReport))
                    {
                        MacroDefinition? macro = _activeProfile.Macros.FirstOrDefault(m =>
                            string.Equals(m.Name, transition.MacroName,
                                StringComparison.OrdinalIgnoreCase));
                        if (macro is null) continue;
                        bool isActive = _macroCancel is not null &&
                            _playingMacroBit == transition.Bit;
                        MacroRepeatAction action = MacroRepeatPolicy.OnTransition(
                            macro.RepeatMode, transition.IsPressed, isActive);
                        if (action == MacroRepeatAction.Stop)
                            CancelMacroLocked();
                        else if (action == MacroRepeatAction.Start)
                            TryStartMacroLocked(macro.Clone(), transition.Bit);
                    }
            }
            Interlocked.Increment(ref _forwardedReports);
        }
    }

    /// <summary>Called under _gate from the physical input reader.</summary>
    private void SwitchActiveLayerLocked(int layer, G13InputReport physicalReport)
    {
        if (_activeProfile is null || !_activeProfile.UseMappingLayers ||
            layer == _activeLayer) return;

        // Stop toggle/held macros and release every old-layer key/button.
        // This prevents sticky keys and duplicate vJoy/keyboard outputs.
        CancelMacroLocked();
        if (_engine is not null && _nativeOutputEnabled)
            foreach (InputEvent action in _engine.ReleaseAll())
                _output.ApplyNormal(action);
        _vJoy?.UpdateButtons(0);

        _releaseGate.BlockCurrentlyHeld(physicalReport);
        _activeLayer = layer;
        _effectiveProfile = _activeProfile.ForLayer(layer);
        _engine = new ButtonTransitionEngine(_effectiveProfile);
        _macroDetector = new MacroTriggerDetector(_effectiveProfile);
        // HID feature writes happen on the UI thread, not under _gate
        // inside the input reader.
        Interlocked.Exchange(ref _pendingLayerLedUpdate, layer);
    }

    private void TryStartMacroLocked(MacroDefinition macro, int physicalBit)
    {
        // Called under _gate; do not queue overlapping macros. A retrigger
        // requires a physical release and a fresh press.
        if (_macroCancel is not null || !_nativeOutputEnabled)
            return;

        var cancellation = new CancellationTokenSource();
        _macroCancel = cancellation;
        _playingMacro = macro.Name;
        _playingMacroBit = physicalBit;
        if (macro.Mode == MacroMode.Text)
            _deferredNormal.Begin();
        bool finishedSuccessfully = false;
        _macroTask = Task.Run(async () =>
        {
            try
            {
                await MacroRepeatRunner.ExecuteAsync(macro,
                    action =>
                    {
                        lock (_gate)
                            if (ReferenceEquals(_macroCancel, cancellation) &&
                                !cancellation.IsCancellationRequested)
                                _output.ApplyMacro(action);
                    },
                    text =>
                    {
                        // One lock + one SendInput array per text chunk.
                        // G1 keyboard events cannot interleave between
                        // letters of the same macro text chunk.
                        lock (_gate)
                            if (ReferenceEquals(_macroCancel, cancellation) &&
                                !cancellation.IsCancellationRequested)
                                Win32InputSender.SendUnicodeText(text);
                    },
                    () =>
                    {
                        // A pass can intentionally finish with held
                        // keys/mouse buttons. Release before repeating.
                        lock (_gate)
                            if (ReferenceEquals(_macroCancel, cancellation) &&
                                !cancellation.IsCancellationRequested)
                                _output.ReleaseMacro();
                    },
                    cancellation.Token);
                finishedSuccessfully = true;
            }
            catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
            catch (Exception ex)
            {
                try
                {
                    if (!IsDisposed && IsHandleCreated)
                        BeginInvoke((MethodInvoker)(() =>
                        {
                            if (!IsDisposed)
                                _status.Text = $"Macro '{macro.Name}' failed: {ex.Message}";
                        }));
                }
                catch (InvalidOperationException) { }
            }
            finally
            {
                lock (_gate)
                {
                    if (ReferenceEquals(_macroCancel, cancellation))
                    {
                        // A sequence may leave a KeyDown/MouseDown deliberately
                        // held. Release it even after successful completion.
                        try { _output.ReleaseMacro(); }
                        catch { /* best effort if Windows rejects the release */ }

                        // The normal G-key events pressed during text typing
                        // are replayed only after successful completion.
                        // On cancel or error, discard them; never replay into
                        // another foreground application.
                        IReadOnlyList<InputEvent> deferred =
                            _deferredNormal.End(finishedSuccessfully &&
                                !cancellation.IsCancellationRequested);
                        foreach (InputEvent action in deferred)
                        {
                            try { _output.ApplyNormal(action); }
                            catch { /* macro failure is already handled */ }
                        }

                        _macroCancel = null;
                        _macroTask = null;
                        _playingMacro = null;
                        _playingMacroBit = -1;
                    }
                }
                cancellation.Dispose();
            }
        });
    }

    /// <summary>Must be called under _gate.</summary>
    private void CancelMacroLocked()
    {
        CancellationTokenSource? cancellation = _macroCancel;
        _macroCancel = null;
        _macroTask = null;
        _playingMacro = null;
        _playingMacroBit = -1;
        cancellation?.Cancel();
        _deferredNormal.End(replay: false);
        try { _output.ReleaseMacro(); }
        catch { /* best effort: still reset the rest of the output */ }
    }

    private async Task StopForwardingAsync()
    {
        if (!_running || _stoppingForwarding) return;
        _stoppingForwarding = true;
        Volatile.Write(ref _running, false);
        _nextManagedPoll = DateTime.MinValue;
        UpdateControlState();
        try
        {
            var cancellation = _cancellation;
            var reader = _reader;
            var readTask = _readTask;
            lock (_gate) CancelMacroLocked();
            cancellation?.Cancel();
            reader?.Dispose();
            try
            {
                if (readTask is not null)
                    await readTask;
            }
            catch (Exception) { /* stopping / input errors are handled by the reader */ }
            cancellation?.Dispose();
            lock (_gate)
            {
                if (_engine is not null && _nativeOutputEnabled)
                {
                    foreach (var command in _engine.ReleaseAll())
                    {
                        try { _output.ApplyNormal(command); }
                        catch { /* best effort on shutdown */ }
                    }
                    try { _output.ReleaseAll(); }
                    catch { /* best effort */ }
                }
                _vJoy?.Dispose();
                _vJoy = null;
                _engine = null;
                _macroDetector = null;
                _activeProfile = null;
                _effectiveProfile = null;
                _activeLayer = 1;
                _layerSelector.Reset();
                Interlocked.Exchange(ref _pendingLayerLedUpdate, 0);
                _reader = null;
                _rgbOutputDevice = null;
                _lcdOutputDevice = null;
                _lcdFailed = false;
                _nextLcdWrite = DateTime.MinValue;
                _layerLedWarningShown = false;
                _readTask = null;
                _cancellation = null;
                _nativeOutputEnabled = false;
                _lastReport = null;
                _releaseGate.Clear();
                _analogSwitchGate.Reset();
            }
            _profileReason = "Forwarding stopped";
            _status.Text = "Stopped. All injected keys/buttons released.";
        }
        finally { _stoppingForwarding = false; UpdateControlState(); }
    }

    private void RefreshStatus()
    {
        if (DateTime.UtcNow >= _nextLgsPoll) RefreshLgsWarning();
        if (_running && DateTime.UtcNow >= _nextForegroundPoll)
        {
            _nextForegroundPoll = DateTime.UtcNow.AddMilliseconds(300);
            var foreground = ForegroundExecutable.Capture();
            string previousName;
            lock (_gate) previousName = _activeProfile?.Name ?? _currentName;
            var decision = ExecutableProfileMatcher.ResolveForeground(
                _document, _currentName, previousName, foreground, _autoSwitch.Checked);
            _profileReason = decision.Reason;
            try
            {
                SwitchActiveProfile(decision.Profile);
            }
            catch (Exception ex)
            {
                // Native output has failed. Stop feeding inputs and report why.
                _ = StopAfterProfileErrorAsync(ex);
            }
        }
        string activeName;
        string? playingMacro;
        string activeLayerName;
        string stickMode;
        bool waitingForNeutral;
        (double X, double Y) commandedAxes;
        lock (_gate)
        {
            activeName = _activeProfile?.Name ?? "(stopped)";
            activeLayerName = _activeProfile?.UseMappingLayers == true
                ? $" M{_activeLayer}" : "";
            playingMacro = _playingMacro;
            stickMode = _activeProfile is { } p ? ModeName(p.ThumbstickMode, p.MinecraftAnalogMovement) : "—";
            waitingForNeutral = _vJoy != null && _activeProfile?.ThumbstickMode == ThumbstickOutputMode.Analog &&
                _analogSwitchGate.WaitingForNeutral;
            commandedAxes = _vJoy?.LastCommandedAxes ?? (0.0, 0.0);
        }
        _activeProfileInfo.Text = _running
            ? "Active forwarding: " + activeName + activeLayerName + " | " + stickMode +
                " | " + _profileReason + (waitingForNeutral ? " | Centre stick" : "")
            : "Active forwarding: stopped";
        _forwardingLed.ForeColor = _startingForwarding || _stoppingForwarding || waitingForNeutral
            ? Color.DarkGoldenrod : _running ? Color.ForestGreen : Color.Firebrick;
        if (_running)
        {
            MappingProfile? active;
            lock (_gate) active = _activeProfile;
            var warnings = active == null ? new List<string>() :
                ForwardingOutputPolicy.Warnings(new[] { active }, _nativeOutputEnabled, _vJoy != null).ToList();
            var snapshot = _minecraftSession.Snapshot;
            if (active != null && snapshot?.AnalogArmOption == true && snapshot.JoystickTrialArmed &&
                snapshot.AnalogMovementEnabled != (active.ThumbstickMode == ThumbstickOutputMode.Analog &&
                    active.MinecraftAnalogMovement))
                warnings.Add("Minecraft analog arm differs from active profile (last read). Use Minecraft advanced to refresh and disarm/re-arm if needed.");
            _outputWarning.Text = string.Join(Environment.NewLine, warnings);
            _outputWarning.Visible = warnings.Count > 0;
        }
        else _outputWarning.Visible = false;
        RenderActivationStatus();
        _ = RefreshManagedMinecraftAsync();
        _ = ReadIdleMinecraftStatusAsync();
        _ = ReadDropTelemetryAsync();
        if (_trayIcon?.Visible == true) RefreshTrayState();
        int selectedLedLayer = Interlocked.Exchange(ref _pendingLayerLedUpdate, 0);
        if (_running && selectedLedLayer != 0)
            ApplyLayerLeds(selectedLedLayer);
        _activity.Text =
            $"HID input reports: {Interlocked.Read(ref _inputReports):N0}  |  " +
            $"Processed reports: {Interlocked.Read(ref _forwardedReports):N0}  |  " +
            $"Stick raw X/Y: {Volatile.Read(ref _lastX)}/{Volatile.Read(ref _lastY)}  |  " +
            $"vJoy X/Y: {commandedAxes.X:F2}/{commandedAxes.Y:F2}  |  " +
            $"Pressed controls: {Volatile.Read(ref _pressedCount)}" +
            (playingMacro is null ? "" : $"  |  Macro: {playingMacro}");

        if (_running && _document.LcdStatusEnabled &&
            !_lcdFailed && !_lcdBusy && _lcdOutputDevice is not null &&
            DateTime.UtcNow >= _nextLcdWrite)
        {
            _nextLcdWrite = DateTime.UtcNow.AddSeconds(1);
            _ = UpdateLcdStatusAsync(activeName + activeLayerName, playingMacro);
        }
    }

    private async Task UpdateLcdStatusAsync(string profile, string? macro)
    {
        if (_lcdOutputDevice is not G13DeviceInfo device || _lcdBusy || !_running)
            return;
        CancellationToken token = _cancellation?.Token ?? CancellationToken.None;
        _lcdBusy = true;
        try
        {
            byte[] frame = G13LcdStatusRenderer.Render(
                profile, macro, DateTime.Now);
            token.ThrowIfCancellationRequested();
            await G13OutputDevice.SendLcdFrameAsync(device, frame, token);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            // Stop / release cancelled an in-flight write.
        }
        catch (Exception ex)
        {
            // LCD is optional; keep keyboard and mouse forwarding alive.
            _lcdFailed = true;
            if (!IsDisposed && _running)
                _status.Text = "LCD status disabled until next Start: " + ex.Message;
        }
        finally { _lcdBusy = false; }
    }

    private void ApplyLayerLeds(int layer)
    {
        if (_rgbOutputDevice is not G13DeviceInfo device)
        {
            if (!_layerLedWarningShown)
                _status.Text = "M-key LED HID interface not found. Input layers still work.";
            _layerLedWarningShown = true;
            return;
        }
        try
        {
            // Preserve the MR indicator state if the firmware exposes it;
            // otherwise default to off. We own M1-M3 only in layer mode.
            bool mr = false;
            try
            {
                mr = (G13OutputDevice.ReadMacroLedMask(device) & 8) != 0;
            }
            catch { /* readback is optional for writing M LEDs */ }
            G13OutputDevice.SetMacroLeds(device,
                layer == 1, layer == 2, layer == 3, mr);
        }
        catch (Exception ex)
        {
            if (!_layerLedWarningShown)
                _status.Text = "M-layer LED update failed: " + ex.Message;
            _layerLedWarningShown = true;
        }
    }

    private void ApplyProfileRgb(MappingProfile profile)
    {
        if (!profile.UseProfileRgb) return;
        if (_rgbOutputDevice is not G13DeviceInfo device)
        {
            _status.Text = "No G13 RGB feature interface found; forwarding remains active.";
            return;
        }
        try
        {
            G13OutputDevice.SetRgb(device,
                (byte)(profile.ProfileRgb >> 16),
                (byte)(profile.ProfileRgb >> 8),
                (byte)profile.ProfileRgb);
        }
        catch (Exception ex)
        {
            // Colour is cosmetic; do not stop input output or loop retries.
            _status.Text = "Profile RGB not applied: " + ex.Message;
        }
    }

    private void SwitchActiveProfile(MappingProfile selected)
    {
        lock (_gate)
        {
            if (_activeProfile is null ||
                string.Equals(_activeProfile.Name, selected.Name,
                    StringComparison.OrdinalIgnoreCase))
                return;

            // Cancel an in-flight macro before assigning another profile.
            // The worker checks cancellation under the same _gate, so it
            // cannot inject another event after this cancellation.
            CancelMacroLocked();
            // Release old output before accepting any input in the new profile.
            if (_engine is not null && _nativeOutputEnabled)
                foreach (InputEvent action in _engine.ReleaseAll())
                    _output.ApplyNormal(action);
            _vJoy?.UpdateButtons(0);

            _releaseGate.BlockCurrentlyHeld(_lastReport);
            _analogSwitchGate.Block();
            _vJoy?.Update(127, 128, .10, false);
            _activeProfile = selected.Clone(selected.Name);
            _activeLayer = 1;
            _layerSelector.Seed(_lastReport);
            _effectiveProfile = _activeProfile.UseMappingLayers
                ? _activeProfile.ForLayer(1) : _activeProfile;
            _engine = new ButtonTransitionEngine(_effectiveProfile);
            _macroDetector = new MacroTriggerDetector(_effectiveProfile);
            Interlocked.Exchange(ref _pendingLayerLedUpdate,
                _activeProfile.UseMappingLayers ? 1 : 0);
        }

        _status.Text = $"Switched to '{selected.Name}'. " + _profileReason + ".";
        _nextLcdWrite = DateTime.MinValue;
        ApplyProfileRgb(selected);
    }

    private async Task StopAfterProfileErrorAsync(Exception ex)
    {
        if (!_running) return;
        await StopForwardingAsync();
        if (!IsDisposed)
            _status.Text = "Automatic profile switch failed: " + ex.Message;
    }

    private void UpdateControlState()
    {
        bool editable = !_running && !_startingForwarding && !_stoppingForwarding;
        _profiles.Enabled = editable;
        _addProfile.Enabled = editable;
        _deleteProfile.Enabled = editable && _document.Profiles.Count > 1;
        _saveProfile.Enabled = editable;
        _editMacros.Enabled = editable;
        _minecraftAction.Enabled = editable;
        _hardware.Enabled = editable;
        _autoSwitch.Enabled = editable;
        _manageMinecraft.Enabled = editable;
        _associatedExecutables.Enabled = editable;
        _devices.Enabled = editable;
        _refresh.Enabled = editable;
        _keyboardMouse.Enabled = editable;
        _vJoyEnabled.Enabled = editable;
        _deadzone.Enabled = editable;
        _invertY.Enabled = editable;
        _thumbstick.Enabled = !_startingForwarding && !_stoppingForwarding;
        _useRgb.Enabled = editable;
        _pickRgb.Enabled = editable;
        _lcdStatus.Enabled = editable;
        _editLayer.Enabled = editable && _enableLayers.Checked;
        _enableLayers.Enabled = editable;
        _grid.ReadOnly = !editable;
        _grid.Columns["Minecraft"]!.ReadOnly = true;
        UpdateMinecraftControls();
        _forwardingButton.Text = _startingForwarding ? "Starting..." : _stoppingForwarding ? "Stopping..." :
            _running ? "Stop / release" : "Start forwarding";
        _vJoyDiagnostics.Enabled = editable;
        _forwardingButton.Enabled = !_startingForwarding && !_stoppingForwarding &&
            (_running || _devices.SelectedItem is not null);
        _hideToTray.Enabled = !_startingForwarding && !_stoppingForwarding;
        RefreshTrayState();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (_minecraftBusy || _startingForwarding || _stoppingForwarding)
        {
            e.Cancel = true;
            return;
        }
        // An embedded editor does not own the application lifetime. Save it
        // explicitly and refuse to dispose it during an in-flight hardware operation.
        if (_k8850Workspace?.IsBusy == true)
        {
            MessageBox.Show(this, "Finish the K8850 hardware operation before closing.");
            e.Cancel = true;
            return;
        }
        if (_k8850Workspace != null && !_k8850Workspace.TrySaveForWorkspaceClose())
        {
            e.Cancel = true;
            return;
        }
        // Don't leave the feeder holding key/mouse inputs after a window close.
        // Stop synchronously on shutdown; cancellation/dispose breaks ReadAsync.
        _timer.Stop();
        if (_running)
        {
            Volatile.Write(ref _running, false);
            lock (_gate) CancelMacroLocked();
            _cancellation?.Cancel();
            _reader?.Dispose();
            try { _readTask?.GetAwaiter().GetResult(); }
            catch { }
            lock (_gate)
            {
                CancelMacroLocked();
                if (_engine is not null && _nativeOutputEnabled)
                {
                    foreach (var action in _engine.ReleaseAll())
                        try { _output.ApplyNormal(action); } catch { }
                    try { _output.ReleaseAll(); } catch { }
                }
                _vJoy?.Dispose();
                _vJoy = null;
                _lastReport = null;
                _releaseGate.Clear();
            }
            _cancellation?.Dispose();
            _running = false;
        }
        if (!_running && _dirty && !ResolveUnsavedChanges())
        {
            e.Cancel = true;
            _timer.Start();
        }
        base.OnFormClosing(e);
    }
}
