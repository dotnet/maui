using BenchmarkDotNet.Diagnosers;
using BenchmarkDotNet.Filters;
using BenchmarkDotNet.Reports;
using BenchmarkDotNet.Toolchains.InProcess.NoEmit;
using CoreFoundation;
using Foundation;

namespace Benchmarks.Apple;

// Runs the rebind suite once the window is visible, then exits. Configure with environment variables
// (prefix them with SIMCTL_CHILD_ for `xcrun simctl launch`):
//   REBIND_RUN     required; GUID in N format naming the run directory
//   REBIND_FILTER  optional scenario substring
//   REBIND_OUTPUT  optional output root (default: the app's Documents/rebind)
static class BenchmarkHost
{
	public static void StartWhenReady()
	{
		var run = Environment.GetEnvironmentVariable("REBIND_RUN");
		if (string.IsNullOrEmpty(run))
		{
			Console.WriteLine("REBIND: REBIND_RUN is not set; not running benchmarks.");
			return;
		}

		new Thread(() =>
		{
			var success = false;
			try
			{
				success = Run(run);
			}
			catch (Exception ex)
			{
				Console.WriteLine($"REBIND: error {ex}");
			}
			Console.WriteLine($"REBIND_RESULT benchmark={(success ? "passed" : "failed")}");
			Console.Out.Flush();
			Environment.Exit(success ? 0 : 1);
		})
		{ IsBackground = true, Name = "BenchmarkDotNet" }.Start();
	}

	public static void RunOnMainSync(Action action)
	{
		if (NSThread.IsMain)
			action();
		else
			DispatchQueue.MainQueue.DispatchSync(action);
	}

	// Waits until queued main-thread work, including the pending CoreAnimation commit, has run.
	public static void WaitForIdle()
	{
		for (var i = 0; i < 3; i++)
		{
			Thread.Sleep(50);
			RunOnMainSync(static () => { });
		}
	}

	// REBIND_PROFILE=<Scenario>:<Bind|BindLayoutAndCommit>:<batches> runs one scenario without BenchmarkDotNet,
	// for tracing allocations or CPU (e.g. with DOTNET_EnableEventPipe).
	static bool Profile(string spec)
	{
		var parts = spec.Split(':');
		var layout = parts.Length > 1 && parts[1] == nameof(RebindBenchmarks.BindLayoutAndCommit);
		var batches = parts.Length > 2 ? int.Parse(parts[2], System.Globalization.CultureInfo.InvariantCulture) : 1000;
		var benchmarks = new RebindBenchmarks { Scenario = parts[0] };
		if (layout)
			benchmarks.SetupLayout();
		else
			benchmarks.SetupBind();
		for (var i = 0; i < 50; i++)
			Invoke();
		var allocated = GC.GetTotalAllocatedBytes(true);
		var start = System.Diagnostics.Stopwatch.GetTimestamp();
		for (var i = 0; i < batches; i++)
			Invoke();
		var elapsed = System.Diagnostics.Stopwatch.GetElapsedTime(start);
		allocated = GC.GetTotalAllocatedBytes(true) - allocated;
		var rebinds = batches * 64.0;
		Console.WriteLine($"REBIND_PROFILE scenario={parts[0]} layout={layout} rebinds={rebinds} us_per_rebind={elapsed.TotalMicroseconds / rebinds:F2} bytes_per_rebind={allocated / rebinds:F1}");
		benchmarks.Cleanup();
		return true;

		void Invoke()
		{
			if (layout)
				benchmarks.BindLayoutAndCommit();
			else
				benchmarks.Bind();
		}
	}

	static bool Run(string run)
	{
		if (!Guid.TryParseExact(run, "N", out _))
			throw new ArgumentException("REBIND_RUN must be a GUID in N format.");

		for (var i = 0; i < 200; i++)
		{
			var ready = false;
			RunOnMainSync(() => ready = Microsoft.Maui.Controls.Application.Current is RebindApp { Page.Handler: not null });
			if (ready)
				break;
			Thread.Sleep(50);
		}
		WaitForIdle();

		if (Environment.GetEnvironmentVariable("REBIND_PROFILE") is { Length: > 0 } profile)
			return Profile(profile);

		var root = Environment.GetEnvironmentVariable("REBIND_OUTPUT");
		if (string.IsNullOrEmpty(root))
			root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "rebind");
		var output = Path.Combine(root, run);
		Directory.CreateDirectory(output);
		Console.WriteLine($"REBIND: output {output}");

		var config = ManualConfig.CreateMinimumViable()
			.AddJob(Job.ShortRun.WithToolchain(new InProcessNoEmitToolchain(TimeSpan.FromMinutes(60), logOutput: true))
				.WithUnrollFactor(1).WithInvocationCount(16).WithIterationCount(8).WithEvaluateOverhead(false))
			.AddDiagnoser(MemoryDiagnoser.Default)
			.AddExporter(MarkdownExporter.GitHub, BenchmarkDotNet.Exporters.Csv.CsvExporter.Default)
			.WithSummaryStyle(SummaryStyle.Default.WithSizeUnit(BenchmarkDotNet.Columns.SizeUnit.B).WithMaxParameterColumnWidth(32))
			.WithArtifactsPath(output)
			.WithOrderer(new DefaultOrderer(SummaryOrderPolicy.FastestToSlowest, MethodOrderPolicy.Alphabetical));
		var filter = Environment.GetEnvironmentVariable("REBIND_FILTER");
		if (!string.IsNullOrEmpty(filter))
			config.AddFilter(new SimpleFilter(benchmark => benchmark.Parameters.Items.Any(parameter =>
				parameter.Value is string scenario && scenario.Contains(filter, StringComparison.OrdinalIgnoreCase))));

		var summary = BenchmarkRunner.Run<RebindBenchmarks>(config);
		return summary.Reports.Length > 0 && summary.Reports.All(report => report.Success && report.ResultStatistics is not null
			&& report.GcStats.TotalOperations > 0);
	}
}
