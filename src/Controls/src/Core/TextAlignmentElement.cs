#nullable disable
namespace Microsoft.Maui.Controls
{
	static class TextAlignmentElement
	{
		/// <summary>Bindable property for <see cref="ITextAlignmentElement.HorizontalTextAlignment"/>.</summary>
		[BindableProperty<TextAlignment>]
		public static readonly BindableProperty HorizontalTextAlignmentProperty =
			BindableProperty<TextAlignment>.CreateCompatible(nameof(ITextAlignmentElement.HorizontalTextAlignment), typeof(ITextAlignmentElement), TextAlignment.Start,
									propertyChanged: OnHorizontalTextAlignmentPropertyChanged);

		/// <summary>Bindable property for <see cref="ITextAlignmentElement.VerticalTextAlignment"/>.</summary>
		[BindableProperty<TextAlignment>]
		public static readonly BindableProperty VerticalTextAlignmentProperty =
			BindableProperty<TextAlignment>.CreateCompatible(nameof(ITextAlignmentElement.VerticalTextAlignment), typeof(ITextAlignmentElement), TextAlignment.Center);

		static void OnHorizontalTextAlignmentPropertyChanged(BindableObject bindable, TextAlignment oldValue, TextAlignment newValue)
		{
			((ITextAlignmentElement)bindable).OnHorizontalTextAlignmentPropertyChanged(oldValue, newValue);
		}
	}
}