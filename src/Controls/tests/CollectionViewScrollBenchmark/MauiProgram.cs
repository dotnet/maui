namespace Maui.Controls.CollectionViewScrollBenchmark;

public static class MauiProgram
{
	public static MauiApp CreateMauiApp() =>
		MauiApp
			.CreateBuilder()
			.UseMauiApp<App>()
			.Build();
}

public sealed class App : Application
{
	protected override Window CreateWindow(IActivationState? activationState)
	{
		var window = new Window(new BenchmarkPage());
#if MACCATALYST
		// A fixed window size keeps the number of visible rows, and so the work per frame, the same between runs.
		window.Width = window.MinimumWidth = window.MaximumWidth = 420;
		window.Height = window.MinimumHeight = window.MaximumHeight = 860;
#endif
		return window;
	}
}
