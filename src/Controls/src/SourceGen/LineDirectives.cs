using System;
using System.Collections.Generic;
using System.Text;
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
	/// a nested directive restores the enclosing one. Lines inside multi-line verbatim strings are left untouched.
	/// </remarks>
	public static string RepeatPerLine(string? code)
	{
		if (code is null || code.IndexOf("#line ", StringComparison.Ordinal) < 0)
			return code!;

		var lines = SourceText.From(code).Lines;
		var sb = new StringBuilder(code.Length + code.Length / 4);
		var active = new Stack<TextSpan>();
		TextSpan lastWritten = default;
		TextSpan lastLineBreak = default;
		var inVerbatimString = false;

		foreach (var line in lines)
		{
			var content = line.Span;
			var lineBreak = TextSpan.FromBounds(line.End, line.EndIncludingLineBreak);
			if (!lineBreak.IsEmpty)
				lastLineBreak = lineBreak;
			var trimmed = code.AsSpan(content.Start, content.Length).TrimStart();
			if (!inVerbatimString)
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

			if (trimmed.IsEmpty || trimmed[0] != '#' || inVerbatimString)
				inVerbatimString = EndsInVerbatimString(code.AsSpan(content.Start, content.Length), inVerbatimString);
		}

		return sb.ToString();
	}

	static bool EndsInVerbatimString(ReadOnlySpan<char> line, bool inVerbatimString)
	{
		for (var i = 0; i < line.Length; i++)
		{
			var c = line[i];
			if (inVerbatimString)
			{
				if (c == '"')
				{
					if (i + 1 < line.Length && line[i + 1] == '"')
						i++;
					else
						inVerbatimString = false;
				}
			}
			else if (c == '/' && i + 1 < line.Length && line[i + 1] == '/')
				return false;
			else if (c == '@' && i + 1 < line.Length && line[i + 1] == '"')
			{
				inVerbatimString = true;
				i++;
			}
			else if (c == '"' || c == '\'')
			{
				for (i++; i < line.Length && line[i] != c; i++)
					if (line[i] == '\\')
						i++;
			}
		}
		return inVerbatimString;
	}
}
