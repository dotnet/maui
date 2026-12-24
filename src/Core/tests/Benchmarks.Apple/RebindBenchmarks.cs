using System.Runtime.ExceptionServices;
using Benchmarks.Droid;
using CoreAnimation;
using CoreFoundation;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using UIKit;
using MauiApplication = Microsoft.Maui.Controls.Application;
using View = Microsoft.Maui.Controls.View;

namespace Benchmarks.Apple;

[MemoryDiagnoser]
public class RebindBenchmarks
{
	const int RebindsPerBatch = 64;
	const double Width = 360;
	const double MaxHeight = 240;

	ContentPage _page = null!;
	RebindItem[] _items = null!;
	View _row = null!;
	UIView _nativeRow = null!;
	readonly SemaphoreSlim _batchStart = new(0);
	readonly SemaphoreSlim _batchDone = new(0);
	readonly ManualResetEventSlim _loopEntered = new();
	readonly ManualResetEventSlim _loopExited = new(true);
	Action? _batch;
	ExceptionDispatchInfo? _batchError;
	int _current;

	public IEnumerable<string> Scenarios => RebindTemplates.Scenarios;

	[ParamsSource(nameof(Scenarios))]
	public string Scenario { get; set; } = null!;

	[GlobalSetup(Target = nameof(Bind))]
	public void SetupBind() => Setup();

	[GlobalSetup(Target = nameof(BindLayoutAndCommit))]
	public void SetupLayout() => Setup();

	void Setup()
	{
		BenchmarkHost.RunOnMainSync(() =>
		{
			_page = ((RebindApp)MauiApplication.Current!).Page;
			_items = [new(false), new(true)];
			_row = RebindTemplates.Create(Scenario);
			_row.BindingContext = _items[0];
			// Pin the row to the size the layout benchmark arranges it at. As the page's direct content it
			// would be laid out to the whole window whenever UIKit lays out the page, so its frame (and any
			// layer drawn to its bounds) would alternate between the two sizes.
			_page.Content = new ContentView
			{
				Content = _row,
				WidthRequest = Width,
				MaximumHeightRequest = MaxHeight,
				HorizontalOptions = LayoutOptions.Start,
				VerticalOptions = LayoutOptions.Start,
			};
			var handler = _row.Handler;
			_nativeRow = (handler?.ContainerView ?? handler?.PlatformView) as UIView
				?? throw new InvalidOperationException($"{Scenario} has no UIKit platform view.");

		});
		BenchmarkHost.WaitForIdle();
		BenchmarkHost.RunOnMainSync(() =>
		{
			if (_nativeRow.Window is null)
				throw new InvalidOperationException($"{Scenario} was not attached to the window.");
		});
	}

	[GlobalCleanup]
	public void Cleanup()
	{
		BenchmarkHost.RunOnMainSync(() =>
		{
			var host = (ContentView)_page.Content;
			_page.Content = null;
			host.Content = null;
			host.DisconnectHandlers();
			_row.DisconnectHandlers();
		});
	}

	// The main thread stays inside one block for a whole iteration and runs the batches handed to it.
	// Returning to the run loop between batches would let UIKit's end-of-iteration CoreAnimation commit
	// lay out the page, and that layout would be charged to whichever batch the benchmark thread starts
	// next. The commit runs between iterations instead, outside the measured invocations.
	[IterationSetup(Target = nameof(Bind))]
	public void StartBindIteration() => StartIteration(RebindBatch);

	[IterationSetup(Target = nameof(BindLayoutAndCommit))]
	public void StartLayoutIteration() => StartIteration(RebindLayoutBatch);

	[IterationCleanup]
	public void StopIteration()
	{
		_batch = null;
		_batchStart.Release();
		_loopExited.Wait();
	}

	void StartIteration(Action batch)
	{
		BenchmarkHost.WaitForIdle();
		_batch = batch;
		_loopEntered.Reset();
		_loopExited.Reset();
		DispatchQueue.MainQueue.DispatchAsync(RunBatches);
		_loopEntered.Wait();
	}

	// Dispatch once per batch: the handoff and its allocations are amortized, not subtracted.
	[Benchmark(OperationsPerInvoke = RebindsPerBatch)]
	public void Bind() => RunBatch();

	[Benchmark(OperationsPerInvoke = RebindsPerBatch)]
	public void BindLayoutAndCommit() => RunBatch();

	void RunBatch()
	{
		_batchStart.Release();
		_batchDone.Wait();
		if (_batchError is { } error)
		{
			// BenchmarkDotNet skips IterationCleanup when the benchmark throws, but still runs GlobalCleanup,
			// which needs the main thread. The loop has exited after an error; wait for it before rethrowing.
			_batchError = null;
			_loopExited.Wait();
			error.Throw();
		}
	}

	void RunBatches()
	{
		_loopEntered.Set();
		try
		{
			while (true)
			{
				_batchStart.Wait();
				if (_batch is not { } batch)
					return;
				try
				{
					batch();
				}
				catch (Exception error)
				{
					_batchError = ExceptionDispatchInfo.Capture(error);
					return;
				}
				finally
				{
					_batchDone.Release();
				}
			}
		}
		finally
		{
			_loopExited.Set();
		}
	}

	void RebindBatch()
	{
		for (var i = 0; i < RebindsPerBatch; i++)
			_row.BindingContext = _items[_current ^= 1];
	}

	void RebindLayoutBatch()
	{
		IView view = _row;
		for (var i = 0; i < RebindsPerBatch; i++)
		{
			_row.BindingContext = _items[_current ^= 1];
			var desired = view.Measure(Width, MaxHeight);
			view.Arrange(new(0, 0, Width, Math.Min(desired.Height, MaxHeight)));
			_nativeRow.SetNeedsLayout();
			_nativeRow.LayoutIfNeeded();
			// Commits the layer changes to the render server, as the run loop does once per frame.
			// Rasterizing with RenderInContext instead would mostly measure CPU gradient and shadow drawing.
			CATransaction.Flush();
		}
	}
}
