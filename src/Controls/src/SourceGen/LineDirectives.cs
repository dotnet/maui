using System;
using System.Collections.Generic;
using System.Text;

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

		var newLine = code.IndexOf("\r\n", StringComparison.Ordinal) >= 0 ? "\r\n" : "\n";
		var lines = code.Split([newLine], StringSplitOptions.None);
		var sb = new StringBuilder(code.Length + code.Length / 4);
		var active = new Stack<string>();
		string? lastWritten = null;
		var inVerbatimString = false;

		for (var i = 0; i < lines.Length; i++)
		{
			var line = lines[i];
			if (!inVerbatimString)
			{
				var trimmed = line.TrimStart();
				if (trimmed.StartsWith("#line default", StringComparison.Ordinal))
				{
					if (active.Count > 0)
						active.Pop();
					if (active.Count > 0)
						line = active.Peek();
				}
				else if (trimmed.StartsWith("#line ", StringComparison.Ordinal))
					active.Push(line);
				else if (active.Count > 0 && trimmed.Length > 0 && trimmed[0] != '#' && lastWritten != active.Peek())
					Append(active.Peek());
			}

			if (i < lines.Length - 1)
				Append(line);
			else
				sb.Append(line);

			if (!line.TrimStart().StartsWith("#", StringComparison.Ordinal) || inVerbatimString)
				inVerbatimString = EndsInVerbatimString(line, inVerbatimString);
		}

		return sb.ToString();

		void Append(string l)
		{
			sb.Append(l).Append(newLine);
			lastWritten = l;
		}
	}

	static bool EndsInVerbatimString(string line, bool inVerbatimString)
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
