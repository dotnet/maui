#nullable disable
using System;
using Microsoft.Maui.Graphics;

namespace Microsoft.Maui.Controls
{
	static class BorderElement
	{
		public const int DefaultCornerRadius = -1;

		/// <summary>Bindable property for <see cref="IBorderElement.BorderColor"/>.</summary>
		[BindableProperty<Color>]
		public static readonly BindableProperty BorderColorProperty =
			BindableProperty<Color>.CreateCompatible(nameof(IBorderElement.BorderColor), typeof(IBorderElement), null,
									propertyChanged: OnBorderColorPropertyChanged);

		/// <summary>Bindable property for <see cref="IBorderElement.BorderWidth"/>.</summary>
		[BindableProperty<double>]
		public static readonly BindableProperty BorderWidthProperty = BindableProperty<double>.CreateCompatible(nameof(IBorderElement.BorderWidth), typeof(IBorderElement), -1d);

		/// <summary>Bindable property for <see cref="IBorderElement.CornerRadius"/>.</summary>
		[BindableProperty<CornerRadius>]
		public static readonly BindableProperty CornerRadiusProperty = BindableProperty<CornerRadius>.CreateCompatible(nameof(IBorderElement.CornerRadius), typeof(IBorderElement), defaultValue: new CornerRadius(DefaultCornerRadius));

		static void OnBorderColorPropertyChanged(BindableObject bindable, object oldValue, object newValue)
		{
			((IBorderElement)bindable).OnBorderColorPropertyChanged((Color)oldValue, (Color)newValue);
		}
	}
}