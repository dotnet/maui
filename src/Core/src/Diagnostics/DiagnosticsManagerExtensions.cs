using System.Diagnostics;
using System.Diagnostics.Metrics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Maui.Hosting;

namespace Microsoft.Maui.Diagnostics;

internal static class DiagnosticsManagerExtensions
{
	public static MauiAppBuilder ConfigureMauiDiagnostics(this MauiAppBuilder builder)
	{
		if (!RuntimeFeature.IsMeterSupported)
		{
			return builder;
		}

		builder.Services.TryAddEnumerable(ServiceDescriptor.Singleton<IDiagnosticTagger, ViewDiagnosticTagger>(_ => new ViewDiagnosticTagger()));
		builder.Services.TryAddEnumerable(ServiceDescriptor.Singleton<IDiagnosticMetrics, LayoutDiagnosticMetrics>(_ => new LayoutDiagnosticMetrics()));

		builder.Services.AddSingleton<IDiagnosticsManager>(services => new DiagnosticsManager(
			services.GetServices<IDiagnosticMetrics>(),
			services.GetServices<IDiagnosticTagger>(),
			services.GetService<IMeterFactory>()));

		return builder;
	}

	internal static IDiagnosticsManager? GetMauiDiagnostics(this IView view)
	{
		if (!RuntimeFeature.IsMeterSupported)
		{
			return null;
		}

		return view.Handler?.MauiContext?.Services?.GetService<IDiagnosticsManager>();
	}

	internal static Activity? StartDiagnosticActivity(this IDiagnosticsManager diag, IView view, string name)
	{
		// Avoid building the activity name and tags when nobody is listening,
		// as this runs for every measure and arrange of every view.
		var activitySource = diag.ActivitySource;
		if (!activitySource.HasListeners())
		{
			return null;
		}

		diag.GetTags(view, out var tagList);

		return activitySource.StartActivity(
			ActivityKind.Internal,
			name: $"{name} {view.GetType().Name}",
			tags: tagList);
	}

	internal static void StopDiagnostics<TInstrumentation>(this IDiagnosticsManager diag, IView view, Activity? activity, in TInstrumentation instrumentation)
		where TInstrumentation : struct, IDiagnosticInstrumentation
	{
		activity?.Stop();

		if (instrumentation.IsEnabled(diag))
		{
			diag.GetTags(view, out var tagList);
			instrumentation.Stopped(diag, in tagList);
		}

		activity?.Dispose();
	}
}
