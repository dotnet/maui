using System.Diagnostics;

namespace Microsoft.Maui.Diagnostics;

/// <summary>
/// Instrumentation for the layout arrange phase of a view.
/// </summary>
readonly struct LayoutArrangeInstrumentation : IDiagnosticInstrumentation
{
	readonly IView _view;
	readonly IDiagnosticsManager _diagnostics;
	readonly Activity? _activity;

	internal LayoutArrangeInstrumentation(IView view, IDiagnosticsManager diagnostics)
	{
		_view = view;
		_diagnostics = diagnostics;
		_activity = diagnostics.StartDiagnosticActivity(view, "Arrange");
	}

	/// <summary>
	/// Disposes the instrumentation and stops the diagnostic activity.
	/// </summary>
	public void Dispose() =>
		_diagnostics.StopDiagnostics(_view, _activity, in this);

	/// <summary>
	/// Records the stopping of the instrumentation and publishes various metrics.
	/// </summary>
	/// <param name="diagnostics">The <see cref="IDiagnosticsManager"/> instance.</param>
	/// <param name="tagList">The tags associated with the instrumentation.</param>
	public void Stopped(IDiagnosticsManager diagnostics, in TagList tagList) =>
		diagnostics.GetMetrics<LayoutDiagnosticMetrics>()?.RecordArrange(_activity?.Duration, in tagList);

	/// <inheritdoc/>
	public bool IsEnabled(IDiagnosticsManager diagnostics) =>
		diagnostics.GetMetrics<LayoutDiagnosticMetrics>()?.IsArrangeEnabled == true;
}
