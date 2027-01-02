using System;
using System.Collections.Generic;
using UIKit;

namespace Microsoft.Maui.Handlers
{
	[System.Runtime.Versioning.SupportedOSPlatform("ios13.0")]
	public partial class MenuFlyoutSubItemHandler
	{
		[ThreadStatic]
		static IMenuFlyoutSubItem? s_attachingPrimarySubmenu;

		string? _contextText;
		bool _contextHasSource;
		bool _contextMenu;
		bool _childrenChanged;
		WeakReference<IMenuFlyoutSubItem>? _contextChildrenSource;
		UIMenuElement[]? _primaryMenuChildren;

		internal static IElementHandler? AttachPrimaryMenuHandler(IMenuFlyoutSubItem submenu, IMauiContext context)
		{
			// Initial activation also builds a context platform element. Leave fallback actions
			// to the primary snapshot, rather than requiring native handlers for those items.
			var previous = s_attachingPrimarySubmenu;
			s_attachingPrimarySubmenu = submenu;
			try
			{
				return submenu.ToHandler(context, required: false);
			}
			finally
			{
				s_attachingPrimarySubmenu = previous;
			}
		}

		internal UIMenu CreatePrimaryMenuSnapshot(UIMenuElement[] children)
		{
			// Run the registered platform factory with guarded primary actions as its base children.
			var previousChildren = _primaryMenuChildren;
			UIMenu snapshot;
			_primaryMenuChildren = children;
			try
			{
				snapshot = CreatePlatformElement();
			}
			finally
			{
				_primaryMenuChildren = previousChildren;
			}

			var original = PlatformView;
			PlatformView = snapshot;
			try
			{
				_mapper.UpdateProperties(this, VirtualView);
			}
			finally
			{
				if (ReferenceEquals(PlatformView, snapshot))
					PlatformView = original;
			}
			return snapshot;
		}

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
						if (handler.RefreshContextMetadata())
						{
							changed = true;
						}
						else if (handler._childrenChanged || descendantChanged ||
							(handler._contextMenu && !handler.HasContextChildrenFrom(submenu)))
						{
							handler.RefreshContextMenuChildren(submenu, context);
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

		void RefreshContextMenuChildren(IMenuFlyoutSubItem submenu, IMauiContext context)
		{
			// A derived handler can add, wrap, or reorder native children in its factory.
			if (GetType() != typeof(MenuFlyoutSubItemHandler))
			{
				// Unlike the default factory, an override may retain and reuse its previous menu.
				RecreateContextPlatformView(disposePrevious: false);
				return;
			}

			using var contents = submenu.ToPlatformMenu(context);
			PlatformView = PlatformView.GetMenuByReplacingChildren(contents.Children);
			_childrenChanged = false;
			SetContextChildrenSource(submenu);
			_mapper.UpdateProperties(this, VirtualView);
		}

		bool HasContextChildrenFrom(IMenuFlyoutSubItem submenu) =>
			_contextChildrenSource is not null &&
			_contextChildrenSource.TryGetTarget(out var source) &&
			ReferenceEquals(source, submenu);

		void SetContextChildrenSource(IMenuFlyoutSubItem submenu)
		{
			// Handler rebinding can change the submenu without a collection command.
			if (_contextChildrenSource is null)
				_contextChildrenSource = new(submenu);
			else
				_contextChildrenSource.SetTarget(submenu);
		}

		internal bool RefreshContextMetadata()
		{
			var view = VirtualView;
			bool wasContextMenu = _contextMenu;
			if (!IsInContextFlyout() || (wasContextMenu && view.Source is null && !_contextHasSource &&
				string.Equals(_contextText, view.Text, StringComparison.Ordinal)))
				return false;

			// A source can mutate in place. Rebuild the immutable menu at presentation time,
			// without detaching the managed handler.
			// A pending menu-bar rebuild may still reference its previous menu.
			RecreateContextPlatformView(disposePrevious: wasContextMenu);
			return true;
		}

		void RecreateContextPlatformView(bool disposePrevious)
		{
			var replacement = CreatePlatformElement();
			using var previous = disposePrevious && !ReferenceEquals(PlatformView, replacement) ? PlatformView : null;
			PlatformView = replacement;
			_mapper.UpdateProperties(this, VirtualView);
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
			if (_primaryMenuChildren is { } primaryChildren)
				return UIMenu.Create(VirtualView.Text ?? string.Empty,
					VirtualView.Source.GetPlatformContextMenuImage(MauiContext!),
					UIMenuIdentifier.None, 0, primaryChildren);

			_childrenChanged = false;
			_contextMenu = IsInContextFlyout();
			if (_contextMenu)
			{
				var children = VirtualView.ToPlatformContextMenuElements(MauiContext!,
					required: !ReferenceEquals(VirtualView, s_attachingPrimarySubmenu));
				var contextMenu = UIMenu.Create(VirtualView.Text ?? string.Empty,
					VirtualView.Source.GetPlatformContextMenuImage(MauiContext!),
					UIMenuIdentifier.None, 0, children);
				_contextText = VirtualView.Text;
				_contextHasSource = VirtualView.Source is not null;
				SetContextChildrenSource(VirtualView);
				return contextMenu;
			}

			_contextChildrenSource = null;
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
