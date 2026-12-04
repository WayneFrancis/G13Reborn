using G13Reborn.VirtualController;
using G13Reborn.Mapping;
using G13Reborn.Device;
using G13Reborn.Device.Hid;

namespace G13Reborn.Config;

internal sealed record ThumbstickMonitorSample(string Profile, byte RawX, byte RawY,
    double X, double Y, int Sensitivity, double Exponent, ThumbstickOutputMode Mode,
    bool Minecraft, string Forward, string Backward, string LeftKey, string RightKey, string DigitalKeys, string Output);

/// <summary>Edits staged profile settings or monitors the existing feeder, never opens another HID device.</summary>
internal sealed class ThumbstickSettingsDialog : Form
{
    private readonly ComboBox _mode = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 185 };
    private readonly TextBox _forward = new() { Width = 85 }, _backward = new() { Width = 85 },
        _left = new() { Width = 85 }, _right = new() { Width = 85 };
    private readonly FlowLayoutPanel _directions = new() { AutoSize = true, Dock = DockStyle.Fill, WrapContents = true };
    private DigitalThumbstick? _previewDigital;
    private string _previewConfig = "";
    private readonly NumericUpDown _sensitivity = new() { Minimum = 25, Maximum = 200, Increment = 5, Width = 70 };
    private readonly NumericUpDown _exponent = new() { Minimum = .5m, Maximum = 3, DecimalPlaces = 2, Increment = .05m, Width = 75 };
    // A fixed status row avoids relayout when coordinate text changes width.
    private readonly Label _status = new() { Dock = DockStyle.Fill, AutoEllipsis = true };
    private readonly Panel _graph = new BufferedGraphPanel { Dock = DockStyle.Fill, BackColor = SystemColors.Window };

    private sealed class BufferedGraphPanel : Panel
    {
        internal BufferedGraphPanel()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            UpdateStyles();
        }
    }
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 50 };
    private readonly Func<ThumbstickMonitorSample?> _read;
    private readonly bool _monitoring;
    private ThumbstickMonitorSample? _sample;
    private readonly G13DeviceInfo? _testDevice;
    private readonly double _deadzone;
    private readonly bool _invertY;
    private G13InputReader? _testReader;
    private CancellationTokenSource? _testCancel;
    private G13InputReport? _testReport;
    private string? _testError;

    internal ThumbstickOutputMode OutputMode => _mode.SelectedIndex switch { 1 => ThumbstickOutputMode.DigitalWasd, 2 => ThumbstickOutputMode.Disabled, _ => ThumbstickOutputMode.Analog };
    internal bool MinecraftAnalog => _mode.SelectedIndex == 3;
    internal string Forward => _forward.Text.Trim();
    internal string Backward => _backward.Text.Trim();
    internal string LeftKey => _left.Text.Trim();
    internal string RightKey => _right.Text.Trim();
    private static int ModeIndex(ThumbstickOutputMode mode, bool minecraft) => mode == ThumbstickOutputMode.Analog && minecraft ? 3 : (int)mode;
    internal static string KeyNames(IEnumerable<int> keys) => string.Join(" + ", keys.Select(k => ((Keys)k).ToString()));
    internal int Sensitivity => (int)_sensitivity.Value;
    internal double CurveExponent => (double)_exponent.Value;

    internal ThumbstickSettingsDialog(int sensitivity, double exponent, ThumbstickOutputMode mode, bool minecraft,
        string forward, string backward, string left, string right, bool monitoring, Func<ThumbstickMonitorSample?> read, G13DeviceInfo? testDevice = null,
        double deadzone = .10, bool invertY = false)
    {
        _monitoring = monitoring;
        _read = read;
        _testDevice = testDevice;
        _deadzone = deadzone;
        _invertY = invertY;
        Text = monitoring ? "Thumbstick — live monitor" : "Thumbstick — profile settings";
        Size = new Size(700, 480);
        MinimumSize = new Size(570, 380);
        StartPosition = FormStartPosition.CenterParent;
        WindowPlacement.Attach(this, monitoring ? "thumbstick-monitor" : "thumbstick-settings");
        _mode.Items.AddRange(new object[] { "Analog joystick", "Digital keys (WASD)", "Disabled", "Minecraft analog" });
        _mode.SelectedIndex = ModeIndex(mode, minecraft);
        _forward.Text = forward; _backward.Text = backward; _left.Text = left; _right.Text = right;
        _mode.Enabled = !monitoring;
        _sensitivity.Value = sensitivity;
        _exponent.Value = (decimal)exponent;
        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5, Padding = new Padding(10) };
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 52));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        Controls.Add(root);
        var controls = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, WrapContents = true };
        controls.Controls.AddRange(new Control[] { new Label { Text = "Output mode", AutoSize = true }, _mode, new Label { Text = "Sensitivity %", AutoSize = true }, _sensitivity,
            new Label { Text = "Curve exponent", AutoSize = true }, _exponent });
        foreach (var preset in new[] { ("Responsive", .5m), ("Linear", 1m), ("Progressive", 2m) })
        {
            var button = new Button { Text = preset.Item1, AutoSize = true, Enabled = !monitoring };
            button.Click += (_, _) => _exponent.Value = preset.Item2;
            controls.Controls.Add(button);
        }
        _sensitivity.Enabled = _exponent.Enabled = !monitoring;
        root.Controls.Add(controls, 0, 0);
        foreach (var pair in new[] { ("Forward", _forward), ("Backward", _backward), ("Left", _left), ("Right", _right) })
        {
            _directions.Controls.Add(new Label { Text = pair.Item1, AutoSize = true });
            _directions.Controls.Add(pair.Item2);
            pair.Item2.ReadOnly = monitoring;
        }
        root.Controls.Add(_directions, 0, 1);
        _directions.Visible = OutputMode == ThumbstickOutputMode.DigitalWasd;
        _status.Text = monitoring ? "Waiting for forwarded vJoy sample..." :
            "Read-only test: no keyboard, mouse or vJoy output. Adjust response while moving the stick.";
        root.Controls.Add(_status, 0, 2);
        root.Controls.Add(_graph, 0, 3);
        var bottom = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, FlowDirection = FlowDirection.RightToLeft };
        var close = new Button { Text = monitoring ? "Close" : "Cancel", AutoSize = true, DialogResult = DialogResult.Cancel };
        bottom.Controls.Add(close);
        CancelButton = close;
        if (!monitoring)
        {
            var apply = new Button { Text = "Apply to profile", AutoSize = true, DialogResult = DialogResult.OK };
            bottom.Controls.Add(apply);
            AcceptButton = apply;
            FormClosing += (_, e) =>
            {
                if (DialogResult != DialogResult.OK) return;
                try { foreach (string chord in new[] { Forward, Backward, LeftKey, RightKey }) if (chord.Length > 0) KeyboardChord.Parse(chord); }
                catch (ArgumentException ex) { e.Cancel = true; MessageBox.Show(this, ex.Message, "Invalid direction key"); }
            };
        }
        root.Controls.Add(bottom, 0, 4);
        _mode.SelectedIndexChanged += (_, _) => { _directions.Visible = OutputMode == ThumbstickOutputMode.DigitalWasd; _graph.Invalidate(); };
        _sensitivity.ValueChanged += (_, _) => _graph.Invalidate();
        _exponent.ValueChanged += (_, _) => _graph.Invalidate();
        _graph.Paint += (_, e) => Draw(e.Graphics);
        _timer.Tick += (_, _) =>
        {
            var next = _monitoring ? _read() : ReadTestSample();
            // Records compare by value, so a stationary stick does not trigger paints.
            if (Equals(_sample, next))
            {
                if (next is null)
                {
                    string waiting = _monitoring ? "No active vJoy sample." :
                        Volatile.Read(ref _testError) ?? "Read-only test: waiting for G13 input.";
                    if (_status.Text != waiting) _status.Text = waiting;
                }
                return;
            }
            _sample = next;
            string status;
            if (_sample is { } sample)
            {
                if (_monitoring)
                {
                    int index = ModeIndex(sample.Mode, sample.Minecraft);
                    if (_mode.SelectedIndex != index) _mode.SelectedIndex = index;
                    if (_forward.Text != sample.Forward) _forward.Text = sample.Forward;
                    if (_backward.Text != sample.Backward) _backward.Text = sample.Backward;
                    if (_left.Text != sample.LeftKey) _left.Text = sample.LeftKey;
                    if (_right.Text != sample.RightKey) _right.Text = sample.RightKey;
                    if (_sensitivity.Value != sample.Sensitivity) _sensitivity.Value = sample.Sensitivity;
                    if (_exponent.Value != (decimal)sample.Exponent) _exponent.Value = (decimal)sample.Exponent;
                }
                status = $"{sample.Profile} | {sample.Output} | Raw {sample.RawX}, {sample.RawY} | X/Y {sample.X:F2}, {sample.Y:F2}\r\n" +
                    (sample.Mode == ThumbstickOutputMode.DigitalWasd ? "Direction keys: " + (sample.DigitalKeys.Length == 0 ? "(none)" : sample.DigitalKeys) : "");
            }
            else status = _monitoring ? "No active vJoy sample." :
                Volatile.Read(ref _testError) ?? "Read-only test: waiting for G13 input.";
            if (_status.Text != status) _status.Text = status;
            _graph.Invalidate();
        };
        Shown += (_, _) =>
        {
            if (!_monitoring) StartReadOnlyTest();
            _timer.Start();
        };
        FormClosed += (_, _) =>
        {
            _timer.Stop();
            _timer.Dispose();
            _testCancel?.Cancel();
            _testReader?.Dispose();
        };
    }

    private void StartReadOnlyTest()
    {
        if (_testDevice is null)
        {
            _testError = "No G13 selected. Curve settings can still be edited.";
            return;
        }
        try
        {
            var reader = G13InputReader.Open(_testDevice);
            var cancel = new CancellationTokenSource();
            _testReader = reader;
            _testCancel = cancel;
            _ = Task.Run(async () =>
            {
                try
                {
                    await reader.ReadAsync(bytes =>
                    {
                        if (G13InputReport.TryParse(bytes, out var report) && report is not null)
                            Volatile.Write(ref _testReport, report);
                    }, cancel.Token);
                }
                catch (Exception ex)
                {
                    if (!cancel.IsCancellationRequested)
                    {
                        Volatile.Write(ref _testError, "G13 read-only test failed: " + ex.Message);
                        Volatile.Write(ref _testReport, null);
                    }
                }
            });
        }
        catch (Exception ex) { _testError = "Cannot open G13 for testing: " + ex.Message; }
    }

    private ThumbstickMonitorSample? ReadTestSample()
    {
        var report = Volatile.Read(ref _testReport);
        if (report is null) return null;
        var mapped = ThumbstickMapper.Map(report.X, report.Y, _deadzone, _invertY, Sensitivity, CurveExponent);
        string keys = "";
        if (OutputMode == ThumbstickOutputMode.DigitalWasd)
        {
            string config = string.Join("|", Forward, Backward, LeftKey, RightKey);
            try
            {
                if (_previewDigital == null || _previewConfig != config)
                {
                    _previewDigital = new DigitalThumbstick(_deadzone, _invertY, Forward, Backward, LeftKey, RightKey);
                    _previewConfig = config;
                }
                keys = KeyNames(_previewDigital.Sample(report.X, report.Y));
            }
            catch (ArgumentException) { _previewDigital = null; keys = "(invalid direction binding)"; }
        }
        else _previewDigital = null;
        bool analog = OutputMode == ThumbstickOutputMode.Analog;
        return new ThumbstickMonitorSample("Read-only preview", report.X, report.Y, analog ? mapped.X : 0, analog ? mapped.Y : 0,
            Sensitivity, CurveExponent, OutputMode, MinecraftAnalog, Forward, Backward, LeftKey, RightKey, keys,
            analog ? "Analog preview" : OutputMode == ThumbstickOutputMode.Disabled ? "Disabled" : "Digital preview (centre first)");
    }

    private void Draw(Graphics g)
    {
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        var bounds = _graph.ClientRectangle;
        float side = Math.Min(bounds.Width / 2f - 30, bounds.Height - 55);
        if (side < 30) return;
        float x = 20, y = 20;
        using var guide = new Pen(SystemColors.ControlDark);
        using var response = new Pen(Color.RoyalBlue, 2);
        using var output = new SolidBrush(Color.RoyalBlue);
        using var raw = new SolidBrush(Color.DarkOrange);
        using var text = new SolidBrush(SystemColors.WindowText);
        g.DrawRectangle(guide, x, y, side, side);
        g.DrawLine(guide, x, y + side, x + side, y);
        var points = Enumerable.Range(0, 101).Select(i => new PointF(x + side * i / 100,
            y + side * (1 - (float)ThumbstickMapper.Response(i / 100.0, Sensitivity, CurveExponent)))).ToArray();
        g.DrawLines(response, points);
        g.DrawString("Post-deadzone travel →", Font, text, x, y + side + 5);
        g.DrawString("Output", Font, text, x, 2);
        float cx = bounds.Width * .75f, cy = y + side / 2, radius = side / 2;
        g.DrawEllipse(guide, cx - radius, cy - radius, side, side);
        g.DrawLine(guide, cx - radius, cy, cx + radius, cy);
        g.DrawLine(guide, cx, cy - radius, cx, cy + radius);
        if (_sample is { } s)
        {
            float rx = (float)((s.RawX - 127.5) / 127.5), ry = (float)((s.RawY - 127.5) / 127.5);
            // Raw values may reach square corners; the mapped point is radial.
            g.FillEllipse(raw, cx + radius * rx - 4, cy + radius * ry - 4, 8, 8);
            g.FillEllipse(output, cx + radius * (float)s.X - 5, cy + radius * (float)s.Y - 5, 10, 10);
        }
        g.DrawString("Orange: raw   Blue: selected axis output", Font, text,
            Math.Max(0, cx - radius), y + side + 5);
    }
}
