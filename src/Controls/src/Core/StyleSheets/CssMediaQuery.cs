#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using Microsoft.Maui.ApplicationModel;

namespace Microsoft.Maui.Controls.StyleSheets
{
	/// <summary>
	/// A parsed <c>@media</c> condition: a comma-separated list of queries, which matches when any query matches.
	/// A query is an optional <c>not</c> or <c>only</c>, an optional media type (<c>all</c> or <c>screen</c> match,
	/// other types don't) and features joined by <c>and</c>. Supported features are <c>width</c>, <c>height</c> and their
	/// <c>min-</c> and <c>max-</c> forms, <c>orientation</c> and <c>prefers-color-scheme</c>. A query with an unknown
	/// feature or syntax never matches, as in browsers.
	/// </summary>
	sealed class CssMediaQuery
	{
		readonly Query[] _queries;

		CssMediaQuery(Query[] queries) => _queries = queries;

		public static CssMediaQuery Parse(string condition)
		{
			var queries = new List<Query>();
			foreach (var text in SplitTopLevel(condition))
				queries.Add(Query.Parse(text));
			return new CssMediaQuery(queries.ToArray());
		}

		public bool Matches(double width, double height, AppTheme theme)
		{
			foreach (var query in _queries)
			{
				if (query.Matches(width, height, theme))
					return true;
			}
			return false;
		}

		static List<string> SplitTopLevel(string text)
		{
			var parts = new List<string>();
			var depth = 0;
			var start = 0;
			for (var i = 0; i < text.Length; i++)
			{
				var c = text[i];
				if (c == '(')
					depth++;
				else if (c == ')')
					depth--;
				else if (c == ',' && depth == 0)
				{
					parts.Add(text.Substring(start, i - start));
					start = i + 1;
				}
			}
			parts.Add(text.Substring(start));
			return parts;
		}

		sealed class Query
		{
			bool _negated;
			bool _invalid;
			bool _typeMatches = true;
			readonly List<Feature> _features = new List<Feature>();

			public static Query Parse(string text)
			{
				var query = new Query();
				var tokens = Tokenize(text);
				if (tokens == null || tokens.Count == 0)
				{
					query._invalid = true;
					return query;
				}

				var i = 0;
				if (IsKeyword(tokens[i], "not"))
				{
					query._negated = true;
					i++;
				}
				else if (IsKeyword(tokens[i], "only"))
					i++;

				var expectFeature = true;
				if (i < tokens.Count && tokens[i][0] != '(')
				{
					var type = tokens[i++];
					query._typeMatches = IsKeyword(type, "all") || IsKeyword(type, "screen");
					expectFeature = false;
				}
				else if (query._negated)
				{
					// "not" requires a media type in Media Queries Level 3.
					query._invalid = true;
					return query;
				}

				for (; i < tokens.Count; i++)
				{
					var token = tokens[i];
					if (!expectFeature && IsKeyword(token, "and"))
					{
						expectFeature = true;
						continue;
					}
					if (!expectFeature || token[0] != '(' || Feature.Parse(token) is not { } feature)
					{
						query._invalid = true;
						return query;
					}
					query._features.Add(feature);
					expectFeature = false;
				}
				if (expectFeature && query._features.Count > 0)
					query._invalid = true;
				return query;
			}

			public bool Matches(double width, double height, AppTheme theme)
			{
				if (_invalid)
					return false;
				var matches = _typeMatches;
				foreach (var feature in _features)
					matches = matches && feature.Matches(width, height, theme);
				return matches != _negated;
			}

			static bool IsKeyword(string token, string keyword) => string.Equals(token, keyword, StringComparison.OrdinalIgnoreCase);

			// Splits on white space outside parentheses: "screen and (min-width: 1px)" -> "screen", "and", "(min-width: 1px)".
			static List<string>? Tokenize(string text)
			{
				var tokens = new List<string>();
				var depth = 0;
				var start = -1;
				for (var i = 0; i <= text.Length; i++)
				{
					var c = i < text.Length ? text[i] : ' ';
					if (depth == 0 && (char.IsWhiteSpace(c) || c == '('))
					{
						if (start >= 0)
						{
							tokens.Add(text.Substring(start, i - start));
							start = -1;
						}
					}
					if (c == '(')
					{
						if (depth++ == 0)
							start = i;
					}
					else if (c == ')')
					{
						if (--depth < 0)
							return null;
						if (depth == 0)
						{
							tokens.Add(text.Substring(start, i - start + 1));
							start = -1;
						}
					}
					else if (depth == 0 && !char.IsWhiteSpace(c) && start < 0)
						start = i;
				}
				return depth == 0 ? tokens : null;
			}
		}

		sealed class Feature
		{
			readonly string _name;
			readonly string _value;
			readonly double _length;

			Feature(string name, string value, double length)
			{
				_name = name;
				_value = value;
				_length = length;
			}

			public static Feature? Parse(string token)
			{
				var text = token.Substring(1, token.Length - 2).Trim();
				var colon = text.IndexOf(":", StringComparison.Ordinal);
				if (colon < 0)
					return null;
				var name = text.Substring(0, colon).Trim().ToLowerInvariant();
				var value = text.Substring(colon + 1).Trim();
				switch (name)
				{
					case "width":
					case "min-width":
					case "max-width":
					case "height":
					case "min-height":
					case "max-height":
						return TryParseLength(value, out var length) ? new Feature(name, value, length) : null;
					case "orientation":
					case "prefers-color-scheme":
						return new Feature(name, value.ToLowerInvariant(), 0);
					default:
						return null;
				}
			}

			public bool Matches(double width, double height, AppTheme theme) => _name switch
			{
				"width" => width == _length,
				"min-width" => width >= _length,
				"max-width" => width <= _length,
				"height" => height == _length,
				"min-height" => height >= _length,
				"max-height" => height <= _length,
				"orientation" => _value == "portrait" ? height >= width : _value == "landscape" && width > height,
				"prefers-color-scheme" => _value == "dark" ? theme == AppTheme.Dark : _value == "light" && theme == AppTheme.Light,
				_ => false,
			};

			static bool TryParseLength(string value, out double length)
			{
				var resolved = CssValueResolver.ResolveUnits(value);
				return double.TryParse(resolved, NumberStyles.Float, CultureInfo.InvariantCulture, out length);
			}
		}
	}
}
