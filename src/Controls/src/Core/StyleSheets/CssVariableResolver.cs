#nullable disable
using System;
using System.Collections.Generic;
using System.Text;

namespace Microsoft.Maui.Controls.StyleSheets
{
	/// <summary>
	/// Resolves CSS variable references (var(--name) and var(--name, fallback)) in property values.
	/// </summary>
	static class CssVariableResolver
	{
		const int MaxRecursionDepth = 32;
		const int MaxExpandedLength = 64 * 1024;
		const int MaxResolutionWork = 4 * MaxExpandedLength;

		/// <summary>
		/// Resolves all var() references in a CSS value string using the provided variable dictionary.
		/// Returns the original value if no var() references are found, or <see langword="null"/> when the
		/// value is invalid at computed-value time (an undefined variable without a fallback, or a variable
		/// that is part of a reference cycle).
		/// </summary>
		public static string Resolve(string value, IDictionary<string, string> variables, string definition = null)
		{
			if (value == null)
				return value;
			if (value.IndexOf("var(", StringComparison.Ordinal) < 0)
				return value;

			int workRemaining = MaxResolutionWork;
			var path = new List<string>();
			if (definition != null)
				path.Add(definition);
			HashSet<string> cyclic = null;
			return TryResolveReferences(value, variables, path, ref cyclic, 0, ref workRemaining, out var result)
				&& (definition == null || cyclic?.Contains(definition) != true) ? result : null;
		}

		static bool TryResolveReferences(string value, IDictionary<string, string> variables, List<string> path,
			ref HashSet<string> cyclic, int depth, ref int workRemaining, out string resolvedValue)
		{
			resolvedValue = null;
			if (depth > MaxRecursionDepth || value.Length > MaxExpandedLength)
				return false;
			workRemaining -= value.Length + 1;
			if (workRemaining < 0)
				return false;

			var result = new StringBuilder(value.Length);
			int pos = 0;

			while (pos < value.Length)
			{
				int varStart = value.IndexOf("var(", pos, StringComparison.Ordinal);
				if (varStart < 0)
				{
					if (value.Length - pos > MaxExpandedLength - result.Length)
						return false;
					result.Append(value, pos, value.Length - pos);
					break;
				}

				if (varStart - pos > MaxExpandedLength - result.Length)
					return false;
				result.Append(value, pos, varStart - pos);

				// Find matching closing paren, handling nested parens for var(--a, var(--b, c))
				int parenDepth = 0;
				int contentStart = varStart + 4;
				int endIndex = contentStart;
				while (endIndex < value.Length)
				{
					if (value[endIndex] == '(')
						parenDepth++;
					else if (value[endIndex] == ')')
					{
						if (parenDepth == 0)
							break;
						parenDepth--;
					}
					endIndex++;
				}

				if (endIndex >= value.Length)
				{
					// No matching paren — append remainder as-is
					if (value.Length - varStart > MaxExpandedLength - result.Length)
						return false;
					result.Append(value, varStart, value.Length - varStart);
					break;
				}

				string varContent = value.Substring(contentStart, endIndex - contentStart).Trim();
				string varName;
				string fallback = null;

				int commaIndex = FindTopLevelComma(varContent);
				if (commaIndex >= 0)
				{
					varName = varContent.Substring(0, commaIndex).Trim();
					fallback = varContent.Substring(commaIndex + 1).Trim();
				}
				else
				{
					varName = varContent;
				}

				string resolved = null;
				var cycleStart = path.IndexOf(varName);
				if (cycleStart >= 0)
				{
					// Only definitions on the cycle become invalid, not the callers that may use a fallback.
					cyclic ??= new HashSet<string>(StringComparer.Ordinal);
					for (var i = cycleStart; i < path.Count; i++)
						cyclic.Add(path[i]);
				}
				else if (cyclic?.Contains(varName) != true && variables != null && variables.TryGetValue(varName, out var varValue))
				{
					path.Add(varName);
					if (!TryResolveReferences(varValue, variables, path, ref cyclic, depth + 1, ref workRemaining, out resolved)
						|| cyclic?.Contains(varName) == true)
						resolved = null;
					path.RemoveAt(path.Count - 1);
				}

				if (resolved == null && fallback != null && !TryResolveReferences(fallback, variables, path, ref cyclic, depth + 1, ref workRemaining, out resolved))
					resolved = null;

				// Unresolved with no usable fallback — the whole declaration is invalid (CSS spec)
				if (resolved == null || resolved.Length > MaxExpandedLength - result.Length || resolved.Length > workRemaining)
					return false;

				workRemaining -= resolved.Length;
				result.Append(resolved);
				pos = endIndex + 1;
			}

			resolvedValue = result.ToString();
			return true;
		}

		static int FindTopLevelComma(string s)
		{
			int depth = 0;
			for (int i = 0; i < s.Length; i++)
			{
				char c = s[i];
				if (c == '(')
					depth++;
				else if (c == ')')
					depth--;
				else if (c == ',' && depth == 0)
					return i;
			}
			return -1;
		}
	}
}
