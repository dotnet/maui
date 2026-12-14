using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using Microsoft.Maui.Controls.StyleSheets;

namespace Microsoft.Maui.Controls.SourceGen.Css;

/// <summary>
/// Reads CSS exactly as <c>StyleSheet.Parse</c> and <c>Style.Parse</c> do at runtime. The tokenizer
/// (<see cref="CssReader"/>, <see cref="TextReaderExtensions"/>) and <see cref="Selector"/> are linked from
/// Controls.Core, so the compiled rules rebuild the same stylesheet that <c>StyleSheet.FromString</c> would.
/// When the runtime parser would throw, no rules are returned and the stylesheet keeps being parsed at runtime.
/// </summary>
static class CssParser
{
	internal const int MaxEnhancedDiagnostics = 100;

	public static CssParseResult Parse(string css)
	{
		var diagnostics = new List<CssDiagnostic>();
		var position = new PositionTrackingReader(css);
		try
		{
			using var reader = new CssReader(position);
			var rules = new List<CssRule>();
			var selector = "";
			int selectorLine = 1, selectorColumn = 1;
			List<KeyValuePair<string, string>>? declarations = null;
			bool inStyle = false;
			bool hasEmptySelector = false;

			reader.SkipWhiteSpaces();
			int p;
			while ((p = reader.Peek()) > 0)
			{
				switch ((char)p)
				{
					case '@':
						return FailsAtRuntime("at-rules are not supported.", position.Line, position.Column);
					case '{':
						reader.Read();
						declarations = ReadDeclarations(reader, '}', position, diagnostics);
						inStyle = true;
						break;
					case '}':
						reader.Read();
						if (!inStyle)
							return FailsAtRuntime("unexpected '}'.", position.Line, position.Column);
						inStyle = false;
						// An empty selector parses to the shared Selector.All instance, which the stylesheet can hold only once.
						if (IsEmptySelector(selector))
						{
							if (hasEmptySelector)
								return FailsAtRuntime("more than one rule has an empty selector.", selectorLine, selectorColumn);
							hasEmptySelector = true;
						}
						rules.Add(new CssRule(selector, declarations!));
						declarations = null;
						selector = "";
						break;
					default:
						// Selector.Parse skips the same leading whitespace.
						reader.SkipWhiteSpaces();
						selectorLine = position.Line;
						selectorColumn = position.Column;
						selector = reader.ReadUntil('{');
						if (!IsValidSelector(selector, hasOpeningBrace: reader.Peek() == '{'))
							return FailsAtRuntime($"invalid selector '{selector.Trim()}'.", selectorLine, selectorColumn);
						break;
				}
			}

			if (inStyle)
				diagnostics.Add(new CssDiagnostic(CssDiagnosticKind.Ignored, "the last rule is not closed by '}' and is ignored.", position.Line, position.Column));

			return new CssParseResult(rules, diagnostics, RequiresCssEnabled: inStyle || rules.Count != 0);
		}
		catch (UnsupportedCssException e)
		{
			return FailsAtRuntime(e.Message, e.Line, e.Column);
		}
		catch (Exception e)
		{
			var message = string.IsNullOrEmpty(e.Message) || e.GetType() == typeof(Exception) ? "invalid syntax." : e.Message;
			return FailsAtRuntime(message, position.Line, position.Column);
		}

		CssParseResult FailsAtRuntime(string message, int line, int column)
		{
			diagnostics.Add(new CssDiagnostic(CssDiagnosticKind.FailsAtRuntime, message, line, column));
			return new CssParseResult(null, diagnostics, RequiresCssEnabled: false);
		}
	}

	static bool IsValidSelector(string selector, bool hasOpeningBrace)
	{
		// Comments are already stripped; the selector text must not start a new one when it is read again.
		if (selector.Contains("/*"))
			return false;
		try
		{
			// A brace can be invalid where EOF is accepted, such as after a trailing '.'.
			using var reader = new CssReader(new StringReader(hasOpeningBrace ? selector + "{" : selector));
			Selector.Parse(reader, '{');
			return true;
		}
		catch (Exception)
		{
			return false;
		}
	}

	static bool IsEmptySelector(string selector)
	{
		using var reader = new CssReader(new StringReader(selector));
		return ReferenceEquals(Selector.Parse(reader, '{'), Selector.All);
	}

	// Mirrors Style.Parse.
	static List<KeyValuePair<string, string>> ReadDeclarations(CssReader reader, char stopChar, PositionTrackingReader position, List<CssDiagnostic> diagnostics)
	{
		var declarations = new List<KeyValuePair<string, string>>();
		var names = new HashSet<string>(StringComparer.Ordinal);
		string? propertyName = null, propertyValue = null;
		int line = position.Line, column = position.Column;

		reader.SkipWhiteSpaces();
		bool readingName = true;
		int p;
		while ((p = reader.Peek()) > 0)
		{
			switch (unchecked((char)p))
			{
				case ':':
					reader.Read();
					readingName = false;
					reader.SkipWhiteSpaces();
					break;
				case ';':
					reader.Read();
					if (!string.IsNullOrEmpty(propertyName) && !string.IsNullOrEmpty(propertyValue))
					{
						if (!names.Add(propertyName!))
							throw new UnsupportedCssException($"property '{propertyName}' is declared more than once in the same rule.", line, column);
						declarations.Add(new KeyValuePair<string, string>(propertyName!, propertyValue!));
					}
					propertyName = propertyValue = null;
					readingName = true;
					reader.SkipWhiteSpaces();
					break;
				default:
					if ((char)p == stopChar)
					{
						ReportUnterminated();
						return declarations;
					}

					if (readingName)
					{
						line = position.Line;
						column = position.Column;
						propertyName = reader.ReadIdent();
					}
					else
						propertyValue = reader.ReadUntil(stopChar, ';', ':');
					break;
			}
		}

		ReportUnterminated();
		return declarations;

		void ReportUnterminated()
		{
			if (!string.IsNullOrEmpty(propertyName) && !string.IsNullOrEmpty(propertyValue))
				diagnostics.Add(new CssDiagnostic(CssDiagnosticKind.Ignored, $"declaration '{propertyName}' is ignored because it isn't terminated by ';'.", line, column));
		}
	}

	sealed class UnsupportedCssException(string message, int line, int column) : Exception(message)
	{
		public int Line { get; } = line;
		public int Column { get; } = column;
	}

	/// <summary>
	/// Reads a stylesheet with the enhanced CSS grammar, using the runtime's own parser. Content the runtime skips is
	/// reported as info, with the reason.
	/// </summary>
	public static CssEnhancedParseResult ParseEnhanced(string css, CancellationToken cancellationToken)
	{
		cancellationToken.ThrowIfCancellationRequested();
		var sheet = CssSheetParser.Parse(css, MaxEnhancedDiagnostics + 1);
		var issues = new List<CssParseIssue>(sheet.Issues);
		foreach (var rule in sheet.Rules)
		{
			cancellationToken.ThrowIfCancellationRequested();
			if (issues.Count > MaxEnhancedDiagnostics)
				break;
			if (HasUnsupportedSelector(rule))
				issues.Add(new CssParseIssue(rule.Position, $"rule with the unsupported selector '{rule.Selector}' is ignored."));
		}
		if (issues.Count == 0)
			return new CssEnhancedParseResult(sheet, Array.Empty<CssDiagnostic>());
		issues.Sort(static (a, b) => a.Position.CompareTo(b.Position));

		var diagnostics = new List<CssDiagnostic>(issues.Count);
		using var reader = new PositionTrackingReader(css);
		for (var i = 0; i < issues.Count; i++)
		{
			var issue = issues[i];
			cancellationToken.ThrowIfCancellationRequested();
			reader.AdvanceTo(issue.Position, cancellationToken);
			var message = i == MaxEnhancedDiagnostics
				? "The stylesheet has more ignored content; additional CSS diagnostics are suppressed."
				: issue.Message;
			diagnostics.Add(new CssDiagnostic(CssDiagnosticKind.Ignored, message, reader.Line, reader.Column));
		}
		return new CssEnhancedParseResult(sheet, diagnostics);
	}

	static bool HasUnsupportedSelector(CssParsedRule rule) => Selector.ParseEnhanced(rule.Selector) == Selector.Invalid;

	/// <summary>Adds a hint to the failure of a stylesheet that enhanced CSS (<c>MauiEnhancedCssEnabled</c>) loads without skipping anything.</summary>
	public static IReadOnlyList<CssDiagnostic> WithEnhancedCssHint(IReadOnlyList<CssDiagnostic> diagnostics, string css, CancellationToken cancellationToken)
	{
		var failure = -1;
		for (var i = 0; i < diagnostics.Count && failure < 0; i++)
		{
			if (diagnostics[i].Kind == CssDiagnosticKind.FailsAtRuntime)
				failure = i;
		}
		if (failure < 0)
			return diagnostics;
		cancellationToken.ThrowIfCancellationRequested();
		var sheet = CssSheetParser.Parse(css, issueLimit: 1);
		if (sheet.Issues.Count != 0)
			return diagnostics;
		foreach (var rule in sheet.Rules)
		{
			cancellationToken.ThrowIfCancellationRequested();
			if (HasUnsupportedSelector(rule))
				return diagnostics;
		}
		var result = new List<CssDiagnostic>(diagnostics);
		result[failure] = result[failure] with { Message = result[failure].Message + " Setting MauiEnhancedCssEnabled to true in the project supports it." };
		return result;
	}

	/// <summary>Reads a string while tracking the 1-based line and column of the next character.</summary>
	sealed class PositionTrackingReader(string text) : TextReader
	{
		int _index;

		public int Line { get; private set; } = 1;
		public int Column { get; private set; } = 1;

		public override int Peek() => _index < text.Length ? text[_index] : -1;

		public void AdvanceTo(int position, CancellationToken cancellationToken)
		{
			while (_index < position && _index < text.Length)
			{
				if ((_index & 0xfff) == 0)
					cancellationToken.ThrowIfCancellationRequested();
				Read();
			}
		}

		public override int Read()
		{
			if (_index >= text.Length)
				return -1;
			var c = text[_index++];
			if (c == '\n')
			{
				Line++;
				Column = 1;
			}
			else
				Column++;
			return c;
		}
	}
}
