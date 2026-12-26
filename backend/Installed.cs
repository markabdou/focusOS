using Microsoft.Win32;
using System.Runtime.InteropServices;

namespace FocusOS;

public record AppChoice(string Name, string Kind, string Target, string Icon);
public static class Installed
{
    static IEnumerable<string> Menus() => new[] { Environment.SpecialFolder.Programs, Environment.SpecialFolder.CommonPrograms }
        .Select(folder => Environment.GetFolderPath(folder)).Where(Directory.Exists);
    public static bool IsMenuLink(string link)
    {
        try
        {
            return Path.IsPathFullyQualified(link) && link.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)
                && Menus().Any(root => Path.GetFullPath(link).StartsWith(root.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase))
                && File.Exists(link);
        }
        catch { return false; }
    }
    public static List<AppChoice> Scan()
    {
        var choices = new Dictionary<string, AppChoice>(StringComparer.OrdinalIgnoreCase);
        void Add(string raw, string exe, string? link = null, string? location = null)
        {
            var name = AppIcons.Name(raw);
            if (name == null || choices.ContainsKey(name) || !Draft.LocalApp(exe)) return;
            var icon = AppIcons.Extract(exe, location);
            if (icon == null) return;
            choices.Add(name, new(name, link == null ? "app" : "shortcut", link ?? exe, icon));
        }
        var type = Type.GetTypeFromProgID("WScript.Shell");
        if (type != null)
        {
            try
            {
                dynamic shell = Activator.CreateInstance(type)!;
                foreach (var menu in Menus())
                {
                    var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint };
                    foreach (string link in Directory.EnumerateFiles(menu, "*.lnk", options))
                    {
                        try
                        {
                            var name = Path.GetFileNameWithoutExtension(link);
                            if (AppIcons.Name(name) == null) continue;
                            dynamic shortcut = shell.CreateShortcut(link);
                            string path = shortcut.TargetPath, args = shortcut.Arguments, location = shortcut.IconLocation;
                            Marshal.FinalReleaseComObject(shortcut);
                            if (!Draft.LocalApp(path)) continue;

                            if (string.IsNullOrWhiteSpace(args)) Add(name, path, null, location);
                            else if (!new[] { "cmd", "powershell", "pwsh", "wscript", "cscript", "mshta", "rundll32", "explorer" }.Contains(Path.GetFileNameWithoutExtension(path), StringComparer.OrdinalIgnoreCase)) Add(name, path, link, location);
                        }
                        catch (Exception) { /* Skip broken shortcuts. */ }
                    }
                }
                Marshal.FinalReleaseComObject(shell);
            }
            catch (Exception) { /* Registry discovery is independent of shell access. */ }
        }
        foreach (var hive in new[] { Registry.CurrentUser, Registry.LocalMachine })
            foreach (var node in new[] { @"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths", @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\App Paths" })
            {
                try
                {
                    using var root = hive.OpenSubKey(node);
                    if (root == null) continue;
                    foreach (string sub in root.GetSubKeyNames())
                    {
                        try
                        {
                            using var key = root.OpenSubKey(sub);
                            if (key?.GetValue(null) is string path) Add(Path.GetFileNameWithoutExtension(sub), path.Trim('"'));
                        }
                        catch (Exception e) when (e is UnauthorizedAccessException or System.Security.SecurityException) { }
                    }
                }
                catch (Exception e) when (e is UnauthorizedAccessException or System.Security.SecurityException) { }
            }
        PackagedApps.AddTo(choices);
        return choices.Values.OrderBy(c => Array.IndexOf(AppIcons.Priority, c.Name)).ToList();
    }
}
