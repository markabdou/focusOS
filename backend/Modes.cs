using System.Diagnostics;
using System.Runtime.InteropServices;

namespace FocusOS;

public record Step(string Kind, string Target);
public record Mode(Guid Id, string Name, string Accent, Step[] Actions);
public record Outcome(string Target, string Status);
public record Draft(string Name, string Accent, Step[] Actions)
{
    public Draft Validate()
    {
        if (string.IsNullOrWhiteSpace(Name) || Name.Length > 48 || Name.Any(char.IsControl))
            throw new ArgumentException("Use a name between 1 and 48 characters.");
        if (Accent is not ("lime" or "blue" or "peach" or "lilac"))
            throw new ArgumentException("Choose a mode color.");
        if (Actions == null || Actions.Length is < 1 or > 15)
            throw new ArgumentException("Choose between 1 and 15 actions.");

        var clean = new List<Step>();
        foreach (var action in Actions)
        {
            var value = action?.Target?.Trim();
            if (string.IsNullOrEmpty(value) || value.Length > 1500 || value.Any(char.IsControl))
                throw new ArgumentException("Each action needs a valid target.");
            if (action!.Kind == "web")
            {
                if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) ||
                    uri.Scheme != "https" || uri.UserInfo != "" || uri.Host == "")
                    throw new ArgumentException("Enter an HTTPS website without credentials.");
                value = uri.AbsoluteUri;
            }
            else if (action.Kind == "app")
            {
                if (!LocalApp(value)) throw new ArgumentException("Choose an existing local .exe file without arguments.");
                value = Path.GetFullPath(value);
            }
            else if (action.Kind == "package")
            {
                if (PackagedApps.Resolve(value) == null) throw new ArgumentException("Select an installed Windows app.");
            }
            else if (action.Kind != "shortcut" || !Installed.IsMenuLink(value)) throw new ArgumentException("Invalid app shortcut.");
            if (clean.Any(a => string.Equals(a.Target, value, action.Kind == "app" ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal)))
                throw new ArgumentException("Remove the duplicate action.");
            clean.Add(new(action.Kind, value));
        }
        return new(Name.Trim(), Accent, clean.ToArray());
    }

    public static bool LocalApp(string target) =>
        Path.IsPathFullyQualified(target) && char.IsAsciiLetter(target[0]) && target[1] == ':' &&
        !target[2..].Contains(':') && target.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
        && File.Exists(target);
}

public interface ILauncher { Outcome Run(Step action); }
public class PreviewLauncher : ILauncher
{
    public Outcome Run(Step action) => new(action.Target, "Preview only");
}

public class WindowsLauncher : ILauncher
{
    static string OpenApp(string path)
    {
        if (!Draft.LocalApp(path)) return "File missing";
        var start = new ProcessStartInfo(path)
        {
            UseShellExecute = false,
            WorkingDirectory = Path.GetDirectoryName(path)!
        };
        // Steam's UI can belong to steamwebhelper or be completely hidden.
        // Ask the selected client to activate its main window in either state.
        var name = Path.GetFileName(path);
        if (name.Equals("steam.exe", StringComparison.OrdinalIgnoreCase))
            start.ArgumentList.Add("steam://open/main");
        else if (AppWindows.IsDiscord(path))
        {
            // Let Discord handle its own single-instance and tray lifecycle.
            // Its registered Windows launcher accepts the URL via --url --.
            var rootLauncher = Path.GetFileName(Path.GetDirectoryName(path))!;
            if (rootLauncher.Equals("Discord", StringComparison.OrdinalIgnoreCase))
            {
                start.ArgumentList.Add("--url");
                start.ArgumentList.Add("--");
                start.ArgumentList.Add("discord://-/");
            }
            using var request = Process.Start(start);
            for (int attempt = 0; attempt < 10; attempt++)
            {
                Thread.Sleep(150);
                if (AppWindows.Restore(path) is string status) return status;
            }
            return "Discord open requested";
        }
        else
        {
            if (AppWindows.Restore(path) is string result) return result;
            var processes = Process.GetProcessesByName(Path.GetFileNameWithoutExtension(path));
            bool running = false;
            using var current = Process.GetCurrentProcess();
            try
            {
                foreach (var p in processes)
                {
                    try
                    {
                        if (p.SessionId != current.SessionId ||
                            !String.Equals(p.MainModule?.FileName, path, StringComparison.OrdinalIgnoreCase)) continue;
                        running = true;
                        break;
                    }
                    catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException)
                    { /* Process exited or cannot be inspected. */ }
                }
            }
            finally { foreach (var p in processes) p.Dispose(); }

            // Only re-activate known single-instance clients with no visible window.
            if (running && name.ToLowerInvariant() is not ("discord.exe" or "spotify.exe" or "slack.exe" or "telegram.exe" or "signal.exe"))
                return "Already running";
        }
        using var opened = Process.Start(start);
        return start.ArgumentList.Count > 0 ? "Steam window requested" : "Launch requested";
    }

    static string? ActivateShortcut(string link)
    {
        object? shell = null, shortcut = null;
        try
        {
            shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")!);
            shortcut = ((dynamic)shell!).CreateShortcut(link);
            string target = ((dynamic)shortcut).TargetPath;
            string args = ((dynamic)shortcut).Arguments.Trim();
            if (Draft.LocalApp(target) && Path.GetFileName(target).Equals("steam.exe", StringComparison.OrdinalIgnoreCase)
                && (args.Length == 0 || args.Equals("-silent", StringComparison.OrdinalIgnoreCase))) return OpenApp(target);
            if (!Draft.LocalApp(target)) return null;
            if (AppWindows.IsDiscord(target)) return OpenApp(target);
            string? child = null;
            if (Path.GetFileName(target).Equals("Update.exe", StringComparison.OrdinalIgnoreCase))
            {
                var parts = args.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length < 2 || !parts[0].Equals("--processStart", StringComparison.OrdinalIgnoreCase)) return null;
                child = parts[1].Trim('"');
                if (Path.GetFileName(child) != child || !child.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) return null;
            }
            return AppWindows.Restore(target, updaterChild: child);
        }
        catch (COMException) { /* Fall back to the original Start menu link. */ }
        finally
        {
            if (shortcut != null) Marshal.ReleaseComObject(shortcut);
            if (shell != null) Marshal.ReleaseComObject(shell);
        }
        return null;
    }

    public Outcome Run(Step action)
    {
        try
        {
            if (action.Kind == "app") return new(action.Target, OpenApp(action.Target));
            else if (action.Kind == "package")
            {
                var path = PackagedApps.Resolve(action.Target);
                if (path == null) return new(action.Target, "App missing");
                if (AppWindows.Restore(appId: action.Target.Split('|')[1]) is string status)
                    return new(action.Target, status);
                using var package = Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
            }
            else if (action.Kind == "shortcut" && Installed.IsMenuLink(action.Target))
            {
                if (ActivateShortcut(action.Target) is string status) return new(action.Target, status);
                using var shortcut = Process.Start(new ProcessStartInfo(action.Target) { UseShellExecute = true });
            }
            else if (action.Kind == "web" && Uri.TryCreate(action.Target, UriKind.Absolute, out var url)
                     && url.Scheme == "https" && url.UserInfo == "")
            {
                using var browser = Process.Start(new ProcessStartInfo(url.AbsoluteUri) { UseShellExecute = true });
            }
            else return new(action.Target, "Invalid target");
            return new(action.Target, "Launch requested");
        }
        catch (Exception) { return new(action.Target, "Launch failed"); }
    }
}
