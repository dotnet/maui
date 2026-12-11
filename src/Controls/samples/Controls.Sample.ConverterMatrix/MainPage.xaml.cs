namespace MauiApp1;

public partial class MainPage : ContentPage
{
    bool running;
    int runs;
    public MainPage()
    {
        InitializeComponent();
        Loaded += async (_, _) => { await Task.Delay(600); if (runs == 0) await RunMatrix(); };
    }

    void Show(int screen)
    {
        LayoutScreen.IsVisible = screen == 0;
        RulesScreen.IsVisible = screen == 1;
        ThemesScreen.IsVisible = screen == 2;
        Probe.Event("navigate", screen.ToString());
    }
    void ShowLayout(object? s, EventArgs e) => Show(0);
    void ShowRules(object? s, EventArgs e) => Show(1);
    void ShowThemes(object? s, EventArgs e) => Show(2);
    async void RunClicked(object? s, EventArgs e) => await RunMatrix();

    async Task RunMatrix()
    {
        if (running) return;
        running = true;
        var p = new Probe();
        int run = ++runs;
        Probe.Event("start", run.ToString());
        Summary.Text = $"Run {run}: checking…";
        try
        {
            // Fresh real XAML screens on each run prevent previous mutations masking failures.
            var host = (VerticalStackLayout)Scroller.Content;
            host.Clear();
            host.Add(LayoutScreen = new LayoutPanel());
            host.Add(RulesScreen = new RulesPanel());
            host.Add(ThemesScreen = new ThemesPanel());
            Show(0); await Task.Delay(200);
            await LayoutScreen.Verify(p);
            Show(1); await Task.Delay(200);
            await RulesScreen.Verify(p);
            Show(2); await Task.Delay(200);
            await ThemesScreen.Verify(p);
        }
        catch (Exception e)
        {
            p.Record("unhandled-matrix-exception", false, "no exception", e.ToString());
        }
        Summary.Text = $"Run {run}: {p.Passed} passed / {p.Failed} failed";
        Summary.TextColor = p.Failed == 0 ? Colors.Teal : Colors.Red;
        Probe.Event("complete", $"{run}|{p.Passed}|{p.Failed}");
        running = false;
        Show(0);
    }
}
