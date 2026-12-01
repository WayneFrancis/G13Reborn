namespace G13Reborn.Config;

/// <summary>Capture a single Windows keyboard event only while the dedicated
/// field has focus in this modal dialog. Never installs a global keyboard hook.</summary>
internal sealed class CompanionKeyCaptureDialog : Form, IMessageFilter
{
    private readonly TextBox _capture = new() { ReadOnly = true, Width = 530 };
    private readonly ComboBox _choices = new() { Width = 530, DropDownStyle = ComboBoxStyle.DropDown };
    private readonly Label _hint = new() { AutoSize = true, MaximumSize = new Size(530, 0) };
    private bool _armed;
    private bool _filterInstalled;
    internal string Replacement => MinecraftCompanionView.NormalizeInput(_choices.Text);

    internal CompanionKeyCaptureDialog(CompanionAction action)
    {
        Text = "Preview single keybinding change";
        Size = new Size(600, 360);
        MinimumSize = new Size(580, 340);
        StartPosition = FormStartPosition.CenterParent;
        MinimizeBox = MaximizeBox = false;
        var layout = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown,
            WrapContents = false, AutoScroll = true, Padding = new Padding(10) };
        var captureAgain = new Button { Text = "Capture another key", AutoSize = true };
        captureAgain.Click += (_, _) => Arm();
        _capture.MouseClick += (_, _) => Arm();
        _capture.Enter += (_, _) => { if (!_armed) Arm(); };
        _choices.Items.AddRange(MinecraftCompanionView.SupportedChoices.Cast<object>().ToArray());
        _choices.Text = action.Bound ? action.Input : "(unbound)";
        var confirm = new Button { Text = "Apply change...", AutoSize = true, DialogResult = DialogResult.OK };
        var cancel = new Button { Text = "Cancel", AutoSize = true, DialogResult = DialogResult.Cancel };
        var buttons = new FlowLayoutPanel { AutoSize = true };
        buttons.Controls.AddRange(new Control[] { confirm, cancel });
        layout.Controls.AddRange(new Control[] {
            new Label { Text = $"{action.Description} ({action.Id})", AutoSize = true, MaximumSize = new Size(530, 0) },
            new Label { Text = "Current: " + (action.Bound ? action.Input : "(unbound)"), AutoSize = true },
            new Label { Text = "Press a keyboard key or programmed keypad button in the capture field:", AutoSize = true },
            _capture, captureAgain, _hint,
            new Label { Text = "Or choose/type a key ID (B, F19, key.keyboard.b, or (unbound)):", AutoSize = true },
            _choices, buttons });
        Controls.Add(layout);
        CancelButton = cancel;
        // No default AcceptButton: a captured Enter must never apply a change.
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        Application.AddMessageFilter(this);
        _filterInstalled = true;
        Arm();
    }

    private void Arm()
    {
        _armed = true;
        _capture.Text = "Press a key...";
        _hint.Text = "Capture is focused. Only one unmodified supported key is accepted.";
        _capture.Focus();
    }

    public bool PreFilterMessage(ref Message m)
    {
        const int KeyDown = 0x100, KeyUp = 0x101, SysKeyDown = 0x104, SysKeyUp = 0x105;
        if (!_capture.Focused || !ContainsFocus || m.HWnd != _capture.Handle ||
            m.Msg is not (KeyDown or KeyUp or SysKeyDown or SysKeyUp)) return false;
        // Keep focus in the capture field until the user clicks another control.
        // Repeated keys or subsequent macro events must not click Apply.
        if (m.Msg is KeyUp or SysKeyUp || !_armed) return true;
        int vk = (int)m.WParam & 0xffff;
        if (Control.ModifierKeys != Keys.None)
        {
            _hint.Text = "Modifier chords are not supported by this editor. Release modifiers and try again.";
            return true;
        }
        // Extended Return is keypad Enter. Nonextended navigation VKs can
        // come from the numeric keypad with Num Lock off; do not guess.
        bool extended = (m.LParam.ToInt64() & (1L << 24)) != 0;
        bool keypadAlias = (vk == 0x0d && extended) ||
            (!extended && (vk is >= 0x21 and <= 0x28 or 0x2d or 0x2e));
        string? id = keypadAlias ? null : MinecraftCompanionView.FromVirtualKey(vk);
        if (id == null)
        {
            _hint.Text = "Unsupported key in this editor. Try an ordinary key or F1–F24.";
            return true;
        }
        _armed = false;
        _capture.Text = id;
        _choices.Text = id;
        _hint.Text = "Captured. Review the input, then click Apply change... to preview confirmation.";
        return true;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && _filterInstalled)
        {
            Application.RemoveMessageFilter(this);
            _filterInstalled = false;
        }
        base.Dispose(disposing);
    }
}
