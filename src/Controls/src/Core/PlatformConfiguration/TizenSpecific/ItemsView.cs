#nullable disable
namespace Microsoft.Maui.Controls.PlatformConfiguration.TizenSpecific
{
	using FormsElement = Maui.Controls.ItemsView;

	public static class ItemsView
	{
		/// <summary>Bindable property for attached property <c>FocusedItemScrollPosition</c>.</summary>
		[BindableProperty<ScrollToPosition>]
		public static readonly BindableProperty FocusedItemScrollPositionProperty = BindableProperty<ScrollToPosition>.CreateCompatible("FocusedItemScrollPosition", typeof(FormsElement), ScrollToPosition.MakeVisible);


		public static ScrollToPosition GetFocusedItemScrollPosition(BindableObject element)
		{
			return element.GetValue((BindableProperty<ScrollToPosition>)FocusedItemScrollPositionProperty);
		}

		public static void SetFocusedItemScrollPosition(BindableObject element, ScrollToPosition position)
		{
			element.SetValue((BindableProperty<ScrollToPosition>)FocusedItemScrollPositionProperty, position);
		}

		public static ScrollToPosition GetFocusedItemScrollPosition(this IPlatformElementConfiguration<Tizen, FormsElement> config)
		{
			return GetFocusedItemScrollPosition(config.Element);
		}

		public static IPlatformElementConfiguration<Tizen, FormsElement> SetFocusedItemScrollPosition(this IPlatformElementConfiguration<Tizen, FormsElement> config, ScrollToPosition position)
		{
			SetFocusedItemScrollPosition(config.Element, position);
			return config;
		}
	}
}
