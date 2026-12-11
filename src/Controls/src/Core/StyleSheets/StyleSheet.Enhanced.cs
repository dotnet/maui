#nullable enable
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Reflection;
using Microsoft.Extensions.Logging;
using Microsoft.Maui.Controls.Xaml;

namespace Microsoft.Maui.Controls.StyleSheets
{
	public sealed partial class StyleSheet
	{
		/// <summary>The rules of this stylesheet, in source order, when it was loaded with enhanced CSS (<c>MauiEnhancedCssEnabled</c>).</summary>
		internal CssRules? Rules { get; private set; }

		void SetEnhancedRules(CssRules rules) => Rules = rules;

		/// <summary>
		/// Registers the pre-parsed rules of a CSS resource, read with the enhanced CSS grammar. Used by source-generated code; not intended to be called directly.
		/// </summary>
		/// <param name="key">The resource key, formatted as <c>"{AssemblyName}|{resourcePath}"</c>.</param>
		/// <param name="rules">Returns the style rules of the resource, in source order.</param>
		/// <param name="imports">The <c>@import</c> urls of the resource, in source order.</param>
		[EditorBrowsable(EditorBrowsableState.Never)]
		public static void RegisterCompiledEnhancedCss(string key, Func<CompiledCssRule[]> rules, string[] imports)
		{
			if (key == null)
				throw new ArgumentNullException(nameof(key));
			s_compiledRules[key] = new CompiledSheet(rules ?? throw new ArgumentNullException(nameof(rules)), imports ?? Array.Empty<string>(), Enhanced: true);
		}

		/// <summary>
		/// Creates a <see cref="StyleSheet"/> from rules pre-parsed with the enhanced CSS grammar. Used by source-generated code; not intended to be called directly.
		/// </summary>
		/// <param name="rules">The style rules, in source order.</param>
		/// <param name="css">The CSS text, parsed instead of <paramref name="rules"/> when enhanced CSS is disabled.</param>
		[EditorBrowsable(EditorBrowsableState.Never)]
		public static StyleSheet CreateCompiledEnhancedCss(CompiledCssRule[] rules, string css)
		{
			if (rules == null)
				throw new ArgumentNullException(nameof(rules));
			if (!(RuntimeFeature.IsCssEnabled && RuntimeFeature.IsEnhancedCssEnabled))
				return FromString(css);
			var sheet = new StyleSheet();
			sheet.SetEnhancedRules(FromCompiledRules(rules));
			return sheet;
		}

		static CssRules FromCompiledRules(CompiledCssRule[] rules, List<CssRule>? imported = null)
		{
			var builder = new CssRules.Builder(imported);
			foreach (var rule in rules)
				builder.Add(rule.Selector, rule.Declarations, rule.Media);
			return builder.Build();
		}

		static CssRules FromText(string css, Func<string, CssRules?>? resolveImport)
		{
			var parsed = CssSheetParser.Parse(css);
			foreach (var issue in parsed.Issues)
				MauiLogger<StyleSheet>.Log(LogLevel.Debug, $"CSS: {issue.Message}");

			var builder = new CssRules.Builder(ResolveImports(parsed.Imports, resolveImport));
			foreach (var rule in parsed.Rules)
				builder.Add(rule.Selector, rule.Declarations, rule.Media);
			return builder.Build();
		}

		static List<CssRule>? ResolveImports(IList<string> imports, Func<string, CssRules?>? resolveImport)
		{
			if (imports.Count == 0)
				return null;
			var rules = new List<CssRule>();
			foreach (var url in imports)
			{
				if (resolveImport?.Invoke(url) is { } imported)
					rules.AddRange(imported.Items);
				else if (resolveImport == null)
					MauiLogger<StyleSheet>.Log(LogLevel.Warning, $"CSS: @import \"{url}\" is ignored; only stylesheets loaded from a resource can import other resources.");
			}
			return rules;
		}

		static CssRules LoadEnhancedResource(string resourcePath, Assembly assembly, XamlLineInfo lineInfo, StyleSheet? instance, HashSet<string> loading)
		{
			loading.Add(resourcePath);
			CssRules? ResolveImport(string url)
			{
				var importPath = CombineResourcePath(resourcePath, url);
				if (importPath == null)
				{
					MauiLogger<StyleSheet>.Log(LogLevel.Warning, $"CSS: @import \"{url}\" in '{resourcePath}' is ignored; only resources of the same assembly can be imported.");
					return null;
				}
				if (loading.Contains(importPath))
				{
					MauiLogger<StyleSheet>.Log(LogLevel.Warning, $"CSS: @import \"{url}\" in '{resourcePath}' is ignored because it imports itself.");
					return null;
				}
				try
				{
					return LoadEnhancedResource(importPath, assembly, lineInfo, instance: null, new HashSet<string>(loading, StringComparer.Ordinal));
				}
				catch (XamlParseException e)
				{
					MauiLogger<StyleSheet>.Log(LogLevel.Warning, $"CSS: @import \"{url}\" in '{resourcePath}' is ignored: {e.Message}");
					return null;
				}
			}

			var css = GetResourceOverride(resourcePath, assembly, instance);
			if (css == null && s_compiledRules.TryGetValue(GetCompiledKey(assembly, resourcePath), out var compiled) && compiled.Enhanced)
				return FromCompiledRules(compiled.Rules(), ResolveImports(compiled.Imports, ResolveImport));

			css ??= GetEmbeddedResource(resourcePath, assembly, lineInfo);
			return FromText(css, ResolveImport);
		}

		/// <summary>Resolves an <c>@import</c> url against the path of the importing resource. Returns <see langword="null"/> for urls that aren't resource paths.</summary>
		internal static string? CombineResourcePath(string resourcePath, string url)
		{
			if (url.Length == 0 || url.IndexOf(":", StringComparison.Ordinal) >= 0 || url.StartsWith("//", StringComparison.Ordinal))
				return null;

			var segments = new List<string>();
			if (url[0] != '/')
			{
				var directoryEnd = resourcePath.Replace('\\', '/').LastIndexOf("/", StringComparison.Ordinal);
				if (directoryEnd > 0)
					segments.AddRange(resourcePath.Substring(0, directoryEnd).Replace('\\', '/').Split('/'));
			}
			foreach (var segment in url.Split('/'))
			{
				if (segment.Length == 0 || segment == ".")
					continue;
				if (segment == "..")
				{
					if (segments.Count == 0)
						return null;
					segments.RemoveAt(segments.Count - 1);
				}
				else
					segments.Add(segment);
			}
			return segments.Count == 0 ? null : string.Join("/", segments);
		}
	}

	/// <summary>The rules of a stylesheet loaded with enhanced CSS, in source order, with selector lists split into one rule per selector.</summary>
	sealed class CssRules
	{
		CssRules(List<CssRule> items)
		{
			Items = items;
			foreach (var rule in items)
			{
				UsesStatePseudoClasses |= rule.Selector.UsesStatePseudoClasses;
				UsesSiblings |= rule.Selector.UsesSiblings;
				HasMediaQueries |= rule.Media != null;
			}
		}

		public List<CssRule> Items { get; }
		public bool UsesStatePseudoClasses { get; }
		public bool UsesSiblings { get; }
		public bool HasMediaQueries { get; }

		internal sealed class Builder
		{
			readonly List<CssRule> _rules;
			readonly Dictionary<string, CssMediaQuery> _mediaQueries = new(StringComparer.Ordinal);

			public Builder(List<CssRule>? imported) => _rules = imported ?? new List<CssRule>();

			public void Add(string selectorText, IReadOnlyList<KeyValuePair<string, string>> declarations, string? media)
			{
				var selector = Selector.ParseEnhanced(selectorText);
				if (selector == Selector.Invalid)
				{
					MauiLogger<StyleSheet>.Log(LogLevel.Warning, $"CSS: rule with the unsupported selector '{selectorText}' is ignored.");
					return;
				}

				CssMediaQuery? mediaQuery = null;
				if (media != null && !_mediaQueries.TryGetValue(media, out mediaQuery))
					_mediaQueries[media] = mediaQuery = CssMediaQuery.Parse(media);

				var block = CssDeclaration.CreateBlock(declarations);
				var alternatives = new List<Selector>();
				Selector.AddAlternatives(selector, alternatives);
				foreach (var alternative in alternatives)
					_rules.Add(new CssRule(alternative, block, mediaQuery));
			}

			public CssRules Build() => new CssRules(_rules);
		}
	}

	sealed class CssRule
	{
		public CssRule(Selector selector, CssDeclaration[] declarations, CssMediaQuery? media)
		{
			Selector = selector;
			Specificity = Selector.SelectorSpecificity.FromSelector(selector);
			Declarations = declarations;
			Media = media;
		}

		public Selector Selector { get; }
		public Selector.SelectorSpecificity Specificity { get; }
		public CssDeclaration[] Declarations { get; }
		public CssMediaQuery? Media { get; }
	}

	readonly struct CssDeclaration
	{
		public CssDeclaration(string name, string value, bool important)
		{
			Name = name;
			Value = value;
			Important = important;
		}

		public string Name { get; }
		public string Value { get; }
		public bool Important { get; }

		public bool IsCustomProperty => Name.StartsWith("--", StringComparison.Ordinal);

		public static CssDeclaration[] CreateBlock(IReadOnlyList<KeyValuePair<string, string>> declarations)
		{
			var block = new List<CssDeclaration>(declarations.Count);
			foreach (var declaration in declarations)
			{
				var name = declaration.Key.StartsWith("--", StringComparison.Ordinal) ? declaration.Key : declaration.Key.ToLowerInvariant();
				var value = CssSheetParser.GetValue(declaration.Value, out var important).Trim();
				if (value.Length == 0)
					continue;
				// Shorthands that use var() are expanded once the variables are known, for each element.
				if (value.IndexOf("var(", StringComparison.Ordinal) >= 0 || !CssShorthands.TryExpand(name, value, important, block))
					block.Add(new CssDeclaration(name, value, important));
			}
			return block.ToArray();
		}
	}
}
