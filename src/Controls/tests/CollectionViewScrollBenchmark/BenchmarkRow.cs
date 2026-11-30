using System.Diagnostics;
using System.Runtime.CompilerServices;

namespace Maui.Controls.CollectionViewScrollBenchmark;

/// <summary>
/// The root of the item template. It times every change of its binding context, in elapsed time and in the UI
/// thread's CPU time: from the moment the new context arrives until the bindings of the whole row (its own and its
/// children's) have been applied, including the platform view updates they trigger. Rows are bound on the UI thread,
/// so the counters need no synchronization.
/// </summary>
public sealed class BenchmarkRow : Grid
{
	long _bindStart;
	long _bindStartCpu;
	bool _hadContext;

	public BenchmarkRow() => BindProbe.RowsCreated++;

	protected override void OnPropertyChanging([CallerMemberName] string? propertyName = null)
	{
		if (propertyName == nameof(BindingContext))
		{
			_hadContext = BindingContext is not null;
			_bindStartCpu = ThreadCpuTime.Nanoseconds;
			_bindStart = Stopwatch.GetTimestamp();
		}

		base.OnPropertyChanging(propertyName);
	}

	protected override void OnBindingContextChanged()
	{
		base.OnBindingContextChanged();

		if (_bindStart == 0)
			return;

		var elapsed = Stopwatch.GetTimestamp() - _bindStart;
		var cpu = ThreadCpuTime.Nanoseconds - _bindStartCpu;
		_bindStart = 0;

		if (BindingContext is null)
			return;

		if (_hadContext)
		{
			BindProbe.Rebinds++;
			BindProbe.RebindTicks += elapsed;
			BindProbe.RebindCpuNanoseconds += cpu;
		}
		else
		{
			BindProbe.FirstBinds++;
			BindProbe.FirstBindTicks += elapsed;
		}
	}
}

static class BindProbe
{
	/// <summary>Rows whose binding context moved from one item to another, which is what recycling does.</summary>
	public static long Rebinds;
	public static long RebindTicks;
	public static long RebindCpuNanoseconds;

	/// <summary>Rows that got their first item, which happens once per row view.</summary>
	public static long FirstBinds;
	public static long FirstBindTicks;

	public static long RowsCreated;
}
