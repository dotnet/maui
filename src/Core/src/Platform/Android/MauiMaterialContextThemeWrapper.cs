using System;
using System.Runtime.CompilerServices;
using Android.Content;
using Android.Views;

namespace Microsoft.Maui.Platform;

public class MauiMaterialContextThemeWrapper : ContextThemeWrapper
{
	// Create shares one wrapper per context and Material version between views, instead of a wrapper (and its theme
	// and .NET peer) per view. The wrappers are referenced weakly, so the table doesn't keep them, or the context
	// they wrap, alive once no view uses them. A wrapper's theme keeps the resources of the configuration it was
	// created in (for example day or night colors), so after the context's configuration changes without recreating
	// it, new views get new wrappers, like they did when each view had its own.
	static readonly ConditionalWeakTable<Context, SharedWrappers> s_sharedWrappers = new();

	// IsMaterial3Enabled Flag needed for Control Level theming. App Level theming is handled in MauiAppCompatActivity
	public MauiMaterialContextThemeWrapper(Context context)
		: this(context, GetThemeResourceId(RuntimeFeature.IsMaterial3Enabled))
	{
	}

	MauiMaterialContextThemeWrapper(Context context, int themeResId)
		: base(context, themeResId)
	{
		UseMaterial3 = themeResId == Resource.Style.Maui_Material3_Theme_Base;
	}

	internal bool UseMaterial3 { get; }

	/// <summary>
	/// Gets a wrapper of <paramref name="context"/> that applies the MAUI Material theme, or <paramref name="context"/>
	/// itself when it already is one. Views created with the same context and configuration share one wrapper.
	/// </summary>
	/// <param name="context">The context to wrap.</param>
	/// <returns>The themed context.</returns>
	public static MauiMaterialContextThemeWrapper Create(Context context)
	{
		if (context is MauiMaterialContextThemeWrapper materialContext)
		{
			return materialContext;
		}

		return GetShared(context, RuntimeFeature.IsMaterial3Enabled);
	}

	internal static MauiMaterialContextThemeWrapper Create(Context context, bool useMaterial3)
	{
		if (context is MauiMaterialContextThemeWrapper materialContext)
		{
			if (materialContext.UseMaterial3 == useMaterial3)
			{
				return materialContext;
			}

			context = materialContext.BaseContext ?? context;
		}

		return GetShared(context, useMaterial3);
	}

	static MauiMaterialContextThemeWrapper GetShared(Context context, bool useMaterial3)
	{
		var shared = s_sharedWrappers.GetOrCreateValue(context);
		var configuration = PlatformInterop.GetConfigurationHashCode(context);
		if (shared.Configuration != configuration)
		{
			shared.Configuration = configuration;
			shared.Material2 = null;
			shared.Material3 = null;
		}

		ref var wrapper = ref useMaterial3 ? ref shared.Material3 : ref shared.Material2;
		if (wrapper is not null && wrapper.TryGetTarget(out var existing) && existing.Handle != IntPtr.Zero)
		{
			return existing;
		}

		var created = new MauiMaterialContextThemeWrapper(context, GetThemeResourceId(useMaterial3));
		wrapper = new WeakReference<MauiMaterialContextThemeWrapper>(created);
		return created;
	}

	static int GetThemeResourceId(bool useMaterial3) =>
		useMaterial3 ? Resource.Style.Maui_Material3_Theme_Base : Resource.Style.Maui_MainTheme_Base;

	sealed class SharedWrappers
	{
		public int? Configuration;
		public WeakReference<MauiMaterialContextThemeWrapper>? Material2;
		public WeakReference<MauiMaterialContextThemeWrapper>? Material3;
	}
}
