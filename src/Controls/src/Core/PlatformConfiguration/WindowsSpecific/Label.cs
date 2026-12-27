#nullable disable
using System;

namespace Microsoft.Maui.Controls.PlatformConfiguration.WindowsSpecific
{
	using Microsoft.Maui.Controls.Internals;
	using FormsElement = Maui.Controls.Label;

	/// <summary>Provides access to reading order detection on the Windows platform.</summary>
	public static class Label
	{
		/// <summary>Bindable property for attached property <c>DetectReadingOrderFromContent</c>.</summary>
		[BindableProperty<bool>]
		public static readonly BindableProperty DetectReadingOrderFromContentProperty = BindableProperty<bool>.CreateCompatible("DetectReadingOrderFromContent", typeof(FormsElement), false);

		/// <summary>Sets whether reading order (LTR/RTL) is detected from label content on Windows.</summary>
		/// <param name="element">The element to configure.</param>
		/// <param name="value"><see langword="true"/> to detect reading order from content.</param>
		public static void SetDetectReadingOrderFromContent(BindableObject element, bool value)
		{
			element.SetValue((BindableProperty<bool>)DetectReadingOrderFromContentProperty, value);
		}

		/// <summary>Gets whether reading order (LTR/RTL) is detected from label content on Windows.</summary>
		/// <param name="config">The platform configuration.</param>
		/// <returns><see langword="true"/> if reading order detection is enabled.</returns>
		public static bool GetDetectReadingOrderFromContent(this IPlatformElementConfiguration<Windows, FormsElement> config)
		{
			return config.Element.GetValue((BindableProperty<bool>)DetectReadingOrderFromContentProperty);
		}

		/// <summary>Gets whether reading order (LTR/RTL) is detected from label content on Windows.</summary>
		/// <param name="element">The element to query.</param>
		/// <returns><see langword="true"/> if reading order detection is enabled.</returns>
		public static bool GetDetectReadingOrderFromContent(BindableObject element)
		{
			return element.GetValue((BindableProperty<bool>)DetectReadingOrderFromContentProperty);
		}

		/// <summary>Sets whether reading order (LTR/RTL) is detected from label content on Windows.</summary>
		/// <param name="config">The platform configuration.</param>
		/// <param name="value"><see langword="true"/> to detect reading order from content.</param>
		/// <returns>The updated platform configuration.</returns>
		public static IPlatformElementConfiguration<Windows, FormsElement> SetDetectReadingOrderFromContent(
			this IPlatformElementConfiguration<Windows, FormsElement> config, bool value)
		{
			config.Element.SetValue((BindableProperty<bool>)DetectReadingOrderFromContentProperty, value);
			return config;
		}
	}

}
