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
	Action _bindBatch = null!;
	Action _layoutBatch = null!;
	ManualResetEventSlim _batchDone = null!;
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
		_batchDone = new();
		_bindBatch = WrapBatch(RebindBatch);
		_layoutBatch = WrapBatch(RebindLayoutBatch);
		BenchmarkHost.RunOnMainSync(() =>
		{
			_page = ((RebindApp)MauiApplication.Current!).Page;
			_items = [new(false), new(true)];
			_row = RebindTemplates.Create(Scenario);
			_row.BindingContext = _items[0];
			_page.Content = _row;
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
			_page.Content = null;
			_row.DisconnectHandlers();
		});
		_batchDone.Dispose();
	}

	// Dispatch once per batch: dispatch and its allocations are amortized, not subtracted.
	[Benchmark(OperationsPerInvoke = RebindsPerBatch)]
	public void Bind() => Dispatch(_bindBatch);

	[Benchmark(OperationsPerInvoke = RebindsPerBatch)]
	public void BindLayoutAndCommit() => Dispatch(_layoutBatch);

	void Dispatch(Action batch)
	{
		_batchDone.Reset();
		DispatchQueue.MainQueue.DispatchAsync(batch);
		_batchDone.Wait();
		_batchError?.Throw();
	}

	Action WrapBatch(Action batch) => () => RunBatch(batch);

	void RunBatch(Action batch)
	{
		try
		{
			batch();
		}
		catch (Exception error)
		{
			_batchError = ExceptionDispatchInfo.Capture(error);
		}
		finally
		{
			_batchDone.Set();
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
