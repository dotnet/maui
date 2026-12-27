namespace Microsoft.Maui.Controls.BindingSourceGen;

/// <summary>
/// The null checks that distinguish an unavailable typed binding path from an exception thrown by user code.
/// </summary>
/// <remarks>
/// Simple chains check each receiver as it is read. Other expressions keep the caller's evaluation and probe only
/// after its getter throws a <see cref="System.NullReferenceException"/>. The probe does not read the final value,
/// and a null-conditional access that short-circuits does not establish an unavailable path.
/// The compiled binding exception compatibility switch skips the probe and applies the fallback directly.
/// </remarks>
/// <param name="PatternMatchingExpressions">The patterns that read the objects of the path, which all have to match.</param>
/// <param name="ReadPrefixLength">The number of parts at the start of the path that the patterns read.</param>
public sealed record Getter(string[] PatternMatchingExpressions, int ReadPrefixLength)
{
	((string Expression, string Local, bool Conditional)[] Checks, string Value, MethodArgumentGuard Guard)? SingleRead { get; init; }

	TypeDescription? ConversionSourceType { get; init; }

	public static Getter From(BindingInvocationDescription binding)
	{
		// The binding only calls the getter with a source.
		var source = binding.SourceType is { IsValueType: false, IsNullable: true } ? "source!" : "source";
		var path = binding.Path.ToArray();
		var getter = From(path, source);
		if ((getter.PatternMatchingExpressions.Length == 0 && !path.Any(static part =>
				part is ConditionalAccess { DeferredReceiverLength: > 0 } || IsNewSingleReadExtension(part)))
			|| !binding.GetterIsParameterMemberChain ||
			binding.SourceType.IsGenericParameter ||
			(binding.SourceType.IsValueType && (path[0] is not MemberAccess { MemberType.IsValueType: false }
				|| path.Any(static part => part is not MemberAccess))) ||
			(path.Length == 1 && path[0] is not MethodCall { Arguments.Length: > 0 }) ||
			path.Any(part => GetResultType(part) is null) ||
			path.Take(path.Length - 1).Any(part => GetResultType(part) is not { IsGenericParameter: false, GlobalName: not "dynamic" }) ||
			// A cast after an ungrouped conditional can end its short-circuit region.
			path.SkipWhile(static part => part is not ConditionalAccess { ResultIsDereferenced: false }).Any(static part => part is Cast) ||
			(path[path.Length - 1] is MemberAccess { IsGetterAccessible: false } terminal
				&& (!binding.CanEmitOptionalUnsafeAccessors || terminal is not { Kind: AccessorKind.Property, RequiresCallerGetter: false } || path.Take(path.Length - 1).Any(part =>
					part is MemberAccess { IsGetterAccessible: false } prefix && prefix.MemberName == terminal.MemberName))) ||
			path.Any(HasArgumentRequiringCallerScope))
			return getter;

		var checks = new List<(string, string, bool)>();
		var guard = new MethodArgumentGuard("source");
		var receiver = source;
		var readPrefixLength = getter.ReadPrefixLength;
		for (int i = 0; i < path.Length; i++)
		{
			var part = path[i];
			if (part is MemberAccess { IsGetterAccessible: false })
				readPrefixLength = Math.Max(readPrefixLength, i + 1);

			var conditional = part as ConditionalAccess;
			if (conditional is { DeferredReceiverLength: > 0 })
			{
				receiver = guard.ReadDeferredReceiver(receiver, path, i, conditional);
				i += conditional.DeferredReceiverLength - 1;
				continue;
			}

			var checkReceiver = i > 0 && part is not Cast && DereferencesReceiver(part)
				&& CanBeNull(path[i - 1] is ConditionalAccess { Part: var previous } ? previous : path[i - 1]);
			if (conditional is null && checkReceiver && !MethodArgumentGuard.ChecksReceiverAfterArguments(part)
				&& GetResultType(path[i - 1])?.IsReflectionType == true)
			{
				receiver = guard.CheckReceiver(receiver, preserveDataflow: true);
			}
			else if (conditional is not null || (checkReceiver && !MethodArgumentGuard.ChecksReceiverAfterArguments(part)))
			{
				var local = $"receiver{checks.Count}";
				checks.Add((receiver, local, conditional is { ResultIsDereferenced: false }));
				receiver = local;
			}
			if (part is Cast { IsExplicit: true, TargetType: var target })
			{
				var castType = i + 1 < path.Length && path[i + 1] is ConditionalAccess ? target.GlobalName + "?" : target.ToString();
				receiver = $"(({castType})({receiver}))";
			}
			else
			{
				receiver = guard.Extend(receiver, conditional?.Part ?? part, checkCallReceiver: checkReceiver && conditional is null);
			}
		}
		return getter with
		{
			ReadPrefixLength = readPrefixLength,
			SingleRead = (checks.ToArray(), receiver, guard),
			ConversionSourceType = binding.GetterConversionSourceType,
		};

		static TypeDescription? GetResultType(IPathPart part) => part switch
		{
			MemberAccess { Kind: not null, IsExtension: false } member
				when member.IsGetterAccessible || member.ContainingType is { IsValueType: false, IsGenericParameter: false }
				=> member.MemberType,
			MemberAccess { IsGetterAccessible: true, ExtensionResolvesInGeneratedCode: true } member => member.MemberType,
			IndexAccess index when index.NamedArgumentExpression is not null || index.Index is int or string or EnumIndex => index.ResultType,
			AttachedPropertyAccess attached => attached.PropertyType,
			Cast { TargetType.IsValueType: false } cast => cast.TargetType,
			MethodCall method when !method.IsExtension || method.ExtensionIsGloballyImported || method.FileLocalExtensionType is not null => method.ResultType,
			ConditionalAccess conditional => conditional.Part is MemberAccess { IsExtension: false } bound
				? bound.MemberType : GetResultType(conditional.Part),
			_ => null,
		};
	}

	static bool HasArgumentRequiringCallerScope(IPathPart part)
		=> (part is ConditionalAccess conditional ? conditional.Part : part) is MethodCall { Arguments.Length: > 0 } method
			&& method.Arguments.Any(RequiresCallerScope);

	internal static bool RequiresCallerScope(MethodArgument argument)
		=> argument.RequiresCallerScope || HasRestrictedPathPart(argument);

	static bool HasRestrictedPathPart(MethodArgument argument)
		=> argument.Constant is null && argument.Path.Any(part =>
			(part is ConditionalAccess conditional ? conditional.Part : part) is
				MemberAccess { IsExtension: true, ExtensionResolvesInGeneratedCode: false }
			|| (part is ConditionalAccess optional ? optional.Part : part) is MethodCall { IsExtension: true, ExtensionIsGloballyImported: false }
			|| HasArgumentRequiringCallerScope(part));

	public static Getter From(IReadOnlyList<IPathPart> path, string sourceVariableName = "source")
	{
		var reader = new Reader(sourceVariableName);
		reader.ReadPath(path);
		return new Getter(reader.Patterns.ToArray(), reader.ReadPrefixLength);
	}

	// Rethrow into a filter after the lambda unwinds, so its finally blocks run first and a probe failure
	// cannot replace the original exception.
	internal string ToInterceptedLambdaBody() => SingleRead is not null
		? ToSingleReadBody(value => $"return ({PreserveConversionSource(value)}, true);",
			$"return ({(ConversionSourceType is { } type ? $"default({type})!" : "default!")}, true);")
		: ToLambdaBody("getter(source)");

	internal string ToTargetTypedLambdaBody(string convertedValue, TypeDescription propertyType)
		=> SingleRead is not null
			? ToSingleReadBody(
				value => $"{propertyType} bindingValue = {PreserveConversionSource(value)};\n\treturn ({convertedValue.Replace("getter(source)", "bindingValue")}, true);",
				ConversionSourceType is { } type
					? $"{{ {propertyType} bindingValue = default({type})!; return ({convertedValue.Replace("getter(source)", "bindingValue")}, true); }}"
					: $"return ({convertedValue.Replace("getter(source)", $"default({propertyType})!")}, true);")
			: ToLambdaBody(convertedValue);

	string PreserveConversionSource(string value) => ConversionSourceType is { } type ? $"({type})({value})" : value;

	internal static bool IsFileLocalExtension(IPathPart part)
			=> (part is ConditionalAccess conditional ? conditional.Part : part) is
				MethodCall { IsExtension: true, ExtensionIsGloballyImported: false };

	// These qualified calls can be generated for a single evaluation, but should not add reads to the exception probe.
	static bool IsNewSingleReadExtension(IPathPart part) => part is
		ConditionalAccess { Part: MethodCall { FileLocalExtensionType: not null, ExtensionIsGloballyImported: false } }
		or MethodCall { FileLocalExtensionType: not null, ExtensionIsGloballyImported: false, TypeArguments.Length: > 0 };

	string ToSingleReadBody(Func<string, string> returnValue, string returnNull)
	{
		var (checks, value, guard) = SingleRead!.Value;
		var lines = checks.Select(check => $"\tif ({check.Expression} is not {{ }} {check.Local}) "
			+ (check.Conditional ? returnNull : "return (default!, false);"));
		var body = $"{string.Join("\n", lines)}\n\t{returnValue(value)}";
		return guard.HasChecks
			? $"{{\n{guard.GetSetup()}\ntry\n{{\n{body}\n}}\n{MethodArgumentGuard.Catch} {{ return (default!, false); }}\n}}"
			: $"{{\n{body}\n}}";
	}

	public string ToLambdaBody(string valueExpression)
		=> PatternMatchingExpressions.Length == 0
			? $"({valueExpression}, true)"
			: $$"""
				{
					try
					{
						return ({{valueExpression}}, true);
					}
					catch (global::System.NullReferenceException)
					{
						if (global::System.AppContext.TryGetSwitch("Microsoft.Maui.Controls.SwallowCompiledBindingExceptions", out var swallow) && swallow)
							return (default!, false);

						try
						{
							throw;
						}
						catch (global::System.NullReferenceException) when (!({{string.Join(" && ", PatternMatchingExpressions)}}))
						{
							return (default!, false);
						}
					}
				}
				""";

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
				if (IsFileLocalExtension(part)
					&& (part is not MethodCall { FileLocalExtensionType: not null } || IsNewSingleReadExtension(part)))
					return;

				if (part is ConditionalAccess { DeferredReceiverLength: > 0 } deferred
					&& i + deferred.DeferredReceiverLength == path.Count - 1
					&& path[path.Count - 1] is MethodCall { Arguments.Length: > 0 } outer
					&& outer.Arguments.All(static argument => argument.Constant is not null))
				{
					var end = i + deferred.DeferredReceiverLength;
					var grouped = TrimNullForgiving(expression);
					if (deferred.DeferredReceiverIsReplayable)
					{
						for (int j = i; j < end; j++)
							grouped = AccessExpressionBuilder.ExtendExpression(grouped, path[j], sourceVariableName);
					}

					// A null input makes the grouped receiver null. Don't replay a method to inspect its result.
					patterns.Add($"({grouped}) is not null");
					Read((deferred.DeferredReceiverIsReplayable ? end : i) + pathOffset);
					return;
				}

				var isLastPart = i == path.Count - 1;
				if (part is ConditionalAccess { Part: var dereferencedPart, ResultIsDereferenced: true })
				{
					var local = NewLocal();
					patterns.Add($"{TrimNullForgiving(expression)} is {{}} {local}");
					expression = local;
					part = dereferencedPart;
					Read(pathOffset + i);
				}
				else if (part is ConditionalAccess { Part: var innerPart })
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

				if (part is MethodCall { Arguments.Length: > 0 } method && (isLastPart || HasArgumentRequiringCallerScope(method)))
				{
					CaptureCallReceiver(expression, patterns);
					Read(pathOffset + i);
					ReadArguments(method, patterns);
					return;
				}

				if (isLastPart)
					return;

				expression = Extend(expression, part, patterns);

				// The next part dereferences the value: a null object ends the path, like in a reflection binding.
				if (DereferencesReceiver(path[i + 1]) && CanBeNull(part))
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
			for (int i = 0; i < path.Count; i++)
			{
				var part = path[i];
				if (part is ConditionalAccess)
				{
					// Check dereferences only in the branch that evaluates them, then keep the lifted value
					// (including null) as the enclosing method's argument.
					Check(expression, path.Skip(i).ToArray(), patterns, pathOffset: null);
					for (; i < path.Count; i++)
						expression = AccessExpressionBuilder.ExtendExpression(TrimNullForgiving(expression), path[i], sourceVariableName);
					return expression;
				}

				expression = Extend(expression, part, patterns);
				if (i < path.Count - 1 && DereferencesReceiver(path[i + 1]) && CanBeNull(part))
				{
					var local = NewLocal();
					patterns.Add($"{expression} is {{}} {local}");
					expression = local;
				}
			}

			return expression;
		}

		string Extend(string expression, IPathPart part, List<string> patterns)
		{
			if (part is not MethodCall method)
				return AccessExpressionBuilder.ExtendExpression(expression, part, sourceVariableName);

			if (method.Arguments.Length > 0)
				expression = CaptureCallReceiver(expression, patterns);
			var arguments = ReadArguments(method, patterns);
			return method is { FileLocalExtensionType: { } type, ExtensionIsGloballyImported: false }
				? AccessExpressionBuilder.QualifiedExtensionExpression(type, method, expression, arguments)
				: $"{expression}.{method.MethodName}{method.TypeArguments}({string.Join(", ", arguments)})";
		}

		string CaptureCallReceiver(string expression, List<string> patterns)
		{
			if (expression == sourceVariableName)
				return expression;

			var receiver = NewLocal();
			patterns.Add($"({expression}) is var {receiver}");
			return receiver;
		}

		string[] ReadArguments(MethodCall method, List<string> patterns)
		{
			var arguments = new string[method.Arguments.Length];
			for (int i = 0; i < arguments.Length; i++)
			{
				var argument = method.Arguments[i];
				if (argument.Constant is { } constant)
				{
					arguments[i] = $"({argument.ParameterType})({constant})";
					continue;
				}

				// The original delegate keeps the caller's imports and annotations. A later argument
				// can't establish what happened in an earlier expression that the probe cannot read.
				if (argument.RequiresCallerScope && argument.CanProbeReceiverBeforeCallerScopedRead
					&& !HasRestrictedPathPart(argument))
				{
					Check(sourceVariableName, argument.Path.ToArray(), patterns, pathOffset: null);
					break;
				}
				if (RequiresCallerScope(argument))
					break;

				var value = ReadValue(argument.Path.ToArray(), patterns);
				var local = NewLocal();
				// Finish this argument before inspecting any receivers in the next argument.
				patterns.Add($"(({argument.ParameterType})({value})) is var {local}");
				arguments[i] = local;
			}
			return arguments;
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

	internal static bool DereferencesReceiver(IPathPart part)
		=> part is not (ConditionalAccess or MemberAccess { IsExtension: true } or MethodCall { IsExtension: true });

	// A nullable value type isn't matched: its members, such as Value and HasValue, are read on the nullable value.
	internal static bool CanBeNull(IPathPart part) => part switch
	{
		Cast => true,
		MemberAccess member => !(member.MemberType?.IsValueType ?? member.IsValueType),
		IndexAccess index => !(index.ResultType?.IsValueType ?? index.IsValueType),
		MethodCall method => !method.ResultType.IsValueType,
		AttachedPropertyAccess attached => !attached.PropertyType.IsValueType,
		_ => false,
	};
}
