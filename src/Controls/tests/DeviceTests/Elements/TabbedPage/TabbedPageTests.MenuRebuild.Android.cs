using System.Collections.Generic;
using System.Threading.Tasks;
using Android.Views;
using Google.Android.Material.BottomNavigation;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Platform;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using Xunit;
using static Microsoft.Maui.DeviceTests.AssertHelpers;

namespace Microsoft.Maui.DeviceTests
{
	public partial class TabbedPageTests
	{
		[Fact]
		public async Task BottomMenuBuildsEachItemViewOnceAndKeepsUnchangedIcons()
		{
			SetupBuilder();

			var tabbedPage = CreateBasicTabbedPage(bottomTabs: true);

			await CreateHandlerAndAddToWindow<TabbedViewHandler>(tabbedPage, async handler =>
			{
				var mauiContext = handler.MauiContext;
				var bottomView = new BottomNavigationView(mauiContext.Context);

				// The menu view re-creates all of its item views each time the number of menu items changes
				var menuView = (ViewGroup)bottomView.GetChildAt(0);
				var addedItemViews = 0;
				menuView.ChildViewAdded += (sender, e) => addedItemViews++;

				var items = new List<(string title, ImageSource icon, bool tabEnabled)>();
				for (int i = 0; i < 4; i++)
					items.Add(($"Tab {i + 1}", new FontImageSource { Glyph = "●", Size = 24, Color = Colors.Black }, true));

				BottomNavigationViewUtils.SetupMenu(bottomView.Menu, bottomView.MaxItemCount, items, 0, bottomView, mauiContext);

				Assert.Equal(4, bottomView.Menu.Size());
				Assert.Equal(4, addedItemViews);

				await AssertEventually(() => bottomView.Menu.GetItem(0).Icon is not null);
				var firstIcon = bottomView.Menu.GetItem(0).Icon;

				BottomNavigationViewUtils.SetupMenu(bottomView.Menu, bottomView.MaxItemCount, items, 1, bottomView, mauiContext);

				// A reload would replace the drawable asynchronously
				await Task.Delay(500);
				Assert.Same(firstIcon, bottomView.Menu.GetItem(0).Icon);
			});
		}

		[Fact]
		public async Task BottomMenuReloadsIconWhenSourceChangesBeforeRebuild()
		{
			SetupBuilder();

			var tabbedPage = CreateBasicTabbedPage(bottomTabs: true);

			await CreateHandlerAndAddToWindow<TabbedViewHandler>(tabbedPage, async handler =>
			{
				var mauiContext = handler.MauiContext;
				using var bottomView = new BottomNavigationView(mauiContext.Context);
				var icon = new FontImageSource { Glyph = "A", Size = 24, Color = Colors.Black };
				var items = new List<(string title, ImageSource icon, bool tabEnabled)>
				{
					("First", icon, true),
					("Second", null, true)
				};

				BottomNavigationViewUtils.SetupMenu(bottomView.Menu, bottomView.MaxItemCount, items, 0, bottomView, mauiContext);
				await AssertEventually(() => bottomView.Menu.GetItem(0).Icon is not null);
				var originalIcon = bottomView.Menu.GetItem(0).Icon;

				icon.Glyph = "B";
				items.Add(("Third", null, true));
				BottomNavigationViewUtils.SetupMenu(bottomView.Menu, bottomView.MaxItemCount, items, 0, bottomView, mauiContext);

				await AssertEventually(() => bottomView.Menu.GetItem(0).Icon is { } updatedIcon && !ReferenceEquals(originalIcon, updatedIcon));
			});
		}
	}
}
