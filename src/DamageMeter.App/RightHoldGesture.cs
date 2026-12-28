namespace DamageMeter.App;

internal readonly record struct PixelPoint(int X, int Y);
internal readonly record struct PixelRect(int Left, int Top, int Right, int Bottom)
{
    public bool Contains(PixelPoint point) => point.X >= Left && point.X < Right && point.Y >= Top && point.Y < Bottom;
}

/// <summary>Reserves only a right-button press that begins inside an enabled meter.</summary>
internal sealed class RightButtonReservation
{
    private bool _reserved;

    public bool Press(bool enabled, PixelRect bounds, PixelPoint point)
    {
        if (_reserved) return true;
        _reserved = enabled && bounds.Contains(point);
        return _reserved;
    }

    // A reserved press must also consume its release, even if the meter was hidden or unlocked.
    public bool Release()
    {
        bool result = _reserved;
        _reserved = false;
        return result;
    }
}

// Times a reserved press and produces drag offsets once the hold threshold has passed.
internal sealed class RightHoldGesture
{
    private static readonly TimeSpan HoldDuration = TimeSpan.FromMilliseconds(300);
    private const int HoldTolerancePixels = 8;
    private bool _wasDown;
    private bool _pending;
    private bool _dragging;
    private PixelPoint _pressPoint;
    private PixelPoint _dragPoint;
    private TimeSpan _pressTime;

    public bool Update(bool isDown, bool overMeter, PixelPoint cursor, TimeSpan now, out PixelPoint delta)
    {
        delta = default;
        if (!isDown)
        {
            _wasDown = _pending = _dragging = false;
            return false;
        }

        if (!_wasDown)
        {
            _wasDown = true;
            _pending = overMeter;
            _pressPoint = cursor;
            _pressTime = now;
        }

        if (_pending)
        {
            if (Math.Abs((long)cursor.X - _pressPoint.X) > HoldTolerancePixels ||
                Math.Abs((long)cursor.Y - _pressPoint.Y) > HoldTolerancePixels)
                _pending = false;
            else if (now - _pressTime >= HoldDuration)
            {
                _pending = false;
                _dragging = true;
                _dragPoint = cursor;
            }
        }

        if (!_dragging) return false;
        delta = new PixelPoint(cursor.X - _dragPoint.X, cursor.Y - _dragPoint.Y);
        return true;
    }

    // Require a release after enabling observation, so an already-held click cannot start a drag.
    public void Reset()
    {
        _wasDown = true;
        _pending = _dragging = false;
    }
}
