using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;

internal sealed class DesktopVisibility : IDisposable
{
    delegate void ForegroundEvent(IntPtr hook, uint evt, IntPtr hwnd, int obj, int child, uint thread, uint time);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] internal static extern IntPtr GetShellWindow();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr hwnd, StringBuilder name, int count);
    [DllImport("user32.dll")] static extern IntPtr SetWinEventHook(uint first, uint last, IntPtr module, ForegroundEvent callback, uint process, uint thread, uint flags);
    [DllImport("user32.dll")] static extern bool UnhookWinEvent(IntPtr hook);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string className, string? title);

    readonly Glass widget;
    readonly ForegroundEvent callback;
    readonly IntPtr hook;
    readonly DispatcherTimer? fallback;
    readonly Func<IntPtr> foreground;
    bool enabled, disposed;

    internal DesktopVisibility(Glass widget, Func<IntPtr>? testForeground = null)
    {
        this.widget = widget;
        foreground = testForeground ?? GetForegroundWindow;
        callback = (_, _, _, _, _, _, _) => widget.Dispatcher.InvokeAsync(Update);
        const uint foregroundChanged = 3;
        hook = SetWinEventHook(foregroundChanged, foregroundChanged, IntPtr.Zero, callback, 0, 0, 0);
        if (hook == IntPtr.Zero)
            fallback = new DispatcherTimer(TimeSpan.FromMilliseconds(250), DispatcherPriority.Background,
                (_, _) => Update(), widget.Dispatcher);
    }

    internal void SetEnabled(bool value)
    {
        enabled = value;
        Update();
    }

    static bool IsDesktop(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return false;
        if (hwnd == GetShellWindow()) return true;
        var name = new StringBuilder(64);
        GetClassName(hwnd, name, name.Capacity);
        return name.ToString() == "WorkerW" && FindWindowEx(hwnd, IntPtr.Zero, "SHELLDLL_DefView", null) != IntPtr.Zero;
    }

    internal void Update()
    {
        if (disposed || widget.Dispatcher.HasShutdownStarted) return;
        var current = foreground();
        if (enabled && (IsDesktop(current) || (current != IntPtr.Zero && widget.IsVisible && current == new WindowInteropHelper(widget).Handle)))
        {
            if (widget.WindowState == WindowState.Minimized) widget.WindowState = WindowState.Normal;
            if (!widget.IsVisible) { widget.Show(); widget.Place(); }
        }
        else if (widget.IsVisible)
        {
            widget.Hide();
            widget.Collapse();
        }
    }

    public void Dispose()
    {
        disposed = true;
        fallback?.Stop();
        if (hook != IntPtr.Zero) UnhookWinEvent(hook);
        GC.KeepAlive(callback);
    }
}
