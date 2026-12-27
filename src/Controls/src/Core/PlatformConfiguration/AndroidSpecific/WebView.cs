#nullable disable

namespace Microsoft.Maui.Controls.PlatformConfiguration.AndroidSpecific
{
	using Microsoft.Maui.Controls.Internals;
	using FormsElement = Maui.Controls.WebView;

	/// <summary>Enumerates web view behaviors when handling mixed content.</summary>
	public enum MixedContentHandling
	{
		/// <summary>Allow all content, whether secure or insecure.</summary>
		AlwaysAllow = 0,
		/// <summary>Never allow insecure content when loading from a secure URL.</summary>
		NeverAllow = 1,
		/// <summary>Selectively allow both secure and insecure content in a way that is not controlled by the application developer.</summary>
		CompatibilityMode = 2
	}

	/// <summary>Controls the mixed content mode on web views on the Android platform.</summary>
	public static class WebView
	{
		/// <summary>Bindable property for <see cref="MixedContentMode"/>.</summary>
		[BindableProperty<MixedContentHandling>]
		public static readonly BindableProperty MixedContentModeProperty = BindableProperty<MixedContentHandling>.CreateCompatible("MixedContentMode", typeof(WebView), MixedContentHandling.NeverAllow);

		/// <summary>Returns the mixed content mode for the web view.</summary>
		/// <param name="element">The Android web view for which to get the loading behavior for content that is a mix of secure and insecure content.</param>
		public static MixedContentHandling GetMixedContentMode(BindableObject element)
		{
			return element.GetValue((BindableProperty<MixedContentHandling>)MixedContentModeProperty);
		}

		/// <summary>Sets how the Android WebView handles mixed HTTP/HTTPS content.</summary>
		/// <param name="element">The WebView element.</param>
		/// <param name="value">The mixed content handling mode.</param>
		public static void SetMixedContentMode(BindableObject element, MixedContentHandling value)
		{
			element.SetValue((BindableProperty<MixedContentHandling>)MixedContentModeProperty, value);
		}

		/// <summary>Gets the mixed content loading behavior.</summary>
		/// <param name="config">The platform configuration for the Android web view for which to get the loading behavior for content that is a mix of secure and insecure content.</param>
		public static MixedContentHandling MixedContentMode(this IPlatformElementConfiguration<Android, FormsElement> config)
		{
			return GetMixedContentMode(config.Element);
		}

		/// <summary>Sets how the Android WebView handles mixed HTTP/HTTPS content.</summary>
		/// <param name="config">The platform configuration.</param>
		/// <param name="value">The mixed content handling mode.</param>
		/// <returns>The platform configuration for fluent API chaining.</returns>
		public static IPlatformElementConfiguration<Android, FormsElement> SetMixedContentMode(this IPlatformElementConfiguration<Android, FormsElement> config, MixedContentHandling value)
		{
			SetMixedContentMode(config.Element, value);
			return config;
		}

		/// <summary>Bindable property for <see cref="EnableZoomControls"/>.</summary>
		[BindableProperty<bool>]
		public static readonly BindableProperty EnableZoomControlsProperty = BindableProperty<bool>.CreateCompatible("EnableZoomControls", typeof(FormsElement), false);

		/// <param name="element">The element on which to perform the operation.</param>
		public static bool GetEnableZoomControls(FormsElement element)
		{
			return element.GetValue((BindableProperty<bool>)EnableZoomControlsProperty);
		}

		/// <summary>Sets whether pinch-to-zoom is enabled on the Android WebView.</summary>
		/// <param name="element">The WebView element.</param>
		/// <param name="value"><see langword="true"/> to enable zoom controls; otherwise, <see langword="false"/>.</param>
		public static void SetEnableZoomControls(FormsElement element, bool value)
		{
			element.SetValue((BindableProperty<bool>)EnableZoomControlsProperty, value);
		}

		/// <param name="config">The platform configuration for the element on which to perform the operation.</param>
		/// <param name="value">The value to set.</param>
		public static void EnableZoomControls(this IPlatformElementConfiguration<Android, FormsElement> config, bool value)
		{
			SetEnableZoomControls(config.Element, value);
		}
		/// <param name="config">The platform configuration for the element on which to perform the operation.</param>
		public static bool ZoomControlsEnabled(this IPlatformElementConfiguration<Android, FormsElement> config)
		{
			return GetEnableZoomControls(config.Element);
		}

		/// <summary>Sets whether pinch-to-zoom is enabled on the Android WebView.</summary>
		/// <param name="config">The platform configuration.</param>
		/// <param name="value"><see langword="true"/> to enable zoom controls; otherwise, <see langword="false"/>.</param>
		/// <returns>The platform configuration for fluent API chaining.</returns>
		public static IPlatformElementConfiguration<Android, FormsElement> SetEnableZoomControls(this IPlatformElementConfiguration<Android, FormsElement> config, bool value)
		{
			SetEnableZoomControls(config.Element, value);
			return config;
		}

		/// <summary>Bindable property for <see cref="DisplayZoomControls"/>.</summary>
		[BindableProperty<bool>]
		public static readonly BindableProperty DisplayZoomControlsProperty = BindableProperty<bool>.CreateCompatible("DisplayZoomControls", typeof(FormsElement), true);

		/// <param name="element">The element on which to perform the operation.</param>
		public static bool GetDisplayZoomControls(FormsElement element)
		{
			return element.GetValue((BindableProperty<bool>)DisplayZoomControlsProperty);
		}

		/// <summary>Sets whether the on-screen zoom buttons are visible on the Android WebView.</summary>
		/// <param name="element">The WebView element.</param>
		/// <param name="value"><see langword="true"/> to display zoom controls; otherwise, <see langword="false"/>.</param>
		public static void SetDisplayZoomControls(FormsElement element, bool value)
		{
			element.SetValue((BindableProperty<bool>)DisplayZoomControlsProperty, value);
		}

		/// <param name="config">The platform configuration for the element on which to perform the operation.</param>
		/// <param name="value">The value to set.</param>
		public static void DisplayZoomControls(this IPlatformElementConfiguration<Android, FormsElement> config, bool value)
		{
			SetDisplayZoomControls(config.Element, value);
		}

		/// <param name="config">The platform configuration for the element on which to perform the operation.</param>
		public static bool ZoomControlsDisplayed(this IPlatformElementConfiguration<Android, FormsElement> config)
		{
			return GetDisplayZoomControls(config.Element);
		}

		/// <summary>Sets whether the on-screen zoom buttons are visible on the Android WebView.</summary>
		/// <param name="config">The platform configuration.</param>
		/// <param name="value"><see langword="true"/> to display zoom controls; otherwise, <see langword="false"/>.</param>
		/// <returns>The platform configuration for fluent API chaining.</returns>
		public static IPlatformElementConfiguration<Android, FormsElement> SetDisplayZoomControls(this IPlatformElementConfiguration<Android, FormsElement> config, bool value)
		{
			SetDisplayZoomControls(config.Element, value);
			return config;
		}

		/// <summary>
		/// Bindable property for controlling whether JavaScript is enabled in a Element.
		/// </summary>
		[BindableProperty<bool>]
		public static readonly BindableProperty JavaScriptEnabledProperty = BindableProperty<bool>.CreateCompatible("JavaScriptEnabled", typeof(FormsElement), true);

		/// <summary>
		/// Gets the value of the JavaScriptEnabled property for the specified WebView.
		/// </summary>
		/// <param name="element">The WebView from which to read the property value.</param>
		/// <returns>A boolean value indicating whether JavaScript is enabled.</returns>
		public static bool GetJavaScriptEnabled(FormsElement element)
		{
			return element.GetValue((BindableProperty<bool>)JavaScriptEnabledProperty);
		}

		/// <summary>
		/// Sets the value of the JavaScriptEnabled property for the specified WebView.
		/// </summary>
		/// <param name="element">The WebView on which to set the property value.</param>
		/// <param name="value">The boolean value indicating whether JavaScript should be enabled.</param>
		public static void SetJavaScriptEnabled(FormsElement element, bool value)
		{
			element.SetValue((BindableProperty<bool>)JavaScriptEnabledProperty, value);
		}

		/// <summary>
		/// Sets whether JavaScript is enabled for the specified Android platform configuration.
		/// </summary>
		/// <param name="config">The platform configuration to which this method applies.</param>
		/// <param name="value">The boolean value indicating whether JavaScript should be enabled.</param>
		public static void JavaScriptEnabled(this IPlatformElementConfiguration<Android, FormsElement> config, bool value)
		{
			SetJavaScriptEnabled(config.Element, value);
		}

		/// <summary>
		/// Determines whether JavaScript is enabled for the specified Android platform configuration.
		/// </summary>
		/// <param name="config">The platform configuration to check.</param>
		/// <returns>A boolean value indicating whether JavaScript is enabled.</returns>
		public static bool IsJavaScriptEnabled(this IPlatformElementConfiguration<Android, FormsElement> config)
		{
			return GetJavaScriptEnabled(config.Element);
		}

		/// <summary>
		/// Sets whether JavaScript is enabled for the specified Android platform configuration and returns the configuration.
		/// </summary>
		/// <param name="config">The platform configuration to which this method applies.</param>
		/// <param name="value">The boolean value indicating whether JavaScript should be enabled.</param>
		/// <returns>The platform configuration to support fluent API.</returns>
		public static IPlatformElementConfiguration<Android, FormsElement> SetJavaScriptEnabled(this IPlatformElementConfiguration<Android, FormsElement> config, bool value)
		{
			SetJavaScriptEnabled(config.Element, value);
			return config;
		}
	}
}
