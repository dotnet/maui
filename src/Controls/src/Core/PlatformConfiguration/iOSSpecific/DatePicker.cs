#nullable disable
namespace Microsoft.Maui.Controls.PlatformConfiguration.iOSSpecific
{
	using FormsElement = Microsoft.Maui.Controls.DatePicker;

	/// <summary>Provides iOS-specific configuration for DatePicker update behavior.</summary>
	public static class DatePicker
	{
		/// <summary>Bindable property for <see cref="UpdateMode"/>.</summary>
		[BindableProperty<iOSSpecific.UpdateMode>]
		public static readonly BindableProperty UpdateModeProperty = BindableProperty<iOSSpecific.UpdateMode>.CreateCompatible(
			nameof(UpdateMode),
			typeof(DatePicker),
			default(UpdateMode));

		/// <param name="element">The element parameter.</param>
		public static UpdateMode GetUpdateMode(BindableObject element)
		{
			return element.GetValue((BindableProperty<UpdateMode>)UpdateModeProperty);
		}

		/// <summary>Sets when the selected date value is updated during user interaction on iOS.</summary>
		/// <param name="element">The element to set the value on.</param>
		/// <param name="value">When to update: immediately while scrolling or after selection completes.</param>
		public static void SetUpdateMode(BindableObject element, UpdateMode value)
		{
			element.SetValue((BindableProperty<iOSSpecific.UpdateMode>)UpdateModeProperty, value);
		}

		/// <param name="config">The config parameter.</param>
		public static UpdateMode UpdateMode(this IPlatformElementConfiguration<iOS, FormsElement> config)
		{
			return GetUpdateMode(config.Element);
		}

		/// <summary>Sets when the selected date value is updated during user interaction on iOS.</summary>
		/// <param name="config">The platform configuration.</param>
		/// <param name="value">When to update: immediately while scrolling or after selection completes.</param>
		/// <returns>The updated platform configuration.</returns>
		public static IPlatformElementConfiguration<iOS, FormsElement> SetUpdateMode(this IPlatformElementConfiguration<iOS, FormsElement> config, UpdateMode value)
		{
			SetUpdateMode(config.Element, value);
			return config;
		}
	}
}
