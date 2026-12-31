using System;
using Android.Views;
using Microsoft.Maui.Platform;
using PlatformView = Android.Views.View;

namespace Microsoft.Maui.Handlers
{
	public partial class ViewHandler
	{
		partial void ConnectingHandler(PlatformView? platformView)
		{
			// An app-supplied view can already be attached when an initial mapper requests focus.
			if (platformView is not null)
			{
				PlatformFocusTracker.StartTracking(platformView, this);
				RememberAttachedForFocusTracking(platformView);
			}
		}

		partial void ConnectedHandler(PlatformView platformView)
		{
			// Custom handlers can also attach their platform view during ConnectHandler.
			RememberAttachedForFocusTracking(platformView);
		}

		void RememberAttachedForFocusTracking(PlatformView platformView)
		{
			if (platformView.IsAttachedToWindow)
			{
				PlatformFocusTracker.Remember(platformView, this);
				PlatformFocusTracker.Observe(platformView);
			}
		}

		internal static void RememberFocusableForFocusTracking(IViewHandler handler)
		{
			if (handler.VirtualView is not null &&
				handler.PlatformView is PlatformView { Focusable: true } platformView)
			{
				PlatformFocusTracker.Remember(platformView, handler);
				PlatformFocusTracker.Observe(platformView);
				PlatformFocusTracker.SubscribeToFocusChangesIfNeeded(platformView);
			}
		}

		internal static void RememberForFocusTracking(IViewHandler handler)
		{
			if (handler.PlatformView is PlatformView platformView)
				PlatformFocusTracker.Remember(platformView, handler);
		}

		partial void DisconnectingHandler(PlatformView platformView)
		{
			PlatformFocusTracker.StopTracking(platformView, this);

			if (platformView.IsAlive())
			{
				MauiContextMenu.Remove(platformView);

				SemanticAccessibilityDelegate.Remove(platformView.GetSemanticPlatformElement());
			}

			if (VirtualView is IToolbarElement te)
			{
				te.Toolbar?.Handler?.DisconnectHandler();
			}

			if (VirtualView is IContextFlyoutElement { ContextFlyout: not null })
			{
				ContextFlyoutManager.Detach(platformView);
			}
		}

		void OnRootViewSet(object? sender, EventArgs e)
		{
			UpdateValue(nameof(IToolbarElement.Toolbar));
		}

		static partial void MappingFrame(IViewHandler handler, IView view)
		{
			handler.ToPlatform().UpdateAnchorX(view);
			handler.ToPlatform().UpdateAnchorY(view);
		}

		public static void MapTranslationX(IViewHandler handler, IView view)
		{
			if (handler.IsConnectingHandler())
			{
				// Mapped through _InitializeBatchedProperties
				return;
			}

			handler.ToPlatform().UpdateTranslationX(view);
		}

		public static void MapTranslationY(IViewHandler handler, IView view)
		{
			if (handler.IsConnectingHandler())
			{
				// Mapped through _InitializeBatchedProperties
				return;
			}

			handler.ToPlatform().UpdateTranslationY(view);
		}

		public static void MapScale(IViewHandler handler, IView view)
		{
			if (handler.IsConnectingHandler())
			{
				// Mapped through _InitializeBatchedProperties
				return;
			}

			handler.ToPlatform().UpdateScale(view);
		}

		public static void MapScaleX(IViewHandler handler, IView view)
		{
			if (handler.IsConnectingHandler())
			{
				// Mapped through _InitializeBatchedProperties
				return;
			}

			handler.ToPlatform().UpdateScaleX(view);
		}

		public static void MapScaleY(IViewHandler handler, IView view)
		{
			if (handler.IsConnectingHandler())
			{
				// Mapped through _InitializeBatchedProperties
				return;
			}

			handler.ToPlatform().UpdateScaleY(view);
		}

		public static void MapRotation(IViewHandler handler, IView view)
		{
			if (handler.IsConnectingHandler())
			{
				// Mapped through _InitializeBatchedProperties
				return;
			}

			handler.ToPlatform().UpdateRotation(view);
		}

		public static void MapRotationX(IViewHandler handler, IView view)
		{
			if (handler.IsConnectingHandler())
			{
				// Mapped through _InitializeBatchedProperties
				return;
			}

			handler.ToPlatform().UpdateRotationX(view);
		}

		public static void MapRotationY(IViewHandler handler, IView view)
		{
			if (handler.IsConnectingHandler())
			{
				// Mapped through _InitializeBatchedProperties
				return;
			}

			handler.ToPlatform().UpdateRotationY(view);
		}

		public static void MapAnchorX(IViewHandler handler, IView view)
		{
			if (handler.IsConnectingHandler())
			{
				// Mapped through _InitializeBatchedProperties
				return;
			}

			handler.ToPlatform().UpdateAnchorX(view);
		}

		public static void MapAnchorY(IViewHandler handler, IView view)
		{
			if (handler.IsConnectingHandler())
			{
				// Mapped through _InitializeBatchedProperties
				return;
			}

			handler.ToPlatform().UpdateAnchorY(view);
		}

		static partial void MappingSemantics(IViewHandler handler, IView view)
		{
			if (handler.PlatformView is not PlatformView platformView)
				return;

			platformView = platformView.GetSemanticPlatformElement();

			var hasDescriptionOrHint =
				!string.IsNullOrWhiteSpace(view.Semantics?.Description) ||
				!string.IsNullOrWhiteSpace(view.Semantics?.Hint);

			// AutomationId is written to the ContentDescription for UI testing, so the delegate is
			// also needed to remove it from the accessibility node.
			var needsAccessibilityDelegate =
				hasDescriptionOrHint ||
				!string.IsNullOrWhiteSpace(view.AutomationId) ||
				view is IButton { Menu: not null };

			// A platform view created for a connecting handler has no delegate yet; skip the
			// ViewCompat lookup when there is nothing to install.
			if (!needsAccessibilityDelegate && handler.IsConnectingHandler())
				return;

			if (needsAccessibilityDelegate)
			{
				SemanticAccessibilityDelegate.Install(platformView, handler);

				if (hasDescriptionOrHint)
					platformView.ImportantForAccessibility = ImportantForAccessibility.Yes;
			}
			else
			{
				SemanticAccessibilityDelegate.Remove(platformView);
			}
		}

		public static void MapToolbar(IViewHandler handler, IView view)
		{
			if (handler.VirtualView is not IToolbarElement te || te.Toolbar == null)
				return;

			MapToolbar(handler, te);
		}

		internal static void MapToolbar(IElementHandler handler, IToolbarElement te)
		{
			if (te.Toolbar == null)
				return;

			var rootManager = handler.MauiContext?.GetNavigationRootManager();
			rootManager?.SetToolbarElement(te);

			var platformView = handler.PlatformView as View;

			_ = handler.MauiContext ?? throw new InvalidOperationException($"{nameof(MauiContext)} should have been set by base class.");

			var appbarLayout =
				platformView?.FindViewById<ViewGroup>(Resource.Id.navigationlayout_appbar) ??
				rootManager?.RootView?.FindViewById<ViewGroup>(Resource.Id.navigationlayout_appbar);

			var nativeToolBar = te.Toolbar?.ToPlatform(handler.MauiContext);

			if (appbarLayout == null || nativeToolBar == null)
			{
				return;
			}

			if (appbarLayout.ChildCount > 0 &&
				appbarLayout.GetChildAt(0) == nativeToolBar)
			{
				return;
			}

			nativeToolBar.RemoveFromParent();
			appbarLayout.AddView(nativeToolBar, 0);
		}

		public static void MapContextFlyout(IViewHandler handler, IView view)
		{
			if (handler.PlatformView is not PlatformView platformView)
				return;

			MauiContextMenu.Remove(platformView);
			if (!RuntimeFeature.AreMobileContextFlyoutsEnabled ||
				view is not IContextFlyoutElement contextFlyoutContainer)
				return;

			if (contextFlyoutContainer.ContextFlyout is null)
			{
				// Views without a context flyout never get a manager, so there is nothing to remove
				if (!handler.IsConnectingHandler())
					ContextFlyoutManager.Detach(platformView);
			}
			else
			{
				ContextFlyoutManager.Attach(handler, platformView);
			}
		}

		internal static void MapSafeAreaEdges(IViewHandler handler, IView view)
		{
			if (handler.IsConnectingHandler())
			{
				return;
			}

			if (handler.MauiContext?.Context is null || handler.PlatformView is not View platformView)
			{
				return;
			}

			// Use our static registry approach to find and reset the appropriate listener
			var listener = MauiWindowInsetListener.FindListenerForView(platformView);

			// Check for specific view group types that handle safe area
			if (handler.PlatformView is ContentViewGroup cvg)
			{
				listener?.ResetAppliedSafeAreas(cvg);
				cvg.MarkSafeAreaEdgeConfigurationChanged();
			}
			else if (handler.PlatformView is LayoutViewGroup lvg)
			{
				listener?.ResetAppliedSafeAreas(lvg);
				lvg.MarkSafeAreaEdgeConfigurationChanged();
			}
			else if (handler.PlatformView is MauiScrollView msv)
			{
				listener?.ResetAppliedSafeAreas(msv);
				msv.MarkSafeAreaEdgeConfigurationChanged();
			}
			else if (handler.PlatformView is MauiContentButton mcb)
			{
				listener?.ResetAppliedSafeAreas(mcb);
				mcb.MarkSafeAreaEdgeConfigurationChanged();
			}

			view.InvalidateMeasure();
		}
	}
}