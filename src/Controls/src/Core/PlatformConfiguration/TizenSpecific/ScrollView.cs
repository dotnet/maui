#nullable disable
namespace Microsoft.Maui.Controls.PlatformConfiguration.TizenSpecific
{
	using FormsElement = Maui.Controls.ScrollView;

	public static class ScrollView
	{
		/// <summary>Bindable property for attached property <c>VerticalScrollStep</c>.</summary>
		[BindableProperty<int>]
		public static readonly BindableProperty VerticalScrollStepProperty = BindableProperty<int>.CreateCompatible("VerticalScrollStep", typeof(FormsElement), -1,
			coerceValue: (bindable, value) =>
			{
				return (value < 0) ? -1 : value;
			});

		/// <summary>Bindable property for attached property <c>HorizontalScrollStep</c>.</summary>
		[BindableProperty<int>]
		public static readonly BindableProperty HorizontalScrollStepProperty = BindableProperty<int>.CreateCompatible("HorizontalScrollStep", typeof(FormsElement), -1,
			coerceValue: (bindable, value) =>
			{
				return (value < 0) ? -1 : value;
			});

		public static int GetVerticalScrollStep(BindableObject element)
		{
			return element.GetValue((BindableProperty<int>)VerticalScrollStepProperty);
		}

		public static void SetVerticalScrollStep(BindableObject element, int scrollStep)
		{
			element.SetValue((BindableProperty<int>)VerticalScrollStepProperty, scrollStep);
		}

		public static int GetVerticalScrollStep(this IPlatformElementConfiguration<Tizen, FormsElement> config)
		{
			return GetVerticalScrollStep(config.Element);
		}

		public static IPlatformElementConfiguration<Tizen, FormsElement> SetVerticalScrollStep(this IPlatformElementConfiguration<Tizen, FormsElement> config, int scrollStep)
		{
			SetVerticalScrollStep(config.Element, scrollStep);
			return config;
		}

		public static int GetHorizontalScrollStep(BindableObject element)
		{
			return element.GetValue((BindableProperty<int>)HorizontalScrollStepProperty);
		}

		public static void SetHorizontalScrollStep(BindableObject element, int scrollStep)
		{
			element.SetValue((BindableProperty<int>)HorizontalScrollStepProperty, scrollStep);
		}

		public static int GetHorizontalScrollStep(this IPlatformElementConfiguration<Tizen, FormsElement> config)
		{
			return GetHorizontalScrollStep(config.Element);
		}

		public static IPlatformElementConfiguration<Tizen, FormsElement> SetHorizontalScrollStep(this IPlatformElementConfiguration<Tizen, FormsElement> config, int scrollStep)
		{
			SetHorizontalScrollStep(config.Element, scrollStep);
			return config;
		}
	}
}
