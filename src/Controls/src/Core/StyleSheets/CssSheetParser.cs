#nullable enable
using System;
using System.Collections.Generic;
using System.Text;

namespace Microsoft.Maui.Controls.StyleSheets
{
	/// <summary>A style rule read by <see cref="CssSheetParser"/>: a selector, its declarations, and the condition of the enclosing <c>@media</c> rule.</summary>
	sealed class CssParsedRule
	{
		public CssParsedRule(string selector, string? media, List<KeyValuePair<string, string>> declarations, int position)
		{
			Selector = selector;
			Media = media;
			Declarations = declarations;
			Position = position;
		}

		public string Selector { get; }
		public string? Media { get; }

		/// <summary>Property names and values, in source order. Values keep a trailing <c>!important</c>.</summary>
		public List<KeyValuePair<string, string>> Declarations { get; }

		/// <summary>Offset of the selector in the parsed text.</summary>
		public int Position { get; }
	}

	readonly struct CssParseIssue
	{
		public CssParseIssue(int position, string message)
		{
			Position = position;
			Message = message;
		}

		public int Position { get; }
		public string Message { get; }
	}

	sealed class CssParsedSheet
	{
		public List<string> Imports { get; } = new List<string>();
		public List<CssParsedRule> Rules { get; } = new List<CssParsedRule>();

		/// <summary>Content that is skipped, as a browser would skip it. Nothing here makes the stylesheet fail to load.</summary>
		public List<CssParseIssue> Issues { get; } = new List<CssParseIssue>();
	}

	/// <summary>
	/// Reads stylesheets for enhanced CSS (<c>MauiEnhancedCssEnabled</c>): style rules, <c>@media</c> blocks and
	/// <c>@import</c>. Like a browser, it never throws: content it can't read is skipped and reported in
	/// <see cref="CssParsedSheet.Issues"/>. Selectors and values are only tokenized here.
	/// The XAML source generator compiles stylesheets with this same code.
	/// </summary>
	static class CssSheetParser
	{
		public static CssParsedSheet Parse(string css, int issueLimit = int.MaxValue)
		{
			if (css == null)
				throw new ArgumentNullException(nameof(css));
			var parser = new Parser(css, issueLimit);
			parser.ParseSheet();
			return parser.Result;
		}

		/// <summary>Splits a declaration value into its value and whether it ends with <c>!important</c>.</summary>
		public static string GetValue(string value, out bool important)
		{
			important = false;
			var end = value.Length;
			while (end > 0 && char.IsWhiteSpace(value[end - 1]))
				end--;
			const string Important = "important";
			if (end < Important.Length + 1
				|| string.Compare(value, end - Important.Length, Important, 0, Important.Length, StringComparison.OrdinalIgnoreCase) != 0)
				return value;
			var bang = end - Important.Length - 1;
			while (bang >= 0 && char.IsWhiteSpace(value[bang]))
				bang--;
			if (bang < 0 || value[bang] != '!')
				return value;
			important = true;
			return value.Substring(0, bang).TrimEnd();
		}

		sealed class Parser
		{
			readonly string _css;
			readonly int _issueLimit;
			int _pos;
			bool _hasRules;

			public Parser(string css, int issueLimit)
			{
				_css = css;
				_issueLimit = issueLimit;
			}

			public CssParsedSheet Result { get; } = new CssParsedSheet();

			bool AtEnd => _pos >= _css.Length;
			char Current => _css[_pos];

			void Issue(int position, string message)
			{
				if (Result.Issues.Count < _issueLimit)
					Result.Issues.Add(new CssParseIssue(position, message));
			}

			public void ParseSheet()
			{
				while (true)
				{
					SkipWhiteSpaceAndComments();
					if (AtEnd)
						return;
					if (Current == '@')
						ParseAtRule(media: null);
					else if (Current == '}')
					{
						Issue(_pos, "Unexpected '}'.");
						_pos++;
					}
					else
						ParseStyleRule(media: null);
				}
			}

			void ParseAtRule(string? media)
			{
				var start = _pos;
				_pos++;
				var name = ReadIdentifier().ToLowerInvariant();
				var prelude = ReadComponent(out var stop, ';', '{', '}');

				if (stop == '{')
				{
					_pos++;
					if (name == "media" && media == null)
					{
						if (prelude.Length == 0)
							Issue(start, "@media without a condition is ignored.");
						ParseMediaBlock(prelude.Length == 0 ? null : prelude);
					}
					else
					{
						Issue(start, media != null && name == "media"
							? "Nested @media rules are not supported and are ignored."
							: $"@{name} is not supported and is ignored.");
						SkipBlock();
					}
					return;
				}

				if (stop == ';')
					_pos++;
				else
					Issue(start, $"@{name} isn't terminated by ';'.");

				switch (name)
				{
					case "import":
						if (media != null)
							Issue(start, "@import inside @media is ignored.");
						else if (_hasRules)
							Issue(start, "@import after style rules is ignored.");
						else if (TryReadImportUrl(prelude, out var url, out var hasMedia))
						{
							if (hasMedia)
								Issue(start, "@import with a media query is ignored.");
							else
								Result.Imports.Add(url);
						}
						else
							Issue(start, "@import without a url is ignored.");
						break;
					case "charset":
						break;
					default:
						Issue(start, $"@{name} is not supported and is ignored.");
						break;
				}
			}

			void ParseMediaBlock(string? media)
			{
				while (true)
				{
					SkipWhiteSpaceAndComments();
					if (AtEnd)
						return;
					if (Current == '}')
					{
						_pos++;
						return;
					}
					if (Current == '@')
						ParseAtRule(media ?? string.Empty);
					else if (media == null)
						ParseStyleRule(media: null, ignore: true);
					else
						ParseStyleRule(media);
				}
			}

			void ParseStyleRule(string? media, bool ignore = false)
			{
				var start = _pos;
				var selector = ReadComponent(out var stop, separateComments: false, '{', '}');
				if (stop != '{')
				{
					Issue(start, "Selector without a declaration block is ignored.");
					return;
				}
				_pos++;
				var declarations = ParseDeclarations();
				if (selector.Length == 0)
				{
					Issue(start, "Rule without a selector is ignored.");
					return;
				}
				_hasRules = true;
				if (!ignore)
					Result.Rules.Add(new CssParsedRule(selector, media, declarations, start));
			}

			List<KeyValuePair<string, string>> ParseDeclarations()
			{
				var declarations = new List<KeyValuePair<string, string>>();
				while (true)
				{
					SkipWhiteSpaceAndComments();
					if (AtEnd)
						return declarations;
					switch (Current)
					{
						case '}':
							_pos++;
							return declarations;
						case ';':
							_pos++;
							continue;
					}

					var start = _pos;
					var name = ReadComponent(out var stop, ':', ';', '{', '}');
					if (stop != ':')
					{
						Issue(start, $"Invalid declaration '{name}' is ignored.");
						SkipDeclarationRest(stop);
						continue;
					}
					_pos++;
					var value = ReadComponent(out stop, ';', '{', '}');
					if (stop == '{')
					{
						Issue(start, "Nested rules are not supported and are ignored.");
						SkipDeclarationRest(stop);
						continue;
					}
					if (stop == ';')
						_pos++;

					if (!IsPropertyName(name))
					{
						Issue(start, $"Invalid property name '{name}' is ignored.");
						continue;
					}
					if (value.Length == 0 || GetValue(value, out _).Length == 0)
					{
						Issue(start, $"Declaration of '{name}' without a value is ignored.");
						continue;
					}
					if (!name.StartsWith("--", StringComparison.Ordinal))
						name = name.ToLowerInvariant();
					declarations.Add(new KeyValuePair<string, string>(name, value));
				}
			}

			void SkipDeclarationRest(char stop)
			{
				if (stop == '{')
				{
					_pos++;
					SkipBlock();
					ReadComponent(out stop, ';', '}');
				}
				if (stop == ';')
					_pos++;
			}

			static bool IsPropertyName(string name)
			{
				if (name.Length == 0)
					return false;
				foreach (var c in name)
				{
					if (!(c == '-' || c == '_' || char.IsLetterOrDigit(c) || c > 0x7f))
						return false;
				}
				return name[0] != '-' || name.Length > 1;
			}

			void SkipBlock()
			{
				var depth = 1;
				while (!AtEnd)
				{
					var c = Current;
					if (c == '"' || c == '\'')
					{
						SkipString();
						continue;
					}
					if (c == '/' && Peek(1) == '*')
					{
						SkipComment();
						continue;
					}
					_pos++;
					if (c == '\\')
						_pos++;
					else if (c == '{')
						depth++;
					else if (c == '}' && --depth == 0)
						return;
				}
			}

			/// <summary>
			/// Reads up to the first stop character that isn't nested in parentheses, brackets or a string,
			/// with comments removed, runs of white space collapsed to one space, and leading and trailing white space trimmed.
			/// </summary>
			string ReadComponent(out char stop, params char[] stops)
				=> ReadComponent(out stop, separateComments: true, stops);

			string ReadComponent(out char stop, bool separateComments, params char[] stops)
			{
				var sb = new StringBuilder();
				var depth = 0;
				var pendingSpace = false;
				stop = '\0';
				while (!AtEnd)
				{
					var c = Current;
					if (depth == 0 && Array.IndexOf(stops, c) >= 0)
					{
						stop = c;
						break;
					}
					if (c == '/' && Peek(1) == '*')
					{
						SkipComment();
						// Don't create a comment opener for the selector reader when eliding this comment.
						if (separateComments || (!AtEnd && Current == '*' && sb.Length > 0 && sb[sb.Length - 1] == '/'))
							pendingSpace = sb.Length > 0;
						continue;
					}
					if (char.IsWhiteSpace(c))
					{
						_pos++;
						pendingSpace = sb.Length > 0;
						continue;
					}
					if (pendingSpace)
					{
						sb.Append(' ');
						pendingSpace = false;
					}
					if (c == '"' || c == '\'')
					{
						var start = _pos;
						SkipString();
						sb.Append(_css, start, _pos - start);
						continue;
					}
					if (c == '\\' && _pos + 1 < _css.Length)
					{
						sb.Append(c).Append(_css[_pos + 1]);
						_pos += 2;
						continue;
					}
					if (c == '(' || c == '[')
						depth++;
					else if ((c == ')' || c == ']') && depth > 0)
						depth--;
					sb.Append(c);
					_pos++;
				}
				return sb.ToString();
			}

			string ReadIdentifier()
			{
				var start = _pos;
				while (!AtEnd && (char.IsLetterOrDigit(Current) || Current == '-' || Current == '_'))
					_pos++;
				return _css.Substring(start, _pos - start);
			}

			void SkipString()
			{
				var quote = Current;
				_pos++;
				while (!AtEnd)
				{
					var c = Current;
					_pos++;
					if (c == '\\' && !AtEnd)
					{
						if (Current == '\r' && Peek(1) == '\n')
							_pos++;
						_pos++;
					}
					else if (c == quote || c == '\n')
						return;
				}
			}

			void SkipComment()
			{
				var end = _css.IndexOf("*/", _pos + 2, StringComparison.Ordinal);
				_pos = end < 0 ? _css.Length : end + 2;
			}

			void SkipWhiteSpaceAndComments()
			{
				while (!AtEnd)
				{
					if (char.IsWhiteSpace(Current))
						_pos++;
					else if (Current == '/' && Peek(1) == '*')
						SkipComment();
					else
						return;
				}
			}

			char Peek(int offset) => _pos + offset < _css.Length ? _css[_pos + offset] : '\0';

			static bool TryReadImportUrl(string prelude, out string url, out bool hasMedia)
			{
				url = string.Empty;
				hasMedia = false;
				var text = prelude;
				string rest;
				bool quoted;
				if (text.StartsWith("url(", StringComparison.OrdinalIgnoreCase))
				{
					var close = FindImportDelimiter(text, 4, ')');
					if (close < 0)
						return false;
					var argument = text.Substring(4, close - 4).TrimStart();
					quoted = argument.Length > 0 && argument[0] is '"' or '\'';
					if (quoted)
					{
						var quoteEnd = FindImportDelimiter(argument, 1, argument[0]);
						if (quoteEnd < 0 || argument.Substring(quoteEnd + 1).Trim().Length != 0)
							return false;
						argument = argument.Substring(1, quoteEnd - 1);
					}
					url = argument;
					rest = text.Substring(close + 1);
				}
				else if (text.Length > 1 && (text[0] == '"' || text[0] == '\''))
				{
					var close = FindImportDelimiter(text, 1, text[0]);
					if (close < 0)
						return false;
					quoted = true;
					url = text.Substring(1, close - 1);
					rest = text.Substring(close + 1);
				}
				else
					return false;
				hasMedia = rest.Trim().Length > 0;
				url = DecodeImportUrl(url, quoted);
				return url.Length > 0;
			}

			static int FindImportDelimiter(string text, int start, char delimiter)
			{
				char quote = '\0';
				for (var i = start; i < text.Length; i++)
				{
					var c = text[i];
					if (c == '\\')
						i++;
					else if (quote != '\0')
					{
						if (c == quote)
							quote = '\0';
					}
					else if (c == delimiter)
						return i;
					else if (delimiter == ')' && c is '"' or '\'')
						quote = c;
				}
				return -1;
			}

			static string DecodeImportUrl(string value, bool quoted)
			{
				if (value.IndexOf("\\", StringComparison.Ordinal) < 0)
					return quoted ? value : value.TrimEnd();

				var decoded = new StringBuilder(value.Length);
				var lengthWithoutTrailingWhitespace = 0;
				for (var i = 0; i < value.Length; i++)
				{
					var c = value[i];
					if (c != '\\')
					{
						decoded.Append(c);
						if (quoted || !IsCssWhitespace(c))
							lengthWithoutTrailingWhitespace = decoded.Length;
						continue;
					}
					if (++i == value.Length)
						return string.Empty;

					c = value[i];
					if (c is '\r' or '\n' or '\f')
					{
						if (!quoted)
							return string.Empty;
						if (c == '\r' && i + 1 < value.Length && value[i + 1] == '\n')
							i++;
						continue;
					}

					var digit = HexDigit(c);
					if (digit < 0)
						decoded.Append(c);
					else
					{
						var scalar = digit;
						for (var count = 1; count < 6 && i + 1 < value.Length && (digit = HexDigit(value[i + 1])) >= 0; count++)
						{
							scalar = scalar * 16 + digit;
							i++;
						}
						if (i + 1 < value.Length && IsCssWhitespace(value[i + 1]))
						{
							i++;
							if (value[i] == '\r' && i + 1 < value.Length && value[i + 1] == '\n')
								i++;
						}
						decoded.Append(char.ConvertFromUtf32(scalar is 0 or > 0x10FFFF or (>= 0xD800 and <= 0xDFFF) ? 0xFFFD : scalar));
					}
					lengthWithoutTrailingWhitespace = decoded.Length;
				}
				return decoded.ToString(0, lengthWithoutTrailingWhitespace);
			}

			static bool IsCssWhitespace(char c) => c is ' ' or '\t' or '\r' or '\n' or '\f';

			static int HexDigit(char c) => c switch
			{
				>= '0' and <= '9' => c - '0',
				>= 'a' and <= 'f' => c - 'a' + 10,
				>= 'A' and <= 'F' => c - 'A' + 10,
				_ => -1,
			};
		}
	}
}
