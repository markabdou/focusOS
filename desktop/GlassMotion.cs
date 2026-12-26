using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Input;

public partial class Glass
{
    bool expanded;
    static bool Motion => SystemParameters.ClientAreaAnimation && !SystemParameters.HighContrast;
    Size lastSize;
    double lastScale;

    // Blend the entire surface once, including interaction states. A native region
    // discards fractional pixel coverage, and window-wide blur paints the corners.
    void Shape()
    {
        double w = Lens.ActualWidth, h = Lens.ActualHeight;
        if (w <= 0 || h <= 0) return;
        if (!expanded && w <= 48 && h <= 48) Panel.Visibility = Visibility.Collapsed;
        var scale = VisualTreeHelper.GetDpi(Lens).DpiScaleX;
        if (lastSize == new Size(w, h) && scale == lastScale) return;
        lastSize = new Size(w, h);
        lastScale = scale;
        double radius = Math.Min(32, Math.Min(w, h) / 2);
        var layers = new DrawingGroup();
        using (var dc = layers.Open())
        {
            // Four inset contours soften the transition over 1.5 physical pixels.
            // Alpha compositing gives cumulative coverage of 16%, 50%, 84%, 100%.
            byte[] alpha = [41, 103, 173, 255];
            for (int i = 0; i < alpha.Length; i++)
            {
                double inset = i * .5 / scale;
                var bounds = new Rect(inset, inset, w - 2 * inset, h - 2 * inset);
                var ink = new SolidColorBrush(Color.FromArgb(alpha[i], 255, 255, 255));
                dc.DrawRoundedRectangle(ink, null, bounds, radius - inset, radius - inset);
            }
        }
        var mask = new DrawingBrush(layers) {
            ViewboxUnits = BrushMappingMode.Absolute, Viewbox = new Rect(0, 0, w, h),
            ViewportUnits = BrushMappingMode.Absolute, Viewport = new Rect(0, 0, w, h)
        };
        mask.Freeze();
        Lens.OpacityMask = mask;
    }
    static void To(DependencyObject target, DependencyProperty prop, double end, int ms, double? from = null)
    {
        var anim = (IAnimatable)target;
        double start = from ?? (double)target.GetValue(prop);
        anim.BeginAnimation(prop, null);
        target.SetValue(prop, end);
        if (!Motion || Math.Abs(end - start) < .001) return;
        anim.BeginAnimation(prop, new DoubleAnimation(start, end, TimeSpan.FromMilliseconds(ms))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
            FillBehavior = FillBehavior.Stop
        });
    }
    void FitLens()
    {
        if (!expanded) return;
        Panel.Measure(new Size(328, double.PositiveInfinity));
        To(Lens, HeightProperty, Panel.DesiredSize.Height, 300);
    }
    void ScaleLogo(double factor)
    {
        To(Pulse, ScaleTransform.ScaleXProperty, factor, 170);
        To(Pulse, ScaleTransform.ScaleYProperty, factor, 170);
    }
    internal void Collapse()
    {
        expanded = false;
        To(Optics, OpacityProperty, 1, 240);
        To(Shade, OpacityProperty, 0, 240);
        Pill.Focus();
        Panel.IsEnabled = false;
        To(Panel, OpacityProperty, 0, 110);
        To(LogoOffset, TranslateTransform.XProperty, 0, 240);
        To(LogoOffset, TranslateTransform.YProperty, 0, 240);
        To(Lens, WidthProperty, 48, 290);
        To(Lens, HeightProperty, 48, 290);
        if (!Motion) Panel.Visibility = Visibility.Collapsed;
    }
    void Toggle(object sender, RoutedEventArgs e)
    {
        if (expanded) { Collapse(); return; }
        expanded = true;
        To(Optics, OpacityProperty, .42, 235);
        To(Shade, OpacityProperty, 1, 235);
        Panel.IsEnabled = true;
        Panel.Visibility = Visibility.Visible;
        To(LogoOffset, TranslateTransform.XProperty, -10, 240);
        To(LogoOffset, TranslateTransform.YProperty, 9, 240);
        To(Lens, WidthProperty, 328, 300);
        To(Panel, OpacityProperty, 1, 360, 0);
        Refresh(); Activate();
    }
    void Glide(object sender, MouseEventArgs e) => LightAt(e.GetPosition(Lens));
    internal void LightAt(Point p)
    {
        if (!Motion) return;

        var spot = new Point(p.X / Lens.ActualWidth, p.Y / Lens.ActualHeight);
        MoveLight(spot, 145);
    }
    void Rest(object sender, MouseEventArgs e)
    {
        if (!Motion) return;
        MoveLight(new Point(.18, 0), 480);
    }
    void MoveLight(Point end, int ms)
    {
        var start = Shine.Center;
        Shine.Center = Shine.GradientOrigin = end;
        var drift = new PointAnimation(start, end, TimeSpan.FromMilliseconds(ms)) { FillBehavior = FillBehavior.Stop, EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
        Shine.BeginAnimation(RadialGradientBrush.CenterProperty, drift);
        Shine.BeginAnimation(RadialGradientBrush.GradientOriginProperty, drift);
    }
}
