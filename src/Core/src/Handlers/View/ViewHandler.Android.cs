using System;
using Android.Text;
using Android.Views;
using AndroidX.Core.View;
using Microsoft.Maui.Platform;
using EditText = Android.Widget.EditText;
using PlatformView = Android.Views.View;

namespace Microsoft.Maui.Handlers
{
	public partial class ViewHandler
	{
		bool _suppressTextInputFeedback;
		bool _applyingPendingMaxLengthBeforeText;
		bool _preservingNativeTextInputSelection;

		private protected bool IsTextInputFeedbackSuppressed => _suppressTextInputFeedback;
		private protected bool HasTextToMapAfterMaxLength =>
			_applyingPendingMaxLengthBeforeText || HasPendingPropertyUpdateDuringMapping(nameof(ITextInput.Text));

		private protected static bool TryUpdateTextInputText(IElementHandler handler, ITextInput input)
		{
			var platformView = handler.PlatformView;
			if (platformView is null || !ReferenceEquals(handler.VirtualView, input))
				return false;

			handler.UpdateValue(nameof(ITextInput.Text));
			return ReferenceEquals(handler.PlatformView, platformView) && ReferenceEquals(handler.VirtualView, input);
		}

		internal static bool TryApplyPendingTextInputMaxLength(IElementHandler handler, ITextInput input)
		{
			if (handler is not ViewHandler viewHandler ||
				!viewHandler.HasPendingPropertyUpdateDuringMapping(nameof(ITextInput.MaxLength)))
				return true;

			// The Text mapper may already have been dequeued when MaxLength trims the old text.
			var previous = viewHandler._applyingPendingMaxLengthBeforeText;
			viewHandler._applyingPendingMaxLengthBeforeText = true;
			try
			{
				viewHandler.ApplyPendingPropertyUpdateDuringMapping(nameof(ITextInput.MaxLength));
			}
			finally
			{
				viewHandler._applyingPendingMaxLengthBeforeText = previous;
			}

			// A custom length mapper can replace or disconnect the view.
			return ReferenceEquals(handler.VirtualView, input);
		}

		private protected static void UpdateTextInputMaxLength(IElementHandler handler, EditText? editText, ITextInput input)
		{
			if (editText is null)
				return;

			if (handler is not ViewHandler viewHandler || !viewHandler.HasTextToMapAfterMaxLength)
			{
				editText.UpdateMaxLength(input.MaxLength);
				return;
			}

			// Trimming old native text must not replace the application's pending Text.
			var previous = viewHandler._suppressTextInputFeedback;
			viewHandler._suppressTextInputFeedback = true;
			try
			{
				editText.UpdateMaxLength(input.MaxLength);
			}
			finally
			{
				viewHandler._suppressTextInputFeedback = previous;
			}
		}

		private protected bool UpdateTextInputFromPlatform(ITextInput input, TextChangedEventArgs args)
		{
			if (_suppressTextInputFeedback)
				return false;

			var previousDirection = DataFlowDirection;
			DataFlowDirection = DataFlowDirection.FromPlatform;
			try
			{
				input.UpdateText(args);
				// Keep the native origin until any deferred text mapping has run.
				if (ReferenceEquals(VirtualView, input))
					FlushPendingPropertyUpdatesBeforePlatformViewAccess();
			}
			finally
			{
				DataFlowDirection = previousDirection;
			}

			return true;
		}

		private protected void UpdateTextInputSelectionFromPlatform(ITextInput input, EditText editText)
		{
			var platformView = PlatformViewWithoutUpdateBarrier;
			if (_preservingNativeTextInputSelection ||
				(!ReferenceEquals(platformView, editText) &&
				 (platformView is not MauiMaterialTextInputLayout layout || !ReferenceEquals(layout.EditText, editText))))
				return;

			var start = editText.SelectionStart;
			var end = editText.SelectionEnd;
			if (start >= 0 && end >= 0 &&
				(DiscardPendingPropertyUpdateFromPlatform(nameof(ITextInput.CursorPosition)) |
				 DiscardPendingPropertyUpdateFromPlatform(nameof(ITextInput.SelectionLength))))
			{
				// A later native selection supersedes queued managed selection, not other queued mappings.
				_preservingNativeTextInputSelection = true;
				try
				{
					FlushPendingPropertyUpdatesBeforePlatformViewAccess();
					if (!IsAttached())
						return;

					var length = editText.Length();
					start = Math.Min(start, length);
					end = Math.Min(end, length);
					if (start != editText.SelectionStart || end != editText.SelectionEnd)
						editText.SetSelection(start, end);
				}
				finally
				{
					_preservingNativeTextInputSelection = false;
				}
			}
			else
			{
				FlushPendingPropertyUpdatesBeforePlatformViewAccess();
			}

			if (!IsAttached())
				return;

			var cursorPosition = editText.GetCursorPosition();
			var selectedTextLength = editText.GetSelectedTextLength();
			if (input.CursorPosition != cursorPosition && !HasPendingPropertyUpdateDuringMapping(nameof(ITextInput.CursorPosition)))
				input.CursorPosition = cursorPosition;

			if (IsAttached() && input.SelectionLength != selectedTextLength &&
				!HasPendingPropertyUpdateDuringMapping(nameof(ITextInput.SelectionLength)))
				input.SelectionLength = selectedTextLength;

			bool IsAttached() =>
				ReferenceEquals(PlatformViewWithoutUpdateBarrier, platformView) && ReferenceEquals(VirtualView, input) &&
				(platformView is not MauiMaterialTextInputLayout currentLayout || ReferenceEquals(currentLayout.EditText, editText));
		}

		partial void ConnectingHandler(PlatformView? platformView)
		{
			if (platformView is not null)
				PlatformFocusTracker.Register(platformView, this);
		}

		partial void DisconnectingHandler(PlatformView platformView)
		{
			PlatformFocusTracker.Unregister(platformView, this);

			if (platformView.IsAlive())
			{
				MauiContextMenu.Remove(platformView);

				if (ViewCompat.GetAccessibilityDelegate(platformView) is MauiAccessibilityDelegateCompat ad)
				{
					ad.Handler = null;
					ViewCompat.SetAccessibilityDelegate(platformView, null);
				}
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
			if (handler.PlatformView == null)
				return;

			AccessibilityDelegateCompat? accessibilityDelegate = null;
			if (handler.PlatformView is View viewPlatform)
				accessibilityDelegate = ViewCompat.GetAccessibilityDelegate(viewPlatform) as MauiAccessibilityDelegateCompat;

			if (handler.PlatformView is not PlatformView platformView)
				return;

			platformView = platformView.GetSemanticPlatformElement();

			var desc = view.Semantics?.Description;
			var hint = view.Semantics?.Hint;

			// We use MauiAccessibilityDelegateCompat to fix the issue of AutomationId breaking accessibility
			// Because AutomationId gets set on the contentDesc we have to clear that out on the accessibility node via
			// the use of our MauiAccessibilityDelegateCompat
			if (!string.IsNullOrWhiteSpace(hint) ||
				!string.IsNullOrWhiteSpace(desc) ||
				!string.IsNullOrWhiteSpace(view.AutomationId))
			{
				if (accessibilityDelegate == null)
				{
					var currentDelegate = ViewCompat.GetAccessibilityDelegate(platformView);
					if (currentDelegate is MauiAccessibilityDelegateCompat)
						currentDelegate = null;

					accessibilityDelegate = new MauiAccessibilityDelegateCompat(currentDelegate)
					{
						Handler = handler
					};

					ViewCompat.SetAccessibilityDelegate(platformView, accessibilityDelegate);
				}

				if (!string.IsNullOrWhiteSpace(hint) ||
					!string.IsNullOrWhiteSpace(desc))
				{
					platformView.ImportantForAccessibility = ImportantForAccessibility.Yes;
				}
			}
			else if (accessibilityDelegate != null)
			{
				ViewCompat.SetAccessibilityDelegate(platformView, null);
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