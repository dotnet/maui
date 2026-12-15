namespace Microsoft.Maui.Controls.BindingSourceGen;

/// <summary>Emits checks at the point a binding argument dereferences a possibly null receiver.</summary>
public sealed class MethodArgumentGuard(string source)
{
	int _checks;
	int _nextLocal;

	public bool HasChecks => _checks > 0;

	public const string Setup = """
		bool __mauiArgumentUnavailable = false;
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

	public const string Catch = "catch (global::System.NullReferenceException) when (__mauiArgumentUnavailable)";

	public string Extend(string receiver, IPathPart part)
		=> AccessExpressionBuilder.ExtendExpression(receiver, part, source, Format);

	public string CheckReceiver(string receiver)
	{
		_checks++;
		return $"__MauiCheckArgumentReceiver({receiver}, ref __mauiArgumentUnavailable)";
	}

	string Format(MethodArgument argument)
	{
		if (argument.Constant is not null)
			return AccessExpressionBuilder.ArgumentExpression(argument, source);

		var checksBefore = _checks;
		var parts = argument.Path.ToArray();
		var parameterType = argument.ParameterType;
		var expression = Read(source, 0, guardReceiver: false);
		return _checks == checksBefore ? AccessExpressionBuilder.ArgumentExpression(argument, source) : expression;

		string Read(string receiver, int index, bool guardReceiver)
		{
			for (; index < parts.Length; index++)
			{
				var part = parts[index];
				if (part is ConditionalAccess { Part: var inner })
				{
					var local = $"__mauiArg{_nextLocal++}";
					var rest = Read(Extend(local, inner), index + 1, Getter.CanBeNull(inner));
					return $"({receiver} switch {{ {{ }} {local} => {rest}, _ => default({parameterType})! }})";
				}

				if (guardReceiver && part is not Cast && Getter.DereferencesReceiver(part))
					receiver = CheckReceiver(receiver);
				receiver = Extend(receiver, part);
				guardReceiver = Getter.CanBeNull(part);
			}

			return $"({parameterType})({receiver})";
		}
	}
}
