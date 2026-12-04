namespace G13Reborn.Mapping;

/// <summary>Fixed digital WASD thresholds with hysteresis and a neutral-on-start gate.</summary>
public sealed class DigitalThumbstick
{
    private readonly double _neutral;
    private readonly bool _invertY;
    private bool _ready, _left, _right, _forward, _back;
    private readonly int[] _upKeys, _downKeys, _leftKeys, _rightKeys;
    public DigitalThumbstick(double deadzone, bool invertY, string forward = "W", string backward = "S",
        string left = "A", string right = "D")
    {
        _neutral = Math.Max(.10, deadzone);
        _invertY = invertY;
        _upKeys = Parse(forward); _downKeys = Parse(backward);
        _leftKeys = Parse(left); _rightKeys = Parse(right);
    }
    public void Reset() => _ready = _left = _right = _forward = _back = false;

    public IEnumerable<int> Sample(byte rawX, byte rawY)
    {
        double x = (rawX - 127.5) / 127.5, y = (rawY - 127.5) / 127.5;
        if (_invertY) y = -y;
        if (Math.Sqrt(x*x + y*y) <= _neutral)
        {
            _ready = true;
            _left = _right = _forward = _back = false;
            return Array.Empty<int>();
        }
        if (!_ready) return Array.Empty<int>();
        _left = Held(-x, _left);
        _right = Held(x, _right);
        _forward = Held(-y, _forward);
        _back = Held(y, _back);
        var keys = new HashSet<int>();
        if (_left) keys.UnionWith(_leftKeys);
        if (_right) keys.UnionWith(_rightKeys);
        if (_forward) keys.UnionWith(_upKeys);
        if (_back) keys.UnionWith(_downKeys);
        return keys;
    }
    private static int[] Parse(string chord) => chord.Length == 0 ? Array.Empty<int>() : KeyboardChord.Parse(chord);
    private static bool Held(double value, bool wasHeld) => value >= (wasHeld ? .30 : .45);
}
