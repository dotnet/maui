using System.Runtime.ExceptionServices;
using Android.Graphics;
using Android.OS;
using Android.Views;
using AndroidX.RecyclerView.Widget;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Handlers.Items;
using Microsoft.Maui.Platform;
using AView = Android.Views.View;
using View = Microsoft.Maui.Controls.View;

namespace Benchmarks.Droid;

/// <summary>
/// Measures creating new list items rather than rebinding existing ones. Each benchmark method runs one more
/// stage than the previous one, so the difference between two methods is the cost of a stage:
/// <list type="bullet">
/// <item><c>Inflate</c>: <c>DataTemplate.CreateContent</c>, XAML source-generated code for XAML scenarios.</item>
/// <item><c>Bind</c>: also sets the binding context.</item>
/// <item><c>Handler</c>: also creates the handlers and native views (Java peers, mapper updates).</item>
/// <item><c>Attach</c>: also adds the native view to an attached window.</item>
/// <item><c>Layout</c>: also measures, arranges and draws the item into a software canvas.</item>
/// <item><c>Holder</c>: the CollectionView adapter path: <c>OnCreateViewHolder</c>, <c>OnBindViewHolder</c> (which inflates,
/// binds, creates handlers and the <see cref="ItemContentView"/>), attaching, and measure, layout and draw of the item view.</item>
/// </list>
/// </summary>
[MemoryDiagnoser]
public class CreateBenchmarks
{
	const int ItemsPerBatch = 16;

	MainInstrumentation _instrumentation = null!;
	IMauiContext _mauiContext = null!;
	CreateHost _host = null!;
	DataTemplate _template = null!;
	object[] _items = null!;
	readonly List<View> _created = new();
	readonly List<RecyclerView.ViewHolder> _holders = new();
	CollectionView? _collectionView;
	RecyclerView? _recyclerView;
	RecyclerView.Adapter? _adapter;
	int _viewType;
	int _next;
	Android.OS.Handler _uiHandler = null!;
	ManualResetEventSlim _batchDone = null!;
	ExceptionDispatchInfo? _batchError;
	Bitmap _bitmap = null!;
	Canvas _canvas = null!;
	Action _inflate = null!, _bind = null!, _handler = null!, _attach = null!, _layout = null!, _holder = null!;

	public IEnumerable<string> Scenarios => CreateScenarios.All;

	[ParamsSource(nameof(Scenarios))]
	public string Scenario { get; set; } = null!;

	[GlobalSetup]
	public void Setup()
	{
		_instrumentation = MainInstrumentation.Instance!;
		_batchDone = new();
		_uiHandler = OperatingSystem.IsAndroidVersionAtLeast(28)
			? Android.OS.Handler.CreateAsync(Looper.MainLooper!)
			: new Android.OS.Handler(Looper.MainLooper!);
		_inflate = Wrap(() => Batch(CreateStage.Inflate));
		_bind = Wrap(() => Batch(CreateStage.Bind));
		_handler = Wrap(() => Batch(CreateStage.Handler));
		_attach = Wrap(() => Batch(CreateStage.Attach));
		_layout = Wrap(() => Batch(CreateStage.Layout));
		_holder = Wrap(HolderBatch);
		_instrumentation.RunOnMainSync(() =>
		{
			var page = ((RebindApp)Microsoft.Maui.Controls.Application.Current!).Page;
			page.Content = null;
			_mauiContext = page.Handler!.MauiContext!;
			var activity = (Android.App.Activity)_mauiContext.Context!;
			_host = new CreateHost(activity);
			activity.AddContentView(_host, new ViewGroup.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent));
			CreateScenarios.ApplySampleResources();
			_template = CreateScenarios.Template(Scenario);
			_items = CreateScenarios.Items(Scenario, 64);

			var density = activity.Resources!.DisplayMetrics!.Density;
			_bitmap = Bitmap.CreateBitmap((int)Math.Ceiling(CreateScenarios.Width * density),
				(int)Math.Ceiling(CreateScenarios.MaxHeight * density), Bitmap.Config.Argb8888!);
			_canvas = new Canvas(_bitmap);

			_collectionView = new CollectionView
			{
				ItemTemplate = _template,
				ItemsSource = _items,
				BindingContext = new CreateHostModel(),
				SelectionMode = SelectionMode.Single,
			};
			_recyclerView = (RecyclerView)_collectionView.ToPlatform(_mauiContext);
			_adapter = _recyclerView.GetAdapter() ?? throw new InvalidOperationException("The CollectionView has no adapter.");
			_viewType = _adapter.GetItemViewType(0);
		});
		_instrumentation.WaitForIdleSync();
		_instrumentation.RunOnMainSync(() =>
		{
			if (!_host.IsAttachedToWindow)
				throw new InvalidOperationException("The item host was not attached to the activity window.");
			_host.PassLayoutRequests = false;
		});
	}

	[IterationCleanup]
	public void IterationCleanup()
	{
		_instrumentation.RunOnMainSync(Release);
		// Collect the released items' peers outside the measurement, so global references don't accumulate.
		GC.Collect();
		GC.WaitForPendingFinalizers();
		GC.Collect();
	}

	[GlobalCleanup]
	public void Cleanup()
	{
		_instrumentation.RunOnMainSync(() =>
		{
			Release();
			_collectionView?.DisconnectHandlers();
			((ViewGroup?)_host.Parent)?.RemoveView(_host);
			CreateScenarios.RemoveSampleResources();
			_canvas.Dispose();
			_bitmap.Dispose();
		});
		_uiHandler.Dispose();
		_batchDone.Dispose();
	}

	void Release()
	{
		_host.RemoveAllViews();
		foreach (var view in _created)
			view.DisconnectHandlers();
		_created.Clear();
		foreach (var holder in _holders)
		{
			if (holder is TemplatedItemViewHolder templated)
			{
				templated.Recycle(_collectionView!);
				templated.View?.DisconnectHandlers();
			}
		}
		_holders.Clear();
	}

	[Benchmark(OperationsPerInvoke = ItemsPerBatch)]
	public void Inflate() => Dispatch(_inflate);

	[Benchmark(OperationsPerInvoke = ItemsPerBatch)]
	public void Bind() => Dispatch(_bind);

	[Benchmark(OperationsPerInvoke = ItemsPerBatch)]
	public void Handler() => Dispatch(_handler);

	[Benchmark(OperationsPerInvoke = ItemsPerBatch)]
	public void Attach() => Dispatch(_attach);

	[Benchmark(OperationsPerInvoke = ItemsPerBatch)]
	public void Layout() => Dispatch(_layout);

	[Benchmark(OperationsPerInvoke = ItemsPerBatch)]
	public void Holder() => Dispatch(_holder);

	void Dispatch(Action batch)
	{
		_batchDone.Reset();
		if (!_uiHandler.Post(batch))
			throw new InvalidOperationException("The Android main looper did not accept the batch.");
		_batchDone.Wait();
		_batchError?.Throw();
	}

	Action Wrap(Action batch) => () =>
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
	};

	void Batch(CreateStage stage)
	{
		for (var i = 0; i < ItemsPerBatch; i++)
		{
			var view = (View)_template.CreateContent();
			_created.Add(view);
			if (stage == CreateStage.Inflate)
				continue;

			view.BindingContext = _items[_next++ & 63];
			if (stage == CreateStage.Bind)
				continue;

			view.ToHandler(_mauiContext);
			var native = CreateScenarios.NativeView(view);
			if (stage == CreateStage.Handler)
				continue;

			_host.AddView(native);
			if (stage == CreateStage.Attach)
				continue;

			IView item = view;
			var desired = item.Measure(CreateScenarios.Width, double.PositiveInfinity);
			item.Arrange(new(0, 0, CreateScenarios.Width, Math.Min(desired.Height, CreateScenarios.MaxHeight)));
			native.Draw(_canvas);
		}
	}

	void HolderBatch()
	{
		var density = _host.Resources!.DisplayMetrics!.Density;
		var widthSpec = AView.MeasureSpec.MakeMeasureSpec((int)(CreateScenarios.Width * density), MeasureSpecMode.Exactly);
		var heightSpec = AView.MeasureSpec.MakeMeasureSpec(0, MeasureSpecMode.Unspecified);
		for (var i = 0; i < ItemsPerBatch; i++)
		{
			var holder = (RecyclerView.ViewHolder)_adapter!.CreateViewHolder(_recyclerView!, _viewType);
			_holders.Add(holder);
			_adapter.BindViewHolder(holder, _next++ & 63);
			var itemView = holder.ItemView;
			_host.AddView(itemView);
			itemView.Measure(widthSpec, heightSpec);
			itemView.Layout(0, 0, itemView.MeasuredWidth, itemView.MeasuredHeight);
			itemView.Draw(_canvas);
		}
	}
}

enum CreateStage
{
	Inflate,
	Bind,
	Handler,
	Attach,
	Layout,
}
