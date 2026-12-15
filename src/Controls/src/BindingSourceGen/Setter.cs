namespace Microsoft.Maui.Controls.BindingSourceGen;

using static Microsoft.Maui.Controls.BindingSourceGen.UnsafeAccessorsMethodName;

public sealed record Setter(
	string[] PatternMatchingExpressions,
	string AssignmentStatement,
	string[] CopyBackStatements)
{
	public static Setter From(
		IEnumerable<IPathPart> path,
		string sourceVariableName = "source",
		string assignedValueExpression = "value")
		=> From(path, sourceVariableName, assignedValueExpression, guardDereferences: false);

	public static Setter From(
		IEnumerable<IPathPart> path,
		string sourceVariableName,
		string assignedValueExpression,
		bool guardDereferences,
		MethodArgumentGuard? argumentGuard = null)
	{
		string accessAccumulator = sourceVariableName;
		List<string> patternMatchingExpressions = new();
		List<string> copyBackStatements = new();
		bool skipNextConditionalAccess = false;

		string Extend(string receiver, IPathPart part) => argumentGuard?.Extend(receiver, part)
			?? AccessExpressionBuilder.ExtendExpression(receiver, part, sourceVariableName);

		void AddPatternMatchingExpression(string pattern)
		{
			var tmpVariableName = $"p{patternMatchingExpressions.Count}";
			patternMatchingExpressions.Add($"{accessAccumulator} is {pattern} {tmpVariableName}");
			accessAccumulator = tmpVariableName;
		}

		var parts = path as IReadOnlyList<IPathPart> ?? path.ToArray();
		var lastCopyBack = -1;
		if (guardDereferences && argumentGuard is not null)
		{
			for (int i = parts.Count - 1; i >= 0; i--)
			{
				if (RequiresCopyBack(parts, i))
				{
					lastCopyBack = i;
					break;
				}
			}
		}

		for (int i = 0; i < parts.Count; i++)
		{
			var part = parts[i];
			var skipConditionalAccess = skipNextConditionalAccess;
			skipNextConditionalAccess = false;
			bool isLastPart = i == parts.Count - 1;

			if (part is Cast { TargetType: var targetType })
			{
				AddPatternMatchingExpression(targetType.GlobalName);

				// the current `is T` expression makes sure that the value is not null
				// so if a conditional access to a member/indexer follows, we can skip the next null check
				skipNextConditionalAccess = true;
			}
			else if (part is ConditionalAccess { Part: var innerPart })
			{
				if (!skipConditionalAccess)
				{
					AddPatternMatchingExpression("{}");
				}

				var copyBackTarget = accessAccumulator;
				accessAccumulator = Extend(accessAccumulator, innerPart);

				// A value-type member/indexer result accessed mid-path through a possibly-null receiver
				// is an rvalue, so a following inline member/index assignment would fail with CS1612
				// ("cannot modify the return value ... because it is not a variable"). Capture it into a
				// local first. If the next part is itself a conditional access, it introduces its own
				// local, so no extra capture is needed.
				if (RequiresCopyBack(parts, i))
				{
					AddPatternMatchingExpression("{}");
					copyBackStatements.Add(BuildAssignmentStatement(copyBackTarget, innerPart, accessAccumulator));
				}
			}
			else if (RequiresCopyBack(parts, i))
			{
				var copyBackTarget = accessAccumulator;
				accessAccumulator = Extend(accessAccumulator, part);
				AddPatternMatchingExpression("{}");
				copyBackStatements.Add(BuildAssignmentStatement(copyBackTarget, part, accessAccumulator));
			}
			else if (!isLastPart)
			{
				// For non-last parts, extend the expression using the getter path
				accessAccumulator = Extend(accessAccumulator, part);
			}
			// For the last part, we don't extend the expression here
			// The assignment is handled by BuildAssignmentStatement

			var valuePart = part is ConditionalAccess conditional ? conditional.Part : part;
			if (guardDereferences && !isLastPart && valuePart is not Cast
				&& parts[i + 1] is not (ConditionalAccess or Cast) && Getter.CanBeNull(valuePart))
			{
				// A copy-back reevaluates its receiver. Check each read instead of sharing a pattern local.
				if (i < lastCopyBack && argumentGuard is not null)
					accessAccumulator = argumentGuard.CheckReceiver(accessAccumulator) + "!";
				else
					AddPatternMatchingExpression("{}");
			}
		}

		return new Setter(
			patternMatchingExpressions.ToArray(),
			AssignmentStatement: BuildAssignmentStatement(accessAccumulator, parts.Count > 0 ? parts[parts.Count - 1] : null, assignedValueExpression),
			CopyBackStatements: copyBackStatements.AsEnumerable().Reverse().ToArray());
	}

	// Fields and array elements are variables; value-type properties and indexers return a copy.
	internal static bool RequiresCopyBack(IReadOnlyList<IPathPart> parts, int index)
	{
		if (index == parts.Count - 1 || parts[index + 1] is ConditionalAccess)
		{
			return false;
		}

		var part = parts[index] is ConditionalAccess conditional ? conditional.Part : parts[index];
		return part switch
		{
			MemberAccess { IsValueType: true, Kind: not AccessorKind.Field } => true,
			IndexAccess { IsValueType: true, IsArrayElement: false } => true,
			_ => false,
		};
	}

	public static string BuildAssignmentStatement(string accessAccumulator, IPathPart? lastPart, string assignedValueExpression = "value") =>
		lastPart switch
		{
			MemberAccess { Kind: AccessorKind.Field, IsSetterAccessible: false } memberAccess => $"{CreateUnsafeFieldAccessorMethodName(memberAccess.MemberName)}({accessAccumulator}) = {assignedValueExpression};",
			MemberAccess { Kind: AccessorKind.Property, IsSetterAccessible: false } memberAccess => $"{CreateUnsafePropertyAccessorSetMethodName(memberAccess.MemberName)}({accessAccumulator}, {assignedValueExpression});",
			MemberAccess memberAccess => $"{accessAccumulator}.{memberAccess.MemberName} = {assignedValueExpression};",
			IndexAccess indexAccess => indexAccess.Index switch
			{
				int numericIndex => $"{accessAccumulator}[{numericIndex}] = {assignedValueExpression};",
				EnumIndex enumIndex => $"{accessAccumulator}[{enumIndex.FullyQualifiedEnumValue}] = {assignedValueExpression};",
				string stringIndex => $"{accessAccumulator}[\"{stringIndex}\"] = {assignedValueExpression};",
				_ => throw new NotSupportedException($"Unsupported index type: {indexAccess.Index.GetType()}"),
			},
			_ => $"{accessAccumulator} = {assignedValueExpression};",
		};
}
