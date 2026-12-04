namespace G13Reborn.Mapping;

/// <summary>Fixed digital WASD thresholds with hysteresis and a neutral-on-start gate.</summary>
public sealed class DigitalThumbstick
{
    private readonly double _neutral;
    private readonly bool _invertY;
    private bool _ready, _left, _right, _forward, _back;
    public DigitalThumbstick(double deadzone, bool invertY)
    {
        _neutral = Math.Max(.10, deadzone);
        _invertY = invertY;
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
        var keys = new List<int>(2);
        if (_left) keys.Add('A');
        if (_right) keys.Add('D');
        if (_forward) keys.Add('W');
        if (_back) keys.Add('S');
        return keys;
    }
    private static bool Held(double value, bool wasHeld) => value >= (wasHeld ? .30 : .45);
}
