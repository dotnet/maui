using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Handlers;
using Microsoft.Maui.Controls.Platform;
using Microsoft.Maui.DeviceTests.Stubs;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Xunit;
using static Microsoft.Maui.DeviceTests.AssertHelpers;
using NavigationView = Microsoft.UI.Xaml.Controls.NavigationView;
using WFrameworkElement = Microsoft.UI.Xaml.FrameworkElement;
using WNavigationViewItem = Microsoft.UI.Xaml.Controls.NavigationViewItem;
using WRectangleGeometry = Microsoft.UI.Xaml.Media.RectangleGeometry;
using WVisualTreeHelper = Microsoft.UI.Xaml.Media.VisualTreeHelper;


namespace Microsoft.Maui.DeviceTests
{
	[Category(TestCategory.Shell)]
	public partial class ShellTests : ControlsHandlerTestBase
	{
		[Theory]
		[InlineData(false, false, false)]
		[InlineData(true, false, false)]
		[InlineData(true, true, false)]
		[InlineData(true, true, true)]
		public async Task FlyoutIconForegroundChangeSupersedesPendingStreamLoad(bool returnsNullOnCancellation, bool startsUntinted, bool useUriService)
		{
			SetupBuilder(builder => builder.ConfigureImageSources(services => services.AddService<FlyoutUriImageSource, UriImageSourceService>()));

			await InvokeOnMainThreadAsync(async () =>
			{
				var provider = MauiContext.Services.GetRequiredService<IImageSourceServiceProvider>();
				var icon = new AnimatedIcon();
				var firstLoad = new TaskCompletionSource<CancellationToken>(TaskCreationOptions.RunContinuationsAsynchronously);
				var loadCount = 0;
				StreamImageSource source = useUriService ? new FlyoutUriImageSource() : new StreamImageSource();
				source.Stream = async token =>
				{
					if (++loadCount == 1)
					{
						firstLoad.SetResult(token);
						try
						{
							await Task.Delay(TimeSpan.FromSeconds(10), token);
						}
						catch (OperationCanceledException) when (returnsNullOnCancellation && token.IsCancellationRequested)
						{
							return null;
						}
					}

					return typeof(ShellTests).Assembly.GetManifestResourceStream("red-embedded.png");
				};

				var first = icon.UpdateFlyoutIconAsync(source, provider, startsUntinted ? null : Colors.Blue, cancelSupersededLoads: true);
				var firstToken = await firstLoad.Task.WaitAsync(TimeSpan.FromSeconds(5));
				await icon.UpdateFlyoutIconAsync(source, provider, Colors.Green, cancelSupersededLoads: true);
				await first;

				Assert.True(firstToken.IsCancellationRequested);
				Assert.IsType<Microsoft.UI.Xaml.Media.Imaging.WriteableBitmap>(
					Assert.IsType<ImageIconSource>(icon.FallbackIconSource).ImageSource);
			});
		}

		[Fact]
		public Task ReplacingUntintedFlyoutIconDoesNotCancelStreamFactory()
		{
			SetupBuilder();

			return InvokeOnMainThreadAsync(async () =>
			{
				var provider = MauiContext.Services.GetRequiredService<IImageSourceServiceProvider>();
				var icon = new AnimatedIcon();
				var firstLoad = new TaskCompletionSource<CancellationToken>(TaskCreationOptions.RunContinuationsAsynchronously);
				var finishLoad = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
				var source = ImageSource.FromStream(async token =>
				{
					firstLoad.SetResult(token);
					await finishLoad.Task.WaitAsync(TimeSpan.FromSeconds(10), token);
					return typeof(ShellTests).Assembly.GetManifestResourceStream("red-embedded.png");
				});

				var first = icon.UpdateFlyoutIconAsync(source, provider);
				var token = await firstLoad.Task.WaitAsync(TimeSpan.FromSeconds(5));
				await icon.UpdateFlyoutIconAsync(ImageSource.FromFile("red.png"), provider);
				var replacement = Assert.IsType<ImageIconSource>(icon.FallbackIconSource);
				var wasCancelled = token.IsCancellationRequested;
				finishLoad.SetResult();
				await first;

				Assert.False(wasCancelled);
				Assert.Same(replacement, icon.FallbackIconSource);
			});
		}

		[Theory]
		[InlineData(false, false, true)]
		[InlineData(true, false, true)]
		[InlineData(false, true, true)]
		[InlineData(true, true, true)]
		[InlineData(false, true, false)]
		[InlineData(true, true, false)]
		public Task FlyoutIconDecodeFailureOnlySurfacesForCurrentRequest(bool supersede, bool startsUntinted, bool useUriService)
		{
			SetupBuilder(builder => builder.ConfigureImageSources(services => services.AddService<FlyoutUriImageSource, UriImageSourceService>()));

			return InvokeOnMainThreadAsync(async () =>
			{
				var provider = MauiContext.Services.GetRequiredService<IImageSourceServiceProvider>();
				var icon = new AnimatedIcon();
				using var stream = new InvalidFlyoutImageStream();
				var loadCount = 0;
				StreamImageSource source = useUriService ? new FlyoutUriImageSource() : new StreamImageSource();
				source.Stream = _ => Task.FromResult<Stream>(++loadCount == 1
					? stream
					: typeof(ShellTests).Assembly.GetManifestResourceStream("red-embedded.png"));
				var pending = icon.UpdateFlyoutIconAsync(source, provider, startsUntinted ? null : Colors.Blue, cancelSupersededLoads: true);
				IconSource replacement = null;

				try
				{
					await stream.ReadStarted.Task.WaitAsync(TimeSpan.FromSeconds(10));
					Assert.False(pending.IsCompleted);
					if (supersede && startsUntinted)
					{
						await icon.UpdateFlyoutIconAsync(source, provider, Colors.Green, cancelSupersededLoads: true)
							.WaitAsync(TimeSpan.FromSeconds(10));
						var fallback = Assert.IsType<ImageIconSource>(icon.FallbackIconSource);
						Assert.IsType<Microsoft.UI.Xaml.Media.Imaging.WriteableBitmap>(fallback.ImageSource);
						replacement = fallback;
					}
					else if (supersede)
					{
						await icon.UpdateFlyoutIconAsync(null, provider);
						replacement = Assert.IsType<FontIconSource>(icon.FallbackIconSource);
					}
				}
				finally
				{
					stream.FinishRead.TrySetResult();
				}

				if (supersede)
				{
					await pending.WaitAsync(TimeSpan.FromSeconds(10));
					Assert.Same(replacement, icon.FallbackIconSource);
				}
				else
				{
					var error = await Record.ExceptionAsync(() => pending.WaitAsync(TimeSpan.FromSeconds(10)));
					Assert.NotNull(error);
					Assert.IsNotType<TimeoutException>(error);
					Assert.IsNotAssignableFrom<OperationCanceledException>(error);
				}
			});
		}

		sealed class InvalidFlyoutImageStream() : MemoryStream(new byte[64])
		{
			public TaskCompletionSource ReadStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
			public TaskCompletionSource FinishRead { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

			public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
				ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

			public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
			{
				ReadStarted.TrySetResult();
				await FinishRead.Task.WaitAsync(cancellationToken);
				return base.Read(buffer.Span);
			}
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task FlyoutIconCurrentStreamLoadReportsMissingStream(bool tint)
		{
			SetupBuilder();

			return InvokeOnMainThreadAsync(async () =>
			{
				var provider = MauiContext.Services.GetRequiredService<IImageSourceServiceProvider>();
				var icon = new AnimatedIcon();
				var source = ImageSource.FromStream(() => null);

				var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => icon.UpdateFlyoutIconAsync(source, provider, tint ? Colors.Blue : null, cancelSupersededLoads: tint));
				Assert.Equal(tint ? "Unable to load flyout icon stream for tinting." : "Unable to load image stream.", exception.Message);
			});
		}

		sealed class FlyoutUriImageSource : StreamImageSource, IUriImageSource
		{
			public Uri Uri { get; } = new("https://example.com/flyout.png");
			public TimeSpan CacheValidity => TimeSpan.Zero;
			public bool CachingEnabled => false;
		}

		[Fact]
		public async Task OuterShellToolbarRestoredAfterNavigatingThroughNestedShell()
		{
			const string loginRoute = "Issue30109Login";
			const string nestedRoute = "Issue30109NestedShell";
			const string detailRoute = "Issue30109Detail";

			SetupBuilder();
			Routing.RegisterRoute(loginRoute, typeof(Issue30109LoginPage));
			Routing.RegisterRoute(nestedRoute, typeof(Issue30109NestedShell));
			Routing.RegisterRoute(detailRoute, typeof(Issue30109DetailPage));

			try
			{
				var shell = await CreateShellAsync(shell => shell.Items.Add(new ContentPage { Title = "Home" }));

				await CreateHandlerAndAddToWindow<ShellHandler>(shell, async handler =>
				{
					await shell.GoToAsync(loginRoute, false);
					await shell.GoToAsync(nestedRoute, false);
					var nestedShell = Assert.IsType<Issue30109NestedShell>(shell.CurrentPage);
					await AssertEventually(() => IsBackButtonVisible(handler) &&
						GetPlatformToolbar(handler) is { Title: "Role home" } toolbar &&
						ReferenceEquals(toolbar, ((IToolbarElement)nestedShell).Toolbar.Handler?.PlatformView),
						message: "The window header did not switch to the nested Shell toolbar with Back visible.");
					await shell.GoToAsync(detailRoute, false);

					Assert.IsType<Issue30109DetailPage>(shell.CurrentPage);
					await AssertEventually(() => IsBackButtonVisible(handler) && GetPlatformToolbar(handler).Title == "Detail");

					Assert.True(((IWindow)shell.Window).BackButtonClicked());
					await AssertEventually(() => shell.CurrentPage is Issue30109NestedShell);
					await AssertEventually(() => IsBackButtonVisible(handler));

					Assert.True(((IWindow)shell.Window).BackButtonClicked());
					await AssertEventually(() => shell.CurrentPage is Issue30109LoginPage);
					await AssertEventually(() => IsBackButtonVisible(handler) && GetPlatformToolbar(handler).Title == "Login");

					Assert.True(((IWindow)shell.Window).BackButtonClicked());
					await AssertEventually(() => shell.Navigation.NavigationStack.Count == 1);
					await AssertEventually(() => !IsBackButtonVisible(handler));
				});
			}
			finally
			{
				Routing.UnRegisterRoute(loginRoute);
				Routing.UnRegisterRoute(nestedRoute);
				Routing.UnRegisterRoute(detailRoute);
			}
		}

		public class Issue30109LoginPage : ContentPage
		{
			public Issue30109LoginPage() => Title = "Login";
		}

		public class Issue30109NestedShell : Shell
		{
			public Issue30109NestedShell()
			{
				Title = "Role shell";
				Items.Add(new ContentPage { Title = "Role home" });
			}
		}

		public class Issue30109DetailPage : ContentPage
		{
			public Issue30109DetailPage() => Title = "Detail";
		}

		static Task PushNestedShellAsync(Shell parent, Shell child)
		{
			// The Shell constructor assigns every instance the same route. Use the per-instance page route for a push.
			if (Routing.IsImplicit(child))
				child.ClearValue(Routing.RouteProperty);

			return parent.Navigation.PushAsync(child, false);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task SelectingTabBarWithoutVisibleTabsDefersNativeSwitch(bool addHiddenTab)
		{
			SetupBuilder();
			var shell = await CreateShellAsync(shell => shell.Items.Add(new ContentPage()));

			await CreateHandlerAndAddToWindow<ShellHandler>(shell, async handler =>
			{
				var page = new ContentPage();
				var tab = new Tab { IsVisible = false, Items = { new ShellContent { Content = page } } };
				var bar = new TabBar();
				if (addHiddenTab)
					bar.Items.Add(tab);

				var originalContent = Assert.IsType<MauiNavigationView>(handler.PlatformView.Content);
				Assert.True(originalContent.IsEnabled);
				shell.Items.Add(bar);
				shell.CurrentItem = bar;
				Assert.Same(bar, shell.CurrentItem);
				Assert.Same(originalContent, handler.PlatformView.Content);
				Assert.False(originalContent.IsEnabled);
				Assert.Null(bar.Handler);

				if (!addHiddenTab)
					bar.Items.Add(tab);
				tab.IsVisible = true;

				Assert.Same(page, shell.CurrentPage);
				Assert.True(Assert.IsType<MauiNavigationView>(handler.PlatformView.Content).IsEnabled);
				await AssertEventually(() => page.Handler?.PlatformView is WFrameworkElement { IsLoaded: true });
			});
		}

		[Fact]
		public async Task PendingTabBarIgnoresSelectionFromRetainedTabStrip()
		{
			SetupBuilder();
			var firstTab = new Tab { Title = "First", Items = { new ShellContent { Content = new ContentPage() } } };
			var secondTab = new Tab { Title = "Second", Items = { new ShellContent { Content = new ContentPage() } } };
			var original = new TabBar { Items = { firstTab, secondTab } };
			var pending = new TabBar();
			var shell = await CreateShellAsync(shell => shell.Items.Add(original));

			await CreateHandlerAndAddToWindow<ShellHandler>(shell, async handler =>
			{
				var navigationView = Assert.IsType<MauiNavigationView>(handler.PlatformView.Content);
				var models = (IEnumerable<NavigationViewItemViewModel>)navigationView.MenuItemsSource;
				var firstItem = models.Single(item => item.Data == firstTab);
				var secondItem = models.Single(item => item.Data == secondTab);
				Assert.Same(firstItem, navigationView.SelectedItem);
				shell.Items.Add(pending);
				shell.CurrentItem = pending;

				bool selectionDelivered = false;
				navigationView.SelectionChanged += (_, args) => selectionDelivered |= args.SelectedItem == secondItem;
				navigationView.SelectedItem = secondItem;

				await AssertEventually(() => selectionDelivered);
				Assert.Same(pending, shell.CurrentItem);
				Assert.Null(pending.CurrentItem);
				Assert.Same(firstTab, original.CurrentItem);

				shell.CurrentItem = original;
				Assert.Same(firstItem, navigationView.SelectedItem);
			});
		}

		[Fact]
		public async Task ReturningToRetainedTabBarRecreatesServicePage()
		{
			SetupBuilder(builder => builder.Services.AddTransient<ContentPage>());
			var content = new ShellContent { ContentTemplate = new Controls.DataTemplate(typeof(ContentPage)) };
			var original = new TabBar { Items = { new Tab { Items = { content } } } };
			var pending = new TabBar();
			var shell = await CreateShellAsync(shell => shell.Items.Add(original));

			await CreateHandlerAndAddToWindow<ShellHandler>(shell, async handler =>
			{
				var originalPage = Assert.IsType<ContentPage>(shell.CurrentPage);
				shell.Items.Add(pending);
				shell.CurrentItem = pending;
				Assert.Null(((IShellContentController)content).Page);

				shell.CurrentItem = original;

				var replacement = Assert.IsType<ContentPage>(shell.CurrentPage);
				Assert.NotSame(originalPage, replacement);
				await AssertEventually(() => replacement.Handler?.PlatformView is WFrameworkElement { IsLoaded: true });
			});
		}

		[Fact]
		public async Task DisconnectWhileTabBarIsPendingDisconnectsRemovedDisplayedBar()
		{
			SetupBuilder();
			var content = new ShellContent { Content = new ContentPage() };
			var tab = new Tab { Items = { content } };
			var original = new TabBar { Items = { tab } };
			var pending = new TabBar();
			var shell = await CreateShellAsync(shell => shell.Items.Add(original));

			await CreateHandlerAndAddToWindow<ShellHandler>(shell, handler =>
			{
				var itemHandler = Assert.IsType<ShellItemHandler>(original.Handler);
				var sectionHandler = Assert.IsType<ShellSectionHandler>(tab.Handler);
				shell.Items.Add(pending);
				shell.CurrentItem = pending;
				shell.Items.Remove(original);
				Assert.Null(original.Parent);
				Assert.Same(original, ((IElementHandler)itemHandler).VirtualView);

				((IElementHandler)handler).DisconnectHandler();

				Assert.Null(((IElementHandler)itemHandler).VirtualView);
				Assert.Null(((IElementHandler)sectionHandler).VirtualView);
				return Task.CompletedTask;
			});
		}

		[Fact]
		public async Task CachedItemsDoNotRetainRemovedDisplayedTabAfterShellDisconnects()
		{
			SetupBuilder();

			var (tab, items) = await RemoveDisplayedTabAndDisconnectShellAsync();

			await AssertionExtensions.WaitForGC(tab);
			GC.KeepAlive(items);
		}

		[Fact]
		public async Task ShellTabContainersAreNotReusedByAnotherShell()
		{
			SetupBuilder();
			var usedContainers = new List<WNavigationViewItem>();

			for (int i = 0; i < 3; i++)
			{
				var firstPage = new ContentPage();
				var secondPage = new ContentPage();
				var second = new ShellContent { Content = secondPage };
				var tab = new Tab { Items = { new ShellContent { Content = firstPage }, second } };
				var shell = await CreateShellAsync(shell => shell.Items.Add(new TabBar { Items = { tab } }));

				await CreateHandlerAndAddToWindow<ShellHandler>(shell, async _ =>
				{
					await AssertEventually(() => firstPage.Handler?.PlatformView is WFrameworkElement { IsLoaded: true });
					var navigationView = Assert.IsType<MauiNavigationView>(shell.CurrentItem.Handler.PlatformView);
					await AssertEventually(() => navigationView.TopNavMenuItemsHost?.TryGetElement(0) is WNavigationViewItem { IsLoaded: true });

					var container = (WNavigationViewItem)navigationView.TopNavMenuItemsHost.TryGetElement(0);
					Assert.DoesNotContain(container, usedContainers);
					usedContainers.Add(container);

					tab.CurrentItem = second;
					await AssertEventually(() => secondPage.Handler?.PlatformView is WFrameworkElement { IsLoaded: true });
				});
			}
		}

		[Theory]
		[InlineData(20)]
		[InlineData(100)]
		[InlineData(300)]
		public async Task ClearingAndRecreatingShellElementsWithSubTabsDoesNotCrash(int delay)
		{
			SetupBuilder();
			var model = new RecreateViewModel();
			var shell = await CreateShellAsync(shell =>
			{
				shell.BindingContext = model;
				PopulateRecreatedShell(shell);
			});

			await CreateHandlerAndAddToWindow<ShellHandler>(shell, async _ =>
			{
				await AssertEventually(() => shell.CurrentPage?.Handler?.PlatformView is WFrameworkElement { IsLoaded: true });
				model.Item3 = false;
				shell.FlyoutIsPresented = true;
				await Task.Delay(500);
				shell.FlyoutIsPresented = false;

				// The crash depends on timing, so one round isn't enough to catch it
				for (int i = 0; i < 15; i++)
				{
					await RecreateAsync(shell);
					await Task.Delay(delay);
					await RecreateAsync(shell);
					await AssertEventually(() => shell.CurrentPage?.Handler?.PlatformView is WFrameworkElement { IsLoaded: true });
				}
			});

			static async Task RecreateAsync(Shell shell)
			{
				shell.Items[0].Items[0].Items.Clear();
				await Task.Delay(10);
				shell.Items[0].Items.Clear();
				await Task.Delay(10);
				shell.Items.Clear();
				PopulateRecreatedShell(shell);
			}
		}

		static void PopulateRecreatedShell(Shell shell)
		{
			var page1 = CreatePage("Item Title Page");
			var item1 = AddPage(page1);
			var page2 = CreatePage("Item 2");
			var item2 = AddPage(page2);
			var item3 = AddPage(CreatePage("Item 3"));
			(item1.Title, item1.Route) = ("Item1 Flyout", "Item1");
			(item2.Title, item2.Route) = ("Item2 Flyout", "Item2");
			(item3.Title, item3.Route) = ("Item3 Flyout", "Item3");

			foreach (var title in new[] { "Top Tab 1", "Top Tab 2" })
			{
				var content = new ShellContent { Title = title, Content = new ContentPage { Title = title, Content = new Label { Text = title } }, AutomationId = title };
				shell.Items[0].Items[0].Items.Add(content);
				content.Route = title;
			}

			page1.SetBinding(Microsoft.Maui.Controls.Page.IsVisibleProperty, "Item1");
			page2.SetBinding(Microsoft.Maui.Controls.Page.IsVisibleProperty, "Item2");
			item3.SetBinding(Shell.FlyoutItemIsVisibleProperty, "Item3");
			shell.Items.Add(new MenuShellItem(new Microsoft.Maui.Controls.MenuItem { Text = "Hide Flyout" }));

			static ContentPage CreatePage(string title)
			{
				var layout = new VerticalStackLayout();
				for (int i = 0; i < 8; i++)
					layout.Add(new Microsoft.Maui.Controls.Button { Text = $"{title} {i}" });
				return new ContentPage { Title = title, Content = layout };
			}

			ShellItem AddPage(ContentPage page)
			{
				var item = new ShellItem { Title = page.Title };
				var section = new ShellSection();
				shell.Items.Add(item);
				item.Items.Add(section);
				section.Title = page.Title;
				section.Items.Add(new ShellContent { ContentTemplate = new Microsoft.Maui.Controls.DataTemplate(() => page), Title = page.Title, Route = page.Title });
				return item;
			}
		}

		class RecreateViewModel : System.ComponentModel.INotifyPropertyChanged
		{
			bool _item3 = true;
			public event System.ComponentModel.PropertyChangedEventHandler PropertyChanged;
			public bool Item1 => true;
			public bool Item2 => true;
			public bool Item3
			{
				get => _item3;
				set
				{
					_item3 = value;
					PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(nameof(Item3)));
				}
			}
		}

		[Fact]
		public async Task ShellUsesTabItemTemplateOverriddenByApp()
		{
			const string templateKey = "TabBarNavigationViewMenuItem";
			SetupBuilder();
			var page = new ContentPage();
			var shell = await CreateShellAsync(shell => shell.Items.Add(new TabBar { Items = { new ShellContent { Content = page } } }));

			await InvokeOnMainThreadAsync(async () =>
			{
				var resources = UI.Xaml.Application.Current.Resources;
				var template = (UI.Xaml.DataTemplate)Microsoft.UI.Xaml.Markup.XamlReader.Load(
					"<DataTemplate xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\"><NavigationViewItem /></DataTemplate>");
				resources[templateKey] = template;

				try
				{
					await CreateHandlerAndAddToWindow<ShellHandler>(shell, async _ =>
					{
						await AssertEventually(() => page.Handler?.PlatformView is WFrameworkElement { IsLoaded: true });
						var navigationView = Assert.IsType<MauiNavigationView>(shell.CurrentItem.Handler.PlatformView);
						Assert.Same(template, navigationView.MenuItemTemplate);
					});
				}
				finally
				{
					resources.Remove(templateKey);
				}
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task ShellDisconnectCompletesRemovalOfPreviouslyDisplayedTabContent(bool reuseContents)
		{
			SetupBuilder();
			var firstPage = new ContentPage();
			var secondPage = new ContentPage();
			var first = new ShellContent { Content = firstPage };
			var second = new ShellContent { Content = secondPage };
			var tab = new Tab { Items = { first, second } };
			var tabBar = new TabBar { Items = { tab } };
			var pending = new TabBar();
			var shell = await CreateShellAsync(shell => shell.Items.Add(tabBar));

			await CreateHandlerAndAddToWindow<ShellHandler>(shell, async handler =>
			{
				await AssertEventually(() => firstPage.Handler?.PlatformView is WFrameworkElement { IsLoaded: true });
				// The page can load before the native tab has applied its nested menu items.
				await AssertEventually(() =>
					tabBar.Handler?.PlatformView is MauiNavigationView { IsLoaded: true } navigationView &&
					GetNavigationViewItems(navigationView).Any(item =>
						item.IsLoaded && IsNavigationViewItemFor(item, tab) &&
						item.MenuItemsSource is IEnumerable<NavigationViewItemViewModel> contents &&
						contents.Any(content => content.Data == second)),
					message: "The native tab did not load the second ShellContent.");

				tab.CurrentItem = second;
				await AssertEventually(() => secondPage.Handler?.PlatformView is WFrameworkElement { IsLoaded: true });
				Assert.True(firstPage.IsPlatformEnabled);

				shell.Items.Add(pending);
				shell.CurrentItem = pending;
				Assert.Same(pending, shell.CurrentItem);
				tab.Items.Clear();
				Assert.True(tabBar.Items.Remove(tab));
				Assert.Same(tab, first.Parent);
				Assert.Same(tab, second.Parent);

				var bindingContext = new object();
				var destination = new Tab { BindingContext = bindingContext };
				Shell destinationShell = null;
				if (reuseContents)
				{
					var activeTab = new Tab { Items = { new ShellContent { Content = new ContentPage() } } };
					var destinationBar = new TabBar { Items = { activeTab, destination } };
					destinationShell = new Shell { Items = { destinationBar } };
					destination.Items.Add(first);
					destination.Items.Add(second);
					Assert.Same(activeTab, destinationShell.CurrentItem.CurrentItem);
					Assert.Same(bindingContext, first.BindingContext);
					Assert.Same(bindingContext, second.BindingContext);
				}

				((IElementHandler)handler).DisconnectHandler();

				Assert.Null(secondPage.Handler);
				Assert.True(firstPage.IsPlatformEnabled);
				if (reuseContents)
				{
					Assert.Same(destination, first.Parent);
					Assert.Same(destination, second.Parent);
					Assert.Same(bindingContext, first.BindingContext);
					Assert.Same(bindingContext, second.BindingContext);
					GC.KeepAlive(destinationShell);
				}
				else
				{
					Assert.Null(first.Parent);
					Assert.Null(second.Parent);
				}
			});
		}

		[Fact]
		public async Task ShellDisconnectDoesNotDisconnectRehostedPage()
		{
			SetupBuilder();
			var page = new ContentPage();
			var content = new ShellContent { Content = page };
			var tab = new Tab { Items = { content } };
			var tabBar = new TabBar { Items = { tab } };
			var shell = await CreateShellAsync(shell => shell.Items.Add(tabBar));

			await CreateHandlerAndAddToWindow<ShellHandler>(shell, async handler =>
			{
				await AssertEventually(() => page.Handler?.PlatformView is WFrameworkElement { IsLoaded: true });
				var oldHandler = page.Handler;
				var pending = new TabBar();
				shell.Items.Add(pending);
				shell.CurrentItem = pending;
				tab.Items.Clear();
				Assert.True(tabBar.Items.Remove(tab));
				Assert.Same(tab, Assert.IsType<ShellSectionHandler>(tab.Handler).VirtualView);

				var destination = new Tab { Items = { content } };
				var newHandler = page.ToHandler(new MauiContext(handler.MauiContext.Services));
				Assert.NotSame(oldHandler, newHandler);
				try
				{
					((IElementHandler)handler).DisconnectHandler();

					Assert.Same(destination, content.Parent);
					Assert.Same(newHandler, page.Handler);
				}
				finally
				{
					newHandler.DisconnectHandler();
				}
			});
		}

		[Fact]
		public async Task SwitchingTabsCompletesDeferredRemovalFromPreviousTab()
		{
			SetupBuilder();
			var firstPage = new ContentPage();
			var secondPage = new ContentPage();
			var first = new ShellContent { Content = firstPage };
			var second = new ShellContent { Content = secondPage };
			var tab = new Tab { Items = { first, second } };
			var nextPage = new ContentPage();
			var nextTab = new Tab { Items = { new ShellContent { Content = nextPage } } };
			var tabBar = new TabBar { Items = { tab, nextTab } };
			var shell = await CreateShellAsync(shell => shell.Items.Add(tabBar));

			await CreateHandlerAndAddToWindow<ShellHandler>(shell, async _ =>
			{
				await AssertEventually(() => firstPage.Handler?.PlatformView is WFrameworkElement { IsLoaded: true });
				tab.CurrentItem = second;
				await AssertEventually(() => secondPage.Handler?.PlatformView is WFrameworkElement { IsLoaded: true });
				var secondHandler = secondPage.Handler;
				Assert.True(tab.Items.Remove(first));
				Assert.Same(tab, first.Parent);

				tabBar.CurrentItem = nextTab;
				await AssertEventually(() => nextPage.Handler?.PlatformView is WFrameworkElement { IsLoaded: true });

				Assert.Null(tab.Handler);
				Assert.True(firstPage.IsPlatformEnabled);
				Assert.Null(first.Parent);
				Assert.Same(secondHandler, secondPage.Handler);
				Assert.True(tabBar.Items.Remove(tab));
			});
		}

		[Fact]
		public async Task ShellDisconnectCompletesRemovalOfOffStackContentInDeclaredTab()
		{
			SetupBuilder();
			var firstPage = new ContentPage();
			var secondPage = new ContentPage();
			var first = new ShellContent { Content = firstPage };
			var second = new ShellContent { Content = secondPage };
			var tab = new Tab { Items = { first, second } };
			var tabBar = new TabBar { Items = { tab } };
			var shell = await CreateShellAsync(shell => shell.Items.Add(tabBar));

			await CreateHandlerAndAddToWindow<ShellHandler>(shell, async handler =>
			{
				await AssertEventually(() => firstPage.Handler?.PlatformView is WFrameworkElement { IsLoaded: true });
				tab.CurrentItem = second;
				await AssertEventually(() => secondPage.Handler?.PlatformView is WFrameworkElement { IsLoaded: true });

				Assert.True(tab.Items.Remove(first));
				Assert.Same(tab, first.Parent);
				Assert.Same(tabBar, tab.Parent);
				Assert.Same(second, tab.CurrentItem);

				((IElementHandler)handler).DisconnectHandler();

				Assert.True(firstPage.IsPlatformEnabled);
				Assert.Null(first.Parent);
			});
		}

		async Task<(WeakReference Tab, IList<ShellContent> Items)> RemoveDisplayedTabAndDisconnectShellAsync()
		{
			var shell = await CreateShellAsync(shell =>
			{
				shell.Items.Add(new TabBar
				{
					Items = { new Tab { Items = { new ShellContent { Content = new ContentPage() } } } }
				});
			});

			(WeakReference Tab, IList<ShellContent> Items) result = default;
			await CreateHandlerAndAddToWindow<ShellHandler>(shell, handler =>
			{
				result = RemoveDisplayedTabAndDisconnectShell(handler, shell);
				return Task.CompletedTask;
			});
			return result;
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		static (WeakReference Tab, IList<ShellContent> Items) RemoveDisplayedTabAndDisconnectShell(ShellHandler handler, Shell shell)
		{
			var tabBar = Assert.IsType<TabBar>(shell.CurrentItem);
			var tab = Assert.IsType<Tab>(tabBar.CurrentItem);
			var items = tab.Items;
			var content = Assert.Single(items);
			var page = Assert.IsType<ContentPage>(content.Content);
			var sectionHandler = Assert.IsType<ShellSectionHandler>(tab.Handler);

			var pending = new TabBar();
			shell.Items.Add(pending);
			shell.CurrentItem = pending;
			Assert.Same(pending, shell.CurrentItem);
			items.Clear();
			Assert.Empty(items);
			Assert.True(tabBar.Items.Remove(tab));
			Assert.Null(tab.Parent);
			Assert.Null(tabBar.CurrentItem);
			Assert.Same(tab, ((IElementHandler)sectionHandler).VirtualView);
			Assert.NotNull(page.Handler);
			Assert.Same(tab, content.Parent);

			((IElementHandler)handler).DisconnectHandler();

			Assert.Null(((IElementHandler)sectionHandler).VirtualView);
			Assert.Null(page.Handler);
			Assert.Null(content.Parent);
			return (new WeakReference(tab), items);
		}

		[Fact]
		public async Task FlyoutItemPreparedWithoutShellHandlerIsIgnored()
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var item = new FlyoutItem { Title = "Item", Items = { new ShellContent { Content = new ContentPage() } } };
				var shell = new Shell { Items = { item } };
				Assert.Null(shell.Handler);
				var childCount = ((IElementController)item).LogicalChildren.Count;

				var flyoutItemView = new ShellFlyoutItemView { DataContext = item };

				Assert.Null(flyoutItemView.Content);
				Assert.Equal(childCount, ((IElementController)item).LogicalChildren.Count);
			});
		}

		[Fact]
		public async Task ShellNavigationIgnoresCallbackAfterHandlerDisconnects()
		{
			SetupBuilder();
			var shell = await CreateShellAsync(shell => shell.Items.Add(new ContentPage()));

			await CreateHandlerAndAddToWindow<ShellHandler>(shell, async handler =>
			{
				void DisconnectOnNavigation(object sender, ShellNavigatedEventArgs args) =>
					((IElementHandler)handler).DisconnectHandler();

				shell.Navigated += DisconnectOnNavigation;
				try
				{
					// Move the handler's callback after the app subscriber on the same Shell.
					handler.SetVirtualView(shell);
					await shell.Navigation.PushAsync(new ContentPage(), false);
					Assert.Null(((IElementHandler)handler).VirtualView);
				}
				finally
				{
					shell.Navigated -= DisconnectOnNavigation;
				}
			});
		}

		[Fact]
		public async Task RetainedNestedShellRestoresDetailToolbarAndPopsInnerStackFirst()
		{
			SetupBuilder();
			var shell = await CreateShellAsync(shell => shell.Items.Add(new ContentPage { Title = "Home" }));
			var nestedRoot = new ContentPage { Title = "Nested root" };
			var nestedShell = new Shell { Title = "Nested shell", Items = { nestedRoot } };
			var detail = new ContentPage { Title = "Nested detail" };
			var cover = new ContentPage { Title = "Outer detail" };
			var titleView = new Label { Text = "Nested root title view" };
			Shell.SetTitleView(nestedRoot, titleView);

			await CreateHandlerAndAddToWindow<ShellHandler>(shell, async handler =>
			{
				await PushNestedShellAsync(shell, nestedShell);
				await AssertEventually(ShowsNestedRootTitleView);
				Shell.SetNavBarIsVisible(nestedRoot, false);
				await AssertEventually(() => !IsNavigationBarVisible(handler) && IsBackButtonVisible(handler));
				Shell.SetNavBarIsVisible(nestedRoot, true);
				await AssertEventually(() => IsNavigationBarVisible(handler));
				await nestedShell.Navigation.PushAsync(detail, false);
				await AssertEventually(() => IsBackButtonVisible(handler) && GetPlatformToolbar(handler)?.Title == detail.Title);

				await shell.Navigation.PushAsync(cover, false);
				await AssertEventually(() => GetPlatformToolbar(handler)?.Title == cover.Title);
				Assert.Same(cover, await shell.Navigation.PopAsync(false));
				await AssertEventually(() => IsBackButtonVisible(handler) && GetPlatformToolbar(handler)?.Title == detail.Title);

				var backBehavior = new BackButtonBehavior { IsVisible = false, IsEnabled = false };
				Shell.SetBackButtonBehavior(shell, backBehavior);
				await AssertEventually(() => IsBackButtonVisible(handler) &&
					GetPlatformToolbar(handler) is { IsBackEnabled: true } toolbar && toolbar.Title == detail.Title);

				Assert.True(((IWindow)shell.Window).BackButtonClicked());
				await AssertEventually(() => nestedShell.Navigation.NavigationStack.Count == 1);
				Assert.Same(nestedShell, shell.CurrentPage);
				await AssertEventually(() => HasNestedRootTitleView() && !IsBackButtonVisible(handler));

				backBehavior.IsVisible = true;
				await AssertEventually(() => IsBackButtonVisible(handler) &&
					GetPlatformToolbar(handler) is { IsBackEnabled: false });
				backBehavior.IsEnabled = true;
				await AssertEventually(() => GetPlatformToolbar(handler) is { IsBackEnabled: true });

				Assert.True(((IWindow)shell.Window).BackButtonClicked());
				await AssertEventually(() => shell.Navigation.NavigationStack.Count == 1 &&
					!IsBackButtonVisible(handler) && GetPlatformToolbar(handler)?.Title == "Home");

				bool ShowsNestedRootTitleView() =>
					IsBackButtonVisible(handler) && HasNestedRootTitleView();

				bool HasNestedRootTitleView() =>
					titleView.Handler?.PlatformView is object platformTitleView &&
					ReferenceEquals(GetPlatformToolbar(handler)?.TitleView, platformTitleView);
			});
		}

		[Fact]
		public async Task NestedShellRootKeepsItsOwnBackButtonBehavior()
		{
			SetupBuilder();
			var shell = await CreateShellAsync(shell => shell.Items.Add(new ContentPage { Title = "Home" }));
			var outerCalls = 0;
			var outerBehavior = new BackButtonBehavior
			{
				AccessibilityLabel = "Outer back"
			};
			Shell.SetBackButtonBehavior(shell, outerBehavior);
			var nestedRoot = new ContentPage { Title = "Nested root" };
			var nestedShell = new Shell { Items = { nestedRoot } };
			var canGoBack = false;
			var nestedCalls = 0;
			var parameter = new object();
			var command = new Command(value =>
			{
				Assert.Same(parameter, value);
				nestedCalls++;
			}, _ => canGoBack);
			var rootBehavior = new BackButtonBehavior
			{
				IsVisible = false,
				Command = command,
				CommandParameter = parameter,
				AccessibilityLabel = "Nested back"
			};
			Shell.SetBackButtonBehavior(nestedRoot, rootBehavior);

			await CreateHandlerAndAddToWindow<ShellHandler>(shell, async handler =>
			{
				await PushNestedShellAsync(shell, nestedShell);
				await AssertEventually(() => GetPlatformToolbar(handler)?.Title == nestedRoot.Title &&
					!IsBackButtonVisible(handler) && HasBackLabel("Nested back"));

				rootBehavior.IsVisible = true;
				await AssertEventually(() => IsBackButtonVisible(handler) &&
					GetPlatformToolbar(handler) is { IsBackEnabled: false } &&
					HasBackLabel("Nested back"));

				var window = (IWindow)shell.Window;
				Assert.True(window.BackButtonClicked());
				Assert.Equal(0, nestedCalls);
				Assert.Equal(0, outerCalls);
				Assert.Same(nestedShell, shell.CurrentPage);

				outerBehavior.IsVisible = false;
				outerBehavior.IsEnabled = false;
				outerBehavior.AccessibilityLabel = "Updated outer back";
				await AssertEventually(() => IsBackButtonVisible(handler) &&
					GetPlatformToolbar(handler) is { IsBackEnabled: false } &&
					HasBackLabel("Nested back"));

				rootBehavior.AccessibilityLabel = "Updated nested back";
				canGoBack = true;
				command.ChangeCanExecute();
				await AssertEventually(() => IsBackButtonVisible(handler) &&
					GetPlatformToolbar(handler) is { IsBackEnabled: true } &&
					HasBackLabel("Updated nested back"));

				Assert.True(window.BackButtonClicked());
				Assert.Equal(1, nestedCalls);
				Assert.Equal(0, outerCalls);
				Assert.Same(nestedShell, shell.CurrentPage);

				// The command can become unavailable before the toolbar receives a notification.
				canGoBack = false;
				Assert.True(window.BackButtonClicked());
				Assert.Equal(1, nestedCalls);
				Assert.Equal(0, outerCalls);
				Assert.Same(nestedShell, shell.CurrentPage);

				outerBehavior.Command = new Command(() => outerCalls++);
				Shell.SetBackButtonBehavior(nestedRoot, new BackButtonBehavior { AccessibilityLabel = "Default nested back" });
				await AssertEventually(() => IsBackButtonVisible(handler) &&
					GetPlatformToolbar(handler) is { IsBackEnabled: false } &&
					HasBackLabel("Default nested back"));

				nestedRoot.ClearValue(Shell.BackButtonBehaviorProperty);
				await AssertEventually(() => !IsBackButtonVisible(handler));
				outerBehavior.IsVisible = true;
				await AssertEventually(() => IsBackButtonVisible(handler) &&
					GetPlatformToolbar(handler) is { IsBackEnabled: false } &&
					HasBackLabel("Updated outer back"));

				Assert.True(window.BackButtonClicked());
				Assert.Equal(0, outerCalls);
				Assert.Same(nestedShell, shell.CurrentPage);

				outerBehavior.IsEnabled = true;
				await AssertEventually(() => GetPlatformToolbar(handler) is { IsBackEnabled: true });
				Assert.True(window.BackButtonClicked());
				Assert.Equal(1, nestedCalls);
				Assert.Equal(1, outerCalls);
				Assert.Same(nestedShell, shell.CurrentPage);

				Shell.SetBackButtonBehavior(nestedRoot, new BackButtonBehavior());
				outerBehavior.Command = null;
				Assert.True(window.BackButtonClicked());
				await AssertEventually(() => shell.Navigation.NavigationStack.Count == 1 &&
					!IsBackButtonVisible(handler) && GetPlatformToolbar(handler)?.Title == "Home");
				Assert.Equal(1, outerCalls);

				bool HasBackLabel(string label) =>
					GetPlatformToolbar(handler)?.NavigationViewBackButton is { } backButton &&
					Microsoft.UI.Xaml.Automation.AutomationProperties.GetName(backButton) == label;
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task AppOwnedBackFromLabeledNestedRootPreservesOuterCommandUnlessOptedIn(bool nestedRootHasCommand)
		{
			const string switchName = "Microsoft.Maui.Controls.Windows.PreferNestedShellRootBackBehavior";
			SetupBuilder();
			var shell = await CreateShellAsync(shell => shell.Items.Add(new ContentPage()));
			var outerCalls = 0;
			var nestedCalls = 0;
			var canGoBack = true;
			var outerCommand = new Command(() => outerCalls++, () => canGoBack);
			var nestedRoot = new ContentPage { Title = "Nested root" };
			var nestedShell = new Shell { Items = { nestedRoot } };
			Shell.SetBackButtonBehavior(shell, new BackButtonBehavior { Command = outerCommand });
			Shell.SetBackButtonBehavior(nestedRoot, new BackButtonBehavior
			{
				AccessibilityLabel = "Nested back",
				Command = nestedRootHasCommand ? new Command(() => nestedCalls++) : null
			});

			await CreateHandlerAndAddToWindow<ShellHandler>(shell, async handler =>
			{
				await PushNestedShellAsync(shell, nestedShell);
				await AssertEventually(() => IsBackButtonVisible(handler) &&
					GetPlatformToolbar(handler)?.Title == nestedRoot.Title);

				Assert.True(shell.SendBackButtonPressed());
				Assert.Equal(1, outerCalls);
				Assert.Equal(0, nestedCalls);
				Assert.Same(nestedShell, shell.CurrentPage);

				canGoBack = false;
				outerCommand.ChangeCanExecute();
				await AssertEventually(() => ShowsNestedBack(false));

				var shellToolbar = Assert.IsType<ShellToolbar>(((IToolbarElement)shell).Toolbar);
				AppContext.TryGetSwitch(switchName, out var previous);
				AppContext.SetSwitch(switchName, true);
				try
				{
					shellToolbar.ApplyChanges();
					Assert.True(ShowsNestedBack(true));
					Assert.True(shell.SendBackButtonPressed());
					Assert.Equal(1, outerCalls);
					Assert.Equal(nestedRootHasCommand ? 1 : 0, nestedCalls);
				}
				finally
				{
					AppContext.SetSwitch(switchName, previous);
					shellToolbar.ApplyChanges();
				}

				if (nestedRootHasCommand)
					Assert.Same(nestedShell, shell.CurrentPage);
				else
					await AssertEventually(() => shell.Navigation.NavigationStack.Count == 1);

				bool ShowsNestedBack(bool enabled) =>
					IsBackButtonVisible(handler) &&
					GetPlatformToolbar(handler) is { NavigationViewBackButton: { } button } toolbar &&
					toolbar.Title == nestedRoot.Title && toolbar.IsBackEnabled == enabled &&
					Microsoft.UI.Xaml.Automation.AutomationProperties.GetName(button) == "Nested back";
			});
		}

		[Fact]
		public async Task AppOwnedBackFromNestedRootWithoutBehaviorUsesOuterCommandWhenOptedIn()
		{
			const string switchName = "Microsoft.Maui.Controls.Windows.PreferNestedShellRootBackBehavior";
			SetupBuilder();
			var shell = await CreateShellAsync(shell => shell.Items.Add(new ContentPage()));
			var outerCalls = 0;
			Shell.SetBackButtonBehavior(shell, new BackButtonBehavior { Command = new Command(() => outerCalls++) });
			var nestedRoot = new ContentPage { Title = "Nested root" };
			var nestedShell = new Shell { Items = { nestedRoot } };

			await CreateHandlerAndAddToWindow<ShellHandler>(shell, async handler =>
			{
				await PushNestedShellAsync(shell, nestedShell);
				await AssertEventually(() => ReferenceEquals(nestedShell, shell.CurrentPage) &&
					ReferenceEquals(nestedRoot, nestedShell.CurrentPage));

				AppContext.TryGetSwitch(switchName, out var previous);
				AppContext.SetSwitch(switchName, true);
				try
				{
					Assert.True(shell.SendBackButtonPressed());
					Assert.Equal(1, outerCalls);
					Assert.Same(nestedShell, shell.CurrentPage);
				}
				finally
				{
					AppContext.SetSwitch(switchName, previous);
				}
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task InheritedShellBackCommandRunsBeforeNestedShellOverride(bool commandOnIntermediateShell)
		{
			SetupBuilder();
			var shell = await CreateShellAsync(shell => shell.Items.Add(new ContentPage()));
			var calls = 0;
			var nestedShell = new BackInterceptingShell();
			var commandOwner = commandOnIntermediateShell ? nestedShell : shell;
			Shell.SetBackButtonBehavior(commandOwner, new BackButtonBehavior { Command = new Command(() => calls++) });
			var detailShell = commandOnIntermediateShell ? new Issue30109NestedShell() : nestedShell;
			var detail = new ContentPage { Title = "Nested detail" };

			await CreateHandlerAndAddToWindow<ShellHandler>(shell, async handler =>
			{
				await PushNestedShellAsync(shell, nestedShell);
				if (commandOnIntermediateShell)
					await PushNestedShellAsync(nestedShell, detailShell);
				await detailShell.Navigation.PushAsync(detail, false);
				await AssertEventually(() => GetPlatformToolbar(handler)?.Title == detail.Title);

				var window = (IWindow)shell.Window;
				Assert.True(window.BackButtonClicked());
				Assert.Equal(1, calls);
				Assert.Equal(0, nestedShell.BackCalls);
				Assert.Same(detail, detailShell.CurrentPage);

				var detailBehavior = new BackButtonBehavior { AccessibilityLabel = "Return" };
				Shell.SetBackButtonBehavior(detail, detailBehavior);
				await AssertEventually(() => GetPlatformToolbar(handler) is { IsBackEnabled: true, NavigationViewBackButton: { } button } &&
					Microsoft.UI.Xaml.Automation.AutomationProperties.GetName(button) == detailBehavior.AccessibilityLabel);
				Assert.True(window.BackButtonClicked());
				Assert.Equal(2, calls);
				Assert.Equal(0, nestedShell.BackCalls);
				Assert.Same(detail, detailShell.CurrentPage);

				detailBehavior.IsEnabled = false;
				await AssertEventually(() => GetPlatformToolbar(handler) is { IsBackEnabled: false });
			});
		}

		sealed class BackInterceptingShell : Issue30109NestedShell
		{
			public int BackCalls { get; private set; }

			protected override bool OnBackButtonPressed()
			{
				BackCalls++;
				return true;
			}
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(false, true)]
		[InlineData(true, true)]
		public async Task DirectNestedShellBackUsesEnclosingCommandOnlyWhenOptedIn(bool useEnclosingCommand, bool forwardToChildShell)
		{
			const string switchName = "Microsoft.Maui.Controls.Windows.UseEnclosingShellBackCommandForDirectBack";
			SetupBuilder();
			var shell = await CreateShellAsync(shell => shell.Items.Add(new ContentPage()));
			var outerCalls = 0;
			Shell.SetBackButtonBehavior(shell, new BackButtonBehavior { Command = new Command(() => outerCalls++) });
			var nestedShell = new Issue30109NestedShell();
			var detailShell = forwardToChildShell ? new Issue30109NestedShell() : nestedShell;
			var detail = new ContentPage { Title = "Nested detail" };

			await CreateHandlerAndAddToWindow<ShellHandler>(shell, async handler =>
			{
				await PushNestedShellAsync(shell, nestedShell);
				if (forwardToChildShell)
					await PushNestedShellAsync(nestedShell, detailShell);
				await detailShell.Navigation.PushAsync(detail, false);
				await AssertEventually(() => GetPlatformToolbar(handler)?.Title == detail.Title);

				AppContext.TryGetSwitch(switchName, out var previous);
				AppContext.SetSwitch(switchName, useEnclosingCommand);
				try
				{
					Assert.True(nestedShell.SendBackButtonPressed());
				}
				finally
				{
					AppContext.SetSwitch(switchName, previous);
				}

				Assert.Equal(useEnclosingCommand ? 1 : 0, outerCalls);
				if (useEnclosingCommand)
					Assert.Same(detail, detailShell.CurrentPage);
				else
					await AssertEventually(() => detailShell.Navigation.NavigationStack.Count == 1 && detailShell.CurrentPage != detail);

				Assert.Same(nestedShell, shell.CurrentPage);
				if (forwardToChildShell)
					Assert.Same(detailShell, nestedShell.CurrentPage);
			});
		}

		[Fact]
		public async Task ReentrantDirectBackDoesNotInheritForwardedBackOrigin()
		{
			const string switchName = "Microsoft.Maui.Controls.Windows.UseEnclosingShellBackCommandForDirectBack";
			const string forwardedSwitch = "Microsoft.Maui.Controls.Windows.RecheckEnclosingShellBackCommandForForwardedBack";
			SetupBuilder();
			var shell = await CreateShellAsync(shell => shell.Items.Add(new ContentPage()));
			var outerCalls = 0;
			var outerBehavior = new BackButtonBehavior();
			Shell.SetBackButtonBehavior(shell, outerBehavior);
			var nestedShell = new BackCallbackShell();
			nestedShell.BeforeBack = () =>
			{
				// Install the command after the outer Shell has forwarded Back to the override.
				outerBehavior.Command = new Command(() => outerCalls++);
				Assert.False(nestedShell.SendBackButtonPressed());
				Assert.Equal(0, outerCalls);
			};

			await CreateHandlerAndAddToWindow<ShellHandler>(shell, async handler =>
			{
				await PushNestedShellAsync(shell, nestedShell);
				await AssertEventually(() => IsBackButtonVisible(handler));

				AppContext.TryGetSwitch(switchName, out var previous);
				AppContext.TryGetSwitch(forwardedSwitch, out var previousForwarded);
				AppContext.SetSwitch(switchName, false);
				AppContext.SetSwitch(forwardedSwitch, true);
				try
				{
					Assert.True(((IWindow)shell.Window).BackButtonClicked());
					Assert.Equal(1, outerCalls);
					Assert.Same(nestedShell, shell.CurrentPage);
				}
				finally
				{
					AppContext.SetSwitch(forwardedSwitch, previousForwarded);
					AppContext.SetSwitch(switchName, previous);
				}
			});
		}

		[Theory]
		[InlineData(false, false, false)]
		[InlineData(true, false, false)]
		[InlineData(false, true, false)]
		[InlineData(true, true, false)]
		[InlineData(true, false, true)]
		[InlineData(true, true, true)]
		public async Task ForwardedBackRechecksNewEnclosingCommandOnlyWhenOptedIn(
			bool useEnclosingCommandForDirectBack, bool recheck, bool startInNestedShell)
		{
			const string directSwitch = "Microsoft.Maui.Controls.Windows.UseEnclosingShellBackCommandForDirectBack";
			const string forwardedSwitch = "Microsoft.Maui.Controls.Windows.RecheckEnclosingShellBackCommandForForwardedBack";
			SetupBuilder();
			var shell = await CreateShellAsync(shell => shell.Items.Add(new ContentPage()));
			var origin = startInNestedShell ? new Issue30109NestedShell() : shell;
			var nestedShell = new BackCallbackShell();
			var detail = new ContentPage { Title = "Nested detail" };
			var originCalls = 0;
			var originBehavior = new BackButtonBehavior();
			Shell.SetBackButtonBehavior(origin, originBehavior);
			nestedShell.BeforeBack = () => originBehavior.Command = new Command(() => originCalls++);

			await CreateHandlerAndAddToWindow<ShellHandler>(shell, async handler =>
			{
				if (startInNestedShell)
					await PushNestedShellAsync(shell, origin);
				await PushNestedShellAsync(origin, nestedShell);
				await nestedShell.Navigation.PushAsync(detail, false);
				await AssertEventually(() => GetPlatformToolbar(handler)?.Title == detail.Title);

				AppContext.TryGetSwitch(directSwitch, out var previousDirect);
				AppContext.TryGetSwitch(forwardedSwitch, out var previousForwarded);
				AppContext.SetSwitch(directSwitch, useEnclosingCommandForDirectBack);
				AppContext.SetSwitch(forwardedSwitch, recheck);
				try
				{
					Assert.True(origin.SendBackButtonPressed());
					Assert.Equal(recheck ? 1 : 0, originCalls);
					if (recheck)
						Assert.Same(detail, nestedShell.CurrentPage);
					else
						await AssertEventually(() => nestedShell.Navigation.NavigationStack.Count == 1 && nestedShell.CurrentPage != detail);
					Assert.Same(nestedShell, origin.CurrentPage);
				}
				finally
				{
					AppContext.SetSwitch(forwardedSwitch, previousForwarded);
					AppContext.SetSwitch(directSwitch, previousDirect);
				}
			});
		}

		[Fact]
		public async Task ForwardedBackFromNestedOriginDoesNotRecheckCommandAboveOrigin()
		{
			const string directSwitch = "Microsoft.Maui.Controls.Windows.UseEnclosingShellBackCommandForDirectBack";
			const string forwardedSwitch = "Microsoft.Maui.Controls.Windows.RecheckEnclosingShellBackCommandForForwardedBack";
			SetupBuilder();
			var outerShell = await CreateShellAsync(shell => shell.Items.Add(new ContentPage()));
			var origin = new Issue30109NestedShell();
			var detailShell = new Issue30109NestedShell();
			var detail = new ContentPage { Title = "Nested detail" };
			var outerCalls = 0;
			Shell.SetBackButtonBehavior(outerShell, new BackButtonBehavior { Command = new Command(() => outerCalls++) });

			await CreateHandlerAndAddToWindow<ShellHandler>(outerShell, async handler =>
			{
				await PushNestedShellAsync(outerShell, origin);
				await PushNestedShellAsync(origin, detailShell);
				await detailShell.Navigation.PushAsync(detail, false);
				await AssertEventually(() => GetPlatformToolbar(handler)?.Title == detail.Title);

				AppContext.TryGetSwitch(directSwitch, out var previousDirect);
				AppContext.TryGetSwitch(forwardedSwitch, out var previousForwarded);
				AppContext.SetSwitch(directSwitch, false);
				AppContext.SetSwitch(forwardedSwitch, true);
				try
				{
					Assert.True(origin.SendBackButtonPressed());
					Assert.Equal(0, outerCalls);
					await AssertEventually(() => detailShell.Navigation.NavigationStack.Count == 1 &&
						detailShell.CurrentPage != detail);
					Assert.Same(detailShell, origin.CurrentPage);
				}
				finally
				{
					AppContext.SetSwitch(forwardedSwitch, previousForwarded);
					AppContext.SetSwitch(directSwitch, previousDirect);
				}
			});
		}

		sealed class BackCallbackShell : Issue30109NestedShell
		{
			public Action BeforeBack { get; set; }

			protected override bool OnBackButtonPressed()
			{
				var callback = BeforeBack;
				BeforeBack = null;
				callback?.Invoke();
				return base.OnBackButtonPressed();
			}
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task NestedDetailUsesEnclosingBackPresentationOnlyWhenOptedIn(bool inheritPresentation)
		{
			const string switchName = "Microsoft.Maui.Controls.Windows.InheritEnclosingShellBackPresentationOnDetails";
			SetupBuilder();
			var shell = await CreateShellAsync(shell => shell.Items.Add(new ContentPage()));
			var root = new ContentPage { Title = "Nested root" };
			var nestedShell = new Shell { Items = { root } };
			var detail = new ContentPage { Title = "Nested detail" };
			var calls = 0;
			var behavior = new BackButtonBehavior
			{
				IsVisible = false,
				AccessibilityLabel = "Confirm exit",
				Command = new Command(() => calls++)
			};
			Shell.SetBackButtonBehavior(shell, behavior);

			await CreateHandlerAndAddToWindow<ShellHandler>(shell, async handler =>
			{
				AppContext.TryGetSwitch(switchName, out var previous);
				AppContext.SetSwitch(switchName, inheritPresentation);
				try
				{
					await PushNestedShellAsync(shell, nestedShell);
					await AssertEventually(() => GetPlatformToolbar(handler)?.Title == root.Title && !IsBackButtonVisible(handler));
					await nestedShell.Navigation.PushAsync(detail, false);
					await AssertEventually(() => GetPlatformToolbar(handler) is { NavigationViewBackButton: { } button } toolbar &&
						toolbar.Title == detail.Title &&
						IsBackButtonVisible(handler) == !inheritPresentation &&
						toolbar.IsBackEnabled == !inheritPresentation &&
						(Microsoft.UI.Xaml.Automation.AutomationProperties.GetName(button) == behavior.AccessibilityLabel) == inheritPresentation);

					if (inheritPresentation)
					{
						behavior.IsVisible = true;
						await AssertEventually(() => IsBackButtonVisible(handler) &&
							GetPlatformToolbar(handler) is { IsBackEnabled: true });
					}

					Assert.True(((IWindow)shell.Window).BackButtonClicked());
					Assert.Equal(1, calls);
					Assert.Same(detail, nestedShell.CurrentPage);

					behavior.IsEnabled = false;
					await AssertEventually(() => IsBackButtonVisible(handler) &&
						GetPlatformToolbar(handler) is { IsBackEnabled: false });
				}
				finally
				{
					AppContext.SetSwitch(switchName, previous);
				}
			});
		}

		[Fact]
		public async Task NestedDetailKeepsExplicitBackPresentationWithInheritanceEnabled()
		{
			const string switchName = "Microsoft.Maui.Controls.Windows.InheritEnclosingShellBackPresentationOnDetails";
			const string detailBackLabel = "Return to nested root";
			SetupBuilder();
			var shell = await CreateShellAsync(shell => shell.Items.Add(new ContentPage()));
			var nestedShell = new Issue30109NestedShell();
			var detail = new ContentPage { Title = "Nested detail" };
			var enclosingBehavior = new BackButtonBehavior
			{
				Command = new Command(() => { }),
				IsVisible = false,
				AccessibilityLabel = "Confirm exit"
			};
			Shell.SetBackButtonBehavior(shell, enclosingBehavior);
			Shell.SetBackButtonBehavior(detail, new BackButtonBehavior
			{
				IsVisible = true,
				AccessibilityLabel = detailBackLabel
			});

			await CreateHandlerAndAddToWindow<ShellHandler>(shell, async handler =>
			{
				AppContext.TryGetSwitch(switchName, out var previous);
				AppContext.SetSwitch(switchName, true);
				try
				{
					await PushNestedShellAsync(shell, nestedShell);
					await nestedShell.Navigation.PushAsync(detail, false);
					await AssertEventually(() => ShowsDetailBack(enabled: true));

					// The enabled-state change confirms the enclosing update reached the active toolbar.
					enclosingBehavior.IsEnabled = false;
					await AssertEventually(() => ShowsDetailBack(enabled: false));
				}
				finally
				{
					AppContext.SetSwitch(switchName, previous);
				}

				bool ShowsDetailBack(bool enabled) =>
					IsBackButtonVisible(handler) &&
					GetPlatformToolbar(handler) is { NavigationViewBackButton: { } button } toolbar &&
					toolbar.Title == detail.Title && toolbar.IsBackEnabled == enabled &&
					Microsoft.UI.Xaml.Automation.AutomationProperties.GetName(button) == detailBackLabel;
			});
		}

		[Fact]
		public async Task OuterShellBackCommandStillHandlesBackFromNestedDetail()
		{
			SetupBuilder();
			var shell = await CreateShellAsync(shell => shell.Items.Add(new ContentPage()));
			var calls = 0;
			var canGoBack = false;
			var command = new Command(() => calls++, () => canGoBack);
			Shell.SetBackButtonBehavior(shell, new BackButtonBehavior { Command = command });
			var nestedShell = new Issue30109NestedShell();
			var detail = new ContentPage { Title = "Nested detail" };

			await CreateHandlerAndAddToWindow<ShellHandler>(shell, async handler =>
			{
				await PushNestedShellAsync(shell, nestedShell);
				await nestedShell.Navigation.PushAsync(detail, false);
				await AssertEventually(() => ShowsDetailBack(false));

				var window = (IWindow)shell.Window;
				Assert.True(window.BackButtonClicked());
				Assert.Equal(0, calls);
				Assert.Same(detail, nestedShell.CurrentPage);

				canGoBack = true;
				command.ChangeCanExecute();
				await AssertEventually(() => ShowsDetailBack(true));
				Assert.True(window.BackButtonClicked());
				Assert.Equal(1, calls);
				Assert.Same(detail, nestedShell.CurrentPage);

				var detailBehavior = new BackButtonBehavior { AccessibilityLabel = "Return" };
				Shell.SetBackButtonBehavior(detail, detailBehavior);
				await AssertEventually(() => ShowsDetailBack(true));
				canGoBack = false;
				command.ChangeCanExecute();
				await AssertEventually(() => ShowsDetailBack(false));
				Assert.True(window.BackButtonClicked());
				Assert.Equal(1, calls);
				Assert.Same(detail, nestedShell.CurrentPage);

				var detailCalls = 0;
				var detailCanGoBack = true;
				var detailCommand = new Command(() => detailCalls++, () => detailCanGoBack);
				detailBehavior.Command = detailCommand;
				await AssertEventually(() => ShowsDetailBack(false));
				Assert.True(window.BackButtonClicked());
				Assert.Equal(1, calls);
				Assert.Equal(0, detailCalls);

				canGoBack = true;
				command.ChangeCanExecute();
				await AssertEventually(() => ShowsDetailBack(true));
				Assert.True(window.BackButtonClicked());
				Assert.Equal(2, calls);
				Assert.Equal(0, detailCalls);
				Assert.Same(detail, nestedShell.CurrentPage);

				detailCanGoBack = false;
				detailCommand.ChangeCanExecute();
				await AssertEventually(() => ShowsDetailBack(false));

				bool ShowsDetailBack(bool enabled) =>
					IsBackButtonVisible(handler) && GetPlatformToolbar(handler) is { } toolbar &&
					toolbar.Title == detail.Title && toolbar.IsBackEnabled == enabled;
			});
		}

		[Fact]
		public async Task NestedRootPrecedenceStillLetsOuterCommandHandleCompetingDetailCommand()
		{
			const string switchName = "Microsoft.Maui.Controls.Windows.PreferNestedShellRootBackBehavior";
			SetupBuilder();
			var shell = await CreateShellAsync(shell => shell.Items.Add(new ContentPage()));
			var outerCalls = 0;
			var detailCalls = 0;
			var outerEnabled = false;
			var outerCommand = new Command(() => outerCalls++, () => outerEnabled);
			var nestedShell = new Issue30109NestedShell();
			var detail = new ContentPage { Title = "Nested detail" };
			Shell.SetBackButtonBehavior(shell, new BackButtonBehavior { Command = outerCommand });
			Shell.SetBackButtonBehavior(detail, new BackButtonBehavior { Command = new Command(() => detailCalls++) });

			await CreateHandlerAndAddToWindow<ShellHandler>(shell, async handler =>
			{
				AppContext.TryGetSwitch(switchName, out var previous);
				AppContext.SetSwitch(switchName, true);
				try
				{
					await PushNestedShellAsync(shell, nestedShell);
					await nestedShell.Navigation.PushAsync(detail, false);
					await AssertEventually(() => ShowsDetailBack(false));

					var window = (IWindow)shell.Window;
					Assert.True(window.BackButtonClicked());
					Assert.Equal(0, outerCalls);
					Assert.Equal(0, detailCalls);
					Assert.Same(detail, nestedShell.CurrentPage);

					outerEnabled = true;
					outerCommand.ChangeCanExecute();
					await AssertEventually(() => ShowsDetailBack(true));
					Assert.True(window.BackButtonClicked());
					Assert.Equal(1, outerCalls);
					Assert.Equal(0, detailCalls);
					Assert.Same(detail, nestedShell.CurrentPage);

					outerEnabled = false;
					outerCommand.ChangeCanExecute();
					await AssertEventually(() => ShowsDetailBack(false));
				}
				finally
				{
					AppContext.SetSwitch(switchName, previous);
				}

				bool ShowsDetailBack(bool enabled) =>
					IsBackButtonVisible(handler) && GetPlatformToolbar(handler) is { } toolbar &&
					toolbar.Title == detail.Title && toolbar.IsBackEnabled == enabled;
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task OuterShellBackCommandTakesPrecedenceOverDeeperShellBehavior(bool deeperShellHasCommand)
		{
			SetupBuilder();
			var shell = await CreateShellAsync(shell => shell.Items.Add(new ContentPage()));
			var middleShell = new Issue30109NestedShell();
			var innerShell = new Issue30109NestedShell();
			var detail = new ContentPage { Title = "Nested detail" };
			var outerCalls = 0;
			var innerCalls = 0;
			var canGoBack = true;
			var outerCommand = new Command(() => outerCalls++, () => canGoBack);
			Shell.SetBackButtonBehavior(shell, new BackButtonBehavior { Command = outerCommand });
			Shell.SetBackButtonBehavior(innerShell, new BackButtonBehavior
			{
				AccessibilityLabel = "Inner back",
				Command = deeperShellHasCommand ? new Command(() => innerCalls++) : null
			});

			await CreateHandlerAndAddToWindow<ShellHandler>(shell, async handler =>
			{
				await PushNestedShellAsync(shell, middleShell);
				await PushNestedShellAsync(middleShell, innerShell);
				await innerShell.Navigation.PushAsync(detail, false);
				await AssertEventually(() => ShowsDetailBack(true));

				var window = (IWindow)shell.Window;
				Assert.True(window.BackButtonClicked());
				Assert.Equal(1, outerCalls);
				Assert.Equal(0, innerCalls);
				Assert.Same(detail, innerShell.CurrentPage);

				canGoBack = false;
				outerCommand.ChangeCanExecute();
				await AssertEventually(() => ShowsDetailBack(false));
				Assert.True(window.BackButtonClicked());
				Assert.Equal(1, outerCalls);
				Assert.Equal(0, innerCalls);
				Assert.Same(detail, innerShell.CurrentPage);

				bool ShowsDetailBack(bool enabled) =>
					IsBackButtonVisible(handler) &&
					GetPlatformToolbar(handler) is { NavigationViewBackButton: { } button } toolbar &&
					toolbar.Title == detail.Title && toolbar.IsBackEnabled == enabled &&
					Microsoft.UI.Xaml.Automation.AutomationProperties.GetName(button) == "Inner back";
			});
		}

		[Fact]
		public async Task NestedShellInheritsBackBehaviorFromRootOnlyIntermediateShell()
		{
			const string intermediateLabel = "Intermediate back";
			SetupBuilder();
			var shell = await CreateShellAsync(shell => shell.Items.Add(new ContentPage()));
			var leaf = new ContentPage { Title = "Leaf" };
			var deepestShell = new Shell { Items = { leaf } };
			var behaviorOwner = new Shell { Items = { new ShellContent { Content = deepestShell } } };
			var middleShell = new Shell { Items = { new ShellContent { Content = behaviorOwner } } };
			var calls = 0;
			var behavior = new BackButtonBehavior
			{
				AccessibilityLabel = intermediateLabel,
				Command = new Command(() => calls++),
				IsEnabled = false
			};
			Shell.SetBackButtonBehavior(behaviorOwner, behavior);

			await CreateHandlerAndAddToWindow<ShellHandler>(shell, async handler =>
			{
				await PushNestedShellAsync(shell, middleShell);
				await AssertEventually(() => ShowsInheritedBack(false));

				var window = (IWindow)shell.Window;
				Assert.True(window.BackButtonClicked());
				Assert.Equal(0, calls);
				Assert.Same(middleShell, shell.CurrentPage);

				behavior.IsEnabled = true;
				await AssertEventually(() => ShowsInheritedBack(true));
				Assert.True(window.BackButtonClicked());
				Assert.Equal(1, calls);
				Assert.Same(middleShell, shell.CurrentPage);

				var cover = new ContentPage { Title = "Cover" };
				await shell.Navigation.PushAsync(cover, false);
				await AssertEventually(() => GetPlatformToolbar(handler)?.Title == cover.Title);
				var replacement = new BackButtonBehavior
				{
					AccessibilityLabel = "Replacement back",
					IsEnabled = false
				};
				Shell.SetBackButtonBehavior(behaviorOwner, replacement);

				Assert.Same(cover, await shell.Navigation.PopAsync(false));
				await AssertEventually(() => ShowsInheritedBack(false, replacement.AccessibilityLabel));
				replacement.IsEnabled = true;
				await AssertEventually(() => ShowsInheritedBack(true, replacement.AccessibilityLabel));

				bool ShowsInheritedBack(bool isEnabled, string label = intermediateLabel) =>
					IsBackButtonVisible(handler) &&
					GetPlatformToolbar(handler) is { NavigationViewBackButton: { } button } toolbar &&
					toolbar.Title == leaf.Title && toolbar.IsBackEnabled == isEnabled &&
					Microsoft.UI.Xaml.Automation.AutomationProperties.GetName(button) == label;
			});
		}

		[Fact]
		public async Task WindowsBackButtonRestoresNativeNameWhenOverrideClearsOrToolbarChanges()
		{
			SetupBuilder();
			var shell = await CreateShellAsync(shell => shell.Items.Add(new ContentPage()));
			var root = new ContentPage { Title = "Nested root" };
			var nestedShell = new Shell { Items = { root } };
			var cover = new ContentPage { Title = "Outer detail" };
			var behavior = new BackButtonBehavior { AccessibilityLabel = "Custom Back name" };

			await CreateHandlerAndAddToWindow<ShellHandler>(shell, async handler =>
			{
				await PushNestedShellAsync(shell, nestedShell);
				await AssertEventually(() => IsBackButtonVisible(handler) &&
					GetPlatformToolbar(handler) is { NavigationViewBackButton: not null } toolbar && toolbar.Title == root.Title);
				var nestedToolbar = GetPlatformToolbar(handler);
				var button = nestedToolbar.NavigationViewBackButton;
				var nativeName = Microsoft.UI.Xaml.Automation.AutomationProperties.GetName(button);
				Assert.NotEqual(behavior.AccessibilityLabel, nativeName);

				Shell.SetBackButtonBehavior(root, behavior);
				await AssertEventually(() => ShowsBackName(root, behavior.AccessibilityLabel));
				root.ClearValue(Shell.BackButtonBehaviorProperty);
				await AssertEventually(() => ShowsBackName(root, nativeName));

				Shell.SetBackButtonBehavior(root, behavior);
				await AssertEventually(() => ShowsBackName(root, behavior.AccessibilityLabel));
				await shell.Navigation.PushAsync(cover, false);
				await AssertEventually(() => ShowsBackName(cover, nativeName));
				Assert.NotSame(nestedToolbar, GetPlatformToolbar(handler));

				var hiddenToolbar = Assert.IsType<ShellToolbar>(((IToolbarElement)nestedShell).Toolbar);
				behavior.AccessibilityLabel = "Updated hidden Back name";
				Assert.Equal(behavior.AccessibilityLabel, hiddenToolbar.BackButtonAccessibilityLabel);
				Assert.Same(hiddenToolbar, hiddenToolbar.Handler?.VirtualView);
				Assert.Same(nestedToolbar, hiddenToolbar.Handler?.PlatformView);
				Assert.True(ShowsBackName(cover, nativeName));

				bool ShowsBackName(Controls.Page page, string name) =>
					IsBackButtonVisible(handler) && GetPlatformToolbar(handler) is { } toolbar &&
					toolbar.Title == page.Title && ReferenceEquals(toolbar.NavigationViewBackButton, button) &&
					Microsoft.UI.Xaml.Automation.AutomationProperties.GetName(button) == name;
			});
		}

		[Fact]
		public async Task HiddenNestedShellNavigationLeavesVisibleToolbarInPlace()
		{
			SetupBuilder();
			var shell = await CreateShellAsync(shell => shell.Items.Add(new ContentPage { Title = "Home" }));
			var middleShell = new Issue30109NestedShell();
			var innerShell = new Issue30109NestedShell();
			var cover = new ContentPage { Title = "Outer detail" };
			var detail = new ContentPage { Title = "Inner detail" };
			var hiddenDetail = new ContentPage { Title = "Hidden detail" };
			Routing.SetRoute(hiddenDetail, "Issue30109HiddenDetail");

			await CreateHandlerAndAddToWindow<ShellHandler>(shell, async handler =>
			{
				await PushNestedShellAsync(shell, middleShell);
				await PushNestedShellAsync(middleShell, innerShell);
				await innerShell.Navigation.PushAsync(detail, false);
				await AssertEventually(() => GetPlatformToolbar(handler).Title == detail.Title);
				var innerToolbar = GetPlatformToolbar(handler);

				await shell.Navigation.PushAsync(cover, false);
				await AssertEventually(() => GetPlatformToolbar(handler).Title == cover.Title && IsBackButtonVisible(handler));
				var visibleToolbar = GetPlatformToolbar(handler);
				Assert.NotSame(innerToolbar, visibleToolbar);
				var innerHandler = innerShell.Handler;
				var observedInsert = false;
				innerShell.Navigated += (_, args) => observedInsert |= args.Source == ShellNavigationSource.Insert;

				// A hidden frame cannot load a new destination; change its back stack without replacing the current page.
				innerShell.Navigation.InsertPageBefore(hiddenDetail, detail);
				if (!observedInsert)
					ReleaseDeferredCoveredNavigation(detail);

				Assert.True(observedInsert);
				Assert.Contains(hiddenDetail, innerShell.Navigation.NavigationStack);
				Assert.Same(detail, innerShell.CurrentPage);
				Assert.Same(cover, shell.CurrentPage);
				Assert.NotNull(innerHandler);
				Assert.Same(innerHandler, innerShell.Handler);
				Assert.Same(visibleToolbar, GetPlatformToolbar(handler));
				Assert.Equal(cover.Title, visibleToolbar.Title);
				Assert.True(IsBackButtonVisible(handler));
			});
		}

		[Fact]
		public async Task DetachedNestedShellNavigationLeavesVisibleToolbarInPlace()
		{
			SetupBuilder();
			var shell = await CreateShellAsync(shell => shell.Items.Add(new ContentPage { Title = "Home" }));
			var nestedShell = new Issue30109NestedShell();
			var detail = new ContentPage { Title = "Nested detail" };
			var hostAction = new ToolbarItem { Text = "Host action" };
			var cover = new ContentPage { Title = "Outer detail", ToolbarItems = { hostAction } };
			var insertedPage = new ContentPage();
			Routing.SetRoute(insertedPage, "Issue30109DetachedDetail");
			HandlerProperties.SetDisconnectPolicy(nestedShell, HandlerDisconnectPolicy.Manual);

			await CreateHandlerAndAddToWindow<ShellHandler>(shell, async handler =>
			{
				var navigated = false;
				void DetachOnInsert(object sender, ShellNavigatedEventArgs args)
				{
					if (args.Source != ShellNavigationSource.Insert)
						return;

					navigated = true;
					shell.Navigation.RemovePage(nestedShell);
				}

				// Run before the Shell handler's subscriber to detach mid-notification.
				nestedShell.Navigated += DetachOnInsert;
				try
				{
					await PushNestedShellAsync(shell, nestedShell);
					await nestedShell.Navigation.PushAsync(detail, false);
					await AssertEventually(() => GetPlatformToolbar(handler)?.Title == detail.Title);
					var nestedHandler = Assert.IsType<ShellHandler>(nestedShell.Handler);
					var nestedToolbar = GetPlatformToolbar(handler);

					await shell.Navigation.PushAsync(cover, false);
					await AssertEventually(() => GetPlatformToolbar(handler)?.Title == cover.Title &&
						IsBackButtonVisible(handler) && ShowsHostAction());
					var visibleToolbar = GetPlatformToolbar(handler);
					Assert.NotSame(nestedToolbar, visibleToolbar);
					Assert.Same(shell.Window, nestedShell.Window);

					nestedShell.Navigation.InsertPageBefore(insertedPage, detail);
					if (!navigated)
						ReleaseDeferredCoveredNavigation(detail);

					Assert.True(navigated);
					Assert.Null(nestedShell.RealParent);
					Assert.Null(nestedShell.Window);
					Assert.Same(nestedHandler, nestedShell.Handler);
					Assert.Contains(insertedPage, nestedShell.Navigation.NavigationStack);
					Assert.Same(detail, nestedShell.CurrentPage);
					Assert.Same(cover, shell.CurrentPage);
					Assert.Same(visibleToolbar, GetPlatformToolbar(handler));
					Assert.Equal(cover.Title, visibleToolbar.Title);
					Assert.True(IsBackButtonVisible(handler));
					Assert.True(ShowsHostAction());
				}
				finally
				{
					nestedShell.Navigated -= DetachOnInsert;
					HandlerProperties.SetDisconnectPolicy(nestedShell, HandlerDisconnectPolicy.Automatic);
					if (nestedShell.RealParent == null)
						nestedShell.DisconnectHandlers();
				}

				bool ShowsHostAction() =>
					GetPlatformToolbar(handler)?.CommandBar?.PrimaryCommands is { Count: 1 } commands &&
					commands[0] is AppBarButton button && ReferenceEquals(hostAction, button.DataContext);
			});
		}

		static void ReleaseDeferredCoveredNavigation(Controls.Page detail)
		{
			// Shell can defer Navigated until Appearing. Release it without changing the native frame or active Shell.
			try
			{
				detail.SendAppearing();
			}
			finally
			{
				detail.SendDisappearing();
			}
		}

		[Fact]
		public async Task NestedShellTabSwitchUsesTheActiveRootToolbarItems()
		{
			SetupBuilder();
			var firstAction = new ToolbarItem { Text = "First action" };
			var secondAction = new ToolbarItem { Text = "Second action" };
			var firstPage = new ContentPage { Title = "First", ToolbarItems = { firstAction } };
			var secondPage = new ContentPage { Title = "Second", ToolbarItems = { secondAction } };
			var tabs = new TabBar { Items = { firstPage, secondPage } };
			var nestedShell = new Shell { Title = "Nested", Items = { tabs } };
			var shell = await CreateShellAsync(shell => shell.Items.Add(new ContentPage { Title = "Home" }));

			await CreateHandlerAndAddToWindow<ShellHandler>(shell, async handler =>
			{
				await PushNestedShellAsync(shell, nestedShell);
				await AssertEventually(() => ShowsAction(firstAction));

				tabs.CurrentItem = tabs.Items[1];
				await AssertEventually(() => ShowsAction(secondAction));
				Assert.True(IsBackButtonVisible(handler));

				var replacementAction = new ToolbarItem { Text = "Replacement action" };
				secondPage.ToolbarItems[0] = replacementAction;
				await AssertEventually(() => ShowsAction(replacementAction));

				bool ShowsAction(ToolbarItem action) =>
					GetPlatformToolbar(handler)?.CommandBar?.PrimaryCommands is { Count: 1 } commands &&
					commands[0] is AppBarButton button && ReferenceEquals(action, button.DataContext);
			});
		}

		protected Task CheckFlyoutState(ShellHandler handler, bool desiredState)
		{
			Assert.Equal(desiredState, handler.PlatformView.IsPaneOpen);
			return Task.CompletedTask;
		}

		[Fact]
		public async Task ShellWindowClosesAfterPendingRendering()
		{
			SetupBuilder();
			var firstPage = new ContentPage();
			var secondPage = new ContentPage();
			var shell = await CreateShellAsync(shell =>
			{
				shell.Items.Add(new TabBar { Items = { firstPage, secondPage } });
			});

			Microsoft.UI.Xaml.Window nativeWindow = null;
			MauiNavigationView navigationView = null;
			var frames = 0;
			var observedClosed = false;
			var renderingCompletedBeforeClose = false;
			var callbackSawLiveTemplate = false;
			void OnClosed(object sender, WindowEventArgs args)
			{
				observedClosed = true;
				renderingCompletedBeforeClose = frames >= 2;
			}
			void OnRendering(object sender, object args)
			{
				if (++frames == 2)
				{
					callbackSawLiveTemplate = !observedClosed && navigationView.IsLoaded && navigationView.XamlRoot is not null;
					UI.Xaml.Media.CompositionTarget.Rendering -= OnRendering;
				}
			}

			try
			{
				await CreateHandlerAndAddToWindow<ShellHandler>(shell, async _ =>
				{
					shell.CurrentItem.CurrentItem = shell.CurrentItem.Items[1];
					await OnLoadedAsync(secondPage);
					navigationView = Assert.IsType<MauiNavigationView>(shell.CurrentItem.Handler.PlatformView);
					nativeWindow = Assert.IsAssignableFrom<Microsoft.UI.Xaml.Window>(shell.Window.Handler.PlatformView);
					nativeWindow.Closed += OnClosed;
					UI.Xaml.Media.CompositionTarget.Rendering += OnRendering;
				});

				Assert.True(observedClosed);
				Assert.True(renderingCompletedBeforeClose, "The Shell window closed before pending rendering work completed.");
				Assert.True(callbackSawLiveTemplate, "The rendering callback did not have a live Shell template.");
			}
			finally
			{
				UI.Xaml.Media.CompositionTarget.Rendering -= OnRendering;
				if (nativeWindow is not null)
					nativeWindow.Closed -= OnClosed;
			}
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(false, true)]
		public async Task SearchHandlerFocusTracksDetachment(bool replaceSearchHandler, bool disconnectHandler)
		{
			SetupBuilder();

			var searchHandler = new SearchHandler { SearchBoxVisibility = SearchBoxVisibility.Expanded };
			var focusedEvents = 0;
			searchHandler.Focused += (_, _) => focusedEvents++;
			var page = new ContentPage();
			Shell.SetSearchHandler(page, searchHandler);

			var shell = await CreateShellAsync(shell =>
			{
				shell.Items.Add(page);
			});

			await CreateHandlerAndAddToWindow<ShellHandler>(shell, async _ =>
			{
				var itemHandler = Assert.IsType<ShellItemHandler>(shell.CurrentItem.Handler);
				var navigationView = Assert.IsType<MauiNavigationView>(itemHandler.PlatformView);
				var searchBox = navigationView.AutoSuggestBox;
				Assert.NotNull(searchBox);
				await AssertEventually(() => searchBox.IsLoaded);

				Assert.True(searchBox.Focus(FocusState.Programmatic));
				await AssertEventually(() => searchHandler.IsFocused);
				Assert.Equal(1, focusedEvents);

				if (disconnectHandler)
				{
					shell.CurrentItem.Handler.DisconnectHandler();
				}
				else
				{
					var replacement = replaceSearchHandler
						? new SearchHandler { SearchBoxVisibility = SearchBoxVisibility.Expanded }
						: null;
					var destination = new ContentPage();
					Shell.SetSearchHandler(destination, replacement);
					await shell.Navigation.PushAsync(destination);

					if (replacement is not null)
					{
						Assert.Same(searchBox, navigationView.AutoSuggestBox);
						var focusedElement = Microsoft.UI.Xaml.Input.FocusManager.GetFocusedElement(searchBox.XamlRoot) as DependencyObject;
						while (focusedElement is not null && focusedElement != searchBox)
							focusedElement = WVisualTreeHelper.GetParent(focusedElement);
						Assert.Equal(focusedElement == searchBox, replacement.IsFocused);
					}
					else
					{
						Assert.Equal(Microsoft.UI.Xaml.Visibility.Collapsed, searchBox.Visibility);
					}
				}

				Assert.False(searchHandler.IsFocused);

				if (!disconnectHandler)
				{
					await shell.Navigation.PopAsync();
					await AssertEventually(() => searchBox.IsLoaded &&
						searchBox.Visibility == Microsoft.UI.Xaml.Visibility.Visible &&
						IsViewLaidOut(searchBox));
					Assert.Same(searchBox, navigationView.AutoSuggestBox);
					Assert.True(searchBox.Focus(FocusState.Programmatic));
					await AssertEventually(() => searchHandler.IsFocused);
					Assert.Equal(2, focusedEvents);
				}
			});
		}

		[Fact(DisplayName = "Flyout Items Release The Shell When It Is Swapped")]
		public async Task FlyoutItemsReleaseTheShellWhenItIsSwapped()
		{
			SetupBuilder();

			var window = new Controls.Window(new ContentPage());
			await CreateHandlerAndAddToWindow<WindowHandlerStub>(window, async handler =>
			{
				await OnLoadedAsync(window.Page);

				var shellReference = await ShowShellAndSwapItOut(window);

				// The window is still open here, so this checks the swap and not the window teardown.
				// With the window open the old shell only becomes collectable after a few dispatcher
				// passes, so collect with a pause in between rather than in a tight loop.
				await AssertEventually(() =>
				{
					GC.Collect();
					GC.WaitForPendingFinalizers();
					return !shellReference.IsAlive;
				}, timeout: 10000, interval: 250, message: "The old shell was not collected");
			}, timeOut: TimeSpan.FromSeconds(30));
		}

		// Not inlined so no local of the old shell ends up in the test's state machine.
		[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
		async Task<WeakReference> ShowShellAndSwapItOut(Controls.Window window)
		{
			var shell = await CreateShellAsync(AddFlyoutItems);
			window.Page = shell;
			await OnLoadedAsync(shell.CurrentPage);

			var shellView = (ShellView)shell.Handler.PlatformView;
			await AssertEventually(() => shellView.GetChildren<ShellFlyoutItemView>().Any());

			var shellHandler = shell.Handler;
			var newShell = await CreateShellAsync(AddFlyoutItems);
			window.Page = newShell;
			await OnLoadedAsync(newShell.CurrentPage);
			shellHandler.DisconnectHandler();

			return new WeakReference(shell);
		}

		[Fact(DisplayName = "Flyout Item Can Be Measured After The Shell Disconnects")]
		public async Task FlyoutItemCanBeMeasuredAfterTheShellDisconnects()
		{
			SetupBuilder();

			var shell = await CreateShellAsync(AddFlyoutItems);
			await CreateHandlerAndAddToWindow<ShellHandler>(shell, async handler =>
			{
				var shellView = handler.PlatformView;
				await AssertEventually(() => shellView.GetChildren<ShellFlyoutItemView>().Any());
				var flyoutItem = shellView.GetChildren<ShellFlyoutItemView>().First();

				((IElementHandler)handler).DisconnectHandler();

				flyoutItem.InvalidateMeasure();
				flyoutItem.Measure(new global::Windows.Foundation.Size(200, 200));
			});
		}

		static void AddFlyoutItems(Shell shell)
		{
			shell.FlyoutBehavior = FlyoutBehavior.Locked;
			shell.Items.Add(new FlyoutItem { Title = "One", Items = { new ContentPage { Title = "One" } } });
			shell.Items.Add(new FlyoutItem { Title = "Two", Items = { new ContentPage { Title = "Two" } } });
		}

		[Fact(DisplayName = "Shell Title Updates Correctly")]
		public async Task ShellTitleUpdatesCorrectly()
		{
			SetupBuilder();

			var page1 = new ContentPage()
			{ Content = new Label() { Text = "Page 1" }, Title = "Page 1" };
			var page2 = new ContentPage()
			{ Content = new Label() { Text = "Page 2" }, Title = "Page 2" };

			var shell = await CreateShellAsync((shell) =>
			{
				var tabBar = new TabBar()
				{
					Items =
					{
						new ShellContent(){ Content = page1 },
						new ShellContent(){ Content = page2 },
					}
				};

				shell.Items.Add(tabBar);
			});

			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Controls.Window(shell), (handler) =>
			{
				Assert.Equal("Page 1", GetToolbarTitle(handler));

				string newTitle = "New Page 1";
				page1.Title = newTitle;
				Assert.Equal(newTitle, GetToolbarTitle(handler));
			});
		}

		static bool IsViewLaidOut(object platformView)
		{
			var frameworkElement = platformView as WFrameworkElement;
			return frameworkElement is not null && (frameworkElement.ActualHeight > 0 || frameworkElement.ActualWidth > 0);
		}

		[Fact(DisplayName = "Shell FlyoutIcon Initializes Correctly")]
		public async Task ShellFlyoutIconInitializesCorrectly()
		{
			SetupBuilder();

			var shell = await CreateShellAsync((shell) =>
			{
				shell.FlyoutBehavior = FlyoutBehavior.Flyout;
				shell.FlyoutIcon = "red.png";

				var shellItem = new FlyoutItem();
				shellItem.Items.Add(new ContentPage());
				shell.Items.Add(shellItem);
			});

			await CreateHandlerAndAddToWindow<ShellHandler>(shell, async (handler) =>
			{
				var rootNavView = handler.PlatformView;
				var shellItemView = shell.CurrentItem.Handler.PlatformView as MauiNavigationView;

				Assert.NotNull(shellItemView);

				await AssertEventually(() => IsViewLaidOut(shell.Handler.PlatformView));

				var animatedIcon = GetNativeAnimatedIcon(handler);
				Assert.NotNull(animatedIcon);
				Assert.NotNull(animatedIcon.FallbackIconSource);
			});
		}

		[Theory(DisplayName = "Shell FlyoutBackground Initializes Correctly")]
		[InlineData("#FF0000")]
		[InlineData("#00FF00")]
		[InlineData("#0000FF")]
		[InlineData("#000000")]
		public async Task ShellFlyoutBackgroundInitializesCorrectly(string colorHex)
		{
			SetupBuilder();

			var expectedColor = Color.FromArgb(colorHex);

			var shell = await CreateShellAsync((shell) =>
			{
				shell.FlyoutBehavior = FlyoutBehavior.Locked;
				shell.FlyoutBackground = new SolidColorBrush(expectedColor);

				var shellItem = new FlyoutItem();
				shellItem.Items.Add(new ContentPage());
				shell.Items.Add(shellItem);
			});

			await CreateHandlerAndAddToWindow<ShellHandler>(shell, async (handler) =>
			{
				var rootNavView = handler.PlatformView;
				var shellItemView = shell.CurrentItem.Handler.PlatformView as MauiNavigationView;
				var expectedRoot = UI.Xaml.Controls.NavigationViewPaneDisplayMode.Left;
				var expectedShellItems = UI.Xaml.Controls.NavigationViewPaneDisplayMode.LeftMinimal;

				Assert.Equal(expectedRoot, rootNavView.PaneDisplayMode);
				Assert.NotNull(shellItemView);
				Assert.Equal(expectedShellItems, shellItemView.PaneDisplayMode);

				await AssertEventually(() => IsViewLaidOut(shell.Handler.PlatformView));

				await ValidateHasColor(shell, expectedColor, typeof(ShellHandler));
			});
		}

		[Fact(DisplayName = "Shell flyout does not overlap custom title bar")]
		public async Task ShellFlyoutDoesNotOverlapCustomTitleBar()
		{
			SetupBuilder(builder => builder.ConfigureMauiHandlers(handlers =>
				handlers.AddHandler<IContentView, ContentViewHandler>()));

			var backgroundColor = Color.FromArgb("#85FFFFFF");
			var sentinel = new Label
			{
				Text = "Page content",
				HorizontalOptions = LayoutOptions.Center,
				VerticalOptions = LayoutOptions.Center
			};
			var shell = await CreateShellAsync(shell =>
			{
				shell.FlyoutBehavior = FlyoutBehavior.Flyout;
				shell.FlyoutBackgroundColor = backgroundColor;
				shell.Items.Add(new ContentPage { Content = sentinel });
			});
			var titleBar = new Microsoft.Maui.Controls.TitleBar { BackgroundColor = backgroundColor };
			var window = new Microsoft.Maui.Controls.Window(shell)
			{
				TitleBar = titleBar
			};

			await CreateHandlerAndAddToWindow<WindowHandlerStub>(window, async handler =>
			{
				var rootView = GetWindowRootView(handler);
				var navigationView = Assert.IsAssignableFrom<RootNavigationView>(rootView.NavigationViewControl);

				shell.FlyoutIsPresented = true;
				await AssertEventually(() => navigationView.IsPaneOpen);
				await AssertEventually(() => navigationView.RootSplitView?.Clip is WRectangleGeometry);

				var flyoutBackground = Assert.IsType<Microsoft.UI.Xaml.Media.SolidColorBrush>(navigationView.PaneContentGrid.Background);
				Assert.Equal(backgroundColor.ToWindowsColor(), flyoutBackground.Color);

				var splitView = navigationView.RootSplitView;
				await OnLoadedAsync(sentinel);

				void AssertClipBounds()
				{
					var titleBarHeight = rootView.AppTitleBarActualHeight;
					var clip = Assert.IsType<WRectangleGeometry>(splitView.Clip);
					Assert.True(titleBarHeight > 0);
					Assert.True(Math.Abs(clip.Rect.X) < 1);
					Assert.True(Math.Abs(clip.Rect.Y - titleBarHeight) < 1);
					Assert.True(clip.Rect.Width > 0 && clip.Rect.Height > 0);
					Assert.True(Math.Abs(clip.Rect.Width - splitView.ActualWidth) < 1);
					Assert.True(Math.Abs(clip.Rect.Height - Math.Max(0, splitView.ActualHeight - titleBarHeight)) < 1);

					var platformSentinel = Assert.IsAssignableFrom<WFrameworkElement>(sentinel.Handler.PlatformView);
					var center = platformSentinel.TransformToVisual(splitView).TransformPoint(
						new global::Windows.Foundation.Point(platformSentinel.ActualWidth / 2, platformSentinel.ActualHeight / 2));
					Assert.True(platformSentinel.ActualWidth > 0 && platformSentinel.ActualHeight > 0);
					Assert.True(center.X >= clip.Rect.X && center.X <= clip.Rect.Right &&
						center.Y >= clip.Rect.Y && center.Y <= clip.Rect.Bottom);
				}

				AssertClipBounds();

				var appWindow = handler.PlatformView.GetAppWindow();
				Assert.NotNull(appWindow);
				var originalSize = appWindow.Size;
				var originalWidth = splitView.ActualWidth;
				try
				{
					appWindow.Resize(new global::Windows.Graphics.SizeInt32(
						Math.Max(1, originalSize.Width - 100), Math.Max(1, originalSize.Height - 100)));
					await AssertEventually(() => Math.Abs(splitView.ActualWidth - originalWidth) > 10 &&
						splitView.Clip is WRectangleGeometry clip &&
						Math.Abs(clip.Rect.Width - splitView.ActualWidth) < 1 &&
						Math.Abs(clip.Rect.Height - Math.Max(0, splitView.ActualHeight - rootView.AppTitleBarActualHeight)) < 1);
					AssertClipBounds();

					appWindow.Resize(originalSize);
					await AssertEventually(() => Math.Abs(splitView.ActualWidth - originalWidth) < 1 &&
						splitView.Clip is WRectangleGeometry clip &&
						Math.Abs(clip.Rect.Width - splitView.ActualWidth) < 1 &&
						Math.Abs(clip.Rect.Height - Math.Max(0, splitView.ActualHeight - rootView.AppTitleBarActualHeight)) < 1);
					AssertClipBounds();
				}
				finally
				{
					appWindow.Resize(originalSize);
				}
			});
		}

		[Theory(DisplayName = "Custom title bar restores the Shell flyout clip value source")]
		[InlineData(false)]
		[InlineData(true)]
		public async Task CustomTitleBarRestoresShellFlyoutClipValueSource(bool localNull)
		{
			SetupBuilder(builder => builder.ConfigureMauiHandlers(handlers =>
				handlers.AddHandler<IContentView, ContentViewHandler>()));

			var shell = await CreateShellAsync(shell => shell.Items.Add(new ContentPage()));
			var titleBar = new Microsoft.Maui.Controls.TitleBar { BackgroundColor = Colors.Red };
			var window = new Microsoft.Maui.Controls.Window(shell);

			await CreateHandlerAndAddToWindow<WindowHandlerStub>(window, async handler =>
			{
				var rootView = GetWindowRootView(handler);
				var navigationView = Assert.IsAssignableFrom<RootNavigationView>(rootView.NavigationViewControl);
				await AssertEventually(() => navigationView.RootSplitView is { ActualHeight: > 0 });
				var splitView = navigationView.RootSplitView;
				if (localNull)
					splitView.Clip = null;
				else
					splitView.ClearValue(UIElement.ClipProperty);

				window.TitleBar = titleBar;
				await AssertEventually(() => splitView.Clip is WRectangleGeometry && rootView.AppTitleBarActualHeight > 0);
				titleBar.BackgroundColor = Colors.Transparent;
				await AssertEventually(() => splitView.Clip is null);

				var localValue = splitView.ReadLocalValue(UIElement.ClipProperty);
				if (localNull)
					Assert.Null(localValue);
				else
					Assert.Same(DependencyProperty.UnsetValue, localValue);

				titleBar.BackgroundColor = Colors.Red;
				await AssertEventually(() => splitView.Clip is WRectangleGeometry);
				var replacementClip = new WRectangleGeometry { Rect = new global::Windows.Foundation.Rect(10, 20, 100, 150) };
				splitView.Clip = replacementClip;
				titleBar.BackgroundColor = Colors.Transparent;
				Assert.Same(replacementClip, splitView.Clip);

				splitView.Clip = null;
				titleBar.BackgroundColor = Colors.Red;
				await AssertEventually(() => splitView.Clip is WRectangleGeometry);
				var source = new Microsoft.UI.Xaml.Controls.Grid { Tag = splitView.Clip };
				splitView.SetBinding(UIElement.ClipProperty, new Microsoft.UI.Xaml.Data.Binding
				{
					Source = source,
					Path = new PropertyPath(nameof(source.Tag))
				});
				var binding = splitView.GetBindingExpression(UIElement.ClipProperty);
				Assert.NotNull(binding);
				titleBar.BackgroundColor = Colors.Transparent;
				Assert.Same(binding, splitView.GetBindingExpression(UIElement.ClipProperty));
				Assert.Same(source.Tag, splitView.Clip);
			});
		}

		[Theory(DisplayName = "Custom title bar clips the SplitView only in left-pane mode")]
		[InlineData(false)]
		[InlineData(true)]
		public async Task CustomTitleBarDoesNotClipTopNavigation(bool localNull)
		{
			SetupBuilder(builder => builder.ConfigureMauiHandlers(handlers =>
				handlers.AddHandler<IContentView, ContentViewHandler>()));

			var sentinel = new Label { Text = "Page content" };
			var shell = await CreateShellAsync(shell => shell.Items.Add(new ContentPage { Content = sentinel }));
			var window = new Microsoft.Maui.Controls.Window(shell);

			await CreateHandlerAndAddToWindow<WindowHandlerStub>(window, async handler =>
			{
				var rootView = GetWindowRootView(handler);
				var navigationView = Assert.IsAssignableFrom<RootNavigationView>(rootView.NavigationViewControl);
				var originalPin = navigationView.PinPaneDisplayModeTo;
				try
				{
					navigationView.PinPaneDisplayModeTo = NavigationViewPaneDisplayMode.Left;
					Assert.Equal(NavigationViewPaneDisplayMode.Left, navigationView.PaneDisplayMode);
					await AssertEventually(() => navigationView.RootSplitView is { ActualHeight: > 0 });
					var splitView = navigationView.RootSplitView;
					if (localNull)
						splitView.Clip = null;
					else
						splitView.ClearValue(UIElement.ClipProperty);
					var originalClipLocalValue = splitView.ReadLocalValue(UIElement.ClipProperty);

					window.TitleBar = new Microsoft.Maui.Controls.TitleBar { BackgroundColor = Colors.Red };
					await AssertEventually(() => rootView.AppTitleBarActualHeight > 0 && splitView.Clip is WRectangleGeometry);

					navigationView.PinPaneDisplayModeTo = NavigationViewPaneDisplayMode.Top;
					Assert.Equal(NavigationViewPaneDisplayMode.Top, navigationView.PaneDisplayMode);
					await AssertEventually(() => splitView.Clip is null && navigationView.RootSplitView is { Clip: null } &&
						sentinel.Handler?.PlatformView is WFrameworkElement { IsLoaded: true, ActualWidth: > 0, ActualHeight: > 0 });
					Assert.Same(originalClipLocalValue, splitView.ReadLocalValue(UIElement.ClipProperty));
					Assert.True(rootView.AppTitleBarActualHeight > 0);

					navigationView.PinPaneDisplayModeTo = NavigationViewPaneDisplayMode.Left;
					Assert.Equal(NavigationViewPaneDisplayMode.Left, navigationView.PaneDisplayMode);
					await AssertEventually(() => navigationView.RootSplitView?.Clip is WRectangleGeometry clip &&
						rootView.AppTitleBarActualHeight > 0 && clip.Rect.Height > 0 &&
						Math.Abs(clip.Rect.Y - rootView.AppTitleBarActualHeight) < 1);
				}
				finally
				{
					navigationView.PinPaneDisplayModeTo = originalPin;
				}
			});
		}

		[Fact(DisplayName = "Custom title bar preserves an existing Shell flyout clip")]
		public async Task CustomTitleBarPreservesExistingShellFlyoutClip()
		{
			SetupBuilder(builder => builder.ConfigureMauiHandlers(handlers =>
				handlers.AddHandler<IContentView, ContentViewHandler>()));

			var shell = await CreateShellAsync(shell => shell.Items.Add(new ContentPage()));
			var titleBar = new Microsoft.Maui.Controls.TitleBar { BackgroundColor = Colors.Red };
			var window = new Microsoft.Maui.Controls.Window(shell);

			await CreateHandlerAndAddToWindow<WindowHandlerStub>(window, async handler =>
			{
				var rootView = GetWindowRootView(handler);
				var navigationView = Assert.IsAssignableFrom<RootNavigationView>(rootView.NavigationViewControl);
				await AssertEventually(() => navigationView.RootSplitView is { ActualHeight: > 0 });
				var splitView = navigationView.RootSplitView;
				var existingClip = new WRectangleGeometry { Rect = new global::Windows.Foundation.Rect(10, 20, 100, 150) };
				splitView.Clip = existingClip;

				window.TitleBar = titleBar;
				await AssertEventually(() => rootView.AppTitleBarActualHeight > 0);
				Assert.Same(existingClip, splitView.Clip);
				Assert.Equal(new global::Windows.Foundation.Rect(10, 20, 100, 150), existingClip.Rect);

				titleBar.BackgroundColor = Colors.Transparent;
				Assert.Same(existingClip, splitView.Clip);
				titleBar.BackgroundColor = Colors.Red;
				Assert.Same(existingClip, splitView.Clip);
			});
		}

		[Theory(DisplayName = "Custom title bar preserves a live Shell flyout clip binding")]
		[InlineData(false)]
		[InlineData(true)]
		public async Task CustomTitleBarPreservesShellFlyoutClipBinding(bool initiallyNull)
		{
			SetupBuilder(builder => builder.ConfigureMauiHandlers(handlers =>
				handlers.AddHandler<IContentView, ContentViewHandler>()));

			var shell = await CreateShellAsync(shell => shell.Items.Add(new ContentPage()));
			var titleBar = new Microsoft.Maui.Controls.TitleBar { BackgroundColor = Colors.Red };
			var window = new Microsoft.Maui.Controls.Window(shell);

			await CreateHandlerAndAddToWindow<WindowHandlerStub>(window, async handler =>
			{
				var rootView = GetWindowRootView(handler);
				var navigationView = Assert.IsAssignableFrom<RootNavigationView>(rootView.NavigationViewControl);
				await AssertEventually(() => navigationView.RootSplitView is { ActualHeight: > 0 });
				var splitView = navigationView.RootSplitView;
				var existingClip = new WRectangleGeometry { Rect = new global::Windows.Foundation.Rect(10, 20, 100, 150) };
				var source = new Microsoft.UI.Xaml.Controls.Grid { Tag = initiallyNull ? null : existingClip };
				splitView.SetBinding(UIElement.ClipProperty, new Microsoft.UI.Xaml.Data.Binding
				{
					Source = source,
					Path = new PropertyPath(nameof(source.Tag))
				});
				var binding = splitView.GetBindingExpression(UIElement.ClipProperty);
				Assert.NotNull(binding);

				window.TitleBar = titleBar;
				await AssertEventually(() => rootView.AppTitleBarActualHeight > 0);
				Assert.Same(binding, splitView.GetBindingExpression(UIElement.ClipProperty));
				Assert.Same(source.Tag, splitView.Clip);

				var updatedClip = new WRectangleGeometry { Rect = new global::Windows.Foundation.Rect(5, 15, 80, 120) };
				source.Tag = updatedClip;
				await AssertEventually(() => ReferenceEquals(updatedClip, splitView.Clip));
				titleBar.BackgroundColor = Colors.Transparent;
				Assert.Same(binding, splitView.GetBindingExpression(UIElement.ClipProperty));
				Assert.Same(updatedClip, splitView.Clip);
			});
		}

		[Theory(DisplayName = "Transparent title bar restores the Shell flyout clip")]
		[InlineData(false)]
		[InlineData(true)]
		public async Task TransparentTitleBarRestoresShellFlyoutClip(bool useDefaultBackground)
		{
			SetupBuilder(builder => builder.ConfigureMauiHandlers(handlers =>
				handlers.AddHandler<IContentView, ContentViewHandler>()));

			var transparentColor = Color.FromArgb("#00FFFFFF");
			var translucentColor = Color.FromArgb("#85FFFFFF");
			var shell = await CreateShellAsync(shell =>
			{
				shell.FlyoutBehavior = FlyoutBehavior.Flyout;
				shell.FlyoutBackgroundColor = translucentColor;
				shell.Items.Add(new ContentPage());
			});
			var titleBar = new Microsoft.Maui.Controls.TitleBar();
			if (!useDefaultBackground)
				titleBar.BackgroundColor = transparentColor;
			var window = new Microsoft.Maui.Controls.Window(shell);

			await CreateHandlerAndAddToWindow<WindowHandlerStub>(window, async handler =>
			{
				var rootView = GetWindowRootView(handler);
				var navigationView = Assert.IsAssignableFrom<RootNavigationView>(rootView.NavigationViewControl);
				shell.FlyoutIsPresented = true;
				await AssertEventually(() => navigationView.IsPaneOpen &&
					navigationView.RootSplitView is { ActualHeight: > 0 });

				var splitView = Assert.IsAssignableFrom<SplitView>(navigationView.RootSplitView);
				var originalClip = splitView.Clip;
				window.TitleBar = titleBar;
				await AssertEventually(() => ReferenceEquals(rootView.TitleBar, titleBar) &&
					rootView.AppTitleBarActualHeight > 0);
				Assert.Same(originalClip, splitView.Clip);

				titleBar.BackgroundColor = translucentColor;
				await AssertEventually(() => splitView.Clip is WRectangleGeometry clip &&
					!ReferenceEquals(clip, originalClip) &&
					Math.Abs(clip.Rect.Y - rootView.AppTitleBarActualHeight) < 1);
				var titleBarClip = splitView.Clip;

				titleBar.BackgroundColor = transparentColor;
				await AssertEventually(() => ReferenceEquals(originalClip, splitView.Clip));
				titleBar.BackgroundColor = translucentColor;
				await AssertEventually(() => ReferenceEquals(titleBarClip, splitView.Clip));

				var brush = new SolidColorBrush(transparentColor);
				titleBar.Background = brush;
				await AssertEventually(() => ReferenceEquals(originalClip, splitView.Clip));
				Assert.Equal(transparentColor.ToWindowsColor(),
					Assert.IsType<UI.Xaml.Media.SolidColorBrush>(navigationView.ButtonHolderGrid!.Background).Color);
				brush.Color = translucentColor;
				await AssertEventually(() => ReferenceEquals(titleBarClip, splitView.Clip));
				Assert.Equal(translucentColor.ToWindowsColor(),
					Assert.IsType<UI.Xaml.Media.SolidColorBrush>(navigationView.ButtonHolderGrid!.Background).Color);
				brush.Color = transparentColor;
				await AssertEventually(() => ReferenceEquals(originalClip, splitView.Clip));
				titleBar.Background = null;
				await AssertEventually(() => ReferenceEquals(titleBarClip, splitView.Clip));
				titleBar.BackgroundColor = null;
				await AssertEventually(() => ReferenceEquals(originalClip, splitView.Clip));
			});
		}

		[Fact(DisplayName = "A painted title bar with zero opacity does not clip the Shell flyout")]
		public async Task ZeroOpacityTitleBarPreservesShellFlyoutClip()
		{
			SetupBuilder(builder => builder.ConfigureMauiHandlers(handlers =>
				handlers.AddHandler<IContentView, ContentViewHandler>()));

			var shell = await CreateShellAsync(shell =>
			{
				shell.FlyoutBehavior = FlyoutBehavior.Flyout;
				shell.Items.Add(new ContentPage());
			});
			var titleBar = new Microsoft.Maui.Controls.TitleBar { BackgroundColor = Colors.Red, Opacity = 0 };
			var window = new Microsoft.Maui.Controls.Window(shell);

			await CreateHandlerAndAddToWindow<WindowHandlerStub>(window, async handler =>
			{
				var rootView = GetWindowRootView(handler);
				var navigationView = Assert.IsAssignableFrom<RootNavigationView>(rootView.NavigationViewControl);
				shell.FlyoutIsPresented = true;
				await AssertEventually(() => navigationView.IsPaneOpen && navigationView.RootSplitView is { ActualHeight: > 0 });
				var splitView = navigationView.RootSplitView;
				var originalClip = splitView.Clip;

				window.TitleBar = titleBar;
				await AssertEventually(() => rootView.AppTitleBarActualHeight > 0 &&
					titleBar.Handler?.PlatformView is WFrameworkElement { IsLoaded: true, Opacity: 0 });
				Assert.Same(originalClip, splitView.Clip);

				titleBar.Opacity = 0.5;
				await AssertEventually(() => splitView.Clip is WRectangleGeometry clip &&
					!ReferenceEquals(clip, originalClip) &&
					Math.Abs(clip.Rect.Y - rootView.AppTitleBarActualHeight) < 1);
				var titleBarClip = splitView.Clip;

				titleBar.Opacity = 0;
				await AssertEventually(() => ReferenceEquals(originalClip, splitView.Clip));
				titleBar.Opacity = 1;
				await AssertEventually(() => ReferenceEquals(titleBarClip, splitView.Clip));
			});
		}

		[Theory(DisplayName = "A title bar gradient clips the Shell flyout only when a stop is visible")]
		[InlineData(false)]
		[InlineData(true)]
		public async Task TransparentTitleBarGradientPreservesShellFlyoutClip(bool radial)
		{
			SetupBuilder(builder => builder.ConfigureMauiHandlers(handlers =>
				handlers.AddHandler<IContentView, ContentViewHandler>()));

			var transparent = Color.FromArgb("#00FFFFFF");
			var translucent = Color.FromArgb("#85FFFFFF");
			var start = new GradientStop(transparent, 0);
			var end = new GradientStop(transparent, 1);
			GradientBrush brush = radial ? new RadialGradientBrush() : new LinearGradientBrush();
			brush.GradientStops.Add(start);
			brush.GradientStops.Add(end);
			var varyingStop = radial ? start : end;
			var shell = await CreateShellAsync(shell =>
			{
				shell.FlyoutBehavior = FlyoutBehavior.Flyout;
				shell.Items.Add(new ContentPage());
			});
			var window = new Microsoft.Maui.Controls.Window(shell);

			await CreateHandlerAndAddToWindow<WindowHandlerStub>(window, async handler =>
			{
				var rootView = GetWindowRootView(handler);
				var navigationView = Assert.IsAssignableFrom<RootNavigationView>(rootView.NavigationViewControl);
				shell.FlyoutIsPresented = true;
				await AssertEventually(() => navigationView.IsPaneOpen && navigationView.RootSplitView is { ActualHeight: > 0 });
				var splitView = navigationView.RootSplitView;
				var originalClip = splitView.Clip;

				window.TitleBar = new Microsoft.Maui.Controls.TitleBar { Background = brush };
				await AssertEventually(() => rootView.AppTitleBarActualHeight > 0);
				Assert.Same(originalClip, splitView.Clip);

				varyingStop.Color = translucent;
				await AssertEventually(() => splitView.Clip is WRectangleGeometry &&
					!ReferenceEquals(originalClip, splitView.Clip));
				var titleBarClip = splitView.Clip;

				varyingStop.Color = transparent;
				await AssertEventually(() => ReferenceEquals(originalClip, splitView.Clip));
				varyingStop.Color = translucent;
				await AssertEventually(() => ReferenceEquals(titleBarClip, splitView.Clip));
			});
		}

		[Fact(DisplayName = "Custom title bar clip updates after replacing the page while hidden")]
		public async Task CustomTitleBarClipUpdatesAfterPageReplacement()
		{
			SetupBuilder(builder => builder.ConfigureMauiHandlers(handlers =>
				handlers.AddHandler<IContentView, ContentViewHandler>()));

			var shell = await CreateShellAsync(shell => shell.Items.Add(new ContentPage()));
			var replacementShell = await CreateShellAsync(shell => shell.Items.Add(new ContentPage()));
			var titleBar = new Microsoft.Maui.Controls.TitleBar { BackgroundColor = Color.FromArgb("#85FFFFFF") };
			var window = new Microsoft.Maui.Controls.Window(shell) { TitleBar = titleBar };

			await CreateHandlerAndAddToWindow<WindowHandlerStub>(window, async handler =>
			{
				var rootView = GetWindowRootView(handler);
				var originalNavigationView = Assert.IsAssignableFrom<RootNavigationView>(rootView.NavigationViewControl);
				await AssertEventually(() => originalNavigationView.RootSplitView?.Clip is WRectangleGeometry);

				titleBar.IsVisible = false;
				await AssertEventually(() => rootView.AppTitleBarContentControl?.Visibility == Microsoft.UI.Xaml.Visibility.Collapsed);
				window.Page = replacementShell;
				await AssertEventually(() => rootView.NavigationViewControl is not null &&
					!ReferenceEquals(rootView.NavigationViewControl, originalNavigationView));

				var replacementNavigationView = Assert.IsAssignableFrom<RootNavigationView>(rootView.NavigationViewControl);
				titleBar.IsVisible = true;
				await AssertEventually(() => rootView.AppTitleBarActualHeight > 0 &&
					replacementNavigationView.RootSplitView?.Clip is WRectangleGeometry clip &&
					Math.Abs(clip.Rect.Y - rootView.AppTitleBarActualHeight) < 1);
			});
		}

		[Fact(DisplayName = "Default title bar template paints a single background layer")]
		public async Task DefaultTitleBarTemplatePaintsSingleBackgroundLayer()
		{
			SetupBuilder(builder => builder.ConfigureMauiHandlers(handlers =>
				handlers.AddHandler<IContentView, ContentViewHandler>()));

			var translucentColor = Color.FromArgb("#85FFFFFF");
			var updatedColor = Color.FromArgb("#85FF0000");
			var shell = await CreateShellAsync(shell => shell.Items.Add(new ContentPage()));
			var titleBar = new Microsoft.Maui.Controls.TitleBar { BackgroundColor = translucentColor };
			titleBar.Resources.Add(new Controls.Style(typeof(Controls.Grid))
			{
				Setters =
				{
					new Controls.Setter { Property = VisualElement.BackgroundColorProperty, Value = Colors.Blue },
					new Controls.Setter { Property = VisualElement.BackgroundProperty, Value = new SolidColorBrush(Colors.Green) },
					new Controls.Setter { Property = Controls.Grid.RowSpacingProperty, Value = 7d },
				}
			});
			var window = new Microsoft.Maui.Controls.Window(shell) { TitleBar = titleBar };

			await CreateHandlerAndAddToWindow<WindowHandlerStub>(window, async handler =>
			{
				var rootView = GetWindowRootView(handler);
				await AssertEventually(() => rootView.AppTitleBarActualHeight > 0 &&
					titleBar.Handler?.PlatformView is Microsoft.UI.Xaml.Controls.Panel &&
					(titleBar as IContentView).PresentedContent?.Handler?.PlatformView is Microsoft.UI.Xaml.Controls.Panel);

				var titleBarPanel = Assert.IsAssignableFrom<Microsoft.UI.Xaml.Controls.Panel>(titleBar.Handler!.PlatformView);
				var templateRoot = Assert.IsType<Controls.Grid>((titleBar as IContentView).PresentedContent);
				var templatePanel = Assert.IsAssignableFrom<Microsoft.UI.Xaml.Controls.Panel>(templateRoot.Handler!.PlatformView);
				Assert.Equal(7d, templateRoot.RowSpacing);

				void AssertSingleBackgroundLayer(Color expected)
				{
					// Only the TitleBar platform view may paint; a second translucent layer
					// from the template root brightens the title bar over Mica (#31510).
					var titleBarBrush = Assert.IsType<Microsoft.UI.Xaml.Media.SolidColorBrush>(titleBarPanel.Background);
					Assert.Equal(expected.ToWindowsColor(), titleBarBrush.Color);

					Assert.True(Brush.IsNullOrEmpty(templateRoot.Background));
					Assert.Null(templateRoot.BackgroundColor);
					Assert.True(templatePanel.Background is null ||
						templatePanel.Background is Microsoft.UI.Xaml.Media.SolidColorBrush { Color.A: 0 },
						"The default TitleBar template root should not paint the TitleBar background.");
				}

				AssertSingleBackgroundLayer(translucentColor);

				titleBar.BackgroundColor = updatedColor;
				await AssertEventually(() => titleBarPanel.Background is Microsoft.UI.Xaml.Media.SolidColorBrush brush &&
					brush.Color == updatedColor.ToWindowsColor());
				AssertSingleBackgroundLayer(updatedColor);

				titleBar.Background = new SolidColorBrush(translucentColor);
				await AssertEventually(() => titleBarPanel.Background is Microsoft.UI.Xaml.Media.SolidColorBrush brush &&
					brush.Color == translucentColor.ToWindowsColor());
				AssertSingleBackgroundLayer(translucentColor);
			});
		}

		[Fact(DisplayName = "An initially hidden title bar does not clip the Shell flyout or color its button until shown")]
        public async Task InitiallyHiddenTitleBarClipsShellFlyoutOnlyWhenShown()
        {
            SetupBuilder(builder => builder.ConfigureMauiHandlers(handlers =>
                handlers.AddHandler<IContentView, ContentViewHandler>()));
 
            var shell = await CreateShellAsync(shell =>
            {
                shell.FlyoutBehavior = FlyoutBehavior.Flyout;
                shell.Items.Add(new ContentPage());
            });
            var window = new Microsoft.Maui.Controls.Window(shell);
 
            await CreateHandlerAndAddToWindow<WindowHandlerStub>(window, async handler =>
            {
                var rootView = GetWindowRootView(handler);
                var navigationView = Assert.IsAssignableFrom<RootNavigationView>(rootView.NavigationViewControl);
                shell.FlyoutIsPresented = true;
                await AssertEventually(() => navigationView.IsPaneOpen &&
                    navigationView.RootSplitView is { ActualHeight: > 0 });
                var splitView = Assert.IsAssignableFrom<SplitView>(navigationView.RootSplitView);
                var originalClip = splitView.Clip;
 
                var titleBar = new Microsoft.Maui.Controls.TitleBar { IsVisible = false, BackgroundColor = Colors.Red };
                window.TitleBar = titleBar;
                await AssertEventually(() => ReferenceEquals(rootView.TitleBar, titleBar) &&
                    rootView.WindowTitleBarContent?.Visibility == UI.Xaml.Visibility.Collapsed);
                rootView.UpdateLayout();
                Assert.True(navigationView.IsPaneOpen);
                Assert.Same(originalClip, splitView.Clip);
                Assert.Equal(0, Assert.IsType<UI.Xaml.Media.SolidColorBrush>(navigationView.ButtonHolderGrid!.Background).Color.A);
 
                titleBar.IsVisible = true;
                await AssertEventually(() => rootView.AppTitleBarActualHeight > 0 &&
                    splitView.Clip is WRectangleGeometry clip &&
                    !ReferenceEquals(clip, originalClip) &&
                    Math.Abs(clip.Rect.Y - rootView.AppTitleBarActualHeight) < 1);
                Assert.Equal(Colors.Red.ToWindowsColor(),
                    Assert.IsType<UI.Xaml.Media.SolidColorBrush>(navigationView.ButtonHolderGrid!.Background).Color);
            });
        }

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task ClearingFlyoutBackgroundImageRestoresBackground(bool configured)
		{
			SetupBuilder();
			var shell = await CreateShellAsync(shell =>
			{
				shell.FlyoutBehavior = FlyoutBehavior.Locked;
				if (configured)
					shell.FlyoutBackground = new SolidColorBrush(Colors.Blue);
				shell.Items.Add(new ContentPage());
			});

			await CreateHandlerAndAddToWindow<ShellHandler>(shell, async handler =>
			{
				var navigationView = handler.PlatformView;
				await AssertEventually(() => IsViewLaidOut(navigationView));
				var expected = Assert.IsType<UI.Xaml.Media.SolidColorBrush>(navigationView.PaneContentGrid.Background).Color;
				if (configured)
					Assert.Equal(Colors.Blue.ToWindowsColor(), expected);
				handler.GetRequiredService<IFontRegistrar>().Register("dokdo_regular.ttf", "Dokdo");
				var image = new FontImageSource { FontFamily = "Dokdo", Glyph = "X", Size = 24 };
				shell.FlyoutBackgroundImage = image;
				await AssertEventually(() => navigationView.PaneContentGrid.Background is UI.Xaml.Media.ImageBrush);
				shell.FlyoutBackgroundImage = null;
				Assert.Equal(expected, Assert.IsType<UI.Xaml.Media.SolidColorBrush>(navigationView.PaneContentGrid.Background).Color);
			});
		}

		[Fact(DisplayName = "Back Button Enabled/Disabled")]
		public async Task BackButtonEnabledAndDisabled()
		{
			SetupBuilder();
			var shell = await CreateShellAsync((shell) =>
			{
				shell.Items.Add(new ContentPage());
			});

			await CreateHandlerAndAddToWindow<ShellHandler>(shell, async (handler) =>
			{
				var rootNavView = (handler.PlatformView);
				Assert.False(rootNavView.IsBackEnabled);
				await shell.Navigation.PushAsync(new ContentPage());
				Assert.True(rootNavView.IsBackEnabled);
				Shell.SetBackButtonBehavior(shell.CurrentPage,
					new BackButtonBehavior()
					{
						IsEnabled = false
					});
				Assert.False(rootNavView.IsBackEnabled);
			});
		}

		[Fact(DisplayName = "Shell with Single Content Page Has Panes Disabled")]
		public async Task BasicShellHasPaneDisplayModeDisabled()
		{
			SetupBuilder();
			var shell = await CreateShellAsync((shell) =>
			{
				shell.Items.Add(new ContentPage());
			});

			await CreateHandlerAndAddToWindow<ShellHandler>(shell, (handler) =>
			{
				var rootNavView = (handler.PlatformView);
				var shellItemView = shell.CurrentItem.Handler.PlatformView as UI.Xaml.Controls.NavigationView;
				var expected = UI.Xaml.Controls.NavigationViewPaneDisplayMode.LeftMinimal;

				Assert.False(rootNavView.IsPaneToggleButtonVisible);
				Assert.False(shellItemView.IsPaneToggleButtonVisible);

				Assert.Equal(expected, rootNavView.PaneDisplayMode);
				Assert.Equal(expected, shellItemView.PaneDisplayMode);

				return Task.CompletedTask;
			});
		}

		[Fact(DisplayName = "Shell With Only Flyout Items")]
		public async Task ShellWithOnlyFlyoutItems()
		{
			SetupBuilder();
			var shell = await CreateShellAsync((shell) =>
			{
				var shellItem1 = new FlyoutItem();
				shellItem1.Items.Add(new ContentPage());

				var shellItem2 = new FlyoutItem();
				shellItem2.Items.Add(new ContentPage());

				shell.Items.Add(shellItem1);
				shell.Items.Add(shellItem2);
			});

			await CreateHandlerAndAddToWindow<ShellHandler>(shell, (handler) =>
			{
				var rootNavView = (handler.PlatformView);
				var shellItemView = shell.CurrentItem.Handler.PlatformView as UI.Xaml.Controls.NavigationView;
				var expectedRoot = UI.Xaml.Controls.NavigationViewPaneDisplayMode.LeftMinimal;
				var expectedShellItems = UI.Xaml.Controls.NavigationViewPaneDisplayMode.LeftMinimal;

				Assert.True(rootNavView.IsPaneToggleButtonVisible);
				Assert.False(shellItemView.IsPaneToggleButtonVisible);
				Assert.Equal(expectedRoot, rootNavView.PaneDisplayMode);
				Assert.Equal(expectedShellItems, shellItemView.PaneDisplayMode);

				return Task.CompletedTask;
			});
		}

		[Fact(DisplayName = "Shell With Only Top Tabs")]
		public async Task ShellWithOnlyTopTabs()
		{
			SetupBuilder();
			var shell = await CreateShellAsync((shell) =>
			{
				var shellItem = new TabBar();
				var shellSection1 = new ShellSection();
				shellSection1.Items.Add(new ContentPage());

				var shellSection2 = new ShellSection();
				shellSection2.Items.Add(new ContentPage());

				shellItem.Items.Add(shellSection1);
				shellItem.Items.Add(shellSection2);

				shell.Items.Add(shellItem);
			});

			await CreateHandlerAndAddToWindow<ShellHandler>(shell, (handler) =>
			{
				var rootNavView = (handler.PlatformView);
				var shellItemView = shell.CurrentItem.Handler.PlatformView as UI.Xaml.Controls.NavigationView;
				var expectedRoot = UI.Xaml.Controls.NavigationViewPaneDisplayMode.LeftMinimal;
				var expectedShellItems = UI.Xaml.Controls.NavigationViewPaneDisplayMode.Top;

				Assert.False(rootNavView.IsPaneToggleButtonVisible);
				Assert.False(shellItemView.IsPaneToggleButtonVisible);
				Assert.Equal(expectedRoot, rootNavView.PaneDisplayMode);
				Assert.Equal(expectedShellItems, shellItemView.PaneDisplayMode);

				return Task.CompletedTask;
			});
		}

		[Fact(DisplayName = "Flyout Locked Offset from AppTitleBar")]
		public async Task FlyoutLockedOffsetFromAppTitleBar()
		{
			SetupBuilder();
			var label = new Controls.StackLayout()
			{
				HeightRequest = 10
			};

			var shell = await InvokeOnMainThreadAsync(() =>
			{
				return new Shell()
				{
					FlyoutHeader = label,
					Items =
					{
						new ContentPage()
					},
					FlyoutBehavior = FlyoutBehavior.Locked
				};
			});

			await CreateHandlerAndAddToWindow<ShellHandler>(shell, (handler) =>
			{
				var rootManager = handler.MauiContext.GetNavigationRootManager();
				var position = label.GetLocationRelativeTo(rootManager.AppTitleBar);
				var distance = rootManager.AppTitleBar.ActualHeight - position.Value.Y;
				Assert.True(Math.Abs(distance) < 1);
				return Task.CompletedTask;
			});
		}

		[Fact(DisplayName = "Flyout Locked Offsets Correctly from Content")]
		public async Task FlyoutLockedOffsetsCorrectlyFromContent()
		{
			SetupBuilder();
			var flyoutContent = new VerticalStackLayout()
			{
				HorizontalOptions = LayoutOptions.Fill
			};

			var contentPage = new ContentPage()
			{
				Content = new VerticalStackLayout()
			};

			var shell = await InvokeOnMainThreadAsync(() =>
			{
				return new Shell()
				{
					FlyoutContent = flyoutContent,
					CurrentItem = contentPage,
					FlyoutBehavior = FlyoutBehavior.Locked
				};
			});

			await CreateHandlerAndAddToWindow<ShellHandler>(shell, (handler) =>
			{
				var position = contentPage.GetLocationRelativeTo(flyoutContent);

				var distance = position.Value.X - flyoutContent.Width;
				Assert.True(Math.Abs(distance) < 1);
				return Task.CompletedTask;
			});
		}

		[Fact(DisplayName = "Content Offsets Correctly From App Title Bar")]
		public async Task ContentOffsetsCorrectlyFromAppTitleBar()
		{
			SetupBuilder();
			var flyoutContent = new VerticalStackLayout()
			{
				HorizontalOptions = LayoutOptions.Fill
			};

			var contentPage = new ContentPage()
			{
				Content = new VerticalStackLayout()
			};

			var shell = await InvokeOnMainThreadAsync(() =>
			{
				return new Shell()
				{
					FlyoutContent = flyoutContent,
					CurrentItem = contentPage,
					FlyoutBehavior = FlyoutBehavior.Locked
				};
			});

			await CreateHandlerAndAddToWindow<ShellHandler>(shell, (handler) =>
			{
				var rootManager = handler.MauiContext.GetNavigationRootManager();

				var position = contentPage.GetLocationRelativeTo(rootManager.AppTitleBar);
				var distance = rootManager.AppTitleBar.ActualHeight - position.Value.Y;
				Assert.True(Math.Abs(distance) < 1);
				return Task.CompletedTask;
			});
		}

		[Fact(DisplayName = "Shell Has Correct Item Count")]
		public async Task ShellContentHasCorrectItemCount()
		{
			SetupBuilder();

			var content1 = new ShellContent();
			content1.Title = "Hello";
			content1.Route = $"...";
			content1.Content = new ContentPage();

			var content2 = new ShellContent();
			content2.Title = "World";
			content2.Route = $"...";
			content2.Content = new ContentPage();

			var shell = await CreateShellAsync((shell) =>
			{
				shell.Items.Add(content1);
				shell.Items.Add(content2);
			});

			await CreateHandlerAndAddToWindow<ShellHandler>(shell, (handler) =>
			{
				shell.FlyoutBehavior = FlyoutBehavior.Flyout;
				handler.PlatformView.UpdateMenuItemSource();

				var items = handler.PlatformView.MenuItemsSource as ObservableCollection<object>;
				Assert.True(items.Count == 2);
				return Task.CompletedTask;
			});
		}

		[Fact(DisplayName = "Single Shell Section with Multiple Children")]
		public async Task SingleShellSectionWithMultipleChildren()
		{
			SetupBuilder();
			var page1 = new ContentPage();
			var page2 = new ContentPage();

			var shell = await CreateShellAsync((shell) =>
			{
				var shellSection1 = new ShellSection()
				{
					Items =
					{
						new ShellContent(){ Content = page1, Title = "Content 1"},
						new ShellContent(){ Content = page2, Title = "Content 2"},
					}
				};

				shell.Items.Add(shellSection1);
			});

			await CreateHandlerAndAddToWindow<ShellHandler>(shell, async (handler) =>
			{
				var navigationView =
					shell.CurrentItem.Handler.PlatformView as MauiNavigationView;

				// Ensure that top tabs are displayed because there are multiple child tabs
				Assert.Equal(UI.Xaml.Controls.NavigationViewPaneDisplayMode.Top, navigationView.PaneDisplayMode);
				var navViewItem = navigationView.SelectedItem as NavigationViewItemViewModel;

				// Make sure the correct ShellContent is set as the selected item on NavigationView
				Assert.Equal(shell.CurrentContent.Title, (navViewItem.Data as ShellContent)?.Title);

				// Change to other tab
				shell.CurrentItem = shell.CurrentItem.CurrentItem.Items[1];
				await OnLoadedAsync(page2);

				// Ensure that top tabs are maintained
				Assert.Equal(UI.Xaml.Controls.NavigationViewPaneDisplayMode.Top, navigationView.PaneDisplayMode);

				// Make sure the selected item is correctly updated
				navViewItem = navigationView.SelectedItem as NavigationViewItemViewModel;
				Assert.Equal(shell.CurrentContent.Title, (navViewItem.Data as ShellContent)?.Title);

			});
		}

		[Fact(DisplayName = "Single Tab Bar with Multiple Children")]
		public async Task SingleTabBarWithMultipleChildren()
		{
			SetupBuilder();
			var page1 = new ContentPage();
			var page2 = new ContentPage();

			var shell = await CreateShellAsync((shell) =>
			{
				var shellSection1 = new TabBar()
				{
					Items =
					{
						new ShellContent() { Content = page1, Title = "Content 1"},
						new ShellContent() { Content = page2, Title = "Content 2"},
					}
				};

				shell.Items.Add(shellSection1);
			});

			await CreateHandlerAndAddToWindow<ShellHandler>(shell, async (handler) =>
			{
				var navigationView =
					shell.CurrentItem.Handler.PlatformView as MauiNavigationView;

				var menuItems = navigationView.MenuItemsSource as IList<NavigationViewItemViewModel>;
				Assert.Equal(2, menuItems.Count);

				// Ensure that top tabs are displayed because there are multiple child tabs
				Assert.Equal(UI.Xaml.Controls.NavigationViewPaneDisplayMode.Top, navigationView.PaneDisplayMode);
				var navViewItem = navigationView.SelectedItem as NavigationViewItemViewModel;

				// Make sure the correct ShellContent is set as the selected item on NavigationView
				Assert.Equal(shell.CurrentContent.Title, (navViewItem.Data as ShellContent)?.Title);

				// Change to other tab
				shell.CurrentItem = shell.CurrentItem.Items[1].CurrentItem;
				await OnLoadedAsync(page2);

				// Ensure that top tabs are maintained
				Assert.Equal(UI.Xaml.Controls.NavigationViewPaneDisplayMode.Top, navigationView.PaneDisplayMode);

				// Make sure the selected item is correctly updated
				navViewItem = navigationView.SelectedItem as NavigationViewItemViewModel;
				Assert.Equal(shell.CurrentContent.Title, (navViewItem.Data as ShellContent)?.Title);

			});
		}

		[Theory(DisplayName = "Flyout selection follows deferred navigation")]
		[InlineData(false)]
		[InlineData(true)]
		public async Task FlyoutSelectionFollowsDeferredNavigation(bool acceptNavigation)
		{
			SetupBuilder();

			var firstPage = new ContentPage();
			var secondPage = new ContentPage();
			var firstItem = new FlyoutItem
			{
				Title = "First",
				Items = { new ShellContent { Content = firstPage } }
			};
			var secondItem = new FlyoutItem
			{
				Title = "Second",
				Items = { new ShellContent { Content = secondPage } }
			};

			var shell = await CreateShellAsync(shell =>
			{
				shell.Items.Add(firstItem);
				shell.Items.Add(secondItem);
			});

			await CreateHandlerAndAddToWindow<ShellHandler>(shell, async handler =>
			{
				var navigationView = handler.PlatformView;
				await OpenFlyout(handler);

				WNavigationViewItem secondNativeItem = null;
				await AssertEventually(() =>
				 (secondNativeItem = navigationView.GetChildren<WNavigationViewItem>()
				  .FirstOrDefault(item => IsNavigationViewItemFor(item, secondItem))) != null,
				 message: "Second flyout item was not realized");

				Assert.Same(firstItem, (navigationView.SelectedItem as NavigationViewItemViewModel)?.Data);
				Assert.Same(firstPage, shell.CurrentPage);

				var navigating = new TaskCompletionSource<ShellNavigatingEventArgs>(TaskCreationOptions.RunContinuationsAsynchronously);
				var navigated = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
				ShellNavigatingDeferral deferral = null;
				EventHandler<ShellNavigatingEventArgs> onNavigating = (sender, args) =>
				{
					deferral = args.GetDeferral();
					navigating.TrySetResult(args);
				};
				EventHandler<ShellNavigatedEventArgs> onNavigated = (sender, args) => navigated.TrySetResult();
				shell.Navigating += onNavigating;
				shell.Navigated += onNavigated;

				try
				{
					ClickNavigationViewItem(secondNativeItem);
					var args = await navigating.Task.WaitAsync(TimeSpan.FromSeconds(5));
					Assert.NotNull(deferral);

					await WaitForFlyoutDispatcherIdle(navigationView);
					Assert.Same(firstItem, shell.CurrentItem);
					Assert.Same(firstPage, shell.CurrentPage);
					Assert.Same(firstItem, (navigationView.SelectedItem as NavigationViewItemViewModel)?.Data);

					if (!acceptNavigation)
						Assert.True(args.Cancel());

					deferral.Complete();
					deferral = null;

					if (acceptNavigation)
						await navigated.Task.WaitAsync(TimeSpan.FromSeconds(5));

					await WaitForFlyoutDispatcherIdle(navigationView);
					Assert.Same(acceptNavigation ? secondItem : firstItem, shell.CurrentItem);
					Assert.Same(acceptNavigation ? secondPage : firstPage, shell.CurrentPage);
					Assert.Same(acceptNavigation ? secondItem : firstItem,
					 (navigationView.SelectedItem as NavigationViewItemViewModel)?.Data);
				}
				finally
				{
					shell.Navigating -= onNavigating;
					shell.Navigated -= onNavigated;
					deferral?.Complete();
				}
			});
		}

		[Fact]
		public async Task InvokingCurrentContentInMultipleItemSectionPreservesFlyoutSelection()
		{
			SetupBuilder();

			var firstPage = new ContentPage();
			var firstContent = new ShellContent { Title = "First", Content = firstPage };
			var section = new ShellSection
			{
				FlyoutDisplayOptions = FlyoutDisplayOptions.AsMultipleItems,
				Items =
				{
					firstContent,
					new ShellContent { Title = "Second", Content = new ContentPage() }
				}
			};
			var shell = await CreateShellAsync(shell => shell.Items.Add(section));

			await CreateHandlerAndAddToWindow<ShellHandler>(shell, async handler =>
			{
				var navigationView = handler.PlatformView;
				await OpenFlyout(handler);

				WNavigationViewItem firstNativeItem = null;
				await AssertEventually(() =>
					(firstNativeItem = navigationView.GetChildren<WNavigationViewItem>()
						.FirstOrDefault(item => IsNavigationViewItemFor(item, firstContent))) != null,
					message: "First flyout content was not realized");

				var currentItem = shell.CurrentItem;
				ClickNavigationViewItem(firstNativeItem);

				await WaitForFlyoutDispatcherIdle(navigationView);
				Assert.Same(currentItem, shell.CurrentItem);
				Assert.Same(section, currentItem.CurrentItem);
				Assert.Same(firstContent, section.CurrentItem);
				Assert.Same(firstPage, shell.CurrentPage);
				Assert.Same(firstContent, (navigationView.SelectedItem as NavigationViewItemViewModel)?.Data);
			});
		}

		[Fact]
		public async Task FlyoutSelectionRestorationPreservesCurrentItemMapperCustomization()
		{
			SetupBuilder();

			var firstItem = new FlyoutItem
			{
				Title = "First",
				Items = { new ShellContent { Content = new ContentPage() } }
			};
			var secondItem = new FlyoutItem
			{
				Title = "Second",
				Items = { new ShellContent { Content = new ContentPage() } }
			};
			var shell = await CreateShellAsync(shell =>
			{
				shell.Items.Add(firstItem);
				shell.Items.Add(secondItem);
			});

			await CreateHandlerAndAddToWindow<ShellHandler>(shell, async handler =>
			{
				var navigationView = handler.PlatformView;
				await WaitForFlyoutDispatcherIdle(navigationView);
				Assert.Same(firstItem, (navigationView.SelectedItem as NavigationViewItemViewModel)?.Data);

				// Scope the customization to this handler instead of changing the shared mapper.
				var originalMapper = handler._mapper;
				var mapper = new PropertyMapper<Shell, ShellHandler>(originalMapper);
				mapper.AppendToMapping(nameof(Shell.CurrentItem), (h, _) => h.PlatformView.SelectedItem = null);
				handler._mapper = mapper;
				try
				{
					handler.UpdateValue(nameof(Shell.CurrentItem));
					Assert.Null(navigationView.SelectedItem);

					await WaitForFlyoutDispatcherIdle(navigationView);
					Assert.Null(navigationView.SelectedItem);
					Assert.Same(firstItem, shell.CurrentItem);
				}
				finally
				{
					handler._mapper = originalMapper;
				}
			});
		}

		static Task WaitForFlyoutDispatcherIdle(ShellView navigationView)
		{
			var idle = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			if (!navigationView.DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () => idle.TrySetResult()))
				idle.TrySetException(new InvalidOperationException("Unable to queue flyout dispatcher idle callback."));

			return idle.Task.WaitAsync(TimeSpan.FromSeconds(5));
		}


		[Fact(DisplayName = "Selected Item On ShellView Correct With Implict Flyout Item")]
		public async Task SelectedItemOnShellViewCorrectWithImplictFlyoutItem()
		{
			SetupBuilder();
			var page1 = new ContentPage();
			var page2 = new ContentPage();
			var page3 = new ContentPage();

			var flyoutItem1 = new FlyoutItem()
			{
				Items =
				{
					new ShellContent() { Content = page1, Title = "Content 1"},
				}
			};

			var flyoutItem2ShellSection = new ShellSection()
			{
				Items =
				{
					new ShellContent() { Content = page2, Title = "Content 2"},
				}
			};


			var flyoutItem3ShellContent = new ShellContent()
			{
				Content = page3,
				Title = "Content 3"
			};


			var shell = await CreateShellAsync((shell) =>
			{
				shell.Items.Add(flyoutItem1);
				shell.Items.Add(flyoutItem2ShellSection);
			});

			await CreateHandlerAndAddToWindow<ShellHandler>(shell, async (handler) =>
			{
				var navigationView =
					handler.PlatformView as MauiNavigationView;

				Assert.Equal(flyoutItem1, (navigationView.SelectedItem as NavigationViewItemViewModel).Data);

				// Switch to Shell Section 
				shell.CurrentItem = flyoutItem2ShellSection;
				await OnLoadedAsync(page2);
				Assert.Equal(flyoutItem2ShellSection, (navigationView.SelectedItem as NavigationViewItemViewModel).Data);

				// Switch to Shell Content 
				shell.CurrentItem = flyoutItem3ShellContent;
				await OnLoadedAsync(page3);
				Assert.Equal(flyoutItem3ShellContent, (navigationView.SelectedItem as NavigationViewItemViewModel).Data);
			});
		}

		[Fact(DisplayName = "Navigate back and forth doesn't crash")]
		public async Task NavigateBackAndForthDoesntCrash()
		{
			SetupBuilder();

			var shell = await CreateShellAsync(shell =>
			{
				shell.CurrentItem = new ContentPage();
			});

			await CreateHandlerAndAddToWindow<ShellHandler>(shell, async (handler) =>
			{
				var secondPage = new ContentPage();

				for (int i = 0; i < 5; i++)
				{
					await shell.Navigation.PushAsync(secondPage, false);
					await Task.Delay(100);
					await shell.Navigation.PopToRootAsync(false);
					await Task.Delay(100);
				}
				Assert.NotNull(shell.Handler);
			});
		}

		[Fact(DisplayName = "Shell Toolbar With Only MenuBarItems Is Visible")]
		public async Task ShellToolbarWithOnlyMenuBarItemsIsVisible()
		{
			SetupBuilder();

			var shell = await CreateShellAsync((shell) =>
			{
				var contentPage = new ContentPage();
				var menuFlyoutItem = new Controls.MenuFlyoutItem { Text = "Test" };
				var menuBarItem = new Controls.MenuBarItem { Text = "File" };
				menuBarItem.Add(menuFlyoutItem);
				contentPage.MenuBarItems.Add(menuBarItem);

				shell.Items.Add(contentPage);
			});

			await CreateHandlerAndAddToWindow<ShellHandler>(shell, (handler) =>
			{
				Assert.True(IsNavigationBarVisible(handler));

				return Task.CompletedTask;
			});
		}

		[Fact(DisplayName = "Shell Toolbar With Only ToolbarItems Is Visible")]
		public async Task ShellToolbarWithOnlyToolbarItemsIsVisible()
		{
			SetupBuilder();

			var shell = await CreateShellAsync((shell) =>
			{
				var contentPage = new ContentPage();
				var toolbarItem = new ToolbarItem { Text = "Test" };
				contentPage.ToolbarItems.Add(toolbarItem);

				shell.Items.Add(contentPage);
			});

			await CreateHandlerAndAddToWindow<ShellHandler>(shell, (handler) =>
			{
				Assert.True(IsNavigationBarVisible(handler));

				return Task.CompletedTask;
			});
		}

		[Fact]
		public async Task EmptyShellHasNoTopMargin()
		{
			SetupBuilder();

			var mainPage = new ContentPage();
			var shell = new Shell() { CurrentItem = mainPage };

			await CreateHandlerAndAddToWindow<ShellHandler>(shell, async (handler) =>
			{
				await AssertEventually(() => mainPage.ToPlatform().GetLocationOnScreen().Value.Y > 0);
				var appTitleBarHeight = GetWindowRootView(handler).AppTitleBarActualHeight;
				var position = mainPage.ToPlatform().GetLocationOnScreen();

				Assert.True(Math.Abs(position.Value.Y - appTitleBarHeight) < 1);
			});
		}

		protected async Task OpenFlyout(ShellHandler shellRenderer, TimeSpan? timeOut = null)
		{
			timeOut = timeOut ?? TimeSpan.FromSeconds(2);

			var navView = (shellRenderer.PlatformView as ShellView);

			if (navView.IsPaneOpen)
				return;

			TaskCompletionSource<object> taskCompletionSource = new TaskCompletionSource<object>();
			navView.PaneOpened += OnPaneOpened;
			navView.IsPaneOpen = true;

			await taskCompletionSource.Task.WaitAsync(timeOut.Value);

			void OnPaneOpened(NavigationView sender, object args)
			{
				navView.PaneOpened -= OnPaneOpened;
				taskCompletionSource.SetResult(true);
			}
		}

		internal Graphics.Rect GetFrameRelativeToFlyout(ShellHandler handler, IView view)
		{
			var shellView = handler.PlatformView as ShellView;
			var flyoutContainer = shellView.RootSplitView.FindName("PaneContentGrid") as UIElement;
			var titleBar = handler.MauiContext.GetNavigationRootManager().AppTitleBar;
			var platformView = view.Handler.PlatformView as FrameworkElement;
			var point = platformView.GetLocationRelativeTo(flyoutContainer);

			// We subtract the titlebar height because the PaneContentGrid extends into the titlebar area but
			// our flyout content is already offset from the title bar
			return new Graphics.Rect(point.Value.X, point.Value.Y - titleBar.ActualHeight, platformView.ActualWidth, platformView.ActualHeight);
		}

		internal Graphics.Rect GetFlyoutFrame(ShellHandler shellRenderer)
		{
			throw new NotImplementedException();
		}

		// this is only relevant on windows where the title/backbutton aren't in the same
		// area
		[Fact(DisplayName = "Shell Toolbar not visible when only back button is present")]
		public async Task ShellToolbarNotVisibleWhenOnlyBackButtonIsPresent()
		{
			SetupBuilder();

			var shell = await CreateShellAsync((shell) =>
			{
				shell.CurrentItem = new ContentPage();
			});

			await CreateHandlerAndAddToWindow<ShellHandler>(shell, async (handler) =>
			{
				await shell.Navigation.PushAsync(new ContentPage());
				Assert.False(IsNavigationBarVisible(handler));
			});
		}

		[Fact]
		public async Task SelectingTabUpdatesSelectedFlyoutItem()
		{
			SetupBuilder();

			var flyoutItem = new FlyoutItem()
			{
				FlyoutDisplayOptions = FlyoutDisplayOptions.AsMultipleItems,
				Items =
				{
					new ShellContent()
					{
						Content = new ContentPage()
					}
				}
			};

			var tabItems = new Tab()
			{
				Items =
				{
					new ShellContent()
					{
						Content = new ContentPage()
					},
					new ShellContent()
					{
						Content = new ContentPage()
					}
				}
			};

			var shell = await CreateShellAsync((shell) =>
			{
				flyoutItem.Items.Add(tabItems);
				shell.Items.Add(flyoutItem);
				shell.FlyoutBehavior = FlyoutBehavior.Locked;
			});

			await CreateHandlerAndAddToWindow<ShellHandler>(shell, async (handler) =>
			{
				var flyoutItems = shell.FlyoutItems.Cast<IReadOnlyList<Element>>().ToList();
				var rootView = handler.PlatformView as MauiNavigationView;
				var tabbedView = (flyoutItem.Handler.PlatformView as MauiNavigationView);

				var platformTabItems = tabbedView.MenuItemsSource as IList<NavigationViewItemViewModel>;
				var platformFlyoutItems = rootView.MenuItemsSource as IList<object>;

				var selectedTabItem = tabbedView.SelectedItem as NavigationViewItemViewModel;

				// check that the initial flyout item is selected
				Assert.Equal((rootView.SelectedItem as NavigationViewItemViewModel).Data, flyoutItems[0][0]);
				Assert.Equal(selectedTabItem.Data, flyoutItem.Items[0].Items[0]);

				tabbedView.SelectedItem = platformTabItems[1].MenuItemsSource[1];

				// Wait for the selected item to propagate to the rootview
				await AssertEventually(() => (rootView.SelectedItem as NavigationViewItemViewModel).Data == flyoutItems[0][1]);

				// Verify that the flyout item updates
				Assert.Equal((rootView.SelectedItem as NavigationViewItemViewModel).Data, flyoutItems[0][1]);
			});
		}

		[Fact(DisplayName = "Shell FlyoutItem Grid with Star Column Expands to Full Pane Width")]
		public async Task ShellFlyoutItemGridExpandsToFullPaneWidth()
		{
			// Regression test for https://github.com/dotnet/maui/issues/19542
			// ShellFlyoutItemView was clipping its content to the minimum measured width
			// instead of the final arranged width, causing Grid star columns to not expand.
			SetupBuilder();

			var shell = await CreateShellAsync(shell =>
			{
				shell.FlyoutBehavior = FlyoutBehavior.Flyout;

				shell.ItemTemplate = new Controls.DataTemplate(() =>
				{
					var grid = new Controls.Grid
					{
						ColumnDefinitions =
						{
							new Controls.ColumnDefinition { Width = GridLength.Auto },
							new Controls.ColumnDefinition { Width = GridLength.Star },
							new Controls.ColumnDefinition { Width = GridLength.Auto }
						}
					};

					grid.Add(new Label { Text = "L" }, 0, 0);
					grid.Add(new Label { Text = "Title" }, 1, 0);
					grid.Add(new Label { Text = "R" }, 2, 0);

					return grid;
				});

				var flyoutItem = new FlyoutItem { Title = "Test Item" };
				flyoutItem.Items.Add(new ShellContent { Content = new ContentPage() });
				shell.Items.Add(flyoutItem);
			});

			await CreateHandlerAndAddToWindow<ShellHandler>(shell, async (handler) =>
			{
				await OpenFlyout(handler);

				// WinUI can create off-tree template instances while preparing the flyout.
				// Select a live item after layout instead of retaining the first template.
				Controls.Platform.ShellFlyoutItemView flyoutItemView = null;
				await AssertEventually(() =>
				{
					flyoutItemView = handler.PlatformView.GetChildren<ShellFlyoutItemView>()
						.FirstOrDefault(item => item.IsLoaded && item.ActualWidth > 0 &&
							item.Content is WFrameworkElement content && content.IsLoaded && content.ActualWidth > 0);
					return flyoutItemView != null;
				});

				// The Clip must cover the full arranged width, not just the minimum measured width.
				// Before the fix, Clip was set in MeasureOverride using request.Width (too small).
				// After the fix, Clip is set in ArrangeOverride using finalSize.Width (correct).
				var clip = flyoutItemView.Clip as WRectangleGeometry;
				Assert.NotNull(clip);
				Assert.Equal(Math.Round(flyoutItemView.ActualWidth), Math.Round(clip.Rect.Width));
			});
		}

		async Task TapToSelect(ContentPage page)
		{
			var shellContent = page.Parent as ShellContent;
			var shellSection = shellContent.Parent as ShellSection;
			var shellItem = shellSection.Parent as ShellItem;
			var shell = shellItem.Parent as Shell;

			await OnNavigatedToAsync(shell.CurrentPage);

			if (shellItem != shell.CurrentItem)
				throw new NotImplementedException();

			if (shellSection != shell.CurrentItem.CurrentItem)
				throw new NotImplementedException();

			var mauiNavigationView = shellItem.Handler.PlatformView as MauiNavigationView;
			var navSource = mauiNavigationView.MenuItemsSource as IEnumerable;

			bool found = false;
			foreach (NavigationViewItemViewModel item in navSource)
			{
				if (item.Data == shellContent)
				{
					mauiNavigationView.SelectedItem = item;
					found = true;
					break;
				}
				else if (item.MenuItemsSource is IEnumerable children)
				{
					foreach (NavigationViewItemViewModel childContent in children)
					{
						if (childContent.Data == shellContent)
						{
							mauiNavigationView.SelectedItem = childContent;
							found = true;
							break;
						}
					}
				}

				if (found)
					break;
			}

			if (!found)
				throw new InvalidOperationException("Unable to locate page inside platform shell components");

			await OnNavigatedToAsync(page);
		}

		MauiNavigationView GetNavigationView(ShellHandler shellHandler) =>
			shellHandler.PlatformView;

		internal static AnimatedIcon GetNativeAnimatedIcon(ShellHandler shellHandler) =>
			shellHandler.PlatformView.TogglePaneButton?.GetFirstDescendant<AnimatedIcon>();
	}
}
