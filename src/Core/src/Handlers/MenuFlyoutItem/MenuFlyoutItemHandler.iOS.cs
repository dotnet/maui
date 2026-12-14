using System;
using System.Collections.Generic;
using Foundation;
using UIKit;

namespace Microsoft.Maui.Handlers
{
	[System.Runtime.Versioning.SupportedOSPlatform("ios13.0")]
	public partial class MenuFlyoutItemHandler
	{
		internal static Dictionary<int, IMenuElement> menus = new Dictionary<int, IMenuElement>();
		bool _createdContextAction;
		bool _usedForProgrammaticPresentation;
		string? _createdContextTitle;

		internal bool TryRefreshContextPlatformView()
		{
			if (PlatformView is not UICommand || !VirtualView.IsInContextFlyout() ||
				CreatePlatformElement() is not UIAction action)
				return false;

			// A menu-bar rebuild may still be pending. Replace the platform element for this
			// handler without detaching it or mutating the command in the previous menu.
			PlatformView = action;
			_mapper.UpdateProperties(this, VirtualView);
			return true;
		}

		internal void RestoreMenuBarPlatformView()
		{
			// A move back into the menu bar before the next rebuild must restore shortcuts.
			if (!_createdContextAction || PlatformView is not UIAction || VirtualView.IsInContextFlyout() ||
				CreatePlatformElement() is not UICommand command)
				return;

			PlatformView = command;
			_mapper.UpdateProperties(this, VirtualView);
		}

		protected override UIMenuElement CreatePlatformElement()
		{
			_createdContextAction = false;
			_usedForProgrammaticPresentation = false;
			_createdContextTitle = null;
			// https://github.com/dotnet/maui/issues/9332
			// The menu code needs to be converted over to using `UIAction`
			// so that all of this can be the same
			if (VirtualView.IsInContextFlyout())
			{
				var owner = new WeakReference<MenuFlyoutItemHandler>(this);
				UIImage? contextUiImage = VirtualView.Source.GetPlatformContextMenuImage(MauiContext!);

				// Menus are rebuilt every time they're requested, which disconnects this handler, while UIKit can
				// still show (and invoke) a menu it got before. The action keeps working with the item itself.
				var item = new WeakReference<IMenuFlyoutItem>(VirtualView);

				_createdContextTitle = VirtualView.Text ?? string.Empty;
				var uiAction = UIAction.Create(
					title: _createdContextTitle,
					image: contextUiImage,
					identifier: null,
					handler: (_) =>
					{
						if (owner.TryGetTarget(out var handler) &&
							handler._usedForProgrammaticPresentation &&
							((IElementHandler)handler).VirtualView is IMenuFlyoutItem current)
						{
							if (current.IsEnabled)
								current.Clicked();
							return;
						}

						// A menu shown before can outlive changes: MenuItem.Clicked is raised even when disabled
						if (item.TryGetTarget(out var menuItem) && menuItem.IsEnabled)
							menuItem.Clicked();
					});

				_createdContextAction = true;
				return uiAction;
			}

			return VirtualView.CreateMenuItem(MauiContext!);
		}

		public static void MapIsEnabled(IMenuFlyoutItemHandler handler, IMenuFlyoutItem view)
		{
			if (handler.PlatformView is UIAction action && IsInPrimaryOnlyMenu(view))
				action.Attributes = (action.Attributes & ~UIMenuElementAttributes.Disabled) | view.IsEnabled.ToUIMenuElementAttributes();
			else
				handler.PlatformView?.UpdateIsEnabled(view);
		}

		internal static void MapIsDestructive(IMenuFlyoutItemHandler handler, IMenuFlyoutItem view)
		{
			handler.PlatformView?.UpdateIsDestructive(view);
		}

		static bool IsInPrimaryOnlyMenu(IMenuFlyoutItem item)
		{
			for (var parent = item.Parent; parent is not null; parent = parent.Parent)
			{
				if (parent is IMenuFlyout menu)
					return menu.Parent is IButton button && ReferenceEquals(button.Menu, menu) &&
						!ReferenceEquals((button as IContextFlyoutElement)?.ContextFlyout, menu);
			}
			return false;
		}

		public override void SetVirtualView(IElement view)
		{
			// A rebound item reuses its action. Seed the title before the bulk mapper runs.
			if (_usedForProgrammaticPresentation && view is IMenuFlyoutItem item &&
				(IElementHandler)this is { PlatformView: UIAction action, VirtualView: var previous } &&
				!ReferenceEquals(previous, view))
				action.Title = item.Text;
			base.SetVirtualView(view);
		}

		public override void UpdateValue(string property)
		{
			// Initialize before any app Text mapping, without changing its place in mapper initialization.
			if (_usedForProgrammaticPresentation && property == nameof(IMenuElement.Text) && !this.IsConnectingHandler() &&
				(IElementHandler)this is { PlatformView: UIAction action, VirtualView: IMenuFlyoutItem view })
				action.Title = view.Text;
			base.UpdateValue(property);
		}

		internal void PrepareForProgrammaticPresentation()
		{
			if (_usedForProgrammaticPresentation || PlatformView is not UIAction action)
				return;

			_usedForProgrammaticPresentation = true;
			// A pre-materialized action can have stale framework text or a deliberate native title.
			if (action.Title == _createdContextTitle && VirtualView.Text != _createdContextTitle)
				UpdateValue(nameof(IMenuElement.Text));
		}

		public static void MapSource(IMenuFlyoutItemHandler handler, IMenuFlyoutItem view)
		{
			handler.PlatformView?.UpdateImageSource(view, handler.MauiContext);
		}

		internal static void Execute(UICommand uICommand)
		{
			if (uICommand.PropertyList is NSString nsString &&
				Int32.TryParse(nsString.ToString(), out int index))
			{
				menus[index].Clicked();
			}
		}

		internal static void Reset()
		{
			if (!OperatingSystem.IsIOSVersionAtLeast(13))
				return;

			menus.Clear();
		}
	}
}
