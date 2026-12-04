using G13Reborn.VirtualController;

namespace G13Reborn.Config;

internal sealed record ThumbstickMonitorSample(string Profile, byte RawX, byte RawY,
    double X, double Y, int Sensitivity, double Exponent);

/// <summary>Edits staged profile settings or monitors the existing feeder, never opens another HID device.</summary>
internal sealed class ThumbstickSettingsDialog : Form
{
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

    internal int Sensitivity => (int)_sensitivity.Value;
    internal double CurveExponent => (double)_exponent.Value;

    internal ThumbstickSettingsDialog(int sensitivity, double exponent, bool monitoring, Func<ThumbstickMonitorSample?> read)
    {
        _monitoring = monitoring;
        _read = read;
        Text = monitoring ? "Thumbstick — live monitor" : "Thumbstick — profile settings";
        Size = new Size(700, 480);
        MinimumSize = new Size(570, 380);
        StartPosition = FormStartPosition.CenterParent;
        _sensitivity.Value = sensitivity;
        _exponent.Value = (decimal)exponent;
        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, Padding = new Padding(10) };
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        Controls.Add(root);
        var controls = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, WrapContents = true };
        controls.Controls.AddRange(new Control[] { new Label { Text = "Sensitivity %", AutoSize = true }, _sensitivity,
            new Label { Text = "Curve exponent", AutoSize = true }, _exponent });
        foreach (var preset in new[] { ("Responsive", .5m), ("Linear", 1m), ("Progressive", 2m) })
        {
            var button = new Button { Text = preset.Item1, AutoSize = true, Enabled = !monitoring };
            button.Click += (_, _) => _exponent.Value = preset.Item2;
            controls.Controls.Add(button);
        }
        _sensitivity.Enabled = _exponent.Enabled = !monitoring;
        root.Controls.Add(controls, 0, 0);
        _status.Text = monitoring ? "Waiting for forwarded vJoy sample..." :
            "Curve is applied after deadzone. Below 100% limits maximum output; above 100% saturates early.";
        root.Controls.Add(_status, 0, 1);
        root.Controls.Add(_graph, 0, 2);
        var bottom = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, FlowDirection = FlowDirection.RightToLeft };
        var close = new Button { Text = monitoring ? "Close" : "Cancel", AutoSize = true, DialogResult = DialogResult.Cancel };
        bottom.Controls.Add(close);
        CancelButton = close;
        if (!monitoring)
        {
            var apply = new Button { Text = "Apply to profile", AutoSize = true, DialogResult = DialogResult.OK };
            bottom.Controls.Add(apply);
            AcceptButton = apply;
        }
        root.Controls.Add(bottom, 0, 3);
        _sensitivity.ValueChanged += (_, _) => _graph.Invalidate();
        _exponent.ValueChanged += (_, _) => _graph.Invalidate();
        _graph.Paint += (_, e) => Draw(e.Graphics);
        _timer.Tick += (_, _) =>
        {
            var next = _read();
            // Records compare by value, so a stationary stick does not trigger paints.
            if (Equals(_sample, next))
            {
                if (next is null && _status.Text != "No active vJoy sample.")
                    _status.Text = "No active vJoy sample.";
                return;
            }
            _sample = next;
            string status;
            if (_sample is { } sample)
            {
                if (_sensitivity.Value != sample.Sensitivity) _sensitivity.Value = sample.Sensitivity;
                if (_exponent.Value != (decimal)sample.Exponent) _exponent.Value = (decimal)sample.Exponent;
                status = $"{sample.Profile} | Raw {sample.RawX}, {sample.RawY} | Mapped {sample.X:F2}, {sample.Y:F2}";
            }
            else status = "No active vJoy sample.";
            if (_status.Text != status) _status.Text = status;
            _graph.Invalidate();
        };
        if (monitoring) Shown += (_, _) => _timer.Start();
        FormClosed += (_, _) => { _timer.Stop(); _timer.Dispose(); };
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
        g.DrawString(_monitoring ? "Orange: raw   Blue: mapped" : "Start forwarding for live monitoring", Font, text,
            Math.Max(0, cx - radius), y + side + 5);
    }
}
