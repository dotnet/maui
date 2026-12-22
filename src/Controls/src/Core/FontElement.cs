#nullable disable
using Microsoft.Maui.Controls.Internals;

namespace Microsoft.Maui.Controls
{
	static class FontElement
	{
		/// <summary>
		/// The backing store for the <see cref="IFontElement.FontFamily" /> bindable property.
		/// </summary>
		[BindableProperty<string>]
		public static readonly BindableProperty FontFamilyProperty =
			BindableProperty<string>.CreateCompatible("FontFamily", typeof(IFontElement), default(string),
									propertyChanged: OnFontFamilyChanged);

		/// <summary>
		/// The backing store for the <see cref="IFontElement.FontSize" /> bindable property.
		/// </summary>
		[BindableProperty<double>]
		public static readonly BindableProperty FontSizeProperty = BindableProperty<double>.CreateCompatible("FontSize", typeof(IFontElement), 0d,
			propertyChanged: (bindable, oldValue, newValue) => ((IFontElement)bindable).OnFontSizeChanged(oldValue, newValue),
			defaultValueCreator: bindable => ((IFontElement)bindable).FontSizeDefaultValueCreator())
			// Writing the computed default itself now raises a (harmless) change: the font is handled again.
			.WithDeferredDefaultValueCreation();

		/// <summary>
		/// The backing store for the <see cref="IFontElement.FontAttributes" /> bindable property.
		/// </summary>
		[BindableProperty<FontAttributes>]
		public static readonly BindableProperty FontAttributesProperty = BindableProperty<FontAttributes>.CreateCompatible("FontAttributes", typeof(IFontElement), FontAttributes.None,
			propertyChanged: (bindable, oldValue, newValue) => ((IFontElement)bindable).OnFontAttributesChanged(oldValue, newValue));

		/// <summary>
		/// The backing store for the <see cref="IFontElement.FontAutoScalingEnabled" /> bindable property.
		/// </summary>
		[BindableProperty<bool>]
		public static readonly BindableProperty FontAutoScalingEnabledProperty = BindableProperty<bool>.CreateCompatible("FontAutoScalingEnabled", typeof(IFontElement), true,
			propertyChanged: (bindable, oldValue, newValue) => ((IFontElement)bindable).OnFontAutoScalingEnabledChanged(oldValue, newValue));

		static void OnFontFamilyChanged(BindableObject bindable, object oldValue, object newValue)
			=> ((IFontElement)bindable).OnFontFamilyChanged((string)oldValue, (string)newValue);

	}
}
