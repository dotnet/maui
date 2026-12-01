using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Android.Views;
using AndroidX.Core.View;
using PopupMenu = AndroidX.AppCompat.Widget.PopupMenu;
using AView = Android.Views.View;

namespace Microsoft.Maui.Handlers
{
	internal sealed partial class ButtonMenu
	{
		PopupMenu? _popup;
		readonly Dictionary<int, IMenuElement> _items = new();
		readonly List<IDisposable> _images = new();
		bool _disconnected;

		partial void Connect() => _handler.UpdateValue(nameof(IView.Semantics));

		partial void Disconnect()
		{
			_disconnected = true;
			Close();
			_handler.UpdateValue(nameof(IView.Semantics));
		}

		public void Show() => ShowAsync().FireAndForget(_handler);

		async Task ShowAsync()
		{
			if (_disconnected || _popup is not null || _handler.VirtualView is not { IsEnabled: true })
				return;

			var context = _handler.MauiContext ?? throw new InvalidOperationException("A button menu requires a MauiContext.");
			var anchor = (AView)_handler.PlatformView!;
			var popup = new PopupMenu(context.Context!, anchor);
			_popup = popup;
			popup.MenuItemClick += OnMenuItemClick;
			popup.DismissEvent += OnDismiss;
			popup.SetForceShowIcon(true);
			try
			{
				await PopulateAsync(popup.Menu, _menu, popup, context);
				if (_popup == popup && !_disconnected && _handler.VirtualView is { IsEnabled: true })
					popup.Show();
				else if (_popup == popup)
					Close();
			}
			catch
			{
				if (_popup == popup)
					Close();
				throw;
			}
		}

		async Task PopulateAsync(IMenu target, IList<IMenuElement> items, PopupMenu popup, IMauiContext context)
		{
			MenuCompat.SetGroupDividerEnabled(target, true);
			var group = 0;
			foreach (var item in new List<IMenuElement>(items))
			{
				if (_popup != popup)
					return;

				if (item is IMenuFlyoutSeparator)
				{
					group++;
					continue;
				}

				var id = _items.Count + 1;
				_items.Add(id, item);
				var subMenu = item is IMenuFlyoutSubItem ? target.AddSubMenu(group, id, 0, item.Text) : null;
				var nativeItem = subMenu?.Item ?? target.Add(group, id, 0, item.Text)!;
				nativeItem.SetEnabled(item.IsEnabled);

				if (item.Source is { } source)
				{
					var result = await source.GetPlatformImageAsync(context);
					if (_popup != popup)
					{
						result?.Dispose();
						return;
					}

					if (result is not null)
					{
						_images.Add(result);
						nativeItem.SetIcon(result.Value);
					}
				}

				if (subMenu is not null && item is IMenuFlyoutSubItem subItem)
					await PopulateAsync(subMenu, subItem, popup, context);
			}
		}

		void OnMenuItemClick(object? sender, PopupMenu.MenuItemClickEventArgs e)
		{
			if (!_disconnected && _handler.VirtualView is { IsEnabled: true } &&
				e.Item is { } nativeItem && _items.TryGetValue(nativeItem.ItemId, out var item) &&
				item.IsEnabled && item is not IMenuFlyoutSubItem)
			{
				e.Handled = true;
				item.Clicked();
			}
		}

		void OnDismiss(object? sender, PopupMenu.DismissEventArgs e) => Close();

		void Close()
		{
			if (_popup is { } popup)
			{
				_popup = null;
				popup.MenuItemClick -= OnMenuItemClick;
				popup.DismissEvent -= OnDismiss;
				popup.Dismiss();
				popup.Dispose();
			}

			foreach (var image in _images)
				image.Dispose();
			_images.Clear();
			_items.Clear();
		}
	}
}
