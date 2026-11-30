using System.Diagnostics.Tracing;

namespace Maui.Controls.CollectionViewScrollBenchmark;

/// <summary>
/// Marks the passes in traces (dotnet-trace, EventPipe), so that a trace can be cut to the warm passes. The events are
/// only written when a session listens to this provider and the app is built with EventSourceSupport=true.
/// </summary>
[EventSource(Name = "Maui-CollectionViewScrollBenchmark")]
sealed class BenchmarkEventSource : EventSource
{
	public static readonly BenchmarkEventSource Log = new();

	/// <param name="kind">0 cold, 1 warm-up, 2 warm.</param>
	[Event(1, Level = EventLevel.Informational)]
	public void PassStart(int pass, int kind) => WriteEvent(1, pass, kind);

	/// <param name="rows">Rows bound during the pass.</param>
	[Event(2, Level = EventLevel.Informational)]
	public void PassStop(int pass, int rows) => WriteEvent(2, pass, rows);
}
