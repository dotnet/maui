#nullable enable
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Numerics;

namespace Microsoft.Maui.Graphics
{
	/// <summary>
	/// Represents an RGBA color with floating-point components in the range of 0.0 to 1.0.
	/// </summary>
	/// <remarks>
	/// <see cref="Color"/> is a sealed record type, so equality (via <see cref="Equals(Color?)"/>, <c>==</c>, and <c>!=</c>)
	/// is always value-based, comparing the underlying ARGB representation regardless of how the instance was created.
	/// Sealing prevents subclassing, which guarantees this value-based equality can never be silently broken by a derived type.
	/// </remarks>
	[DebuggerDisplay("Red={Red}, Green={Green}, Blue={Blue}, Alpha={Alpha}")]
	[TypeConverter(typeof(Converters.ColorTypeConverter))]
	[ImmutableObject(true)]
	public sealed record class Color
	{
		/// <summary>
		/// The red component of the color, ranging from 0.0 to 1.0.
		/// </summary>
		public readonly float Red;

		/// <summary>
		/// The green component of the color, ranging from 0.0 to 1.0.
		/// </summary>
		public readonly float Green;

		/// <summary>
		/// The blue component of the color, ranging from 0.0 to 1.0.
		/// </summary>
		public readonly float Blue;

		/// <summary>
		/// The alpha (opacity) component of the color, ranging from 0.0 (transparent) to 1.0 (opaque).
		/// </summary>
		public readonly float Alpha = 1;

		/// <summary>
		/// Initializes a new instance of the <see cref="Color"/> class with default values (black).
		/// </summary>
		public Color()
		{
			// Default Black
			Red = Green = Blue = 0;
		}

		public Color(float gray)
		{
			Red = Green = Blue = gray.Clamp(0, 1);
		}

		public Color(float red, float green, float blue)
		{
			Red = red.Clamp(0, 1);
			Green = green.Clamp(0, 1);
			Blue = blue.Clamp(0, 1);
		}

		public Color(float red, float green, float blue, float alpha)
		{
			Red = red.Clamp(0, 1);
			Green = green.Clamp(0, 1);
			Blue = blue.Clamp(0, 1);
			Alpha = alpha.Clamp(0, 1);
		}

		public Color(byte red, byte green, byte blue)
		{
			Red = (red / 255f).Clamp(0, 1);
			Green = (green / 255f).Clamp(0, 1);
			Blue = (blue / 255f).Clamp(0, 1);
			Alpha = 1.0f;
		}

		public Color(byte red, byte green, byte blue, byte alpha)
		{
			Red = (red / 255f).Clamp(0, 1);
			Green = (green / 255f).Clamp(0, 1);
			Blue = (blue / 255f).Clamp(0, 1);
			Alpha = (alpha / 255f).Clamp(0, 1);
		}

		public Color(int red, int green, int blue)
		{
			Red = (red / 255f).Clamp(0, 1);
			Green = (green / 255f).Clamp(0, 1);
			Blue = (blue / 255f).Clamp(0, 1);
			Alpha = 1.0f;
		}

		public Color(int red, int green, int blue, int alpha)
		{
			Red = (red / 255f).Clamp(0, 1);
			Green = (green / 255f).Clamp(0, 1);
			Blue = (blue / 255f).Clamp(0, 1);
			Alpha = (alpha / 255f).Clamp(0, 1);
		}

		public Color(Vector4 color)
		{
			Red = color.X.Clamp(0, 1);
			Green = color.Y.Clamp(0, 1);
			Blue = color.Z.Clamp(0, 1);
			Alpha = color.W.Clamp(0, 1);
		}

		public override string ToString()
		{
			var r = Red.ToString(CultureInfo.InvariantCulture);
			var g = Green.ToString(CultureInfo.InvariantCulture);
			var b = Blue.ToString(CultureInfo.InvariantCulture);
			var a = Alpha.ToString(CultureInfo.InvariantCulture);
			return $"[Color: Red={r}, Green={g}, Blue={b}, Alpha={a}]";
		}

		public override int GetHashCode() => ToInt();

		/// <summary>
		/// Determines whether the specified <see cref="Color"/> is equal to the current color using byte-precision comparison.
		/// </summary>
		public bool Equals(Color? other)
		{
			if (other is null)
				return false;

			if (EqualityContract != other.EqualityContract)
				return false;

			return ToInt() == other.ToInt();
		}

		[Obsolete("Use ToArgbHex instead.")]
		public string ToHex(bool includeAlpha)
		{
			if (includeAlpha || Alpha < 1)
				return "#" + ToHex(Alpha) + ToHex(Red) + ToHex(Green) + ToHex(Blue);

			return "#" + ToHex(Red) + ToHex(Green) + ToHex(Blue);
		}

		public string ToHex()
		{
			return "#" + ToHex(Red) + ToHex(Green) + ToHex(Blue);
		}

		public string ToArgbHex(bool includeAlpha = false)
		{
			if (includeAlpha || Alpha < 1)
				return "#" + ToHex(Alpha) + ToHex(Red) + ToHex(Green) + ToHex(Blue);

			return "#" + ToHex(Red) + ToHex(Green) + ToHex(Blue);
		}

		public string ToRgbaHex(bool includeAlpha = false)
		{
			if (includeAlpha || Alpha < 1)
				return "#" + ToHex(Red) + ToHex(Green) + ToHex(Blue) + ToHex(Alpha);

			return "#" + ToHex(Red) + ToHex(Green) + ToHex(Blue);
		}

		[Obsolete("Use FromArgb instead.")]
		public static Color FromHex(string colorAsArgbHex) => FromArgb(colorAsArgbHex);

		public Paint AsPaint()
		{
			return new SolidPaint()
			{
				Color = this
			};
		}

		public Color WithAlpha(float alpha)
		{
			if (Math.Abs(alpha - Alpha) < GeometryUtil.Epsilon)
				return this;

			return new Color(Red, Green, Blue, alpha);
		}

		public Color MultiplyAlpha(float multiplyBy)
		{
			return new Color(Red, Green, Blue, Alpha * multiplyBy);
		}

		private static string ToHex(float value)
		{
			var intValue = (int)(255f * value);
			var stringValue = intValue.ToString("X");
			if (stringValue.Length == 1)
				return "0" + stringValue;

			return stringValue;
		}

		public int ToInt()
		{
			ToRgba(out var r, out var g, out var b, out var a);
			int argb = a << 24 | r << 16 | g << 8 | b;
			return argb;
		}

		public uint ToUint() => (uint)ToInt();

		public void ToRgb(out byte r, out byte g, out byte b) =>
			ToRgba(out r, out g, out b, out _);

		public void ToRgba(out byte r, out byte g, out byte b, out byte a)
		{
			a = (byte)(Alpha * 255f);
			r = (byte)(Red * 255f);
			g = (byte)(Green * 255f);
			b = (byte)(Blue * 255f);
		}

		public float GetLuminosity()
		{
			float v = Math.Max(Red, Green);
			v = Math.Max(v, Blue);
			float m = Math.Min(Red, Green);
			m = Math.Min(m, Blue);
			var l = (m + v) / 2.0f;
			if (l <= 0.0)
				return 0;
			return l;
		}

		public Color AddLuminosity(float delta)
		{
			ToHsl(out var h, out var s, out var l);
			l += delta;
			l = l.Clamp(0, 1);
			return FromHsla(h, s, l, Alpha);
		}

		public Color WithLuminosity(float luminosity)
		{
			ToHsl(out var h, out var s, out var l);
			return FromHsla(h, s, luminosity, Alpha);
		}

		public float GetSaturation()
		{
			ToHsl(out var h, out var s, out var l);
			return s;
		}

		public Color WithSaturation(float saturation)
		{
			ToHsl(out var h, out var s, out var l);
			return FromHsla(h, saturation, l, Alpha);
		}

		public float GetHue()
		{
			ToHsl(out var h, out var s, out var l);
			return h;
		}

		public Color WithHue(float hue)
		{
			ToHsl(out var h, out var s, out var l);
			return FromHsla(hue, s, l, Alpha);
		}

		public Color GetComplementary()
		{
			ToHsl(out var h, out var s, out var l);

			// Add 180 (degrees) to get to the other side of the circle.
			h += 0.5f;

			// Ensure still within the bounds of a circle.
			h %= 1.0f;

			return Color.FromHsla(h, s, l);
		}

		public static Color FromHsva(float h, float s, float v, float a)
		{
			(float r, float g, float b) = ColorUtils.ConvertHsvToRgb(h, s, v);
			return new Color(r, g, b, a);
		}

		public static Color FromUint(uint argb)
		{
			return FromRgba((byte)((argb & 0x00ff0000) >> 0x10), (byte)((argb & 0x0000ff00) >> 0x8), (byte)(argb & 0x000000ff), (byte)((argb & 0xff000000) >> 0x18));
		}

		public static Color FromInt(int argb)
		{
			return FromRgba((byte)((argb & 0x00ff0000) >> 0x10), (byte)((argb & 0x0000ff00) >> 0x8), (byte)(argb & 0x000000ff), (byte)((argb & 0xff000000) >> 0x18));
		}

		public static Color FromRgb(byte red, byte green, byte blue)
		{
			return new Color(red / 255f, green / 255f, blue / 255f, 1f);
		}

		public static Color FromRgba(byte red, byte green, byte blue, byte alpha)
		{
			return new Color(red / 255f, green / 255f, blue / 255f, alpha / 255f);
		}

		public static Color FromRgb(int red, int green, int blue)
		{
			return new Color(red / 255f, green / 255f, blue / 255f, 1f);
		}

		public static Color FromRgba(int red, int green, int blue, int alpha)
		{
			return new Color(red / 255f, green / 255f, blue / 255f, alpha / 255f);
		}

		public static Color FromRgb(float red, float green, float blue)
		{
			return Color.FromRgba(red, green, blue, 1);
		}

		public static Color FromRgb(double red, double green, double blue)
		{
			return Color.FromRgba(red, green, blue, 1);
		}

		public static Color FromRgba(float r, float g, float b, float a)
		{
			return new Color(r, g, b, a);
		}

		public static Color FromRgba(double r, double g, double b, double a)
		{
			return new Color((float)r, (float)g, (float)b, (float)a);
		}

		public static Color FromRgba(string colorAsHex) => FromRgba(colorAsHex != null ? colorAsHex.AsSpan() : default);

		static Color FromRgba(ReadOnlySpan<char> colorAsHex)
		{
			var (r, g, b, a) = ColorUtils.FromRgba(colorAsHex);
			return new Color(r, g, b, a);
		}

		public static Color FromArgb(string colorAsHex) => FromArgb(colorAsHex != null ? colorAsHex.AsSpan() : default);

		static Color FromArgb(ReadOnlySpan<char> colorAsHex)
		{
			var (r, g, b, a) = ColorUtils.FromArgb(colorAsHex);
			return new Color(r, g, b, a);
		}

		public static Color FromHsla(float h, float s, float l, float a = 1)
		{
			var (r, g, b) = ColorUtils.ConvertHslToRgb(h, s, l);
			return new Color(r, g, b, a);
		}

		public static Color FromHsla(double h, double s, double l, double a = 1)
		{
			var (r, g, b) = ColorUtils.ConvertHslToRgb((float)h, (float)s, (float)l);
			return new Color(r, g, b, (float)a);
		}

		public static Color FromHsv(float h, float s, float v)
		{
			return FromHsva(h, s, v, 1f);
		}

		public static Color FromHsva(int h, int s, int v, int a)
		{
			return FromHsva(h / 360f, s / 100f, v / 100f, a / 100f);
		}

		public static Color FromHsv(int h, int s, int v)
		{
			return FromHsva(h / 360f, s / 100f, v / 100f, 1f);
		}

		public void ToHsl(out float h, out float s, out float l)
		{
			var r = Red;
			var g = Green;
			var b = Blue;

			float v = Math.Max(r, g);
			v = Math.Max(v, b);

			float m = Math.Min(r, g);
			m = Math.Min(m, b);

			l = (m + v) / 2.0f;
			if (l <= 0.0)
			{
				h = s = l = 0;
				return;
			}
			float vm = v - m;
			s = vm;

			if (s > 0.0)
			{
				s /= l <= 0.5f ? v + m : 2.0f - v - m;
			}
			else
			{
				h = 0;
				s = 0;
				return;
			}

			float r2 = (v - r) / vm;
			float g2 = (v - g) / vm;
			float b2 = (v - b) / vm;

			if (r == v)
			{
				h = g == m ? 5.0f + b2 : 1.0f - g2;
			}
			else if (g == v)
			{
				h = b == m ? 1.0f + r2 : 3.0f - b2;
			}
			else
			{
				h = r == m ? 3.0f + g2 : 5.0f - r2;
			}
			h /= 6.0f;
		}

		// Supported inputs
		// HEX		#rgb, #argb, #rrggbb, #aarrggbb
		// RGB		rgb(255,0,0), rgb(100%,0%,0%)					values in range 0-255 or 0%-100%
		// RGBA		rgba(255, 0, 0, 0.8), rgba(100%, 0%, 0%, 0.8)	opacity is 0.0-1.0
		// HSL		hsl(120, 100%, 50%)								h is 0-360, s and l are 0%-100%
		// HSLA		hsla(120, 100%, 50%, .8)						opacity is 0.0-1.0
		// HSV		hsv(120, 100%, 50%)								h is 0-360, s and v are 0%-100%
		// HSVA		hsva(120, 100%, 50%, .8)						opacity is 0.0-1.0
		// Predefined color											case insensitive

		public static Color Parse(string value)
		{
			if (TryParse(value, out var c) && c != default)
				return c;

			throw new InvalidOperationException($"Cannot convert \"{value}\" into {typeof(Color)}");
		}

		public static bool TryParse(string value, out Color color) => TryParse(value != null ? value.AsSpan() : default, out color);

		static bool TryParse(ReadOnlySpan<char> value, out Color color)
		{
			if (ColorUtils.TryParse(value, out float red, out float green, out float blue, out float alpha))
			{
				color = new Color(red, green, blue, alpha);
				return true;
			}

			color = GetNamedColor(value)!;
			return color is not null;
		}

		static Color? GetNamedColor(ReadOnlySpan<char> value)
		{
			int low = 0;
			int high = NamedColorOffsets.Length - 2;
			while (low <= high)
			{
				int middle = (low + high) / 2;
				int start = NamedColorOffsets[middle];
				var name = NamedColorNames.Slice(start, NamedColorOffsets[middle + 1] - start);
				int comparison = CompareColorName(value, name);
				if (comparison == 0)
					return NamedColors.Values[middle];

				if (comparison < 0)
					high = middle - 1;
				else
					low = middle + 1;
			}

			// "default", like any unrecognized name, represents a null color.
			return null;
		}

		static int CompareColorName(ReadOnlySpan<char> value, ReadOnlySpan<byte> name)
		{
			int length = Math.Min(value.Length, name.Length);
			for (int i = 0; i < length; i++)
			{
				int character = value[i];
				if ((uint)(character - 'A') <= 'Z' - 'A')
					character |= 0x20;
				else if (character >= 0x80)
					character = char.ToLowerInvariant((char)character);

				int difference = character - name[i];
				if (difference != 0)
					return difference;
			}

			return value.Length - name.Length;
		}

		// Sorted names, offsets (including the end offset), and Values must stay in the same order.
		static ReadOnlySpan<byte> NamedColorNames =>
			"aliceblueantiquewhiteaquaaquamarineazurebeigebisqueblackblanchedalmondbluebluevioletbrownburlywoodcadetbluechartreusechocolatecoralcornflowerbluecornsilkcrimsoncyandarkbluedarkcyandarkgoldenroddarkgraydarkgreendarkgreydarkkhakidarkmagentadarkolivegreendarkorangedarkorchiddarkreddarksalmondarkseagreendarkslatebluedarkslategraydarkslategreydarkturquoisedarkvioletdeeppinkdeepskybluedimgraydimgreydodgerbluefirebrickfloralwhiteforestgreenfuchsiagainsboroghostwhitegoldgoldenrodgraygreengreenyellowgreyhoneydewhotpinkindianredindigoivorykhakilavenderlavenderblushlawngreenlemonchiffonlightbluelightcorallightcyanlightgoldenrodyellowlightgraylightgreenlightgreylightpinklightsalmonlightseagreenlightskybluelightslategraylightslategreylightsteelbluelightyellowlimelimegreenlinenmagentamaroonmediumaquamarinemediumbluemediumorchidmediumpurplemediumseagreenmediumslatebluemediumspringgreenmediumturquoisemediumvioletredmidnightbluemintcreammistyrosemoccasinnavajowhitenavyoldlaceoliveolivedraborangeorangeredorchidpalegoldenrodpalegreenpaleturquoisepalevioletredpapayawhippeachpuffperupinkplumpowderbluepurpleredrosybrownroyalbluesaddlebrownsalmonsandybrownseagreenseashellsiennasilverskyblueslateblueslategrayslategreysnowspringgreensteelbluetantealthistletomatotransparentturquoisevioletwheatwhitewhitesmokeyellowyellowgreen"u8;

		static ReadOnlySpan<ushort> NamedColorOffsets =>
		[
			0, 9, 21, 25, 35, 40, 45, 51, 56, 70, 74, 84, 89, 98, 107, 117, 126, 131, 145, 153,
			160, 164, 172, 180, 193, 201, 210, 218, 227, 238, 252, 262, 272, 279, 289, 301, 314, 327, 340, 353,
			363, 371, 382, 389, 396, 406, 415, 426, 437, 444, 453, 463, 467, 476, 480, 485, 496, 500, 508, 515,
			524, 530, 535, 540, 548, 561, 570, 582, 591, 601, 610, 630, 639, 649, 658, 667, 678, 691, 703, 717,
			731, 745, 756, 760, 769, 774, 781, 787, 803, 813, 825, 837, 851, 866, 883, 898, 913, 925, 934, 943,
			951, 962, 966, 973, 978, 987, 993, 1002, 1008, 1021, 1030, 1043, 1056, 1066, 1075, 1079, 1083, 1087, 1097, 1103,
			1106, 1115, 1124, 1135, 1141, 1151, 1159, 1167, 1173, 1179, 1186, 1195, 1204, 1213, 1217, 1228, 1237, 1240, 1244, 1251,
			1257, 1268, 1277, 1283, 1288, 1293, 1303, 1309, 1320
		];

		static class NamedColors
		{
			// A separate type initializes the table only when a named color is found.
			internal static readonly Color[] Values =
			[
				Colors.AliceBlue, Colors.AntiqueWhite, Colors.Aqua, Colors.Aquamarine, Colors.Azure,
				Colors.Beige, Colors.Bisque, Colors.Black, Colors.BlanchedAlmond, Colors.Blue,
				Colors.BlueViolet, Colors.Brown, Colors.BurlyWood, Colors.CadetBlue, Colors.Chartreuse,
				Colors.Chocolate, Colors.Coral, Colors.CornflowerBlue, Colors.Cornsilk, Colors.Crimson,
				Colors.Cyan, Colors.DarkBlue, Colors.DarkCyan, Colors.DarkGoldenrod, Colors.DarkGray,
				Colors.DarkGreen, Colors.DarkGrey, Colors.DarkKhaki, Colors.DarkMagenta, Colors.DarkOliveGreen,
				Colors.DarkOrange, Colors.DarkOrchid, Colors.DarkRed, Colors.DarkSalmon, Colors.DarkSeaGreen,
				Colors.DarkSlateBlue, Colors.DarkSlateGray, Colors.DarkSlateGrey, Colors.DarkTurquoise, Colors.DarkViolet,
				Colors.DeepPink, Colors.DeepSkyBlue, Colors.DimGray, Colors.DimGrey, Colors.DodgerBlue,
				Colors.Firebrick, Colors.FloralWhite, Colors.ForestGreen, Colors.Fuchsia, Colors.Gainsboro,
				Colors.GhostWhite, Colors.Gold, Colors.Goldenrod, Colors.Gray, Colors.Green,
				Colors.GreenYellow, Colors.Grey, Colors.Honeydew, Colors.HotPink, Colors.IndianRed,
				Colors.Indigo, Colors.Ivory, Colors.Khaki, Colors.Lavender, Colors.LavenderBlush,
				Colors.LawnGreen, Colors.LemonChiffon, Colors.LightBlue, Colors.LightCoral, Colors.LightCyan,
				Colors.LightGoldenrodYellow, Colors.LightGray, Colors.LightGreen, Colors.LightGrey, Colors.LightPink,
				Colors.LightSalmon, Colors.LightSeaGreen, Colors.LightSkyBlue, Colors.LightSlateGray, Colors.LightSlateGrey,
				Colors.LightSteelBlue, Colors.LightYellow, Colors.Lime, Colors.LimeGreen, Colors.Linen,
				Colors.Magenta, Colors.Maroon, Colors.MediumAquamarine, Colors.MediumBlue, Colors.MediumOrchid,
				Colors.MediumPurple, Colors.MediumSeaGreen, Colors.MediumSlateBlue, Colors.MediumSpringGreen, Colors.MediumTurquoise,
				Colors.MediumVioletRed, Colors.MidnightBlue, Colors.MintCream, Colors.MistyRose, Colors.Moccasin,
				Colors.NavajoWhite, Colors.Navy, Colors.OldLace, Colors.Olive, Colors.OliveDrab,
				Colors.Orange, Colors.OrangeRed, Colors.Orchid, Colors.PaleGoldenrod, Colors.PaleGreen,
				Colors.PaleTurquoise, Colors.PaleVioletRed, Colors.PapayaWhip, Colors.PeachPuff, Colors.Peru,
				Colors.Pink, Colors.Plum, Colors.PowderBlue, Colors.Purple, Colors.Red,
				Colors.RosyBrown, Colors.RoyalBlue, Colors.SaddleBrown, Colors.Salmon, Colors.SandyBrown,
				Colors.SeaGreen, Colors.SeaShell, Colors.Sienna, Colors.Silver, Colors.SkyBlue,
				Colors.SlateBlue, Colors.SlateGray, Colors.SlateGrey, Colors.Snow, Colors.SpringGreen,
				Colors.SteelBlue, Colors.Tan, Colors.Teal, Colors.Thistle, Colors.Tomato,
				Colors.Transparent, Colors.Turquoise, Colors.Violet, Colors.Wheat, Colors.White,
				Colors.WhiteSmoke, Colors.Yellow, Colors.YellowGreen
			];
		}

		public static implicit operator Color(Vector4 color) => new Color(color);
	}
}
