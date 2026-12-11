using System;
using CoreGraphics;
using Microsoft.Extensions.Logging;
using UIKit;

namespace Microsoft.Maui.Handlers;

public partial class PickerHandler
{
	const string IsInAccessibleTreeKey = "IsInAccessibleTree";

	PickerMenuButton? _menuButton;
	int _menuVersion;
	int _menuPresentation;
	bool _isMenuOpen;
	bool _openMenuOnAttachment;
	bool _fieldAccessibilityMembership;

	public static void MapPresentationMode(IPickerHandler handler, IPicker picker)
	{
		if (handler is not PickerHandler pickerHandler || ((IElementHandler)handler).PlatformView is not MauiPicker platformView)
			return;

		var mode = picker.PresentationMode;
		bool IsCurrent() => ReferenceEquals(((IElementHandler)handler).PlatformView, platformView) &&
			ReferenceEquals(((IElementHandler)handler).VirtualView, picker) &&
			picker.PresentationMode == mode && pickerHandler._menuButton is null;

		pickerHandler.RemoveMenuButton(platformView);
		if (!IsCurrent())
			return;

		platformView.ResignFirstResponder();
		if (!IsCurrent())
			return;
#if MACCATALYST
		pickerHandler.DismissPicker();
		if (!IsCurrent())
			return;
#endif
		if (mode == PickerPresentationMode.Menu)
		{
			// Retain MauiPicker's text styling and handler contract; the button owns menu interaction.
			var button = new PickerMenuButton(pickerHandler)
			{
				Frame = platformView.Bounds,
				AutoresizingMask = UIViewAutoresizing.FlexibleWidth | UIViewAutoresizing.FlexibleHeight,
				ShowsMenuAsPrimaryAction = true,
				Enabled = picker.IsEnabled,
				AccessibilityIdentifier = platformView.AccessibilityIdentifier
			};
			pickerHandler._menuButton = button;
			MauiPickerProxy.AttachMenuEditingGuard(platformView);
			pickerHandler._fieldAccessibilityMembership = platformView.IsAccessibilityElement;
			platformView.IsAccessibilityElement = false;
			platformView.AddSubview(button);
			pickerHandler.UpdateMenu();
			pickerHandler.UpdateValue(IsInAccessibleTreeKey);
		}
	}

	internal static void MapMenuIsInAccessibleTree(IPickerHandler handler, IPicker picker)
	{
		if (((IElementHandler)handler).PlatformView is not MauiPicker field)
			return;

		if (handler is not PickerHandler { _menuButton: { } button } pickerHandler)
		{
			DefaultMapper.UpdateChainedProperty(IsInAccessibleTreeKey, handler, picker);
			return;
		}

		// Transfer the inherited mapping to the interactive button, not its containing field.
		field.IsAccessibilityElement = true;
		DefaultMapper.UpdateChainedProperty(IsInAccessibleTreeKey, handler, picker);
		if (pickerHandler._menuButton == button && ((IElementHandler)handler).PlatformView == field)
		{
			button.IsAccessibilityElement = field.IsAccessibilityElement;
			pickerHandler._fieldAccessibilityMembership = field.IsAccessibilityElement;
			field.IsAccessibilityElement = false;
		}
	}

	internal static void MapMenuIsEnabled(IPickerHandler handler, IPicker picker)
	{
		DefaultMapper.UpdateChainedProperty(nameof(IView.IsEnabled), handler, picker);
		if (handler is PickerHandler { _menuButton: { } button } pickerHandler)
		{
			button.Enabled = picker.IsEnabled && picker.GetCount() > 0;
			if (!picker.IsEnabled)
				pickerHandler.DismissMenu();
		}
	}

	internal static void MapMenuSemantics(IPickerHandler handler, IPicker picker)
	{
		DefaultMapper.UpdateChainedProperty(nameof(IView.Semantics), handler, picker);
		if (handler is PickerHandler pickerHandler)
			pickerHandler.UpdateMenuAccessibility();
	}

	internal static void MapMenuAutomationId(IPickerHandler handler, IPicker picker)
	{
		DefaultMapper.UpdateChainedProperty(nameof(IView.AutomationId), handler, picker);
		if (handler is PickerHandler pickerHandler)
			pickerHandler.UpdateMenuAccessibility();
	}

	internal static void MapFocus(IPickerHandler handler, IPicker picker, object? args)
	{
		if (handler is PickerHandler { _menuButton: { } button } pickerHandler)
		{
			bool opened = button.Enabled && pickerHandler.TryOpenMenu();
			if (args is FocusRequest request)
				request.TrySetResult(opened);
			return;
		}

		DefaultCommandMapper.Chained?.Invoke(handler, picker, nameof(IPicker.Focus), args);
	}

	bool TryOpenMenu()
	{
		if (_isMenuOpen)
			return true;

		if (OperatingSystem.IsIOSVersionAtLeast(17, 4) || OperatingSystem.IsMacCatalystVersionAtLeast(17, 4))
		{
			if (_menuButton is not { } button)
				return false;

			_openMenuOnAttachment = button.Window is null;
			if (!_openMenuOnAttachment)
				button.PerformPrimaryAction();
			return true;
		}

		MauiContext?.CreateLogger<PickerHandler>()?.LogWarning(
			"Opening a Picker menu programmatically requires iOS or Mac Catalyst 17.4 or later. The menu can still be opened by the user.");
		return false;
	}

	void DismissMenu()
	{
		bool wasPending = _openMenuOnAttachment;
		_openMenuOnAttachment = false;
		int presentation = ++_menuPresentation;
		_isMenuOpen = false;
		var button = _menuButton;
		button?.ContextMenuInteraction?.DismissMenu();
#if MACCATALYST
		if (_menuPresentation == presentation && _menuButton == button && button is { Held: true } &&
			((IElementHandler)this).VirtualView is IPicker picker)
		{
			// Catalyst may not end a menu synchronously when dismissed during WillDisplayMenu.
			// Detaching the menu ends the native presentation without replacing its anchor.
			int menuVersion = _menuVersion;
			var menu = button.Menu;
			button.Menu = null;
			if (_menuVersion == menuVersion && _menuButton == button)
				button.Menu = menu;
			if (_menuPresentation == presentation && _menuButton == button && ((IElementHandler)this).VirtualView == picker)
				PublishMenuClosed(button, picker);
		}
#endif
		if (wasPending && ((IElementHandler)this).VirtualView is IPicker { IsOpen: true } pendingPicker)
			pendingPicker.IsOpen = false;
	}

	void PublishMenuClosed(PickerMenuButton button, IPicker picker)
	{
		int presentation = ++_menuPresentation;
		_isMenuOpen = false;
		picker.IsFocused = false;
		if (_menuButton == button && _menuPresentation == presentation && VirtualView == picker)
			picker.IsOpen = false;
	}

	void RemoveMenuButton(MauiPicker platformView)
	{
		_openMenuOnAttachment = false;
		_menuVersion++;
		if (_menuButton is not { } button)
			return;

		_menuButton = null;
		_isMenuOpen = false;
		button.ContextMenuInteraction?.DismissMenu();
		button.Menu = null;
		button.RemoveFromSuperview();
		button.Dispose();
		MauiPickerProxy.DetachMenuEditingGuard(platformView);
		platformView.IsAccessibilityElement = _fieldAccessibilityMembership;
		if (((IElementHandler)this).VirtualView is IPicker picker)
		{
			picker.IsFocused = false;
			if (_menuButton is null && ((IElementHandler)this).VirtualView == picker)
				picker.IsOpen = false;
		}
	}

	void UpdateMenu()
	{
		if (_menuButton is not { } button || VirtualView is not { } picker)
			return;

		_menuVersion++;
		int version = _menuVersion;
		var weakHandler = new WeakReference<PickerHandler>(this);
		var actions = new UIMenuElement[picker.GetCount()];
		for (int i = 0; i < actions.Length; i++)
		{
			int index = i;
			var action = UIAction.Create(picker.GetItem(i) ?? string.Empty, null, null, _ =>
			{
				if (weakHandler.TryGetTarget(out var handler) && handler._menuVersion == version)
					handler.SelectMenuItem(index);
			});
			action.State = i == picker.SelectedIndex ? UIMenuElementState.On : UIMenuElementState.Off;
			actions[i] = action;
		}

		SetNativeMenu(button, UIMenu.Create(actions));
		button.Enabled = picker.IsEnabled && actions.Length > 0;
		UpdateMenuAccessibility();
	}

	internal void SelectMenuItem(int index)
	{
		if (VirtualView is { IsEnabled: true } picker && index >= 0 && index < picker.GetCount())
			picker.SelectMenuItem(index);
	}

	void SetNativeMenu(PickerMenuButton button, UIMenu menu)
	{
		button.Menu = menu;
		if (_isMenuOpen)
			button.ContextMenuInteraction?.UpdateVisibleMenu(_ => menu);
	}

	void UpdateMenuAccessibility()
	{
		if (_menuButton is not { } button || VirtualView is not { } picker)
			return;

		button.AccessibilityLabel = PlatformView.AccessibilityLabel ?? picker.Title;
		button.AccessibilityHint = PlatformView.AccessibilityHint;
		button.AccessibilityValue = picker.SelectedIndex >= 0 ? picker.GetItem(picker.SelectedIndex) : null;
		button.AccessibilityIdentifier = PlatformView.AccessibilityIdentifier;
		button.AccessibilityTraits = (button.AccessibilityTraits & ~UIAccessibilityTrait.Header) |
			(PlatformView.AccessibilityTraits & UIAccessibilityTrait.Header);
	}

	UIButton? GetMenuFieldClearButton()
	{
		if (VirtualView is not { IsEnabled: true } picker || !picker.ShouldShowClearButton() ||
			PlatformView is not { } field)
			return null;

		if (_emptySelectionClearButton is { } fallback && field.RightView == fallback)
			return fallback;

		return field.ClearButtonMode == UITextFieldViewMode.Always
			? field.ValueForKey(ClearButtonKey) as UIButton
			: null;
	}

	sealed class PickerMenuButton : UIButton
	{
		readonly WeakReference<PickerHandler> _handler;

		internal PickerMenuButton(PickerHandler handler) =>
			_handler = new(handler);

		public override bool PointInside(CGPoint point, UIEvent? uievent)
		{
			// Leave the clear target to UIKit; the menu overlay handles the rest of the field.
			if (_handler.TryGetTarget(out var handler) &&
				handler.GetMenuFieldClearButton() is { Hidden: false, UserInteractionEnabled: true, Window: not null } clearButton &&
				clearButton.PointInside(ConvertPointToView(point, clearButton), uievent))
			{
				return false;
			}

			return base.PointInside(point, uievent);
		}

		public override void MovedToWindow()
		{
			base.MovedToWindow();
			if (Window is null || !_handler.TryGetTarget(out var handler) ||
				handler._menuButton != this || !handler._openMenuOnAttachment)
				return;

			// Let UIKit finish attaching the button before asking it to present.
			var weakButton = new WeakReference<PickerMenuButton>(this);
			BeginInvokeOnMainThread(() =>
			{
				if (!weakButton.TryGetTarget(out var button) || !button._handler.TryGetTarget(out var handler) ||
					handler._menuButton != button || !handler._openMenuOnAttachment || button.Window is null)
					return;

				handler._openMenuOnAttachment = false;
				if (button.Enabled)
					handler.TryOpenMenu();
				else if (((IElementHandler)handler).VirtualView is IPicker picker)
					picker.IsOpen = false;
			});
		}

		public override void WillDisplayMenu(UIContextMenuInteraction interaction, UIContextMenuConfiguration configuration, IUIContextMenuInteractionAnimating? animator)
		{
			base.WillDisplayMenu(interaction, configuration, animator);
			if (!_handler.TryGetTarget(out var handler) || handler._menuButton != this || handler.VirtualView is null)
				return;

			int presentation = ++handler._menuPresentation;
			handler._isMenuOpen = true;
			if (animator is null)
				OnPresented();
			else
				animator.AddCompletion(OnPresented);

			void OnPresented()
			{
				if (_handler.TryGetTarget(out var handler) && handler._menuButton == this &&
					handler._menuPresentation == presentation && handler.VirtualView is { } picker)
				{
					picker.IsFocused = true;
					if (handler._menuButton == this && handler._menuPresentation == presentation && handler.VirtualView == picker)
						picker.IsOpen = true;
				}
			}
		}

		public override void WillEnd(UIContextMenuInteraction interaction, UIContextMenuConfiguration configuration, IUIContextMenuInteractionAnimating? animator)
		{
			base.WillEnd(interaction, configuration, animator);
			if (_handler.TryGetTarget(out var handler) && handler._menuButton == this && handler.VirtualView is { } picker)
				handler.PublishMenuClosed(this, picker);
		}
	}
}
