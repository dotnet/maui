#nullable disable
using Microsoft.Maui.Controls.Internals;

namespace Microsoft.Maui.Controls
{
	static class FontElement
	{
		/// <summary>
		/// The backing store for the <see cref="IFontElement.FontFamily" /> bindable property.
		/// </summary>
		public static readonly BindableProperty FontFamilyProperty =
			BindableProperty.Create("FontFamily", typeof(string), typeof(IFontElement), default(string),
									propertyChanged: OnFontFamilyChanged);

		internal static readonly BindableProperty<double> TypedFontSizeProperty =
			BindableProperty<double>.CreateCompatible("FontSize", typeof(IFontElement), 0d,
				propertyChanged: (bindable, oldValue, newValue) => ((IFontElement)bindable).OnFontSizeChanged(oldValue, newValue),
				defaultValueCreator: bindable => ((IFontElement)bindable).FontSizeDefaultValueCreator());

		/// <summary>
		/// The backing store for the <see cref="IFontElement.FontSize" /> bindable property.
		/// </summary>
		public static readonly BindableProperty FontSizeProperty = TypedFontSizeProperty;

		internal static readonly BindableProperty<FontAttributes> TypedFontAttributesProperty =
			BindableProperty<FontAttributes>.CreateCompatible("FontAttributes", typeof(IFontElement), FontAttributes.None,
				propertyChanged: (bindable, oldValue, newValue) => ((IFontElement)bindable).OnFontAttributesChanged(oldValue, newValue));

		/// <summary>
		/// The backing store for the <see cref="IFontElement.FontAttributes" /> bindable property.
		/// </summary>
		public static readonly BindableProperty FontAttributesProperty = TypedFontAttributesProperty;

		internal static readonly BindableProperty<bool> TypedFontAutoScalingEnabledProperty =
			BindableProperty<bool>.CreateCompatible("FontAutoScalingEnabled", typeof(IFontElement), true,
				propertyChanged: (bindable, oldValue, newValue) => ((IFontElement)bindable).OnFontAutoScalingEnabledChanged(oldValue, newValue));

		/// <summary>
		/// The backing store for the <see cref="IFontElement.FontAutoScalingEnabled" /> bindable property.
		/// </summary>
		public static readonly BindableProperty FontAutoScalingEnabledProperty = TypedFontAutoScalingEnabledProperty;

		static void OnFontFamilyChanged(BindableObject bindable, object oldValue, object newValue)
			=> ((IFontElement)bindable).OnFontFamilyChanged((string)oldValue, (string)newValue);

	}
}
