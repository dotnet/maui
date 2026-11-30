namespace Maui.Controls.CollectionViewScrollBenchmark;

public partial class BenchmarkPage : ContentPage
{
	bool _started;

	public BenchmarkPage()
	{
		InitializeComponent();
		BindingContext = new FeedViewModel(BenchmarkOptions.Current.Items);
		Loaded += OnLoaded;
	}

	async void OnLoaded(object? sender, EventArgs e)
	{
		if (_started)
			return;
		_started = true;

		try
		{
			await new ScrollBenchmark(Feed, BenchmarkOptions.Current).RunAsync();
		}
		catch (Exception ex)
		{
			BenchmarkReport.Error(ex);
			ExitIfRequested(1);
			return;
		}

		ExitIfRequested(0);
	}

	// Android runs are stopped by the driver once it has read the results.
	static void ExitIfRequested(int exitCode)
	{
#if IOS || MACCATALYST
		if (BenchmarkOptions.Current.Exit)
			Environment.Exit(exitCode);
#endif
	}
}
