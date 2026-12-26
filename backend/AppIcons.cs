using System.Runtime.InteropServices;
using System.Drawing;
using System.Drawing.Imaging;

namespace FocusOS;

internal static class AppIcons
{
    // Only include familiar, user-facing launchers. Registry aliases share the same display name.
    internal static readonly string[] Priority = [
        "ChatGPT","Steam","Discord","Spotify","Visual Studio Code","Google Chrome","Firefox","Microsoft Edge","Brave","Opera GX",
        "Epic Games Launcher","OBS Studio","Medal","Word","Excel","PowerPoint","Outlook","OneNote","Teams","Zoom Workplace",
        "Slack","Notion","Obsidian","Signal","Telegram","WhatsApp","VLC media player","CapCut","DaVinci Resolve","Figma",
        "Photoshop","Premiere Pro","Illustrator","After Effects","Lightroom","Blender","Audacity","VirtualDJ",
        "GitHub Desktop","Visual Studio","Rider","IntelliJ IDEA","PyCharm","Android Studio","Postman","Docker Desktop",
        "Unity Hub","Unreal Engine","Battle.net","EA app","Ubisoft Connect","Rockstar Games Launcher","Riot Client",
        "GOG Galaxy","Minecraft Launcher","Playnite","PS Remote Play","Google Play Games","NVIDIA App","NVIDIA Broadcast",
        "MSI Afterburner","Logitech G HUB","OneDrive","Dropbox","Google Drive","Adobe Acrobat","YACReader","CDisplayEx",
        "Codex","Claude","Cursor","Windsurf","Perplexity","Copilot","Microsoft To Do","Sticky Notes","Phone Link",
        "Microsoft Clipchamp","Xbox","Minecraft for Windows","iTunes","Apple Music","Apple TV","Netflix","Rulia","Cover",
        "LinkedIn","Telegram Desktop","Canva","Terminal","Snipping Tool","Calculator","Photos","Notepad","Paint","PowerToys"
    ];
    static readonly Dictionary<string, string> Aliases = new(StringComparer.OrdinalIgnoreCase)
    {
        ["OpenAI ChatGPT"] = "ChatGPT",
        ["Spotify Music"] = "Spotify",
        ["Windows Terminal"] = "Terminal",
        ["Microsoft Copilot"] = "Copilot",
        ["chrome"] = "Google Chrome",
        ["msedge"] = "Microsoft Edge",
        ["code"] = "Visual Studio Code",
        ["winword"] = "Word",
        ["powerpnt"] = "PowerPoint",
        ["outlook (classic)"] = "Outlook",
        ["Microsoft Teams"] = "Teams",
        ["Zoom"] = "Zoom Workplace",
        ["vlc"] = "VLC media player",
        ["devenv"] = "Visual Studio",
        ["obs64"] = "OBS Studio",
        ["EpicGamesLauncher"] = "Epic Games Launcher",
        ["lghub"] = "Logitech G HUB",
        ["Adobe Acrobat Reader"] = "Adobe Acrobat",
        ["Adobe Acrobat DC"] = "Adobe Acrobat"
    };
    internal static string? Name(string raw)
    {
        var name = raw.Trim();
        if (Aliases.TryGetValue(name, out var alias)) return alias;
        if (name.StartsWith("Adobe ", StringComparison.OrdinalIgnoreCase)) name = name[6..];
        return Priority.FirstOrDefault(p => name.Equals(p, StringComparison.OrdinalIgnoreCase)
            || name.StartsWith(p + " 20", StringComparison.OrdinalIgnoreCase) && int.TryParse(name.AsSpan(p.Length + 1), out _));
    }

    // Extract the resource itself. Shell file-type lookups can return a generic document icon.
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern uint PrivateExtractIcons(string path, int index, int width, int height, out IntPtr handle, out uint id, uint count, uint flags);
    [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr icon);

    internal static string? Encode(Bitmap bitmap)
    {
        using var data = new MemoryStream();
        var visible = false;
        for (int y = 0; y < bitmap.Height && !visible; y += 2)
            for (int x = 0; x < bitmap.Width; x += 2)
                if (bitmap.GetPixel(x, y).A > 32) { visible = true; break; }
        if (!visible) return null;
        bitmap.Save(data, ImageFormat.Png);
        return "data:image/png;base64," + Convert.ToBase64String(data.ToArray());
    }

    static string? Read(string file, int index)
    {
        if (!Path.IsPathFullyQualified(file) || !char.IsAsciiLetter(file[0]) || file[1] != ':' || !File.Exists(file)) return null;
        if (PrivateExtractIcons(file, index, 48, 48, out var handle, out _, 1, 0) != 1 || handle == IntPtr.Zero) return null;
        try
        {
            using var icon = Icon.FromHandle(handle);
            using var bitmap = icon.ToBitmap();
            return Encode(bitmap);
        }
        finally { DestroyIcon(handle); }
    }

    internal static string? Extract(string exe, string? location)
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(location))
            {
                var comma = location.LastIndexOf(',');
                int index = 0;
                if (comma >= 0 && int.TryParse(location[(comma + 1)..], out index)) location = location[..comma];
                var file = Environment.ExpandEnvironmentVariables(location.Trim().Trim('"'));
                if (file.Length > 0 && Path.GetFileName(file).ToLowerInvariant() is not ("shell32.dll" or "imageres.dll") && Read(file, index) is string data) return data;
            }
            if (Path.GetFileName(exe).Equals("Update.exe", StringComparison.OrdinalIgnoreCase)) return null;
            return Read(exe, 0);
        }
        catch (Exception) { return null; }
    }
}
