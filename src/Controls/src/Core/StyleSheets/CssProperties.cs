#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Microsoft.Extensions.Logging;
using Microsoft.Maui.Controls.Internals;

namespace Microsoft.Maui.Controls.StyleSheets
{
	/// <summary>Property-specific value handling for enhanced CSS (<c>MauiEnhancedCssEnabled</c>).</summary>
	static class CssProperties
	{
		const int MaxCachedValues = 4096;
		static readonly Dictionary<(BindableProperty Property, Type Target, string Value), object?> s_convertedValues = new();

		/// <summary>Whether the property is inherited by descendants that don't declare it (e.g. <c>color</c>, <c>font-size</c>).</summary>
		public static bool IsInherited(string name)
		{
			if (!Internals.Registrar.StyleProperties.TryGetValue(name, out var attributes))
				return false;
			foreach (var attribute in attributes)
			{
				if (attribute.Inherited)
					return true;
			}
			return false;
		}

		/// <summary>Converts CSS units and keywords to values the property's type converter accepts. Returns <see langword="null"/> for an invalid value.</summary>
		public static string? NormalizeValue(string name, BindableProperty property, string value)
		{
			if (name == "line-height")
			{
				// MAUI accepts a multiplier, not an absolute line height.
				if (CssValueResolver.TryResolveMultiplier(value, out var multiplier))
					return multiplier.ToString(CultureInfo.InvariantCulture);
				MauiLogger<StyleSheet>.Log(LogLevel.Warning, $"CSS: '{name}: {value}' is ignored; line-height requires a unitless multiplier.");
				return null;
			}
			var type = property.ReturnType;
			if (type == typeof(double) || type == typeof(float) || type == typeof(int)
				|| type == typeof(Thickness) || type == typeof(CornerRadius) || type == typeof(DoubleCollection)
				|| (name == "border-radius" && property == Border.StrokeShapeProperty))
			{
				value = CssValueResolver.ResolveUnits(value, commaSeparated: type == typeof(DoubleCollection));
				if (value.IndexOf("calc(", StringComparison.OrdinalIgnoreCase) >= 0)
				{
					MauiLogger<StyleSheet>.Log(LogLevel.Warning, $"CSS: invalid calc() in '{name}: {value}' is ignored.");
					return null;
				}
			}

			switch (name)
			{
				case "font-weight":
					if (CssCascade.IsKeyword(value, "bold") || CssCascade.IsKeyword(value, "bolder"))
						return nameof(FontAttributes.Bold);
					if (CssCascade.IsKeyword(value, "normal") || CssCascade.IsKeyword(value, "lighter"))
						return nameof(FontAttributes.None);
					if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var weight) && weight >= 1 && weight <= 1000)
						return weight >= 600 ? nameof(FontAttributes.Bold) : nameof(FontAttributes.None);
					return null;
				case "font-style":
					if (CssCascade.IsKeyword(value, "italic") || CssCascade.IsKeyword(value, "oblique"))
						return nameof(FontAttributes.Italic);
					if (CssCascade.IsKeyword(value, "normal"))
						return nameof(FontAttributes.None);
					return value;
				case "font-family":
					return FirstFontFamily(value);
				case "stroke-linecap" when CssCascade.IsKeyword(value, "butt"):
					return nameof(Shapes.PenLineCap.Flat);
				case "overflow-wrap":
					if (CssCascade.IsKeyword(value, "normal"))
						return nameof(LineBreakMode.WordWrap);
					if (CssCascade.IsKeyword(value, "break-word") || CssCascade.IsKeyword(value, "anywhere"))
						return nameof(LineBreakMode.CharacterWrap);
					return value;
				default:
					return value;
			}
		}

		// MAUI takes a single font family: use the first one of a CSS fallback list, without quotes.
		static string FirstFontFamily(string value)
		{
			var family = value;
			var quote = family.Length > 0 ? family[0] : '\0';
			if (quote == '"' || quote == '\'')
			{
				StringBuilder? unescaped = null;
				var start = 1;
				var end = start;
				for (; end < family.Length && family[end] != quote; end++)
				{
					if (family[end] != '\\' || end + 1 == family.Length)
						continue;

					var escaped = family[end + 1];
					if (escaped == quote || escaped == '\\')
					{
						(unescaped ??= new StringBuilder()).Append(family, start, end - start).Append(escaped);
						start = end + 2;
					}
					end++;
				}
				return unescaped == null
					? family.Substring(1, end - 1)
					: unescaped.Append(family, start, end - start).ToString();
			}
			var comma = family.IndexOf(",", StringComparison.Ordinal);
			return (comma < 0 ? family : family.Substring(0, comma)).Trim();
		}

		public static object? Convert(VisualElement target, string value, BindableProperty property)
		{
			var key = (property, target.GetType(), value);
			lock (s_convertedValues)
			{
				if (s_convertedValues.TryGetValue(key, out var converted))
					return converted;
			}
			var result = Style.Convert(target, value, property);
			// Mutable values (brushes, collections, ...) aren't shared between elements.
			if (CanShareConversion(result))
			{
				lock (s_convertedValues)
				{
					if (s_convertedValues.Count < MaxCachedValues)
						s_convertedValues[key] = result;
				}
			}
			return result;
		}

		internal static bool CanShareConversion(object? value) => value is null or string or ValueType or Graphics.Color;
	}
}
