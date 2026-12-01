using System;
using System.Collections.Generic;
using UIKit;

namespace Microsoft.Maui.Handlers
{
	[System.Runtime.Versioning.SupportedOSPlatform("ios13.0")]
	public partial class MenuFlyoutSubItemHandler
	{
		string? _contextText;
		bool _contextHasSource;
		bool _contextMenu;
		bool _childrenChanged;

		internal static bool RefreshContextChildren(IList<IMenuElement> elements, IMauiContext context)
		{
			bool changed = false;
			for (int i = 0; i < elements.Count; i++)
			{
				var item = elements[i];
				if (item is IMenuFlyoutSubItem submenu)
				{
					bool descendantChanged = RefreshContextChildren(submenu, context);
					if (item.Handler is MenuFlyoutSubItemHandler handler)
					{
						if (!handler._contextMenu)
						{
							handler.RefreshContextMetadata();
							changed = true;
						}
						else if (handler._childrenChanged || descendantChanged)
						{
							using var contents = submenu.ToPlatformMenu(context);
							handler.PlatformView = handler.PlatformView.GetMenuByReplacingChildren(contents.Children);
							handler._childrenChanged = false;
							changed = true;
						}
					}
				}
				else if (item.Handler is MenuFlyoutItemHandler handler)
				{
					changed |= handler.TryRefreshContextPlatformView();
				}
			}
			return changed;
		}

		internal void RefreshContextMetadata()
		{
			var view = VirtualView;
			bool wasContextMenu = _contextMenu;
			if (!IsInContextFlyout() || (wasContextMenu && view.Source is null && !_contextHasSource &&
				string.Equals(_contextText, view.Text, StringComparison.Ordinal)))
				return;

			// A source can mutate in place. Rebuild the immutable menu at presentation time,
			// without detaching the managed handler.
			var replacement = CreatePlatformElement();
			// A pending menu-bar rebuild may still reference its previous menu.
			using var previous = wasContextMenu ? PlatformView : null;
			PlatformView = replacement;
			_mapper.UpdateProperties(this, view);
		}

		bool IsInContextFlyout()
		{
			IElement? parent = VirtualView.Parent;
			while (parent is not null && parent is not IMenuFlyout)
				parent = parent.Parent;

			return parent is IMenuFlyout;
		}

		internal void RestoreMenuBarPlatformView()
		{
			if (!_contextMenu || IsInContextFlyout())
				return;

			// Creation uses the menu-bar builder and restores cached descendants before composing the new menu.
			PlatformView = CreatePlatformElement();
			_mapper.UpdateProperties(this, VirtualView);
		}

		protected override UIMenu CreatePlatformElement()
		{
			_childrenChanged = false;
			_contextMenu = IsInContextFlyout();
			if (_contextMenu)
			{
				using var contents = VirtualView.ToPlatformMenu(MauiContext!);
				var contextMenu = UIMenu.Create(VirtualView.Text,
					VirtualView.Source.GetPlatformMenuImage(MauiContext!),
					UIMenuIdentifier.None, UIMenuOptions.SingleSelection, contents.Children);
				_contextText = VirtualView.Text;
				_contextHasSource = VirtualView.Source is not null;
				return contextMenu;
			}

			var menuBar = VirtualView.FindParentOfType<IMenuBar>();

			IUIMenuBuilder? uIMenuBuilder = null;
			if (menuBar?.Handler?.PlatformView is IUIMenuBuilder builder)
			{
				uIMenuBuilder = builder;
			}

			var menu =
				VirtualView.ToPlatformMenu(
					VirtualView.Text,
					VirtualView.Source,
					MauiContext!,
					uIMenuBuilder);

			return menu;
		}

		public static void MapIsEnabled(IMenuFlyoutSubItemHandler handler, IMenuFlyoutSubItem view)
		{
			handler?.PlatformView?.UpdateIsEnabled(view);
		}

		public void Add(IMenuElement view)
		{
			Rebuild();
		}

		public void Remove(IMenuElement view)
		{
			Rebuild();
		}

		public void Clear()
		{
			Rebuild();
		}

		public void Insert(int index, IMenuElement view)
		{
			Rebuild();
		}

		void Rebuild()
		{
			if (_contextMenu)
				_childrenChanged = true;
			if (IsInContextFlyout())
				return;

			MenuBarHandler.Rebuild();
		}
	}
}
