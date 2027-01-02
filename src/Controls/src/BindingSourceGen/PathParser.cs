using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace Microsoft.Maui.Controls.BindingSourceGen;

internal class PathParser
{
	private readonly GeneratorSyntaxContext _context;
	private readonly bool _enabledNullable;

	internal PathParser(GeneratorSyntaxContext context, bool enabledNullable)
	{
		_context = context;
		_enabledNullable = enabledNullable;
	}

	internal Result<List<IPathPart>> ParsePath(CSharpSyntaxNode? expressionSyntax)
	{
		return expressionSyntax switch
		{
			IdentifierNameSyntax _ => Result<List<IPathPart>>.Success(new List<IPathPart>()),
			MemberAccessExpressionSyntax memberAccess => HandleMemberAccessExpression(memberAccess),
			ElementAccessExpressionSyntax elementAccess => HandleElementAccessExpression(elementAccess),
			ElementBindingExpressionSyntax elementBinding => HandleElementBindingExpression(elementBinding),
			ConditionalAccessExpressionSyntax conditionalAccess => HandleConditionalAccessExpression(conditionalAccess),
			MemberBindingExpressionSyntax memberBinding => HandleMemberBindingExpression(memberBinding),
			ParenthesizedExpressionSyntax parenthesized => ParsePath(parenthesized.Expression),
			BinaryExpressionSyntax asExpression when asExpression.Kind() == SyntaxKind.AsExpression => HandleBinaryExpression(asExpression),
			CastExpressionSyntax castExpression => HandleCastExpression(castExpression),
			_ => HandleDefaultCase(),
		};
	}

	private Result<List<IPathPart>> HandleMemberAccessExpression(MemberAccessExpressionSyntax memberAccess)
	{
		var result = ParsePath(memberAccess.Expression);
		if (result.HasDiagnostics)
		{
			return result;
		}

		var member = memberAccess.Name.Identifier.Text;
		var typeInfo = _context.SemanticModel.GetTypeInfo(memberAccess).Type;
		var symbol = _context.SemanticModel.GetSymbolInfo(memberAccess).Symbol;

		// Handle known special cases when symbol or type are not resolved at compile time
		if (symbol == null || typeInfo == null)
		{
			// Try to infer from known patterns (e.g., RelayCommand properties)
			var expressionType = _context.SemanticModel.GetTypeInfo(memberAccess.Expression).Type;
			if (expressionType != null && TryHandleSpecialCases(member, expressionType, out var specialCasePart) && specialCasePart != null)
			{
				result.Value.Add(specialCasePart);
				return Result<List<IPathPart>>.Success(result.Value);
			}

			return Result<List<IPathPart>>.Failure(DiagnosticsFactory.UnableToResolvePath(memberAccess.GetLocation()));
		}

		result.Value.Add(CreateMemberAccess(member, typeInfo, symbol));
		return Result<List<IPathPart>>.Success(result.Value);
	}

	private MemberAccess CreateMemberAccess(string name, ITypeSymbol type, ISymbol symbol) =>
		new(
			MemberName: name,
			IsValueType: !type.IsReferenceType,
			ContainingType: symbol.ContainingType.CreateTypeDescription(_enabledNullable),
			MemberType: type.CreateTypeDescription(_enabledNullable),
			Kind: symbol.ToAccessorKind(),
			IsGetterAccessible: symbol.IsGetterAccessible(),
			IsSetterAccessible: symbol.IsSetterAccessible());

	private bool TryHandleSpecialCases(string memberName, ITypeSymbol expressionType, out IPathPart? pathPart)
	{
		pathPart = null;

		// Check for RelayCommand-generated properties
		if (expressionType.TryGetRelayCommandPropertyType(memberName, _context.SemanticModel.Compilation, out var commandType)
			&& commandType != null)
		{
			var memberType = commandType.CreateTypeDescription(_enabledNullable);
			var containingType = expressionType.CreateTypeDescription(_enabledNullable);

			pathPart = new MemberAccess(
				MemberName: memberName,
				IsValueType: !commandType.IsReferenceType,
				ContainingType: containingType,
				MemberType: memberType,
				Kind: AccessorKind.Property,
				IsGetterAccessible: true, // Assume generated property is accessible
				IsSetterAccessible: false);  // Commands are typically read-only

			return true;
		}

		// Check for ObservableProperty-generated properties
		if (expressionType.TryGetObservablePropertyType(memberName, _context.SemanticModel.Compilation, out var propertyType)
			&& propertyType != null)
		{
			var memberType = propertyType.CreateTypeDescription(_enabledNullable);
			var containingType = expressionType.CreateTypeDescription(_enabledNullable);

			pathPart = new MemberAccess(
				MemberName: memberName,
				IsValueType: !propertyType.IsReferenceType,
				ContainingType: containingType,
				MemberType: memberType,
				Kind: AccessorKind.Property,
				IsGetterAccessible: true, // Assume generated property is accessible
				IsSetterAccessible: true); // ObservableProperty properties have setters

			return true;
		}

		return false;
	}

	private Result<List<IPathPart>> HandleElementAccessExpression(ElementAccessExpressionSyntax elementAccess)
	{
		var result = ParsePath(elementAccess.Expression);
		if (result.HasDiagnostics)
		{
			return result;
		}

		var elementAccessSymbol = _context.SemanticModel.GetSymbolInfo(elementAccess).Symbol;
		var elementType = _context.SemanticModel.GetTypeInfo(elementAccess).Type;
		var receiverType = _context.SemanticModel.GetTypeInfo(elementAccess.Expression).Type;

		var elementAccessResult = CreateIndexAccess(elementAccessSymbol, elementType, receiverType, elementAccess.ArgumentList.Arguments, elementAccess.GetLocation());
		if (elementAccessResult.HasDiagnostics)
		{
			return elementAccessResult;
		}
		result.Value.AddRange(elementAccessResult.Value);

		return Result<List<IPathPart>>.Success(result.Value);
	}

	private Result<List<IPathPart>> HandleConditionalAccessExpression(ConditionalAccessExpressionSyntax conditionalAccess)
	{
		var expressionResult = ParsePath(conditionalAccess.Expression);
		if (expressionResult.HasDiagnostics)
		{
			return expressionResult;
		}

		var whenNotNullResult = ParsePath(conditionalAccess.WhenNotNull);
		if (whenNotNullResult.HasDiagnostics)
		{
			return whenNotNullResult;
		}

		if (expressionResult.Value.Count > 0 && expressionResult.Value[expressionResult.Value.Count - 1] is not Cast
			&& whenNotNullResult.Value.Count > 0
			&& whenNotNullResult.Value[0] is ConditionalAccess access
			&& _context.SemanticModel.GetTypeInfo(conditionalAccess.Expression).Type is INamedTypeSymbol
				{ OriginalDefinition.SpecialType: SpecialType.System_Nullable_T })
		{
			whenNotNullResult.Value[0] = access with { UnwrapsNullableValue = true };
		}

		expressionResult.Value.AddRange(whenNotNullResult.Value);

		return Result<List<IPathPart>>.Success(expressionResult.Value);
	}

	private Result<List<IPathPart>> HandleMemberBindingExpression(MemberBindingExpressionSyntax memberBinding)
	{
		var member = memberBinding.Name.Identifier.Text;
		var typeInfo = _context.SemanticModel.GetTypeInfo(memberBinding).Type;
		var symbol = _context.SemanticModel.GetSymbolInfo(memberBinding).Symbol;
		var part = typeInfo is not null && symbol?.IsGetterAccessible() == true
			? CreateMemberAccess(member, typeInfo, symbol)
			: new MemberAccess(member, IsValueType: typeInfo?.IsReferenceType != true);

		return Result<List<IPathPart>>.Success(new List<IPathPart>([new ConditionalAccess(part)]));
	}

	private Result<List<IPathPart>> HandleElementBindingExpression(ElementBindingExpressionSyntax elementBinding)
	{
		var elementAccessSymbol = _context.SemanticModel.GetSymbolInfo(elementBinding).Symbol;
		var elementType = _context.SemanticModel.GetTypeInfo(elementBinding).Type;
		var receiverType = elementBinding.Parent is ConditionalAccessExpressionSyntax conditionalAccess
			? _context.SemanticModel.GetTypeInfo(conditionalAccess.Expression).Type
			: null;

		var elementAccessResult = CreateIndexAccess(elementAccessSymbol, elementType, receiverType, elementBinding.ArgumentList.Arguments, elementBinding.GetLocation());
		if (elementAccessResult.HasDiagnostics)
		{
			return elementAccessResult;
		}

		elementAccessResult.Value[0] = new ConditionalAccess(elementAccessResult.Value[0]);

		return Result<List<IPathPart>>.Success(elementAccessResult.Value);
	}

	private Result<List<IPathPart>> HandleBinaryExpression(BinaryExpressionSyntax asExpression)
	{
		var leftResult = ParsePath(asExpression.Left);
		if (leftResult.HasDiagnostics)
		{
			return leftResult;
		}

		var castTo = asExpression.Right;
		var typeInfo = _context.SemanticModel.GetTypeInfo(castTo).Type;
		if (typeInfo == null)
		{
			return Result<List<IPathPart>>.Failure(DiagnosticsFactory.UnableToResolvePath(castTo.GetLocation()));
		}
		;

		leftResult.Value.Add(new Cast(typeInfo.CreateTypeDescription(_enabledNullable)));

		return Result<List<IPathPart>>.Success(leftResult.Value);
	}

	private Result<List<IPathPart>> HandleCastExpression(CastExpressionSyntax castExpression)
	{
		var result = ParsePath(castExpression.Expression);
		if (result.HasDiagnostics)
		{
			return result;
		}

		var typeInfo = _context.SemanticModel.GetTypeInfo(castExpression.Type).Type;
		if (typeInfo == null)
		{
			return Result<List<IPathPart>>.Failure(DiagnosticsFactory.UnableToResolvePath(castExpression.GetLocation()));
		}
		;

		result.Value.Add(new Cast(typeInfo.CreateTypeDescription(_enabledNullable)));

		return Result<List<IPathPart>>.Success(result.Value);
	}

	private Result<List<IPathPart>> HandleDefaultCase()
	{
		return Result<List<IPathPart>>.Failure(DiagnosticsFactory.UnableToResolvePath(_context.Node.GetLocation()));
	}

	private Result<List<IPathPart>> CreateIndexAccess(
		ISymbol? elementAccessSymbol,
		ITypeSymbol? typeSymbol,
		ITypeSymbol? receiverType,
		SeparatedSyntaxList<ArgumentSyntax> argumentList,
		Location location)
	{
		if (argumentList.Count != 1)
		{
			return Result<List<IPathPart>>.Failure(DiagnosticsFactory.UnableToResolvePath(location));
		}

		var indexExpression = argumentList[0].Expression;
		object? indexValue = _context.SemanticModel.GetConstantValue(indexExpression).Value;
		if (indexValue is null)
		{
			return Result<List<IPathPart>>.Failure(DiagnosticsFactory.UnableToResolvePath(indexExpression.GetLocation()));
		}

		var enumType = elementAccessSymbol is IPropertySymbol { Parameters.Length: 1 } property
			&& property.Parameters[0].Type.TypeKind == TypeKind.Enum
			? property.Parameters[0].Type
			: _context.SemanticModel.GetTypeInfo(indexExpression).Type;
		if (enumType?.TypeKind == TypeKind.Enum)
		{
			var compilation = _context.SemanticModel.Compilation;
			var literal = SymbolDisplay.FormatPrimitive(indexValue, quoteStrings: false, useHexadecimalNumbers: false);
			var enumExpression = compilation.IsSymbolAccessibleWithin(enumType, compilation.Assembly)
				&& !IsWithinFileLocalType(enumType)
				? $"({enumType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)})({literal})"
				: null;
			string? notificationName = null;
			if (enumExpression is null)
			{
				var enumMember = _context.SemanticModel.GetSymbolInfo(indexExpression).Symbol as IFieldSymbol;
				if (enumMember is not { HasConstantValue: true } ||
					!SymbolEqualityComparer.Default.Equals(enumMember.ContainingType, enumType))
				{
					var argument = _context.SemanticModel.GetOperation(argumentList[0]) as IArgumentOperation;
					var convertedConstant = argument?.Value.ConstantValue ?? default;
					var enumConstant = convertedConstant.HasValue ? convertedConstant.Value : indexValue;
					enumMember = enumType.GetMembers().OfType<IFieldSymbol>()
						.FirstOrDefault(field => field.HasConstantValue && Equals(field.ConstantValue, enumConstant));
				}
				notificationName = enumMember?.Name;
			}

			indexValue = new EnumIndex(enumExpression, indexValue) { NotificationName = notificationName };
		}

		var name = elementAccessSymbol.GetIndexerName();
		var isReferenceType = typeSymbol?.IsReferenceType ?? false;
		var isArrayElement = receiverType is IArrayTypeSymbol;
		IPathPart part = new IndexAccess(name, indexValue, !isReferenceType, IsArrayElement: isArrayElement);

		return Result<List<IPathPart>>.Success(new List<IPathPart>([part]));

		static bool IsWithinFileLocalType(ITypeSymbol type)
		{
			for (var current = type as INamedTypeSymbol; current is not null; current = current.ContainingType)
			{
				if (current.IsFileLocal || current.TypeArguments.Any(IsWithinFileLocalType))
					return true;
			}

			return false;
		}
	}
}
