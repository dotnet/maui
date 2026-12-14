using System.Globalization;
using System.Resources;

namespace Microsoft.Maui.Resources
{
	internal static class AccessibilityResources
	{
		static readonly ResourceManager ResourceManager = new(typeof(AccessibilityResources));

		internal static string StepperIncreaseValue => ResourceManager.GetString(nameof(StepperIncreaseValue), CultureInfo.CurrentUICulture)!;
		internal static string StepperDecreaseValue => ResourceManager.GetString(nameof(StepperDecreaseValue), CultureInfo.CurrentUICulture)!;
	}
}
