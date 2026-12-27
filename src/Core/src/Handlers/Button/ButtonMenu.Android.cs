using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Android.Content;
using Android.Graphics.Drawables;
using Android.Views;
using Android.Widget;
using AndroidX.AppCompat.View.Menu;
using AndroidX.Core.View;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using AView = Android.Views.View;

namespace Microsoft.Maui.Handlers
{
	internal sealed partial class ButtonMenu
	{
		Presentation? _popup;
		CancellationTokenSource? _presentationCancellation;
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
			var popup = new Presentation(this, context.Context!, anchor);
			using var cancellation = new CancellationTokenSource();
			_presentationCancellation = cancellation;
			_popup = popup;
			try
			{
				await PopulateAsync(popup.Menu, _menu, popup, context, cancellation.Token);
				if (_popup == popup && !_disconnected && _handler.VirtualView is { IsEnabled: true })
					popup.Show();
				else if (_popup == popup)
					Close();
			}
			catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
			{
				if (_popup == popup)
					Close();
			}
			catch
			{
				if (_popup == popup)
					Close();
				throw;
			}
			finally
			{
				if (_presentationCancellation == cancellation)
					_presentationCancellation = null;
			}
		}

		async Task PopulateAsync(IMenu target, IList<IMenuElement> items, Presentation popup, IMauiContext context, CancellationToken cancellationToken)
		{
			MenuCompat.SetGroupDividerEnabled(target, true);
			var group = 0;
			foreach (var item in new List<IMenuElement>(items))
			{
				if (_popup != popup)
					return;
				cancellationToken.ThrowIfCancellationRequested();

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
					IImageSourceServiceResult<Drawable>? result = null;
					try
					{
						var provider = context.Services.GetRequiredService<IImageSourceServiceProvider>();
						var service = provider.GetRequiredImageSourceService(source);
						var load = service.GetDrawableAsync(source, context.Context!, cancellationToken);
						try
						{
							result = await load.WaitAsync(cancellationToken);
						}
						catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
						{
							// The provider can finish after the presentation has stopped waiting.
							_ = DisposeAbandonedIconAsync(load, context.CreateLogger<ButtonMenu>());
							throw;
						}
					}
					catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
					{
						throw;
					}
					catch (Exception ex)
					{
						context.CreateLogger<ButtonMenu>()?.LogWarning(ex, "Unable to load button menu item icon.");
					}

					static async Task DisposeAbandonedIconAsync(Task<IImageSourceServiceResult<Drawable>?> load, ILogger? logger)
					{
						try
						{
							using var result = await load;
						}
						catch (OperationCanceledException) when (load.IsCanceled)
						{
							// The provider also canceled; there is no result to dispose.
						}
						catch (Exception ex)
						{
							logger?.LogWarning(ex, "Unable to complete an abandoned button menu item icon load.");
						}
					}

					if (_popup != popup || cancellationToken.IsCancellationRequested)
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
					await PopulateAsync(subMenu, subItem, popup, context, cancellationToken);
			}
		}

		bool TryDispatch(IMenuItem? nativeItem)
		{
			if (!_disconnected && _handler.VirtualView is { IsEnabled: true } &&
				nativeItem is not null && _items.TryGetValue(nativeItem.ItemId, out var item) &&
				item is not IMenuFlyoutSubItem && ContainsEnabledItem(_menu, item))
			{
				item.Clicked();
				return true;
			}

			return false;
		}

		void Close(bool dismiss = true)
		{
			var cancellation = _presentationCancellation;
			_presentationCancellation = null;
			cancellation?.Cancel();

			if (_popup is { } popup)
			{
				_popup = null;
				popup.Close(dismiss);
			}

			foreach (var image in _images)
				image.Dispose();
			_images.Clear();
			_items.Clear();
		}

#pragma warning disable XAOBS001 // PopupMenu's public API cannot distinguish a compact submenu handoff from final dismissal.
		internal sealed class Presentation : Java.Lang.Object, MenuBuilder.ICallback, IMenuPresenterCallback
		{
			readonly ButtonMenu _owner;
			readonly MenuBuilder _menu;
			readonly MenuPopupHelper _popup;
			MenuBuilder? _openSubmenu;

			public Presentation(ButtonMenu owner, Context context, AView anchor)
			{
				_owner = owner;
				_menu = new MenuBuilder(context);
				_menu.SetCallback(this);
				_popup = new MenuPopupHelper(context, _menu, anchor) { Gravity = (int)GravityFlags.NoGravity };
				_popup.SetForceShowIcon(true);
				_popup.SetPresenterCallback(this);
			}

			public IMenu Menu => _menu;
			public bool IsShowing => _popup.IsShowing;
			public ListView? ListView => IsShowing ? _popup.ListView : null;

			public void Show() => _popup.Show();

			public bool OnMenuItemSelected(MenuBuilder? menu, IMenuItem? item) =>
				_owner._popup == this && _owner.TryDispatch(item);

			public void OnMenuModeChange(MenuBuilder? menu)
			{
			}

			public bool OnOpenSubMenu(MenuBuilder? menu)
			{
				_openSubmenu = menu;
				return true;
			}

			public void OnCloseMenu(MenuBuilder? menu, bool allMenusAreClosing)
			{
				// Compact AppCompat popups dismiss the parent window on their way to the submenu.
				if (allMenusAreClosing && _owner._popup == this)
					_owner.Close(dismiss: false);
			}

			public void Close(bool dismiss)
			{
				_menu.SetCallback(null);
				if (dismiss)
				{
					_openSubmenu?.Close();
					_popup.Dismiss();
				}
				_openSubmenu = null;
				_popup.SetPresenterCallback(null);
			}
		}
#pragma warning restore XAOBS001
	}
}
