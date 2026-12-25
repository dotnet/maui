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
		string assignedValueExpression = "value",
		bool copyBackNullableReceivers = false)
	{
		string accessAccumulator = sourceVariableName;
		List<string> patternMatchingExpressions = new();
		List<string> copyBackStatements = new();
		bool skipNextConditionalAccess = false;

		void AddPatternMatchingExpression(string pattern)
		{
			var tmpVariableName = $"p{patternMatchingExpressions.Count}";
			patternMatchingExpressions.Add($"{accessAccumulator} is {pattern} {tmpVariableName}");
			accessAccumulator = tmpVariableName;
		}

		var parts = path as IReadOnlyList<IPathPart> ?? path.ToArray();
		var assignmentPart = parts.Count > 0 ? parts[parts.Count - 1] : null;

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
				continue;
			}

			if (part is ConditionalAccess { Part: var innerPart })
			{
				if (!skipConditionalAccess)
				{
					AddPatternMatchingExpression("{}");
				}

				part = innerPart;
			}

			if (isLastPart)
			{
				assignmentPart = part;
				break;
			}

			var copyBackTarget = accessAccumulator;
			accessAccumulator = AccessExpressionBuilder.ExtendExpression(accessAccumulator, part);

			var nextPart = parts[i + 1];
			var unwrapsMutatedReceiver = copyBackNullableReceivers
				&& nextPart is ConditionalAccess { UnwrapsNullableValue: true }
				&& MutatesReceiver(parts, i + 1);
			if (unwrapsMutatedReceiver || (nextPart is not ConditionalAccess && NeedsValueTypeCapture(part)))
			{
				AddPatternMatchingExpression("{}");
				copyBackStatements.Add(BuildAssignmentStatement(copyBackTarget, part, accessAccumulator));
				skipNextConditionalAccess = unwrapsMutatedReceiver;
			}
		}

		return new Setter(
			patternMatchingExpressions.ToArray(),
			AssignmentStatement: BuildAssignmentStatement(accessAccumulator, assignmentPart, assignedValueExpression),
			CopyBackStatements: copyBackStatements.AsEnumerable().Reverse().ToArray());

		// Whether the value produced by this part is an rvalue that has to be captured into a local
		// before a member of it can be assigned. Fields and array elements are variables (lvalues),
		// so they can be assigned through directly; properties and indexers return a copy.
		static bool NeedsValueTypeCapture(IPathPart part) => part switch
		{
			MemberAccess { IsValueType: true, Kind: not AccessorKind.Field } => true,
			IndexAccess { IsValueType: true, IsArrayElement: false } => true,
			_ => false,
		};

		// Crossing into a reference updates that object, not the struct that contains the reference.
		static bool MutatesReceiver(IReadOnlyList<IPathPart> parts, int start)
		{
			for (int i = start; i < parts.Count - 1; i++)
			{
				var part = parts[i] is ConditionalAccess access ? access.Part : parts[i];
				if (part is not (MemberAccess { IsValueType: true } or IndexAccess { IsValueType: true }))
					return false;
			}

			return true;
		}
	}

	public static string BuildAssignmentStatement(string accessAccumulator, IPathPart? lastPart, string assignedValueExpression = "value") =>
		lastPart switch
		{
			MemberAccess { Kind: AccessorKind.Field, IsSetterAccessible: false } memberAccess => $"{CreateUnsafeFieldAccessorMethodName(memberAccess.MemberName)}({accessAccumulator}) = {assignedValueExpression};",
			MemberAccess { Kind: AccessorKind.Property, IsSetterAccessible: false } memberAccess => $"{CreateUnsafePropertyAccessorSetMethodName(memberAccess.MemberName)}({accessAccumulator}, {assignedValueExpression});",
			MemberAccess memberAccess => $"{accessAccumulator}.{memberAccess.MemberName} = {assignedValueExpression};",
			IndexAccess indexAccess => $"{AccessExpressionBuilder.ExtendExpression(accessAccumulator, indexAccess)} = {assignedValueExpression};",
			_ => $"{accessAccumulator} = {assignedValueExpression};",
		};
}
