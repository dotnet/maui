using System;
using System.Collections.Generic;
using UIKit;

namespace Microsoft.Maui.Controls.Platform
{
	internal static class TabBarDisplayModeExtensions
	{
		internal static bool UsesLegacyMoreNavigation(this UITabBarController controller, ShellItem? item) =>
			item is null || Shell.GetEffectiveTabBarDisplayMode(item) == TabBarDisplayMode.Default
			|| (!System.OperatingSystem.IsIOSVersionAtLeast(18) && !System.OperatingSystem.IsMacCatalystVersionAtLeast(18))
			|| controller.TraitCollection.HorizontalSizeClass != UIUserInterfaceSizeClass.Regular;

		internal static void UpdateTabBarDisplayMode(this UITabBarController controller, TabBarDisplayMode mode,
			Microsoft.Maui.Platform.TabBarControllerDisplayMode state)
		{
			if (!System.OperatingSystem.IsIOSVersionAtLeast(18) && !System.OperatingSystem.IsMacCatalystVersionAtLeast(18))
				return;

			state.Update(controller, mode switch
			{
				TabBarDisplayMode.Default => null,
				TabBarDisplayMode.TabBar => UITabBarControllerMode.TabBar,
				_ => UITabBarControllerMode.TabSidebar
			}, mode == TabBarDisplayMode.Sidebar);
		}

		internal static bool UsesMoreNavigationForStack(this UITabBarController controller, UINavigationController section,
			ShellSection? shellSection, bool isMoreTabIndex, UIViewController? root)
		{
			var pages = shellSection?.Stack;
			if (pages is not null)
			{
				// A new push may already be in Shell's stack but not yet in a native controller.
				for (int i = pages.Count - 1; i > 0; i--)
				{
					if (pages[i]?.Handler is not IPlatformViewHandler { ViewController.NavigationController: { } owner })
						continue;

					if (owner == section)
						return false;
					if (owner == controller.MoreNavigationController)
						return true;
				}
			}

			// A managed pop may have removed every detail before asking UIKit to pop.
			if (shellSection?.IsManagedPopPending == true && root?.NavigationController is { } pendingOwner)
			{
				if (pendingOwner == section)
					return false;
				if (pendingOwner == controller.MoreNavigationController)
					return true;
			}

			return isMoreTabIndex
				? controller.UsesLegacyMoreNavigation(shellSection?.Parent as ShellItem)
				: root?.NavigationController is { } rootOwner && rootOwner == controller.MoreNavigationController;
		}

		internal static bool ReconcileMoreNavigationStack(this UITabBarController controller, UINavigationController section,
			UIViewController root, IReadOnlyList<Page> pages, bool useMore)
		{
			if (pages.Count == 0)
				return false;

			var top = root;
			if (pages.Count == 1)
			{
				// More may still own the root after the last detail is popped from a transferred stack.
				if (useMore)
					return false;
				if (section.TopViewController is { } sectionTop)
				{
					// UIKit can return the root to its own stack but leave the More list selected.
					return sectionTop == root && controller.SelectedViewController == controller.MoreNavigationController;
				}
			}
			else if (pages[^1]?.Handler is IPlatformViewHandler { ViewController: { } detail })
				top = detail;
			else
				return false;

			var more = controller.MoreNavigationController;
			var destination = useMore ? more : section;
			if (destination.TopViewController == top)
				// UIKit may have already moved the stack. The caller still needs to wire up its More back actions.
				return useMore;
			var source = useMore ? section : more;
			if (top.NavigationController is { } owner && owner != source && owner != destination)
				return false;

			// UIKit's stack can temporarily diverge from Shell's during a transition.
			if (section.GetTransitionCoordinator() is not null || more.GetTransitionCoordinator() is not null)
				return false;

			return TransferStack(more, section, destination, root, pages, useMore);
		}

		internal static int GetMorePopDestinationIndex(this UINavigationController more, UIViewController popped, UIViewController shown,
			UIViewController root, IReadOnlyList<Page> pages)
		{
			if (pages.Count < 2 ||
				(pages[^1]?.Handler as IPlatformViewHandler)?.ViewController != popped)
				return -1;

			var nativeStack = more.ViewControllers;
			if (more.TopViewController != shown || nativeStack is not { Length: > 0 } ||
				Array.IndexOf(nativeStack, popped) >= 0)
				return -1;

			// The first More controller is the system list, not a Shell page.
			if (nativeStack.Length == 1 && shown == nativeStack[0] && shown != root)
				return 0;

			if (Array.IndexOf(nativeStack, root) < 0)
				return -1;

			if (shown == root)
				return 0;

			for (int i = pages.Count - 2; i > 0; i--)
			{
				if ((pages[i]?.Handler as IPlatformViewHandler)?.ViewController == shown)
					return i;
			}

			return -1;
		}

		internal static int GetNativePopDestinationIndex(this UINavigationController navigation, UIViewController shown,
			UIViewController root, IReadOnlyList<Page> pages)
		{
			if (navigation.ViewControllers is not { Length: > 0 } nativeStack ||
				nativeStack.Length >= pages.Count || nativeStack[0] != root ||
				nativeStack[^1] != shown || navigation.TopViewController != shown)
				return -1;

			for (int i = 1; i < nativeStack.Length; i++)
			{
				if ((pages[i]?.Handler as IPlatformViewHandler)?.ViewController != nativeStack[i])
					return -1;
			}

			return nativeStack.Length - 1;
		}

		static bool TransferStack(UINavigationController more, UINavigationController section,
			UINavigationController destination, UIViewController root, IReadOnlyList<Page> pages, bool useMore)
		{
			var moreStack = more.ViewControllers ?? Array.Empty<UIViewController>();
			int moreRootIndex = Array.IndexOf(moreStack, root);
			int prefixLength = useMore ? (moreRootIndex >= 0 ? moreRootIndex : 1) : 0;
			if (useMore && moreRootIndex < 0 && moreStack.Length != 1)
				return false;

			var stack = new UIViewController[prefixLength + pages.Count];
			Array.Copy(moreStack, stack, prefixLength);
			stack[prefixLength] = root;
			for (int i = 1; i < pages.Count; i++)
			{
				if (pages[i]?.Handler is not IPlatformViewHandler { ViewController: { } pageController })
					return false;
				stack[prefixLength + i] = pageController;
			}

			if (useMore && section.ViewControllers is { Length: > 0 })
				section.SetViewControllers([], false);
			else if (!useMore && moreRootIndex >= 0)
				more.SetViewControllers(moreStack[..moreRootIndex], false);
			else if (!useMore && Array.Exists(moreStack, viewController => Array.IndexOf(stack, viewController) >= 0))
			{
				// UIKit may have removed the section root when it changed presentation.
				more.SetViewControllers(Array.FindAll(moreStack, viewController => Array.IndexOf(stack, viewController) < 0), false);
			}

			destination.SetViewControllers(stack, false);
			return true;
		}
	}
}
