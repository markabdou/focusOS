using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using FocusOS;
using Microsoft.Web.WebView2.Core;

static class Verify
{
    public static async Task Run(Window window, CoreWebView2 web, Glass glass, ModeStore store, Func<bool> ready, Tray tray, Action<bool> desktop)
    {
        File.WriteAllText("ui.log", "");
        void Check(bool ok, string name) { if (!ok) throw new Exception(name); File.AppendAllText("ui.log", "PASS " + name + "\n"); }
        async Task Until(Func<Task<bool>> test, string name)
        {
            for (int i = 0; i < 100; i++) { if (await test()) { Check(true, name); return; } await Task.Delay(100); }
            throw new Exception("Timeout: " + name);
        }
        Task<string> JS(string script) => web.ExecuteScriptAsync(script);
        void Click(Button b) => b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        async Task Snap(string file) { using var stream = File.Create(file); await web.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, stream); }
        await Until(() => Task.FromResult(ready()), "React loaded");
        await Until(async () => await JS("document.querySelector('#widget')?.getAttribute('aria-checked')") == "\"true\"", "widget setting ready");
        Check(tray.Visible && tray.Quit.Enabled, "tray icon and quit available");
        Check(!glass.IsVisible && !glass.Topmost, "hidden over dashboard");
        desktop(true);
        Check(glass.IsVisible, "visible on desktop");
        Check(Math.Abs(glass.Left + glass.ActualWidth - SystemParameters.WorkArea.Right) < 1 &&
              Math.Abs(glass.Top - SystemParameters.WorkArea.Top) < 1, "flush top-right anchor");
        await JS("document.querySelector('#drag').click()");
        await Until(() => Task.FromResult(store.Placement.Drag), "enable widget dragging");
        store.Placement = new(true, 50, 40);
        await Until(() => Task.FromResult(Math.Abs(glass.Top - SystemParameters.WorkArea.Top - 40) < 1), "restore widget placement");
        await JS("document.querySelector('#reset').click()");
        await Until(() => Task.FromResult(store.Placement == new WidgetPlacement(true)), "reset widget placement");
        desktop(false);
        Check(!glass.IsVisible, "hidden on switch to another app");
        desktop(true);
        await Snap("home.png");
        await JS("document.querySelector('#widget').click()");
        await Until(() => Task.FromResult(!glass.IsVisible), "hide glass");
        desktop(false); desktop(true);
        Check(!glass.IsVisible, "disabled widget stays hidden on desktop");
        window.Close();
        Check(!window.IsVisible && tray.Visible && !glass.IsVisible, "close to tray without widget");
        tray.Open.PerformClick();
        Check(window.IsVisible, "open from tray");
        await Until(async () => await JS("document.querySelector('#widget').getAttribute('aria-checked')") == "\"false\"", "saved toggle state");
        await JS("document.querySelector('#widget').click()");
        await Until(() => Task.FromResult(glass.IsVisible), "show glass");
        void CaptureGlass(string path)
        {
            glass.UpdateLayout();
            var bitmap = new RenderTargetBitmap((int)glass.Lens.ActualWidth, (int)glass.Lens.ActualHeight, 96, 96, PixelFormats.Pbgra32);
            var drawing = new DrawingVisual();
            using (var dc = drawing.RenderOpen())
                dc.DrawRectangle(new VisualBrush(glass.Lens), null, new Rect(0, 0, bitmap.PixelWidth, bitmap.PixelHeight));
            bitmap.Render(drawing);
            var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using var file = File.Create(path); encoder.Save(file);
        }
        Check(glass.Lens.ActualWidth == 48 && glass.Lens.ActualHeight == 48, $"collapsed logo {glass.Lens.ActualWidth}x{glass.Lens.ActualHeight}, window {glass.ActualWidth}x{glass.ActualHeight}");
        Check(glass.Pill.InputHitTest(new Point(24, 24)) != null &&
            glass.Lens.InputHitTest(new Point(1, 1)) == null, "logo hit area and transparent corners");
        glass.LightAt(new Point(30, 9));
        CaptureGlass("pill.png");
        Click(glass.Pill); Click(glass.Checklist);
        glass.NewTask.Text = "Review project notes"; Click(glass.Plus);
        await JS("document.querySelectorAll('nav button')[1].click()");
        await Until(async () => await JS("document.body.innerText.includes('Review project notes')") == "true", "widget to dashboard");
        await JS("document.querySelector('.todo input').click()");
        await Until(() => Task.FromResult(glass.Counter.Text == "1/1"), "dashboard to widget");
        await Snap("check.png");
        await Task.Delay(480);
        glass.UpdateLayout();
        Check(glass.Lens.ActualWidth >= 327 && glass.Lens.ActualHeight >= 180 && glass.Lens.ActualHeight >= glass.Panel.DesiredSize.Height - 1, "expanded lens");
        Check(glass.Tint.Background is SolidColorBrush tint && tint.Color.A < 180, "translucent neutral surface");
        glass.LightAt(new Point(65, 0));
        CaptureGlass("glass.png");
        Click(glass.Pill); await Task.Delay(350);
        Check(glass.Lens.ActualWidth == 48 && glass.Lens.ActualHeight == 48, "collapse after adding task");
        Click(glass.Pill); Click(glass.Modes);
        await JS("document.querySelector('nav button').click()");
        await Task.Delay(160);
        await JS("document.querySelector('article button').click()");
        await Task.Delay(160);
        await JS("[...document.querySelectorAll('button')].find(x=>x.innerText.includes('Application')).click()");
        await Until(async () => await JS("document.querySelectorAll('.matches button').length>0") == "true", "installed app choices");
        await Until(async () => await JS("Array.from(document.querySelectorAll('.matches button')).every(b=>b.querySelector('img')?.naturalWidth>0)") == "true", "every choice has a decoded icon");
        Check(await JS("document.querySelectorAll('.matches button').length<=9") == "true", "short list of top apps");
        Check(await JS("Array.from(document.querySelectorAll('.matches button')).every(b=>b.ariaLabel && !b.innerText.trim())") == "true", "icon-only choices with accessible names");
        Check(await JS("new Set([...document.querySelectorAll('.matches img')].map(x=>x.src)).size===document.querySelectorAll('.matches img').length") == "true", "distinct artwork in top apps");
        var chat = await JS("!!document.querySelector('.matches button[aria-label=ChatGPT]')");
        File.AppendAllText("ui.log", "ChatGPT present: " + chat + "\n");
        await Snap("picker.png");
        await JS("const input=document.querySelector('#search');Object.getOwnPropertyDescriptor(HTMLInputElement.prototype,'value').set.call(input,'uninstall');input.dispatchEvent(new Event('input',{bubbles:true}));");
        await Until(async () => await JS("document.querySelectorAll('.matches button').length===0") == "true", "no uninstallers in search");
        await JS("Object.getOwnPropertyDescriptor(HTMLInputElement.prototype,'value').set.call(document.querySelector('#search'),'');document.querySelector('#search').dispatchEvent(new Event('input',{bubbles:true}));");
        await Until(async () => await JS("document.querySelectorAll('.matches button').length>0") == "true", "restore curated grid");
        await JS("document.querySelector('.matches button').click()");
        await Task.Delay(160); await JS("document.querySelector('button[type=submit]').click()");
        await Until(() => Task.FromResult(glass.Rows.Children.OfType<Button>().Any()), "saved mode appears in widget");
        if (chat == "true") Check(store.List().Any(m => m.Actions.Any(a => a.Target.StartsWith("ChatGPT|") || a.Target.Contains("ChatGPT", StringComparison.OrdinalIgnoreCase))), "ChatGPT saved in mode");
        await Task.Delay(400); CaptureGlass("modes.png");
        Click(glass.Rows.Children.OfType<Button>().First());
        await Until(() => Task.FromResult(glass.Notice.Text.Contains("Preview only")), "widget launches simulated actions");
        window.Close();
        Check(!window.IsVisible && glass.IsVisible, "close to widget");
        Click(glass.Open); Check(window.IsVisible, "reopen dashboard");
        window.Close();
    }
}
