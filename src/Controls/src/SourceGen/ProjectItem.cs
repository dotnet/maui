using System;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.Maui.Controls.Xaml;

namespace Microsoft.Maui.Controls.SourceGen;

record ProjectItem(AdditionalText AdditionalText, AnalyzerConfigOptions Options)
{
	public string Configuration
		=> Options.GetValueOrDefault("build_property.Configuration", "Debug");

	public bool EnablePreviewFeatures => Options.IsTrue("build_property.EnablePreviewFeatures");

	public bool EnableHotReload => !Options.IsFalse("build_property.MauiEnableHotReload");

	/// <summary>Whether the app uses enhanced CSS (<c>MauiEnhancedCssEnabled</c>), so stylesheets are compiled with its grammar.</summary>
	public bool EnhancedCss => Options.IsTrue("build_property.MauiEnhancedCssEnabled");

	/// <summary>
	/// Infers DataTemplate item types from ItemsSource. Set
	/// <c>MauiXamlInferDataTemplateDataType=false</c> to retain inherited template annotations.
	/// Explicit x:DataType annotations (including x:Null) always take precedence.
	/// </summary>
	public bool InferDataTemplateDataType => !Options.IsFalse("build_property.MauiXamlInferDataTemplateDataType");

	/// <summary>
	/// Compiles bindings to typed bindable properties as slim bindings. Set <c>MauiXamlSlimBindings=false</c> to create a
	/// <c>TypedBinding</c> for every compiled binding instead.
	/// </summary>
	public bool SlimBindings => !Options.IsFalse("build_property.MauiXamlSlimBindings");

	public bool EnableLineInfo
	{
		get
		{
			if (Options.IsEnabled("build_metadata.additionalfiles.LineInfo") || Options.IsTrue("build_metadata.additionalfiles.LineInfo"))
				return true;
			if (Options.IsDisabled("build_metadata.additionalfiles.LineInfo") || Options.IsFalse("build_metadata.additionalfiles.LineInfo"))
				return false;
			if (Options.IsEnabled("build_property.MauiXamlLineInfo") || Options.IsTrue("build_property.MauiXamlLineInfo"))
				return true;
			if (Options.IsDisabled("build_property.MauiXamlLineInfo") || Options.IsFalse("build_property.MauiXamlLineInfo"))
				return false;
			return true;
		}
	}

	public bool EnableDiagnostics
	{
		get
		{
			if (Options.IsTrue("build_metadata.additionalfiles.EnableDiagnostics"))
				return true;
			if (Options.IsFalse("build_metadata.additionalfiles.EnableDiagnostics"))
				return false;
			if (Options.IsTrue("build_property.EnableMauiXamlDiagnostics"))
				return true;
			if (Options.IsFalse("build_property.EnableMauiXamlDiagnostics"))
				return false;
			return !Configuration.Equals("Release", StringComparison.OrdinalIgnoreCase);
		}
	}

	bool UsesLegacyHotReload
		=> Options.GetValueOrNull("build_property.MauiXamlHotReload")?.Trim().Equals("Legacy", StringComparison.OrdinalIgnoreCase) == true;

	// Legacy mode must provide a fallback for pages that would otherwise use incremental Hot Reload,
	// even when the project disables XAML diagnostics.
	public bool EnableLegacyHotReload
		=> UsesLegacyHotReload ? EnableDiagnostics || IsIncrementalHotReloadRequested : EnableDiagnostics && !IsIncrementalHotReloadRequested;

	/// <summary>
	/// Whether to emit <c>XamlComponentRegistry.Register()</c> calls and the
	/// <c>XamlIncrementalHotReloadHandler.Track()</c> call into the generated
	/// <c>InitializeComponent()</c> partial.  Required for incremental XAML Hot Reload.
	/// Defaults to <see langword="false"/> until the feature is complete.
	/// </summary>
	public bool EnableIncrementalHotReload
		=> !UsesLegacyHotReload && IsIncrementalHotReloadRequested;

	bool IsIncrementalHotReloadRequested
	{
		get
		{
			if (!EnableHotReload || string.Equals(Options.GetValueOrNull("build_property.MauiXamlHotReload")?.Trim(), "Legacy", StringComparison.OrdinalIgnoreCase))
				return false;

			if (Options.IsTrue("build_metadata.additionalfiles.EnableIncrementalHotReload"))
				return true;
			if (Options.IsFalse("build_metadata.additionalfiles.EnableIncrementalHotReload"))
				return false;
			if (Options.IsTrue("build_property.EnableMauiIncrementalHotReload"))
				return true;
			if (Options.IsFalse("build_property.EnableMauiIncrementalHotReload"))
				return false;
			return false; // safe default; the MAUI SDK targets always pass an explicit value (Debug=true, otherwise false)
		}
	}

	public string Kind
		=> Options.GetValueOrDefault("build_metadata.additionalfiles.GenKind", "None");

	public XamlInflator Inflator
	{
		get
		{
			var xamlinflator = 0;
			var parts = Options.GetValueOrDefault("build_metadata.additionalfiles.Inflator", "").Split(',');
			for (int i = 0; i < parts.Length; i++)
			{
				var trimmed = parts[i].Trim();
				if (Enum.TryParse<XamlInflator>(trimmed, true, out var xinfl))
					xamlinflator |= (int)xinfl;
			}
			return (XamlInflator)xamlinflator;
		}
	}

	public string? ManifestResourceName
		=> Options.GetValueOrNull("build_metadata.additionalfiles.ManifestResourceName");

	public string NoWarn
		=> Options.GetValueOrNull("build_metadata.additionalfiles.NoWarn") ?? Options.GetValueOrNull("build_property.MauiXamlNoWarn") ?? "";

	/// <summary>
	/// When true, resources in ResourceDictionary are created lazily via factory functions.
	/// This enables x:Shared support and faster inflation time.
	/// </summary>
	public bool LazyRD
	{
		get
		{
			// Per-file metadata takes precedence
			if (Options.IsTrue("build_metadata.additionalfiles.LazyRD"))
				return true;
			if (Options.IsFalse("build_metadata.additionalfiles.LazyRD"))
				return false;
			// Global build property
			if (Options.IsTrue("build_property.MauiXamlLazyRD"))
				return true;
			if (Options.IsFalse("build_property.MauiXamlLazyRD"))
				return false;
			// Default to true for lazy resources (perf improvement)
			return true;
		}
	}

	/// <summary>
	/// When true, styles with a compile-time TargetType are populated lazily so that NativeAOT can remove
	/// their setters when the target type is never instantiated. MSBuild defaults <c>MauiXamlTrimmableStyles</c>
	/// to <c>$(PublishAot)</c>; otherwise styles are created eagerly.
	/// </summary>
	public bool TrimmableStyles
	{
		get
		{
			if (Options.IsTrue("build_metadata.additionalfiles.TrimmableStyles"))
				return true;
			if (Options.IsFalse("build_metadata.additionalfiles.TrimmableStyles"))
				return false;
			return Options.IsTrue("build_property.MauiXamlTrimmableStyles");
		}
	}

	public string? RelativePath
		=> Options.GetValueOrNull("build_metadata.additionalfiles.RelativePath");

	/// <summary>
	/// Whether this XAML file is the project's Generic.xaml: <c>Themes/Generic.xaml</c>, or a file with the
	/// <c>Generic="true"</c> metadata.
	/// </summary>
	public bool IsGeneric
	{
		get
		{
			if (IsExplicitGeneric)
				return true;
			if (Options.IsFalse("build_metadata.additionalfiles.Generic"))
				return false;
			return RelativePath is string path
				&& string.Equals(GenericResources.Normalize(path), GenericResources.DefaultPath, StringComparison.OrdinalIgnoreCase);
		}
	}

	public bool IsExplicitGeneric => Options.IsTrue("build_metadata.additionalfiles.Generic");

	/// <summary>
	/// Whether <c>{StaticResource}</c> references to Generic.xaml resources are resolved at build time when that's
	/// provably correct. Set <c>MauiXamlGenericResourceResolution=false</c> to always resolve them at runtime.
	/// </summary>
	public bool GenericResourceResolution => !Options.IsFalse("build_property.MauiXamlGenericResourceResolution");

	public bool IsAndroidApplication => Options.IsTrue("build_property.AndroidApplication");

	/// <summary>
	/// Uses the absolute XAML path to isolate Hot Reload state across projects in the shared
	/// compiler process. Test harnesses without an absolute path fall back to the relative path.
	/// </summary>
	public string HotReloadStateKey
		=> string.IsNullOrEmpty(AdditionalText.Path) ? (RelativePath ?? string.Empty) : AdditionalText.Path;

	/// <summary>Identifies the generator driver that owns this item's Hot Reload field history.</summary>
	public HotReloadSessionToken? HotReloadSessionToken { get; init; }

	public string? TargetFramework
		=> Options.GetValueOrNull("build_property.targetFramework");

	public string? TargetPath
		=> Options.GetValueOrDefault("build_metadata.additionalfiles.TargetPath", AdditionalText.Path);
}
