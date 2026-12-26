#if NET10_0_OR_GREATER
#pragma warning disable 8600,8602,8604
#endif
using System;
using System.IO;
using System.Runtime.InteropServices;

internal static class Links
{
    internal static string PathFor(Environment.SpecialFolder folder)
    {
        var dir = Environment.GetFolderPath(folder, Environment.SpecialFolderOption.Create);
        if (string.IsNullOrEmpty(dir)) throw new IOException("Windows shortcut folder unavailable.");
        return Path.Combine(dir, "FocusOS.lnk");
    }
    internal static bool Startup { get { return File.Exists(PathFor(Environment.SpecialFolder.Startup)); } }
    internal static void Set(string file, string exe, string arguments, bool enabled)
    {
        if (!enabled) { if (File.Exists(file)) File.Delete(file); return; }
        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell", true));
        try
        {
            dynamic shortcut = shell.CreateShortcut(file);
            try
            {
                shortcut.TargetPath = exe; shortcut.Arguments = arguments;
                shortcut.WorkingDirectory = Path.GetDirectoryName(exe);
                shortcut.IconLocation = exe + ",0"; shortcut.Save();
            }
            finally { Marshal.FinalReleaseComObject(shortcut); }
        }
        finally { Marshal.FinalReleaseComObject(shell); }
        if (!File.Exists(file)) throw new IOException("Windows could not save the shortcut.");
    }
    internal static void Auto(string exe, bool enabled)
    {
        Set(PathFor(Environment.SpecialFolder.Startup), exe, "--startup", enabled);
    }
}
