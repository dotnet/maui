#nullable enable
using System.Text;
using UIKit;

namespace Microsoft.Maui.Platform
{
	// DIAGNOSTIC ONLY (draft PR): records adaptive tab decisions for device-test failures.
	internal static class AdaptiveTabTrace
	{
		internal static StringBuilder? Log;

		internal static void Write(string message) => Log?.Append(" | ").Append(message);

		internal static string Name(UIViewController? controller) => controller is null ? "null" :
			$"{controller.GetType().Name}:{controller.Title}#{System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(controller) % 10000}";

		internal static string Names(UIViewController[]? controllers)
		{
			if (controllers is null)
				return "null";
			var builder = new StringBuilder("[");
			foreach (var c in controllers)
				builder.Append(Name(c)).Append(',');
			return builder.Append(']').ToString();
		}
	}
}
