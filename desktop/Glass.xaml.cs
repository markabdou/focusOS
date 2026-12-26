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
    bool checklist, busy;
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
        Pill.PreviewMouseLeftButtonDown += (_, _) => ScaleLogo(.88);
        Pill.PreviewMouseLeftButtonUp += (_, _) => ScaleLogo(1.1);
        KeyDown += (_, e) => { if (e.Key == Key.Escape) Collapse(); };
        Refresh();
    }
    internal void Place()
    {
        var area = SystemParameters.WorkArea;
        Left = area.Right - ActualWidth - 12;
        Top = area.Top + 42;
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
