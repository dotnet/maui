namespace Microsoft.Maui.Controls.BindingSourceGen;

/// <summary>Emits checks at the point a binding argument dereferences a possibly null receiver.</summary>
public sealed class MethodArgumentGuard(string source)
{
	int _checks;
	int _nextLocal;
	bool _hasThrowCheck;
	bool _hasGenericCheck;
	bool _hasRefCheck;
	bool _hasInCheck;
	Dictionary<(string Type, string Annotation), string>? _convertedArgumentChecks;

	public bool HasChecks => _checks > 0;

	const string UnavailableFlag = "bool __mauiArgumentUnavailable = false;";

	const string GenericCheck = """
		static T __MauiCheckArgumentReceiver<T>(T receiver, ref bool unavailable)
		{
			if (receiver is null)
			{
				unavailable = true;
				throw new global::System.NullReferenceException();
			}
			return receiver;
		}
		""";

	const string ThrowCheck = """
		static global::System.NullReferenceException __MauiMissingTypeReceiver(ref bool unavailable)
		{
			unavailable = true;
			return new global::System.NullReferenceException();
		}
		""";

	const string RefCheck = """
		static ref T __MauiCheckRefArgument<T>(ref T argument, object? receiver, scoped ref bool unavailable)
		{
			if (receiver is null) throw __MauiMissingTypeReceiver(ref unavailable);
			return ref argument;
		}
		""";

	const string InCheck = """
		static ref readonly T __MauiCheckInArgument<T>(in T argument, object? receiver, scoped ref bool unavailable)
		{
			if (receiver is null) throw __MauiMissingTypeReceiver(ref unavailable);
			return ref argument;
		}
		""";

	public const string Catch = "catch (global::System.NullReferenceException) when (__mauiArgumentUnavailable)";

	public const string Setup = UnavailableFlag + "\n" + GenericCheck;

	public string GetSetup(IReadOnlyList<string>? statements = null) => UnavailableFlag
		+ (_hasGenericCheck && Uses("__MauiCheckArgumentReceiver(", statements) ? "\n" + GenericCheck : string.Empty)
		+ (_hasThrowCheck && (_hasRefCheck || _hasInCheck || Uses("__MauiMissingTypeReceiver(", statements)) ? "\n" + ThrowCheck : string.Empty)
		+ (_hasRefCheck ? "\n" + RefCheck : string.Empty)
		+ (_hasInCheck ? "\n" + InCheck : string.Empty)
		+ (_convertedArgumentChecks is null ? string.Empty : string.Concat(_convertedArgumentChecks.Select(check =>
			$"\n{(check.Key.Annotation.Length == 0 ? "" : $"[return: {check.Key.Annotation}]\n")}"
			+ $"static {check.Key.Type} {check.Value}({(check.Key.Annotation.Length == 0 ? "" : $"[{check.Key.Annotation}] ")}{check.Key.Type} argument, object? receiver, ref bool unavailable)"
			+ "\n{\n\tif (receiver is null) throw __MauiMissingTypeReceiver(ref unavailable);\n\treturn argument;\n}")));

	static bool Uses(string name, IReadOnlyList<string>? statements)
		=> statements is null || statements.Any(statement => statement.IndexOf(name, StringComparison.Ordinal) >= 0);

	public string Extend(string receiver, IPathPart part, bool checkCallReceiver = false)
	{
		if (checkCallReceiver && part is MethodCall { Arguments.Length: > 0 } method)
		{
			var local = $"__mauiArg{_nextLocal++}";
			var arguments = method.Arguments.Select(Format).ToArray();
			arguments[arguments.Length - 1] = CheckAfterArgument(local, arguments[arguments.Length - 1]);
			return $"({receiver} switch {{ var {local} => {local}!.{method.MethodName}{method.TypeArguments}({string.Join(", ", arguments)}) }})";
		}
		return AccessExpressionBuilder.ExtendExpression(receiver, part, source, Format);
	}

	public string CheckReceiver(string receiver, bool preserveDataflow = false)
	{
		if (preserveDataflow)
			return $"({receiver} ?? {ThrowMissingReceiver()})";

		_checks++;
		_hasGenericCheck = true;
		return $"__MauiCheckArgumentReceiver({receiver}, ref __mauiArgumentUnavailable)";
	}

	public string CheckAfterArgument(string receiver, string argument)
	{
		var local = $"__mauiArg{_nextLocal++}";
		return $"({argument} switch {{ var {local} when {receiver} is null => {ThrowMissingReceiver()}, var {local} => {local} }})";
	}

	/// <summary>Checks the receiver after a writable reference is evaluated, preserving the reference.</summary>
	public string CheckAfterRefArgument(string receiver, string argument)
	{
		_checks++;
		_hasThrowCheck = true;
		_hasRefCheck = true;
		return $"__MauiCheckRefArgument(ref {argument}, {receiver}, ref __mauiArgumentUnavailable)";
	}

	/// <summary>Checks the receiver after a readonly reference is evaluated, preserving the reference.</summary>
	public string CheckAfterInArgument(string receiver, string argument)
	{
		_checks++;
		_hasThrowCheck = true;
		_hasInCheck = true;
		return $"__MauiCheckInArgument(in {argument}, {receiver}, ref __mauiArgumentUnavailable)";
	}

	/// <summary>Checks the receiver after the argument implicitly converts to the original parameter type.</summary>
	public string CheckAfterImplicitConversion(string receiver, string argument, string type, int? accessedMembers)
	{
		var checks = _convertedArgumentChecks ??= new();
		var annotation = accessedMembers is { } members
			? $"global::System.Diagnostics.CodeAnalysis.DynamicallyAccessedMembers((global::System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes){members.ToString(System.Globalization.CultureInfo.InvariantCulture)})"
			: "";
		var key = (type, annotation);
		if (!checks.TryGetValue(key, out var check))
		{
			check = $"__MauiCheckConvertedArgument{checks.Count}";
			checks.Add(key, check);
			_checks++;
			_hasThrowCheck = true;
		}

		return $"{check}({argument}, {receiver}, ref __mauiArgumentUnavailable)";
	}

	string ThrowMissingReceiver()
	{
		_checks++;
		_hasThrowCheck = true;
		return "throw __MauiMissingTypeReceiver(ref __mauiArgumentUnavailable)";
	}

	string Format(MethodArgument argument)
	{
		if (argument.Constant is not null)
			return AccessExpressionBuilder.ArgumentExpression(argument, source);

		var checksBefore = _checks;
		var parts = argument.Path.ToArray();
		var parameterType = argument.ParameterType;
		var expression = Read(source, 0, previous: null);
		return _checks == checksBefore ? AccessExpressionBuilder.ArgumentExpression(argument, source) : expression;

		string Read(string receiver, int index, IPathPart? previous)
		{
			for (; index < parts.Length; index++)
			{
				var part = parts[index];
				if (part is ConditionalAccess { Part: var inner, ResultIsDereferenced: var dereferenced })
				{
					var local = $"__mauiArg{_nextLocal++}";
					var rest = Read(Extend(local, inner), index + 1, inner);
					var missing = dereferenced ? ThrowMissingReceiver() : $"default({parameterType})!";
					return $"({receiver} switch {{ {{ }} {local} => {rest}, _ => {missing} }})";
				}

				var check = previous is not null && Getter.CanBeNull(previous) && part is not Cast && Getter.DereferencesReceiver(part);
				var checkCall = check && part is MethodCall { Arguments.Length: > 0 };
				if (check && !checkCall)
					receiver = CheckReceiver(receiver, preserveDataflow: IsTypeReceiver(previous!));
				receiver = Extend(receiver, part, checkCall);
				previous = part;
			}

			return $"({parameterType})({receiver})";
		}
	}

	static bool IsTypeReceiver(IPathPart part) => (part switch
	{
		MemberAccess member => member.MemberType,
		MethodCall method => method.ResultType,
		IndexAccess index => index.ResultType,
		Cast cast => cast.TargetType,
		_ => null,
	})?.IsReflectionType == true;
}
