using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace VrcCable;

/// <summary>A volume slider with a mute button and a live sound level.</summary>
public partial class VolumeBar : UserControl
{
    public static readonly DependencyProperty LabelProperty =
        DependencyProperty.Register(nameof(Label), typeof(string), typeof(VolumeBar));

    public static readonly DependencyProperty IconProperty =
        DependencyProperty.Register(nameof(Icon), typeof(Geometry), typeof(VolumeBar));

    private double _level;

    public VolumeBar()
    {
        InitializeComponent();
        Refresh();
    }

    /// <summary>Raised when the volume or mute changes.</summary>
    public event EventHandler? Changed;

    public string Label
    {
        get => (string)GetValue(LabelProperty);
        set => SetValue(LabelProperty, value);
    }

    public Geometry Icon
    {
        get => (Geometry)GetValue(IconProperty);
        set => SetValue(IconProperty, value);
    }

    /// <summary>Volume from 0 to 100. Muting does not change it.</summary>
    public double Value
    {
        get => Slider.Value;
        set => Slider.Value = value;
    }

    public bool IsMuted { get; private set; }

    /// <summary>Sound level from 0 to 1.</summary>
    public double Level
    {
        set
        {
            _level = Math.Clamp(value, 0, 1);
            LevelLine.Width = Area.ActualWidth * _level;
        }
    }

    private void SetMuted(bool muted)
    {
        if (muted == IsMuted) return;
        IsMuted = muted;
        Refresh();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void Refresh()
    {
        Foreground = (Brush)FindResource(IsMuted ? "Muted" : "Text");
        MuteButton.Foreground = Foreground;
        Fill.Background = (Brush)FindResource(IsMuted ? "MutedFill" : "AccentFill");
        Frame.BorderBrush = (Brush)FindResource(IsMuted ? "MutedFillLine" : "AccentFillLine");
        Fill.Width = Area.ActualWidth * Slider.Value / 100;
        Slash.Visibility = IsMuted ? Visibility.Visible : Visibility.Collapsed;
        Number.Text = IsMuted ? "Muted" : Slider.Value.ToString("0");
        Number.FontSize = IsMuted ? 14 : 18;
        string action = IsMuted ? "Unmute" : "Mute";
        MuteButton.ToolTip = action;
        AutomationProperties.SetName(MuteButton, $"{action} {Label}");
    }

    private void Slider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!IsInitialized) return;
        IsMuted = false;
        Refresh();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void Slider_MouseDown(object sender, MouseButtonEventArgs e)
    {
        Slider.Focus();
        Slider.CaptureMouse();
        MoveTo(e);
    }

    private void Slider_MouseMove(object sender, MouseEventArgs e)
    {
        if (Slider.IsMouseCaptured) MoveTo(e);
    }

    private void Slider_MouseUp(object sender, MouseButtonEventArgs e) => Slider.ReleaseMouseCapture();

    private void MoveTo(MouseEventArgs e)
    {
        Slider.Value = Math.Round(e.GetPosition(Area).X / Area.ActualWidth * 100);
        SetMuted(false);
    }

    private void Mute_Click(object sender, RoutedEventArgs e) => SetMuted(!IsMuted);

    private void Area_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        Area.Clip = new RectangleGeometry(new Rect(e.NewSize), 14, 14);
        Refresh();
        LevelLine.Width = Area.ActualWidth * _level;
    }
}
