using System;
using System.Diagnostics.CodeAnalysis;

namespace Microsoft.Maui
{
	/// <summary>
	/// Contains all the runtime feature switches that are used throught the MAUI codebase.
	/// See <see href="https://github.com/dotnet/runtime/blob/main/docs/workflow/trimming/feature-switches.md" />
	/// for examples of how to add new feature switches.
	/// </summary>
	/// <remarks>
	/// Mapping of MSBuild properties to feature switches and the default values of feature switches
	/// is defined in Microsoft.Maui.Sdk.Before.targets.
	/// </remarks>
	static class RuntimeFeature
	{
		const string FeatureSwitchPrefix = "Microsoft.Maui.RuntimeFeature";

		const bool IsIVisualAssemblyScanningEnabledByDefault = false;
		const bool IsShellSearchResultsRendererDisplayMemberNameSupportedByDefault = true;
		const bool IsQueryPropertyAttributeSupportedByDefault = true;
		const bool IsImplicitCastOperatorsUsageViaReflectionSupportedByDefault = true;
		const bool AreBindingInterceptorsSupportedByDefault = true;
		const bool IsXamlCBindingWithSourceCompilationEnabledByDefault = false;
		const bool SupportNamescopesByDefault = true;
		const bool EnableDiagnosticsByDefault = false;
		const bool IsMeterSupportedByDefault = true;
		const bool EnableAspireByDefault = true;
		const bool IsMaterial3EnabledByDefault = false;
		const bool IsCssEnabledByDefault = true;
		const bool IsWindowsCollectionView2HandlerEnabledByDefault = true;
		const bool IsiOSShellHandlerEnabledByDefault = false;
		const bool IsIncrementalHotReloadEnabledByDefault = false;
		const bool UseMauiAndroidSystemBarBackgroundsByDefault = false;
		const bool IsAndroidScrollableListNestedScrollIsolationEnabledByDefault = false;
		const bool IsiOSIdleWrapperViewRetentionEnabledByDefault = false;

#pragma warning disable IL4000 // Return value does not match FeatureGuardAttribute 'System.Diagnostics.CodeAnalysis.RequiresUnreferencedCodeAttribute'. 
#if NET9_0_OR_GREATER
		[FeatureSwitchDefinition($"{FeatureSwitchPrefix}.{nameof(IsIVisualAssemblyScanningEnabled)}")]
		[FeatureGuard(typeof(RequiresUnreferencedCodeAttribute))]
#endif
		public static bool IsIVisualAssemblyScanningEnabled =>
			AppContext.TryGetSwitch($"{FeatureSwitchPrefix}.{nameof(IsIVisualAssemblyScanningEnabled)}", out bool isEnabled)
				? isEnabled
				: IsIVisualAssemblyScanningEnabledByDefault;

#if NET9_0_OR_GREATER
		[FeatureSwitchDefinition($"{FeatureSwitchPrefix}.{nameof(IsShellSearchResultsRendererDisplayMemberNameSupported)}")]
		[FeatureGuard(typeof(RequiresUnreferencedCodeAttribute))]
#endif
		public static bool IsShellSearchResultsRendererDisplayMemberNameSupported
			=> AppContext.TryGetSwitch($"{FeatureSwitchPrefix}.{nameof(IsShellSearchResultsRendererDisplayMemberNameSupported)}", out bool isSupported)
				? isSupported
				: IsShellSearchResultsRendererDisplayMemberNameSupportedByDefault;

#if NET9_0_OR_GREATER
		[FeatureSwitchDefinition($"{FeatureSwitchPrefix}.{nameof(IsQueryPropertyAttributeSupported)}")]
		[FeatureGuard(typeof(RequiresUnreferencedCodeAttribute))]
#endif
		public static bool IsQueryPropertyAttributeSupported =>
			AppContext.TryGetSwitch($"{FeatureSwitchPrefix}.{nameof(IsQueryPropertyAttributeSupported)}", out bool isSupported)
				? isSupported
				: IsQueryPropertyAttributeSupportedByDefault;

#if NET9_0_OR_GREATER
		[FeatureSwitchDefinition($"{FeatureSwitchPrefix}.{nameof(IsImplicitCastOperatorsUsageViaReflectionSupported)}")]
		[FeatureGuard(typeof(RequiresUnreferencedCodeAttribute))]
#endif
		public static bool IsImplicitCastOperatorsUsageViaReflectionSupported =>
			AppContext.TryGetSwitch($"{FeatureSwitchPrefix}.{nameof(IsImplicitCastOperatorsUsageViaReflectionSupported)}", out bool isSupported)
				? isSupported
				: IsImplicitCastOperatorsUsageViaReflectionSupportedByDefault;

#if NET9_0_OR_GREATER
		[FeatureSwitchDefinition($"{FeatureSwitchPrefix}.{nameof(AreBindingInterceptorsSupported)}")]
#endif
		public static bool AreBindingInterceptorsSupported =>
			AppContext.TryGetSwitch($"{FeatureSwitchPrefix}.{nameof(AreBindingInterceptorsSupported)}", out bool areSupported)
				? areSupported
				: AreBindingInterceptorsSupportedByDefault;

#if NET9_0_OR_GREATER
		[FeatureSwitchDefinition($"{FeatureSwitchPrefix}.{nameof(IsXamlCBindingWithSourceCompilationEnabled)}")]
#endif
		public static bool IsXamlCBindingWithSourceCompilationEnabled =>
			AppContext.TryGetSwitch($"{FeatureSwitchPrefix}.{nameof(IsXamlCBindingWithSourceCompilationEnabled)}", out bool areSupported)
				? areSupported
				: IsXamlCBindingWithSourceCompilationEnabledByDefault;

#if NET9_0_OR_GREATER
		[FeatureSwitchDefinition($"{FeatureSwitchPrefix}.{nameof(AreNamescopesSupported)}")]
#endif
		public static bool AreNamescopesSupported
		{
			get => AppContext.TryGetSwitch($"{FeatureSwitchPrefix}.{nameof(AreNamescopesSupported)}", out bool isSupported)
				? isSupported
				: SupportNamescopesByDefault;
			//for testing purposes only
			internal set => AppContext.SetSwitch($"{FeatureSwitchPrefix}.{nameof(AreNamescopesSupported)}", value);

		}

		// https://github.com/dotnet/runtime/blob/8c7de742a77ed3919a3f3fe8c4475fce689f5e83/src/libraries/System.Private.CoreLib/src/System/Diagnostics/Tracing/EventSource.cs#L291-L295
#if NET9_0_OR_GREATER
		[FeatureSwitchDefinition($"System.Diagnostics.Metrics.Meter.IsSupported")]
#endif
		internal static bool IsMeterSupported { get; } = InitializeIsMeterSupported();

		private static bool InitializeIsMeterSupported() =>
			AppContext.TryGetSwitch("System.Diagnostics.Metrics.Meter.IsSupported", out bool isSupported) ? isSupported : IsMeterSupportedByDefault;

#if NET9_0_OR_GREATER
		[FeatureSwitchDefinition($"{FeatureSwitchPrefix}.{nameof(EnableDiagnostics)}")]
#endif
		public static bool EnableDiagnostics => AppContext.TryGetSwitch($"{FeatureSwitchPrefix}.{nameof(EnableDiagnostics)}", out bool isEnabled)
				? isEnabled
				: EnableDiagnosticsByDefault;


#if NET9_0_OR_GREATER
		[FeatureSwitchDefinition($"{FeatureSwitchPrefix}.{nameof(EnableMauiDiagnostics)}")]
#endif
		public static bool EnableMauiDiagnostics
		{
			get
			{
				return AppContext.TryGetSwitch($"{FeatureSwitchPrefix}.{nameof(EnableMauiDiagnostics)}", out bool isEnabled)
				? isEnabled
				: EnableDiagnostics;
			}
			internal set
			{
				// This property is internal settable to allow tests to enable diagnostics.
				// It should not be set in production code.
				AppContext.SetSwitch($"{FeatureSwitchPrefix}.{nameof(EnableMauiDiagnostics)}", value);
			}
		}

#if NET9_0_OR_GREATER
		[FeatureSwitchDefinition($"{FeatureSwitchPrefix}.{nameof(EnableMauiAspire)}")]
#endif
		public static bool EnableMauiAspire => AppContext.TryGetSwitch($"{FeatureSwitchPrefix}.{nameof(EnableMauiAspire)}", out bool isEnabled)
				? isEnabled
				: EnableAspireByDefault;

#if NET10_0_OR_GREATER
		[FeatureSwitchDefinition($"{FeatureSwitchPrefix}.{nameof(IsMaterial3Enabled)}")]
#endif
		public static bool IsMaterial3Enabled =>
			AppContext.TryGetSwitch($"{FeatureSwitchPrefix}.{nameof(IsMaterial3Enabled)}", out bool isEnabled)
				? isEnabled
				: IsMaterial3EnabledByDefault;

#if NET11_0_OR_GREATER
		[FeatureSwitchDefinition($"{FeatureSwitchPrefix}.{nameof(IsWindowsCollectionView2HandlerEnabled)}")]
#endif
		public static bool IsWindowsCollectionView2HandlerEnabled =>
			AppContext.TryGetSwitch($"{FeatureSwitchPrefix}.{nameof(IsWindowsCollectionView2HandlerEnabled)}", out bool isEnabled)
				? isEnabled
				: IsWindowsCollectionView2HandlerEnabledByDefault;

		internal static bool IsWindowsCollectionViewReflectiveMoveEnabled =>
			!AppContext.TryGetSwitch($"{FeatureSwitchPrefix}.{nameof(IsWindowsCollectionViewReflectiveMoveEnabled)}", out bool isEnabled)
				|| isEnabled;

#if NET9_0_OR_GREATER
		// Trimming disables arbitrary Move lookups, not the known ObservableCollection<T> method.
		[FeatureGuard(typeof(RequiresUnreferencedCodeAttribute))]
#endif
		internal static bool IsWindowsCollectionViewUnrestrictedReflectiveMoveEnabled =>
			IsWindowsCollectionViewReflectiveMoveEnabled;

		// Adapters allow groups without WinRT projection metadata to render, but
		// change the native group objects exposed to application templates.
#if NET11_0_OR_GREATER
		[FeatureSwitchDefinition($"{FeatureSwitchPrefix}.{nameof(IsWindowsListViewGroupWrappingEnabled)}")]
#endif
		internal static bool IsWindowsListViewGroupWrappingEnabled =>
			AppContext.TryGetSwitch($"{FeatureSwitchPrefix}.{nameof(IsWindowsListViewGroupWrappingEnabled)}", out bool isEnabled)
				&& isEnabled;

#if NET11_0_OR_GREATER
		[FeatureSwitchDefinition($"{FeatureSwitchPrefix}.{nameof(IsiOSShellHandlerEnabled)}")]
#endif
		public static bool IsiOSShellHandlerEnabled =>
			AppContext.TryGetSwitch($"{FeatureSwitchPrefix}.{nameof(IsiOSShellHandlerEnabled)}", out bool isEnabled)
				? isEnabled
				: IsiOSShellHandlerEnabledByDefault;

#if NET11_0_OR_GREATER
		[FeatureSwitchDefinition($"{FeatureSwitchPrefix}.{nameof(IsIncrementalHotReloadEnabled)}")]
		[FeatureGuard(typeof(RequiresUnreferencedCodeAttribute))]
		[FeatureGuard(typeof(RequiresDynamicCodeAttribute))]
#endif
		internal static bool IsIncrementalHotReloadEnabled =>
			AppContext.TryGetSwitch($"{FeatureSwitchPrefix}.{nameof(IsIncrementalHotReloadEnabled)}", out bool isEnabled)
				? isEnabled
				: IsIncrementalHotReloadEnabledByDefault;

#if NET11_0_OR_GREATER
		[FeatureSwitchDefinition($"{FeatureSwitchPrefix}.{nameof(UseMauiAndroidSystemBarBackgrounds)}")]
#endif
		public static bool UseMauiAndroidSystemBarBackgrounds =>
			AppContext.TryGetSwitch($"{FeatureSwitchPrefix}.{nameof(UseMauiAndroidSystemBarBackgrounds)}", out bool isEnabled)
				? isEnabled
				: UseMauiAndroidSystemBarBackgroundsByDefault;

		/// <summary>
		/// On iOS and Mac Catalyst, keeps the stock <c>WrapperView</c> in place after the last
		/// <c>Clip</c> or <c>Shadow</c> is cleared instead of removing it, which avoids reparenting
		/// the platform view when these properties toggle frequently. When enabled,
		/// <c>IViewHandler.HasContainer</c> and <c>ContainerView</c> stay set until the handler
		/// disconnects or <c>HasContainer</c> is set to <see langword="false"/> explicitly.
		/// </summary>
#if NET11_0_OR_GREATER
		[FeatureSwitchDefinition($"{FeatureSwitchPrefix}.{nameof(IsiOSIdleWrapperViewRetentionEnabled)}")]
#endif
		internal static bool IsiOSIdleWrapperViewRetentionEnabled
		{
			get => AppContext.TryGetSwitch($"{FeatureSwitchPrefix}.{nameof(IsiOSIdleWrapperViewRetentionEnabled)}", out bool isEnabled)
				? isEnabled
				: IsiOSIdleWrapperViewRetentionEnabledByDefault;
			// For testing purposes only.
			set => AppContext.SetSwitch($"{FeatureSwitchPrefix}.{nameof(IsiOSIdleWrapperViewRetentionEnabled)}", value);
		}

		internal const string AccessibilityContentHierarchySwitch = $"{FeatureSwitchPrefix}.{nameof(IsAccessibilityContentHierarchyEnabled)}";
		internal const string AccessibilityDirectActivationSwitch = $"{FeatureSwitchPrefix}.{nameof(IsAccessibilityDirectActivationEnabled)}";

		// Preserve curated parent summaries on iOS and Mac Catalyst unless the app
		// opts in to traversing independently accessible descendants instead.
#if NET11_0_OR_GREATER
		[FeatureSwitchDefinition(AccessibilityContentHierarchySwitch)]
#endif
		internal static bool IsAccessibilityContentHierarchyEnabled =>
			AppContext.TryGetSwitch(AccessibilityContentHierarchySwitch, out bool enabled) && enabled;

		// UIKit dispatches native tap recognizers by default. Opt in to direct MAUI
		// activation for content hosts where UIKit's simulated touch is unreliable.
#if NET11_0_OR_GREATER
		[FeatureSwitchDefinition(AccessibilityDirectActivationSwitch)]
#endif
		internal static bool IsAccessibilityDirectActivationEnabled =>
			AppContext.TryGetSwitch(AccessibilityDirectActivationSwitch, out bool enabled) && enabled;

#pragma warning restore IL4000

#if NET9_0_OR_GREATER
		[FeatureSwitchDefinition($"{FeatureSwitchPrefix}.{nameof(IsCssEnabled)}")]
#endif
		internal static bool IsCssEnabled =>
			AppContext.TryGetSwitch($"{FeatureSwitchPrefix}.{nameof(IsCssEnabled)}", out bool isEnabled)
				? isEnabled
				: IsCssEnabledByDefault;

		// On Android, a CollectionView or CarouselView with its own scroll range keeps a drag or fling to itself
		// instead of scrolling an enclosing ScrollView once it reaches its edge (dotnet/maui#9827).
		// Set "Microsoft.Maui.RuntimeFeature.IsAndroidScrollableListNestedScrollIsolationEnabled" to true
		// (a RuntimeHostConfigurationOption, or AppContext.SetSwitch at startup) to opt in.
		internal static bool IsAndroidScrollableListNestedScrollIsolationEnabled =>
			AppContext.TryGetSwitch($"{FeatureSwitchPrefix}.{nameof(IsAndroidScrollableListNestedScrollIsolationEnabled)}", out bool isEnabled)
				? isEnabled
				: IsAndroidScrollableListNestedScrollIsolationEnabledByDefault;
	}
}
