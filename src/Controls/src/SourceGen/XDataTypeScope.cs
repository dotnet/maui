using Microsoft.CodeAnalysis;
using Microsoft.Maui.Controls.Xaml;

namespace Microsoft.Maui.Controls.SourceGen;

enum XDataTypeScopeKind
{
	None,
	Resolved,
	ExplicitNull,
	Unresolved,
}

enum XDataTypeResolutionError
{
	None,
	Parse,
	TypeResolution,
	TypeExtension,
	Unsupported,
}

record struct XDataTypeScope(
	XDataTypeScopeKind Kind,
	ITypeSymbol? Type,
	ElementNode? Declaration,
	INode? DeclarationValue,
	string? TypeName,
	XDataTypeResolutionError Error,
	bool CrossedTemplateBoundary,
	bool IsInferred = false);
