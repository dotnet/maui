using System.Collections.Generic;
using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests
{
	public class ShellEmptyTabBarTests : ShellTestBase
	{
		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void SelectTabBarWithoutVisibleTabs(bool addHiddenTab)
		{
			var shell = new Shell();
			var bar = new TabBar();
			var tab = new Tab { IsVisible = false };
			tab.Items.Add(new ShellContent { Content = new ContentPage() });
			if (addHiddenTab)
				bar.Items.Add(tab);

			shell.Items.Add(bar);
			shell.CurrentItem = bar;
			Assert.Same(bar, shell.CurrentItem);
			Assert.Null(bar.CurrentItem);

			if (!addHiddenTab)
				bar.Items.Add(tab);
			tab.IsVisible = true;
			Assert.Same(tab, bar.CurrentItem);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void RemovingSelectedTabsClearsCurrentItem(bool addSecondTab)
		{
			var tab = new Tab { Items = { new ShellContent { Content = new ContentPage() } } };
			var bar = new TabBar { Items = { tab } };
			_ = new Shell { Items = { new ContentPage(), bar } };
			bar.CurrentItem = tab;

			if (addSecondTab)
			{
				var second = new Tab { Items = { new ShellContent { Content = new ContentPage() } } };
				bar.Items.Add(second);
				bar.Items.Remove(tab);
				Assert.Same(second, bar.CurrentItem);
				bar.Items.Remove(second);
			}
			else
			{
				bar.Items.Remove(tab);
			}

			Assert.Null(bar.CurrentItem);
		}

		[Fact]
		public void RemovingSelectedContentClearsCurrentItem()
		{
			var content = new ShellContent { Content = new ContentPage() };
			var tab = new Tab { Items = { content } };
			_ = new Shell { Items = { new ContentPage(), new TabBar { Items = { tab } } } };
			tab.CurrentItem = content;

			tab.Items.Remove(content);

			Assert.Null(tab.CurrentItem);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void SwitchingToTabBarWithoutVisibleTabsTracksOutgoingPage(bool revealTab)
		{
			var page = new ContentPage();
			var original = new TabBar
			{
				Items = { new Tab { Items = { new ShellContent { Content = page } } } }
			};
			var destination = new ContentPage();
			var tab = new Tab
			{
				IsVisible = false,
				Items = { new ShellContent { Content = destination } }
			};
			var bar = new TabBar { Items = { tab } };
			var shell = new Shell { Items = { original, bar } };
			_ = new TestWindow(shell);
			shell.SendAppearing();
			Assert.Same(page, shell.CurrentPage);

			int propertyChanges = 0;
			shell.CurrentPagePropertyChanged += (_, args) =>
			{
				if (args.PropertyName == Shell.TabBarIsVisibleProperty.PropertyName)
					propertyChanges++;
			};
			Shell.SetTabBarIsVisible(page, false);
			Assert.Equal(1, propertyChanges);

			var navigatingFrom = new List<Page>();
			var navigatedFrom = new List<Page>();
			page.NavigatingFrom += (_, args) => navigatingFrom.Add(args.DestinationPage);
			page.NavigatedFrom += (_, args) => navigatedFrom.Add(args.DestinationPage);

			shell.CurrentItem = bar;
			Assert.Null(shell.CurrentPage);
			Assert.Empty(navigatingFrom);
			Assert.Empty(navigatedFrom);

			if (revealTab)
			{
				tab.IsVisible = true;
				Assert.Same(destination, Assert.Single(navigatingFrom));
				Assert.Same(destination, Assert.Single(navigatedFrom));
				Shell.SetTabBarIsVisible(page, true);
				Assert.Equal(1, propertyChanges);
				Shell.SetTabBarIsVisible(page, false);
			}

			shell.CurrentItem = original;
			Shell.SetTabBarIsVisible(page, true);
			Assert.Equal(2, propertyChanges);
		}

		[Fact]
		public void RevealingTemplatedTabSendsOutgoingPageEventsInOrder()
		{
			var original = new ContentPage();
			var destination = new ContentPage();
			var content = new ShellContent { ContentTemplate = new DataTemplate(() => destination) };
			var tab = new Tab { IsVisible = false, Items = { content } };
			var bar = new TabBar { Items = { tab } };
			var shell = new Shell { Items = { original, bar } };
			_ = new TestWindow(shell);
			shell.SendAppearing();

			var events = new List<(string Event, Page Destination)>();
			original.NavigatingFrom += (_, args) => events.Add(("NavigatingFrom", args.DestinationPage));
			original.NavigatedFrom += (_, args) => events.Add(("NavigatedFrom", args.DestinationPage));

			shell.CurrentItem = bar;
			tab.IsVisible = true;
			Assert.Null(shell.CurrentPage);
			Assert.Empty(events);

			((IShellContentController)content).GetOrCreateContent();

			Assert.Equal(new[] { ("NavigatingFrom", (Page)destination), ("NavigatedFrom", destination) }, events);
		}
	}
}
