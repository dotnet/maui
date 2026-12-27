namespace Microsoft.Maui.Controls;

static class ClippedToBoundsElement
{
	[BindableProperty<bool>]
	public static readonly BindableProperty IsClippedToBoundsProperty =
			BindableProperty<bool>.CreateCompatible("IsClippedToBounds", typeof(IClippedToBoundsElement), false,
			propertyChanged: IsClippedToBoundsPropertyChanged);

	static void IsClippedToBoundsPropertyChanged(BindableObject bindable, bool oldValue, bool newValue)
	{
		if (bindable is IView view)
		{
			view.Handler?.UpdateValue(nameof(Maui.ILayout.ClipsToBounds));
		}
	}
}
