using System.Drawing;
using System.Xml.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace FocusOS;

// Store the stable app ID instead of a versioned path inside WindowsApps.
internal static class PackagedApps
{
    static bool ValidId(string id) => Regex.IsMatch(id, @"\A[A-Za-z0-9.-]+_[A-Za-z0-9]+![A-Za-z0-9.-]+\z");

    static IEnumerable<(string Name, string Id, string Root)> Entries()
    {
        var type = Type.GetTypeFromProgID("Shell.Application");
        if (type == null) yield break;
        dynamic shell = Activator.CreateInstance(type)!;
        try
        {
            dynamic folder = shell.NameSpace("shell:AppsFolder");
            if (folder == null) yield break;
            try
            {
                dynamic items = folder.Items();
                try
                {
                    foreach (dynamic item in items)
                    {
                        string? name = null, id = null, root = null;
                        try
                        {
                            id = item.Path;
                            if (id != null && ValidId(id))
                                name = AppIcons.Name((string)item.Name);
                            if (name != null) root = item.ExtendedProperty("System.AppUserModel.PackageInstallPath");
                        }
                        catch (COMException) { }
                        finally { Marshal.ReleaseComObject(item); }
                        if (name != null && id != null && root != null) yield return (name, id, root);
                    }
                }
                finally { Marshal.ReleaseComObject(items); }
            }
            finally { Marshal.ReleaseComObject(folder); }
        }
        finally { Marshal.ReleaseComObject(shell); }
    }

    internal static void AddTo(Dictionary<string, AppChoice> choices)
    {
        try
        {
            foreach (var (name, id, root) in Entries())
            {
                if (choices.ContainsKey(name)) continue;
                try
                {
                    if (IconFor(id, root) is string icon)
                        choices.Add(name, new(name, "package", name + "|" + id, icon));
                }
                catch (Exception) { /* Missing or unreadable package artwork. */ }
            }
        }
        catch (Exception) { /* Shell unavailable. Desktop detection still works. */ }
    }

    internal static string? Resolve(string target)
    {
        var parts = target.Split('|');
        if (parts.Length != 2 || !ValidId(parts[1])) return null;
        object? shell = null, folder = null, item = null;
        try
        {
            shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application")!);
            folder = ((dynamic)shell!).NameSpace("shell:AppsFolder");
            item = ((dynamic)folder!).ParseName(parts[1]);
            if (item != null && (string)((dynamic)item).Path == parts[1]
                && AppIcons.Name((string)((dynamic)item).Name) == parts[0])
                return @"shell:AppsFolder\" + parts[1];
        }
        catch (Exception) { }
        finally
        {
            if (item != null) Marshal.ReleaseComObject(item);
            if (folder != null) Marshal.ReleaseComObject(folder);
            if (shell != null) Marshal.ReleaseComObject(shell);
        }
        return null;
    }

    // Use the app's manifest artwork. Shell thumbnails may be generic document icons.
    static string? IconFor(string id, string root)
    {
        if (!Path.IsPathFullyQualified(root) || !char.IsAsciiLetter(root[0])) return null;
        var manifest = XDocument.Load(Path.Combine(root, "AppxManifest.xml"));
        var app = manifest.Descendants().FirstOrDefault(x => x.Name.LocalName == "Application"
            && (string?)x.Attribute("Id") == id.Split('!')[1]);
        var visual = app?.Elements().FirstOrDefault(x => x.Name.LocalName == "VisualElements");
        if (visual == null) return null;
        foreach (var attr in new[] { "Square44x44Logo", "Square150x150Logo", "SmallLogo", "Logo" })
        {
            var logo = (string?)visual.Attribute(attr);
            if (logo == null || Path.IsPathRooted(logo)) continue;
            var path = Path.GetFullPath(logo, root);
            if (!path.StartsWith(Path.TrimEndingDirectorySeparator(root) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) continue;
            var stem = Path.Combine(Path.GetDirectoryName(path)!, Path.GetFileNameWithoutExtension(path));
            foreach (var suffix in new[] { ".targetsize-96_altform-unplated", ".targetsize-64_altform-unplated",
                ".scale-200", ".scale-150", ".scale-100", "", ".targetsize-48", ".scale-400" })
            {
                var file = stem + suffix + ".png";
                if (!File.Exists(file)) continue;
                using var bitmap = new Bitmap(file);
                using var icon = new Bitmap(bitmap, new Size(72, 72));
                if (AppIcons.Encode(icon) is string data) return data;
            }
        }
        return null;
    }
}
