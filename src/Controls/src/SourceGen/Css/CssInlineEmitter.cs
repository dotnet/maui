using System.Collections.Generic;

namespace Microsoft.Maui.Controls.SourceGen.Css;

/// <summary>
/// Emits a single C# expression that creates a compiled StyleSheet from pre-parsed rules.
/// Used for inline CSS in XAML (as opposed to .css file factories which are classes).
/// </summary>
static class CssInlineEmitter
{
	/// <summary>
	/// Emits a C# expression that calls StyleSheet.CreateCompiled() with pre-parsed rules and @media groups.
	/// var() references are kept verbatim and resolved at runtime.
	/// </summary>
	public static string EmitInline(IReadOnlyList<CssRule> rules, IReadOnlyList<CssMediaGroup>? mediaGroups = null)
		=> CssCodeGenerator.EmitCreateCompiled(rules, mediaGroups, "");
}
