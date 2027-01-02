#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using Microsoft.Extensions.Logging;
using Microsoft.Maui.Graphics;

namespace Microsoft.Maui.Controls.StyleSheets
{
	/// <summary>Expands the <c>font</c> and <c>border</c> shorthands into the properties MAUI supports.</summary>
	static class CssShorthands
	{
		public static bool TryExpand(string name, string value, bool important, List<CssDeclaration> declarations)
		{
			switch (name)
			{
				case "font":
					return TryExpandFont(value, important, declarations);
				case "border":
					return TryExpandBorder(value, important, declarations);
				default:
					return false;
			}
		}

		// Optional style, variant and weight (in any order), then size[/line-height] family[, family]*
		static bool TryExpandFont(string value, bool important, List<CssDeclaration> declarations)
		{
			if (IsCssWideKeyword(value))
			{
				declarations.Add(new CssDeclaration("font-style", value, important));
				declarations.Add(new CssDeclaration("font-weight", value, important));
				declarations.Add(new CssDeclaration("font-size", value, important));
				declarations.Add(new CssDeclaration("line-height", value, important));
				declarations.Add(new CssDeclaration("font-family", value, important));
				return true;
			}

			var tokens = new List<string>();
			var remaining = value.AsSpan();
			while (!remaining.TrimStart().IsEmpty)
				tokens.Add(CssValueResolver.ReadShorthandToken(ref remaining).ToString());

			string? style = null, weight = null, size = null, lineHeight = null;
			var i = 0;
			for (; i < tokens.Count; i++)
			{
				var token = tokens[i];
				if (Is(token, "normal"))
					continue;
				if (Is(token, "italic") || Is(token, "oblique"))
					style = token;
				else if (Is(token, "small-caps"))
					continue;
				else if (Is(token, "bold") || Is(token, "bolder") || Is(token, "lighter"))
					weight = token;
				else if (IsNumericWeight(token) && HasFollowingFontSize(tokens, i + 1))
					weight = token;
				else if (IsSize(token))
				{
					var slash = FindLineHeightSeparator(token);
					size = slash < 0 ? token : token.Substring(0, slash);
					if (slash >= 0)
						lineHeight = token.Substring(slash + 1);
					else if (i + 1 < tokens.Count && tokens[i + 1].StartsWith("/", StringComparison.Ordinal))
						lineHeight = tokens[++i].Substring(1);
					if (lineHeight is { Length: 0 } && i + 1 < tokens.Count)
						lineHeight = tokens[++i];
					i++;
					break;
				}
				else
					return false;
			}

			// The size and the family are required.
			if (size == null || i >= tokens.Count)
				return false;

			var resolvedSize = CssValueResolver.ResolveUnits(size);
			if (!double.TryParse(resolvedSize, NumberStyles.Float, CultureInfo.InvariantCulture, out var fontSize)
				|| !double.IsFinite(fontSize) || fontSize < 0)
			{
				MauiLogger<StyleSheet>.Log(LogLevel.Warning, $"CSS: font shorthand with invalid font size '{size}' is ignored.");
				return false;
			}

			declarations.Add(new CssDeclaration("font-style", style ?? "normal", important));
			declarations.Add(new CssDeclaration("font-weight", weight ?? "normal", important));
			declarations.Add(new CssDeclaration("font-size", resolvedSize, important));
			declarations.Add(new CssDeclaration("line-height", lineHeight == null || Is(lineHeight, "normal") ? "initial" : lineHeight, important));
			declarations.Add(new CssDeclaration("font-family", string.Join(" ", tokens.GetRange(i, tokens.Count - i)), important));
			return true;
		}

		// [width] [style] [color], in any order
		static bool TryExpandBorder(string value, bool important, List<CssDeclaration> declarations)
		{
			if (IsCssWideKeyword(value))
			{
				declarations.Add(new CssDeclaration("border-width", value, important));
				declarations.Add(new CssDeclaration("border-color", value, important));
				return true;
			}

			string? width = null, color = null;
			var hasStyle = false;
			var suppressBorder = false;
			var remaining = value.AsSpan();
			while (!remaining.TrimStart().IsEmpty)
			{
				var token = CssValueResolver.ReadShorthandToken(ref remaining).ToString();
				if (IsBorderStyle(token))
				{
					hasStyle = true;
					suppressBorder = Is(token, "none") || Is(token, "hidden");
					continue;
				}
				if (Is(token, "thin"))
					width = "1";
				else if (Is(token, "medium"))
					width = "3";
				else if (Is(token, "thick"))
					width = "5";
				else if (IsSize(token))
					width = token;
				else
					color = token;
			}

			if (suppressBorder)
				width = "0";
			if (width == null && color == null && !hasStyle)
				return false;
			// A value that cannot be a CSS border component must not reset its companion.
			if (width != null || color == null || Color.TryParse(color, out _))
				declarations.Add(new CssDeclaration("border-width", width ?? "initial", important));
			if (color != null || width == null || double.TryParse(CssValueResolver.ResolveUnits(width), NumberStyles.Float, CultureInfo.InvariantCulture, out _))
				declarations.Add(new CssDeclaration("border-color", color ?? "initial", important));
			return true;
		}

		static bool Is(string token, string keyword) => string.Equals(token, keyword, StringComparison.OrdinalIgnoreCase);

		static bool IsCssWideKeyword(string value)
			=> Is(value, "initial") || Is(value, "inherit") || Is(value, "unset") || Is(value, "revert");

		static bool IsNumericWeight(string token)
			=> int.TryParse(token, NumberStyles.Integer, CultureInfo.InvariantCulture, out var weight) && weight >= 1 && weight <= 1000;

		static bool HasFollowingFontSize(List<string> tokens, int index)
		{
			// A bare number can also be the size. Look past optional modifiers before deciding.
			for (; index < tokens.Count; index++)
			{
				var token = tokens[index];
				if (!Is(token, "normal") && !Is(token, "italic") && !Is(token, "oblique") && !Is(token, "small-caps"))
					return IsSize(token);
			}
			return false;
		}

		static bool IsSize(string token)
		{
			var slash = FindLineHeightSeparator(token);
			var size = slash < 0 ? token : token.Substring(0, slash);
			if (size.StartsWith("calc(", StringComparison.OrdinalIgnoreCase))
				return true;
			var resolved = CssValueResolver.ResolveUnits(size);
			return double.TryParse(resolved, NumberStyles.Float, CultureInfo.InvariantCulture, out _);
		}

		static int FindLineHeightSeparator(string token)
		{
			var depth = 0;
			for (var i = 0; i < token.Length; i++)
			{
				switch (token[i])
				{
					case '(':
						depth++;
						break;
					case ')' when depth > 0:
						depth--;
						break;
					case '/' when depth == 0:
						return i;
				}
			}
			return -1;
		}

		static bool IsBorderStyle(string token)
			=> Is(token, "none") || Is(token, "hidden") || Is(token, "solid") || Is(token, "dashed") || Is(token, "dotted")
			|| Is(token, "double") || Is(token, "groove") || Is(token, "ridge") || Is(token, "inset") || Is(token, "outset");
	}
}
