using System;
using System.Globalization;

namespace Microsoft.Maui.Controls.StyleSheets
{
	static class CssValueResolver
	{
		const double RootFontSize = 16.0;
		const int MaxCalcNesting = 32;

		public static string ResolveUnits(string value)
		{
			if (string.IsNullOrEmpty(value))
				return value;

			var text = value.AsSpan().Trim();
			if (text.StartsWith("calc(".AsSpan(), StringComparison.OrdinalIgnoreCase))
			{
				text = text.Slice(5);
				if (TryEvaluateSum(ref text, 0, out var result) && text.SequenceEqual(")".AsSpan())
					&& !double.IsNaN(result) && !double.IsInfinity(result))
					return result.ToString(CultureInfo.InvariantCulture);
				return value;
			}

			if (TryReadUnit(ref text, out var multiplier) && TryParseNumber(text, out var number))
				return (number * multiplier).ToString(CultureInfo.InvariantCulture);
			return value;
		}

		static bool TryEvaluateSum(ref ReadOnlySpan<char> text, int depth, out double result)
		{
			if (!TryEvaluateProduct(ref text, depth, out result))
				return false;

			while (!text.IsEmpty && text[0] is '+' or '-')
			{
				char op = text[0];
				text = text.Slice(1);
				if (!TryEvaluateProduct(ref text, depth, out var right))
					return false;
				result = op == '+' ? result + right : result - right;
			}
			return true;
		}

		static bool TryEvaluateProduct(ref ReadOnlySpan<char> text, int depth, out double result)
		{
			if (!TryEvaluateOperand(ref text, depth, out result))
				return false;

			while (!text.IsEmpty && text[0] is '*' or '/')
			{
				char op = text[0];
				text = text.Slice(1);
				if (!TryEvaluateOperand(ref text, depth, out var right) || (op == '/' && right == 0))
					return false;
				result = op == '*' ? result * right : result / right;
			}
			return true;
		}

		static bool TryEvaluateOperand(ref ReadOnlySpan<char> text, int depth, out double result)
		{
			result = 0;
			text = text.TrimStart();
			if (text.IsEmpty)
				return false;

			if (text[0] == '(')
			{
				if (depth >= MaxCalcNesting)
					return false;
				text = text.Slice(1);
				if (!TryEvaluateSum(ref text, depth + 1, out result) || text.IsEmpty || text[0] != ')')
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
			TryReadUnit(ref token, out var multiplier);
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

		internal static ReadOnlySpan<char> ReadShorthandToken(ref ReadOnlySpan<char> value)
		{
			value = value.TrimStart();
			int depth = 0;
			int end = 0;
			for (; end < value.Length; end++)
			{
				char c = value[end];
				if (depth == 0 && char.IsWhiteSpace(c))
					break;
				if (c == '(')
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
