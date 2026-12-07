#nullable enable
using System;
using System.Runtime.CompilerServices;
using Microsoft.Maui.Platform;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using PlatformView = Microsoft.UI.Xaml.FrameworkElement;

namespace Microsoft.Maui.Handlers;

public partial class ViewHandler
{
	readonly static ConditionalWeakTable<PlatformView, ViewHandler> FocusManagerMapping = new();
	ITextInput? _preservingSelectionLengthFor;

	private protected bool ShouldPreserveTextInputSelectionLength(ITextInput input) =>
		ReferenceEquals(_preservingSelectionLengthFor, input) || HasPendingPropertyUpdateDuringMapping(nameof(ITextInput.SelectionLength));

	private protected void InvalidateTextInputAttachedProperties(object sender)
	{
		if (sender is not TextBox textBox || !ReferenceEquals(PlatformViewWithoutUpdateBarrier, textBox) ||
			VirtualView is not ITextInput input)
			return;

		FlushPendingPropertyUpdatesBeforePlatformViewAccess();
		if (ReferenceEquals(PlatformViewWithoutUpdateBarrier, textBox) && ReferenceEquals(VirtualView, input))
			MauiTextBox.InvalidateAttachedProperties(textBox);
	}

	private protected static void UpdateTextInputSelectionLength(IElementHandler handler, ITextInput input)
	{
		var platformView = handler.PlatformView as TextBox;
		if (platformView is null || !ReferenceEquals(handler.VirtualView, input))
			return;

		if (handler is ViewHandler viewHandler && viewHandler.ApplyPendingTextInputCursorPosition(input) &&
			(!ReferenceEquals(handler.PlatformView, platformView) || !ReferenceEquals(handler.VirtualView, input)))
			return;

		platformView.UpdateSelectionLength(input);
	}

	private protected bool ApplyPendingTextInputCursorPosition(ITextInput input)
	{
		if (!HasPendingPropertyUpdateDuringMapping(nameof(ITextInput.CursorPosition)))
			return false;

		// SelectionLength has been dequeued, but moving the caret can still raise SelectionChanged.
		var previous = _preservingSelectionLengthFor;
		_preservingSelectionLengthFor = input;
		try
		{
			ApplyPendingPropertyUpdateDuringMapping(nameof(ITextInput.CursorPosition));
		}
		finally
		{
			_preservingSelectionLengthFor = previous;
		}

		return true;
	}

	static ViewHandler()
	{
		FocusManager.GotFocus += FocusManager_GotFocus;
		FocusManager.LostFocus += FocusManager_LostFocus;
	}

	partial void ConnectingHandler(PlatformView? platformView)
	{
		if (platformView is not null)
		{
			FocusManagerMapping.Add(platformView, this);
		}
	}

	partial void DisconnectingHandler(PlatformView platformView)
	{
		ControlExtensions.BackgroundImageRequests.Begin(platformView);
		FocusManagerMapping.Remove(platformView);
		UpdateIsFocused(false);
	}

	static partial void MappingFrame(IViewHandler handler, IView view)
	{
		// Both Clip and Shadow depend on the Control size.
		handler.ToPlatform().UpdateClip(view);
		handler.ToPlatform().UpdateShadow(view);
	}

	internal void ReconnectContainer()
	{
		if (PlatformView is null ||
			ContainerView is not WrapperView wrapper ||
			ReferenceEquals(wrapper.Child, PlatformView))
		{
			return;
		}

		wrapper.Child = PlatformView;

		// Reset to a fresh wrapper's state so the mappers (which skip defaults while connecting) stay authoritative.
		wrapper.ClearValue(UIElement.VisibilityProperty);
		wrapper.ClearValue(UIElement.OpacityProperty);
		wrapper.ClearValue(UIElement.RenderTransformProperty);
		wrapper.ClearValue(UIElement.RenderTransformOriginProperty);
		wrapper.ClearValue(UIElement.ProjectionProperty);
		wrapper.Clip = null;

		// Clearing a shadow disposes and recreates it, so only clear one the view no longer has; MapShadow updates a kept one in place.
		if (wrapper.Shadow is not null && VirtualView?.Shadow is null)
		{
			wrapper.Shadow = null;
		}
	}

	public static void MapTranslationX(IViewHandler handler, IView view)
	{
		// When a handler is connected, all properties are initialized using this method. So we can skip other properties.
		handler.ToPlatform().UpdateTransformation(view);
	}

	public static void MapTranslationY(IViewHandler handler, IView view)
	{
		if (view.IsConnectingHandler())
		{
			return;
		}

		handler.ToPlatform().UpdateTransformation(view);
	}

	public static void MapScale(IViewHandler handler, IView view)
	{
		if (view.IsConnectingHandler())
		{
			return;
		}

		handler.ToPlatform().UpdateTransformation(view);
	}

	public static void MapScaleX(IViewHandler handler, IView view)
	{
		if (view.IsConnectingHandler())
		{
			return;
		}

		handler.ToPlatform().UpdateTransformation(view);
	}

	public static void MapScaleY(IViewHandler handler, IView view)
	{
		if (view.IsConnectingHandler())
		{
			return;
		}

		handler.ToPlatform().UpdateTransformation(view);
	}

	public static void MapRotation(IViewHandler handler, IView view)
	{
		if (view.IsConnectingHandler())
		{
			return;
		}

		handler.ToPlatform().UpdateTransformation(view);
	}

	public static void MapRotationX(IViewHandler handler, IView view)
	{
		if (view.IsConnectingHandler())
		{
			return;
		}

		handler.ToPlatform().UpdateTransformation(view);
	}

	public static void MapRotationY(IViewHandler handler, IView view)
	{
		if (view.IsConnectingHandler())
		{
			return;
		}

		handler.ToPlatform().UpdateTransformation(view);
	}

	public static void MapAnchorX(IViewHandler handler, IView view)
	{
		if (view.IsConnectingHandler())
		{
			return;
		}

		handler.ToPlatform().UpdateTransformation(view);
	}

	public static void MapAnchorY(IViewHandler handler, IView view)
	{
		if (view.IsConnectingHandler())
		{
			return;
		}

		handler.ToPlatform().UpdateTransformation(view);
	}

	public static void MapToolbar(IViewHandler handler, IView view)
	{
		if (view is IToolbarElement tb)
		{
			MapToolbar(handler, tb);
		}
	}

	internal static void MapToolbar(IElementHandler handler, IToolbarElement toolbarElement)
	{
		_ = handler.MauiContext ?? throw new InvalidOperationException($"{nameof(handler.MauiContext)} null");

		if (toolbarElement.Toolbar != null)
		{
			var toolBar = toolbarElement.Toolbar.ToPlatform(handler.MauiContext);
			handler.MauiContext.GetNavigationRootManager().SetToolbar(toolBar);
		}
	}

	public static void MapContextFlyout(IViewHandler handler, IView view)
	{
		if (view is IContextFlyoutElement contextFlyoutContainer)
		{
			if (handler.IsConnectingHandler() && contextFlyoutContainer.ContextFlyout is null)
			{
				return;
			}

			MapContextFlyout(handler, contextFlyoutContainer);
		}
	}

	internal static void ShowContextFlyoutWindows(IViewHandler handler, IView view)
	{
		if (handler.VirtualView != view || handler.PlatformView is not PlatformView target)
		{
			throw new InvalidOperationException("The context-flyout target must have a connected handler.");
		}

		if (!target.DispatcherQueue.HasThreadAccess)
		{
			throw new InvalidOperationException("Context flyouts must be presented on the target's UI thread.");
		}

		if (!target.IsLoaded || target.XamlRoot is null ||
			target.Visibility != Microsoft.UI.Xaml.Visibility.Visible || !target.IsHitTestVisible ||
			target is Microsoft.UI.Xaml.Controls.Control { IsEnabled: false } ||
			!view.IsEnabled || view.InputTransparent || view.Visibility != Visibility.Visible)
		{
			throw new InvalidOperationException("The context-flyout target must be loaded, visible, enabled, and accept input.");
		}

		if (view is not IContextFlyoutElement { ContextFlyout: IMenuFlyout { Count: > 0 } flyout })
		{
			throw new InvalidOperationException("A nonempty menu flyout must be attached to the target.");
		}

		if (target.ContextFlyout is not Microsoft.UI.Xaml.Controls.MenuFlyout { Items.Count: > 0 } platformFlyout ||
			!ReferenceEquals(flyout.Handler?.PlatformView, platformFlyout))
		{
			throw new InvalidOperationException("The target must have its menu flyout attached to the native view.");
		}

		if (platformFlyout.IsOpen)
		{
			return;
		}

		platformFlyout.ShowAt(target);
	}

	internal static void MapContextFlyout(IElementHandler handler, IContextFlyoutElement contextFlyoutContainer)
	{
		_ = handler.MauiContext ?? throw new InvalidOperationException($"The handler's {nameof(handler.MauiContext)} cannot be null.");

		if (handler.PlatformView is Microsoft.UI.Xaml.UIElement uiElement)
		{
			if (contextFlyoutContainer.ContextFlyout != null)
			{
				var contextFlyoutHandler = contextFlyoutContainer.ContextFlyout.ToHandler(handler.MauiContext);
				var contextFlyoutPlatformView = contextFlyoutHandler.PlatformView;

				if (contextFlyoutPlatformView is FlyoutBase flyoutBase)
				{
					uiElement.ContextFlyout = flyoutBase;
				}
			}
			else
			{
				uiElement.ClearValue(UIElement.ContextFlyoutProperty);
			}
		}
	}

	internal virtual bool PreventGestureBubbling => false;

	static void FocusManager_GotFocus(object? sender, FocusManagerGotFocusEventArgs e)
	{
		if (e.NewFocusedElement is PlatformView platformView && FocusManagerMapping.TryGetValue(platformView, out ViewHandler? handler))
		{
			handler.UpdateIsFocused(true);
		}
	}

	static void FocusManager_LostFocus(object? sender, FocusManagerLostFocusEventArgs e)
	{
		if (e.OldFocusedElement is PlatformView platformView && FocusManagerMapping.TryGetValue(platformView, out ViewHandler? handler))
		{
			handler.UpdateIsFocused(false);
		}
	}

	private protected void UpdateIsFocused(bool isFocused)
	{
		if (VirtualView is not { } virtualView)
		{
			return;
		}

		bool updateIsFocused = (isFocused && !virtualView.IsFocused) || (!isFocused && virtualView.IsFocused);

		if (updateIsFocused)
		{
			virtualView.IsFocused = isFocused;
		}
	}
}
