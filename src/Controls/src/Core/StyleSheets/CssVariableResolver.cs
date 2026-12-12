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

		internal static void RemoveCyclicDefinitions(Dictionary<string, string> variables, ICollection<string> definitions)
		{
			HashSet<string> visited = null;
			List<string> invalid = null;
			foreach (var definition in definitions)
			{
				if (!variables.TryGetValue(definition, out var value) || value.IndexOf("var(", StringComparison.Ordinal) < 0)
					continue;
				visited ??= new HashSet<string>(StringComparer.Ordinal);
				visited.Clear();
				int workRemaining = MaxResolutionWork;
				if (!IsAcyclic(value, definition, variables, definitions, visited, 0, ref workRemaining))
					(invalid ??= new List<string>()).Add(definition);
			}

			if (invalid != null)
				foreach (var name in invalid)
					variables.Remove(name);
		}

		static bool IsAcyclic(string value, string definition, Dictionary<string, string> variables, ICollection<string> definitions,
			HashSet<string> visited, int depth, ref int workRemaining)
		{
			if (depth > MaxRecursionDepth || value.Length > MaxExpandedLength || (workRemaining -= value.Length + 1) < 0)
				return false;

			// Scan inside fallbacks regardless of whether substitution would use them.
			char quote = '\0';
			for (var pos = 0; pos < value.Length; pos++)
			{
				if (IsLiteral(value, ref pos, ref quote) || !IsVariableStart(value, pos))
					continue;

				pos += 3;
				var remainder = value.AsSpan(pos + 1);
				var end = remainder.IndexOfAny(',', ')', '(');
				if (end < 0 || remainder[end] == '(')
					continue;

				var name = remainder.Slice(0, end).Trim().ToString();
				if (name == definition || (definitions.Contains(name) && visited.Add(name) && variables.TryGetValue(name, out var dependency)
					&& !IsAcyclic(dependency, definition, variables, definitions, visited, depth + 1, ref workRemaining)))
					return false;
			}
			return true;
		}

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
				int varStart = FindVariableStart(value, pos);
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
				int commaIndex = -1;
				char quote = '\0';
				for (; endIndex < value.Length; endIndex++)
				{
					if (IsLiteral(value, ref endIndex, ref quote))
						continue;
					if (value[endIndex] == '(')
						parenDepth++;
					else if (value[endIndex] == ')')
					{
						if (parenDepth == 0)
							break;
						parenDepth--;
					}
					else if (value[endIndex] == ',' && parenDepth == 0 && commaIndex < 0)
						commaIndex = endIndex;
				}

				if (endIndex >= value.Length)
				{
					// No matching paren — append remainder as-is
					if (value.Length - varStart > MaxExpandedLength - result.Length)
						return false;
					result.Append(value, varStart, value.Length - varStart);
					break;
				}

				int nameEnd = commaIndex < 0 ? endIndex : commaIndex;
				string varName = value.AsSpan(contentStart, nameEnd - contentStart).Trim().ToString();
				string fallback = commaIndex < 0 ? null : value.AsSpan(commaIndex + 1, endIndex - commaIndex - 1).Trim().ToString();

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

		static int FindVariableStart(string value, int start)
		{
			char quote = '\0';
			for (int i = start; i < value.Length; i++)
			{
				if (!IsLiteral(value, ref i, ref quote) && IsVariableStart(value, i))
					return i;
			}
			return -1;
		}

		static bool IsVariableStart(string value, int pos)
			=> value[pos] == 'v'
				&& (pos == 0 || !(char.IsLetterOrDigit(value[pos - 1]) || value[pos - 1] is '-' or '_'))
				&& value.AsSpan(pos).StartsWith("var(".AsSpan(), StringComparison.Ordinal);

		static bool IsLiteral(string value, ref int pos, ref char quote)
		{
			var c = value[pos];
			if (c == '\\')
			{
				if (pos + 1 < value.Length)
					pos++;
				return true;
			}
			if (quote != '\0')
			{
				if (c == quote)
					quote = '\0';
				return true;
			}
			if (c is not ('\'' or '"'))
				return false;
			quote = c;
			return true;
		}
	}
}
