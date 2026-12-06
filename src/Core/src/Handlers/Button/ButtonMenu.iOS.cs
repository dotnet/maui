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
			var deferred = UIDeferredMenuElement.CreateUncached(completion =>
			{
				if (weakMenu.TryGetTarget(out var menu) && weakHandler.TryGetTarget(out var handler) &&
					handler.VirtualView is IButton button && ReferenceEquals(button.Menu, menu) &&
					handler.MauiContext is { } context)
				{
					completion(CreateElements(menu, context, button.IsEnabled, OnClicked));
				}
				else
				{
					completion(Array.Empty<UIMenuElement>());
				}
			});
			button.Menu = UIMenu.Create(children: new UIMenuElement[] { deferred });
			button.ShowsMenuAsPrimaryAction = true;

			void OnClicked(IMenuElement item)
			{
				if (weakMenu.TryGetTarget(out var menu) && weakHandler.TryGetTarget(out var handler) &&
					handler.VirtualView is IButton { IsEnabled: true } button && ReferenceEquals(button.Menu, menu))
				{
					item.Clicked();
				}
			}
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
			var elements = new List<UIMenuElement>();
			var section = new List<UIMenuElement>();
			foreach (var item in items)
			{
				if (item is IMenuFlyoutSeparator)
				{
					AddSection(elements, section);
					continue;
				}

				var enabled = isEnabled && item.IsEnabled;
				var image = item.Source.GetPlatformContextMenuImage(context);
				if (item is IMenuFlyoutSubItem subItem && enabled)
				{
					section.Add(UIMenu.Create(item.Text, image, UIMenuIdentifier.None, 0,
						CreateElements(subItem, context, enabled, clicked)));
				}
				else
				{
					var weakItem = new WeakReference<IMenuElement>(item);
					var action = UIAction.Create(item.Text, image, null, _ =>
					{
						if (enabled && weakItem.TryGetTarget(out var target) && target.IsEnabled)
							clicked(target);
					});
					action.Attributes = enabled.ToUIMenuElementAttributes();
					section.Add(action);
				}
			}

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
		}
	}
}
