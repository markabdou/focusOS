using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace FocusOS;

internal static class AppWindows
{
    delegate bool Visitor(IntPtr hwnd, IntPtr data);
    [DllImport("user32.dll")] static extern bool EnumWindows(Visitor visit, IntPtr data);
    [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr hwnd, Visitor visit, IntPtr data);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd, out int pid);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr hwnd, uint cmd);
    [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr hwnd, int command);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr hwnd);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    static extern int GetApplicationUserModelId(IntPtr process, ref uint length, StringBuilder id);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern IntPtr SendMessageTimeout(IntPtr hwnd, uint message, IntPtr w, IntPtr l, uint flags, uint timeout, out IntPtr result);
    [DllImport("user32.dll")] static extern bool IsWindowEnabled(IntPtr hwnd);
    [DllImport("user32.dll")] static extern IntPtr GetLastActivePopup(IntPtr hwnd);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern int GetWindowTextLength(IntPtr hwnd);

    // Discord shortcuts can point to the bootstrapper or a versioned client.
    // Match only the same edition and installation root, across client updates.
    static string? DiscordRoot(string? exe)
    {
        if (exe == null) return null;
        var stem = Path.GetFileNameWithoutExtension(exe);
        if (stem.ToLowerInvariant() is not ("discord" or "discordptb" or "discordcanary")) return null;
        var folder = Path.GetDirectoryName(exe);
        if (folder == null) return null;
        var leaf = Path.GetFileName(folder);
        if (System.Text.RegularExpressions.Regex.IsMatch(leaf, @"^(app|phoenix)-[0-9]+([.][0-9]+)*$", System.Text.RegularExpressions.RegexOptions.IgnoreCase))
            folder = Path.GetDirectoryName(folder);
        return string.Equals(Path.GetFileName(folder), stem, StringComparison.OrdinalIgnoreCase) ? folder : null;
    }

    // Walk in Z order, including minimized windows. A helper process may have
    // no window, and Process.MainWindowHandle can select a different document.
    internal static string? Restore(string? path = null, string? appId = null, string? updaterChild = null)
    {
        var discord = DiscordRoot(path);
        var identities = new Dictionary<int, (bool match, bool frame)>();
        (bool match, bool frame) Identity(IntPtr h)
        {
            GetWindowThreadProcessId(h, out int pid);
            if (identities.TryGetValue(pid, out var cached)) return cached;
            try
            {
                using var p = Process.GetProcessById(pid);
                if (appId != null)
                {
                    var id = new StringBuilder(256);
                    uint size = (uint)id.Capacity;
                    bool match = GetApplicationUserModelId(p.Handle, ref size, id) == 0 &&
                        appId.Equals(id.ToString(), StringComparison.OrdinalIgnoreCase);
                    return identities[pid] = (match, p.ProcessName == "ApplicationFrameHost");
                }
                if (path != null && (p.ProcessName.Equals(Path.GetFileNameWithoutExtension(path), StringComparison.OrdinalIgnoreCase)
                    || (updaterChild != null && p.ProcessName.Equals(Path.GetFileNameWithoutExtension(updaterChild), StringComparison.OrdinalIgnoreCase))))
                {
                    var exe = p.MainModule?.FileName;
                    bool match = path.Equals(exe, StringComparison.OrdinalIgnoreCase);
                    if (!match && discord != null)
                        match = discord.Equals(DiscordRoot(exe), StringComparison.OrdinalIgnoreCase);
                    if (!match && updaterChild != null && exe != null)
                        match = Path.GetFileName(exe).Equals(updaterChild, StringComparison.OrdinalIgnoreCase)
                            && exe.StartsWith(Path.GetDirectoryName(path)! + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
                    return identities[pid] = (match, false);
                }
            }
            catch (Exception) { /* Inaccessible or exited process. */ }
            return identities[pid] = (false, false);
        }


        IntPtr minimized = IntPtr.Zero, visible = IntPtr.Zero;
        EnumWindows((h, _) =>
        {
            if (!IsWindowVisible(h) || GetWindow(h, 4) != IntPtr.Zero) return true;
            var (match, frame) = Identity(h);
            if (!match && frame)
                EnumChildWindows(h, (child, unused) => !(match = Identity(child).match), IntPtr.Zero);
            if (!match) return true;
            // A hidden Electron window must be reopened by Discord itself.
            if (discord != null && GetWindowTextLength(h) == 0) return true;
            if (IsIconic(h)) { minimized = h; return false; }
            if (visible == IntPtr.Zero) visible = h;
            return true;
        }, IntPtr.Zero);
        var window = minimized != IntPtr.Zero ? minimized : visible;
        if (window == IntPtr.Zero) return null;
        if (!IsWindowVisible(window)) return null;
        if (discord != null && !IsWindowEnabled(window))
        {
            var popup = GetLastActivePopup(window);
            if (!IsWindowVisible(popup) || !IsWindowEnabled(popup) || !Identity(popup).match) return null;
            window = popup;
        }
        if (IsIconic(window))
        {
            ShowWindowAsync(window, 9); // SW_RESTORE
            for (int i = 0; i < 25 && (IsIconic(window) || !IsWindowVisible(window)); i++) Thread.Sleep(20);
        }
        if (discord != null && (!IsWindowVisible(window) || IsIconic(window))) return null;
        if (discord != null && !Responds(window)) return "Discord not responding";
        SetForegroundWindow(window);
        if (discord != null && (!IsWindowEnabled(window) || !Responds(window))) return "Discord not responding";
        if (IsIconic(window)) return "Restore requested";
        if (GetForegroundWindow() == window) return "Brought forward";
        return minimized != IntPtr.Zero ? "Window restored" : "Window requested";
    }

    // WM_NULL checks the UI thread without typing, clicking or blocking indefinitely.
    static bool Responds(IntPtr window) =>
        SendMessageTimeout(window, 0, IntPtr.Zero, IntPtr.Zero, 0x22, 600, out _) != IntPtr.Zero;

    internal static bool IsDiscord(string path) => DiscordRoot(path) != null;
}
