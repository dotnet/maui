namespace Microsoft.Maui.Controls.BindingSourceGen;

/// <summary>
/// The null checks that the getter of a typed binding runs before it calls the getter lambda.
/// </summary>
/// <remarks>
/// A <see langword="null"/> object in the path isn't an error, as in a reflection binding: when an object that the lambda
/// dereferences is <see langword="null"/>, the getter reports that the path has no value, and the binding applies its
/// fallback value. So a <see cref="System.NullReferenceException"/> that the lambda throws comes from user code, and the
/// binding throws it. A null-conditional access in the lambda still produces a <see langword="null"/> value. The checks only
/// read the objects of the path, which the subscriber reads too: the final value is only read by the lambda.
/// </remarks>
/// <param name="PatternMatchingExpressions">The patterns that read the objects of the path, which all have to match.</param>
/// <param name="ReadPrefixLength">The number of parts at the start of the path that the patterns read.</param>
public sealed record Getter(string[] PatternMatchingExpressions, int ReadPrefixLength)
{
	public static Getter From(BindingInvocationDescription binding)
		// The binding only calls the getter with a source.
		=> From(binding.Path.ToArray(), binding.SourceType is { IsValueType: false, IsNullable: true } ? "source!" : "source");

	public static Getter From(IReadOnlyList<IPathPart> path, string sourceVariableName = "source")
	{
		var reader = new Reader(sourceVariableName);
		try
		{
			reader.ReadPath(path);
		}
		catch (UnsupportedPathException)
		{
			// The objects that the path dereferences after this point aren't checked: only the lambda reads them.
		}

		return new Getter(reader.Patterns.ToArray(), reader.ReadPrefixLength);
	}

	/// <summary>The expression that returns the tuple of <paramref name="valueExpression"/> and whether the path has a value.</summary>
	public string ToTupleExpression(string valueExpression)
		=> PatternMatchingExpressions.Length == 0
			? $"({valueExpression}, true)"
			: $"{string.Join(" && ", PatternMatchingExpressions)} ? ({valueExpression}, true) : (default!, false)";

	sealed class Reader(string sourceVariableName)
	{
		int _locals;

		public List<string> Patterns { get; } = new();

		public int ReadPrefixLength { get; private set; }

		public void ReadPath(IReadOnlyList<IPathPart> path)
			=> Check(sourceVariableName, path, Patterns, pathOffset: 0);

		// Adds the patterns that check the objects that the lambda dereferences, from the part at index on. The lambda reads the
		// final value. A null-conditional access is checked like the lambda evaluates it: when its receiver is null, the value of
		// the path is null, and the rest of the path isn't evaluated.
		// pathOffset is the index of the first part in the path of the binding, or null when the path is the path of an argument.
		void Check(string expression, IReadOnlyList<IPathPart> path, List<string> patterns, int? pathOffset)
		{
			for (int i = 0; i < path.Count; i++)
			{
				var part = path[i];
				var isLastPart = i == path.Count - 1;
				if (part is ConditionalAccess { Part: var innerPart })
				{
					if (isLastPart && innerPart is not MethodCall { Arguments.Length: > 0 })
						return;

					var local = NewLocal();
					var rest = new List<string>();
					var restOfPath = new List<IPathPart> { innerPart };
					restOfPath.AddRange(path.Skip(i + 1));
					Check(local, restOfPath, rest, pathOffset + i);
					if (rest.Count > 0)
					{
						patterns.Add($"({TrimNullForgiving(expression)} is not {{}} {local} || {string.Join(" && ", rest)})");
						Read(pathOffset + i);
					}

					return;
				}

				if (isLastPart)
				{
					// The objects that the arguments of a final call dereference are checked before the lambda calls it.
					if (part is MethodCall method)
					{
						foreach (var argument in method.Arguments)
						{
							if (argument.Constant is null)
								Check(sourceVariableName, argument.Path.ToArray(), patterns, pathOffset: null);
						}
					}

					return;
				}

				expression = Extend(expression, part, patterns);

				// The next part dereferences the value: a null object ends the path, like in a reflection binding.
				if (path[i + 1] is not ConditionalAccess && CanBeNull(part))
				{
					var local = NewLocal();
					patterns.Add($"{expression} is {{}} {local}");
					expression = local;
					Read(pathOffset + i + 1);
				}
			}
		}

		// Returns the value of the path of an argument of a call in the path, after the patterns that check the objects it dereferences.
		string ReadValue(IReadOnlyList<IPathPart> path, List<string> patterns)
		{
			var expression = sourceVariableName;
			var lifted = false;
			for (int i = 0; i < path.Count; i++)
			{
				var part = path[i];
				if (part is ConditionalAccess { Part: var innerPart })
				{
					if (innerPart is MethodCall { Arguments.Length: > 0 })
					{
						// The arguments are only evaluated when the receiver isn't null, so they can't be checked before the call.
						throw new UnsupportedPathException();
					}

					expression = Extend($"{TrimNullForgiving(expression)}?", innerPart, patterns);
					lifted = true;
					part = innerPart;
				}
				else
				{
					expression = Extend(expression, part, patterns);
				}

				if (i < path.Count - 1 && path[i + 1] is not ConditionalAccess && (lifted || CanBeNull(part)))
				{
					var local = NewLocal();
					patterns.Add($"{expression} is {{}} {local}");
					expression = local;
					lifted = false;
				}
			}

			return expression;
		}

		string Extend(string expression, IPathPart part, List<string> patterns)
		{
			if (part is not MethodCall { Arguments.Length: > 0 } method)
				return AccessExpressionBuilder.ExtendExpression(expression, part, sourceVariableName);

			// The objects that the paths of the arguments dereference are checked before the call.
			var arguments = method.Arguments.Select(argument =>
				$"({argument.ParameterType})({argument.Constant ?? ReadValue(argument.Path.ToArray(), patterns)})");
			return $"{expression}.{method.MethodName}{method.TypeArguments}({string.Join(", ", arguments)})";
		}

		// The patterns read the parts of the path of the binding before this index, so they need their UnsafeAccessors.
		void Read(int? length)
		{
			if (length > ReadPrefixLength)
				ReadPrefixLength = length.Value;
		}

		string NewLocal() => $"p{_locals++}";

		static string TrimNullForgiving(string expression)
			=> expression.EndsWith("!", StringComparison.Ordinal) ? expression.Substring(0, expression.Length - 1) : expression;
	}

	sealed class UnsupportedPathException : Exception
	{
	}

	// A nullable value type isn't matched: its members, such as Value and HasValue, are read on the nullable value.
	static bool CanBeNull(IPathPart part) => part switch
	{
		Cast => true,
		MemberAccess member => !(member.MemberType?.IsValueType ?? member.IsValueType),
		IndexAccess index => !(index.ResultType?.IsValueType ?? index.IsValueType),
		MethodCall method => !method.ResultType.IsValueType,
		_ => false,
	};
}
