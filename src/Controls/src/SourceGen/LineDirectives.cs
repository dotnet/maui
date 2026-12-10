using System;
using System.Collections.Generic;
using System.Text;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Text;

namespace Microsoft.Maui.Controls.SourceGen;

static class LineDirectives
{
	/// <summary>
	/// Repeats each active <c>#line N "file"</c> directive before every code line it covers.
	/// </summary>
	/// <remarks>
	/// The generator writes one directive before the code of an element or attribute, but that code often spans several lines.
	/// C# maps the k-th line after <c>#line N</c> to line N+k, so a diagnostic on a later line would be reported on a later XAML line
	/// (https://github.com/dotnet/maui/issues/41613). Repeating the directive maps every line to N. A <c>#line default</c> that closes
	/// a nested directive restores the enclosing one. Lines inside multiline string literals are left untouched.
	/// </remarks>
	public static string RepeatPerLine(string? code, CSharpParseOptions? parseOptions = null)
	{
		if (code is null || code.IndexOf("#line ", StringComparison.Ordinal) < 0)
			return code!;

		var lines = SourceText.From(code).Lines;
		var sb = new StringBuilder(code.Length + code.Length / 4);
		var active = new Stack<TextSpan>();
		TextSpan lastWritten = default;
		TextSpan lastLineBreak = default;
		// Let the C# lexer handle delimiter lengths and nested interpolation expressions.
		using var tokens = code.IndexOf("@\"", StringComparison.Ordinal) >= 0
			|| code.IndexOf("$\"", StringComparison.Ordinal) >= 0
			|| code.IndexOf("\"\"\"", StringComparison.Ordinal) >= 0
			? SyntaxFactory.ParseTokens(code, options: parseOptions).GetEnumerator()
			: null;
		var hasToken = tokens?.MoveNext() == true;

		foreach (var line in lines)
		{
			var content = line.Span;
			var lineBreak = TextSpan.FromBounds(line.End, line.EndIncludingLineBreak);
			if (!lineBreak.IsEmpty)
				lastLineBreak = lineBreak;
			var trimmed = code.AsSpan(content.Start, content.Length).TrimStart();
			while (hasToken && tokens!.Current.Span.End <= line.Start)
				hasToken = tokens.MoveNext();

			if (!hasToken || tokens!.Current.SpanStart >= line.Start)
			{
				if (trimmed.StartsWith("#line default".AsSpan(), StringComparison.Ordinal))
				{
					if (active.Count > 0)
						active.Pop();
					if (active.Count > 0)
						content = active.Peek();
				}
				else if (trimmed.StartsWith("#line ".AsSpan(), StringComparison.Ordinal))
					active.Push(content);
				else if (active.Count > 0 && trimmed.Length > 0 && trimmed[0] != '#')
				{
					var directive = active.Peek();
					if (!code.AsSpan(lastWritten.Start, lastWritten.Length).SequenceEqual(code.AsSpan(directive.Start, directive.Length)))
					{
						sb.Append(code, directive.Start, directive.Length);
						sb.Append(code, lastLineBreak.Start, lastLineBreak.Length);
					}
				}
			}

			sb.Append(code, content.Start, content.Length);
			sb.Append(code, lineBreak.Start, lineBreak.Length);
			lastWritten = content;
		}

		return sb.ToString();
	}
}
