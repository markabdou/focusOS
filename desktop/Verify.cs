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
        Check(glass.IsVisible && !glass.Topmost, "widget below dashboard");
        desktop(true);
        Check(glass.IsVisible && !glass.Topmost, "visible on desktop");
        desktop(false);
        Check(glass.IsVisible && !glass.Topmost, "remains on desktop with other apps active");
        desktop(true);
        await Snap("home.png");
        await JS("document.querySelector('main').style.minHeight='180vh';window.scrollTo(0,100)");
        await Task.Delay(200);
        Check(await JS("window.scrollY>0 && (matchMedia('(forced-colors: active)').matches || getComputedStyle(document.documentElement,'::-webkit-scrollbar-thumb').borderLeftWidth==='4px')") == "true", "dashboard scrolls with slim thumb or system contrast");
        await Snap("scroll.png");
        await JS("document.querySelector('main').style.minHeight='';window.scrollTo(0,0)");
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
        RenderTargetBitmap CaptureGlass(string path)
        {
            glass.UpdateLayout();
            var bitmap = new RenderTargetBitmap((int)glass.Lens.ActualWidth, (int)glass.Lens.ActualHeight, 96, 96, PixelFormats.Pbgra32);
            var drawing = new DrawingVisual();
            using (var dc = drawing.RenderOpen())
                dc.DrawRectangle(new VisualBrush(glass.Lens), null, new Rect(0, 0, bitmap.PixelWidth, bitmap.PixelHeight));
            bitmap.Render(drawing);
            var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using var file = File.Create(path); encoder.Save(file);
            return bitmap;
        }
        Check(glass.Lens.ActualWidth == 48 && glass.Lens.ActualHeight == 48, $"collapsed logo {glass.Lens.ActualWidth}x{glass.Lens.ActualHeight}, window {glass.ActualWidth}x{glass.ActualHeight}");
        Check(glass.Pill.InputHitTest(new Point(24, 24)) != null &&
            glass.Lens.InputHitTest(new Point(1, 1)) == null, "logo hit area and transparent corners");
        glass.LightAt(new Point(30, 9));
        void CheckEdges(RenderTargetBitmap image, string state)
        {
            var stride = image.PixelWidth * 4;
            var pixels = new byte[stride * image.PixelHeight];
            image.CopyPixels(pixels, stride, 0);
            int Alpha(int x, int y) => pixels[stride * y + 4 * x + 3];
            int soft = 0;
            for (int y = 0; y < 48; y++)
                for (int x = 0; x < 48; x++)
                {
                    var distance = Math.Sqrt(Math.Pow(x - 23.5, 2) + Math.Pow(y - 23.5, 2));
                    if (distance > 25 && Alpha(x, y) != 0) throw new Exception("Opaque corner in " + state);
                    if (distance > 22 && Alpha(x, y) is > 0 and < 110) soft++;
                }
            Check(soft > 60, "transparent corners and soft coverage " + state);
        }
        CheckEdges(CaptureGlass("pill.png"), "at rest");
        var home = new Point(glass.Left, glass.Top);
        for (int n = 1; n <= 8; n++)
        {
            glass.MoveLens(new Point(home.X - n * 16, home.Y + n * 9));
            await Task.Delay(18);
        }
        Check(Math.Abs(glass.Left - home.X + 128) < 1.5 && Math.Abs(glass.Top - home.Y - 72) < 1.5,
            "diagonal drag updates both coordinates");
        CheckEdges(CaptureGlass("moved.png"), "after moving");
        glass.Place();
        Check(Math.Abs(glass.Left - home.X) < 1.5 && Math.Abs(glass.Top - home.Y) < 1.5, "restore corner after drag");

        Click(glass.Pill); Click(glass.Checklist);
        await Task.Delay(470);
        CaptureGlass("empty.png");
        void CheckCaret(string state)
        {
            glass.UpdateLayout();
            var caret = glass.NewTask.GetRectFromCharacterIndex(0);
            double hint = glass.TaskHint.TranslatePoint(new Point(0, 0), glass.NewTask).X;
            Check(glass.TaskHint.IsVisible && glass.NewTask.CaretIndex == 0 &&
                caret.X >= 12 && hint - caret.X is >= 1 and <= 4, $"caret before hint {state} ({caret.X}, {hint})");
        }
        CheckCaret("on focus");
        glass.NewTask.Text = "Review project notes";
        glass.UpdateLayout();
        Check(!glass.TaskHint.IsVisible, "hint hidden during typing");
        Click(glass.Plus);
        await Task.Delay(100);
        CheckCaret("after adding a task");
        Check(glass.TaskField.CornerRadius.TopLeft == glass.TaskField.ActualHeight / 2 &&
              glass.Plus.ActualHeight == glass.Plus.ActualWidth, "round entry field and circular add control");
        Check(glass.Notice.Visibility == Visibility.Collapsed, "empty status leaves no blank row");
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
