using System;
using UIKit;

namespace Microsoft.Maui.Handlers
{
	[System.Runtime.Versioning.SupportedOSPlatform("ios13.0")]
	public partial class MenuFlyoutSubItemHandler
	{
		string? _contextText;
		bool _contextHasSource;
		bool _contextMenu;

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

		protected override UIMenu CreatePlatformElement()
		{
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

		static void Rebuild()
		{
			// For context flyout support this likely also needs some logic like in MenuFlyoutItemHandler.iOS.cs where
			// it follows one code path for main menus (this existing code), and a different code path for context menus that
			// rebuilds the UIMenu of the context menu.
			// https://github.com/dotnet/maui/issues/9359
			MenuBarHandler.Rebuild();
		}
	}
}
