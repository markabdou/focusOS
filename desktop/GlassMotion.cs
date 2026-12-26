using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Input;

public partial class Glass
{
    [StructLayout(LayoutKind.Sequential)]
    struct Accent { public int State, Flags, Tint, Animation; }
    [StructLayout(LayoutKind.Sequential)]
    struct Attribute { public int Name; public IntPtr Data; public nuint Size; }
    [DllImport("user32.dll")] static extern int SetWindowCompositionAttribute(IntPtr window, ref Attribute attribute);
    [DllImport("gdi32.dll")] static extern IntPtr CreateRoundRectRgn(int left, int top, int right, int bottom, int width, int height);
    [DllImport("user32.dll")] static extern int SetWindowRgn(IntPtr window, IntPtr region, bool redraw);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr region);

    IntPtr handle;
    bool expanded;
    static bool Motion => SystemParameters.ClientAreaAnimation && !SystemParameters.HighContrast;
    void EnableGlass()
    {
        handle = new WindowInteropHelper(this).Handle;
        if (SystemParameters.HighContrast) { Tint.Background = Brushes.Black; return; }
        // Ask the compositor for backdrop blur. Keep the translucent WPF lens if unavailable.
        var size = Marshal.SizeOf<Accent>();
        var data = new Attribute { Name = 19, Data = Marshal.AllocHGlobal(size), Size = (nuint)size };
        try
        {
            Marshal.StructureToPtr(new Accent { State = 3 }, data.Data, false);
            if (SetWindowCompositionAttribute(handle, ref data) == 0) Tint.Background = Brush("#80000000");
        }
        catch (EntryPointNotFoundException) { Tint.Background = Brush("#80000000"); }
        finally { Marshal.FreeHGlobal(data.Data); }
        Shape();
    }
    void Shape()
    {
        double w = Lens.ActualWidth, h = Lens.ActualHeight;
        if (w <= 0 || h <= 0) return;
        if (!expanded && w <= 48 && h <= 48) Panel.Visibility = Visibility.Collapsed;
        Mask.Rect = new Rect(0, 0, w, h);
        if (handle == IntPtr.Zero || SystemParameters.HighContrast) return;
        var dpi = VisualTreeHelper.GetDpi(this);
        int width = (int)Math.Round(w * dpi.DpiScaleX), height = (int)Math.Round(h * dpi.DpiScaleY);
        int d = Math.Min(height, (int)Math.Round(56 * dpi.DpiScaleX));
        int left = (int)Math.Round(Math.Max(0, ActualWidth - w) * dpi.DpiScaleX);
        var region = CreateRoundRectRgn(left, 0, left + width + 1, height + 1, d, d);
        if (region != IntPtr.Zero && SetWindowRgn(handle, region, true) == 0) DeleteObject(region);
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
        Pill.Focus();
        Panel.IsEnabled = false;
        To(Panel, OpacityProperty, 0, 110);
        To(Lens, WidthProperty, 48, 290);
        To(Lens, HeightProperty, 48, 290);
        if (!Motion) Panel.Visibility = Visibility.Collapsed;
    }
    void Toggle(object sender, RoutedEventArgs e)
    {
        if (expanded) { Collapse(); return; }
        expanded = true;
        Panel.IsEnabled = true;
        Panel.Visibility = Visibility.Visible;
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
