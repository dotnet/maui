using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Microsoft.Maui.Controls.SourceGen.Css;

/// <summary>
/// Generates the C# that rebuilds a stylesheet from rules pre-parsed by <see cref="CssParser"/>.
/// </summary>
static class CssCodeGenerator
{
	const string StyleSheetsNamespace = "Microsoft.Maui.Controls.StyleSheets.";
	const string StyleSheetExpression = "global::" + StyleSheetsNamespace + "StyleSheet";

	/// <summary>Whether the referenced Controls.Core can create a stylesheet from compiled rules.</summary>
	internal static bool CanEmitCompiledCss(Compilation compilation)
	{
		var sheet = compilation.GetTypeByMetadataName(StyleSheetsNamespace + "StyleSheet");
		var rule = compilation.GetTypeByMetadataName(StyleSheetsNamespace + "CompiledCssRule");
		if (sheet == null || rule?.DeclaredAccessibility != Accessibility.Public)
			return false;

		return sheet.GetMembers("CreateCompiled").OfType<IMethodSymbol>().Any(m => m.IsStatic
			&& m.DeclaredAccessibility == Accessibility.Public && m.Parameters.Length == 1
			&& SymbolEqualityComparer.Default.Equals(m.ReturnType, sheet)
			&& IsArrayOf(m.Parameters[0].Type, rule));
	}

	/// <summary>Whether compiled rules of CSS resources can be registered from a module initializer.</summary>
	internal static bool CanRegisterCompiledCss(Compilation compilation, bool enhanced = false)
	{
		if (!CanEmitCompiledCss(compilation) || compilation is not CSharpCompilation { LanguageVersion: >= LanguageVersion.CSharp9 }
			|| compilation.GetTypeByMetadataName("System.Runtime.CompilerServices.ModuleInitializerAttribute") is not { } attribute
			|| !compilation.IsSymbolAccessibleWithin(attribute, compilation.Assembly))
			return false;

		var sheet = compilation.GetTypeByMetadataName(StyleSheetsNamespace + "StyleSheet")!;
		var rule = compilation.GetTypeByMetadataName(StyleSheetsNamespace + "CompiledCssRule")!;
		var func = compilation.GetTypeByMetadataName("System.Func`1");
		var assembly = compilation.GetTypeByMetadataName("System.Reflection.Assembly");
		var method = enhanced ? "RegisterCompiledEnhancedCss" : "RegisterCompiled";
		return HasGuard(sheet, "IsCompiledCssEnabled") && (!enhanced || HasGuard(sheet, "IsCompiledEnhancedCssEnabled"))
			&& sheet.GetMembers(method).OfType<IMethodSymbol>().Any(m => m.IsStatic
			&& m.DeclaredAccessibility == Accessibility.Public && m.Parameters.Length == (enhanced ? 4 : 3) && m.ReturnsVoid
			&& SymbolEqualityComparer.Default.Equals(m.Parameters[0].Type, assembly)
			&& m.Parameters[1].Type.SpecialType == SpecialType.System_String
			&& m.Parameters[2].Type is INamedTypeSymbol { Arity: 1 } factory
			&& SymbolEqualityComparer.Default.Equals(factory.OriginalDefinition, func)
			&& IsArrayOf(factory.TypeArguments[0], rule)
			&& (!enhanced || m.Parameters[3].Type is IArrayTypeSymbol { ElementType.SpecialType: SpecialType.System_String }));
	}

	static bool HasGuard(INamedTypeSymbol sheet, string name) => sheet.GetMembers(name).OfType<IPropertySymbol>().Any(p => p.IsStatic
		&& p.GetMethod?.DeclaredAccessibility == Accessibility.Public && p.Type.SpecialType == SpecialType.System_Boolean);

	internal static bool CanGuardCompiledCss(Compilation compilation)
		=> compilation.GetTypeByMetadataName(StyleSheetsNamespace + "StyleSheet") is { } sheet
			&& HasGuard(sheet, "IsCompiledCssEnabled");

	internal static bool CanGuardCompiledEnhancedCss(Compilation compilation)
		=> compilation.GetTypeByMetadataName(StyleSheetsNamespace + "StyleSheet") is { } sheet
			&& HasGuard(sheet, "IsCompiledCssEnabled") && HasGuard(sheet, "IsCompiledEnhancedCssEnabled");

	/// <summary>Whether the referenced Controls.Core can create a stylesheet from rules compiled with the enhanced CSS grammar.</summary>
	internal static bool CanEmitCompiledEnhancedCss(Compilation compilation)
	{
		var sheet = compilation.GetTypeByMetadataName(StyleSheetsNamespace + "StyleSheet");
		var rule = compilation.GetTypeByMetadataName(StyleSheetsNamespace + "CompiledCssRule");
		if (sheet == null || rule?.DeclaredAccessibility != Accessibility.Public)
			return false;

		return rule.InstanceConstructors.Any(c => c.DeclaredAccessibility == Accessibility.Public && c.Parameters.Length == 3
				&& c.Parameters[2].Type.SpecialType == SpecialType.System_String)
			&& sheet.GetMembers("CreateCompiledEnhancedCss").OfType<IMethodSymbol>().Any(m => m.IsStatic
				&& m.DeclaredAccessibility == Accessibility.Public && m.Parameters.Length == 2
				&& IsArrayOf(m.Parameters[0].Type, rule) && m.Parameters[1].Type.SpecialType == SpecialType.System_String);
	}

	static bool IsArrayOf(ITypeSymbol type, ITypeSymbol elementType)
		=> type is IArrayTypeSymbol array && SymbolEqualityComparer.Default.Equals(array.ElementType, elementType);

	/// <summary>
	/// Generates a class that registers the rules of a CSS resource, so that <c>StyleSheet.FromResource</c>
	/// builds the stylesheet without reading and parsing the embedded resource.
	/// </summary>
	public static string Generate(IReadOnlyList<CssRule> rules, string targetPath)
	{
		var resourcePath = targetPath.Replace('\\', '/');
		var className = MakeSafeClassName(resourcePath);

		var sb = new StringBuilder();
		sb.AppendLine(GeneratorHelpers.AutoGeneratedHeaderText);
		sb.AppendLine("#nullable enable");
		sb.AppendLine();
		sb.AppendLine("namespace Microsoft.Maui.Controls.StyleSheets");
		sb.AppendLine("{");
		sb.AppendLine("    [global::System.ComponentModel.EditorBrowsable(global::System.ComponentModel.EditorBrowsableState.Never)]");
		sb.AppendLine($"    internal static class {className}");
		sb.AppendLine("    {");
		EmitRegistrationGuard(sb);
		sb.AppendLine($"                global::Microsoft.Maui.Controls.StyleSheets.StyleSheet.RegisterCompiled(typeof({className}).Assembly, {Literal(resourcePath)}, GetRules);");
		sb.AppendLine("        }");
		sb.AppendLine();
		sb.AppendLine("        internal static global::Microsoft.Maui.Controls.StyleSheets.CompiledCssRule[] GetRules()");
		sb.Append("            => ");
		EmitRuleArray(sb, rules, "            ");
		sb.AppendLine(";");
		sb.AppendLine("    }");
		sb.AppendLine("}");
		return sb.ToString();
	}

	/// <summary>
	/// Generates a class that registers the rules and imports of a CSS resource read with the enhanced CSS grammar
	/// (<c>MauiEnhancedCssEnabled</c>). They are only used when the app runs with enhanced CSS.
	/// </summary>
	public static string GenerateEnhanced(Microsoft.Maui.Controls.StyleSheets.CssParsedSheet sheet, string targetPath)
	{
		var resourcePath = targetPath.Replace('\\', '/');
		var className = MakeSafeClassName(resourcePath);

		var sb = new StringBuilder();
		sb.AppendLine(GeneratorHelpers.AutoGeneratedHeaderText);
		sb.AppendLine("#nullable enable");
		sb.AppendLine();
		sb.AppendLine("namespace Microsoft.Maui.Controls.StyleSheets");
		sb.AppendLine("{");
		sb.AppendLine("    [global::System.ComponentModel.EditorBrowsable(global::System.ComponentModel.EditorBrowsableState.Never)]");
		sb.AppendLine($"    internal static class {className}");
		sb.AppendLine("    {");
		EmitRegistrationGuard(sb, enhanced: true);
		sb.Append($"                global::Microsoft.Maui.Controls.StyleSheets.StyleSheet.RegisterCompiledEnhancedCss(typeof({className}).Assembly, {Literal(resourcePath)}, GetRules, ");
		if (sheet.Imports.Count == 0)
			sb.Append("global::System.Array.Empty<string>()");
		else
			sb.Append("new string[] { ").Append(string.Join(", ", sheet.Imports.Select(Literal))).Append(" }");
		sb.AppendLine(");");
		sb.AppendLine("        }");
		sb.AppendLine();
		sb.AppendLine("        internal static global::Microsoft.Maui.Controls.StyleSheets.CompiledCssRule[] GetRules()");
		sb.Append("            => ");
		EmitRuleArray(sb, ToRules(sheet), "            ");
		sb.AppendLine(";");
		sb.AppendLine("    }");
		sb.AppendLine("}");
		return sb.ToString();
	}

	static void EmitRegistrationGuard(StringBuilder sb, bool enhanced = false)
	{
		sb.AppendLine("        [global::System.Runtime.CompilerServices.ModuleInitializer]");
		sb.AppendLine("        internal static void Register()");
		sb.AppendLine("        {");
		sb.Append("            if (").Append(CssGuard(enhanced));
		sb.AppendLine(")");
	}

	static string CssGuard(bool enhanced) => enhanced
		? StyleSheetExpression + ".IsCompiledCssEnabled && " + StyleSheetExpression + ".IsCompiledEnhancedCssEnabled"
		: StyleSheetExpression + ".IsCompiledCssEnabled";

	/// <summary>Emits a guarded expression that constructs enhanced rules only when enabled at runtime.</summary>
	internal static string EmitCreateCompiledEnhanced(Microsoft.Maui.Controls.StyleSheets.CssParsedSheet sheet, string css)
	{
		var text = Literal(css);
		var sb = new StringBuilder("(").Append(CssGuard(enhanced: true)).Append(" ? ")
			.Append(StyleSheetExpression).Append(".CreateCompiledEnhancedCss(");
		EmitRuleArray(sb, ToRules(sheet), "");
		sb.Append(", ").Append(text).Append(") : ").Append(StyleSheetExpression).Append(".FromString(").Append(text).Append("))");
		return sb.ToString();
	}

	static List<CssRule> ToRules(Microsoft.Maui.Controls.StyleSheets.CssParsedSheet sheet)
		=> sheet.Rules.Select(r => new CssRule(r.Selector, r.Declarations) { Media = r.Media }).ToList();

	/// <summary>Emits a legacy inline stylesheet expression, guarded if parsing reached a declaration block.</summary>
	internal static string EmitCreateCompiled(IReadOnlyList<CssRule> rules, bool requiresCssEnabled)
	{
		var sb = new StringBuilder();
		if (requiresCssEnabled)
			sb.Append('(').Append(CssGuard(enhanced: false)).Append(" ? ");

		sb.Append(StyleSheetExpression).Append(".CreateCompiled(");
		EmitRuleArray(sb, rules, "");
		sb.Append(')');

		if (requiresCssEnabled)
			sb.Append(" : throw new global::System.NotSupportedException(")
				.Append(Literal("CSS stylesheets are disabled because no MauiCss items were found in the project. " +
					"To enable CSS support, add <MauiCssEnabled>true</MauiCssEnabled> to your project file, " +
					"or add CSS files as MauiCss build items.")).Append("))");

		return sb.ToString();
	}

	static void EmitRuleArray(StringBuilder sb, IReadOnlyList<CssRule> rules, string indent)
	{
		if (rules.Count == 0)
		{
			sb.Append("global::System.Array.Empty<global::Microsoft.Maui.Controls.StyleSheets.CompiledCssRule>()");
			return;
		}

		sb.AppendLine("new global::Microsoft.Maui.Controls.StyleSheets.CompiledCssRule[]");
		sb.AppendLine($"{indent}{{");
		for (int i = 0; i < rules.Count; i++)
		{
			var rule = rules[i];
			sb.Append($"{indent}    new global::Microsoft.Maui.Controls.StyleSheets.CompiledCssRule({Literal(rule.Selector)}, ");
			var media = rule.Media == null ? "" : $", {Literal(rule.Media)}";
			if (rule.Declarations.Count == 0)
				sb.Append("global::System.Array.Empty<global::System.Collections.Generic.KeyValuePair<string, string>>()");
			else
			{
				sb.AppendLine("new global::System.Collections.Generic.KeyValuePair<string, string>[]");
				sb.AppendLine($"{indent}    {{");
				foreach (var declaration in rule.Declarations)
					sb.AppendLine($"{indent}        new global::System.Collections.Generic.KeyValuePair<string, string>({Literal(declaration.Key)}, {Literal(declaration.Value)}),");
				sb.Append($"{indent}    }}");
			}
			sb.Append(media);
			sb.AppendLine("),");
		}
		sb.Append($"{indent}}}");
	}

	internal static string MakeSafeClassName(string path)
	{
		// Use the full path (not just the file name) plus a stable hash, so that e.g. Views/app.css and
		// Styles/app.css don't produce the same class name.
		var sb = new StringBuilder("__CompiledCss_");
		var withoutExtension = path.EndsWith(".css", StringComparison.OrdinalIgnoreCase)
			? path.Substring(0, path.Length - 4)
			: path;
		foreach (var c in withoutExtension)
			sb.Append(char.IsLetterOrDigit(c) && c < 128 ? c : '_');

		// FNV-1a: stable across runs and platforms, unlike string.GetHashCode()
		uint hash = 2166136261;
		foreach (var c in path)
		{
			hash ^= c;
			hash *= 16777619;
		}
		sb.Append('_').Append(hash.ToString("x8", System.Globalization.CultureInfo.InvariantCulture));
		return sb.ToString();
	}

	internal static string Literal(string value) => SymbolDisplay.FormatLiteral(value, quote: true);
}
