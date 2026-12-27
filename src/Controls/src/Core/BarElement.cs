#nullable disable
using Microsoft.Maui.Graphics;

namespace Microsoft.Maui.Controls
{
	static class BarElement
	{
		/// <summary>Bindable property for <see cref="IBarElement.BarBackgroundColor"/>.</summary>
		[BindableProperty<Color>]
		public static readonly BindableProperty BarBackgroundColorProperty =
			BindableProperty<Color>.CreateCompatible(nameof(IBarElement.BarBackgroundColor), typeof(IBarElement), default(Color));

		/// <summary>Bindable property for <see cref="IBarElement.BarBackground"/>.</summary>
		[BindableProperty<Brush>]
		public static readonly BindableProperty BarBackgroundProperty =
			BindableProperty<Brush>.CreateCompatible(nameof(IBarElement.BarBackground), typeof(IBarElement), default(Brush));

		/// <summary>Bindable property for <see cref="IBarElement.BarTextColor"/>.</summary>
		[BindableProperty<Color>]
		public static readonly BindableProperty BarTextColorProperty =
			BindableProperty<Color>.CreateCompatible(nameof(IBarElement.BarTextColor), typeof(IBarElement), default(Color));
	}
}