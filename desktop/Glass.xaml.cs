using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Input;
using FocusOS;
using System.Net.Http;
using System.Net.Http.Json;

public partial class Glass : Window
{
    readonly ModeStore store;
    readonly HttpClient client;
    bool checklist, busy, moving;
    WidgetPlacement placement = new();
    Point? press;
    Point origin;
    Point ScreenPoint(MouseEventArgs e)
    {
        var p = PointToScreen(e.GetPosition(this));
        var dpi = VisualTreeHelper.GetDpi(this);
        return new(p.X / dpi.DpiScaleX, p.Y / dpi.DpiScaleY);
    }
    void Track(object sender, MouseEventArgs e)
    {
        if (press is not Point start || e.LeftButton != MouseButtonState.Pressed) return;
        var delta = ScreenPoint(e) - start;
        if (!moving && Math.Abs(delta.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(delta.Y) < SystemParameters.MinimumVerticalDragDistance) return;
        moving = true;
        var area = SystemParameters.WorkArea;
        Left = Math.Clamp(origin.X + delta.X, area.Left + Lens.ActualWidth - ActualWidth, area.Right - ActualWidth);
        Top = Math.Clamp(origin.Y + delta.Y, area.Top, Math.Max(area.Top, area.Bottom - ActualHeight));
        e.Handled = true;
    }
    void FinishDrag(object sender, MouseButtonEventArgs e)
    {
        press = null;
        ScaleLogo(1.1);
        if (!moving) return;
        moving = false;
        e.Handled = true;
        Pill.ReleaseMouseCapture();
        var area = SystemParameters.WorkArea;
        try
        {
            store.Placement = new(true, (int)Math.Round(area.Right - Left - ActualWidth), (int)Math.Round(Top - area.Top));
        }
        catch (Exception ex) { Notice.Text = ex.Message; Place(); }
    }
    public Glass(ModeStore store, HttpClient client, Action dashboard)
    {
        this.store = store; this.client = client;
        InitializeComponent();
        Open.Click += (_, _) => { Collapse(); dashboard(); };
        SourceInitialized += (_, _) => EnableGlass();
        SizeChanged += (_, _) => { Shape(); Place(); };
        Lens.SizeChanged += (_, _) => Shape();
        Panel.SizeChanged += (_, _) => { if (expanded) Dispatcher.InvokeAsync(FitLens); };
        DpiChanged += (_, _) => Dispatcher.InvokeAsync(() => { Shape(); Place(); });
        Pill.MouseEnter += (_, _) => ScaleLogo(1.1);
        Pill.MouseLeave += (_, _) => ScaleLogo(1);
        Pill.PreviewMouseLeftButtonDown += (_, e) =>
        {
            ScaleLogo(.88);
            if (!placement.Drag) return;
            press = ScreenPoint(e);
            origin = new(Left, Top);
        };
        Pill.PreviewMouseMove += Track;
        Pill.PreviewMouseLeftButtonUp += FinishDrag;
        Pill.LostMouseCapture += (_, _) =>
        {
            press = null;
            if (moving) { moving = false; Place(); }
        };
        KeyDown += (_, e) => { if (e.Key == Key.Escape) Collapse(); };
        Refresh();
    }
    internal void Place()
    {
        var area = SystemParameters.WorkArea;
        if (moving) return;
        // The transparent host may be wider than the visible circular lens.
        Left = area.Right - ActualWidth - Math.Clamp(placement.Right, 0, Math.Max(0, area.Width - Lens.ActualWidth));
        Top = area.Top + Math.Clamp(placement.Top, 0, Math.Max(0, area.Height - ActualHeight));
        Scroll.MaxHeight = Math.Clamp(area.Height - 302, 80, 326);
    }
    void Switch(object sender, RoutedEventArgs e)
    {
        checklist = sender == Checklist;
        To(Slider, TranslateTransform.XProperty, checklist ? 122 : 0, 280);
        To(Slide, TranslateTransform.XProperty, 0, 210, checklist ? 16 : -16);
        To(Page, OpacityProperty, 1, 215, .2);
        Notice.Text = ""; Scroll.ScrollToTop(); Refresh();
        if (checklist) NewTask.Focus();
    }
    void AddKey(object s, KeyEventArgs e) { if (e.Key == Key.Enter) { Add(s, e); e.Handled = true; } }
    void Add(object s, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(NewTask.Text)) return;
        try { store.Apply(new("add", Text: NewTask.Text)); NewTask.Clear(); NewTask.Focus(); Dispatcher.BeginInvoke(Scroll.ScrollToEnd); }
        catch (Exception ex) { Notice.Text = ex.Message; }
    }
    static SolidColorBrush Brush(string hex) => new((Color)ColorConverter.ConvertFromString(hex));
    internal void Refresh()
    {
        placement = store.Placement;
        Pill.ToolTip = placement.Drag ? "Click to toggle or drag to move" : "Open or collapse widget";
        if (IsVisible) Place();
        var tasks = store.Tasks();
        Counter.Text = tasks.Count == 0 ? "" : $"{tasks.Count(t => t.Done)}/{tasks.Count}";
        if (Panel.Visibility != Visibility.Visible) return;
        var selected = checklist ? Checklist : Modes;
        var other = checklist ? Modes : Checklist;
        selected.FontWeight = FontWeights.SemiBold; selected.Opacity = 1;
        other.FontWeight = FontWeights.Normal; other.Opacity = .82;
        Input.Visibility = checklist ? Visibility.Visible : Visibility.Collapsed;
        Rows.Children.Clear();
        if (checklist) foreach (var task in tasks)
        {
            var check = new CheckBox
            {
                IsChecked = task.Done,
                Margin = new(0, 1, 0, 1),
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                Content = new TextBlock { Text = task.Text, Foreground = task.Done ? Brushes.LightGray : Brushes.White, TextWrapping = TextWrapping.Wrap, TextDecorations = task.Done ? TextDecorations.Strikethrough : null }
            };
            check.Click += (_, _) => { try { store.Apply(new("check", task.Id, Done: check.IsChecked == true)); } catch (Exception ex) { Notice.Text = ex.Message; Refresh(); } };
            Rows.Children.Add(check);
        }
        else foreach (var m in store.List())
        {
            var b = new Button
            {
                Content = new TextBlock { Text = "▷    " + m.Name, TextTrimming = TextTrimming.CharacterEllipsis },
                Margin = new(0, 2, 0, 3),
                HorizontalContentAlignment = HorizontalAlignment.Left,
                Padding = new(14, 10, 14, 10),
                Background = Brush("#1CFFFFFF")
            };
            b.Click += async (_, _) =>
            {
                if (busy) return;
                busy = true; Notice.Text = "Starting " + m.Name + "…";
                try
                {
                    using var response = await client.PostAsync("modes/" + m.Id + "/activate", null);
                    response.EnsureSuccessStatusCode();
                    var results = await response.Content.ReadFromJsonAsync<Outcome[]>();
                    Notice.Text = string.Join(" · ", results!.Select(r => r.Status).Distinct());
                }
                catch { Notice.Text = "Could not start mode. Check the dashboard."; }
                finally { busy = false; }
            };
            Rows.Children.Add(b);
        }
        if (Rows.Children.Count == 0) Rows.Children.Add(new TextBlock { Effect = (System.Windows.Media.Effects.Effect)FindResource("Ink"), Text = checklist ? "Type a task above and press Enter." : "Create your first mode in FocusOS.", Foreground = Brushes.White, Margin = new(10, 14, 4, 10) });
        FitLens();
    }
    void Quit(object s, RoutedEventArgs e) => Application.Current.Shutdown();
}
