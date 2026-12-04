using Microsoft.CodeAnalysis;

namespace Microsoft.Maui.Controls.BindingSourceGen;

/// <summary>Classifies task and stream types after a compiled binding explicitly opts into asynchronous evaluation.</summary>
public static class AsyncBindingType
{
	/// <summary>Returns the supported async leaf kind and its value type, without unwrapping intermediate path segments.</summary>
	public static (string? Kind, ITypeSymbol? ResultType) Get(ITypeSymbol? type)
	{
		if (type is not INamedTypeSymbol leaf)
			return (null, null);

		for (var current = leaf; current is not null; current = current.BaseType)
		{
			if (current.TypeArguments.Length != 1)
				continue;
			var kind = (current.MetadataName, current.ContainingNamespace.ToDisplayString()) switch
			{
				("Task`1", "System.Threading.Tasks") => "Task",
				("ValueTask`1", "System.Threading.Tasks") => "ValueTask",
				("IObservable`1", "System") => "Observable",
				_ => null,
			};
			if (kind is not null)
				return (kind, current.TypeArguments[0]);
		}

		ITypeSymbol? resultType = null;
		foreach (var implemented in leaf.AllInterfaces)
		{
			if (implemented.MetadataName != "IObservable`1" || implemented.ContainingNamespace.ToDisplayString() != "System")
				continue;
			if (resultType is not null && !SymbolEqualityComparer.Default.Equals(resultType, implemented.TypeArguments[0]))
				return (null, null);
			resultType = implemented.TypeArguments[0];
		}
		return (resultType is null ? null : "Observable", resultType);
	}
}
