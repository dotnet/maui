#nullable disable
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Graphics;

namespace Microsoft.Maui.Controls
{
	/// <summary>An <see cref="ImageSource"/> that renders a glyph from a font.</summary>
	[ContentProperty(nameof(Glyph))]
	public partial class FontImageSource : ImageSource
	{
		/// <summary>Indicates whether the <see cref="Microsoft.Maui.Controls.FontImageSource"/> property is null or empty.</summary>
		public override bool IsEmpty => string.IsNullOrEmpty(Glyph);

		/// <summary>Bindable property for <see cref="Color"/>.</summary>
		[BindableProperty<Color>]
		public static readonly BindableProperty ColorProperty = BindableProperty<Color>.CreateCompatible(nameof(Color), typeof(FontImageSource), default(Color),
			propertyChanged: (b, o, n) => ((FontImageSource)b).OnSourceChanged());

		/// <summary>Gets or sets the color of the font glyph. This is a bindable property.</summary>
		public Color Color
		{
			get => GetValue((BindableProperty<Color>)ColorProperty);
			set => SetValue((BindableProperty<Color>)ColorProperty, value);
		}

		/// <summary>Bindable property for <see cref="FontFamily"/>.</summary>
		[BindableProperty<string>]
		public static readonly BindableProperty FontFamilyProperty = BindableProperty<string>.CreateCompatible(nameof(FontFamily), typeof(FontImageSource), default(string),
			propertyChanged: (b, o, n) => ((FontImageSource)b).OnSourceChanged());

		/// <summary>Gets or sets the font family name. This is a bindable property.</summary>
		public string FontFamily
		{
			get => GetValue((BindableProperty<string>)FontFamilyProperty);
			set => SetValue((BindableProperty<string>)FontFamilyProperty, value);
		}

		/// <summary>Bindable property for <see cref="Glyph"/>.</summary>
		[BindableProperty<string>]
		public static readonly BindableProperty GlyphProperty = BindableProperty<string>.CreateCompatible(nameof(Glyph), typeof(FontImageSource), default(string),
			propertyChanged: (b, o, n) => ((FontImageSource)b).OnSourceChanged());

		/// <summary>Gets or sets the font glyph character. This is a bindable property.</summary>
		public string Glyph
		{
			get => GetValue((BindableProperty<string>)GlyphProperty);
			set => SetValue((BindableProperty<string>)GlyphProperty, value);
		}

		/// <summary>Bindable property for <see cref="Size"/>.</summary>
		[BindableProperty<double>]
		public static readonly BindableProperty SizeProperty = BindableProperty<double>.CreateCompatible(nameof(Size), typeof(FontImageSource), 30d,
			propertyChanged: (b, o, n) => ((FontImageSource)b).OnSourceChanged());

		/// <summary>Gets or sets the font size in device-independent units. This is a bindable property.</summary>
		[System.ComponentModel.TypeConverter(typeof(FontSizeConverter))]
		public double Size
		{
			get => GetValue((BindableProperty<double>)SizeProperty);
			set => SetValue((BindableProperty<double>)SizeProperty, value);
		}

		/// <summary>Bindable property for <see cref="FontAutoScalingEnabled"/>.</summary>
		[BindableProperty<bool>]
		public static readonly BindableProperty FontAutoScalingEnabledProperty =
			BindableProperty<bool>.CreateCompatible(nameof(FontAutoScalingEnabled), typeof(FontImageSource), false,
				propertyChanged: (b, o, n) => ((FontImageSource)b).OnSourceChanged());

		public bool FontAutoScalingEnabled
		{
			get => GetValue((BindableProperty<bool>)FontAutoScalingEnabledProperty);
			set => SetValue((BindableProperty<bool>)FontAutoScalingEnabledProperty, value);
		}
	}
}
