using System;
using Microsoft.Extensions.Logging;
using UIKit;

namespace Microsoft.Maui.Handlers;

public partial class PickerHandler
{
	PickerMenuButton? _menuButton;
	int _menuVersion;
	int _menuPresentation;
	bool _isMenuOpen;

	public static void MapPresentationMode(IPickerHandler handler, IPicker picker)
	{
		if (handler is not PickerHandler pickerHandler)
			return;

		pickerHandler.RemoveMenuButton(handler.PlatformView);
		handler.PlatformView.ResignFirstResponder();
#if MACCATALYST
		pickerHandler.DismissPicker();
#endif
		if (picker.PresentationMode == PickerPresentationMode.Menu)
		{
			// Retain MauiPicker's text styling and handler contract; the button owns menu interaction.
			var button = new PickerMenuButton(pickerHandler)
			{
				Frame = handler.PlatformView.Bounds,
				AutoresizingMask = UIViewAutoresizing.FlexibleWidth | UIViewAutoresizing.FlexibleHeight,
				ShowsMenuAsPrimaryAction = true,
				Enabled = picker.IsEnabled,
				AccessibilityIdentifier = handler.PlatformView.AccessibilityIdentifier
			};
			pickerHandler._menuButton = button;
			handler.PlatformView.IsAccessibilityElement = false;
			handler.PlatformView.AddSubview(button);
			pickerHandler.UpdateMenu();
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
			_menuButton?.PerformPrimaryAction();
			return true;
		}

		MauiContext?.CreateLogger<PickerHandler>()?.LogWarning(
			"Opening a Picker menu programmatically requires iOS or Mac Catalyst 17.4 or later. The menu can still be opened by the user.");
		return false;
	}

	void DismissMenu()
	{
		_menuPresentation++;
		_isMenuOpen = false;
		_menuButton?.ContextMenuInteraction?.DismissMenu();
	}

	void RemoveMenuButton(MauiPicker platformView)
	{
		_menuVersion++;
		if (_menuButton is not { } button)
			return;

		_menuButton = null;
		_isMenuOpen = false;
		button.ContextMenuInteraction?.DismissMenu();
		button.Menu = null;
		button.RemoveFromSuperview();
		button.Dispose();
		platformView.IsAccessibilityElement = true;
		if (VirtualView is { } picker)
		{
			picker.IsFocused = false;
			if (_menuButton is null && VirtualView == picker)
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
				if (weakHandler.TryGetTarget(out var handler) && handler._menuVersion == version &&
					handler.VirtualView is { IsEnabled: true } view && index < view.GetCount())
					view.SelectedIndex = index;
			});
			action.State = i == picker.SelectedIndex ? UIMenuElementState.On : UIMenuElementState.Off;
			actions[i] = action;
		}

		SetNativeMenu(button, UIMenu.Create(actions));
		button.Enabled = picker.IsEnabled && actions.Length > 0;
		UpdateMenuAccessibility();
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

	sealed class PickerMenuButton : UIButton
	{
		readonly WeakReference<PickerHandler> _handler;

		internal PickerMenuButton(PickerHandler handler) =>
			_handler = new(handler);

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
			{
				int presentation = ++handler._menuPresentation;
				handler._isMenuOpen = false;
				picker.IsFocused = false;
				if (handler._menuButton == this && handler._menuPresentation == presentation && handler.VirtualView == picker)
					picker.IsOpen = false;
			}
		}
	}
}
