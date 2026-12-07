using System;
using System.Collections.Generic;
using UIKit;

namespace Microsoft.Maui.Handlers
{
	internal sealed partial class ButtonMenu
	{
		UIButton? _button;
		UIMenu? _originalMenu;
		bool _originalShowsMenuAsPrimaryAction;

		partial void Connect()
		{
			_ = _handler.MauiContext ?? throw new InvalidOperationException("A button menu requires a MauiContext.");
			var button = (UIButton)_handler.PlatformView!;
			_button = button;
			_originalMenu = button.Menu;
			_originalShowsMenuAsPrimaryAction = button.ShowsMenuAsPrimaryAction;

			// UIKit menus are immutable. Resolve a fresh snapshot on each opening, including bound item state.
			var weakMenu = new WeakReference<IMenuFlyout>(_menu);
			var weakHandler = new WeakReference<IViewHandler>(_handler);
			var deferred = UIDeferredMenuElement.CreateUncached(completion => completion(ResolveElements(weakMenu, weakHandler)));
			button.Menu = UIMenu.Create(children: new UIMenuElement[] { deferred });
			button.ShowsMenuAsPrimaryAction = true;
		}

		internal static UIMenuElement[] ResolveElements(WeakReference<IMenuFlyout> weakMenu, WeakReference<IViewHandler> weakHandler)
		{
			if (!weakMenu.TryGetTarget(out var menu) || !weakHandler.TryGetTarget(out var handler) ||
				handler.VirtualView is not IButton button || !ReferenceEquals(button.Menu, menu) ||
				handler.MauiContext is not { } context)
				return Array.Empty<UIMenuElement>();

			return CreateElements(menu, context, button.IsEnabled, item =>
			{
				if (weakMenu.TryGetTarget(out var currentMenu) && weakHandler.TryGetTarget(out var currentHandler) &&
					currentHandler.VirtualView is IButton { IsEnabled: true } currentButton && ReferenceEquals(currentButton.Menu, currentMenu))
					item.Clicked();
			});
		}

		partial void Disconnect()
		{
			if (_button is not { } button)
				return;

			_button = null;
			button.Menu = _originalMenu;
			button.ShowsMenuAsPrimaryAction = _originalShowsMenuAsPrimaryAction;
			_originalMenu = null;
		}

		internal static UIMenuElement[] CreateElements(IList<IMenuElement> items, IMauiContext context, bool isEnabled, Action<IMenuElement> clicked)
		{
			var weakItems = new WeakReference<IList<IMenuElement>>(items);
			return CreateSnapshot(items, context, isEnabled, item =>
			{
				if (weakItems.TryGetTarget(out var current) && ContainsEnabledItem(current, item))
					clicked(item);
			});
		}

		static bool ContainsEnabledItem(IList<IMenuElement> items, IMenuElement target)
		{
			for (int i = 0; i < items.Count; i++)
			{
				var item = items[i];
				if (item.IsEnabled && (ReferenceEquals(item, target) ||
					item is IMenuFlyoutSubItem submenu && ContainsEnabledItem(submenu, target)))
					return true;
			}
			return false;
		}

		static UIMenuElement[] CreateSnapshot(IList<IMenuElement> items, IMauiContext context, bool isEnabled, Action<IMenuElement> clicked, bool isSubmenu = false)
		{
			var elements = new List<UIMenuElement>();
			var section = new List<UIMenuElement>();
			bool hasSeparator = false;
			// Attaching item handlers can synchronously mutate the virtual menu.
			foreach (var item in new List<IMenuElement>(items))
			{
				if (item is IMenuFlyoutSeparator)
				{
					hasSeparator = true;
					AddSection(elements, section);
					continue;
				}

				var enabled = isEnabled && item.IsEnabled;
				if (item is IMenuFlyoutSubItem subItem && enabled)
				{
					var children = CreateSnapshot(subItem, context, enabled, clicked, isSubmenu: true);
					if (item.IsInContextFlyout() &&
						MenuFlyoutSubItemHandler.AttachPrimaryMenuHandler(subItem, context) is MenuFlyoutSubItemHandler handler)
						section.Add(handler.CreatePrimaryMenuSnapshot(children));
					else
						section.Add(UIMenu.Create(item.Text, item.Source.GetPlatformContextMenuImage(context), UIMenuIdentifier.None, 0, children));
				}
				else
				{
					section.Add(CreateAction(item, context, enabled, clicked));
				}
			}

			// Match context flyout child layout so submenu mappings see the same direct children.
			if (isSubmenu && !hasSeparator)
				return section.ToArray();

			AddSection(elements, section);
			return elements.ToArray();

			static void AddSection(List<UIMenuElement> elements, List<UIMenuElement> section)
			{
				if (section.Count == 0)
					return;

				elements.Add(UIMenu.Create(string.Empty, null, UIMenuIdentifier.None,
					UIMenuOptions.DisplayInline, section.ToArray()));
				section.Clear();
			}

			static UIAction CreateAction(IMenuElement item, IMauiContext context, bool enabled, Action<IMenuElement> clicked)
			{
				UIAction? mapped = null;
				if (item is IMenuFlyoutItem and not IMenuFlyoutSubItem && item.IsInContextFlyout())
				{
					var handler = item.ToHandler(context, required: false);
					if (handler is MenuFlyoutItemHandler actionHandler)
					{
						actionHandler.TryRefreshContextPlatformView();
						actionHandler.PrepareForProgrammaticPresentation();
					}
					mapped = handler?.PlatformView as UIAction;
				}

				// Keep mapped appearance in the snapshot, but not the handler action or its callback.
				var weakItem = new WeakReference<IMenuElement>(item);
				var action = UIAction.Create(mapped?.Title ?? item.Text,
					mapped is null ? item.Source.GetPlatformContextMenuImage(context) : mapped.Image,
					mapped?.Identifier, selected =>
					{
						if ((selected.Attributes & (UIMenuElementAttributes.Disabled | UIMenuElementAttributes.Hidden)) == 0 &&
							enabled && weakItem.TryGetTarget(out var target) && target.IsEnabled)
							clicked(target);
					});
				action.Attributes = (mapped?.Attributes ?? 0) | enabled.ToUIMenuElementAttributes();
				if (mapped is not null)
				{
					action.DiscoverabilityTitle = mapped.DiscoverabilityTitle;
					action.State = mapped.State;
				}
				return action;
			}
		}
	}
}
