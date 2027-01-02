using System;
using System.Collections.Generic;
using Foundation;
using Microsoft.Extensions.DependencyInjection;
using ObjCRuntime;
using UIKit;

namespace Microsoft.Maui.Platform
{
	public static class MenuExtensions
	{
		internal static void UpdateIsEnabled(this UIMenuElement uiMenuElement, IMenuBarItem menuBarItem)
		{
			uiMenuElement.UpdateIsEnabled(menuBarItem.IsEnabled);
		}

		internal static void UpdateIsEnabled(this UIMenuElement uiMenuElement, IMenuFlyoutItem menuFlyoutItem)
		{
			uiMenuElement.UpdateMenuElementAttributes(menuFlyoutItem.ToUIMenuElementAttributes());
		}

		internal static void UpdateIsDestructive(this UIMenuElement uiMenuElement, IMenuFlyoutItem menuFlyoutItem)
		{
			// Only the destructive flag changes, so attributes from other mappings are kept
			var destructive = menuFlyoutItem.IsDestructive() ? UIMenuElementAttributes.Destructive : 0;

			if (uiMenuElement is UIAction action)
				action.Attributes = (action.Attributes & ~UIMenuElementAttributes.Destructive) | destructive;

			if (uiMenuElement is UICommand command)
				command.Attributes = (command.Attributes & ~UIMenuElementAttributes.Destructive) | destructive;
		}

		internal static void UpdateImageSource(this UIMenuElement uiMenuElement, IMenuFlyoutItem menuFlyoutItem, IMauiContext? mauiContext)
		{
			if (mauiContext == null)
				return;

			var image = menuFlyoutItem.IsInContextFlyout()
				? menuFlyoutItem.Source.GetPlatformContextMenuImage(mauiContext)
				: menuFlyoutItem.Source.GetPlatformMenuImage(mauiContext);

			if (uiMenuElement is UIAction action)
				action.Image = image;

			if (uiMenuElement is UICommand command)
				command.Image = image;
		}

		internal static void UpdateIsEnabled(this UIMenuElement uiMenuElement, bool isEnabled)
		{
			uiMenuElement.UpdateMenuElementAttributes(isEnabled);
		}

		internal static void UpdateMenuElementAttributes(this UIMenuElement uiMenuElement, bool isEnabled)
		{
			uiMenuElement.UpdateMenuElementAttributes(isEnabled.ToUIMenuElementAttributes());
		}

		static void UpdateMenuElementAttributes(this UIMenuElement uiMenuElement, UIMenuElementAttributes attributes)
		{
			if (uiMenuElement is UIAction action)
				action.Attributes = attributes;

			if (uiMenuElement is UICommand command)
				command.Attributes = attributes;
		}

		internal static UIMenuElementAttributes ToUIMenuElementAttributes(this bool isEnabled)
		{
			return isEnabled ? 0 : UIMenuElementAttributes.Disabled;
		}

		internal static UIMenuElementAttributes ToUIMenuElementAttributes(this IMenuElement menuElement) =>
			menuElement.ToUIMenuElementAttributes(menuElement.IsEnabled);

		internal static UIMenuElementAttributes ToUIMenuElementAttributes(this IMenuElement menuElement, bool isEnabled) =>
			isEnabled.ToUIMenuElementAttributes() |
			(menuElement.IsDestructive() ? UIMenuElementAttributes.Destructive : 0);

		internal static bool IsDestructive(this IMenuElement menuElement) =>
			menuElement is IDestructiveMenuElement { IsDestructive: true };

		internal static UIImage? GetPlatformMenuImage(this IImageSource? imageSource, IMauiContext mauiContext)
		{
			if (imageSource == null)
				return null;

			if (imageSource is IFileImageSource fileImageSource)
				return fileImageSource.GetPlatformImage();

			if (imageSource is IFontImageSource fontImageSource)
			{
				var fontManager = mauiContext.Services.GetRequiredService<IFontManager>();

				// Render at the screen scale. A 1x image is stretched in the menu and is blurry on 2x and 3x screens.
				var scale = mauiContext.GetOptionalPlatformWindow()?.GetDisplayDensity() ?? (float)UIScreen.MainScreen.Scale;
				return fontImageSource.GetPlatformImage(fontManager, scale);
			}

			throw new InvalidOperationException("MenuItems on Catalyst currently only support Font and File Images");
		}

		// Context menus are built while the user is interacting, so an unsupported image source
		// must not crash the app: the item is shown without an icon instead.
		internal static UIImage? GetPlatformContextMenuImage(this IImageSource? imageSource, IMauiContext mauiContext)
		{
			if (imageSource is (IFileImageSource or IFontImageSource) and { IsEmpty: false })
				return imageSource.GetPlatformMenuImage(mauiContext);

			return null;
		}

		internal static bool IsInContextFlyout(this IElement? element)
		{
			var current = element;
			while (current != null)
			{
				if (current is IMenuFlyout)
					return true;
				current = current.Parent;
			}
			return false;
		}

		// Separators are expressed as inline sections, which is how UIKit draws dividers in menus
		[System.Runtime.Versioning.SupportedOSPlatform("ios13.0")]
		internal static UIMenuElement[] ToPlatformContextMenuElements(this IList<IMenuElement> menuElements, IMauiContext mauiContext, bool required = true)
		{
			List<UIMenuElement>? sections = null;
			var current = new List<UIMenuElement>(menuElements.Count);

			for (int i = 0; i < menuElements.Count; i++)
			{
				var item = menuElements[i];

				if (item is IMenuFlyoutSeparator)
				{
					sections ??= new List<UIMenuElement>();
					AddSection(sections, current);
					continue;
				}

				var handler = !required && item is IMenuFlyoutSubItem submenu
					? MenuFlyoutSubItemHandler.AttachPrimaryMenuHandler(submenu, mauiContext)
					: item.ToHandler(mauiContext, required);
				if (handler is not null)
					current.Add((UIMenuElement)handler.PlatformView!);
			}

			if (sections is null)
				return current.ToArray();

			AddSection(sections, current);
			return sections.ToArray();

			static void AddSection(List<UIMenuElement> sections, List<UIMenuElement> items)
			{
				if (items.Count == 0)
					return;

				sections.Add(UIMenu.Create(string.Empty, null, UIMenuIdentifier.None, UIMenuOptions.DisplayInline, items.ToArray()));
				items.Clear();
			}
		}

		[System.Runtime.Versioning.SupportedOSPlatform("ios13.0")]
		public static void SendClicked(this UICommand uICommand)
		{
			MenuFlyoutItemHandler.Execute(uICommand);
		}

		internal static string GetIdentifier(this UIMenu uIMenu)
		{
			return (NSString)uIMenu.PerformSelector(new Selector("identifier"));
		}

		[System.Runtime.Versioning.SupportedOSPlatform("ios13.0")]
		internal static UIMenu ToPlatformMenu(
			this IList<IMenuElement> menuElements,
			IMauiContext mauiContext)
		{
			var platformMenuElements = menuElements.ToPlatformContextMenuElements(mauiContext);

#pragma warning disable CA1416
			var platformMenu = UIMenu.Create(children: platformMenuElements);
#pragma warning restore CA1416

			return platformMenu;
		}

		[System.Runtime.Versioning.SupportedOSPlatform("ios13.0")]
		internal static UIMenu ToPlatformMenu(
			this IList<IMenuElement> menuElements,
			string title,
			IImageSource? imageSource,
			IMauiContext mauiContext,
			IUIMenuBuilder? uIMenuBuilder)
		{
			if (String.IsNullOrWhiteSpace(title))
				throw new ArgumentNullException(nameof(title), $"{menuElements} requires title text.");

			uIMenuBuilder = uIMenuBuilder ??
				MauiUIApplicationDelegate.Current.MenuBuilder!;

			UIMenu? platformMenu = null;
			UIImage? uiImage = imageSource.GetPlatformMenuImage(mauiContext);

			// You can't have two menus at the same level with the same title
			// This locates an existing menu and then will just merge the users
			// menu into it
			if (Enum.TryParse(typeof(UIMenuIdentifier), title, out object? result))
			{
				if (result != null)
				{
					platformMenu =
						uIMenuBuilder.GetMenu(((UIMenuIdentifier)result).GetConstant() ?? string.Empty);
				}
			}

			UIMenuElement[] platformMenuElements = new UIMenuElement[menuElements.Count];

			for (int i = 0; i < menuElements.Count; i++)
			{
				var item = menuElements[i];
				var handler = item.ToHandler(mauiContext);
				if (handler is MenuFlyoutItemHandler itemHandler)
					itemHandler.RestoreMenuBarPlatformView();
				else if (handler is MenuFlyoutSubItemHandler submenuHandler)
					submenuHandler.RestoreMenuBarPlatformView();
				platformMenuElements[i] = (UIMenuElement)handler.PlatformView!;
			}

			// This means we are merging into an existing menu
			if (platformMenu != null)
			{
				if (platformMenuElements.Length > 0)
				{
					var menuContainer =
						UIMenu.Create(String.Empty,
							uiImage,
							UIMenuIdentifier.None,
							UIMenuOptions.DisplayInline,
							platformMenuElements);

					uIMenuBuilder.InsertChildMenuAtStart(menuContainer, platformMenu.GetIdentifier());
				}
			}
			else
			{
#pragma warning disable CA1416 // TOOO: UIMenuOptions.SingleSelection is only supported on: 'ios' 15.0 and later, 'tvos' 15.0 and later.
				// This means we are creating our own new menu/submenu
				platformMenu =
					UIMenu.Create(title, uiImage, UIMenuIdentifier.None,
						UIMenuOptions.SingleSelection, platformMenuElements);
#pragma warning restore CA1416
			}

			return platformMenu;
		}
	}
}
