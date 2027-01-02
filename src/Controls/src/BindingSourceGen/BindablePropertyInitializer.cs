using System;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace Microsoft.Maui.Controls.BindingSourceGen;

static class BindablePropertyInitializer
{
	/// <summary>
	/// Returns the <c>BindableProperty.Create*(…)</c> or <c>BindableProperty&lt;T&gt;.Create*(…)</c> call that initializes a
	/// field of this compilation, also through <c>XPropertyKey.BindableProperty</c>.
	/// </summary>
	public static IInvocationOperation? GetCreateCall(IFieldSymbol field, Compilation compilation, CancellationToken t, int depth = 0)
	{
		// Compilation references can expose syntax that belongs to a different project.
		if (depth > 1 || field.DeclaringSyntaxReferences.Length != 1
			|| field.DeclaringSyntaxReferences[0].GetSyntax(t) is not VariableDeclaratorSyntax { Initializer.Value: { } initializer }
			|| !compilation.ContainsSyntaxTree(initializer.SyntaxTree))
			return null;

		var operation = compilation.GetSemanticModel(initializer.SyntaxTree).GetOperation(initializer, t);
		while (operation is IConversionOperation conversion)
			operation = conversion.Operand;

		return operation switch
		{
			IPropertyReferenceOperation { Property.Name: "BindableProperty", Instance: IFieldReferenceOperation keyField }
				when keyField.Field.Type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat) == "global::Microsoft.Maui.Controls.BindablePropertyKey"
				=> GetCreateCall(keyField.Field, compilation, t, depth + 1),
			IInvocationOperation invocation
				when invocation.TargetMethod.Name.StartsWith("Create", StringComparison.Ordinal)
					&& invocation.TargetMethod.ContainingType.OriginalDefinition.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)
						is "global::Microsoft.Maui.Controls.BindableProperty" or "global::Microsoft.Maui.Controls.BindableProperty<T>"
				=> invocation,
			_ => null,
		};
	}
}
