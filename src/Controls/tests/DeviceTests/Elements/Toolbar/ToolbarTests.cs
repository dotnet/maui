using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Handlers;
using Microsoft.Maui.Controls.Handlers.Compatibility;
using Microsoft.Maui.DeviceTests.Stubs;
using Microsoft.Maui.DeviceTests.TestCases;
using Microsoft.Maui.Dispatching;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform;
using Xunit;
using Xunit.Sdk;
using static Microsoft.Maui.DeviceTests.AssertHelpers;

#if IOS || MACCATALYST
using TabbedRenderer = Microsoft.Maui.Controls.Handlers.Compatibility.TabbedRenderer;
#endif

namespace Microsoft.Maui.DeviceTests
{
	[Category(TestCategory.Toolbar)]
#if IOS || MACCATALYST
	[Trait(RendererHandlerVariant.NavigationViewVariantTraitName, RendererHandlerVariant.NavigationRenderer)] // See RendererHandlerVariant.cs
	// This base class exercises PhoneFlyoutPageRenderer on iOS/MacCatalyst; the
	// ToolbarTests_FlyoutViewHandler subclass overrides registration to exercise FlyoutViewHandler
	// instead, so every test below runs against both variants.
	[Trait(RendererHandlerVariant.FlyoutViewVariantTraitName, RendererHandlerVariant.PhoneFlyoutPageRenderer)] // See RendererHandlerVariant.cs
#endif
	// This base class exercises TabbedRenderer on iOS/MacCatalyst; the
	// ToolbarTests_TabbedViewHandler subclass overrides registration to exercise TabbedViewHandler
	// instead, so every test below runs against both variants.
	[Trait(RendererHandlerVariant.TabbedViewVariantTraitName, RendererHandlerVariant.TabbedRenderer)] // See RendererHandlerVariant.cs
	public partial class ToolbarTests : ControlsHandlerTestBase
	{
		protected virtual void SetupBuilder()
		{
			EnsureHandlerCreated(builder =>
			{
#if IOS || MACCATALYST
				builder.ConfigureImageSources(services =>
				{
					services.AddService<IControlledToolbarImageSource, ControlledToolbarImageSourceService>();
				});
#endif
				builder.ConfigureMauiHandlers(handlers =>
				{
					handlers.AddHandler(typeof(Controls.Label), typeof(LabelHandler));
					handlers.AddHandler(typeof(Controls.Toolbar), typeof(ToolbarHandler));
					RegisterFlyoutPageHandler(handlers);
					RegisterNavigationPageHandler(handlers);
					handlers.AddHandler<Page, PageHandler>();
					handlers.AddHandler<Controls.Window, WindowHandlerStub>();
					RegisterTabbedPageHandler(handlers);

					SetupShellHandlers(handlers);
				});
			});
		}

		// Extracted so an iOS/MacCatalyst-only subclass can swap in NavigationRenderer, letting
		// every ToolbarTests test run against both the NavigationPage renderer and handler.
		// See ToolbarNavigationHandlerTests.iOS.cs and RendererHandlerVariant.cs.
		protected virtual void RegisterNavigationPageHandler(IMauiHandlersCollection handlers)
		{
#if IOS || MACCATALYST
			handlers.AddHandler(typeof(Controls.NavigationPage), typeof(NavigationRenderer));
#else
			handlers.AddHandler(typeof(Controls.NavigationPage), typeof(NavigationViewHandler));
#endif
		}

		// The base class exercises PhoneFlyoutPageRenderer on iOS/MacCatalyst;
		// ToolbarTests_FlyoutViewHandler overrides this to exercise FlyoutViewHandler instead.
		protected virtual void RegisterFlyoutPageHandler(IMauiHandlersCollection handlers)
		{
#if IOS || MACCATALYST
			handlers.AddHandler(typeof(FlyoutPage), typeof(Microsoft.Maui.Controls.Handlers.Compatibility.PhoneFlyoutPageRenderer));
#else
			handlers.AddHandler(typeof(FlyoutPage), typeof(FlyoutViewHandler));
#endif
		}

		// The base class exercises TabbedRenderer on iOS/MacCatalyst; ToolbarTests_TabbedViewHandler
		// overrides this to exercise TabbedViewHandler instead.
		protected virtual void RegisterTabbedPageHandler(IMauiHandlersCollection handlers)
		{
#if IOS || MACCATALYST
			handlers.AddHandler(typeof(TabbedPage), typeof(TabbedRenderer));
#else
			handlers.AddHandler(typeof(TabbedPage), typeof(TabbedViewHandler));
#endif
		}

		[Theory]
		[InlineData(false)]
#if IOS || MACCATALYST
		[InlineData(true)]
#endif
		public async Task BoundToolbarGroupUpdatesNativeOverflow(bool useShell)
		{
			SetupBuilder();
			var source = new Entry { Text = "edit" };
			var first = new ToolbarItem { Text = "Edit", Order = ToolbarItemOrder.Secondary, Group = "edit" };
			var primary = new ToolbarItem { Text = "Primary", Order = ToolbarItemOrder.Primary, Priority = 1, Group = "edit" };
			var hidden = new ToolbarItem { Text = "Hidden", Order = ToolbarItemOrder.Secondary, Priority = 2, IsVisible = false, Group = "edit" };
			var second = new ToolbarItem { Text = "Share", Order = ToolbarItemOrder.Secondary, Priority = 3 };
			second.SetBinding(ToolbarItem.GroupProperty, static (Entry entry) => entry.Text, source: source);
			var page = new ContentPage { ToolbarItems = { first, primary, hidden, second } };
			Page rootPage = useShell
				? new Shell { CurrentItem = page, FlyoutBehavior = FlyoutBehavior.Disabled }
				: new NavigationPage(page);

			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(rootPage), async handler =>
			{
				await OnLoadedAsync(page);
				Assert.Equal("edit", second.Group);
				await ExpectGroups(false, "Matching initial groups did not produce a single overflow section.");

				source.Text = "share";
				Assert.Equal("share", second.Group);
				await ExpectGroups(true, "Changing the bound group did not split the two secondary actions.");

				source.Text = "edit";
				Assert.Equal("edit", second.Group);
				await ExpectGroups(false, "Matching bound groups did not merge the two secondary actions.");

				var mergedOverflow = GetNativeOverflowIdentity(handler);
				primary.Group = "primary";
				// Let any queued native toolbar update run before asserting the menu is unchanged.
				await page.Dispatcher.DispatchAsync(() => { });
				await ExpectGroups(false, "Changing a primary group affected the secondary actions.");
				Assert.Equal(mergedOverflow, GetNativeOverflowIdentity(handler));

				hidden.Group = "hidden";
				await page.Dispatcher.DispatchAsync(() => { });
				await ExpectGroups(false, "Changing a hidden group affected the secondary actions.");
				Assert.Equal(mergedOverflow, GetNativeOverflowIdentity(handler));

				source.Text = "share";
				await ExpectGroups(true, "Changing the bound group did not split the two secondary actions again.");

				async Task ExpectGroups(bool split, string message)
				{
					if (await Wait(() => NativeToolbarGroupsMatch(handler, first.Text, second.Text, split)))
						return;

#if ANDROID || IOS || MACCATALYST
					message += $" Native overflow: {DescribeNativeOverflow(handler)}.";
#endif
					Assert.Fail(message);
				}
			});
		}

#if !IOS && !MACCATALYST
		[Theory]
		[InlineData(ToolbarItemOrder.Primary)]
		[InlineData(ToolbarItemOrder.Secondary)]
		public async Task BoundToolbarItemVisibilityUpdatesNativeCommands(ToolbarItemOrder order)
		{
			SetupBuilder();
			var source = new Switch();
			var toggled = new ToolbarItem { Text = "Toggled", Priority = 0, Order = order };
			var neighbor = new ToolbarItem { Text = "Neighbor", Priority = 1, Order = order };
			toggled.SetBinding(ToolbarItem.IsVisibleProperty, nameof(Switch.IsToggled));
			var page = new ContentPage { BindingContext = source, ToolbarItems = { toggled, neighbor } };

			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(new NavigationPage(page)), handler =>
			{
				ToolbarItemsMatch(handler, neighbor);
				source.IsToggled = true;
				ToolbarItemsMatch(handler, toggled, neighbor);
				source.IsToggled = false;
				ToolbarItemsMatch(handler, neighbor);
				source.IsToggled = true;
				ToolbarItemsMatch(handler, toggled, neighbor);
				return Task.CompletedTask;
			});
		}

		[Fact(DisplayName = "Toolbar Items Map Correctly")]
		public async Task ToolbarItemsMapCorrectly()
		{
			SetupBuilder();
			var toolbarItem = new ToolbarItem() { Text = "Toolbar Item 1" };
			var navPage = new NavigationPage(new ContentPage()
			{
				ToolbarItems =
				{
					toolbarItem
				}
			});

			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(navPage), (handler) =>
			{
				ToolbarItemsMatch(handler, toolbarItem);
				return Task.CompletedTask;
			});
		}

		[Fact(DisplayName = "Toolbar Items Order Updates Correctly After Navigation")]
		public async Task ToolbarItemsOrderUpdatesCorrectlyAfterNavigation()
		{
			SetupBuilder();
			var toolbarItemFirstPage = new ToolbarItem() { Text = "Toolbar Item 1" };
			var toolbarItemSecondPage = new ToolbarItem() { Text = "Toolbar Item Second Page", Order = ToolbarItemOrder.Secondary };

			var navPage = new NavigationPage(new ContentPage()
			{
				ToolbarItems =
				{
					toolbarItemFirstPage
				}
			});

			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(navPage), async (handler) =>
			{
				await navPage.PushAsync(new ContentPage()
				{
					ToolbarItems =
					{
						toolbarItemSecondPage
					}
				});

				ToolbarItemsMatch(handler, GetExpectedToolbarItems(navPage));
				ToolbarItemsMatch(handler, toolbarItemSecondPage);
				await navPage.PopAsync();
				ToolbarItemsMatch(handler, GetExpectedToolbarItems(navPage));
				ToolbarItemsMatch(handler, toolbarItemFirstPage);
			});
		}
#endif

		[Fact(DisplayName = "Toolbar Title")]
		public async Task ToolbarTitle()
		{
			SetupBuilder();
			var navPage = new NavigationPage(new ContentPage()
			{
				Title = "Page Title"
			});

			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(navPage), (handler) =>
			{
				string title = GetToolbarTitle(handler);
				Assert.Equal("Page Title", title);
				return Task.CompletedTask;
			});
		}

		[Theory]
		[InlineData($"{nameof(FlyoutPage)}WithNavigationPage, {nameof(ContentPage)}, {nameof(FlyoutPage)}WithNavigationPage"
#if WINDOWS
			, Skip = "Currently Failing on Windows https://github.com/dotnet/maui/issues/15530"
#endif
			)]
		[InlineData($"{nameof(FlyoutPage)}WithNavigationPage, {nameof(FlyoutPage)}, {nameof(FlyoutPage)}WithNavigationPage"
#if WINDOWS
			, Skip = "Currently Failing on Windows https://github.com/dotnet/maui/issues/15530"
#endif
			)]
		[InlineData($"{nameof(FlyoutPage)}WithNavigationPage, {nameof(NavigationPage)}, {nameof(FlyoutPage)}WithNavigationPage"
#if WINDOWS
			, Skip = "Currently Failing on Windows https://github.com/dotnet/maui/issues/15530"
#endif
			)]
		[InlineData($"{nameof(Shell)}, {nameof(ContentPage)}, {nameof(Shell)}"
#if WINDOWS
			, Skip = "Currently Failing on  Windows https://github.com/dotnet/maui/issues/15530"
#endif
			)]
		[InlineData($"FlyoutPageWithNavigationPage, NavigationPageWithFlyoutPage, FlyoutPageWithNavigationPage"
#if WINDOWS
			, Skip = "Currently Failing on Windows https://github.com/dotnet/maui/issues/15530"
#endif
			)]
		public async Task ToolbarUpdatesCorrectlyWhenSwappingMainPageWithAlreadyUsedPage(string pages)
		{
			string[] pageSet = pages.Split(',');

			SetupBuilder();
			Dictionary<ControlsPageTypesTestCase, Page> createdPages
				= new Dictionary<ControlsPageTypesTestCase, Page>();

			var nextPage = GetPage(pageSet[0]);
			Window window = null!;

			await InvokeOnMainThreadAsync(() =>
			{
				// This reads DisplayInfo, so it needs main thread
				window = new Window(nextPage);
			});

			await CreateHandlerAndAddToWindow<IWindowHandler>(window, async (handler) =>
			{
				await OnLoadedAsync(window.Page);

				for (int i = 1; i < pageSet.Length; i++)
				{
					nextPage = GetPage(pageSet[i]);
					window.Page = nextPage;

					var currentPage = window.Page;

					currentPage = Controls.Platform.PageExtensions.GetCurrentPage(currentPage);

					await OnLoadedAsync(currentPage);

					var shouldHaveToolbar =
						pageSet[i].Contains("NavigationPage", StringComparison.OrdinalIgnoreCase) ||
						pageSet[i].Contains("Shell", StringComparison.OrdinalIgnoreCase);

					await AssertEventually(() => shouldHaveToolbar == IsNavigationBarVisible(currentPage.Handler));
					Assert.Equal(shouldHaveToolbar, IsNavigationBarVisible(currentPage.Handler));
				}
			});

			Page GetPage(string name)
			{
				var result = (ControlsPageTypesTestCase)Enum.Parse(typeof(ControlsPageTypesTestCase), name);

				if (!createdPages.ContainsKey(result))
					createdPages[result] = ControlsPageTypesTestCases.CreatePageType(result, new ContentPage()
					{
						Title = "Page Title",
						Content = new VerticalStackLayout()
						{
							new Label()
							{
								Text = "ToolbarUpdatesCorrectlyWhenSwappingMainPageWithAlreadyUsedPage"
							}
						}
					});

				return createdPages[result];
			}
		}

#if !IOS && !MACCATALYST
		[Theory(DisplayName = "Toolbar Recreates With New MauiContext")]
		[InlineData(nameof(FlyoutPage))]
		[InlineData(nameof(NavigationPage))]
		[InlineData(nameof(TabbedPage))]
		[InlineData(nameof(Shell))]
		public async Task ToolbarRecreatesWithNewMauiContext(string type)
		{
			SetupBuilder();
			Page page = null;

			if (type == nameof(FlyoutPage))
			{
				page = new FlyoutPage()
				{
					Detail = new NavigationPage(new ContentPage() { Title = "Detail" }),
					Flyout = new ContentPage() { Title = "Flyout" }
				};
			}
			else if (type == nameof(NavigationPage))
			{
				page = new NavigationPage(new ContentPage() { Title = "Nav Page" });
			}
			else if (type == nameof(TabbedPage))
			{
				page = new TabbedPage()
				{
					Children =
					{
						new NavigationPage(new ContentPage() { Title = "Tab Page 1" }),
						new NavigationPage(new ContentPage() { Title = "Tab Page 2" })
					}
				};
			}
			else if (type == nameof(Shell))
			{
				page = new Shell() { CurrentItem = new ContentPage() { Title = "Shell Page" } };
			}


			var window = new Window(page);

			var context1 = ContextStub.CreateNew(MauiContext);
			var context2 = ContextStub.CreateNew(MauiContext);

			await CreateHandlerAndAddToWindow<IWindowHandler>(window, (handler) =>
			{
				var toolbar = GetToolbar(handler);
				Assert.NotNull(toolbar);
				Assert.True(IsNavigationBarVisible(handler));
				return Task.CompletedTask;
			}, context1);

			await CreateHandlerAndAddToWindow<IWindowHandler>(window, (handler) =>
			{
				var toolbar = GetToolbar(handler);
				Assert.NotNull(toolbar);
				Assert.True(IsNavigationBarVisible(handler));
				return Task.CompletedTask;
			}, context2);
		}
#endif

		ToolbarItem[] GetExpectedToolbarItems(NavigationPage navPage)
		{
			return ((Toolbar)(navPage.Window as IToolbarElement).Toolbar).ToolbarItems.ToArray();
		}
	}
}
