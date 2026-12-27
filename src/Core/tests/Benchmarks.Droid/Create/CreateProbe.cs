using System.Diagnostics;
using System.Globalization;
using System.Text;
using Android.Graphics;
using Android.Views;
using AndroidX.RecyclerView.Widget;
using Java.Interop;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Handlers.Items;
using Microsoft.Maui.Platform;
using AView = Android.Views.View;
using View = Microsoft.Maui.Controls.View;

namespace Benchmarks.Droid;

/// <summary>
/// Times each item creation stage separately, without BenchmarkDotNet, and counts what BenchmarkDotNet can't:
/// Java heap bytes, JNI global references and native views per item. The first item of a scenario in a fresh process
/// is reported separately as the cold cost, which includes JIT compilation and type loading.
/// </summary>
sealed class CreateProbe
{
	static readonly string[] StageNames = ["Inflate", "Bind", "Handler", "Attach", "Measure+Arrange", "Draw"];
	static readonly string[] HolderStageNames = ["CreateViewHolder", "BindViewHolder", "Attach", "Measure+Layout", "Draw"];

	readonly IMauiContext _mauiContext;
	readonly CreateHost _host;
	readonly Canvas _canvas;
	readonly StringBuilder _csv;

	public CreateProbe(IMauiContext mauiContext, CreateHost host, Canvas canvas, StringBuilder csv)
	{
		_mauiContext = mauiContext;
		_host = host;
		_canvas = canvas;
		_csv = csv;
	}

	public static string Header => "scenario,path,stage,phase,items,us_per_item,managed_bytes_per_item,java_bytes_per_item,grefs_per_item,native_views_per_item";

	static long JavaBytes() =>
		long.TryParse(Android.OS.Debug.GetRuntimeStat("art.gc.bytes-allocated"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var bytes) ? bytes : 0;

	static int Grefs() => JniEnvironment.Runtime.GlobalReferenceCount;

	readonly struct Sample(long ticks, long managed, long java, int grefs)
	{
		public readonly long Ticks = ticks, Managed = managed, Java = java;
		public readonly int Grefs = grefs;

		public static Sample Now() => new(Stopwatch.GetTimestamp(), GC.GetAllocatedBytesForCurrentThread(), JavaBytes(), Grefs());
	}

	sealed class Totals(int stages)
	{
		public readonly double[] Us = new double[stages];
		public readonly long[] Managed = new long[stages], Java = new long[stages], Grefs = new long[stages];
		public long Views;

		public void Add(int stage, in Sample before, in Sample after)
		{
			Us[stage] += Stopwatch.GetElapsedTime(before.Ticks, after.Ticks).TotalMicroseconds;
			Managed[stage] += after.Managed - before.Managed;
			Java[stage] += after.Java - before.Java;
			Grefs[stage] += after.Grefs - before.Grefs;
		}
	}

	Sample _overhead;

	/// <summary>Measures the cost of taking a sample, which <see cref="Report"/> subtracts from every stage.</summary>
	public void Calibrate()
	{
		const int Count = 256;
		var totals = new Totals(1);
		for (var i = 0; i < Count; i++)
		{
			var before = Sample.Now();
			var after = Sample.Now();
			totals.Add(0, before, after);
		}
		_overhead = new((long)(totals.Us[0] / Count * Stopwatch.Frequency / 1_000_000), totals.Managed[0] / Count, totals.Java[0] / Count, 0);
		Log.Info("MAUI", $"create-probe sample overhead: {totals.Us[0] / Count:F2} us, {totals.Managed[0] / Count} managed B, {totals.Java[0] / Count} Java B");
	}

	public void Run(string scenario, int warmItems)
	{
		var template = CreateScenarios.Template(scenario);
		var items = CreateScenarios.Items(scenario, 64);

		// Cold: the first item of this scenario in the process.
		var created = new List<View>();
		var cold = new Totals(StageNames.Length);
		CreateDirect(template, items[0], cold, created);
		Report(scenario, "direct", "cold", 1, cold, StageNames);

		var warm = new Totals(StageNames.Length);
		for (var i = 0; i < warmItems; i++)
			CreateDirect(template, items[(i + 1) & 63], warm, created);
		Report(scenario, "direct", "warm", warmItems, warm, StageNames);
		Release(created, null, null);

		// The CollectionView adapter path, after the direct path warmed up the template.
		var collectionView = new CollectionView
		{
			ItemTemplate = template,
			ItemsSource = items,
			BindingContext = new CreateHostModel(),
			SelectionMode = SelectionMode.Single,
		};
		var recyclerView = (RecyclerView)collectionView.ToPlatform(_mauiContext);
		var adapter = recyclerView.GetAdapter()!;
		var viewType = adapter.GetItemViewType(0);
		var holders = new List<RecyclerView.ViewHolder>();
		var holderCold = new Totals(HolderStageNames.Length);
		CreateHolder(adapter, recyclerView, viewType, 0, holderCold, holders);
		Report(scenario, "holder", "cold", 1, holderCold, HolderStageNames);
		Android.Util.Log.Info("MAUI", $"create-probe: {scenario} scrollbars: RecyclerView {recyclerView.VerticalScrollBarEnabled}/{recyclerView.HorizontalScrollBarEnabled}, item view {holders[0].ItemView.VerticalScrollBarEnabled}/{holders[0].ItemView.HorizontalScrollBarEnabled}");
		var holderWarm = new Totals(HolderStageNames.Length);
		for (var i = 0; i < warmItems; i++)
			CreateHolder(adapter, recyclerView, viewType, (i + 1) & 63, holderWarm, holders);
		Report(scenario, "holder", "warm", warmItems, holderWarm, HolderStageNames);
		Release(created, holders, collectionView);
		collectionView.DisconnectHandlers();
	}

	/// <summary>Creates warm items with the mapper profile enabled, after <see cref="Run"/> warmed up the scenario.</summary>
	public void Profile(string scenario, int items, MapperProfile profile, StringBuilder csv)
	{
		var template = CreateScenarios.Template(scenario);
		var data = CreateScenarios.Items(scenario, 64);
		var created = new List<View>();
		var totals = new Totals(StageNames.Length);
		profile.Enabled = true;
		for (var i = 0; i < items; i++)
			CreateDirect(template, data[i & 63], totals, created);
		profile.Enabled = false;
		profile.Write(csv, scenario, items);
		Release(created, null, null);
	}

	void CreateDirect(DataTemplate template, object item, Totals totals, List<View> created)
	{
		var s0 = Sample.Now();
		var view = (View)template.CreateContent();
		var s1 = Sample.Now();
		view.BindingContext = item;
		var s2 = Sample.Now();
		view.ToHandler(_mauiContext);
		var native = CreateScenarios.NativeView(view);
		var s3 = Sample.Now();
		_host.AddView(native);
		var s4 = Sample.Now();
		IView measured = view;
		var desired = measured.Measure(CreateScenarios.Width, double.PositiveInfinity);
		measured.Arrange(new(0, 0, CreateScenarios.Width, Math.Min(desired.Height, CreateScenarios.MaxHeight)));
		var s5 = Sample.Now();
		native.Draw(_canvas);
		var s6 = Sample.Now();
		totals.Add(0, s0, s1);
		totals.Add(1, s1, s2);
		totals.Add(2, s2, s3);
		totals.Add(3, s3, s4);
		totals.Add(4, s4, s5);
		totals.Add(5, s5, s6);
		totals.Views += CreateScenarios.CountViews(native);
		created.Add(view);
	}

	void CreateHolder(RecyclerView.Adapter adapter, RecyclerView recyclerView, int viewType, int position, Totals totals,
		List<RecyclerView.ViewHolder> holders)
	{
		var density = _host.Resources!.DisplayMetrics!.Density;
		var widthSpec = AView.MeasureSpec.MakeMeasureSpec((int)(CreateScenarios.Width * density), MeasureSpecMode.Exactly);
		var heightSpec = AView.MeasureSpec.MakeMeasureSpec(0, MeasureSpecMode.Unspecified);
		var s0 = Sample.Now();
		var holder = (RecyclerView.ViewHolder)adapter.CreateViewHolder(recyclerView, viewType);
		var s1 = Sample.Now();
		adapter.BindViewHolder(holder, position);
		var s2 = Sample.Now();
		var itemView = holder.ItemView;
		_host.AddView(itemView);
		var s3 = Sample.Now();
		itemView.Measure(widthSpec, heightSpec);
		itemView.Layout(0, 0, itemView.MeasuredWidth, itemView.MeasuredHeight);
		var s4 = Sample.Now();
		itemView.Draw(_canvas);
		var s5 = Sample.Now();
		totals.Add(0, s0, s1);
		totals.Add(1, s1, s2);
		totals.Add(2, s2, s3);
		totals.Add(3, s3, s4);
		totals.Add(4, s4, s5);
		totals.Views += CreateScenarios.CountViews(itemView);
		holders.Add(holder);
	}

	void Release(List<View> created, List<RecyclerView.ViewHolder>? holders, CollectionView? collectionView)
	{
		_host.RemoveAllViews();
		foreach (var view in created)
			view.DisconnectHandlers();
		created.Clear();
		if (holders is not null)
		{
			foreach (var holder in holders)
			{
				if (holder is TemplatedItemViewHolder templated)
				{
					templated.Recycle(collectionView!);
					templated.View?.DisconnectHandlers();
				}
			}
			holders.Clear();
		}
		GC.Collect();
		GC.WaitForPendingFinalizers();
		GC.Collect();
	}

	double OverheadUs => _overhead.Ticks * 1_000_000.0 / Stopwatch.Frequency;

	void Report(string scenario, string path, string phase, int count, Totals totals, string[] stages)
	{
		for (var i = 0; i < stages.Length; i++)
		{
			_csv.Append(CultureInfo.InvariantCulture,
				$"{scenario},{path},{stages[i]},{phase},{count},{totals.Us[i] / count - OverheadUs:F1},{(double)totals.Managed[i] / count - _overhead.Managed:F0},{(double)totals.Java[i] / count - _overhead.Java:F0},{(double)totals.Grefs[i] / count:F2},{(i == 0 ? (double)totals.Views / count : 0):F1}\n");
		}
		Log.Info("MAUI", $"create-probe {scenario} {path} {phase}: {totals.Us.Sum() / count - stages.Length * OverheadUs:F1} us/item");
	}
}
