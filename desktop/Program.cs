using System.IO;
using System.Windows;
using System.Net.Http;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using Microsoft.Win32;
using Microsoft.Extensions.Hosting;
using FocusOS;

static class Desktop
{
    [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

    static void StyleCaption(Window window)
    {
        if (SystemParameters.HighContrast) return;
        var handle = new System.Windows.Interop.WindowInteropHelper(window).Handle;
        // Keep native resizing, system menu and snap layouts. DWM colors use COLORREF.
        void Set(int attribute, int color) => DwmSetWindowAttribute(handle, attribute, ref color, sizeof(int));
        Set(20, 1);          // immersive dark mode
        Set(35, 0x191512);   // #121519
        Set(36, 0xF9F7F5);
        Set(34, 0x37332F);
    }

    [STAThread]
    static int Main(string[] args)
    {
        bool verify = args.Contains("--check-ui"), preview = verify || args.Contains("--preview");
        var root = verify ? Directory.CreateTempSubdirectory("focus-check-").FullName :
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FocusOS", preview ? "Preview" : "Data");
        using var signal = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\FocusOS.Show." + (verify ? Guid.NewGuid().ToString() : preview ? "Preview" : "Desktop"), out bool first);
        if (!first) { signal.Set(); return 0; }
        var assets = Path.Combine(AppContext.BaseDirectory, "wwwroot");
        if (!File.Exists(Path.Combine(assets, "index.html"))) { MessageBox.Show("React files missing. Please reinstall FocusOS.", "FocusOS"); return 1; }
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        using var store = new ModeStore(root);
        var key = Guid.NewGuid().ToString("N");
        var api = Api.Create(store, key, preview ? new PreviewLauncher() : new WindowsLauncher(), assets);
        using var browser = new WebView2();
        using var client = new HttpClient();
        var window = new Window
        {
            Title = preview ? "FocusOS — Preview" : "FocusOS",
            Width = 1080,
            Height = 780,
            MinWidth = 780,
            MinHeight = 540,
            Content = browser,
            WindowStartupLocation = WindowStartupLocation.CenterScreen,
            Background = System.Windows.Media.Brushes.Black
        };
        window.SourceInitialized += (_, _) => StyleCaption(window);
        app.MainWindow = window;
        Glass? glass = null;
        DesktopVisibility? visibility = null;
        CoreWebView2? web = null;
        bool stopping = false, ready = false;
        void Reveal()
        {
            if (stopping || app.Dispatcher.HasShutdownStarted) return;
            glass?.Collapse(); window.ShowInTaskbar = true; window.Show();
            if (window.WindowState == WindowState.Minimized) window.WindowState = WindowState.Normal;
            window.Activate();
        }
        void Quit()
        {
            if (stopping) return;
            stopping = true;
            app.Dispatcher.InvokeAsync(() => app.Shutdown());
        }
        // WPF owns the UI thread. Do not install a second message-loop context.
        System.Windows.Forms.WindowsFormsSynchronizationContext.AutoInstall = false;
        using var tray = new Tray(Reveal, Quit, preview);
        void Send(string? error = null)
        {
            if (ready && !stopping) web!.PostWebMessageAsJson(JsonSerializer.Serialize(new { widget = store.ShowWidget, drag = store.Placement.Drag, startup = !preview && Links.Startup, preview, error }));
        }
        void Refresh()
        {
            if (stopping || glass == null) return;
            glass.Refresh();
            visibility?.SetEnabled(store.ShowWidget);
            Send();
        }
        window.Closing += (_, e) =>
        {
            if (stopping || app.Dispatcher.HasShutdownStarted) return;
            e.Cancel = true;
            window.Hide();
            glass?.Collapse();
        };
        var registration = ThreadPool.RegisterWaitForSingleObject(signal, (_, _) => { if (!stopping) app.Dispatcher.InvokeAsync(Reveal); }, null, -1, false);
        app.SessionEnding += (_, _) => stopping = true;
        app.Startup += async (_, _) =>
        {
            try
            {
                await api.StartAsync();
                var origin = api.Urls.Single();
                client.BaseAddress = new Uri(origin + "/api/");
                client.DefaultRequestHeaders.Add("X-Focus-Key", key);
                glass = new Glass(store, client, Reveal);
                var simulatedWindow = new System.Windows.Interop.WindowInteropHelper(window);
                bool simulateDesktop = false;
                visibility = new DesktopVisibility(glass, verify
                    ? () => simulateDesktop ? DesktopVisibility.GetShellWindow() : simulatedWindow.Handle
                    : null);
                store.Changed += () => { if (!stopping) app.Dispatcher.InvokeAsync(Refresh); };
                if (args.Contains("--startup")) { window.WindowState = WindowState.Minimized; window.ShowInTaskbar = false; }
                window.Show();
                var env = await CoreWebView2Environment.CreateAsync(null, Path.Combine(root, "WebView"));
                await browser.EnsureCoreWebView2Async(env);
                web = browser.CoreWebView2;
                web.Settings.AreHostObjectsAllowed = false;
                web.Settings.IsPasswordAutosaveEnabled = false; web.Settings.IsGeneralAutofillEnabled = false;
#if !DEBUG
                web.Settings.AreDevToolsEnabled = false; web.Settings.AreDefaultContextMenusEnabled = false;
#endif
                web.PermissionRequested += (_, e) => e.State = CoreWebView2PermissionState.Deny;
                web.NewWindowRequested += (_, e) => e.Handled = true;
                web.LaunchingExternalUriScheme += (_, e) => e.Cancel = true;
                web.DownloadStarting += (_, e) => e.Cancel = true;
                web.NavigationStarting += (_, e) => e.Cancel = e.Uri != origin + "/";
                await web.AddScriptToExecuteOnDocumentCreatedAsync($"if(window===top && location.origin==='{origin}') window.focusKey='{key}';");
                web.WebMessageReceived += (_, e) =>
                {
                    if (e.Source != origin + "/") return;
                    try
                    {
                        switch (e.WebMessageAsJson)
                        {
                            case "\"ready\"": ready = true; Send(); break;
                            case "\"drag-on\"": store.Placement = store.Placement with { Drag = true }; break;
                            case "\"drag-off\"": store.Placement = store.Placement with { Drag = false }; break;
                            case "\"reset-position\"": store.Placement = new(store.Placement.Drag); break;
                            case "\"widget-on\"": store.ShowWidget = true; break;
                            case "\"widget-off\"": store.ShowWidget = false; break;
                            case "\"startup-on\"":
                            case "\"startup-off\"":
                                if (!preview) Links.Auto(Environment.ProcessPath!, e.WebMessageAsJson == "\"startup-on\"");
                                Send(); break;
                            case "\"quit\"": Quit(); break;
                            case "\"pick-app\"":
                                window.Dispatcher.InvokeAsync(() =>
                                {
                                    var dialog = new OpenFileDialog { Filter = "Applications (*.exe)|*.exe", CheckFileExists = true, Multiselect = false };
                                    if (dialog.ShowDialog(window) == true && Draft.LocalApp(dialog.FileName)) web.PostWebMessageAsString(dialog.FileName);
                                }); break;
                        }
                    }
                    catch (Exception ex) { Send(ex.Message); }
                };
                Refresh();
                web.Navigate(origin + "/");
                if (args.Contains("--startup") && !window.ShowInTaskbar) window.Hide();
                if (verify)
                {
                    await Verify.Run(window, web, glass, store, () => ready, tray, desktop =>
                    {
                        simulateDesktop = desktop;
                        visibility.Update();
                    });
                    tray.Quit.PerformClick();
                    if (!stopping) throw new Exception("Tray quit did not request shutdown");
                    File.AppendAllText("ui.log", "PASS tray quit requested shutdown\n");
                }
            }
            catch (Exception ex)
            {
                if (verify) File.WriteAllText("ui-fail.log", ex.ToString());
                else MessageBox.Show(ex.Message, "FocusOS startup");
                stopping = true; app.Shutdown(1);
            }
        };
        try { return app.Run(); }
        finally
        {
            stopping = true;
            visibility?.Dispose();
            registration.Unregister(null);
            Task.Run(async () =>
            {
                await api.StopAsync();
                await api.DisposeAsync();
            }).GetAwaiter().GetResult();
        }
    }
}
