using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Platform.Compatibility;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform;
using UIKit;
using Xunit;
using static Microsoft.Maui.DeviceTests.AssertHelpers;

namespace Microsoft.Maui.DeviceTests
{
	[Category(TestCategory.Shell)]
	public partial class ShellTests
	{
		// Where only five tabs fit, iOS puts the fifth and sixth behind its own "More" tab, the last item of the tab bar.
		[Theory(DisplayName = "Disabling The Fifth Of Six Tabs Keeps The More Tab Enabled")]
		[InlineData(false)]
		[InlineData(true)]
		public async Task DisablingFifthOfSixTabsKeepsMoreTabEnabled(bool useShellHandler)
		{
			SetupTabBarBuilder(useShellHandler);

			var tabs = Enumerable.Range(1, 6)
				.Select(number => new ShellContent { Title = $"Tab {number}", Content = new ContentPage() })
				.ToList();

			var shell = await CreateShellAsync(shell =>
			{
				var tabBar = new TabBar();
				tabs.ForEach(tab => tabBar.Items.Add(tab));
				shell.Items.Add(tabBar);
			});

			await CreateHandlerAndAddToWindow<IPlatformViewHandler>(shell, async _ =>
			{
				await OnLoadedAsync(shell.CurrentPage);

				var tabBarController = GetTabBarController(shell);
				var fifthTab = tabBarController.ViewControllers[4];
				var moreTabBarItem = tabBarController.MoreNavigationController.TabBarItem;

				// Not the idiom: the widest iPhones fit all six tabs
				Assert.SkipUnless(tabBarController.TabBar.Items[^1].Handle == moreTabBarItem.Handle, "All six tabs fit, so there is no More tab.");

				tabs[4].IsEnabled = false;

				Assert.False(fifthTab.TabBarItem.Enabled);
				Assert.True(moreTabBarItem.Enabled);

				tabs[4].IsEnabled = true;

				Assert.True(fifthTab.TabBarItem.Enabled);
				Assert.True(moreTabBarItem.Enabled);
			});
		}

		[Theory(DisplayName = "A Disabled Tab Stays Disabled When Its Title Or Icon Changes")]
		[InlineData(false, false)]
		[InlineData(false, true)]
		[InlineData(true, false)]
		[InlineData(true, true)]
		public async Task DisabledTabStaysDisabledWhenTitleOrIconChanges(bool useShellHandler, bool changeIcon)
		{
			SetupTabBarBuilder(useShellHandler);

			var tab = new ShellContent { Title = "Tab 2", Content = new ContentPage() };

			var shell = await CreateShellAsync(shell =>
			{
				shell.Items.Add(new TabBar
				{
					Items =
					{
						new ShellContent { Title = "Tab 1", Content = new ContentPage() },
						tab
					}
				});
			});

			await CreateHandlerAndAddToWindow<IPlatformViewHandler>(shell, async _ =>
			{
				await OnLoadedAsync(shell.CurrentPage);

				var tabViewController = GetTabBarController(shell).ViewControllers[1];
				tab.IsEnabled = false;
				var originalTabBarItem = tabViewController.TabBarItem;
				Assert.False(originalTabBarItem.Enabled);

				if (changeIcon)
					tab.Icon = "green.png";
				else
					tab.Title = "New title";

				await AssertEventually(() => !ReferenceEquals(tabViewController.TabBarItem, originalTabBarItem));
				Assert.False(tabViewController.TabBarItem.Enabled);

				tab.IsEnabled = true;

				Assert.True(tabViewController.TabBarItem.Enabled);
			});
		}

		void SetupTabBarBuilder(bool useShellHandler)
		{
			if (useShellHandler)
				SetupShellHandlerHierarchy();
			else
				SetupBuilder();
		}

		static UITabBarController GetTabBarController(Shell shell) =>
			shell.CurrentItem.Handler is Controls.Handlers.ShellItemHandler shellItemHandler
				? shellItemHandler._tabBarController
				: Assert.IsType<ShellItemRenderer>(((IShellContext)shell.Handler).CurrentShellItemRenderer);

		UITabBar GetTabBar(ShellSection item)
		{
			var shellItem = item.Parent as ShellItem;
			var shell = shellItem.Parent as Shell;

			var pagerParent = (shell.CurrentPage.Handler as IPlatformViewHandler)
				.PlatformView.FindParent(x => x.NextResponder is UITabBarController);

			// In macOS 15 Sequoia, the UITabBar is nested within the second subview (index 1) of the pagerParent. 
			if (OperatingSystem.IsMacCatalystVersionAtLeast(15, 0) || OperatingSystem.IsMacOSVersionAtLeast(15, 0))
			{
				var subview = pagerParent.Subviews.ElementAtOrDefault(1);

				if (subview?.Subviews is null)
					return null;

				return subview.Subviews.OfType<UITabBar>().FirstOrDefault();
			}

			return pagerParent.Subviews.OfType<UITabBar>().FirstOrDefault();
		}

		async Task ValidateTabBarIconColor(
			ShellSection item,
			Color iconColor,
			bool hasColor)
		{
			if (hasColor)
			{
				await AssertionExtensions.AssertTabItemIconContainsColor(GetTabBar(item),
					item.Title, iconColor, MauiContext);
			}
			else
			{
				await AssertionExtensions.AssertTabItemIconDoesNotContainColor(GetTabBar(item),
					item.Title, iconColor, MauiContext);
			}
		}

		async Task ValidateTabBarTextColor(
				ShellSection item,
				Color textColor,
				bool hasColor)
		{
			if (hasColor)
			{
				await AssertionExtensions.AssertTabItemTextContainsColor(GetTabBar(item),
					item.Title, textColor, MauiContext);
			}
			else
			{
				await AssertionExtensions.AssertTabItemTextDoesNotContainColor(GetTabBar(item),
					item.Title, textColor, MauiContext);
			}
		}
	}
}