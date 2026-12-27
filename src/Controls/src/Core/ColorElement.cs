using Microsoft.Maui.Graphics;

namespace Microsoft.Maui.Controls
{
	static class ColorElement
	{
		/// <summary>Bindable property for <see cref="Color"/>.</summary>
		[BindableProperty<Color>]
		public static readonly BindableProperty ColorProperty =
			BindableProperty<Color?>.CreateCompatible(nameof(IColorElement.Color), typeof(IColorElement), null);
	}
}