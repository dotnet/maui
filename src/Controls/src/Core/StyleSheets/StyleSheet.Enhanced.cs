#nullable enable
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using Microsoft.Extensions.Logging;
using Microsoft.Maui.Controls.Xaml;

namespace Microsoft.Maui.Controls.StyleSheets
{
	public sealed partial class StyleSheet
	{
		/// <summary>The rules of this stylesheet, in source order, when it was loaded with enhanced CSS (<c>MauiEnhancedCssEnabled</c>).</summary>
		internal CssRules? Rules { get; private set; }

		void SetEnhancedRules(CssRules rules)
		{
			Rules = rules;
			Element.HasEnhancedStyleSheets = true;
		}

		/// <summary>Whether enhanced CSS is enabled. Used by source-generated code to guard enhanced rule factories.</summary>
		[EditorBrowsable(EditorBrowsableState.Never)]
		[FeatureSwitchDefinition("Microsoft.Maui.RuntimeFeature.IsEnhancedCssEnabled")]
		public static bool IsCompiledEnhancedCssEnabled => RuntimeFeature.IsEnhancedCssEnabled;

		/// <summary>
		/// Registers the pre-parsed rules of a CSS resource, read with the enhanced CSS grammar. Used by source-generated code; not intended to be called directly.
		/// </summary>
		/// <param name="assembly">The assembly containing the resource.</param>
		/// <param name="resourcePath">The path of the resource in the assembly.</param>
		/// <param name="rules">Returns the style rules of the resource, in source order.</param>
		/// <param name="imports">The <c>@import</c> urls of the resource, in source order.</param>
		[EditorBrowsable(EditorBrowsableState.Never)]
		public static void RegisterCompiledEnhancedCss(Assembly assembly, string resourcePath, Func<CompiledCssRule[]> rules, string[] imports)
		{
			ArgumentNullException.ThrowIfNull(resourcePath);
			var compiled = new CompiledSheet(rules ?? throw new ArgumentNullException(nameof(rules)), imports ?? Array.Empty<string>(), Enhanced: true);
			s_compiledRules.GetValue(assembly, static _ => new(StringComparer.Ordinal))[resourcePath] = compiled;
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

		static CssRules FromCompiledRules(CompiledCssRule[] rules)
		{
			var builder = new CssRules.Builder();
			foreach (var rule in rules)
				builder.Add(rule.Selector, rule.Declarations, rule.Media);
			return builder.Build();
		}

		static CssParsedSheet ParseEnhancedSheet(string css)
		{
			var parsed = CssSheetParser.Parse(css);
			foreach (var issue in parsed.Issues)
				MauiLogger<StyleSheet>.Log(LogLevel.Debug, $"CSS: {issue.Message}");
			return parsed;
		}

		static CssRules FromText(string css)
		{
			var parsed = ParseEnhancedSheet(css);
			foreach (var url in parsed.Imports)
				MauiLogger<StyleSheet>.Log(LogLevel.Warning, $"CSS: @import \"{url}\" is ignored; only stylesheets loaded from a resource can import other resources.");
			var builder = new CssRules.Builder();
			foreach (var rule in parsed.Rules)
				builder.Add(rule.Selector, rule.Declarations, rule.Media);
			return builder.Build();
		}

		internal const int MaxEnhancedImportDepth = 32;
		internal const int MaxEnhancedImportAttempts = 256;
		internal const int MaxEnhancedImportedRules = 16_384;

		static CssRules LoadEnhancedResource(string resourcePath, Assembly assembly, XamlLineInfo lineInfo, StyleSheet instance)
		{
			var builder = new CssRules.Builder();
			var loading = new HashSet<string>(StringComparer.Ordinal);
			var remainingAttempts = MaxEnhancedImportAttempts;
			var importedRuleLimitReached = false;

			// Append into one builder in depth-first source order instead of copying each imported subtree.
			Load(resourcePath, instance);
			return builder.Build();

			void Load(string path, StyleSheet? target)
			{
				var ruleLimit = target is null ? MaxEnhancedImportedRules : int.MaxValue;
				loading.Add(path);
				try
				{
					var css = GetResourceOverride(path, assembly, target);
					if (css == null && FindCompiled(assembly, path) is { Enhanced: true } compiled)
					{
						var rules = compiled.Rules();
						ResolveImports(path, compiled.Imports);
						if (target is null && importedRuleLimitReached)
							return;
						foreach (var rule in rules)
							if (!AddRule(rule.Selector, rule.Declarations, rule.Media, ruleLimit))
								break;
					}
					else
					{
						var parsed = ParseEnhancedSheet(css ?? GetEmbeddedResource(path, assembly, lineInfo));
						ResolveImports(path, parsed.Imports);
						if (target is null && importedRuleLimitReached)
							return;
						foreach (var rule in parsed.Rules)
							if (!AddRule(rule.Selector, rule.Declarations, rule.Media, ruleLimit))
								break;
					}
				}
				finally
				{
					loading.Remove(path);
				}
			}

			bool AddRule(string selector, IReadOnlyList<KeyValuePair<string, string>> declarations, string? media, int limit)
			{
				if (builder.Add(selector, declarations, media, limit))
					return true;
				importedRuleLimitReached = true;
				MauiLogger<StyleSheet>.Log(LogLevel.Warning, "CSS: the imported rule limit was reached; remaining imported rules are ignored.");
				return false;
			}

			void ResolveImports(string path, IList<string> imports)
			{
				for (var i = 0; i < imports.Count && !importedRuleLimitReached; i++)
				{
					if (remainingAttempts <= 0)
					{
						if (remainingAttempts == 0)
							MauiLogger<StyleSheet>.Log(LogLevel.Warning, "CSS: the @import limit was reached; remaining imports are ignored.");
						remainingAttempts = -1;
						break;
					}
					remainingAttempts--;

					var url = imports[i];
					var importPath = CombineResourcePath(path, url);
					if (importPath == null)
						MauiLogger<StyleSheet>.Log(LogLevel.Warning, $"CSS: @import \"{url}\" in '{path}' is ignored; only resources of the same assembly can be imported.");
					else if (loading.Contains(importPath))
						MauiLogger<StyleSheet>.Log(LogLevel.Warning, $"CSS: @import \"{url}\" in '{path}' is ignored because it imports itself.");
					else if (loading.Count >= MaxEnhancedImportDepth)
						MauiLogger<StyleSheet>.Log(LogLevel.Warning, $"CSS: @import \"{url}\" in '{path}' is ignored because the import depth limit was reached.");
					else
					{
						try
						{
							Load(importPath, target: null);
						}
						catch (XamlParseException e)
						{
							MauiLogger<StyleSheet>.Log(LogLevel.Warning, $"CSS: @import \"{url}\" in '{path}' is ignored: {e.Message}");
						}
					}
				}
			}
		}

		/// <summary>Resolves an <c>@import</c> url against the path of the importing resource. Returns <see langword="null"/> for urls that aren't resource paths.</summary>
		internal static string? CombineResourcePath(string resourcePath, string url)
		{
			if (url.Contains('%', StringComparison.Ordinal))
				url = Uri.UnescapeDataString(url);
			if (url.Length == 0 || url.IndexOf(":", StringComparison.Ordinal) >= 0 || url.StartsWith("//", StringComparison.Ordinal)
				|| url.Contains('\\', StringComparison.Ordinal) || url.Contains('\0', StringComparison.Ordinal))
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
			readonly List<CssRule> _rules = new();
			readonly Dictionary<string, CssMediaQuery> _mediaQueries = new(StringComparer.Ordinal);

			public bool Add(string selectorText, IReadOnlyList<KeyValuePair<string, string>> declarations, string? media, int ruleLimit = int.MaxValue)
			{
				if (_rules.Count >= ruleLimit)
					return false;
				var selector = Selector.ParseEnhanced(selectorText);
				if (selector == Selector.Invalid)
				{
					MauiLogger<StyleSheet>.Log(LogLevel.Warning, $"CSS: rule with the unsupported selector '{selectorText}' is ignored.");
					return true;
				}

				var alternatives = new List<Selector>();
				Selector.AddAlternatives(selector, alternatives);
				if (alternatives.Count > ruleLimit - _rules.Count)
					return false;

				CssMediaQuery? mediaQuery = null;
				if (media != null && !_mediaQueries.TryGetValue(media, out mediaQuery))
					_mediaQueries[media] = mediaQuery = CssMediaQuery.Parse(media);

				var block = CssDeclaration.CreateBlock(declarations);
				foreach (var alternative in alternatives)
					_rules.Add(new CssRule(alternative, block, mediaQuery));
				return true;
			}

			public CssRules Build() => new CssRules(_rules);
		}
	}

	sealed class CssRule
	{
		public CssRule(Selector selector, CssDeclaration[] declarations, CssMediaQuery? media)
		{
			Selector = selector;
			UsesHover = selector.UsesHover;
			Specificity = Selector.SelectorSpecificity.FromSelector(selector);
			Declarations = declarations;
			Media = media;
		}

		public Selector Selector { get; }
		public bool UsesHover { get; }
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
