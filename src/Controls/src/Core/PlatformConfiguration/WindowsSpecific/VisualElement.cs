#nullable disable
namespace Microsoft.Maui.Controls.PlatformConfiguration.WindowsSpecific
{
	using Microsoft.Maui.Controls.Internals;
	using FormsElement = Maui.Controls.VisualElement;

	/// <summary>Provides access to platform-specific features of visual elements on the Windows platform.</summary>
	public static class VisualElement
	{
		/// <summary>Bindable property for attached property <c>AccessKey</c>.</summary>
		[BindableProperty<string>]
		public static readonly BindableProperty AccessKeyProperty =
			BindableProperty<string>.CreateCompatible("AccessKey", typeof(VisualElement));

		/// <summary>Bindable property for <see cref="AccessKeyPlacement"/>.</summary>
		[BindableProperty<AccessKeyPlacement>]
		public static readonly BindableProperty AccessKeyPlacementProperty =
					BindableProperty<AccessKeyPlacement>.CreateCompatible(nameof(AccessKeyPlacement), typeof(VisualElement), AccessKeyPlacement.Auto);

		/// <summary>Bindable property for attached property <c>AccessKeyHorizontalOffset</c>.</summary>
		[BindableProperty<double>]
		public static readonly BindableProperty AccessKeyHorizontalOffsetProperty =
					BindableProperty<double>.CreateCompatible("AccessKeyHorizontalOffset", typeof(FormsElement), 0.0);

		/// <summary>Bindable property for attached property <c>AccessKeyVerticalOffset</c>.</summary>
		[BindableProperty<double>]
		public static readonly BindableProperty AccessKeyVerticalOffsetProperty =
					BindableProperty<double>.CreateCompatible("AccessKeyVerticalOffset", typeof(FormsElement), 0.0);

		/// <summary>Gets the keyboard access key for the element on Windows.</summary>
		/// <param name="element">The element to query.</param>
		/// <returns>The access key string.</returns>
		public static string GetAccessKey(BindableObject element)
		{
			return element.GetValue((BindableProperty<string>)AccessKeyProperty);
		}

		/// <summary>Sets the keyboard access key for the element on Windows.</summary>
		/// <param name="element">The element to configure.</param>
		/// <param name="value">The access key string.</param>
		public static void SetAccessKey(BindableObject element, string value)
		{
			element.SetValue((BindableProperty<string>)AccessKeyProperty, value);
		}

		/// <summary>Gets the keyboard access key for the element on Windows.</summary>
		/// <param name="config">The platform configuration.</param>
		/// <returns>The access key string.</returns>
		public static string GetAccessKey(this IPlatformElementConfiguration<Windows, FormsElement> config)
		{
			return config.Element.GetValue((BindableProperty<string>)AccessKeyProperty);
		}

		/// <summary>Sets the keyboard access key for the element on Windows.</summary>
		/// <param name="config">The platform configuration.</param>
		/// <param name="value">The access key string.</param>
		/// <returns>The updated platform configuration.</returns>
		public static IPlatformElementConfiguration<Windows, FormsElement> SetAccessKey(
			this IPlatformElementConfiguration<Windows, FormsElement> config, string value)
		{
			config.Element.SetValue((BindableProperty<string>)AccessKeyProperty, value);
			return config;
		}

		/// <summary>Gets the placement of the access key tooltip on Windows.</summary>
		/// <param name="element">The element to query.</param>
		/// <returns>The access key placement.</returns>
		public static AccessKeyPlacement GetAccessKeyPlacement(BindableObject element)
		{
			return element.GetValue((BindableProperty<AccessKeyPlacement>)AccessKeyPlacementProperty);
		}
		/// <summary>Sets the placement of the access key tooltip on Windows.</summary>
		/// <param name="element">The element to configure.</param>
		/// <param name="value">The access key placement.</param>
		public static void SetAccessKeyPlacement(BindableObject element, AccessKeyPlacement value)
		{
			element.SetValue((BindableProperty<AccessKeyPlacement>)AccessKeyPlacementProperty, value);
		}
		/// <summary>Gets the placement of the access key tooltip on Windows.</summary>
		/// <param name="config">The platform configuration.</param>
		/// <returns>The access key placement.</returns>
		public static AccessKeyPlacement GetAccessKeyPlacement(this IPlatformElementConfiguration<Windows, FormsElement> config)
		{
			return config.Element.GetValue((BindableProperty<AccessKeyPlacement>)AccessKeyPlacementProperty);
		}

		/// <summary>Sets the placement of the access key tooltip on Windows.</summary>
		/// <param name="config">The platform configuration.</param>
		/// <param name="value">The access key placement.</param>
		/// <returns>The updated platform configuration.</returns>
		public static IPlatformElementConfiguration<Windows, FormsElement> SetAccessKeyPlacement(
			this IPlatformElementConfiguration<Windows, FormsElement> config, AccessKeyPlacement value)
		{
			config.Element.SetValue((BindableProperty<AccessKeyPlacement>)AccessKeyPlacementProperty, value);
			return config;
		}
		/// <summary>Gets the horizontal offset of the access key tooltip on Windows.</summary>
		/// <param name="element">The element to query.</param>
		/// <returns>The horizontal offset in device-independent units.</returns>
		public static double GetAccessKeyHorizontalOffset(BindableObject element)
		{
			return element.GetValue((BindableProperty<double>)AccessKeyHorizontalOffsetProperty);
		}
		/// <summary>Sets the horizontal offset of the access key tooltip on Windows.</summary>
		/// <param name="element">The element to configure.</param>
		/// <param name="value">The horizontal offset in device-independent units.</param>
		public static void SetAccessKeyHorizontalOffset(BindableObject element, double value)
		{
			element.SetValue((BindableProperty<double>)AccessKeyHorizontalOffsetProperty, value);
		}
		/// <summary>Gets the horizontal offset of the access key tooltip on Windows.</summary>
		/// <param name="config">The platform configuration.</param>
		/// <returns>The horizontal offset in device-independent units.</returns>
		public static double GetAccessKeyHorizontalOffset(this IPlatformElementConfiguration<Windows, FormsElement> config)
		{
			return config.Element.GetValue((BindableProperty<double>)AccessKeyHorizontalOffsetProperty);
		}
		/// <summary>Sets the horizontal offset of the access key tooltip on Windows.</summary>
		/// <param name="config">The platform configuration.</param>
		/// <param name="value">The horizontal offset in device-independent units.</param>
		/// <returns>The updated platform configuration.</returns>
		public static IPlatformElementConfiguration<Windows, FormsElement> SetAccessKeyHorizontalOffset(
			this IPlatformElementConfiguration<Windows, FormsElement> config, double value)
		{
			config.Element.SetValue((BindableProperty<double>)AccessKeyHorizontalOffsetProperty, value);
			return config;
		}
		/// <summary>Gets the vertical offset of the access key tooltip on Windows.</summary>
		/// <param name="element">The element to query.</param>
		/// <returns>The vertical offset in device-independent units.</returns>
		public static double GetAccessKeyVerticalOffset(BindableObject element)
		{
			return element.GetValue((BindableProperty<double>)AccessKeyVerticalOffsetProperty);
		}
		/// <summary>Sets the vertical offset of the access key tooltip on Windows.</summary>
		/// <param name="element">The element to configure.</param>
		/// <param name="value">The vertical offset in device-independent units.</param>
		public static void SetAccessKeyVerticalOffset(BindableObject element, double value)
		{
			element.SetValue((BindableProperty<double>)AccessKeyVerticalOffsetProperty, value);
		}
		/// <summary>Gets the vertical offset of the access key tooltip on Windows.</summary>
		/// <param name="config">The platform configuration.</param>
		/// <returns>The vertical offset in device-independent units.</returns>
		public static double GetAccessKeyVerticalOffset(this IPlatformElementConfiguration<Windows, FormsElement> config)
		{
			return config.Element.GetValue((BindableProperty<double>)AccessKeyVerticalOffsetProperty);
		}
		/// <summary>Sets the vertical offset of the access key tooltip on Windows.</summary>
		/// <param name="config">The platform configuration.</param>
		/// <param name="value">The vertical offset in device-independent units.</param>
		/// <returns>The updated platform configuration.</returns>
		public static IPlatformElementConfiguration<Windows, FormsElement> SetAccessKeyVerticalOffset(
			this IPlatformElementConfiguration<Windows, FormsElement> config, double value)
		{
			config.Element.SetValue((BindableProperty<double>)AccessKeyVerticalOffsetProperty, value);
			return config;
		}
		#region IsLegacyColorModeEnabled

		/// <summary>Bindable property for attached property <c>IsLegacyColorModeEnabled</c>.</summary>
		[BindableProperty<bool>]
		public static readonly BindableProperty IsLegacyColorModeEnabledProperty =
			BindableProperty<bool>.CreateCompatible("IsLegacyColorModeEnabled", typeof(FormsElement), true);

		/// <summary>Gets whether legacy color mode is enabled on Windows.</summary>
		/// <param name="element">The element to query.</param>
		/// <returns><see langword="true"/> if legacy color mode is enabled.</returns>
		public static bool GetIsLegacyColorModeEnabled(BindableObject element)
		{
			return element.GetValue((BindableProperty<bool>)IsLegacyColorModeEnabledProperty);
		}

		/// <summary>Sets whether legacy color mode is enabled on Windows.</summary>
		/// <param name="element">The element to configure.</param>
		/// <param name="value"><see langword="true"/> to enable legacy color mode.</param>
		public static void SetIsLegacyColorModeEnabled(BindableObject element, bool value)
		{
			element.SetValue((BindableProperty<bool>)IsLegacyColorModeEnabledProperty, value);
		}

		/// <summary>Gets whether legacy color mode is enabled on Windows.</summary>
		/// <param name="config">The platform configuration.</param>
		/// <returns><see langword="true"/> if legacy color mode is enabled.</returns>
		public static bool GetIsLegacyColorModeEnabled(this IPlatformElementConfiguration<Windows, FormsElement> config)
		{
			return config.Element.GetValue((BindableProperty<bool>)IsLegacyColorModeEnabledProperty);
		}

		/// <summary>Sets whether legacy color mode is enabled on Windows.</summary>
		/// <param name="config">The platform configuration.</param>
		/// <param name="value"><see langword="true"/> to enable legacy color mode.</param>
		/// <returns>The updated platform configuration.</returns>
		public static IPlatformElementConfiguration<Windows, FormsElement> SetIsLegacyColorModeEnabled(
			this IPlatformElementConfiguration<Windows, FormsElement> config, bool value)
		{
			config.Element.SetValue((BindableProperty<bool>)IsLegacyColorModeEnabledProperty, value);
			return config;
		}

		#endregion
	}
}
