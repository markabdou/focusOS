using System;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using Microsoft.Win32;
using Special = System.Environment.SpecialFolder;

[assembly: AssemblyTitle("FocusOS Setup")]
[assembly: AssemblyVersion("0.5.0.0")]
sealed class Setup : Form
{
    const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\FocusOS";
    static string Root = Path.Combine(Environment.GetFolderPath(Special.LocalApplicationData), "Programs", "FocusOS");
    static string Exe { get { return Path.Combine(Root, "FocusOS.exe"); } }
    static string Manager { get { return Path.Combine(Root, "FocusOS.Setup.exe"); } }
    static string Me { get { return Assembly.GetExecutingAssembly().Location; } }
    static string Quote(string path) { return "\"" + path + "\""; }
    static bool test;
    static string Link(Special folder)
    {
        return test ? Path.Combine(Root, folder.ToString() + ".lnk") : Links.PathFor(folder);
    }
    static void CheckFolder(string path)
    {
        if (Directory.Exists(path) && (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
            throw new IOException("Cannot install through a redirected folder: " + path);
    }
    static void Files(bool install)
    {
        CheckFolder(Root);
        if (install) Directory.CreateDirectory(Root);
        using (var resource = Assembly.GetExecutingAssembly().GetManifestResourceStream("FocusPayload"))
        using (var archive = new ZipArchive(resource, ZipArchiveMode.Read))
        {
            foreach (var entry in archive.Entries)
            {
                var dest = Path.GetFullPath(Path.Combine(Root, entry.FullName));
                if (!dest.StartsWith(Root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException();
                if (entry.Name == "") continue;
                var dir = Path.GetDirectoryName(dest);
                for (var part = dir; part.Length > Root.Length; part = Path.GetDirectoryName(part)) CheckFolder(part);
                if (install)
                {
                    Directory.CreateDirectory(dir);
                    if (File.Exists(dest)) File.Delete(dest);
                    using (var input = entry.Open())
                    using (var output = new FileStream(dest, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                        input.CopyTo(output);
                }
                else if (File.Exists(dest)) File.Delete(dest);
            }
        }
    }
    static void Install(bool desktop, bool boot)
    {
        if (Directory.Exists(Root) && Directory.GetFileSystemEntries(Root).Length != 0 && !File.Exists(Manager))
            throw new IOException("A different folder already exists at " + Root + ". Please move it and retry.");
        Files(true);
        if (!File.Exists(Exe) || !File.Exists(Path.Combine(Root, "wwwroot", "index.html"))) throw new InvalidDataException("Missing application files.");
        File.Copy(Me, Manager, true);
        if (!test) using (var key = Registry.CurrentUser.CreateSubKey(UninstallKey))
        {
            key.SetValue("DisplayName", "FocusOS");
            key.SetValue("Publisher", "FocusOS");
            key.SetValue("DisplayVersion", "0.5.0");
            key.SetValue("InstallLocation", Root);
            key.SetValue("DisplayIcon", Exe + ",0");
            key.SetValue("UninstallString", Quote(Manager) + " /uninstall");
            key.SetValue("NoModify", 1); key.SetValue("NoRepair", 1);
        }
        Links.Set(Link(Special.Programs), Exe, "", true);
        Links.Set(Link(Special.DesktopDirectory), Exe, "", desktop);
        Links.Set(Link(Special.Startup), Exe, "--startup", boot);
    }
    static void Uninstall()
    {
        CheckFolder(Root);
        Files(false);
        foreach (var f in new[] { Special.DesktopDirectory, Special.Programs, Special.Startup })
            Links.Set(Link(f), Exe, "", false);
        File.Delete(Manager);
        foreach (var sub in new[] { @"wwwroot\assets", "wwwroot", "" })
        {
            var dir = Path.Combine(Root, sub);
            if (Directory.Exists(dir) && Directory.GetFileSystemEntries(dir).Length == 0) Directory.Delete(dir);
        }
        if (!test) Registry.CurrentUser.DeleteSubKeyTree(UninstallKey, false);
    }
    static bool IsOpen()
    {
        System.Threading.EventWaitHandle handle;
        if (!System.Threading.EventWaitHandle.TryOpenExisting(@"Local\FocusOS.Show.Desktop", out handle)) return false;
        handle.Dispose(); return true;
    }
    static void EnsureRuntime()
    {
        foreach (string name in new[] { "Microsoft.NETCore.App", "Microsoft.WindowsDesktop.App", "Microsoft.AspNetCore.App" })
        {
            var shared = Path.Combine(Environment.GetFolderPath(Special.ProgramFiles), "dotnet", "shared", name);
            if (!Directory.Exists(shared) || Directory.GetDirectories(shared, "10.0.*").Length == 0)
                throw new IOException("Install the Windows x64 .NET 10 Desktop and ASP.NET Core runtimes, then run setup again. Your existing .NET 10 SDK also includes these runtimes.");
        }
    }
    readonly Color accent = Color.FromArgb(235, 240, 247);
    CheckBox AddOption(string caption, int top, bool selected)
    {
        var option = new CheckBox { Text = caption, Left = 34, Top = top, Width = 433, Height = 30, Checked = selected, Cursor = Cursors.Hand };
        Controls.Add(option); return option;
    }
    Setup()
    {
        Text = "FocusOS Setup"; Icon = Icon.ExtractAssociatedIcon(Me);
        Font = new Font("Segoe UI", 11); BackColor = Color.FromArgb(18, 21, 25); ForeColor = Color.White;
        StartPosition = FormStartPosition.CenterScreen; FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = false;
        AutoScaleDimensions = new SizeF(96, 96); AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(492, 386);
        Controls.Add(new Label { Text = "FocusOS", Left = 30, Top = 22, Width = 400, Height = 54, ForeColor = accent, Font = new Font("Segoe UI", 27, FontStyle.Bold) });
        Controls.Add(new Label { Text = "Install for your Windows account", Left = 34, Top = 84, AutoSize = true });
        Controls.Add(new Label { Text = Root, Left = 34, Top = 112, Width = 425, Height = 48, ForeColor = Color.LightGray, Font = new Font("Segoe UI", 9) });
        var desktop = AddOption("Create desktop shortcut", 160, true);
        var boot = AddOption("Start FocusOS when I sign in", 196, Links.Startup);
        var launch = AddOption("Open FocusOS after installation", 232, true);
        var button = new Button { Text = "Install FocusOS", Left = 34, Top = 302, Width = 422, Height = 49, FlatStyle = FlatStyle.Flat, BackColor = accent, ForeColor = BackColor, Cursor = Cursors.Hand };
        Controls.Add(button); AcceptButton = button;
        button.Click += delegate
        {
            button.Enabled = false;
            try
            {
                if (IsOpen()) throw new IOException("Choose Quit in FocusOS before installing.");
                EnsureRuntime(); Install(desktop.Checked, boot.Checked);
                if (launch.Checked) Process.Start(Exe);
                else MessageBox.Show("FocusOS is installed. You can open it from Start.", "FocusOS");
                Close();
            }
            catch (Exception ex) { MessageBox.Show(ex.Message, "Setup could not finish"); button.Enabled = true; }
        };
    }
    static void Verify()
    {
        test = true;
        Root = Path.Combine(Path.GetTempPath(), "FocusOS-check-" + Guid.NewGuid().ToString("N"));
        EnsureRuntime();
        Install(true, true);
        if (!File.Exists(Link(Special.Startup)) || !File.Exists(Link(Special.DesktopDirectory)) || !File.Exists(Link(Special.Programs))) throw new Exception("Missing shortcut");
        var p = Process.Start(new ProcessStartInfo(Exe, "--check-ui") { UseShellExecute = false, WindowStyle = ProcessWindowStyle.Hidden });
        if (!p.WaitForExit(45000) || p.ExitCode != 0) throw new Exception("Installed UI test failed");
        Install(true, false);
        if (File.Exists(Link(Special.Startup))) throw new Exception("Startup toggle failed");
        Uninstall();
        if (Directory.Exists(Root)) throw new Exception("Uninstall left files: " + Root);
        File.WriteAllText("installer-test.log", "PASS extract, shortcuts, app, reinstall, startup off, uninstall");
    }
    [STAThread]
    static int Main(string[] args)
    {
        Application.EnableVisualStyles();
        try
        {
            if (args.Length == 1 && args[0] == "--verify") { Verify(); return 0; }
            if (args.Length == 1 && args[0] == "/uninstall")
            {
                if (IsOpen()) throw new IOException("Choose Quit in FocusOS before uninstalling.");
                if (MessageBox.Show("Remove FocusOS and its shortcuts? Your saved modes and checklist will stay on this PC.", "FocusOS", MessageBoxButtons.YesNo) != DialogResult.Yes) return 0;
                var tmp = Path.Combine(Path.GetTempPath(), "FocusOS-remove-" + Guid.NewGuid().ToString("N") + ".exe");
                File.Copy(Me, tmp);
                Process.Start(tmp, "/finish " + Process.GetCurrentProcess().Id);
                return 0;
            }
            if (args.Length == 2 && args[0] == "/finish")
            {
                int pid = int.Parse(args[1]);
                try { if (!Process.GetProcessById(pid).WaitForExit(6000)) throw new IOException("Setup is still open."); } catch (ArgumentException) { }
                if (!File.Exists(Manager) || IsOpen()) throw new IOException("Could not remove the installation.");
                Uninstall();
                MessageBox.Show("FocusOS was removed.", "FocusOS"); return 0;
            }
            Application.Run(new Setup()); return 0;
        }
        catch (Exception ex) { if (test) File.WriteAllText("installer-test.log", ex.ToString()); else MessageBox.Show(ex.Message, "FocusOS"); return 1; }
    }
}
