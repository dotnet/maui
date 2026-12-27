#nullable disable
using Microsoft.Maui.Graphics;

namespace Microsoft.Maui.Controls
{
	static class PlaceholderElement
	{
		/// <summary>Bindable property for <see cref="IPlaceholderElement.Placeholder"/>.</summary>
		[BindableProperty<string>]
		public static readonly BindableProperty PlaceholderProperty =
			BindableProperty<string>.CreateCompatible(nameof(IPlaceholderElement.Placeholder), typeof(IPlaceholderElement), default(string));

		/// <summary>Bindable property for <see cref="IPlaceholderElement.PlaceholderColor"/>.</summary>
		[BindableProperty<Color>]
		public static readonly BindableProperty PlaceholderColorProperty =
			BindableProperty<Color>.CreateCompatible(nameof(IPlaceholderElement.PlaceholderColor), typeof(IPlaceholderElement), default(Color));
	}
}