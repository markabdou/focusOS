using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;

internal sealed class DesktopVisibility : IDisposable
{
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] internal static extern IntPtr GetShellWindow();
    [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr hwnd, uint cmd);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int w, int h, uint flags);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string className, string? title);
    readonly Glass widget;
    readonly DispatcherTimer timer;
    readonly Func<IntPtr> foreground;
    bool enabled, disposed;
    IntPtr lastForeground;

    internal DesktopVisibility(Glass widget, Func<IntPtr>? testForeground = null)
    {
        this.widget = widget;
        foreground = testForeground ?? GetForegroundWindow;
        timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(200) };
        timer.Tick += (_, _) => Update();
        widget.Deactivated += LostFocus;
    }

    void LostFocus(object? sender, EventArgs e) => widget.Dispatcher.InvokeAsync(Update);

    internal void SetEnabled(bool value)
    {
        enabled = value;
        timer.IsEnabled = value;
        Update();
    }

    internal void Update()
    {
        if (disposed || widget.Dispatcher.HasShutdownStarted) return;
        if (!enabled)
        {
            if (widget.IsVisible) { widget.Hide(); widget.Collapse(); }
            return;
        }
        if (!widget.IsVisible) { widget.Show(); widget.Place(); }
        if (widget.WindowState == WindowState.Minimized) widget.WindowState = WindowState.Normal;
        var handle = new WindowInteropHelper(widget).Handle;
        var current = foreground();
        if (current != lastForeground)
        {
            if (lastForeground == handle && current != handle) widget.Collapse();
            lastForeground = current;
        }
        if (current == handle) return;
        // Anchor directly above the desktop, below ordinary windows on both monitors.
        var shell = GetShellWindow();
        if (shell == IntPtr.Zero) return;
        if (FindWindowEx(shell, IntPtr.Zero, "SHELLDLL_DefView", null) == IntPtr.Zero)
        {
            for (IntPtr w = IntPtr.Zero; (w = FindWindowEx(IntPtr.Zero, w, "WorkerW", null)) != IntPtr.Zero;)
                if (FindWindowEx(w, IntPtr.Zero, "SHELLDLL_DefView", null) != IntPtr.Zero) { shell = w; break; }
        }
        const uint previous = 3, keepSizePositionAndFocus = 0x0013;
        var above = GetWindow(shell, previous);
        if (above != handle)
            SetWindowPos(handle, above, 0, 0, 0, 0, keepSizePositionAndFocus);
    }

    public void Dispose()
    {
        disposed = true;
        timer.Stop();
        widget.Deactivated -= LostFocus;
    }
}
