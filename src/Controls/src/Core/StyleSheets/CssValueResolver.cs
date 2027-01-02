using System;
using System.Globalization;

namespace Microsoft.Maui.Controls.StyleSheets
{
	static class CssValueResolver
	{
		const double RootFontSize = 16.0;
		const int MaxCalcNesting = 32;

		/// <summary>
		/// Converts lengths (<c>px</c>, <c>rem</c>, <c>em</c>) and <c>calc()</c> to device-independent units, in each
		/// space-separated part of the value (e.g. <c>margin: 0.5rem 1rem</c>). Parts that aren't lengths are kept as they are.
		/// <c>rem</c> and <c>em</c> are relative to a 16-unit font size.
		/// </summary>
		public static string ResolveUnits(string value, bool commaSeparated = false)
		{
			if (string.IsNullOrEmpty(value))
				return value;

			var remaining = value.AsSpan().Trim();
			var first = ReadShorthandToken(ref remaining, commaSeparated);
			if (remaining.TrimStart().IsEmpty)
				return commaSeparated ? ResolveUnitsOfPart(first.ToString()) : ResolveUnitsOfPart(value);

			var parts = new System.Collections.Generic.List<string> { ResolveUnitsOfPart(first.ToString()) };
			while (!remaining.TrimStart().IsEmpty)
				parts.Add(ResolveUnitsOfPart(ReadShorthandToken(ref remaining, commaSeparated).ToString()));
			return string.Join(" ", parts);
		}

		static string ResolveUnitsOfPart(string value)
		{
			var text = value.AsSpan().Trim();
			if (text.StartsWith("calc(".AsSpan(), StringComparison.OrdinalIgnoreCase))
			{
				if (TryEvaluateCalc(text, allowLengths: true, out var result)
					&& !double.IsNaN(result) && !double.IsInfinity(result))
					return result.ToString(CultureInfo.InvariantCulture);
				return value;
			}

			if (TryReadUnit(ref text, out var multiplier) && TryParseNumber(text, out var number))
				return (number * multiplier).ToString(CultureInfo.InvariantCulture);
			return value;
		}

		internal static bool TryResolveMultiplier(string value, out double multiplier)
		{
			var text = value.AsSpan().Trim();
			var parsed = text.StartsWith("calc(".AsSpan(), StringComparison.OrdinalIgnoreCase)
				? TryEvaluateCalc(text, allowLengths: false, out multiplier)
				: TryParseNumber(text, out multiplier);
			return parsed && multiplier >= 0 && !double.IsInfinity(multiplier);
		}

		static bool TryEvaluateCalc(ReadOnlySpan<char> text, bool allowLengths, out double result)
		{
			text = text.Slice(5);
			return TryEvaluateSum(ref text, 0, allowLengths, out result) && text.SequenceEqual(")".AsSpan());
		}

		static bool TryEvaluateSum(ref ReadOnlySpan<char> text, int depth, bool allowLengths, out double result)
		{
			if (!TryEvaluateProduct(ref text, depth, allowLengths, out result))
				return false;

			while (!text.IsEmpty && text[0] is '+' or '-')
			{
				char op = text[0];
				text = text.Slice(1);
				if (!TryEvaluateProduct(ref text, depth, allowLengths, out var right))
					return false;
				result = op == '+' ? result + right : result - right;
			}
			return true;
		}

		static bool TryEvaluateProduct(ref ReadOnlySpan<char> text, int depth, bool allowLengths, out double result)
		{
			if (!TryEvaluateOperand(ref text, depth, allowLengths, out result))
				return false;

			while (!text.IsEmpty && text[0] is '*' or '/')
			{
				char op = text[0];
				text = text.Slice(1);
				if (!TryEvaluateOperand(ref text, depth, allowLengths, out var right) || (op == '/' && right == 0))
					return false;
				result = op == '*' ? result * right : result / right;
			}
			return true;
		}

		static bool TryEvaluateOperand(ref ReadOnlySpan<char> text, int depth, bool allowLengths, out double result)
		{
			result = 0;
			text = text.TrimStart();
			if (text.IsEmpty)
				return false;

			var groupStartLength = text[0] == '(' ? 1
				: text.StartsWith("calc(".AsSpan(), StringComparison.OrdinalIgnoreCase) ? 5 : 0;
			if (groupStartLength != 0)
			{
				if (depth >= MaxCalcNesting)
					return false;
				text = text.Slice(groupStartLength);
				if (!TryEvaluateSum(ref text, depth + 1, allowLengths, out result) || text.IsEmpty || text[0] != ')')
					return false;
				text = text.Slice(1).TrimStart();
				return true;
			}

			int end = text[0] is '+' or '-' ? 1 : 0;
			for (; end < text.Length; end++)
			{
				char c = text[end];
				if (char.IsWhiteSpace(c) || c is '(' or ')' or '*' or '/'
					|| ((c is '+' or '-') && (end == 0 || text[end - 1] is not ('e' or 'E'))))
					break;
			}
			var token = text.Slice(0, end);
			text = text.Slice(end).TrimStart();
			if (TryReadUnit(ref token, out var multiplier) && !allowLengths)
				return false;
			if (!TryParseNumber(token, out var number))
				return false;
			result = number * multiplier;
			return true;
		}

		static bool TryReadUnit(ref ReadOnlySpan<char> text, out double multiplier)
		{
			multiplier = 1;
			if (text.EndsWith("rem".AsSpan(), StringComparison.OrdinalIgnoreCase))
			{
				text = text.Slice(0, text.Length - 3);
				multiplier = RootFontSize;
			}
			else if (text.EndsWith("em".AsSpan(), StringComparison.OrdinalIgnoreCase))
			{
				text = text.Slice(0, text.Length - 2);
				multiplier = RootFontSize;
			}
			else if (text.EndsWith("px".AsSpan(), StringComparison.OrdinalIgnoreCase))
				text = text.Slice(0, text.Length - 2);
			else
				return false;
			return true;
		}

		static bool TryParseNumber(ReadOnlySpan<char> text, out double result)
			=> double.TryParse(
#if NETSTANDARD2_0
				text.ToString(),
#else
				text,
#endif
				NumberStyles.Float, CultureInfo.InvariantCulture, out result);

		internal static ReadOnlySpan<char> ReadShorthandToken(ref ReadOnlySpan<char> value, bool commaSeparated = false)
		{
			value = value.TrimStart();
			if (commaSeparated)
			{
				while (!value.IsEmpty && value[0] == ',')
					value = value.Slice(1).TrimStart();
			}
			int depth = 0;
			int end = 0;
			char quote = '\0';
			for (; end < value.Length; end++)
			{
				char c = value[end];
				if (quote != '\0')
				{
					if (c == '\\' && end + 1 < value.Length)
						end++;
					else if (c == quote)
						quote = '\0';
					continue;
				}
				if (depth == 0 && (char.IsWhiteSpace(c) || (commaSeparated && c == ',')))
					break;
				if (c is '\'' or '"')
					quote = c;
				else if (c == '(')
					depth++;
				else if (c == ')' && depth > 0)
					depth--;
			}
			var token = value.Slice(0, end);
			value = value.Slice(end);
			return token;
		}
	}
}
