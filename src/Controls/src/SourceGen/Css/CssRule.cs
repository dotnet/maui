using System.Collections.Generic;

namespace Microsoft.Maui.Controls.SourceGen.Css;

/// <summary>
/// A CSS rule as the runtime stylesheet parser reads it: the selector text before the opening brace and the declarations it keeps.
/// </summary>
sealed record CssRule(string Selector, IReadOnlyList<KeyValuePair<string, string>> Declarations)
{
	/// <summary>The condition of the enclosing <c>@media</c> rule (enhanced CSS only).</summary>
	public string? Media { get; init; }
}

enum CssDiagnosticKind
{
	/// <summary>The runtime parser rejects the stylesheet, so it can't be compiled.</summary>
	FailsAtRuntime,

	/// <summary>The runtime parser silently drops part of the stylesheet.</summary>
	Ignored,
}

sealed record CssDiagnostic(CssDiagnosticKind Kind, string Message, int Line, int Column);

/// <summary>
/// The rules of a stylesheet, or <see langword="null"/> rules when it can't be compiled and must be parsed at runtime.
/// A declaration block requires CSS support even if the parser discards it.
/// </summary>
sealed record CssParseResult(IReadOnlyList<CssRule>? Rules, IReadOnlyList<CssDiagnostic> Diagnostics, bool RequiresCssEnabled);

/// <summary>A stylesheet read with the enhanced CSS grammar (<c>MauiEnhancedCssEnabled</c>), which always loads.</summary>
sealed record CssEnhancedParseResult(Microsoft.Maui.Controls.StyleSheets.CssParsedSheet Sheet, IReadOnlyList<CssDiagnostic> Diagnostics);

static class CssDiagnostics
{
	public static Microsoft.CodeAnalysis.DiagnosticDescriptor GetDescriptor(CssDiagnosticKind kind)
		=> kind == CssDiagnosticKind.FailsAtRuntime ? Descriptors.CssFailsAtRuntime : Descriptors.CssIgnored;
}
