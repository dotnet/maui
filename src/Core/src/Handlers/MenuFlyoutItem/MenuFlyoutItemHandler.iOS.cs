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
		bool _convertedToContextAction;
		bool _initializingContextAction;

		bool IsInContextFlyout()
		{
			IElement? current = VirtualView;
			while (current != null)
			{
				if (current is Microsoft.Maui.IMenuFlyout)
					return true;
				current = current.Parent;
			}
			return false;
		}

		internal bool TryRefreshContextPlatformView()
		{
			if (PlatformView is not UICommand || !IsInContextFlyout() ||
				CreatePlatformElement() is not UIAction action)
				return false;

			// A menu-bar rebuild may still be pending. Replace the platform element for this
			// handler without detaching it or mutating the command in the previous menu.
			PlatformView = action;
			_convertedToContextAction = true;
			_initializingContextAction = true;
			try
			{
				_mapper.UpdateProperties(this, VirtualView);
			}
			finally
			{
				_initializingContextAction = false;
			}
			return true;
		}

		internal void RestoreMenuBarPlatformView()
		{
			// A move back into the menu bar before the next rebuild must restore shortcuts.
			if (!_convertedToContextAction || PlatformView is not UIAction || IsInContextFlyout() ||
				CreatePlatformElement() is not UICommand command)
				return;

			PlatformView = command;
			_convertedToContextAction = false;
			_mapper.UpdateProperties(this, VirtualView);
		}

		protected override UIMenuElement CreatePlatformElement()
		{
			_convertedToContextAction = false;
			// https://github.com/dotnet/maui/issues/9332
			// The menu code needs to be converted over to using `UIAction`
			// so that all of this can be the same
			if (IsInContextFlyout())
			{
				UIImage? contextUiImage = VirtualView.Source.GetPlatformMenuImage(MauiContext!);
				var owner = new WeakReference<MenuFlyoutItemHandler>(this);

				var uiAction = UIAction.Create(
					title: VirtualView.Text,
					image: contextUiImage,
					identifier: null,
					handler: (_) =>
					{
						if (owner.TryGetTarget(out var handler) &&
							((IElementHandler)handler).VirtualView is IMenuFlyoutItem item)
							item.Clicked();
					});

				return uiAction;
			}

			return VirtualView.CreateMenuItem(MauiContext!);
		}

		public static void MapIsEnabled(IMenuFlyoutItemHandler handler, IMenuFlyoutItem view)
		{
			handler.PlatformView?.UpdateIsEnabled(view);
		}

		internal static void MapContextText(IMenuFlyoutItemHandler handler, IMenuFlyoutItem view)
		{
			// Connection and conversion already initialized this action, possibly with an app's title.
			if (handler.PlatformView is UIAction action && !handler.IsConnectingHandler() &&
				handler is not MenuFlyoutItemHandler { _initializingContextAction: true })
				action.Title = view.Text;
		}

		internal static void MapContextSource(IMenuFlyoutItemHandler handler, IMenuFlyoutItem view)
		{
			var image = view.Source.GetPlatformMenuImage(handler.MauiContext
				?? throw new InvalidOperationException("The menu item handler must have a MauiContext."));
			if (handler.PlatformView is UIAction action)
				action.Image = image;
			else if (handler.PlatformView is UICommand command)
				command.Image = image;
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
