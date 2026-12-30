using System.Diagnostics;
using System.Windows;
using System.Windows.Media;

namespace VrcCable;

/// <summary>
/// The moving part of the main button. A cable plugs in and lights the button up, and
/// pulls out to turn it off.
/// </summary>
public class PowerEffect : FrameworkElement
{
    private const double Corner = 24;
    private const double PlugInSeconds = 0.33;
    private const double PullOutSeconds = 0.28;
    private const double SpreadSeconds = 0.38;
    private const double KnockSeconds = 0.28;
    /// <summary>Space between the end of the cable and the middle of the power icon.</summary>
    private const double PlugLength = 56;
    private const double IconMiddle = 56;
    private const double IconAndTextRadius = 60;

    public static readonly DependencyProperty IsOnProperty = DependencyProperty.Register(
        nameof(IsOn), typeof(bool), typeof(PowerEffect),
        new PropertyMetadata(false, (d, _) => ((PowerEffect)d).Start()));

    private static readonly DependencyPropertyKey IsLitKey = DependencyProperty.RegisterReadOnly(
        nameof(IsLit), typeof(bool), typeof(PowerEffect), new PropertyMetadata(false));
    public static readonly DependencyProperty IsLitProperty = IsLitKey.DependencyProperty;

    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private double _lastFrame;
    private bool _transitioning, _pluggedIn;
    private double _cable, _spread, _knock = 1;

    public PowerEffect()
    {
        IsHitTestVisible = false;
        Unloaded += (_, _) => Stop();
    }

    public bool IsOn
    {
        get => (bool)GetValue(IsOnProperty);
        set => SetValue(IsOnProperty, value);
    }

    /// <summary>True while the green is behind the icon and text, so they can change color to match.</summary>
    public bool IsLit => (bool)GetValue(IsLitProperty);

    /// <summary>Nudges the power icon when the cable hits it.</summary>
    public TranslateTransform Knock { get; } = new();

    private void Start()
    {
        if (!IsOn) _pluggedIn = false;
        _lastFrame = _clock.Elapsed.TotalSeconds;
        if (_transitioning) return;
        _transitioning = true;
        CompositionTarget.Rendering += NextFrame;
    }

    private void Stop()
    {
        if (!_transitioning) return;
        _transitioning = false;
        CompositionTarget.Rendering -= NextFrame;
    }

    private void NextFrame(object? sender, EventArgs e)
    {
        double now = _clock.Elapsed.TotalSeconds;
        double seconds = now - _lastFrame;
        _lastFrame = now;
        Move(Math.Min(seconds, 0.1));

        bool settled = IsOn ? _pluggedIn && _spread == 1 && _knock == 1 : _cable == 0 && _spread == 0;
        if (settled) Stop();
        InvalidateVisual();
    }

    private void Move(double seconds)
    {
        _cable = Toward(_cable, IsOn, seconds / (IsOn ? PlugInSeconds : PullOutSeconds));
        if (IsOn && _cable == 1 && !_pluggedIn)
        {
            _pluggedIn = true;
            _knock = 0;
        }
        _spread = Toward(_spread, _pluggedIn, seconds / SpreadSeconds);
        SetValue(IsLitKey, SpreadRadius > IconAndTextRadius);
        _knock = Toward(_knock, true, seconds / KnockSeconds);
        Knock.X = _pluggedIn ? KnockDistance(_knock) : 0;
    }

    private static double Toward(double value, bool up, double step) => Math.Clamp(value + (up ? step : -step), 0, 1);

    private static double Smooth(double t) => t * t * (3 - 2 * t);

    /// <summary>Jumps right, bounces a little to the left, then settles.</summary>
    private static double KnockDistance(double t) =>
        t < 0.25 ? 7 * Smooth(t / 0.25) :
        t < 0.6 ? 7 - 9 * Smooth((t - 0.25) / 0.35) :
        -2 + 2 * Smooth((t - 0.6) / 0.4);

    private Point Middle => new(ActualWidth / 2, IconMiddle);

    private double SpreadRadius
    {
        get
        {
            double reach = Math.Sqrt(Middle.X * Middle.X + (ActualHeight - Middle.Y) * (ActualHeight - Middle.Y));
            return (1 - (1 - _spread) * (1 - _spread)) * reach;
        }
    }

    // Drawing

    protected override void OnRender(DrawingContext dc)
    {
        double width = ActualWidth, height = ActualHeight;
        if (width == 0 || (_cable == 0 && _spread == 0)) return;
        // Slightly inside the border, so no green shows around the corners.
        dc.PushClip(new RectangleGeometry(new Rect(1, 1, width - 2, height - 2), Corner - 1, Corner - 1));

        // The cable is green on the dark button and dark on the green one.
        var middle = Middle;
        if (_spread < 1) DrawCable(dc, "Accent", middle, height);
        if (_spread > 0)
        {
            double radius = SpreadRadius;
            if (_spread < 1) dc.PushClip(new EllipseGeometry(middle, radius, radius));
            dc.DrawRectangle(Brush("Accent"), null, new Rect(0, 0, width, height));
            DrawCable(dc, "Ink", middle, height);
            if (_spread < 1) dc.Pop();
        }
        dc.Pop();
    }

    /// <summary>Draws the start of the cable's curve, with the plug on its end.</summary>
    private void DrawCable(DrawingContext dc, string colorName, Point middle, double height)
    {
        if (_cable == 0) return;
        double part = Smooth(_cable);
        Point a = new(-50, height - 30), b = new(62, height - 30), c = new(30, middle.Y), d = new(middle.X - PlugLength, middle.Y);
        // Cut the curve at this part of its length.
        Point ab = Mix(a, b), bc = Mix(b, c), cd = Mix(c, d), abc = Mix(ab, bc), bcd = Mix(bc, cd), end = Mix(abc, bcd);
        Point Mix(Point from, Point to) => from + (to - from) * part;

        var color = Brush(colorName);
        var curve = new PathGeometry([new PathFigure(a, [new BezierSegment(ab, abc, end, true)], false)]);
        dc.DrawGeometry(null, new Pen(color, 7) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, curve);

        var direction = part < 1 ? bcd - abc : d - c;
        dc.PushTransform(new TranslateTransform(end.X, end.Y));
        dc.PushTransform(new RotateTransform(Math.Atan2(direction.Y, direction.X) * 180 / Math.PI));
        dc.DrawRoundedRectangle(color, null, new Rect(0, -8, 17, 16), 4, 4);
        dc.DrawRoundedRectangle(color, null, new Rect(19, -4, 5, 8), 1, 1);
        dc.DrawRoundedRectangle(color, null, new Rect(26, -4, 7, 8), 3, 3);
        dc.Pop();
        dc.Pop();
    }

    private Brush Brush(string name) => (Brush)FindResource(name);
}
