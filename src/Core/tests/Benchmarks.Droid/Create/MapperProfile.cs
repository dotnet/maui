using System.Diagnostics;
using System.Globalization;
using System.Text;
using Activity = System.Diagnostics.Activity;

namespace Benchmarks.Droid;

/// <summary>
/// Aggregates the exclusive time of handler activities (<c>SetVirtualView</c>, <c>UpdateProperties</c> and one
/// <c>MapProperty</c> per mapped key) by handler type and property. Requires a build with
/// <c>-p:MauiEnableHandlerInstrumentation=true</c>; the activities themselves add overhead, so use the result
/// to rank mapper keys, not as absolute costs.
/// </summary>
sealed class MapperProfile : IDisposable
{
	readonly ActivityListener _listener;
	readonly Dictionary<string, (int Count, double ExclusiveUs)> _totals = new();
	readonly Dictionary<Activity, double> _childUs = new();
	bool _enabled;

	public MapperProfile()
	{
		_listener = new ActivityListener
		{
			ShouldListenTo = static source => source.Name == "Microsoft.Maui",
			Sample = (ref ActivityCreationOptions<ActivityContext> _) =>
				_enabled ? ActivitySamplingResult.AllDataAndRecorded : ActivitySamplingResult.None,
			ActivityStopped = OnStopped,
		};
		ActivitySource.AddActivityListener(_listener);
	}

	public bool Enabled
	{
		get => _enabled;
		set => _enabled = value;
	}

	void OnStopped(Activity activity)
	{
		var us = activity.Duration.TotalMicroseconds;
		_childUs.Remove(activity, out var children);
		if (activity.Parent is { } parent)
			_childUs[parent] = _childUs.GetValueOrDefault(parent) + us;

		var handler = activity.GetTagItem("handler.type") as string ?? "?";
		handler = handler[(handler.LastIndexOf('.', StringComparison.Ordinal) + 1)..];
		var key = activity.GetTagItem("mapper.property") is string property
			? $"{handler},{activity.OperationName},{property}"
			: $"{handler},{activity.OperationName},";
		var (count, exclusive) = _totals.GetValueOrDefault(key);
		_totals[key] = (count + 1, exclusive + us - children);
	}

	public void Write(StringBuilder csv, string scenario, int items)
	{
		foreach (var (key, (count, exclusive)) in _totals.OrderByDescending(static pair => pair.Value.ExclusiveUs))
			csv.Append(CultureInfo.InvariantCulture, $"{scenario},{key},{(double)count / items:F2},{exclusive / items:F2}\n");
		_totals.Clear();
		_childUs.Clear();
	}

	public void Dispose() => _listener.Dispose();
}
