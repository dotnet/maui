using System.Runtime.CompilerServices;
using AndroidX.Core.View;
using AndroidX.Core.View.Accessibility;
using PlatformView = Android.Views.View;

namespace Microsoft.Maui.Platform
{
	/// <summary>
	/// Applies <see cref="IView"/> semantics to the accessibility node of a handler's platform view.
	/// </summary>
	/// <remarks>
	/// A handler's platform view that has no accessibility delegate gets one stateless instance shared by
	/// all such views, which finds the view's handler in a weak table, so no Java peer is created per view.
	/// A view that already has a delegate, or an inner semantic element such as the text field of a
	/// <c>SearchView</c>, gets its own <see cref="MauiAccessibilityDelegateCompat"/> instead.
	/// </remarks>
	sealed class SemanticAccessibilityDelegate : AccessibilityDelegateCompatWrapper
	{
		static SemanticAccessibilityDelegate? s_instance;

		// Keyed by the handler's own platform view, whose peer the handler keeps alive; the peer of
		// an inner element could be replaced by a new one, which would lose its entry.
		static readonly ConditionalWeakTable<PlatformView, IViewHandler> s_handlers = new();

		SemanticAccessibilityDelegate() : base(null)
		{
		}

		public override void OnInitializeAccessibilityNodeInfo(PlatformView? host, AccessibilityNodeInfoCompat? info)
		{
			base.OnInitializeAccessibilityNodeInfo(host, info);

			if (host is not null && s_handlers.TryGetValue(host, out var handler) && handler.VirtualView is IView view)
				UpdateNodeInfo(host, view, info);
		}

		internal static void UpdateNodeInfo(PlatformView platformView, IView view, AccessibilityNodeInfoCompat? info)
		{
			platformView.UpdateSemanticNodeInfo(view, info);

			if (info is not null && view is IButton { Menu: not null })
				info.SetCanOpenPopup(true);
		}

		internal static void Install(PlatformView host, IViewHandler handler)
		{
			var current = ViewCompat.GetAccessibilityDelegate(host);

			switch (FindInstalled(current))
			{
				case MauiAccessibilityDelegateCompat mauiDelegate:
					mauiDelegate.Handler = handler;
					break;
				case SemanticAccessibilityDelegate:
					s_handlers.AddOrUpdate(host, handler);
					break;
				case null when current is null && ReferenceEquals(host, handler.PlatformView):
					s_handlers.AddOrUpdate(host, handler);
					ViewCompat.SetAccessibilityDelegate(host, s_instance ??= new());
					break;
				default:
					ViewCompat.SetAccessibilityDelegate(host, new MauiAccessibilityDelegateCompat(current) { Handler = handler });
					break;
			}
		}

		internal static void Remove(PlatformView host)
		{
			s_handlers.Remove(host);

			var current = ViewCompat.GetAccessibilityDelegate(host);
			var installed = FindInstalled(current);

			if (installed is MauiAccessibilityDelegateCompat mauiDelegate)
				mauiDelegate.Handler = null;

			// If another delegate, such as a ControlsAccessibilityDelegate, wraps ours, leave it in place;
			// ours no longer changes the node and is reused if semantics are set again.
			if (installed is not null && ReferenceEquals(installed, current))
				ViewCompat.SetAccessibilityDelegate(host, installed.WrappedDelegate);
		}

		static AccessibilityDelegateCompatWrapper? FindInstalled(AccessibilityDelegateCompat? accessibilityDelegate)
		{
			while (accessibilityDelegate is AccessibilityDelegateCompatWrapper wrapper)
			{
				if (wrapper is SemanticAccessibilityDelegate or MauiAccessibilityDelegateCompat)
					return wrapper;

				accessibilityDelegate = wrapper.WrappedDelegate;
			}

			return null;
		}
	}
}
