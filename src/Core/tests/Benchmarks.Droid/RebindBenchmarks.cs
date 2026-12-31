using System.Runtime.ExceptionServices;
using Android.Graphics;
using Android.OS;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using AView = Android.Views.View;
using MauiApplication = Microsoft.Maui.Controls.Application;
using View = Microsoft.Maui.Controls.View;

namespace Benchmarks.Droid;

[MemoryDiagnoser]
public class RebindBenchmarks
{
	const int RebindsPerBatch = 64;
	const double Width = 360;
	const double MaxHeight = 240;

	MainInstrumentation _instrumentation = null!;
	ContentPage _page = null!;
	RebindItem[] _items = null!;
	View _row = null!;
	AView _nativeRow = null!;
	Action _bindBatch = null!;
	Action _layoutBatch = null!;
	Handler _uiHandler = null!;
	ManualResetEventSlim _batchDone = null!;
	ExceptionDispatchInfo? _batchError;
	Bitmap? _bitmap;
	Canvas? _canvas;
	int _current;

	public IEnumerable<string> Scenarios => RebindTemplates.Scenarios;

	[ParamsSource(nameof(Scenarios))]
	public string Scenario { get; set; } = null!;

	[GlobalSetup(Target = nameof(Bind))]
	public void SetupBind() => Setup(layout: false);

	[GlobalSetup(Target = nameof(BindLayoutAndDraw))]
	public void SetupLayout() => Setup(layout: true);

	void Setup(bool layout)
	{
		_instrumentation = MainInstrumentation.Instance!;
		_batchDone = new();
		// A synchronous message would wait for Android's traversal barrier after each batch.
		_uiHandler = OperatingSystem.IsAndroidVersionAtLeast(28)
			? Handler.CreateAsync(Looper.MainLooper!)
			: new Handler(Looper.MainLooper!);
		_bindBatch = WrapBatch(RebindBatch);
		_layoutBatch = WrapBatch(RebindLayoutBatch);
		_instrumentation.RunOnMainSync(() =>
		{
			_page = ((RebindApp)MauiApplication.Current!).Page;
			_items = [new(false), new(true)];
			_row = RebindTemplates.Create(Scenario);
			_row.BindingContext = _items[0];
			_page.Content = _row;
			var handler = _row.Handler;
			_nativeRow = (handler?.ContainerView ?? handler?.PlatformView) as AView
				?? throw new InvalidOperationException($"{Scenario} has no Android platform view.");

			if (layout)
			{
				var density = _nativeRow.Resources!.DisplayMetrics!.Density;
				var width = (int)Math.Ceiling(Width * density);
				var height = (int)Math.Ceiling(MaxHeight * density);
				_bitmap = Bitmap.CreateBitmap(width, height, Bitmap.Config.Argb8888!);
				_canvas = new Canvas(_bitmap);
			}
		});
		_instrumentation.WaitForIdleSync();
		_instrumentation.RunOnMainSync(() =>
		{
			if (!_nativeRow.IsAttachedToWindow)
				throw new InvalidOperationException($"{Scenario} was not attached to the activity window.");
		});
	}

	[GlobalCleanup]
	public void Cleanup()
	{
		_instrumentation.RunOnMainSync(() =>
		{
			_page.Content = null;
			_row.DisconnectHandlers();
			_canvas?.Dispose();
			_bitmap?.Dispose();
		});
		_uiHandler.Dispose();
		_batchDone.Dispose();
	}

	// Dispatch once per batch: dispatch and its allocations are amortized, not subtracted.
	[Benchmark(OperationsPerInvoke = RebindsPerBatch)]
	public void Bind() => Dispatch(_bindBatch);

	[Benchmark(OperationsPerInvoke = RebindsPerBatch)]
	public void BindLayoutAndDraw() => Dispatch(_layoutBatch);

	void Dispatch(Action batch)
	{
		_batchDone.Reset();
		if (!_uiHandler.Post(batch))
			throw new InvalidOperationException("The Android main looper did not accept the rebind batch.");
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
			_nativeRow.ForceLayout();
			var desired = view.Measure(Width, MaxHeight);
			view.Arrange(new(0, 0, Width, Math.Min(desired.Height, MaxHeight)));
			_nativeRow.Draw(_canvas!);
		}
	}
}
