namespace Microsoft.Maui.Controls.BindingSourceGen;

/// <summary>Emits checks at the point a binding argument dereferences a possibly null receiver.</summary>
public sealed class MethodArgumentGuard(string source, string unavailableFlag = "__mauiArgumentUnavailable", Func<string, string>? makeUnusedIdentifier = null)
{
	int _checks;
	int _nextLocal;
	string? _throwCheck;
	string? _genericCheck;
	Dictionary<(string Type, string Annotation, bool ReadOnly), string>? _refArgumentChecks;
	Dictionary<(string Type, string Annotation), string>? _convertedArgumentChecks;

	public bool HasChecks => _checks > 0;

	const string GenericCheckName = "__MauiCheckArgumentReceiver";
	const string GenericCheckBody = """
		<T>(T receiver, ref bool unavailable)
		{
			if (receiver is null)
			{
				unavailable = true;
				throw new global::System.NullReferenceException();
			}
			return receiver;
		}
		""";

	const string ThrowCheckBody = """
		(ref bool unavailable)
		{
			unavailable = true;
			return new global::System.NullReferenceException();
		}
		""";

	public const string Catch = "catch (global::System.NullReferenceException) when (__mauiArgumentUnavailable)";

	public const string Setup = "bool __mauiArgumentUnavailable = false;\nstatic T " + GenericCheckName + GenericCheckBody;

	public string GetCatch() => $"catch (global::System.NullReferenceException) when ({unavailableFlag})";

	public string GetSetup(IReadOnlyList<string>? statements = null) => $"bool {unavailableFlag} = false;"
		+ (_genericCheck is { } genericCheck && Uses(genericCheck + "(", statements) ? $"\nstatic T {genericCheck}{GenericCheckBody}" : string.Empty)
		+ (_throwCheck is { } throwCheck && (_refArgumentChecks is not null || _convertedArgumentChecks is not null || Uses(throwCheck + "(", statements))
			? $"\nstatic global::System.NullReferenceException {throwCheck}{ThrowCheckBody}" : string.Empty)
		+ (_refArgumentChecks is null ? string.Empty : string.Concat(_refArgumentChecks.Select(check =>
		{
			var (type, annotation, readOnly) = check.Key;
			var generic = type.Length == 0 ? "<T>" : "";
			var parameterType = type.Length == 0 ? "T" : type;
			return $"\n{(annotation.Length == 0 ? "" : $"[return: {annotation}]\n")}"
				+ $"static ref {(readOnly ? "readonly " : "")}{parameterType} {check.Value}{generic}("
				+ $"{(annotation.Length == 0 ? "" : $"[{annotation}] ")}{(readOnly ? "in" : "ref")} {parameterType} argument, object? receiver, scoped ref bool unavailable)"
				+ $"\n{{\n\tif (receiver is null) throw {_throwCheck}(ref unavailable);\n\treturn ref argument;\n}}";
		})))
		+ (_convertedArgumentChecks is null ? string.Empty : string.Concat(_convertedArgumentChecks.Select(check =>
			$"\n{(check.Key.Annotation.Length == 0 ? "" : $"[return: {check.Key.Annotation}]\n")}"
			+ $"static {check.Key.Type} {check.Value}({(check.Key.Annotation.Length == 0 ? "" : $"[{check.Key.Annotation}] ")}{check.Key.Type} argument, object? receiver, ref bool unavailable)"
			+ $"\n{{\n\tif (receiver is null) throw {_throwCheck}(ref unavailable);\n\treturn argument;\n}}")));

	static bool Uses(string name, IReadOnlyList<string>? statements)
		=> statements is null || statements.Any(statement => statement.IndexOf(name, StringComparison.Ordinal) >= 0);

	internal static bool ChecksReceiverAfterArguments(IPathPart part)
		=> part is MethodCall { Arguments.Length: > 0 } or IndexAccess { UserDefinedConversionType: not null };

	public string Extend(string receiver, IPathPart part, bool checkCallReceiver = false)
	{
		if (part is MethodCall { FileLocalExtensionType: { } type, ExtensionIsGloballyImported: false } extension)
			return AccessExpressionBuilder.QualifiedExtensionExpression(type, extension, receiver, extension.Arguments.Select(Format));

		if (checkCallReceiver && part is MethodCall { Arguments.Length: > 0 } method)
		{
			var local = NewLocal();
			var arguments = method.Arguments.Select(Format).ToArray();
			arguments[arguments.Length - 1] = CheckAfterArgument(local, arguments[arguments.Length - 1]);
			return $"({receiver} switch {{ var {local} => {local}!.{method.MethodName}{method.TypeArguments}({string.Join(", ", arguments)}) }})";
		}
		if (checkCallReceiver && part is IndexAccess { UserDefinedConversionType: { } convertedType } index)
		{
			var local = NewLocal();
			// Capture only the receiver so the guarded indexer can still be an assignment target.
			return AccessExpressionBuilder.FormatIndexAccess($"({receiver} is var {local} ? {local}! : default!)", index,
				argument => CheckAfterImplicitConversion(local, argument, convertedType, index.ConversionAccessedMembers));
		}
		return AccessExpressionBuilder.ExtendExpression(receiver, part, source, Format);
	}

	public string CheckReceiver(string receiver, bool preserveDataflow = false)
	{
		if (preserveDataflow)
			return $"({receiver} ?? {ThrowMissingReceiver()})";

		_checks++;
		var check = _genericCheck ??= UnusedIdentifier(GenericCheckName);
		return $"{check}({receiver}, ref {unavailableFlag})";
	}

	public string CheckAfterArgument(string receiver, string argument)
	{
		var local = NewLocal();
		return $"({argument} switch {{ var {local} when {receiver} is null => {ThrowMissingReceiver()}, var {local} => {local} }})";
	}

	string NewLocal() => UnusedIdentifier($"__mauiArg{_nextLocal++}");

	string UnusedIdentifier(string name) => makeUnusedIdentifier?.Invoke(name) ?? name;

	string RequireThrowCheck() => _throwCheck ??= UnusedIdentifier("__MauiMissingTypeReceiver");

	/// <summary>Checks the receiver after a by-reference argument is evaluated, preserving its reference and annotation.</summary>
	public string CheckAfterRefArgument(string receiver, string argument, string type, bool readOnly, int? accessedMembers)
	{
		_checks++;
		RequireThrowCheck();
		var checks = _refArgumentChecks ??= new();
		var key = (accessedMembers is null ? "" : type, AccessedMembersAnnotation(accessedMembers), readOnly);
		if (!checks.TryGetValue(key, out var check))
		{
			check = UnusedIdentifier($"__MauiCheckRefArgument{checks.Count}");
			checks.Add(key, check);
		}
		return $"{check}({(readOnly ? "in" : "ref")} {argument}, {receiver}, ref {unavailableFlag})";
	}

	/// <summary>Checks the receiver after the argument implicitly converts to the original parameter type.</summary>
	public string CheckAfterImplicitConversion(string receiver, string argument, string type, int? accessedMembers)
	{
		var checks = _convertedArgumentChecks ??= new();
		var key = (type, AccessedMembersAnnotation(accessedMembers));
		if (!checks.TryGetValue(key, out var check))
		{
			check = UnusedIdentifier($"__MauiCheckConvertedArgument{checks.Count}");
			checks.Add(key, check);
			_checks++;
			RequireThrowCheck();
		}

		return $"{check}({argument}, {receiver}, ref {unavailableFlag})";
	}

	internal static string AccessedMembersAnnotation(int? accessedMembers)
		=> accessedMembers is { } members
			? $"global::System.Diagnostics.CodeAnalysis.DynamicallyAccessedMembers((global::System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes){members.ToString(System.Globalization.CultureInfo.InvariantCulture)})"
			: "";

	string ThrowMissingReceiver()
	{
		_checks++;
		return $"throw {RequireThrowCheck()}(ref {unavailableFlag})";
	}

	string Format(MethodArgument argument)
	{
		if (argument.Constant is not null)
			return AccessExpressionBuilder.ArgumentExpression(argument, source);

		var checksBefore = _checks;
		var parts = argument.Path.ToArray();
		var expression = ReadPath(source, parts, 0, parts.Length, previous: null, argument.ParameterType);
		return _checks == checksBefore ? AccessExpressionBuilder.ArgumentExpression(argument, source) : expression;
	}

	internal string ReadDeferredReceiver(string receiver, IPathPart[] parts, int index, ConditionalAccess conditional)
		=> ReadConditional(receiver, parts, index, index + conditional.DeferredReceiverLength, conditional, conditional.DeferredReceiverType!);

	string ReadConditional(string receiver, IPathPart[] parts, int index, int end, ConditionalAccess conditional, string resultType)
	{
		var local = NewLocal();
		var rest = ReadPath(Extend(local, conditional.Part), parts, index + 1, end, conditional.Part, resultType);
		var missing = conditional.ResultIsDereferenced ? ThrowMissingReceiver() : $"default({resultType})!";
		return $"({receiver} switch {{ {{ }} {local} => {rest}, _ => {missing} }})";
	}

	string ReadPath(string receiver, IPathPart[] parts, int index, int end, IPathPart? previous, string resultType)
	{
		for (; index < end; index++)
		{
			var part = parts[index];
			if (part is ConditionalAccess { DeferredReceiverLength: > 0 } deferred)
			{
				receiver = ReadDeferredReceiver(receiver, parts, index, deferred);
				index += deferred.DeferredReceiverLength - 1;
				previous = parts[index] is ConditionalAccess optional ? optional.Part : parts[index];
				continue;
			}

			if (part is ConditionalAccess conditional)
				return ReadConditional(receiver, parts, index, end, conditional, resultType);

			var check = previous is not null && Getter.CanBeNull(previous) && part is not Cast && Getter.DereferencesReceiver(part);
			var checkCall = check && ChecksReceiverAfterArguments(part);
			if (check && !checkCall)
				receiver = CheckReceiver(receiver, preserveDataflow: IsTypeReceiver(previous!));
			receiver = Extend(receiver, part, checkCall);
			previous = part;
		}

		return $"({resultType})({receiver})";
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
