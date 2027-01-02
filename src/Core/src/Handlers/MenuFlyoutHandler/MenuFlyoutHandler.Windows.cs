using System.Collections.Generic;
using System.Linq;
using Microsoft.UI.Xaml.Controls;

namespace Microsoft.Maui.Handlers
{
	public partial class MenuFlyoutHandler : ElementHandler<IMenuFlyout, MenuFlyout>, IMenuFlyoutHandler
	{
		bool _populatingItems;

		// Collection mutations can be raised by child HandlerChanged callbacks during disconnect.
		MenuFlyout? ConnectedFlyout => ((IElementHandler)this).PlatformView as MenuFlyout;

		protected override MenuFlyout CreatePlatformElement()
		{
			return new MenuFlyout();
		}

		protected override void DisconnectHandler(MenuFlyout platformView)
		{
			if (VirtualView is not null)
			{
				foreach (var item in VirtualView.ToArray())
				{
					item.Handler?.DisconnectHandler();
				}
			}

			base.DisconnectHandler(platformView);
		}

		public override void SetVirtualView(IElement view)
		{
			if (ButtonMenu.GetPrimaryOwner(view) is null)
			{
				base.SetVirtualView(view);
				Clear();
				foreach (var item in (IMenuFlyout)view)
					Add(item);
				return;
			}

			_populatingItems = true;
			try
			{
				base.SetVirtualView(view);
				PopulateItems((IMenuFlyout)view, PlatformView.Items, MauiContext!);
			}
			finally
			{
				_populatingItems = false;
			}
		}

		internal static void PopulateItems(IList<IMenuElement> items, IList<MenuFlyoutItemBase> nativeItems, IMauiContext context)
		{
			var attached = new List<(IMenuElement Item, IElementHandler Handler)>();
			IMenuElement[] snapshot;
			bool detachedItem;
			bool changed;
			do
			{
				nativeItems.Clear();
				snapshot = items.ToArray();
				changed = false;
				foreach (var item in snapshot)
				{
					var hadHandler = item.Handler is not null;
					var nativeItem = (MenuFlyoutItemBase)item.ToPlatform(context);
					if (!hadHandler && item.Handler is { } handler)
						attached.Add((item, handler));

					// Restart before mapping more items if a callback invalidated the prefix.
					changed = !snapshot.SequenceEqual(items, ReferenceEqualityComparer.Instance);
					if (changed)
						break;

					nativeItems.Add(nativeItem);
					// Native collection callbacks can also invalidate the prefix.
					changed = !snapshot.SequenceEqual(items, ReferenceEqualityComparer.Instance);
					if (changed)
						break;
				}

				detachedItem = false;
				for (var index = attached.Count - 1; index >= 0; index--)
				{
					var (item, handler) = attached[index];
					if (items.Contains(item))
						continue;

					attached.RemoveAt(index);
					if (item.Parent is null && ReferenceEquals(item.Handler, handler))
					{
						handler.DisconnectHandler();
						detachedItem = true;
					}
				}
			}
			while (detachedItem || changed || !snapshot.SequenceEqual(items, ReferenceEqualityComparer.Instance));
		}

		public void Add(IMenuElement view)
		{
			if (!_populatingItems && ConnectedFlyout is { } platformView)
				platformView.Items.Add((MenuFlyoutItemBase)view.ToPlatform(MauiContext!));
		}

		public void Remove(IMenuElement view)
		{
			if (!_populatingItems && ConnectedFlyout is { } platformView &&
				view.Handler?.PlatformView is MenuFlyoutItemBase nativeItem)
			{
				platformView.Items.Remove(nativeItem);
			}
		}

		public void Clear()
		{
			if (!_populatingItems)
				ConnectedFlyout?.Items.Clear();
		}

		public void Insert(int index, IMenuElement view)
		{
			if (!_populatingItems && ConnectedFlyout is { } platformView)
				platformView.Items.Insert(index, (MenuFlyoutItemBase)view.ToPlatform(MauiContext!));
		}
	}
}
