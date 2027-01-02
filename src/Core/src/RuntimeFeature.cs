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
	/// is defined in the Microsoft.Maui.Core NuGet package (Microsoft.Maui.Core.Before.targets and Microsoft.Maui.Core.After.targets).
	/// </remarks>
	static class RuntimeFeature
	{
		const string FeatureSwitchPrefix = "Microsoft.Maui.RuntimeFeature";
		internal const string WindowsAutomaticStackClippingSwitch = $"{FeatureSwitchPrefix}.{nameof(IsWindowsAutomaticStackClippingEnabled)}";

		internal const string DisconnectRemovedViewsSwitch = "Microsoft.Maui.Controls.DisconnectRemovedViews";

		internal static bool DisconnectRemovedViewsEnabled =>
			AppContext.TryGetSwitch(DisconnectRemovedViewsSwitch, out var enabled) && enabled;

		/// <summary>
		/// In .NET 12, tapping the active Shell tab on Android or Windows raises Navigating and
		/// pops to the root unless canceled. To keep the previous behavior, set the runtime
		/// configuration option Microsoft.Maui.RuntimeFeature.IsShellTabReselectionEnabled to false.
		/// This switch does not change native iOS or Mac Catalyst tab reselection.
		/// </summary>
		internal static bool IsShellTabReselectionEnabled =>
			!AppContext.TryGetSwitch($"{FeatureSwitchPrefix}.{nameof(IsShellTabReselectionEnabled)}", out bool isEnabled) || isEnabled;

		/// <summary>
		/// The Apple Shell handler reports <c>Navigated(PopToRoot)</c> when reselecting a tab with
		/// one detail page. Set Microsoft.Maui.RuntimeFeature.IsAppleShellTabReselectionPopToRootEnabled
		/// to false in runtime configuration to retain the <c>Navigated(Pop)</c> notification when UIKit
		/// can perform the pop on the current tab.
		/// </summary>
		internal static bool IsAppleShellTabReselectionPopToRootEnabled =>
			!AppContext.TryGetSwitch($"{FeatureSwitchPrefix}.{nameof(IsAppleShellTabReselectionPopToRootEnabled)}", out bool isEnabled) || isEnabled;

		const bool IsIVisualAssemblyScanningEnabledByDefault = false;
		const bool IsShellSearchResultsRendererDisplayMemberNameSupportedByDefault = true;
		const bool IsImplicitCastOperatorsUsageViaReflectionSupportedByDefault = true;
		const bool AreBindingInterceptorsSupportedByDefault = true;
		const bool SupportNamescopesByDefault = true;
		const bool EnableDiagnosticsByDefault = false;
		const bool IsMeterSupportedByDefault = true;
		// MAUI's build targets set this switch for apps (on unless Optimize=true), so this fallback only
		// applies to hosts that don't import those targets.
		const bool EnableAspireByDefault = false;
		const bool IsMaterial3EnabledByDefault = false;
		const bool IsAppCompatLabelEnabledByDefault = false;
		const bool IsCssEnabledByDefault = true;
		const bool IsEnhancedCssEnabledByDefault = false;
		const bool IsWindowsCollectionView2HandlerEnabledByDefault = true;
		const bool IsiOSShellHandlerEnabledByDefault = false;
		const bool IsIncrementalHotReloadEnabledByDefault = false;
		const bool IsHotReloadEnabledByDefault = true;
		const bool UseMauiAndroidSystemBarBackgroundsByDefault = false;
		const bool AreMobileContextFlyoutsEnabledByDefault = true;
		const bool IsImageDownsamplingEnabledByDefault = true;
		const bool IsDependencyServiceAssemblyScanningEnabledByDefault = true;

#pragma warning disable IL4000 // Return value does not match FeatureGuardAttribute 'System.Diagnostics.CodeAnalysis.RequiresUnreferencedCodeAttribute'. 
		[FeatureSwitchDefinition($"{FeatureSwitchPrefix}.{nameof(IsIVisualAssemblyScanningEnabled)}")]
		[FeatureGuard(typeof(RequiresUnreferencedCodeAttribute))]
		public static bool IsIVisualAssemblyScanningEnabled =>
			AppContext.TryGetSwitch($"{FeatureSwitchPrefix}.{nameof(IsIVisualAssemblyScanningEnabled)}", out bool isEnabled)
				? isEnabled
				: IsIVisualAssemblyScanningEnabledByDefault;

		[FeatureSwitchDefinition($"{FeatureSwitchPrefix}.{nameof(IsDependencyServiceAssemblyScanningEnabled)}")]
		[FeatureGuard(typeof(RequiresUnreferencedCodeAttribute))]
		public static bool IsDependencyServiceAssemblyScanningEnabled =>
			AppContext.TryGetSwitch($"{FeatureSwitchPrefix}.{nameof(IsDependencyServiceAssemblyScanningEnabled)}", out bool isEnabled)
				? isEnabled
				: IsDependencyServiceAssemblyScanningEnabledByDefault;

		[FeatureSwitchDefinition($"{FeatureSwitchPrefix}.{nameof(IsShellSearchResultsRendererDisplayMemberNameSupported)}")]
		[FeatureGuard(typeof(RequiresUnreferencedCodeAttribute))]
		public static bool IsShellSearchResultsRendererDisplayMemberNameSupported
			=> AppContext.TryGetSwitch($"{FeatureSwitchPrefix}.{nameof(IsShellSearchResultsRendererDisplayMemberNameSupported)}", out bool isSupported)
				? isSupported
				: IsShellSearchResultsRendererDisplayMemberNameSupportedByDefault;

		[FeatureSwitchDefinition($"{FeatureSwitchPrefix}.{nameof(IsImplicitCastOperatorsUsageViaReflectionSupported)}")]
		[FeatureGuard(typeof(RequiresUnreferencedCodeAttribute))]
		public static bool IsImplicitCastOperatorsUsageViaReflectionSupported =>
			AppContext.TryGetSwitch($"{FeatureSwitchPrefix}.{nameof(IsImplicitCastOperatorsUsageViaReflectionSupported)}", out bool isSupported)
				? isSupported
				: IsImplicitCastOperatorsUsageViaReflectionSupportedByDefault;

		[FeatureSwitchDefinition($"{FeatureSwitchPrefix}.{nameof(AreBindingInterceptorsSupported)}")]
		public static bool AreBindingInterceptorsSupported =>
			AppContext.TryGetSwitch($"{FeatureSwitchPrefix}.{nameof(AreBindingInterceptorsSupported)}", out bool areSupported)
				? areSupported
				: AreBindingInterceptorsSupportedByDefault;

		[FeatureSwitchDefinition($"{FeatureSwitchPrefix}.{nameof(AreNamescopesSupported)}")]
		public static bool AreNamescopesSupported =>
			AppContext.TryGetSwitch($"{FeatureSwitchPrefix}.{nameof(AreNamescopesSupported)}", out bool isSupported)
				? isSupported
				: SupportNamescopesByDefault;

		// https://github.com/dotnet/runtime/blob/8c7de742a77ed3919a3f3fe8c4475fce689f5e83/src/libraries/System.Private.CoreLib/src/System/Diagnostics/Tracing/EventSource.cs#L291-L295
		[FeatureSwitchDefinition($"System.Diagnostics.Metrics.Meter.IsSupported")]
		internal static bool IsMeterSupported { get; } = InitializeIsMeterSupported();

		private static bool InitializeIsMeterSupported() =>
			AppContext.TryGetSwitch("System.Diagnostics.Metrics.Meter.IsSupported", out bool isSupported) ? isSupported : IsMeterSupportedByDefault;

		[FeatureSwitchDefinition($"{FeatureSwitchPrefix}.{nameof(EnableDiagnostics)}")]
		public static bool EnableDiagnostics => AppContext.TryGetSwitch($"{FeatureSwitchPrefix}.{nameof(EnableDiagnostics)}", out bool isEnabled)
				? isEnabled
				: EnableDiagnosticsByDefault;


		[FeatureSwitchDefinition($"{FeatureSwitchPrefix}.{nameof(EnableMauiDiagnostics)}")]
		public static bool EnableMauiDiagnostics =>
			AppContext.TryGetSwitch($"{FeatureSwitchPrefix}.{nameof(EnableMauiDiagnostics)}", out bool isEnabled)
				? isEnabled
				: EnableDiagnostics;

		[FeatureSwitchDefinition($"{FeatureSwitchPrefix}.{nameof(EnableMauiAspire)}")]
		public static bool EnableMauiAspire => AppContext.TryGetSwitch($"{FeatureSwitchPrefix}.{nameof(EnableMauiAspire)}", out bool isEnabled)
				? isEnabled
				: EnableAspireByDefault;

		[FeatureSwitchDefinition($"{FeatureSwitchPrefix}.{nameof(IsMaterial3Enabled)}")]
		public static bool IsMaterial3Enabled =>
			AppContext.TryGetSwitch($"{FeatureSwitchPrefix}.{nameof(IsMaterial3Enabled)}", out bool isEnabled)
				? isEnabled
				: IsMaterial3EnabledByDefault;

		// When true, LabelHandler on Android creates the AppCompat MauiTextView instead of a plain TextView
		[FeatureSwitchDefinition($"{FeatureSwitchPrefix}.{nameof(IsAppCompatLabelEnabled)}")]
		internal static bool IsAppCompatLabelEnabled =>
			AppContext.TryGetSwitch($"{FeatureSwitchPrefix}.{nameof(IsAppCompatLabelEnabled)}", out bool isEnabled)
				? isEnabled
				: IsAppCompatLabelEnabledByDefault;

		[FeatureSwitchDefinition($"{FeatureSwitchPrefix}.{nameof(IsWindowsCollectionView2HandlerEnabled)}")]
		public static bool IsWindowsCollectionView2HandlerEnabled =>
			AppContext.TryGetSwitch($"{FeatureSwitchPrefix}.{nameof(IsWindowsCollectionView2HandlerEnabled)}", out bool isEnabled)
				? isEnabled
				: IsWindowsCollectionView2HandlerEnabledByDefault;

		[FeatureSwitchDefinition($"{FeatureSwitchPrefix}.{nameof(IsiOSShellHandlerEnabled)}")]
		public static bool IsiOSShellHandlerEnabled =>
			AppContext.TryGetSwitch($"{FeatureSwitchPrefix}.{nameof(IsiOSShellHandlerEnabled)}", out bool isEnabled)
				? isEnabled
				: IsiOSShellHandlerEnabledByDefault;

		[FeatureSwitchDefinition($"{FeatureSwitchPrefix}.{nameof(IsHotReloadEnabled)}")]
		internal static bool IsHotReloadEnabled =>
			AppContext.TryGetSwitch($"{FeatureSwitchPrefix}.{nameof(IsHotReloadEnabled)}", out bool isEnabled)
				? isEnabled
				: IsHotReloadEnabledByDefault;

		[FeatureSwitchDefinition($"{FeatureSwitchPrefix}.{nameof(IsIncrementalHotReloadEnabled)}")]
		[FeatureGuard(typeof(RequiresUnreferencedCodeAttribute))]
		[FeatureGuard(typeof(RequiresDynamicCodeAttribute))]
		internal static bool IsIncrementalHotReloadEnabled =>
			AppContext.TryGetSwitch($"{FeatureSwitchPrefix}.{nameof(IsIncrementalHotReloadEnabled)}", out bool isEnabled)
				? isEnabled
				: IsIncrementalHotReloadEnabledByDefault;

		[FeatureSwitchDefinition($"{FeatureSwitchPrefix}.{nameof(UseMauiAndroidSystemBarBackgrounds)}")]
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

#pragma warning restore IL4000

		/// <summary>
		/// Context flyouts on iOS and Android, and context flyout items in the system's text menus of text inputs
		/// (also on Mac Catalyst). When disabled, context flyouts work like before: only on Windows and Mac Catalyst.
		/// </summary>
		[FeatureSwitchDefinition($"{FeatureSwitchPrefix}.{nameof(AreMobileContextFlyoutsEnabled)}")]
		internal static bool AreMobileContextFlyoutsEnabled =>
			AppContext.TryGetSwitch($"{FeatureSwitchPrefix}.{nameof(AreMobileContextFlyoutsEnabled)}", out bool isEnabled)
				? isEnabled
				: AreMobileContextFlyoutsEnabledByDefault;

		[FeatureSwitchDefinition($"{FeatureSwitchPrefix}.{nameof(IsAndroidContextFlyoutKeyTrackingEnabled)}")]
		internal static bool IsAndroidContextFlyoutKeyTrackingEnabled =>
			!AppContext.TryGetSwitch($"{FeatureSwitchPrefix}.{nameof(IsAndroidContextFlyoutKeyTrackingEnabled)}", out bool isEnabled) || isEnabled;

		[FeatureSwitchDefinition($"{FeatureSwitchPrefix}.{nameof(UseLegacyContextFlyoutViewPackaging)}")]
		internal static bool UseLegacyContextFlyoutViewPackaging =>
			AppContext.TryGetSwitch($"{FeatureSwitchPrefix}.{nameof(UseLegacyContextFlyoutViewPackaging)}", out bool isEnabled) && isEnabled;

		[FeatureSwitchDefinition($"{FeatureSwitchPrefix}.{nameof(IsCssEnabled)}")]
		internal static bool IsCssEnabled =>
			AppContext.TryGetSwitch($"{FeatureSwitchPrefix}.{nameof(IsCssEnabled)}", out bool isEnabled)
				? isEnabled
				: IsCssEnabledByDefault;

		/// <summary>
		/// Whether stylesheets use enhanced CSS: <c>@media</c>, <c>@import</c>, custom properties, pseudo-classes, attribute
		/// selectors, units, <c>calc()</c>, <c>!important</c>, shorthands, more properties and a cascade that follows
		/// source order. Off by default, because it changes how existing stylesheets apply.
		/// </summary>
		[FeatureSwitchDefinition($"{FeatureSwitchPrefix}.{nameof(IsEnhancedCssEnabled)}")]
		internal static bool IsEnhancedCssEnabled =>
			AppContext.TryGetSwitch($"{FeatureSwitchPrefix}.{nameof(IsEnhancedCssEnabled)}", out bool isEnabled)
				? isEnabled
				: IsEnhancedCssEnabledByDefault;

		/// <summary>
		/// Whether large images shown by an <see cref="IImage"/> are decoded at the size they are displayed at (iOS and Mac Catalyst).
		/// </summary>
		[FeatureSwitchDefinition($"{FeatureSwitchPrefix}.{nameof(IsImageDownsamplingEnabled)}")]
		internal static bool IsImageDownsamplingEnabled =>
			AppContext.TryGetSwitch($"{FeatureSwitchPrefix}.{nameof(IsImageDownsamplingEnabled)}", out bool isEnabled)
				? isEnabled
				: IsImageDownsamplingEnabledByDefault;

		/// <summary>
		/// On iPhone, wraps overflow NavigationPage controllers to preserve their stacks when opened from More.
		/// Apps that enumerate the native tab controllers can call
		/// <c>AppContext.SetSwitch("Microsoft.Maui.RuntimeFeature.WrapiOSMoreNavigationPageControllers", false)</c>
		/// at startup to keep the NavigationPage controllers directly in the tab list. With that topology,
		/// UIKit can move content into More, which can disrupt the detail stack and MAUI navigation events.
		/// </summary>
		[FeatureSwitchDefinition($"{FeatureSwitchPrefix}.{nameof(WrapiOSMoreNavigationPageControllers)}")]
		internal static bool WrapiOSMoreNavigationPageControllers =>
			!AppContext.TryGetSwitch($"{FeatureSwitchPrefix}.{nameof(WrapiOSMoreNavigationPageControllers)}", out bool isEnabled) || isEnabled;
	}
}
