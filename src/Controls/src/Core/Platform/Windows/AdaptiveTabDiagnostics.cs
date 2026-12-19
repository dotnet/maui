#nullable enable
using System.Text;
using Microsoft.UI.Xaml;

namespace Microsoft.Maui.Controls.Platform
{
	// DIAGNOSTIC ONLY (draft PR): records adaptive tab restore decisions for device-test failures.
	internal static class AdaptiveTabDiagnostics
	{
		internal static StringBuilder? Log;

		internal static void Write(string message) => Log?.Append(" | ").Append(message);

		internal static string Describe(DependencyObject target, DependencyProperty property)
		{
			var local = target.ReadLocalValue(property);
			bool bound = (target as FrameworkElement)?.GetBindingExpression(property) is not null;
			return $"{target.GetType().Name}[bound={bound} local={(local == DependencyProperty.UnsetValue ? "unset" : local?.GetType().Name)}#{(local is null ? 0 : System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(local))}]";
		}
	}
}
