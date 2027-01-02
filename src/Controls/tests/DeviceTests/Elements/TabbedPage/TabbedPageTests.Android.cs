using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Android.Content;
using Android.Graphics.Drawables;
using Android.OS;
using AndroidX.CoordinatorLayout.Widget;
using AndroidX.Core.View;
using AndroidX.Fragment.App;
using AndroidX.RecyclerView.Widget;
using AndroidX.ViewPager2.Adapter;
using AndroidX.ViewPager2.Widget;
using Google.Android.Material.AppBar;
using Google.Android.Material.Badge;
using Google.Android.Material.BottomNavigation;
using Google.Android.Material.Navigation;
using Google.Android.Material.Shape;
using Google.Android.Material.Tabs;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Platform;
using Microsoft.Maui.DeviceTests.Stubs;
using Microsoft.Maui.Dispatching;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform;
using Xunit;
using Xunit.Sdk;
using static Microsoft.Maui.DeviceTests.AssertHelpers;

namespace Microsoft.Maui.DeviceTests
{
	public partial class TabbedPageTests : ControlsHandlerTestBase
	{
		[Fact]
		public async Task SupersededBottomTabIconDoesNotClearPendingReplacement()
		{
			using var stale = new ColorDrawable(global::Android.Graphics.Color.Red);
			using var latest = new ColorDrawable(global::Android.Graphics.Color.Blue);
			var service = new PendingBottomIconService();
			SetupBuilder(builder => builder.ConfigureImageSources(services =>
				services.AddService<IStreamImageSource>(_ => service)));

			var page = CreateBasicTabbedPage(bottomTabs: true, pages: [new ContentPage()]);
			await CreateHandlerAndAddToWindow<TabbedViewHandler>(page, async handler =>
			{
				var bottom = page.TabbedPageManager.BottomNavigationView;
				var item = Assert.IsAssignableFrom<global::Android.Views.IMenuItem>(bottom.Menu.FindItem(0));
				var source = new StreamImageSource { Stream = _ => Task.FromResult(System.IO.Stream.Null) };
				var older = BottomNavigationViewUtils.SetMenuItemIcon(item, source, handler.MauiContext);
				var newer = BottomNavigationViewUtils.SetMenuItemIcon(item, source, handler.MauiContext);
				Assert.Equal(2, service.Requests);

				service.Older.SetResult(new ImageSourceServiceResult(stale));
				await older;
				Assert.Null(item.Icon);
				Assert.False(newer.IsCompleted);

				service.Newer.SetResult(new ImageSourceServiceResult(latest));
				await newer;
				Assert.Same(item, bottom.Menu.FindItem(0));
				Assert.Same(latest, item.Icon);
			});
		}

		sealed class PendingBottomIconService : ImageSourceService, IImageSourceService<IStreamImageSource>
		{
			internal int Requests { get; private set; }
			internal TaskCompletionSource<IImageSourceServiceResult<Drawable>> Older { get; } = new();
			internal TaskCompletionSource<IImageSourceServiceResult<Drawable>> Newer { get; } = new();

			public override Task<IImageSourceServiceResult<Drawable>> GetDrawableAsync(
				IImageSource imageSource, Context context, System.Threading.CancellationToken cancellationToken = default) =>
				++Requests == 1 ? Older.Task : Newer.Task;
		}

		[Fact]
		public async Task SidebarKeepsNewerIconWhenSameStreamSourceFinishesOutOfOrder()
		{
			using var stale = new ColorDrawable(global::Android.Graphics.Color.Red);
			using var latest = new ColorDrawable(global::Android.Graphics.Color.Blue);
			var service = new OverlappingSidebarIconService(latest);
			SetupBuilder(builder => builder.ConfigureImageSources(services =>
				services.AddService<IStreamImageSource>(_ => service)));

			var page = CreateBasicTabbedPage();
			page.TabBarDisplayMode = TabBarDisplayMode.Sidebar;
			var source = new StreamImageSource { Stream = _ => Task.FromResult<System.IO.Stream>(System.IO.Stream.Null) };
			await CreateHandlerAndAddToWindow<TabbedViewHandler>(page, async handler =>
			{
				var layout = Assert.IsAssignableFrom<CoordinatorLayout>(handler.PlatformView.FindParent(view => view is CoordinatorLayout));
				await AssertEventually(() => layout.GetFirstChildOfType<NavigationView>() is not null);
				var item = layout.GetFirstChildOfType<NavigationView>().Menu.FindItem(1);

				page.Children[0].IconImageSource = source;
				Assert.Equal(1, service.Requests);
				source.Stream = _ => Task.FromResult<System.IO.Stream>(new System.IO.MemoryStream());
				Assert.Equal(2, service.Requests);
				Assert.Same(latest, item.Icon);

				service.FirstRequest.SetResult(new ImageSourceServiceResult(stale));
				await Task.Yield();
				Assert.Same(latest, item.Icon);
			});
		}

		sealed class OverlappingSidebarIconService(Drawable latest) : ImageSourceService, IImageSourceService<IStreamImageSource>
		{
			internal int Requests { get; private set; }
			internal TaskCompletionSource<IImageSourceServiceResult<Drawable>> FirstRequest { get; } = new();

			public override Task<IImageSourceServiceResult<Drawable>> GetDrawableAsync(
				IImageSource imageSource, Context context, System.Threading.CancellationToken cancellationToken = default) =>
				++Requests == 1 ? FirstRequest.Task :
					Task.FromResult<IImageSourceServiceResult<Drawable>>(new ImageSourceServiceResult(latest));
		}

		[Fact]
		public async Task ReusingSidebarRowIdDoesNotReviveRemovedIconRequest()
		{
			using var stale = new ColorDrawable(global::Android.Graphics.Color.Red);
			using var latest = new ColorDrawable(global::Android.Graphics.Color.Blue);
			var service = new OverlappingSidebarIconService(latest);
			SetupBuilder(builder => builder.ConfigureImageSources(services =>
				services.AddService<IStreamImageSource>(_ => service)));

			var page = CreateBasicTabbedPage(pages: [new ContentPage { Title = "First" }]);
			page.TabBarDisplayMode = TabBarDisplayMode.Sidebar;
			var icon = ImageSource.FromStream(() => System.IO.Stream.Null);
			await CreateHandlerAndAddToWindow<TabbedViewHandler>(page, async handler =>
			{
				var layout = Assert.IsAssignableFrom<CoordinatorLayout>(handler.PlatformView.FindParent(view => view is CoordinatorLayout));
				await AssertEventually(() => layout.GetFirstChildOfType<NavigationView>()?.Menu.Size() == 1);
				var menu = layout.GetFirstChildOfType<NavigationView>().Menu;

				page.Children.Add(new ContentPage { Title = "Removed", IconImageSource = icon });
				var removedRow = menu.FindItem(2);
				Assert.Equal(1, service.Requests);
				page.Children.RemoveAt(1);
				page.Children.Add(new ContentPage { Title = "Replacement", IconImageSource = icon });
				var replacementRow = menu.FindItem(2);
				Assert.Equal(2, service.Requests);
				Assert.Same(latest, replacementRow.Icon);

				service.FirstRequest.SetResult(new ImageSourceServiceResult(stale));
				await Task.Yield();
				Assert.Null(removedRow.Icon);
				Assert.Same(latest, replacementRow.Icon);
			});
		}

		[Theory]
		[InlineData(false, true)]
		[InlineData(true, true)]
		[InlineData(true, false)]
		public async Task ReturningFromSidebarIgnoresOlderTabIconRequest(bool bottomTabs, bool delayStream)
		{
			using var stale = new ColorDrawable(global::Android.Graphics.Color.Red);
			using var latest = new ColorDrawable(global::Android.Graphics.Color.Blue);
			var releaseStaleDrawable = new TaskCompletionSource();
			var service = new RetainedTabIconService(stale, latest, releaseStaleDrawable.Task);
			SetupBuilder(builder => builder.ConfigureImageSources(services =>
				services.AddService<IStreamImageSource>(_ => service)));

			var firstStream = new TaskCompletionSource<System.IO.Stream>();
			System.Threading.CancellationToken firstToken = default;
			int requests = 0;
			var icon = ImageSource.FromStream(token =>
			{
				if (++requests != 1)
					return Task.FromResult(System.IO.Stream.Null);
				firstToken = token;
				return delayStream ? firstStream.Task :
					Task.FromResult<System.IO.Stream>(new System.IO.MemoryStream([0]));
			});
			var page = CreateBasicTabbedPage(bottomTabs, pages: [new ContentPage { Title = "First", IconImageSource = icon }]);

			try
			{
				await CreateHandlerAndAddToWindow<TabbedViewHandler>(page, async handler =>
				{
					var layout = Assert.IsAssignableFrom<CoordinatorLayout>(handler.PlatformView.FindParent(view => view is CoordinatorLayout));
					await AssertEventually(() => bottomTabs
						? layout.GetFirstChildOfType<BottomNavigationView>()?.Menu.FindItem(0) is not null
						: layout.GetFirstChildOfType<TabLayout>()?.GetTabAt(0) is not null);
					var bottomTab = layout.GetFirstChildOfType<BottomNavigationView>()?.Menu.FindItem(0);
					var topTab = layout.GetFirstChildOfType<TabLayout>()?.GetTabAt(0);
					Drawable GetIcon() => bottomTabs ? bottomTab.Icon : topTab.Icon;
					Assert.Equal(1, requests);

					page.TabBarDisplayMode = TabBarDisplayMode.Sidebar;
					await AssertEventually(() => layout.GetFirstChildOfType<NavigationView>()?.Menu.FindItem(1)?.Icon is not null);
					Assert.Equal(delayStream, firstToken.IsCancellationRequested);

					page.TabBarDisplayMode = TabBarDisplayMode.Default;
					await AssertEventually(() => ReferenceEquals(GetIcon(), latest));
					Assert.Equal(3, requests);

					if (delayStream)
						firstStream.SetResult(new System.IO.MemoryStream([0]));
					releaseStaleDrawable.SetResult();
					await AssertEventually(() => service.StaleResultProduced);
					var posted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
					Assert.True(handler.PlatformView.Post(() => posted.TrySetResult()));
					await posted.Task.WaitAsync(TimeSpan.FromSeconds(2));
					Assert.Same(latest, GetIcon());
				});
			}
			finally
			{
				firstStream.TrySetResult(System.IO.Stream.Null);
				releaseStaleDrawable.TrySetResult();
			}
		}

		sealed class RetainedTabIconService(Drawable stale, Drawable latest, Task releaseStaleDrawable) : ImageSourceService, IImageSourceService<IStreamImageSource>
		{
			internal bool StaleResultProduced { get; private set; }

			public override async Task<IImageSourceServiceResult<Drawable>> GetDrawableAsync(
				IImageSource imageSource, Context context, System.Threading.CancellationToken cancellationToken = default)
			{
				using var stream = await ((IStreamImageSource)imageSource).GetStreamAsync(cancellationToken);
				bool isStale = stream.ReadByte() == 0;
				if (isStale)
					await releaseStaleDrawable;
				StaleResultProduced |= isStale;
				return new ImageSourceServiceResult(isStale ? stale : latest);
			}
		}

		[Fact]
		public async Task SidebarIconLoadingCanDisconnectTabbedPage()
		{
			SetupBuilder();
			var page = CreateBasicTabbedPage();
			var tab = page.Children[0];
			var disconnectOnLoad = false;
			var detachedDuringLoad = false;
			TabbedPage.SetBadgeText(tab, "1");
			tab.IconImageSource = ImageSource.FromStream(_ =>
			{
				if (disconnectOnLoad && !detachedDuringLoad)
				{
					detachedDuringLoad = true;
					page.Handler = null;
				}
				return Task.FromResult(GetType().Assembly.GetManifestResourceStream("red-embedded.png"));
			});

			await CreateHandlerAndAddToWindow<TabbedViewHandler>(page, async handler =>
			{
				var layout = Assert.IsAssignableFrom<CoordinatorLayout>(handler.PlatformView.FindParent(view => view is CoordinatorLayout));
				await AssertEventually(() => layout.GetFirstChildOfType<Google.Android.Material.Tabs.TabLayout>() is not null);
				disconnectOnLoad = true;

				page.TabBarDisplayMode = TabBarDisplayMode.Sidebar;

				Assert.True(detachedDuringLoad);
				Assert.Null(page.Handler);
				Assert.Null(layout.GetFirstChildOfType<NavigationView>());
			});
		}

		[Fact]
		public async Task RemovingSidebarCanDisconnectTabbedPage()
		{
			SetupBuilder();
			var page = CreateBasicTabbedPage();
			page.TabBarDisplayMode = TabBarDisplayMode.Sidebar;

			await CreateHandlerAndAddToWindow<TabbedViewHandler>(page, async handler =>
			{
				var layout = Assert.IsAssignableFrom<CoordinatorLayout>(handler.PlatformView.FindParent(view => view is CoordinatorLayout));
				await AssertEventually(() => layout.GetFirstChildOfType<NavigationView>() is not null);
				var sidebar = layout.GetFirstChildOfType<NavigationView>();
				var disconnected = false;
				using var listener = new SidebarRemovalListener(child =>
				{
					if (!disconnected && ReferenceEquals(sidebar, child))
					{
						disconnected = true;
						page.Handler = null;
					}
				});
				layout.SetOnHierarchyChangeListener(listener);
				try
				{
					page.TabBarDisplayMode = TabBarDisplayMode.Default;
					Assert.True(disconnected);
					Assert.Null(page.Handler);
					Assert.Null(layout.GetFirstChildOfType<NavigationView>());
				}
				finally
				{
					layout.SetOnHierarchyChangeListener(null);
				}
			});
		}

		sealed class SidebarRemovalListener(Action<global::Android.Views.View> onRemoved)
			: Java.Lang.Object, global::Android.Views.ViewGroup.IOnHierarchyChangeListener
		{
			public void OnChildViewAdded(global::Android.Views.View parent, global::Android.Views.View child) { }
			public void OnChildViewRemoved(global::Android.Views.View parent, global::Android.Views.View child) => onRemoved(child);
		}

		[Fact]
		public async Task AttachedSidebarUpdatesTabColors()
		{
			SetupBuilder();
			var page = CreateBasicTabbedPage();
			page.TabBarDisplayMode = TabBarDisplayMode.Sidebar;
			var checkedState = new[]
			{
				global::Android.Resource.Attribute.StateEnabled,
				global::Android.Resource.Attribute.StateChecked
			};

			await CreateHandlerAndAddToWindow<TabbedViewHandler>(page, async handler =>
			{
				var layout = Assert.IsAssignableFrom<CoordinatorLayout>(handler.PlatformView.FindParent(view => view is CoordinatorLayout));
				await AssertEventually(() => layout.GetFirstChildOfType<NavigationView>() is not null);
				var sidebar = Assert.IsType<NavigationView>(layout.GetFirstChildOfType<NavigationView>());

				page.BarTextColor = Colors.Purple;
				Assert.Equal(Colors.Purple.ToPlatform().ToArgb(), sidebar.ItemTextColor.DefaultColor);

				page.BarTextColor = null;
				page.SelectedTabColor = Colors.Orange;
				page.UnselectedTabColor = Colors.Green;
				Assert.Equal(Colors.Orange.ToPlatform().ToArgb(),
					sidebar.ItemTextColor.GetColorForState(checkedState, global::Android.Graphics.Color.Transparent));
				Assert.Equal(Colors.Green.ToPlatform().ToArgb(), sidebar.ItemTextColor.DefaultColor);
				Assert.Same(sidebar, layout.GetFirstChildOfType<NavigationView>());
			});
		}

		[Fact]
		public async Task SidebarForegroundRefreshPreservesExplicitFontIconColor()
		{
			SetupBuilder();
			var page = CreateBasicTabbedPage(pages:
			[
				new ContentPage { Title = "Explicit", IconImageSource = new FontImageSource { Glyph = "\u25CF", Size = 24, Color = Colors.Lime } },
				new ContentPage { Title = "Inherited", IconImageSource = new FontImageSource { Glyph = "\u25CF", Size = 24 } }
			]);
			page.TabBarDisplayMode = TabBarDisplayMode.Sidebar;
			page.SelectedTabColor = Colors.Magenta;
			page.UnselectedTabColor = Colors.Purple;

			await CreateHandlerAndAddToWindow<TabbedViewHandler>(page, async handler =>
			{
				var layout = Assert.IsAssignableFrom<CoordinatorLayout>(handler.PlatformView.FindParent(view => view is CoordinatorLayout));
				await AssertEventually(() => layout.GetFirstChildOfType<NavigationView>()?.Menu is { } menu &&
					menu.FindItem(1)?.Icon is not null && menu.FindItem(2)?.Icon is not null);
				var sidebar = layout.GetFirstChildOfType<NavigationView>();
				var explicitIcon = sidebar.Menu.FindItem(1).Icon;
				var inheritedIcon = sidebar.Menu.FindItem(2).Icon;
				await AssertIconColor(explicitIcon, Colors.Lime);
				await AssertIconColor(inheritedIcon, Colors.Purple);

				page.SelectedTabColor = Colors.Orange;
				page.UnselectedTabColor = Colors.Blue;

				Assert.Same(explicitIcon, sidebar.Menu.FindItem(1).Icon);
				Assert.Same(inheritedIcon, sidebar.Menu.FindItem(2).Icon);
				await AssertIconColor(explicitIcon, Colors.Lime);
				await AssertIconColor(inheritedIcon, Colors.Blue);
			});

			static async Task AssertIconColor(Drawable icon, Color expected)
			{
				using var bounds = new global::Android.Graphics.Rect(icon.Bounds);
				int width = icon.IntrinsicWidth;
				int height = icon.IntrinsicHeight;
				using var bitmap = global::Android.Graphics.Bitmap.CreateBitmap(width, height, global::Android.Graphics.Bitmap.Config.Argb8888);
				using var canvas = new global::Android.Graphics.Canvas(bitmap);
				var state = icon.GetState();
				try
				{
					icon.SetState([global::Android.Resource.Attribute.StateEnabled]);
					icon.SetBounds(0, 0, width, height);
					icon.Draw(canvas);
				}
				finally
				{
					icon.SetState(state);
					icon.SetBounds(bounds.Left, bounds.Top, bounds.Right, bounds.Bottom);
				}
				await bitmap.AssertContainsColor(expected);
			}
		}

		[Fact]
		public async Task DeferredBottomTabIconLoadCanDisconnectTabbedPage()
		{
			SetupBuilder();
			var page = CreateBasicTabbedPage(bottomTabs: true);
			page.TabBarDisplayMode = TabBarDisplayMode.Sidebar;
			bool disconnectOnLoad = false;
			var icon = ImageSource.FromStream(_ =>
			{
				if (disconnectOnLoad)
					page.Handler = null;
				return Task.FromResult(GetType().Assembly.GetManifestResourceStream("red-embedded.png"));
			});

			await CreateHandlerAndAddToWindow<TabbedViewHandler>(page, async handler =>
			{
				var layout = Assert.IsAssignableFrom<CoordinatorLayout>(handler.PlatformView.FindParent(view => view is CoordinatorLayout));
				await AssertEventually(() => layout.GetFirstChildOfType<NavigationView>() is not null);
				var sidebar = layout.GetFirstChildOfType<NavigationView>();
				page.Children.Add(new ContentPage { Title = "Added", IconImageSource = icon });
				await AssertEventually(() => sidebar.Menu.FindItem(page.Children.Count)?.Icon is not null);

				disconnectOnLoad = true;
				page.TabBarDisplayMode = TabBarDisplayMode.Default;

				Assert.Null(page.Handler);
				Assert.Null(layout.GetFirstChildOfType<BottomNavigationView>());
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task AttachedSidebarIconLoadingCanDisconnectTabbedPage(bool addTab)
		{
			SetupBuilder();
			var page = CreateBasicTabbedPage();
			page.TabBarDisplayMode = TabBarDisplayMode.Sidebar;
			bool detachedDuringLoad = false;
			var icon = ImageSource.FromStream(_ =>
			{
				if (!detachedDuringLoad)
				{
					detachedDuringLoad = true;
					page.Handler = null;
				}
				return Task.FromResult(GetType().Assembly.GetManifestResourceStream("red-embedded.png"));
			});

			await CreateHandlerAndAddToWindow<TabbedViewHandler>(page, async handler =>
			{
				var layout = Assert.IsAssignableFrom<CoordinatorLayout>(handler.PlatformView.FindParent(view => view is CoordinatorLayout));
				await AssertEventually(() => layout.GetFirstChildOfType<NavigationView>() is not null);

				if (addTab)
					page.Children.Add(new ContentPage { Title = "Added", IconImageSource = icon });
				else
					page.Children[0].IconImageSource = icon;

				Assert.True(detachedDuringLoad);
				Assert.Null(page.Handler);
				Assert.Null(layout.GetFirstChildOfType<NavigationView>());
			});
		}

		[Theory]
		[InlineData(true)]
		[InlineData(false)]
		public async Task SwitchingToSidebarDuringTabPopulationKeepsTheRemainingIconLoads(bool bottomTabs)
		{
			SetupBuilder();
			var first = new ContentPage { Title = "First" };
			var page = CreateBasicTabbedPage(bottomTabs, pages: [first]);
			bool switchOnLoad = false;
			bool trackRequests = false;
			var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			var requests = new int[3];
			var sidebarTokens = new System.Threading.CancellationToken[requests.Length];
			var remaining = Enumerable.Range(0, requests.Length).Select(CreatePage).ToArray();
			page.Children.Add(remaining[0]);
			page.Children.Add(remaining[1]);
			first.IconImageSource = ImageSource.FromStream(_ =>
			{
				if (switchOnLoad)
				{
					switchOnLoad = false;
					page.TabBarDisplayMode = TabBarDisplayMode.Sidebar;
				}
				return Task.FromResult(GetType().Assembly.GetManifestResourceStream("red-embedded.png"));
			});

			await CreateHandlerAndAddToWindow<TabbedViewHandler>(page, async handler =>
			{
				var layout = Assert.IsAssignableFrom<CoordinatorLayout>(handler.PlatformView.FindParent(view => view is CoordinatorLayout));
				await AssertEventually(() => HasTabIcon(0) && HasTabIcon(1) && HasTabIcon(2));

				switchOnLoad = true;
				trackRequests = true;
				try
				{
					page.Children.Add(remaining[2]);
					var sidebar = Assert.IsType<NavigationView>(layout.GetFirstChildOfType<NavigationView>());
					Assert.All(requests, count => Assert.Equal(1, count));
					Assert.All(sidebarTokens, token => Assert.False(token.IsCancellationRequested));
					release.TrySetResult();
					await AssertEventually(() => Enumerable.Range(2, requests.Length)
						.All(id => sidebar.Menu.FindItem(id)?.Icon is not null));

					page.TabBarDisplayMode = TabBarDisplayMode.Default;
					await AssertEventually(() => Enumerable.Range(1, requests.Length).All(HasTabIcon));
					Assert.All(requests, count => Assert.Equal(2, count));
				}
				finally
				{
					release.TrySetResult();
				}

				bool HasTabIcon(int index) => bottomTabs
					? layout.GetFirstChildOfType<BottomNavigationView>()?.Menu.FindItem(index)?.Icon is not null
					: layout.GetFirstChildOfType<TabLayout>()?.GetTabAt(index)?.Icon is not null;
			});

			ContentPage CreatePage(int index) => new()
			{
				Title = $"Tab {index + 2}",
				IconImageSource = ImageSource.FromStream(async token =>
				{
					if (trackRequests)
					{
						if (++requests[index] == 1)
							sidebarTokens[index] = token;
						await release.Task.WaitAsync(token);
					}
					return GetType().Assembly.GetManifestResourceStream("red-embedded.png");
				}),
			};
		}

		[Theory]
		[InlineData(true, false)]
		[InlineData(true, true)]
		[InlineData(false, false)]
		[InlineData(false, true)]
		public async Task SidebarIconUpdateDoesNotLoadForHiddenTabs(bool bottomTabs, bool addTab)
		{
			SetupBuilder();
			var page = CreateBasicTabbedPage(bottomTabs, pages: new[] { new ContentPage { Title = "First" } });
			var started = new TaskCompletionSource<System.Threading.CancellationToken>(TaskCreationOptions.RunContinuationsAsynchronously);
			var iconGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			int loads = 0;

			await CreateHandlerAndAddToWindow<TabbedViewHandler>(page, async handler =>
			{
				var layout = Assert.IsAssignableFrom<CoordinatorLayout>(handler.PlatformView.FindParent(view => view is CoordinatorLayout));
				await AssertEventually(() => bottomTabs
					? layout.GetFirstChildOfType<BottomNavigationView>() is not null
					: layout.GetFirstChildOfType<TabLayout>() is not null);
				page.TabBarDisplayMode = TabBarDisplayMode.Sidebar;
				var sidebar = Assert.IsType<NavigationView>(layout.GetFirstChildOfType<NavigationView>());

				var source = ImageSource.FromStream(async token =>
				{
					loads++;
					started.TrySetResult(token);
					await iconGate.Task.WaitAsync(token);
					return GetType().Assembly.GetManifestResourceStream("red-embedded.png");
				});
				var tab = addTab ? new ContentPage { Title = "Added", IconImageSource = source } : page.Children[0];
				if (addTab)
					page.Children.Add(tab);
				else
					tab.IconImageSource = source;

				var index = addTab ? 1 : 0;
				try
				{
					var firstLoad = await started.Task.WaitAsync(TimeSpan.FromSeconds(2));
					var posted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
					Assert.True(handler.PlatformView.Post(() => posted.TrySetResult()));
					await posted.Task.WaitAsync(TimeSpan.FromSeconds(2));
					Assert.Equal(1, loads);
					Assert.False(firstLoad.IsCancellationRequested);
				}
				finally
				{
					iconGate.TrySetResult();
				}
				await AssertEventually(() => sidebar.Menu.GetItem(index).Icon is not null);

				page.TabBarDisplayMode = TabBarDisplayMode.Default;
				await AssertEventually(() => bottomTabs
					? layout.GetFirstChildOfType<BottomNavigationView>()?.Menu.FindItem(index)?.Icon is not null
					: layout.GetFirstChildOfType<TabLayout>()?.GetTabAt(index)?.Icon is not null);
				Assert.Equal(2, loads);
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task ChangingSidebarTailKeepsExistingIconRequest(bool bottomTabs)
		{
			SetupBuilder();
			var first = new ContentPage { Title = "First" };
			var page = CreateBasicTabbedPage(bottomTabs, pages: new[] { first });
			var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			int loads = 0;

			await CreateHandlerAndAddToWindow<TabbedViewHandler>(page, async handler =>
			{
				var layout = Assert.IsAssignableFrom<CoordinatorLayout>(handler.PlatformView.FindParent(view => view is CoordinatorLayout));
				await AssertEventually(() => bottomTabs
					? layout.GetFirstChildOfType<BottomNavigationView>() is not null
					: layout.GetFirstChildOfType<TabLayout>() is not null);
				page.TabBarDisplayMode = TabBarDisplayMode.Sidebar;
				var sidebar = Assert.IsType<NavigationView>(layout.GetFirstChildOfType<NavigationView>());
				first.IconImageSource = ImageSource.FromStream(async token =>
				{
					System.Threading.Interlocked.Increment(ref loads);
					started.TrySetResult();
					await release.Task.WaitAsync(token);
					return GetType().Assembly.GetManifestResourceStream("red-embedded.png");
				});

				try
				{
					await started.Task.WaitAsync(TimeSpan.FromSeconds(2));
					page.Children.Add(new ContentPage { Title = "Second" });
					page.Children.Add(new ContentPage { Title = "Third" });
					Assert.Equal(3, sidebar.Menu.Size());
					var firstRow = sidebar.Menu.FindItem(1);
					page.Children.RemoveAt(2);
					page.Children.RemoveAt(1);
					Assert.Equal(1, sidebar.Menu.Size());
					Assert.Same(firstRow, sidebar.Menu.FindItem(1));
					Assert.Null(sidebar.Menu.FindItem(2));
					Assert.Equal(1, System.Threading.Volatile.Read(ref loads));
				}
				finally
				{
					release.TrySetResult();
				}

				await AssertEventually(() => sidebar.Menu.GetItem(0).Icon is not null);
				Assert.Equal(1, System.Threading.Volatile.Read(ref loads));
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task InsertingSidebarTabUpdatesRowsBadgesAndSelection(bool bottomTabs)
		{
			SetupBuilder();
			var first = new ContentPage { Title = "First" };
			var second = new ContentPage { Title = "Second" };
			TabbedPage.SetBadgeText(first, "1");
			TabbedPage.SetBadgeText(second, "2");
			var page = CreateBasicTabbedPage(bottomTabs, pages: [first, second]);
			page.TabBarDisplayMode = TabBarDisplayMode.Sidebar;

			await CreateHandlerAndAddToWindow<TabbedViewHandler>(page, async handler =>
			{
				var layout = Assert.IsAssignableFrom<CoordinatorLayout>(handler.PlatformView.FindParent(view => view is CoordinatorLayout));
				await AssertEventually(() => layout.GetFirstChildOfType<NavigationView>()?.Menu.Size() == 2);
				var menu = layout.GetFirstChildOfType<NavigationView>().Menu;
				page.Children.Insert(0, new ContentPage { Title = "Inserted" });

				Assert.Equal(3, menu.Size());
				Assert.Equal("Inserted", menu.GetItem(0).TitleFormatted.ToString());
				Assert.Equal("First", menu.GetItem(1).TitleFormatted.ToString());
				Assert.Equal("Second", menu.GetItem(2).TitleFormatted.ToString());
				Assert.Null(menu.GetItem(0).ActionView);
				Assert.Equal("1", Assert.IsAssignableFrom<global::Android.Widget.TextView>(menu.GetItem(1).ActionView).Text);
				Assert.Equal("2", Assert.IsAssignableFrom<global::Android.Widget.TextView>(menu.GetItem(2).ActionView).Text);
				menu.PerformIdentifierAction(menu.GetItem(2).ItemId, 0);
				await AssertEventually(() => page.CurrentPage == second);
				Assert.True(menu.GetItem(2).IsChecked);
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task InitialSidebarRestoresCancelledTabStreamIcon(bool bottomTabs)
		{
			SetupBuilder();
			var firstLoadStarted = new TaskCompletionSource<System.Threading.CancellationToken>(TaskCreationOptions.RunContinuationsAsynchronously);
			var sidebarLoadStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			int loads = 0;
			var icon = ImageSource.FromStream(async token =>
			{
				var load = System.Threading.Interlocked.Increment(ref loads);
				if (load == 1)
					firstLoadStarted.TrySetResult(token);
				else if (load == 2)
					sidebarLoadStarted.TrySetResult();

				await release.Task.WaitAsync(token);
				return GetType().Assembly.GetManifestResourceStream("red-embedded.png");
			});
			var page = CreateBasicTabbedPage(bottomTabs, pages:
			[
				new ContentPage { Title = "First", IconImageSource = icon }
			]);
			page.TabBarDisplayMode = TabBarDisplayMode.Sidebar;

			try
			{
				await CreateHandlerAndAddToWindow<TabbedViewHandler>(page, async handler =>
				{
					var layout = Assert.IsAssignableFrom<CoordinatorLayout>(handler.PlatformView.FindParent(view => view is CoordinatorLayout));
					var initialToken = await firstLoadStarted.Task.WaitAsync(TimeSpan.FromSeconds(2));
					await sidebarLoadStarted.Task.WaitAsync(TimeSpan.FromSeconds(2));
					Assert.True(initialToken.IsCancellationRequested);
					var sidebar = Assert.IsType<NavigationView>(layout.GetFirstChildOfType<NavigationView>());

					release.TrySetResult();
					await AssertEventually(() => sidebar.Menu.FindItem(1)?.Icon is not null);

					page.TabBarDisplayMode = TabBarDisplayMode.Default;
					await AssertEventually(() => bottomTabs
						? layout.GetFirstChildOfType<BottomNavigationView>()?.Menu.FindItem(0)?.Icon is not null
						: layout.GetFirstChildOfType<TabLayout>()?.GetTabAt(0)?.Icon is not null);
				});
			}
			finally
			{
				release.TrySetResult();
			}
		}

		[Fact]
		public async Task InitialSidebarIconLoadingCanDisconnectTabbedPage()
		{
			SetupBuilder();
			await CreateHandlerAndAddToWindow<ContentViewHandler>(new ContentView(), async host =>
			{
				var navigationLayout = host.MauiContext.GetNavigationRootManager().RootView
					.FindViewById<CoordinatorLayout>(Resource.Id.navigation_layout);
				Assert.NotNull(navigationLayout);

				var first = new ContentPage();
				var page = CreateBasicTabbedPage(bottomTabs: true, pages: [first]);
				page.TabBarDisplayMode = TabBarDisplayMode.Sidebar;
				bool handlerHadPlatformView = false;
				bool disconnected = false;
				first.IconImageSource = ImageSource.FromStream(_ =>
				{
					if (navigationLayout.GetFirstChildOfType<NavigationView>() is not null)
					{
						handlerHadPlatformView = page.Handler?.PlatformView is ViewPager2;
						page.Handler = null;
						disconnected = true;
					}
					return Task.FromResult(GetType().Assembly.GetManifestResourceStream("red-embedded.png"));
				});

				var handler = new TabbedViewHandler();
				handler.SetMauiContext(host.MauiContext);
				try
				{
					page.Handler = handler;
					await AssertEventually(() => disconnected);
					Assert.True(handlerHadPlatformView);
					Assert.Null(page.Handler);
					Assert.Null(navigationLayout.GetFirstChildOfType<NavigationView>());
				}
				finally
				{
					page.Handler = null;
				}
			});
		}

		[Fact]
		public async Task SidebarAppearanceReadsTabsOnceWhenRetintingIcons()
		{
			SetupBuilder();
			await CreateHandlerAndAddToWindow<TabbedViewHandler>(CreateBasicTabbedPage(), handler =>
			{
				var source = new CountingSidebarSource();
				using var sidebar = new Controls.Handlers.TabbedNavigationSidebar(handler.MauiContext, () => source, _ => { });
				var root = handler.MauiContext.GetNavigationRootManager().RootView;
				sidebar.Attach(root);
				var layout = root.FindViewById<CoordinatorLayout>(Resource.Id.navigation_layout);
				var navigation = Assert.IsType<NavigationView>(layout.GetFirstChildOfType<NavigationView>());
				for (int i = 0; i < navigation.Menu.Size(); i++)
					Assert.IsAssignableFrom<global::Android.Views.IMenuItem>(navigation.Menu.GetItem(i))
						.SetIcon(global::Android.Resource.Drawable.IcMenuInfoDetails);

				source.TabsReads = 0;
				source.IconReads = 0;
				sidebar.UpdateAppearance(null, null, null);

				Assert.Equal(1, source.TabsReads);
				Assert.Equal(navigation.Menu.Size(), source.IconReads);
				var textColors = navigation.ItemTextColor;

				sidebar.UpdateAppearance(null, null, null);
				Assert.Same(textColors, navigation.ItemTextColor);
				Assert.Equal(1, source.TabsReads);
				Assert.Equal(navigation.Menu.Size(), source.IconReads);

				source.SelectedTabColor = Colors.Red;
				sidebar.UpdateAppearance(null, null, null);
				Assert.Same(textColors, navigation.ItemTextColor);
				Assert.Equal(2, source.TabsReads);
				Assert.Equal(navigation.Menu.Size() * 2, source.IconReads);
				return Task.CompletedTask;
			});
		}

		[Fact]
		public async Task BottomTabRemainsDisabledAfterLeavingSidebar()
		{
			SetupBuilder();
			var page = CreateBasicTabbedPage(bottomTabs: true, pages: new[]
			{
				new ContentPage { Title = "First" },
				new ContentPage { Title = "Second" }
			});
			await CreateHandlerAndAddToWindow<TabbedViewHandler>(page, async handler =>
			{
				var layout = Assert.IsAssignableFrom<CoordinatorLayout>(handler.PlatformView.FindParent(view => view is CoordinatorLayout));
				await AssertEventually(() => layout.GetFirstChildOfType<BottomNavigationView>() is not null);
				var bottomTabs = layout.GetFirstChildOfType<BottomNavigationView>();
				Assert.True(bottomTabs.Menu.FindItem(1).IsEnabled);

				page.TabBarDisplayMode = TabBarDisplayMode.Sidebar;
				await AssertEventually(() => layout.GetFirstChildOfType<NavigationView>() is not null &&
					layout.GetFirstChildOfType<BottomNavigationView>() is null,
					message: "The sidebar must replace the bottom tab bar before changing the tab's enabled state.");
				page.Children[1].IsEnabled = false;
				Assert.False(layout.GetFirstChildOfType<NavigationView>().Menu.FindItem(2).IsEnabled);

				page.TabBarDisplayMode = TabBarDisplayMode.Default;
				await AssertEventually(() => layout.GetFirstChildOfType<BottomNavigationView>() == bottomTabs,
					message: "The original bottom tab bar must reattach after leaving the sidebar.");
				Assert.False(bottomTabs.Menu.FindItem(1).IsEnabled);
			});
		}

		[Theory]
		[InlineData(true, false)]
		[InlineData(true, true)]
		[InlineData(false, false)]
		[InlineData(false, true)]
		public async Task NativeTabBackgroundSurvivesSidebarReplayUntilManagedColorChanges(bool bottomPlacement, bool changeColor)
		{
			int sidebarColorMappings = 0;
			SetupBuilder(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				handlers.AddHandler<TabbedPage>(_ =>
				{
					var mapper = new PropertyMapper<ITabbedView, ITabbedViewHandler>(TabbedViewHandler.Mapper);
					mapper.PrependToMapping(nameof(TabbedPage.BarBackgroundColor), (handler, view) =>
					{
						if (view is TabbedPage { TabBarDisplayMode: TabBarDisplayMode.Sidebar } tabs)
						{
							sidebarColorMappings++;
							if (changeColor && tabs.BarBackgroundColor == Colors.Blue)
								tabs.BarBackgroundColor = Colors.Green;
						}
					});
					return new TabbedViewHandler(mapper);
				});
			}));
			var page = CreateBasicTabbedPage(bottomTabs: bottomPlacement);
			page.BarBackgroundColor = Colors.Blue;

			await CreateHandlerAndAddToWindow<TabbedViewHandler>(page, async handler =>
			{
				var layout = Assert.IsAssignableFrom<CoordinatorLayout>(handler.PlatformView.FindParent(view => view is CoordinatorLayout));
				var bottomTabs = page.TabbedPageManager.BottomNavigationView;
				var topTabs = page.TabbedPageManager.TabLayout;
				await AssertEventually(() => bottomPlacement
					? layout.GetFirstChildOfType<BottomNavigationView>() == bottomTabs
					: layout.GetFirstChildOfType<TabLayout>() == topTabs);
				if (bottomPlacement)
					bottomTabs.SetBackgroundColor(Colors.Purple.ToPlatform());
				else
					topTabs.BackgroundTintList = global::Android.Content.Res.ColorStateList.ValueOf(Colors.Purple.ToPlatform());

				page.TabBarDisplayMode = TabBarDisplayMode.Sidebar;
				var sidebar = Assert.IsType<NavigationView>(layout.GetFirstChildOfType<NavigationView>());
				Assert.True(sidebarColorMappings > 0);
				var expectedSidebarColor = changeColor ? Colors.Green : Colors.Blue;
				Assert.Equal(expectedSidebarColor.ToPlatform(), Assert.IsType<ColorDrawable>(sidebar.Background).Color);
				await AssertEventually(() => bottomPlacement
					? layout.GetFirstChildOfType<BottomNavigationView>() is null
					: layout.GetFirstChildOfType<TabLayout>() is null);

				page.TabBarDisplayMode = TabBarDisplayMode.Default;
				await AssertEventually(() => bottomPlacement
					? layout.GetFirstChildOfType<BottomNavigationView>() == bottomTabs
					: layout.GetFirstChildOfType<TabLayout>() == topTabs);
				var expectedNativeColor = changeColor ? Colors.Green : Colors.Purple;
				if (bottomPlacement)
					Assert.Equal(expectedNativeColor.ToPlatform(), Assert.IsType<ColorDrawable>(bottomTabs.Background).Color);
				else
					Assert.Equal(expectedNativeColor.ToPlatform().ToArgb(), topTabs.BackgroundTintList.DefaultColor);
			});
		}

		[Theory]
		[InlineData(true, false)]
		[InlineData(true, true)]
		[InlineData(false, false)]
		[InlineData(false, true)]
		public async Task NativeTabTextColorSurvivesSidebarReplayUntilManagedColorChanges(bool bottomPlacement, bool changeColor)
		{
			SetupBuilder(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				handlers.AddHandler<TabbedPage>(_ =>
				{
					var mapper = new PropertyMapper<ITabbedView, ITabbedViewHandler>(TabbedViewHandler.Mapper);
					mapper.PrependToMapping(nameof(TabbedPage.BarTextColor), (_, view) =>
					{
						if (changeColor && view is TabbedPage { TabBarDisplayMode: TabBarDisplayMode.Sidebar, BarTextColor: null } tabs)
							tabs.BarTextColor = Colors.Green;
					});
					return new TabbedViewHandler(mapper);
				});
			}));
			var page = CreateBasicTabbedPage(bottomTabs: bottomPlacement);

			await CreateHandlerAndAddToWindow<TabbedViewHandler>(page, async handler =>
			{
				var layout = Assert.IsAssignableFrom<CoordinatorLayout>(handler.PlatformView.FindParent(view => view is CoordinatorLayout));
				var bottomTabs = page.TabbedPageManager.BottomNavigationView;
				var topTabs = page.TabbedPageManager.TabLayout;
				await AssertEventually(() => bottomPlacement ? bottomTabs.Parent is not null : topTabs.Parent is not null);
				var purple = global::Android.Content.Res.ColorStateList.ValueOf(Colors.Purple.ToPlatform());
				if (bottomPlacement)
					bottomTabs.ItemTextColor = purple;
				else
					topTabs.TabTextColors = purple;

				page.TabBarDisplayMode = TabBarDisplayMode.Sidebar;
				var sidebar = Assert.IsType<NavigationView>(layout.GetFirstChildOfType<NavigationView>());
				var expectedColor = (changeColor ? Colors.Green : Colors.Purple).ToPlatform().ToArgb();
				Assert.Equal(expectedColor, sidebar.ItemTextColor.DefaultColor);
				await AssertEventually(() => bottomPlacement ? bottomTabs.Parent is null : topTabs.Parent is null);

				page.TabBarDisplayMode = TabBarDisplayMode.Default;
				await AssertEventually(() => bottomPlacement ? bottomTabs.Parent is not null : topTabs.Parent is not null);
				Assert.Equal(expectedColor, (bottomPlacement ? bottomTabs.ItemTextColor : topTabs.TabTextColors).DefaultColor);
			});
		}

		[Fact]
		public async Task SidebarGradientChangeKeepsForegroundColors()
		{
			SetupBuilder();
			var gradientStop = new GradientStop(Colors.Red, 0);
			var page = CreateBasicTabbedPage();
			page.TabBarDisplayMode = TabBarDisplayMode.Sidebar;
			page.BarBackground = new LinearGradientBrush
			{
				GradientStops = new GradientStopCollection { gradientStop, new GradientStop(Colors.Blue, 1) }
			};

			await CreateHandlerAndAddToWindow<TabbedViewHandler>(page, async handler =>
			{
				var layout = Assert.IsAssignableFrom<CoordinatorLayout>(handler.PlatformView.FindParent(view => view is CoordinatorLayout));
				await AssertEventually(() => layout.GetFirstChildOfType<NavigationView>() is not null);
				var sidebar = Assert.IsType<NavigationView>(layout.GetFirstChildOfType<NavigationView>());
				var textColors = sidebar.ItemTextColor;
				var background = sidebar.Background;

				gradientStop.Color = Colors.Green;

				Assert.NotNull(textColors);
				Assert.NotSame(background, sidebar.Background);
				Assert.Same(textColors, sidebar.ItemTextColor);
			});
		}

		sealed class CountingSidebarSource : Controls.Handlers.ITabbedViewSource, ITab
		{
			readonly ITab[] _tabs;

			public CountingSidebarSource() => _tabs = [this, this, this];

			public int TabsReads { get; set; }
			public int IconReads { get; set; }
			public IReadOnlyList<ITab> Tabs
			{
				get
				{
					TabsReads++;
					return _tabs;
				}
			}

			public ITab CurrentTab { get; set; }
			public int CurrentTabIndex => 0;
			public Color BarBackgroundColor => null;
			public object BarBackground => null;
			public Color BarTextColor => null;
			public Color UnselectedTabColor => null;
			public Color SelectedTabColor { get; set; }
			public TabBarPlacement TabBarPlacement => TabBarPlacement.Top;
			public int OffscreenPageLimit => 0;
			public bool IsSwipePagingEnabled => false;
			public bool IsSmoothScrollEnabled => false;
			public Element Owner => null;
			public string Title => "Tab";
			public IImageSource Icon
			{
				get
				{
					IconReads++;
					return null;
				}
			}
			public bool IsEnabled => true;

			event System.Collections.Specialized.NotifyCollectionChangedEventHandler Controls.Handlers.ITabbedViewSource.TabsChanged
			{
				add { }
				remove { }
			}
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task SidebarIncludesOverflowAndTracksTabChanges(bool bottomTabs)
		{
			SetupBuilder();
			var pages = Enumerable.Range(0, 7).Select(i => new ContentPage { Title = $"Page {i}" }).ToArray();
			pages[1].IsEnabled = false;
			pages[2].IsVisible = false;
			TabbedPage.SetBadgeText(pages[1], "2");
			TabbedPage.SetBadgeText(pages[6], "3");
			var tabbedPage = CreateBasicTabbedPage(bottomTabs, pages: pages);
			tabbedPage.TabBarDisplayMode = TabBarDisplayMode.Sidebar;
			tabbedPage.CurrentPage = pages[6];

			await CreateHandlerAndAddToWindow<TabbedViewHandler>(tabbedPage, async handler =>
			{
				var layout = handler.PlatformView.FindParent(view => view is CoordinatorLayout) as CoordinatorLayout;
				await AssertEventually(() => layout.GetFirstChildOfType<NavigationView>() is not null);
				var sidebar = layout.GetFirstChildOfType<NavigationView>();
				Assert.Equal(7, sidebar.Menu.Size());
				Assert.True(sidebar.Menu.FindItem(7).IsChecked);
				Assert.False(sidebar.Menu.FindItem(2).IsEnabled);
				Assert.False(sidebar.Menu.FindItem(3).IsVisible);
				var visibleBadge = Assert.IsAssignableFrom<global::Android.Widget.TextView>(sidebar.Menu.FindItem(2).ActionView);
				await AssertEventually(() => visibleBadge.IsShown && visibleBadge.Width > 0);
				Assert.Equal("2", visibleBadge.ContentDescription);

				var badgedItem = sidebar.Menu.FindItem(7);
				Assert.Equal("3", Assert.IsAssignableFrom<global::Android.Widget.TextView>(badgedItem.ActionView).Text);
				TabbedPage.SetBadgeText(pages[6], "");
				Assert.Equal("", Assert.IsAssignableFrom<global::Android.Widget.TextView>(badgedItem.ActionView).Text);
				TabbedPage.SetBadgeTextColor(pages[6], Colors.Yellow);
				Assert.Equal(Colors.Yellow.ToPlatform().ToArgb(),
					Assert.IsAssignableFrom<global::Android.Widget.TextView>(badgedItem.ActionView).TextColors.DefaultColor);
				TabbedPage.SetBadgeText(pages[6], null);
				Assert.Null(badgedItem.ActionView);

				tabbedPage.FlowDirection = FlowDirection.RightToLeft;
				await AssertEventually(() => sidebar.LayoutDirection == global::Android.Views.LayoutDirection.Rtl &&
					sidebar.Right == layout.Width - layout.PaddingRight);
				tabbedPage.FlowDirection = FlowDirection.LeftToRight;
				await AssertEventually(() => sidebar.LayoutDirection == global::Android.Views.LayoutDirection.Ltr &&
					sidebar.Left == layout.PaddingLeft);

				sidebar.Menu.PerformIdentifierAction(6, 0);
				await AssertEventually(() => tabbedPage.CurrentPage == pages[5]);
				Assert.True(sidebar.Menu.FindItem(6).IsChecked);
				Assert.False(sidebar.Menu.FindItem(7).IsChecked);
				pages[5].Title = "Renamed";
				var unaffectedItem = sidebar.Menu.FindItem(6);
				pages[1].IsEnabled = true;
				pages[2].IsVisible = true;
				Assert.Same(unaffectedItem, sidebar.Menu.FindItem(6));
				Assert.Equal("Renamed", sidebar.Menu.FindItem(6).TitleFormatted.ToString());
				Assert.True(sidebar.Menu.FindItem(2).IsEnabled);
				Assert.True(sidebar.Menu.FindItem(3).IsVisible);

				tabbedPage.Children.Remove(pages[0]);
				Assert.Equal(6, sidebar.Menu.Size());
				Assert.True(sidebar.Menu.FindItem(5).IsChecked);
				var movedBadge = Assert.IsAssignableFrom<global::Android.Widget.TextView>(sidebar.Menu.FindItem(1).ActionView);
				Assert.Equal("2", movedBadge.Text);
				TabbedPage.SetBadgeText(pages[1], "4");
				Assert.Equal("4", movedBadge.Text);
				tabbedPage.TabBarDisplayMode = TabBarDisplayMode.Default;
				Assert.Null(layout.GetFirstChildOfType<NavigationView>());
				Assert.Same(pages[5], tabbedPage.CurrentPage);
				await AssertEventually(() => bottomTabs
					? tabbedPage.TabbedPageManager.BottomNavigationView.Parent is not null
					: tabbedPage.TabbedPageManager.TabLayout.Parent is not null);
			});
		}

		[Fact]
		public async Task SidebarBadgeColorRefreshReusesNativePeers()
		{
			SetupBuilder();
			var page = new ContentPage { Title = "Badge" };
			TabbedPage.SetBadgeText(page, "7");
			TabbedPage.SetBadgeColor(page, Colors.Blue);
			TabbedPage.SetBadgeTextColor(page, Colors.Yellow);
			var tabbedPage = CreateBasicTabbedPage(pages: new[] { page });
			tabbedPage.TabBarDisplayMode = TabBarDisplayMode.Sidebar;

			await CreateHandlerAndAddToWindow<TabbedViewHandler>(tabbedPage, async handler =>
			{
				var layout = handler.PlatformView.FindParent(view => view is CoordinatorLayout) as CoordinatorLayout;
				await AssertEventually(() => layout.GetFirstChildOfType<NavigationView>() is not null);
				var item = layout.GetFirstChildOfType<NavigationView>().Menu.FindItem(1);
				var badge = Assert.IsAssignableFrom<global::Android.Widget.TextView>(item.ActionView);
				var parameters = badge.LayoutParameters;
				var background = Assert.IsType<global::Android.Graphics.Drawables.GradientDrawable>(badge.Background);

				TabbedPage.SetBadgeColor(page, Colors.Purple);

				Assert.Same(badge, item.ActionView);
				Assert.Same(parameters, badge.LayoutParameters);
				Assert.Same(background, badge.Background);
				Assert.Equal(Colors.Purple.ToPlatform().ToArgb(), background.Color?.DefaultColor);
			});
		}

		[Fact]
		public async Task InitialSidebarMappingsSeePopulatedMenu()
		{
			SetupBuilder();
			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(new ContentPage()), async windowHandler =>
			{
				var context = windowHandler.MauiContext;
				var layout = context.GetNavigationRootManager().RootView.FindViewById<CoordinatorLayout>(Resource.Id.navigation_layout);
				await AssertEventually(() => layout.Width > 0);

				const string description = "Mapped sidebar";
				var mapper = new PropertyMapper<ITabbedView, ITabbedViewHandler>(TabbedViewHandler.Mapper);
				mapper.AppendToMapping(nameof(TabbedPage.TabBarDisplayMode), (handler, _) =>
				{
					Assert.IsAssignableFrom<global::Android.Views.View>(handler.PlatformView).ContentDescription = description;
					layout.GetFirstChildOfType<NavigationView>()?.Menu.FindItem(1)?.SetEnabled(false);
				});
				mapper.AppendToMapping(nameof(TabbedPage.BarTextColor), (_, _) =>
				{
					layout.GetFirstChildOfType<NavigationView>()?.Menu.FindItem(2)?.SetVisible(false);
				});
				var tabHandler = new TabbedViewHandler(mapper);
				tabHandler.SetMauiContext(context);
				var tabs = CreateBasicTabbedPage(pages: [new ContentPage { Title = "First" }, new ContentPage { Title = "Second" }]);
				tabs.TabBarDisplayMode = TabBarDisplayMode.Sidebar;
				try
				{
					tabs.Handler = tabHandler;
					var sidebar = Assert.IsType<NavigationView>(layout.GetFirstChildOfType<NavigationView>());
					Assert.Equal(description, tabHandler.PlatformView.ContentDescription);
					await AssertEventually(() => sidebar.Menu.FindItem(1)?.IsEnabled == false);
					Assert.False(sidebar.Menu.FindItem(2).IsVisible);
				}
				finally
				{
					tabs.Handler = null;
				}
			});
		}

		[Fact]
		public async Task ReturningToSidebarTabbedPageReappliesDisplayModeAndAppearanceMappings()
		{
			const string description = "Custom tab navigation";
			SetupBuilder(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				handlers.AddHandler<TabbedPage>(_ =>
				{
					var mapper = new PropertyMapper<ITabbedView, ITabbedViewHandler>(TabbedViewHandler.Mapper);
					mapper.AppendToMapping(nameof(TabbedPage.TabBarDisplayMode), (handler, _) =>
					{
						var layout = handler.MauiContext.GetNavigationRootManager().RootView?
							.FindViewById<CoordinatorLayout>(Resource.Id.navigation_layout);
						var sidebar = layout?.GetFirstChildOfType<NavigationView>();
						if (sidebar is not null)
							sidebar.ContentDescription = description;
					});
					mapper.AppendToMapping(nameof(TabbedPage.BarTextColor), (handler, _) =>
					{
						var layout = handler.MauiContext.GetNavigationRootManager().RootView?
							.FindViewById<CoordinatorLayout>(Resource.Id.navigation_layout);
						if (layout?.GetFirstChildOfType<NavigationView>() is { } sidebar)
							sidebar.ItemTextColor = global::Android.Content.Res.ColorStateList.ValueOf(Colors.Purple.ToPlatform());
					});
					return new TabbedViewHandler(mapper);
				});
			}));

			var tabs = CreateBasicTabbedPage(false);
			tabs.TabBarDisplayMode = TabBarDisplayMode.Sidebar;
			var navigation = new NavigationPage(tabs);
			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(navigation), async handler =>
			{
				var layout = handler.MauiContext.GetNavigationRootManager().RootView
					.FindViewById<CoordinatorLayout>(Resource.Id.navigation_layout);
				await AssertEventually(() => layout.GetFirstChildOfType<NavigationView>()?.ContentDescription == description);
				tabs.Handler.UpdateValue(nameof(TabbedPage.BarTextColor));
				Assert.Equal(Colors.Purple.ToPlatform().ToArgb(), layout.GetFirstChildOfType<NavigationView>().ItemTextColor.DefaultColor);

				await navigation.PushAsync(new ContentPage(), false);
				await AssertEventually(() => layout.GetFirstChildOfType<NavigationView>() is null);
				await navigation.PopAsync(false);

				await AssertEventually(() => layout.GetFirstChildOfType<NavigationView>()?.ContentDescription == description);
				Assert.Equal(Colors.Purple.ToPlatform().ToArgb(), layout.GetFirstChildOfType<NavigationView>().ItemTextColor.DefaultColor);
			});
		}

		[Fact]
		public async Task AutomaticRespondsToWindowWidthWithoutChangingSelection()
		{
			const string sidebarDescription = "Custom tab navigation";
			SetupBuilder(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				handlers.AddHandler<TabbedPage>(_ =>
				{
					var mapper = new PropertyMapper<ITabbedView, ITabbedViewHandler>(TabbedViewHandler.Mapper);
					mapper.AppendToMapping(nameof(TabbedPage.TabBarDisplayMode), (handler, _) =>
					{
						if (handler.PlatformView is global::Android.Views.View platformView &&
							platformView.FindParent(view => view is CoordinatorLayout) is CoordinatorLayout layout &&
							layout.GetFirstChildOfType<NavigationView>() is { } sidebar)
							sidebar.ContentDescription = sidebarDescription;
					});
					return new TabbedViewHandler(mapper);
				});
			}));
			var tabbedPage = CreateBasicTabbedPage(false, pages: new[]
			{
				new ContentPage { Title = "First" },
				new ContentPage { Title = "Second" }
			});
			tabbedPage.TabBarDisplayMode = TabBarDisplayMode.Automatic;
			tabbedPage.CurrentPage = tabbedPage.Children[1];

			await CreateHandlerAndAddToWindow<TabbedViewHandler>(tabbedPage, async handler =>
			{
				var layout = (CoordinatorLayout)handler.PlatformView.FindParent(view => view is CoordinatorLayout);
				await AssertEventually(() => layout.Width > 0);
				int originalWidth = layout.Width;
				try
				{
					layout.Layout(layout.Left, layout.Top, layout.Left + (int)layout.Context.ToPixels(599), layout.Bottom);
					Assert.Null(layout.GetFirstChildOfType<NavigationView>());
					layout.Layout(layout.Left, layout.Top, layout.Left + (int)Math.Ceiling(layout.Context.ToPixels(600)), layout.Bottom);
					var sidebar = Assert.IsType<NavigationView>(layout.GetFirstChildOfType<NavigationView>());
					Assert.True(sidebar.Menu.FindItem(2).IsChecked);
					Assert.Equal(sidebarDescription, sidebar.ContentDescription);
					layout.Layout(layout.Left, layout.Top, layout.Left + (int)layout.Context.ToPixels(599), layout.Bottom);
					Assert.Null(layout.GetFirstChildOfType<NavigationView>());
					layout.Layout(layout.Left, layout.Top, layout.Left + (int)Math.Ceiling(layout.Context.ToPixels(600)), layout.Bottom);
					var recreatedSidebar = Assert.IsType<NavigationView>(layout.GetFirstChildOfType<NavigationView>());
					Assert.NotSame(sidebar, recreatedSidebar);
					Assert.Equal(sidebarDescription, recreatedSidebar.ContentDescription);
					Assert.Same(tabbedPage.Children[1], tabbedPage.CurrentPage);
				}
				finally
				{
					layout.Layout(layout.Left, layout.Top, layout.Left + originalWidth, layout.Bottom);
				}
			});
		}

		[Theory]
		[InlineData(true, true)]
		[InlineData(true, false)]
		[InlineData(false, true)]
		[InlineData(false, false)]
		public async Task FocusedPagerDoesNotHighlightPage(bool bottomTabs, bool darkBackground)
		{
			if (!OperatingSystem.IsAndroidVersionAtLeast(26))
			{
				return;
			}

			SetupBuilder();

			var backgroundColor = darkBackground ? Colors.Black : Colors.White;
			var tabbedPage = CreateBasicTabbedPage(bottomTabs, pages: new[]
			{
				new ContentPage { Title = "Page 1", BackgroundColor = backgroundColor },
				new ContentPage { Title = "Page 2", BackgroundColor = backgroundColor }
			});
			tabbedPage.Background = new SolidColorBrush(backgroundColor);

			await CreateHandlerAndAddToWindow<TabbedViewHandler>(tabbedPage, async handler =>
			{
				await OnNavigatedToAsync(tabbedPage.CurrentPage);

				var viewPager = Assert.IsType<ViewPager2>(handler.PlatformView);
				var recyclerView = Assert.IsType<RecyclerView>(viewPager.GetChildAt(0));
				await AssertEventually(() => recyclerView.Width > 0 && recyclerView.Height > 0 && recyclerView.ChildCount > 0);

				using (var beforeFocus = await recyclerView.ToBitmap(MauiContext))
					beforeFocus.AssertColorAtCenter(backgroundColor.ToPlatform());

				// Leave touch mode and focus the same container that receives default keyboard focus.
				Assert.True(recyclerView.RequestFocusFromTouch());
				Assert.True(recyclerView.IsFocused);
				recyclerView.JumpDrawablesToCurrentState();

				using (var afterFocus = await recyclerView.ToBitmap(MauiContext))
					afterFocus.AssertColorAtCenter(backgroundColor.ToPlatform());

				Assert.False(recyclerView.DefaultFocusHighlightEnabled);
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task BadgePropertiesUpdateNativeTab(bool bottomTabs)
		{
			SetupBuilder();

			var firstPage = new ContentPage { Title = "First" };
			var secondPage = new ContentPage { Title = "Second" };
			TabbedPage.SetBadgeText(firstPage, "7");
			TabbedPage.SetBadgeColor(firstPage, Colors.Blue);
			TabbedPage.SetBadgeTextColor(firstPage, Colors.Yellow);

			var tabbedPage = CreateBasicTabbedPage(bottomTabs, pages: new[] { firstPage, secondPage });

			await CreateHandlerAndAddToWindow<TabbedViewHandler>(tabbedPage, async handler =>
			{
				BadgeDrawable GetBadge() => bottomTabs
					? tabbedPage.TabbedPageManager.BottomNavigationView.GetBadge(0)
					: tabbedPage.TabbedPageManager.TabLayout?.GetTabAt(0)?.Badge;

				await AssertEventually(() => GetBadge()?.Text == "7", message: "Initial badge text was not applied.");
				var badge = GetBadge();
				Assert.Equal(Colors.Blue.ToPlatform(), badge.BackgroundColor);
				Assert.Equal(Colors.Yellow.ToPlatform(), badge.BadgeTextColor);

				TabbedPage.SetBadgeText(firstPage, "");
				await AssertEventually(() => string.IsNullOrEmpty(badge.Text), message: "Badge did not change to a dot.");

				TabbedPage.SetBadgeText(firstPage, "New");
				TabbedPage.SetBadgeColor(firstPage, Colors.Orange);
				TabbedPage.SetBadgeTextColor(firstPage, Colors.Black);
				await AssertEventually(() =>
					badge.Text == "New" &&
					badge.BackgroundColor == Colors.Orange.ToPlatform() &&
					badge.BadgeTextColor == Colors.Black.ToPlatform(),
					message: "Badge text or colors did not update.");

				TabbedPage.SetBadgeTextColor(firstPage, null);
				await AssertEventually(() =>
					GetBadge() is { } resetBadge &&
					!ReferenceEquals(resetBadge, badge) &&
					resetBadge.Text == "New" &&
					resetBadge.BackgroundColor == Colors.Orange.ToPlatform(),
					message: "Clearing the badge text color did not restore the platform default.");

				TabbedPage.SetBadgeText(firstPage, null);
				await AssertEventually(() => bottomTabs
					? tabbedPage.TabbedPageManager.BottomNavigationView.GetBadge(0) is null
					: tabbedPage.TabbedPageManager.TabLayout?.GetTabAt(0) is { Badge: null },
					message: "Badge was not removed.");
			});
		}

		[Fact]
		public async Task BottomBadgeUpdateCompletesWithNoPages()
		{
			SetupBuilder();
			var tabbedPage = CreateBasicTabbedPage(
				bottomTabs: true,
				pages: new[] { new ContentPage { Title = "Only page" } });

			await CreateHandlerAndAddToWindow<TabbedViewHandler>(tabbedPage, handler =>
			{
				tabbedPage.Children.Clear();
				Assert.True(tabbedPage.TabbedPageManager.UpdateAllBadges());
				return Task.CompletedTask;
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task BadgeTextUpdateDoesNotRecreateDefaultColoredBadge(bool bottomTabs)
		{
			SetupBuilder();

			var firstPage = new ContentPage { Title = "First" };
			TabbedPage.SetBadgeText(firstPage, "1");
			var tabbedPage = CreateBasicTabbedPage(bottomTabs, pages: new[] { firstPage });

			await CreateHandlerAndAddToWindow<TabbedViewHandler>(tabbedPage, async handler =>
			{
				BadgeDrawable GetBadge() => bottomTabs
					? tabbedPage.TabbedPageManager.BottomNavigationView.GetBadge(0)
					: tabbedPage.TabbedPageManager.TabLayout?.GetTabAt(0)?.Badge;

				await AssertEventually(() => GetBadge()?.Text == "1");
				var badge = GetBadge();

				TabbedPage.SetBadgeText(firstPage, "2");

				await AssertEventually(() => GetBadge()?.Text == "2");
				Assert.Same(badge, GetBadge());
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task BadgeColorsDoNotTransferWhenTabIndexIsReused(bool bottomTabs)
		{
			SetupBuilder();

			var coloredPage = new ContentPage { Title = "Colored" };
			TabbedPage.SetBadgeText(coloredPage, "1");
			TabbedPage.SetBadgeColor(coloredPage, Colors.Orange);
			TabbedPage.SetBadgeTextColor(coloredPage, Colors.Black);
			var defaultPage = new ContentPage { Title = "Default" };
			TabbedPage.SetBadgeText(defaultPage, "2");
			var tabbedPage = CreateBasicTabbedPage(bottomTabs, pages: new[] { coloredPage, defaultPage });

			await CreateHandlerAndAddToWindow<TabbedViewHandler>(tabbedPage, async handler =>
			{
				BadgeDrawable GetBadge(int index) => bottomTabs
					? tabbedPage.TabbedPageManager.BottomNavigationView.GetBadge(index)
					: tabbedPage.TabbedPageManager.TabLayout?.GetTabAt(index)?.Badge;

				await AssertEventually(() => GetBadge(0)?.Text == "1");
				var coloredBadge = GetBadge(0);

				tabbedPage.Children.RemoveAt(0);

				await AssertEventually(() => GetBadge(0)?.Text == "2");
				var defaultBadge = GetBadge(0);
				Assert.NotSame(coloredBadge, defaultBadge);
				Assert.NotEqual(Colors.Orange.ToPlatform(), defaultBadge.BackgroundColor);
				Assert.NotEqual(Colors.Black.ToPlatform(), defaultBadge.BadgeTextColor);
			});
		}

		[Fact]
		public async Task BottomBadgeColorsDoNotTransferWhenTrailingIndexIsReused()
		{
			SetupBuilder();

			var firstPage = new ContentPage { Title = "First" };
			var coloredPage = new ContentPage { Title = "Colored" };
			TabbedPage.SetBadgeText(coloredPage, "1");
			TabbedPage.SetBadgeColor(coloredPage, Colors.Orange);
			TabbedPage.SetBadgeTextColor(coloredPage, Colors.Black);
			var tabbedPage = CreateBasicTabbedPage(
				bottomTabs: true,
				pages: new[] { firstPage, coloredPage });

			await CreateHandlerAndAddToWindow<TabbedViewHandler>(tabbedPage, async handler =>
			{
				var bottomNavigationView = tabbedPage.TabbedPageManager.BottomNavigationView;
				await AssertEventually(() => bottomNavigationView.GetBadge(1)?.Text == "1");
				var coloredBadge = bottomNavigationView.GetBadge(1);

				tabbedPage.Children.RemoveAt(1);

				var defaultPage = new ContentPage { Title = "Default" };
				TabbedPage.SetBadgeText(defaultPage, "2");
				tabbedPage.Children.Add(defaultPage);

				await AssertEventually(() => bottomNavigationView.GetBadge(1)?.Text == "2");
				var defaultBadge = bottomNavigationView.GetBadge(1);
				Assert.NotSame(coloredBadge, defaultBadge);
				Assert.NotEqual(Colors.Orange.ToPlatform(), defaultBadge.BackgroundColor);
				Assert.NotEqual(Colors.Black.ToPlatform(), defaultBadge.BadgeTextColor);
			});
		}

		[Theory]
		[InlineData(true, 2, 1, 0, 0)]
		[InlineData(true, 3, 1, 2, 2)]
		[InlineData(true, 6, 1, 5, 4)]
		[InlineData(true, 3, 1, 1, 1)]
		[InlineData(false, 3, 1, 1, 1)]
		public async Task TappedTabFollowsCurrentPageChangedByHandler(bool bottomTabs, int tabCount, int tappedIndex, int redirectIndex, int selectedIndex)
		{
			SetupBuilder();

			var pages = Enumerable.Range(0, tabCount)
				.Select(index => new ContentPage { Title = $"Page {index}" })
				.ToArray();
			var tabbedPage = CreateBasicTabbedPage(bottomTabs: bottomTabs, pages: pages);

			await CreateHandlerAndAddToWindow<TabbedViewHandler>(tabbedPage, async handler =>
			{
				var manager = tabbedPage.TabbedPageManager;
				var changes = 0;

				tabbedPage.CurrentPageChanged += (_, _) =>
				{
					if (++changes == 1 && redirectIndex != tappedIndex)
						tabbedPage.CurrentPage = pages[redirectIndex];
				};

				if (bottomTabs)
				{
					var menuView = (global::Android.Views.ViewGroup)manager.BottomNavigationView.GetChildAt(0);
					await AssertEventually(() => menuView.ChildCount > tappedIndex && menuView.GetChildAt(tappedIndex).Width > 0);
					menuView.GetChildAt(tappedIndex).PerformClick();
				}
				else
				{
					await AssertEventually(() => manager.TabLayout.GetTabAt(tappedIndex)?.View.Width > 0);
					manager.TabLayout.GetTabAt(tappedIndex).View.PerformClick();
				}

				await Task.Delay(1000);

				Assert.Same(pages[redirectIndex], tabbedPage.CurrentPage);
				Assert.Equal(redirectIndex, manager.ViewPager.CurrentItem);

				if (bottomTabs)
				{
					var menu = manager.BottomNavigationView.Menu;
					var checkedItems = Enumerable.Range(0, menu.Size()).Where(index => menu.GetItem(index).IsChecked);
					Assert.Equal(new[] { selectedIndex }, checkedItems);
				}
				else
				{
					Assert.Equal(selectedIndex, manager.TabLayout.SelectedTabPosition);
				}
			});
		}

		[Fact]
		public async Task BottomTabBadgesRespectOverflow()
		{
			SetupBuilder();

			var pages = Enumerable.Range(0, 6)
				.Select(index =>
				{
					var page = new ContentPage { Title = $"Page {index}" };
					TabbedPage.SetBadgeText(page, index.ToString());
					return page;
				})
				.ToArray();
			var tabbedPage = CreateBasicTabbedPage(bottomTabs: true, pages: pages);

			await CreateHandlerAndAddToWindow<TabbedViewHandler>(tabbedPage, async handler =>
			{
				var bottomNavigationView = tabbedPage.TabbedPageManager.BottomNavigationView;

				await AssertEventually(() =>
					Enumerable.Range(0, 4).All(index =>
						bottomNavigationView.GetBadge(index)?.Text == index.ToString()),
					message: "Visible bottom tabs did not receive their badges.");

				Assert.Null(bottomNavigationView.GetBadge(4));
				Assert.Null(bottomNavigationView.GetBadge(5));
				Assert.Null(bottomNavigationView.GetBadge(BottomNavigationViewUtils.MoreTabId));
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task BadgeFollowsPageWhenTabIndexChanges(bool bottomTabs)
		{
			SetupBuilder();

			var firstPage = new ContentPage { Title = "First" };
			var badgedPage = new ContentPage { Title = "Badged" };
			TabbedPage.SetBadgeText(badgedPage, "4");
			var tabbedPage = CreateBasicTabbedPage(bottomTabs, pages: new[] { firstPage, badgedPage });

			await CreateHandlerAndAddToWindow<TabbedViewHandler>(tabbedPage, async handler =>
			{
				string GetBadgeText(int index) => bottomTabs
					? tabbedPage.TabbedPageManager.BottomNavigationView.GetBadge(index)?.Text
					: tabbedPage.TabbedPageManager.TabLayout.GetTabAt(index)?.Badge?.Text;

				await AssertEventually(() => GetBadgeText(1) == "4");

				tabbedPage.Children.Insert(0, new ContentPage { Title = "Inserted" });
				await AssertEventually(() =>
					GetBadgeText(1) is null &&
					GetBadgeText(2) == "4",
					message: "The badge did not follow its page after inserting a tab.");
			});
		}

		[Fact]
		[Description("TabbedPage BarBackgroundColor should be applied to AppBar immediately after handler creation, before the fragment transaction completes")]
		public async Task TopTabbedPageBarBackgroundColorAppliedOnInitialLoad()
		{
			if (!RuntimeFeature.UseMauiAndroidSystemBarBackgrounds)
				return;

			SetupBuilder();

			// Set BarBackgroundColor before the handler is created to exercise the path where
			// UpdateTopChrome is called during initialization (async fragment transaction).
			var tabbedPage = CreateBasicTabbedPage();
			tabbedPage.BarBackgroundColor = Colors.LightGreen;

			await CreateHandlerAndAddToWindow<TabbedViewHandler>(tabbedPage, async handler =>
			{
				var appBar = GetAppBarLayout(handler);
				Assert.NotNull(appBar);

				// The AppBar background must be applied even on initial load (timing race fix).
				await AssertEventually(() => GetAppBarBackgroundColor(appBar) == Colors.LightGreen.ToPlatform().ToArgb());
			});
		}

		[Fact(DisplayName = "Using SelectedTab Color doesnt crash")]
		public async Task SelectedTabColorNoDoesntCrash()
		{
			SetupBuilder();

			var tabbedPage = CreateBasicTabbedPage();
			tabbedPage.SelectedTabColor = Colors.Red;

			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(tabbedPage), (handler) =>
			{
				var platformView = tabbedPage.Handler.PlatformView as ViewPager2;
				Assert.NotNull(platformView);
				return Task.CompletedTask;
			});
		}

		[Fact]
		public async Task SettingJustSelectedATabColorOnBottomTabsDoesntCrash()
		{
			SetupBuilder();
			var tabbedPage = new TabbedPage
			{
				Children =
				{
					new ContentPage() { Title = "Page1"}
					,new ContentPage() { Title = "Page2"}
					,new ContentPage() { Title = "Page3"}

				},
				SelectedTabColor = Colors.Red,
			};

			Microsoft.Maui.Controls.PlatformConfiguration.AndroidSpecific.TabbedPage
				.SetToolbarPlacement(tabbedPage, Microsoft.Maui.Controls.PlatformConfiguration.AndroidSpecific.ToolbarPlacement.Bottom);

			tabbedPage.SelectedTabColor = Colors.Red;

			bool success = false;
			await CreateHandlerAndAddToWindow<TabbedViewHandler>(tabbedPage, handler =>
			{
				success = true;
			});

			Assert.True(success);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task RebuildingBottomTabsPreservesFontIconColors(bool hasExplicitIconColor)
		{
			SetupBuilder();
			var tabbedPage = CreateBasicTabbedPage(true, pages: new[]
			{
				CreatePage("Page 1"),
				CreatePage("Page 2")
			});
			tabbedPage.SelectedTabColor = Colors.Magenta;
			tabbedPage.UnselectedTabColor = Colors.Purple;

			await CreateHandlerAndAddToWindow<TabbedViewHandler>(tabbedPage, async handler =>
			{
				await ValidateTabBarIconColor(tabbedPage, "Page 1", hasExplicitIconColor ? Colors.Lime : Colors.Magenta, true);

				tabbedPage.Children.Clear();
				var firstPage = CreatePage("Page 1");
				var secondPage = CreatePage("Page 2");
				tabbedPage.Children.Add(firstPage);
				tabbedPage.Children.Add(secondPage);
				await OnNavigatedToAsync(firstPage);

				await ValidateTabBarIconColor(tabbedPage, "Page 1", hasExplicitIconColor ? Colors.Lime : Colors.Magenta, true);
				await ValidateTabBarIconColor(tabbedPage, "Page 2", hasExplicitIconColor ? Colors.Lime : Colors.Purple, true);

				tabbedPage.CurrentPage = secondPage;
				await OnNavigatedToAsync(secondPage);

				await ValidateTabBarIconColor(tabbedPage, "Page 1", hasExplicitIconColor ? Colors.Lime : Colors.Purple, true);
				await ValidateTabBarIconColor(tabbedPage, "Page 2", hasExplicitIconColor ? Colors.Lime : Colors.Magenta, true);
			});

			ContentPage CreatePage(string title) => new()
			{
				Title = title,
				IconImageSource = new FontImageSource
				{
					Glyph = "\u25CF",
					Size = 24,
					Color = hasExplicitIconColor ? Colors.Lime : null
				}
			};
		}

		[Fact]
		public async Task ClearingBarBackgroundRestoresMaterial3ThemeColors()
		{
			if (!RuntimeFeature.IsMaterial3Enabled)
				return;

			SetupBuilder();

			var tabbedPage = CreateBasicTabbedPage(bottomTabs: true);

			await CreateHandlerAndAddToWindow<TabbedViewHandler>(tabbedPage, handler =>
			{
				var bottomNav = GetBottomNavigationView(handler);

				var originalTextColors = bottomNav.ItemTextColor;
				var originalIconColors = bottomNav.ItemIconTintList;

				Assert.NotNull(originalTextColors);
				Assert.NotNull(originalIconColors);

				tabbedPage.BarBackgroundColor = Colors.Red;

				var customizedTextColors = bottomNav.ItemTextColor;
				var customizedIconColors = bottomNav.ItemIconTintList;

				Assert.NotNull(customizedTextColors);
				Assert.NotNull(customizedIconColors);

				tabbedPage.BarBackgroundColor = null;

				Assert.Equal(
	originalTextColors.GetColorForState(
		new[] { global::Android.Resource.Attribute.StateChecked }, global::Android.Graphics.Color.Transparent),
	bottomNav.ItemTextColor.GetColorForState(
		new[] { global::Android.Resource.Attribute.StateChecked }, global::Android.Graphics.Color.Transparent));

				Assert.Equal(
					originalIconColors.GetColorForState(
						new[] { global::Android.Resource.Attribute.StateChecked }, global::Android.Graphics.Color.Transparent),
					bottomNav.ItemIconTintList.GetColorForState(
						new[] { global::Android.Resource.Attribute.StateChecked }, global::Android.Graphics.Color.Transparent));

				return Task.CompletedTask;
			});
		}

		[Fact]
		public async Task ChangingBottomTabAttributesDoesntRecreateBottomTabs()
		{
			SetupBuilder();

			var tabbedPage = CreateBasicTabbedPage(true, pages: new[]
			{
				new ContentPage() { Title = "Tab 1", IconImageSource = "red.png" },
				new ContentPage() { Title = "Tab 2", IconImageSource = "red.png" }
			});

			await CreateHandlerAndAddToWindow<TabbedViewHandler>(tabbedPage, async (handler) =>
			{
				var menu = GetBottomNavigationView(handler).Menu;
				var menuItem1 = menu.GetItem(0);
				var menuItem2 = menu.GetItem(1);
				var icon1 = menuItem1.Icon;
				var icon2 = menuItem2.Icon;
				var title1 = menuItem1.TitleFormatted;
				var title2 = menuItem2.TitleFormatted;

				tabbedPage.Children[0].Title = "new Title 1";
				tabbedPage.Children[0].IconImageSource = "blue.png";

				tabbedPage.Children[1].Title = "new Title 2";
				tabbedPage.Children[1].IconImageSource = "blue.png";

				// let the icon and title propagate
				await AssertEventually(() => menuItem1.Icon != icon1);

				menu = GetBottomNavigationView(handler).Menu;
				Assert.Equal(menuItem1, menu.GetItem(0));
				Assert.Equal(menuItem2, menu.GetItem(1));

				menuItem1.Icon.AssertColorAtCenter(global::Android.Graphics.Color.Blue);
				menuItem2.Icon.AssertColorAtCenter(global::Android.Graphics.Color.Blue);

				Assert.NotEqual(icon1, menuItem1.Icon);
				Assert.NotEqual(icon2, menuItem2.Icon);
				Assert.NotEqual(title1, menuItem1.TitleFormatted);
				Assert.NotEqual(title2, menuItem2.TitleFormatted);
			});
		}

		[Fact(DisplayName = "Custom RecyclerView Adapter Doesn't Crash")]
		public async Task CustomRecyclerViewAdapterDoesNotCrash()
		{
			SetupBuilder(builder =>
			{
				builder.ConfigureMauiHandlers(handler =>
				{
					handler.AddHandler<TabbedPage, CustomTestAdapterHandler>();
				});
			});

			var tabbedPage = CreateBasicTabbedPage();

			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(tabbedPage), async (handler) =>
			{
				// If you currently try to modify the children too early.
				// This will sometimes cause `NotifyDataSourceChanged` on the
				// adapter to get called while it's already processing
				await Task.Delay(50);

				tabbedPage.Children.Add(new ContentPage());

				// make sure changes have time to propagate
				await Task.Delay(50);
			});
		}

		[Fact]
		[Description("The ScaleX property of a TabbedPage should match with native ScaleX")]
		public async Task ScaleXConsistent()
		{
			var tabbedPage = new TabbedPage() { ScaleX = 0.45f };
			var expected = tabbedPage.ScaleX;
			var handler = await CreateHandlerAsync<TabbedViewHandler>(tabbedPage);
			var platformScaleX = await InvokeOnMainThreadAsync(() => handler.PlatformView.ScaleX);
			Assert.Equal(expected, platformScaleX);
		}

		[Fact]
		[Description("The ScaleY property of a TabbedPage should match with native ScaleY")]
		public async Task ScaleYConsistent()
		{
			var tabbedPage = new TabbedPage() { ScaleY = 1.23f };
			var expected = tabbedPage.ScaleY;
			var handler = await CreateHandlerAsync<TabbedViewHandler>(tabbedPage);
			var platformScaleY = await InvokeOnMainThreadAsync(() => handler.PlatformView.ScaleY);
			Assert.Equal(expected, platformScaleY);
		}

		[Fact]
		[Description("The Scale property of a TabbedPage should match with native Scale")]
		public async Task ScaleConsistent()
		{
			var tabbedPage = new TabbedPage() { Scale = 2.0f };
			var expected = tabbedPage.Scale;
			var handler = await CreateHandlerAsync<TabbedViewHandler>(tabbedPage);
			var platformScaleX = await InvokeOnMainThreadAsync(() => handler.PlatformView.ScaleX);
			var platformScaleY = await InvokeOnMainThreadAsync(() => handler.PlatformView.ScaleY);
			Assert.Equal(expected, platformScaleX);
			Assert.Equal(expected, platformScaleY);
		}

		[Fact]
		[Description("The RotationX property of a TabbedPage should match with native RotationX")]
		public async Task RotationXConsistent()
		{
			var tabbedPage = new TabbedPage() { RotationX = 33.0 };
			var expected = tabbedPage.RotationX;
			var handler = await CreateHandlerAsync<TabbedViewHandler>(tabbedPage);
			var platformRotationX = await InvokeOnMainThreadAsync(() => handler.PlatformView.RotationX);
			Assert.Equal(expected, platformRotationX);
		}

		[Fact]
		[Description("The RotationY property of a TabbedPage should match with native RotationY")]
		public async Task RotationYConsistent()
		{
			var tabbedPage = new TabbedPage() { RotationY = 87.0 };
			var expected = tabbedPage.RotationY;
			var handler = await CreateHandlerAsync<TabbedViewHandler>(tabbedPage);
			var platformRotationY = await InvokeOnMainThreadAsync(() => handler.PlatformView.RotationY);
			Assert.Equal(expected, platformRotationY);
		}

		[Fact]
		[Description("The Rotation property of a TabbedPage should match with native Rotation")]
		public async Task RotationConsistent()
		{
			var tabbedPage = new TabbedPage() { Rotation = 23.0 };
			var expected = tabbedPage.Rotation;
			var handler = await CreateHandlerAsync<TabbedViewHandler>(tabbedPage);
			var platformRotation = await InvokeOnMainThreadAsync(() => handler.PlatformView.Rotation);
			Assert.Equal(expected, platformRotation);
		}

		[Fact]
		[Description("Top TabbedPage BarBackgroundColor should color the AppBar status bar area")]
		public async Task TopTabbedPageBarBackgroundColorColorsAppBarStatusBarArea()
		{
			if (!RuntimeFeature.UseMauiAndroidSystemBarBackgrounds)
				return;

			SetupBuilder();

			var firstColor = Colors.Orange;
			var secondColor = Colors.Blue;
			var tabbedPage = CreateBasicTabbedPage();
			tabbedPage.BarBackgroundColor = firstColor;
			tabbedPage.BarTextColor = Colors.Black;

			await CreateHandlerAndAddToWindow<TabbedViewHandler>(tabbedPage, async handler =>
			{
				var appBar = GetAppBarLayout(handler);
				Assert.NotNull(appBar);

				await AssertEventually(() => GetAppBarBackgroundColor(appBar) == firstColor.ToPlatform().ToArgb());

				tabbedPage.BarBackgroundColor = secondColor;
				await AssertEventually(() => GetAppBarBackgroundColor(appBar) == secondColor.ToPlatform().ToArgb());
			});
		}

		[Fact]
		[Description("Top TabbedPage BarBackground should restore the native AppBar drawable when changing from gradient to solid color")]
		public async Task TopTabbedPageBarBackgroundRestoresNativeDrawableWhenChangingFromGradientToSolid()
		{
			if (!RuntimeFeature.UseMauiAndroidSystemBarBackgrounds)
				return;

			SetupBuilder();

			var solidColor = Colors.Blue;
			var tabbedPage = CreateBasicTabbedPage();
			tabbedPage.BarBackground = new LinearGradientBrush
			{
				StartPoint = new Point(0, 0),
				EndPoint = new Point(1, 0),
				GradientStops = new GradientStopCollection
				{
					new GradientStop { Color = Colors.Orange, Offset = 0 },
					new GradientStop { Color = Colors.Purple, Offset = 1 },
				}
			};
			tabbedPage.BarTextColor = Colors.Black;

			await CreateHandlerAndAddToWindow<TabbedViewHandler>(tabbedPage, async handler =>
			{
				var appBar = GetAppBarLayout(handler);
				Assert.NotNull(appBar);

				await AssertEventually(() => appBar.Background is GradientStrokeDrawable);

				tabbedPage.BarBackground = new SolidColorBrush(solidColor);

				await AssertEventually(() =>
					appBar.Background is not GradientStrokeDrawable &&
					GetAppBarBackgroundColor(appBar) == solidColor.ToPlatform().ToArgb());
			});
		}

		[Fact]
		[Description("Top TabbedPage BarBackgroundColor should still update after the active AppBar background drawable state is disposed")]
		public async Task TopTabbedPageBarBackgroundColorUpdatesAfterAppBarBackgroundStateDisposed()
		{
			if (!RuntimeFeature.UseMauiAndroidSystemBarBackgrounds)
				return;

			SetupBuilder();

			var firstColor = Colors.Orange;
			var secondColor = Colors.Blue;
			var tabbedPage = CreateBasicTabbedPage();
			tabbedPage.BarBackgroundColor = firstColor;
			tabbedPage.BarTextColor = Colors.Black;

			await CreateHandlerAndAddToWindow<TabbedViewHandler>(tabbedPage, async handler =>
			{
				var appBar = GetAppBarLayout(handler);
				Assert.NotNull(appBar);

				await AssertEventually(() => GetAppBarBackgroundColor(appBar) == firstColor.ToPlatform().ToArgb());

				var activeBackground = appBar.Background;
				var activeBackgroundState = activeBackground?.GetConstantState();
				appBar.Background = null;
				activeBackgroundState?.Dispose();
				activeBackground?.Dispose();

				tabbedPage.BarBackgroundColor = secondColor;

				await AssertEventually(() => GetAppBarBackgroundColor(appBar) == secondColor.ToPlatform().ToArgb());
			});
		}

		[Fact]
		[Description("A bottom chrome update made before the native view is attached should be applied after attachment")]
		public async Task BottomChromeUpdateBeforeAttachReplaysAfterAttachment()
		{
			if (!RuntimeFeature.UseMauiAndroidSystemBarBackgrounds || OperatingSystem.IsAndroidVersionAtLeast(35))
				return;

			SetupBuilder();

			var expectedColor = Colors.Green;
			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(new ContentPage()), async handler =>
			{
				var platformWindow = handler.PlatformView.Window;
				Assert.NotNull(platformWindow);
				var content = handler.PlatformView.FindViewById<global::Android.Views.ViewGroup>(global::Android.Resource.Id.Content);
				Assert.NotNull(content);
				var chromeView = new BottomNavigationView(handler.PlatformView);

#pragma warning disable CA1422 // This test only runs where Android still honors system bar color APIs.
				var originalColor = platformWindow.NavigationBarColor;
				platformWindow.SetNavigationBarColor(Colors.Red.ToPlatform());

				try
				{
					AndroidSystemChrome.UpdateBottomChrome(chromeView, new SolidColorBrush(expectedColor));
					Assert.Equal(Colors.Red.ToPlatform().ToArgb(), platformWindow.NavigationBarColor);

					content.AddView(chromeView);
					await AssertEventually(() => platformWindow.NavigationBarColor == expectedColor.ToPlatform().ToArgb());
				}
				finally
				{
					content.RemoveView(chromeView);
					platformWindow.SetNavigationBarColor(new global::Android.Graphics.Color(originalColor));
					chromeView.Dispose();
				}
#pragma warning restore CA1422
			});
		}

		[Fact]
		[Description("A late-loading selected bottom-tab icon should use the bar's current tint, not the tint captured at startup (Issue 40405)")]
		public async Task LateLoadingSelectedBottomTabIconUsesCurrentBarTint()
		{
			SetupBuilder();

			// The icon stream is held back so the icon-load callback runs only after
			// the native bar tint has changed, as with Shell applying its configured tint.
			var iconGate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
			var iconBytes = CreateSolidPng(global::Android.Graphics.Color.White);

			var delayedIcon = new StreamImageSource
			{
				Stream = async _ =>
				{
					await iconGate.Task;
					return new System.IO.MemoryStream(iconBytes);
				}
			};

			var tabbedPage = CreateBasicTabbedPage(bottomTabs: true, pages: new[]
			{
		new ContentPage { Title = "Page 1", IconImageSource = delayedIcon },
		new ContentPage { Title = "Page 2" }
		});

			// Deliberately set neither SelectedTabColor nor UnselectedTabColor.
			// Without them, the fix must fall back to the bar's *current* tint.

			await CreateHandlerAndAddToWindow<TabbedViewHandler>(tabbedPage, async handler =>
			{
				var bottomNav = GetBottomNavigationView(handler);
				Assert.NotNull(bottomNav);

				// Native bar tint changes while the selected tab's icon is still loading.
				var orange = Colors.Orange.ToPlatform();
				bottomNav.ItemIconTintList = new global::Android.Content.Res.ColorStateList(
				new[]
			{
		new[] { global::Android.Resource.Attribute.StateChecked },
		Array.Empty<int>()
			},
				new[] { orange.ToArgb(), global::Android.Graphics.Color.Gray.ToArgb() });

				// Let the icon finish loading. Its callback re-applies the item tint.
				iconGate.SetResult(true);

				var menuItem = bottomNav.Menu.GetItem(0);
				await AssertEventually(() => menuItem.Icon is not null, message: "Tab icon never loaded.");

				// The selected icon must render with the bar's current (orange) tint,
				// not the tint captured when the tabs were first set up.
				await ValidateTabBarIconColor(tabbedPage, "Page 1", Colors.Orange, true);
			});

			static byte[] CreateSolidPng(global::Android.Graphics.Color color)
			{
				using var bitmap = global::Android.Graphics.Bitmap.CreateBitmap(
					48, 48, global::Android.Graphics.Bitmap.Config.Argb8888);
				bitmap.EraseColor(color);
				using var stream = new System.IO.MemoryStream();
				bitmap.Compress(global::Android.Graphics.Bitmap.CompressFormat.Png, 100, stream);
				return stream.ToArray();
			}
		}

		[Fact]
		[Description("BottomNavigationView should extend to screen bottom in Edge-to-Edge mode (Issue 33344)")]
		public async Task BottomNavigationViewExtendsToScreenBottom()
		{
			SetupBuilder();

			var tabbedPage = new TabbedPage
			{
				Children =
				{
					new ContentPage() { Title = "Page1" },
					new ContentPage() { Title = "Page2" }
				},
				BarBackgroundColor = Colors.Orange
			};

			Microsoft.Maui.Controls.PlatformConfiguration.AndroidSpecific.TabbedPage
				.SetToolbarPlacement(tabbedPage, Microsoft.Maui.Controls.PlatformConfiguration.AndroidSpecific.ToolbarPlacement.Bottom);

			await CreateHandlerAndAddToWindow<TabbedViewHandler>(tabbedPage, async handler =>
			{
				var bottomNavView = GetBottomNavigationView(handler);
				Assert.NotNull(bottomNavView);

				// Wait for layout to complete
				await AssertEventually(() => bottomNavView.Height > 0);

				var location = new int[2];
				bottomNavView.GetLocationOnScreen(location);
				var bottomNavBottom = location[1] + bottomNavView.Height;

				var decorView = MauiContext.Context.GetActivity()?.Window?.DecorView;
				Assert.NotNull(decorView);

				decorView.GetLocationOnScreen(location);
				var screenHeight = location[1] + decorView.Height;

				Assert.True(Math.Abs(screenHeight - bottomNavBottom) < 2,
					$"BottomNavigationView should extend to screen bottom. Expected bottom at {screenHeight}px, but was at {bottomNavBottom}px (gap of {screenHeight - bottomNavBottom}px)");
			});
		}

		[Theory(DisplayName = "Back-to-back PushAsync does not leak tabs (Issue 35331)")]
		[InlineData(true)]
		[InlineData(false)]
		public async Task BackToBackPushAsyncDoesNotLeakTabs(bool bottomTabs)
		{
			SetupBuilder();

			var tabbedPage = CreateBasicTabbedPage(bottomTabs, pages: new[]
			{
				new ContentPage() { Title = "Tab 1" },
				new ContentPage() { Title = "Tab 2" }
			});

			var navPage = new NavigationPage(tabbedPage);

			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(navPage), async (handler) =>
			{
				await OnNavigatedToAsync(tabbedPage.CurrentPage);

				// Push two pages back-to-back. The first push triggers
				// TabbedPage.Disappearing → RemoveTabs(). The second push
				// must not break state even though _tabLayoutFragment is
				// already null after the first RemoveTabs().
				var page1 = new ContentPage { Title = "Detail 1" };
				await navPage.PushAsync(page1);
				await OnNavigatedToAsync(page1);

				var page2 = new ContentPage { Title = "Detail 2" };
				await navPage.PushAsync(page2);
				await OnNavigatedToAsync(page2);

				// Pop back to the first detail page
				await navPage.PopAsync();
				await OnNavigatedToAsync(page1);

				// Pop back to the TabbedPage — tabs should be restored
				await navPage.PopAsync();
				await OnNavigatedToAsync(tabbedPage.CurrentPage);

				// Verify tabs are visible again
				if (bottomTabs)
				{
					var bottomNav = GetBottomNavigationView(tabbedPage.Handler as IPlatformViewHandler);
					Assert.NotNull(bottomNav);
					Assert.True(bottomNav.Visibility == global::Android.Views.ViewStates.Visible,
						"BottomNavigationView should be visible after popping back to TabbedPage");
				}
			});
		}

		BottomNavigationView GetBottomNavigationView(IPlatformViewHandler tabViewHandler)
		{
			var layout = tabViewHandler.PlatformView.FindParent((view) => view is CoordinatorLayout)
				as CoordinatorLayout;

			return layout.GetFirstChildOfType<BottomNavigationView>();
		}

		AppBarLayout GetAppBarLayout(IPlatformViewHandler tabViewHandler)
		{
			var layout = tabViewHandler.PlatformView.FindParent((view) => view is CoordinatorLayout)
				as CoordinatorLayout;

			return layout.GetFirstChildOfType<AppBarLayout>();
		}

		static int GetAppBarBackgroundColor(AppBarLayout appBar)
		{
			if (ViewCompat.GetBackgroundTintList(appBar) is { } backgroundTint)
			{
				return backgroundTint.GetColorForState(
					appBar.GetDrawableState(),
					new global::Android.Graphics.Color(backgroundTint.DefaultColor));
			}

			return appBar.Background switch
			{
				ColorDrawable colorDrawable => colorDrawable.Color.ToArgb(),
				MaterialShapeDrawable materialShapeDrawable when materialShapeDrawable.FillColor is not null =>
					materialShapeDrawable.FillColor.GetColorForState(
						appBar.GetDrawableState(),
						new global::Android.Graphics.Color(materialShapeDrawable.FillColor.DefaultColor)),
				_ => throw new XunitException($"Expected AppBar background to be {nameof(ColorDrawable)} or {nameof(MaterialShapeDrawable)}, but was {appBar.Background?.GetType().FullName ?? "null"}.")
			};
		}

		async Task ValidateTabBarIconColor(
			TabbedPage tabbedPage,
			string tabText,
			Color iconColor,
			bool hasColor)
		{
			if (hasColor)
			{
				await AssertionExtensions.AssertTabItemIconContainsColor(
					GetBottomNavigationView((tabbedPage.Handler as IPlatformViewHandler)),
					tabText, iconColor, MauiContext);
			}
			else
			{
				await AssertionExtensions.AssertTabItemIconDoesNotContainColor(
					GetBottomNavigationView((tabbedPage.Handler as IPlatformViewHandler)),
					tabText, iconColor, MauiContext);
			}
		}

		async Task ValidateTabBarTextColor(
			TabbedPage tabbedPage,
			string tabText,
			Color iconColor,
			bool hasColor)
		{
			if (hasColor)
			{
				await AssertionExtensions.AssertTabItemTextContainsColor(
					GetBottomNavigationView((tabbedPage.Handler as IPlatformViewHandler)),
					tabText, iconColor, MauiContext);
			}
			else
			{
				await AssertionExtensions.AssertTabItemTextDoesNotContainColor(
					GetBottomNavigationView((tabbedPage.Handler as IPlatformViewHandler)),
					tabText, iconColor, MauiContext);
			}
		}
	}
}
