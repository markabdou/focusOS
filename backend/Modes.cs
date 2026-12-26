using System.Diagnostics;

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
    public Outcome Run(Step action)
    {
        try
        {
            if (action.Kind == "app")
            {
                if (!Draft.LocalApp(action.Target)) return new(action.Target, "File missing");
                var processes = Process.GetProcessesByName(Path.GetFileNameWithoutExtension(action.Target));
                try
                {
                    foreach (var p in processes)
                    {
                        try
                        {
                            if (string.Equals(p.MainModule?.FileName, action.Target, StringComparison.OrdinalIgnoreCase))
                                return new(action.Target, "Already running");
                        }
                        catch (Exception) { /* Some processes cannot be inspected. */ }
                    }
                }
                finally { foreach (var p in processes) p.Dispose(); }
                using var opened = Process.Start(new ProcessStartInfo(action.Target)
                {
                    UseShellExecute = false,
                    WorkingDirectory = Path.GetDirectoryName(action.Target)!
                });
            }
            else if (action.Kind == "package")
            {
                var path = PackagedApps.Resolve(action.Target);
                if (path == null) return new(action.Target, "App missing");
                using var package = Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
            }
            else if (action.Kind == "shortcut" && Installed.IsMenuLink(action.Target))
            {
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
