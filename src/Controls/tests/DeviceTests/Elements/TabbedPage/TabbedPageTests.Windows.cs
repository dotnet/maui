#nullable enable annotations
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Handlers;
using Microsoft.Maui.DeviceTests.Stubs;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform;
using Xunit;
using static Microsoft.Maui.DeviceTests.AssertHelpers;
using WContentPresenter = Microsoft.UI.Xaml.Controls.ContentPresenter;
using WFrame = Microsoft.UI.Xaml.Controls.Frame;
using WFrameworkElement = Microsoft.UI.Xaml.FrameworkElement;
using WPage = Microsoft.UI.Xaml.Controls.Page;
using WSolidColorBrush = Microsoft.UI.Xaml.Media.SolidColorBrush;

namespace Microsoft.Maui.DeviceTests
{

	[Category(TestCategory.TabbedPage)]
	public partial class TabbedPageTests : ControlsHandlerTestBase
	{
		[Fact]
		public async Task EmptySidebarTabbedPageDoesNotPinTheNavigationRootAfterPop()
		{
			SetupBuilder();
			var navigation = new NavigationPage(new ContentPage());
			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(navigation), async handler =>
			{
				var tabs = CreateBasicTabbedPage();
				tabs.TabBarDisplayMode = TabBarDisplayMode.Sidebar;
				await navigation.PushAsync(tabs);
				var nav = GetMauiNavigationView(handler.MauiContext);
				Assert.Equal(UI.Xaml.Controls.NavigationViewPaneDisplayMode.Left, nav.PaneDisplayMode);

				tabs.Children.Clear();
				await navigation.PopAsync();

				Assert.Null(nav.PinPaneDisplayModeTo);
				Assert.Equal(UI.Xaml.Controls.NavigationViewPaneDisplayMode.LeftMinimal, nav.PaneDisplayMode);
				Assert.False(nav.IsPaneOpen);
			});
		}

		[Fact]
		public async Task DefaultTabsKeepNativeCollectionObserversAcrossPages()
		{
			SetupBuilder();
			var first = new TabbedPage { Children = { new ContentPage() } };
			var second = new TabbedPage { Children = { new ContentPage(), new ContentPage() } };
			var navigation = new NavigationPage(first);
			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(navigation), async handler =>
			{
				var nav = GetMauiNavigationView(handler.MauiContext);
				await AssertEventually(() => nav.MenuItemsSource is INotifyCollectionChanged);
				var source = Assert.IsAssignableFrom<INotifyCollectionChanged>(nav.MenuItemsSource);
				int additions = 0;
				NotifyCollectionChangedEventHandler changed = (_, args) =>
				{
					if (args.Action == NotifyCollectionChangedAction.Add)
						additions++;
				};
				source.CollectionChanged += changed;
				try
				{
					await navigation.PushAsync(second, false);
					Assert.Same(source, nav.MenuItemsSource);
					Assert.True(additions > 0);
					await navigation.PopAsync(false);
					Assert.Same(source, nav.MenuItemsSource);
				}
				finally
				{
					source.CollectionChanged -= changed;
				}
			});
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(false, true)]
		[InlineData(true, false)]
		[InlineData(true, true)]
		public async Task CoveredDefaultTabsNotifyNativeCollectionObservers(bool secondTabbedPage, bool replaceItemsSource)
		{
			SetupBuilder();
			var first = CreateBasicTabbedPage();
			var tabs = secondTabbedPage ? CreateBasicTabbedPage() : first;
			var navigation = new NavigationPage(first);
			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(navigation), async handler =>
			{
				var nav = GetMauiNavigationView(handler.MauiContext);
				if (secondTabbedPage)
					await navigation.PushAsync(tabs, false);

				await AssertEventually(() => nav.MenuItemsSource is ObservableCollection<NavigationViewItemViewModel>);
				var source = Assert.IsAssignableFrom<ObservableCollection<NavigationViewItemViewModel>>(nav.MenuItemsSource);
				if (replaceItemsSource)
				{
					source = new ObservableCollection<NavigationViewItemViewModel>(source);
					nav.MenuItemsSource = source;
				}
				var changes = new List<NotifyCollectionChangedAction>();
				NotifyCollectionChangedEventHandler changed = (_, args) => changes.Add(args.Action);
				source.CollectionChanged += changed;
				try
				{
					await navigation.PushAsync(new ContentPage(), false);
					var selectedTab = tabs.CurrentPage;
					changes.Clear();
					if (secondTabbedPage)
					{
						first.Children.Add(new ContentPage());
						Assert.Empty(changes);
					}

					var child = new ContentPage();
					tabs.Children.Add(child);
					Assert.Equal(new[] { NotifyCollectionChangedAction.Add }, changes);
					tabs.Children.Remove(child);
					Assert.Equal(new[] { NotifyCollectionChangedAction.Add, NotifyCollectionChangedAction.Remove }, changes);
					Assert.Same(source, nav.MenuItemsSource);
					Assert.Equal(UI.Xaml.Controls.NavigationViewPaneDisplayMode.LeftMinimal, nav.PaneDisplayMode);
					Assert.False(nav.IsPaneOpen);
					Assert.Null(nav.SelectedItem);

					await navigation.PopAsync(false);
					Assert.Same(source, nav.MenuItemsSource);
					Assert.Same(selectedTab, Assert.IsType<NavigationViewItemViewModel>(nav.SelectedItem).Data);
				}
				finally
				{
					source.CollectionChanged -= changed;
				}
			});
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(false, true)]
		[InlineData(true, false)]
		[InlineData(true, true)]
		public async Task DefaultTabsKeepAppMappingOrderAndCallbacksAfterPop(bool coverWithTabs, bool customizeItemsSource)
		{
			const string key = "NavigationViewSelectionIndicatorForeground";
			var updatedColors = new List<string>();
			bool customizeWhileCovered = false;
			bool customizeOnReturn = false;
			bool appSawFrameworkColor = false;
			SetupBuilder(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				handlers.AddHandler<TabbedPage>(_ =>
				{
					var mapper = new PropertyMapper<ITabbedView, ITabbedViewHandler>(TabbedViewHandler.Mapper);
					mapper.AppendToMapping(nameof(TabbedPage.BarTextColor), (_, _) => updatedColors.Add(nameof(TabbedPage.BarTextColor)));
					mapper.AppendToMapping(nameof(TabbedPage.SelectedTabColor), (handler, _) =>
					{
						updatedColors.Add(nameof(TabbedPage.SelectedTabColor));
						if (customizeWhileCovered)
						{
							var nav = GetMauiNavigationView(handler.MauiContext);
							appSawFrameworkColor = nav.TopNavArea.Resources.TryGetValue(key, out var value) &&
								value is WSolidColorBrush brush && brush.Color == Colors.Orange.ToWindowsColor();
							nav.UpdateTopNavigationViewItemSelectedColor(new SolidPaint(Colors.Purple));
						}
					});
					mapper.AppendToMapping(nameof(TabbedPage.UnselectedTabColor), (_, _) => updatedColors.Add(nameof(TabbedPage.UnselectedTabColor)));
					mapper.AppendToMapping(nameof(TabbedPage.BarBackgroundColor), (_, _) => updatedColors.Add(nameof(TabbedPage.BarBackgroundColor)));
					mapper.AppendToMapping(nameof(TabbedPage.ItemsSource), (handler, _) =>
					{
						if (customizeItemsSource && customizeOnReturn)
							GetMauiNavigationView(handler.MauiContext).UpdateTopNavigationViewItemSelectedColor(new SolidPaint(Colors.Red));
					});
					return new TabbedViewHandler(mapper);
				});
			}));
			var tabs = CreateBasicTabbedPage();
			tabs.SelectedTabColor = Colors.Blue;
			var navigation = new NavigationPage(tabs);
			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(navigation), async handler =>
			{
				var nav = GetMauiNavigationView(handler.MauiContext);
				await AssertEventually(() => nav.TopNavArea?.Resources.ContainsKey(key) == true);
				Assert.Equal(Colors.Blue.ToWindowsColor(), ReadIndicator().Color);

				await navigation.PushAsync(coverWithTabs ? CreateBasicTabbedPage() : new ContentPage(), false);
				updatedColors.Clear();
				customizeWhileCovered = true;
				tabs.UnselectedTabColor = Colors.Green;
				tabs.SelectedTabColor = Colors.Orange;
				Assert.True(appSawFrameworkColor);
				Assert.Equal(Colors.Purple.ToWindowsColor(), ReadIndicator().Color);
				tabs.BarBackgroundColor = Colors.White;
				tabs.BarTextColor = Colors.Black;
				string[] expectedUpdates = [nameof(TabbedPage.UnselectedTabColor), nameof(TabbedPage.SelectedTabColor), nameof(TabbedPage.BarBackgroundColor), nameof(TabbedPage.BarTextColor)];
				Assert.Equal(expectedUpdates, updatedColors);
				Assert.Equal(Colors.Purple.ToWindowsColor(), ReadIndicator().Color);

				customizeOnReturn = true;
				await navigation.PopAsync(false);

				Assert.Equal((customizeItemsSource ? Colors.Red : Colors.Purple).ToWindowsColor(), ReadIndicator().Color);
				Assert.Equal(expectedUpdates, updatedColors);

				WSolidColorBrush ReadIndicator() => Assert.IsType<WSolidColorBrush>(nav.TopNavArea.Resources[key]);
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task ColorReplayStopsWhenAppMappingRestoresDefaultTabs(bool firstReplay)
		{
			const string key = "NavigationViewSelectionIndicatorForeground";
			const string selectedText = "TopNavigationViewItemForegroundSelected";
			const string unselectedText = "TopNavigationViewItemForeground";
			var tabs = CreateBasicTabbedPage();
			tabs.SelectedTabColor = Colors.Orange;
			tabs.BarTextColor = Colors.Blue;
			bool restoreDefault = false;
			int selectedMappings = 0;
			int unselectedMappings = 0;
			SetupBuilder(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				handlers.AddHandler<TabbedPage>(_ =>
				{
					var mapper = new PropertyMapper<ITabbedView, ITabbedViewHandler>(TabbedViewHandler.Mapper);
					mapper.AppendToMapping(nameof(TabbedPage.BarTextColor), (_, _) =>
					{
						if (restoreDefault)
							tabs.TabBarDisplayMode = TabBarDisplayMode.Default;
					});
					mapper.AppendToMapping(nameof(TabbedPage.SelectedTabColor), (_, _) => selectedMappings++);
					mapper.AppendToMapping(nameof(TabbedPage.UnselectedTabColor), (_, _) => unselectedMappings++);
					return new TabbedViewHandler(mapper);
				});
			}));

			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(tabs), async handler =>
			{
				var nav = GetMauiNavigationView(handler.MauiContext);
				await AssertEventually(() => nav.TopNavArea?.Resources.ContainsKey(key) == true && nav.SelectedItem is NavigationViewItemViewModel);
				var item = Assert.IsType<NavigationViewItemViewModel>(nav.SelectedItem);
				nav.UpdateTopNavigationViewItemTextSelectedColor(new SolidPaint(Colors.Purple));
				nav.UpdateTopNavigationViewItemTextColor(new SolidPaint(Colors.Green));
				var nativeSelectedTitle = item.SelectedTitleColor;
				var nativeUnselectedTitle = item.UnselectedTitleColor;
				var nativeSelectedText = nav.TopNavArea.Resources[selectedText];
				var nativeUnselectedText = nav.TopNavArea.Resources[unselectedText];
				var nativeIndicator = new WSolidColorBrush(Colors.Purple.ToWindowsColor());
				nav.TopNavArea.Resources[key] = nativeIndicator;

				if (!firstReplay)
				{
					tabs.TabBarDisplayMode = TabBarDisplayMode.Automatic;
					Assert.NotSame(nativeIndicator, nav.TopNavArea.Resources[key]);
				}
				selectedMappings = unselectedMappings = 0;
				restoreDefault = true;
				if (firstReplay)
					tabs.TabBarDisplayMode = TabBarDisplayMode.Sidebar;
				else
					tabs.Handler.UpdateValue(nameof(TabbedPage.TabBarDisplayMode));

				Assert.Equal(TabBarDisplayMode.Default, tabs.TabBarDisplayMode);
				Assert.Same(nativeSelectedTitle, item.SelectedTitleColor);
				Assert.Same(nativeUnselectedTitle, item.UnselectedTitleColor);
				Assert.Same(nativeSelectedText, nav.TopNavArea.Resources[selectedText]);
				Assert.Same(nativeUnselectedText, nav.TopNavArea.Resources[unselectedText]);
				Assert.Same(nativeIndicator, nav.TopNavArea.Resources[key]);
				// A nested assignment to TabBarDisplayMode is queued while its setter is active.
				// A replay initiated through the handler can apply Default immediately instead.
				Assert.Equal(firstReplay ? 1 : 0, selectedMappings);
				Assert.Equal(firstReplay ? 1 : 0, unselectedMappings);
			});
		}

		[Fact]
		public async Task ColorReplayRestoresDefaultTabsDuringItemNotification()
		{
			SetupBuilder();
			var tabs = CreateBasicTabbedPage(pages: new[]
			{
				new ContentPage { Title = "First" },
				new ContentPage { Title = "Second" }
			});
			tabs.BarTextColor = Colors.Blue;
			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(tabs), async handler =>
			{
				var nav = GetMauiNavigationView(handler.MauiContext);
				await AssertEventually(() => nav.TopNavArea is not null && nav.SelectedItem is NavigationViewItemViewModel);
				var items = Assert.IsAssignableFrom<IList<NavigationViewItemViewModel>>(nav.MenuItemsSource);
				var nativeTitle = new WSolidColorBrush(Colors.Purple.ToWindowsColor());
				items[0].UnselectedTitleColor = items[1].UnselectedTitleColor = nativeTitle;
				bool restored = false;
				items[0].PropertyChanged += OnPropertyChanged;
				try
				{
					tabs.TabBarDisplayMode = TabBarDisplayMode.Sidebar;
					Assert.True(restored);
					Assert.Equal(TabBarDisplayMode.Default, tabs.TabBarDisplayMode);
					Assert.Same(nativeTitle, items[0].UnselectedTitleColor);
					Assert.Same(nativeTitle, items[1].UnselectedTitleColor);
				}
				finally
				{
					items[0].PropertyChanged -= OnPropertyChanged;
				}

				void OnPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
				{
					if (restored || args.PropertyName != nameof(NavigationViewItemViewModel.TitleColor))
						return;
					restored = true;
					tabs.TabBarDisplayMode = TabBarDisplayMode.Default;
				}
			});
		}

		// ResourceDictionary.ContainsKey can also report framework theme resources, so check local entries.
		static bool HasLocalResource(UI.Xaml.ResourceDictionary resources, string key)
		{
			foreach (var entry in resources)
			{
				if (Equals(entry.Key, key))
					return true;
			}
			return false;
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task TopTabTextResourcesCanBeReplacedIndividually(bool selected)
		{
			SetupBuilder();
			var tabs = CreateBasicTabbedPage();
			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(tabs), async handler =>
			{
				var nav = GetMauiNavigationView(handler.MauiContext);
				await AssertEventually(() => nav.TopNavArea is not null);
				var first = selected ? "TopNavigationViewItemForegroundSelected" : "TopNavigationViewItemForeground";
				var later = selected ? "TopNavigationViewItemForegroundSelectedPointerOver" : "TopNavigationViewItemForegroundPointerOver";
				if (selected)
					nav.UpdateTopNavigationViewItemTextSelectedColor(new SolidPaint(Colors.Purple));
				else
					nav.UpdateTopNavigationViewItemTextColor(new SolidPaint(Colors.Purple));
				var resources = nav.TopNavArea.Resources;
				var firstBrush = resources[first];

				var replacement = new WSolidColorBrush(Colors.Pink.ToWindowsColor());
				resources[later] = replacement;

				Assert.Same(replacement, resources[later]);
				Assert.True(HasLocalResource(resources, first));
				Assert.Same(firstBrush, resources[first]);
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task ColorReplayRestoresDefaultTabsDuringThemeRefresh(bool exitDuringIndicatorUpdate)
		{
			SetupBuilder();
			var tabs = CreateBasicTabbedPage();
			tabs.BarTextColor = Colors.Blue;
			tabs.SelectedTabColor = Colors.Orange;
			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(tabs), async handler =>
			{
				const string textKey = "TopNavigationViewItemForeground";
				const string indicatorKey = "NavigationViewSelectionIndicatorForeground";
				var nav = GetMauiNavigationView(handler.MauiContext);
				await AssertEventually(() => nav.TopNavArea is not null && nav.SelectedItem is NavigationViewItemViewModel);
				var area = nav.TopNavArea;
				var item = Assert.IsType<NavigationViewItemViewModel>(nav.SelectedItem);
				var nativeText = new WSolidColorBrush(Colors.Purple.ToWindowsColor());
				var nativeIndicator = new WSolidColorBrush(Colors.Purple.ToWindowsColor());
				area.Resources[textKey] = item.UnselectedTitleColor = nativeText;
				area.Resources[indicatorKey] = item.SelectedForeground = nativeIndicator;
				var watchedKey = exitDuringIndicatorUpdate ? indicatorKey : textKey;
				var watchedBrush = exitDuringIndicatorUpdate ? nativeIndicator : nativeText;
				bool restored = false;
				long token = area.RegisterPropertyChangedCallback(WFrameworkElement.RequestedThemeProperty, (_, _) =>
				{
					if (restored || ReferenceEquals(area.Resources[watchedKey], watchedBrush))
						return;
					restored = true;
					tabs.TabBarDisplayMode = TabBarDisplayMode.Default;
				});
				try
				{
					tabs.TabBarDisplayMode = TabBarDisplayMode.Sidebar;
					Assert.True(restored);
					Assert.Equal(TabBarDisplayMode.Default, tabs.TabBarDisplayMode);
					Assert.Equal(UI.Xaml.Controls.NavigationViewPaneDisplayMode.Top, nav.PaneDisplayMode);
					Assert.Same(nativeText, area.Resources[textKey]);
					Assert.Same(nativeIndicator, area.Resources[indicatorKey]);
					Assert.Same(nativeText, item.UnselectedTitleColor);
					Assert.Same(nativeIndicator, item.SelectedForeground);
				}
				finally
				{
					area.UnregisterPropertyChangedCallback(WFrameworkElement.RequestedThemeProperty, token);
				}
			});
		}

		[Fact]
		public async Task ColorReplayKeepsNewerBarTextColorFromThemeRefresh()
		{
			SetupBuilder();
			var tabs = CreateBasicTabbedPage();
			tabs.BarTextColor = Colors.Blue;
			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(tabs), async handler =>
			{
				var nav = GetMauiNavigationView(handler.MauiContext);
				await AssertEventually(() => nav.TopNavArea is not null && nav.PaneContentGrid is not null &&
					nav.SelectedItem is NavigationViewItemViewModel);
				var top = nav.TopNavArea;
				var item = Assert.IsType<NavigationViewItemViewModel>(nav.SelectedItem);
				bool changed = false;
				long token = top.RegisterPropertyChangedCallback(WFrameworkElement.RequestedThemeProperty, (_, _) =>
				{
					if (changed)
						return;
					changed = true;
					tabs.BarTextColor = Colors.Green;
				});
				try
				{
					tabs.TabBarDisplayMode = TabBarDisplayMode.Sidebar;
					Assert.True(changed);
					AssertGreen(top.Resources["TopNavigationViewItemForegroundSelected"]);
					AssertGreen(item.SelectedTitleColor);
					AssertGreen(item.UnselectedTitleColor);
					AssertGreen(nav.PaneContentGrid.Resources["NavigationViewItemForegroundSelected"]);

					tabs.TabBarDisplayMode = TabBarDisplayMode.Default;
					AssertGreen(top.Resources["TopNavigationViewItemForegroundSelected"]);
					AssertGreen(item.SelectedTitleColor);
					AssertGreen(item.UnselectedTitleColor);
				}
				finally
				{
					top.UnregisterPropertyChangedCallback(WFrameworkElement.RequestedThemeProperty, token);
				}
			});

			static void AssertGreen(object? value) =>
				Assert.Equal(Colors.Green.ToWindowsColor(), Assert.IsType<WSolidColorBrush>(value).Color);
		}

		[Fact]
		public async Task DisappearingTabsDoNotCollapseSidebarClaimedBySelectionCallback()
		{
			SetupBuilder();
			var first = CreateBasicTabbedPage();
			first.TabBarDisplayMode = TabBarDisplayMode.Sidebar;
			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(new NavigationPage(first)), async windowHandler =>
			{
				var nav = GetMauiNavigationView(windowHandler.MauiContext);
				await AssertEventually(() => nav.SelectedItem is not null && nav.IsPaneOpen);
				var replacement = CreateBasicTabbedPage();
				replacement.TabBarDisplayMode = TabBarDisplayMode.Sidebar;
				var replacementHandler = new TabbedViewHandler();
				replacementHandler.SetMauiContext(windowHandler.MauiContext);
				var attached = false;
				long token = nav.RegisterPropertyChangedCallback(UI.Xaml.Controls.NavigationView.SelectedItemProperty, (_, _) =>
				{
					if (attached || nav.SelectedItem is not null)
						return;

					attached = true;
					replacement.Handler = replacementHandler;
				});
				try
				{
					first.SendDisappearing();
					Assert.True(attached);
					Assert.Same(replacementHandler, replacement.Handler);
					Assert.Equal(UI.Xaml.Controls.NavigationViewPaneDisplayMode.Left, nav.PinPaneDisplayModeTo);
					Assert.Equal(UI.Xaml.Controls.NavigationViewPaneDisplayMode.Left, nav.PaneDisplayMode);
					Assert.True(nav.IsPaneOpen);
				}
				finally
				{
					nav.UnregisterPropertyChangedCallback(UI.Xaml.Controls.NavigationView.SelectedItemProperty, token);
					replacement.Handler = null;
				}
			});
		}

		[Fact]
		public async Task BackgroundMappingDoesNotRepaintSidebarClaimedByNativeCallback()
		{
			SetupBuilder();
			var first = CreateBasicTabbedPage();
			first.TabBarDisplayMode = TabBarDisplayMode.Sidebar;
			first.BarBackgroundColor = Colors.Blue;
			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(new NavigationPage(first)), async windowHandler =>
			{
				var nav = GetMauiNavigationView(windowHandler.MauiContext);
				await AssertEventually(() => nav.TopNavArea is not null &&
					nav.PaneContentGrid?.Background is WSolidColorBrush brush && brush.Color == Colors.Blue.ToWindowsColor());
				var replacement = CreateBasicTabbedPage();
				replacement.TabBarDisplayMode = TabBarDisplayMode.Sidebar;
				replacement.BarBackgroundColor = Colors.Green;
				var replacementHandler = new TabbedViewHandler();
				replacementHandler.SetMauiContext(windowHandler.MauiContext);
				var top = nav.TopNavArea;
				bool attached = false;
				long token = top.RegisterPropertyChangedCallback(UI.Xaml.Controls.StackPanel.BackgroundProperty, (_, _) =>
				{
					if (attached)
						return;

					attached = true;
					replacement.Handler = replacementHandler;
				});
				try
				{
					first.BarBackgroundColor = Colors.Red;
					Assert.True(attached);
					Assert.Equal(Colors.Green.ToWindowsColor(), Assert.IsType<WSolidColorBrush>(nav.PaneContentGrid.Background).Color);
				}
				finally
				{
					top.UnregisterPropertyChangedCallback(UI.Xaml.Controls.StackPanel.BackgroundProperty, token);
					replacement.Handler = null;
				}
			});
		}

		[Fact]
		public async Task ForegroundMappingDoesNotRepaintSidebarClaimedByNativeCallback()
		{
			SetupBuilder();
			var first = CreateBasicTabbedPage();
			first.TabBarDisplayMode = TabBarDisplayMode.Sidebar;
			first.BarTextColor = Colors.Red;
			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(new NavigationPage(first)), async windowHandler =>
			{
				const string topSelectedKey = "TopNavigationViewItemForegroundSelected";
				const string sidebarSelectedKey = "NavigationViewItemForegroundSelected";
				var nav = GetMauiNavigationView(windowHandler.MauiContext);
				await AssertEventually(() => nav.TopNavArea is not null && nav.PaneContentGrid is not null &&
					nav.SelectedItem is NavigationViewItemViewModel);
				var replacement = CreateBasicTabbedPage();
				replacement.TabBarDisplayMode = TabBarDisplayMode.Sidebar;
				replacement.BarTextColor = Colors.Green;
				var replacementHandler = new TabbedViewHandler();
				replacementHandler.SetMauiContext(windowHandler.MauiContext);
				var top = nav.TopNavArea;
				bool attached = false;
				long token = top.RegisterPropertyChangedCallback(WFrameworkElement.RequestedThemeProperty, (_, _) =>
				{
					if (attached)
						return;

					attached = true;
					replacement.Handler = replacementHandler;
				});
				try
				{
					first.BarTextColor = Colors.Blue;
					Assert.True(attached);
					AssertGreen(nav.TopNavArea.Resources[topSelectedKey]);
					AssertGreen(nav.PaneContentGrid.Resources[sidebarSelectedKey]);
					var item = Assert.IsType<NavigationViewItemViewModel>(nav.SelectedItem);
					Assert.Same(replacement.CurrentPage, item.Data);
					AssertGreen(item.UnselectedTitleColor);
					AssertGreen(item.SelectedTitleColor);
				}
				finally
				{
					top.UnregisterPropertyChangedCallback(WFrameworkElement.RequestedThemeProperty, token);
					replacement.Handler = null;
				}
			});

			static void AssertGreen(object? value) =>
				Assert.Equal(Colors.Green.ToWindowsColor(), Assert.IsType<WSolidColorBrush>(value).Color);
		}

		[Fact]
		public async Task BackgroundReplayPreservesColorChangedByNativeCallback()
		{
			SetupBuilder();
			var tabs = CreateBasicTabbedPage();
			tabs.TabBarDisplayMode = TabBarDisplayMode.Sidebar;
			tabs.BarBackgroundColor = Colors.Blue;
			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(tabs), async handler =>
			{
				var nav = GetMauiNavigationView(handler.MauiContext);
				await AssertEventually(() => nav.TopNavArea is not null &&
					nav.PaneContentGrid?.Background is WSolidColorBrush brush && brush.Color == Colors.Blue.ToWindowsColor());
				var top = nav.TopNavArea;
				top.Background = new WSolidColorBrush(Colors.Purple.ToWindowsColor());
				var property = UI.Xaml.Controls.StackPanel.BackgroundProperty;
				bool updated = false;
				long token = top.RegisterPropertyChangedCallback(property, (_, _) =>
				{
					if (updated)
						return;
					updated = true;
					tabs.BarBackgroundColor = Colors.Green;
				});
				try
				{
					tabs.Handler.UpdateValue(nameof(TabbedPage.TabBarDisplayMode));
					Assert.True(updated);
					Assert.Equal(Colors.Green.ToWindowsColor(), Assert.IsType<WSolidColorBrush>(top.Background).Color);
					Assert.Equal(Colors.Green.ToWindowsColor(), Assert.IsType<WSolidColorBrush>(nav.PaneContentGrid.Background).Color);
				}
				finally
				{
					top.UnregisterPropertyChangedCallback(property, token);
				}
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task BackgroundReplayRestoresNativeBackgroundWhenCallbackExitsSidebar(bool useBinding)
		{
			SetupBuilder();
			var tabs = CreateBasicTabbedPage();
			tabs.BarBackgroundColor = Colors.Blue;
			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(new NavigationPage(tabs)), async handler =>
			{
				var nav = GetMauiNavigationView(handler.MauiContext);
				await AssertEventually(() => nav.TopNavArea is not null);
				var top = nav.TopNavArea;
				var customBackground = new WSolidColorBrush(Colors.Purple.ToWindowsColor());
				var property = UI.Xaml.Controls.StackPanel.BackgroundProperty;
				var binding = useBinding ? new UI.Xaml.Data.Binding { Source = customBackground } : null;
				if (binding is not null)
					top.SetBinding(property, binding);
				else
					top.Background = customBackground;
				bool exited = false;
				long token = top.RegisterPropertyChangedCallback(property, (_, _) =>
				{
					if (exited)
						return;
					exited = true;
					tabs.TabBarDisplayMode = TabBarDisplayMode.Default;
				});
				try
				{
					tabs.TabBarDisplayMode = TabBarDisplayMode.Sidebar;

					Assert.True(exited);
					Assert.Equal(TabBarDisplayMode.Default, tabs.TabBarDisplayMode);
					Assert.Equal(UI.Xaml.Controls.NavigationViewPaneDisplayMode.Top, nav.PaneDisplayMode);
					Assert.Same(customBackground, top.Background);
					Assert.Same(binding, top.GetBindingExpression(property)?.ParentBinding);
				}
				finally
				{
					top.UnregisterPropertyChangedCallback(property, token);
				}
			});
		}

		[Fact]
		public async Task InitialPaneModeCallbackCanDisconnectTabbedPageHandler()
		{
			SetupBuilder();
			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(new NavigationPage(new ContentPage())), async windowHandler =>
			{
				var nav = GetMauiNavigationView(windowHandler.MauiContext);
				await AssertEventually(() => nav.TopNavArea is not null);
				var toggleWasVisible = nav.IsPaneToggleButtonVisible;
				var tabs = CreateBasicTabbedPage();
				tabs.TabBarDisplayMode = TabBarDisplayMode.Sidebar;
				var handler = new TabbedViewHandler();
				handler.SetMauiContext(windowHandler.MauiContext);
				bool disconnected = false;
				long token = nav.RegisterPropertyChangedCallback(UI.Xaml.Controls.NavigationView.PaneDisplayModeProperty, (_, _) =>
				{
					if (nav.PaneDisplayMode != UI.Xaml.Controls.NavigationViewPaneDisplayMode.Left || disconnected)
						return;
					disconnected = true;
					((IElementHandler)handler).DisconnectHandler();
				});
				try
				{
					tabs.Handler = handler;
					Assert.True(disconnected);
					Assert.Null(tabs.Handler);
					Assert.Null(nav.PinPaneDisplayModeTo);
					Assert.Equal(UI.Xaml.Controls.NavigationViewPaneDisplayMode.LeftMinimal, nav.PaneDisplayMode);
					Assert.Equal(toggleWasVisible, nav.IsPaneToggleButtonVisible);
					Assert.False(nav.IsPaneOpen);
				}
				finally
				{
					nav.UnregisterPropertyChangedCallback(UI.Xaml.Controls.NavigationView.PaneDisplayModeProperty, token);
					tabs.Handler = null;
				}
			});
		}

		[Fact]
		public async Task RestoringDefaultBackgroundCanDisconnectTabbedPageHandler()
		{
			SetupBuilder();
			var tabs = CreateBasicTabbedPage();
			tabs.TabBarDisplayMode = TabBarDisplayMode.Sidebar;
			tabs.BarBackgroundColor = Colors.Blue;
			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(new NavigationPage(tabs)), async windowHandler =>
			{
				var nav = GetMauiNavigationView(windowHandler.MauiContext);
				await AssertEventually(() => nav.PaneContentGrid?.Background is WSolidColorBrush brush &&
					brush.Color == Colors.Blue.ToWindowsColor());
				var pane = nav.PaneContentGrid;
				var handler = tabs.Handler;
				bool disconnected = false;
				long token = pane.RegisterPropertyChangedCallback(UI.Xaml.Controls.Grid.BackgroundProperty, (_, _) =>
				{
					if (disconnected)
						return;
					disconnected = true;
					handler.DisconnectHandler();
				});
				try
				{
					tabs.TabBarDisplayMode = TabBarDisplayMode.Default;
					Assert.True(disconnected);
					Assert.Null(tabs.Handler);
					Assert.Null(nav.PinPaneDisplayModeTo);
					Assert.Equal(UI.Xaml.Controls.NavigationViewPaneDisplayMode.LeftMinimal, nav.PaneDisplayMode);
					Assert.False(nav.IsPaneOpen);
				}
				finally
				{
					pane.UnregisterPropertyChangedCallback(UI.Xaml.Controls.Grid.BackgroundProperty, token);
				}
			});
		}

		[Fact]
		public async Task ReturningToDefaultRestoresSidebarForegroundAfterBackgroundReentry()
		{
			const string key = "NavigationViewItemForegroundSelected";
			SetupBuilder();
			var tabs = CreateBasicTabbedPage();
			tabs.BarBackgroundColor = Colors.Blue;
			tabs.BarTextColor = Colors.Blue;
			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(tabs), async handler =>
			{
				var nav = GetMauiNavigationView(handler.MauiContext);
				await AssertEventually(() => nav.PaneContentGrid is not null);
				var pane = nav.PaneContentGrid;
				var purple = new WSolidColorBrush(Colors.Purple.ToWindowsColor());
				var green = new WSolidColorBrush(Colors.Green.ToWindowsColor());
				pane.Background = purple;
				pane.Resources[key] = green;
				tabs.TabBarDisplayMode = TabBarDisplayMode.Sidebar;
				bool reentered = false;
				long token = pane.RegisterPropertyChangedCallback(UI.Xaml.Controls.Grid.BackgroundProperty, (_, _) =>
				{
					if (reentered || !ReferenceEquals(pane.Background, purple))
						return;
					reentered = true;
					tabs.TabBarDisplayMode = TabBarDisplayMode.Sidebar;
				});
				try
				{
					tabs.ClearValue(TabbedPage.TabBarDisplayModeProperty);
					Assert.True(reentered);
					Assert.Equal(TabBarDisplayMode.Sidebar, tabs.TabBarDisplayMode);
					tabs.TabBarDisplayMode = TabBarDisplayMode.Default;
					Assert.Same(purple, pane.Background);
					Assert.Same(green, pane.Resources[key]);
				}
				finally
				{
					pane.UnregisterPropertyChangedCallback(UI.Xaml.Controls.Grid.BackgroundProperty, token);
				}
			});
		}

		[Fact]
		public async Task ReapplyingNavigationViewTemplateReplaysTabbedPageSidebarAppearance()
		{
			const string key = "NavigationViewSelectionIndicatorForeground";
			SetupBuilder();
			var tabs = CreateBasicTabbedPage();
			tabs.TabBarDisplayMode = TabBarDisplayMode.Sidebar;
			tabs.BarBackgroundColor = Colors.Blue;
			tabs.SelectedTabColor = Colors.Orange;
			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(tabs), async handler =>
			{
				var nav = GetMauiNavigationView(handler.MauiContext);
				await AssertEventually(() => nav.PaneContentGrid?.Background is WSolidColorBrush);
				var original = nav.PaneContentGrid;
				var template = nav.Template;
				nav.Template = null;
				nav.Template = template;
				nav.ApplyTemplate();
				await AssertEventually(() => nav.PaneContentGrid is not null && !ReferenceEquals(original, nav.PaneContentGrid));
				Assert.Equal(Colors.Blue.ToWindowsColor(), Assert.IsType<WSolidColorBrush>(nav.PaneContentGrid.Background).Color);
				Assert.Equal(Colors.Orange.ToWindowsColor(), Assert.IsType<WSolidColorBrush>(nav.PaneContentGrid.Resources[key]).Color);
			});
		}

		[Fact]
		public async Task RemovingNonCurrentSidebarTabReleasesPageBindingContextAndTabItem()
		{
			SetupBuilder();
			var last = new ContentPage { IconImageSource = new FontImageSource { Glyph = "A" } };
			var tabs = new TabbedPage { Children = { new ContentPage(), new ContentPage(), last } };
			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(tabs), async handler =>
			{
				var nav = GetMauiNavigationView(handler.MauiContext);
				await AssertEventually(() => nav.MenuItemsSource is IList<NavigationViewItemViewModel> { Count: 3 });
				tabs.TabBarDisplayMode = TabBarDisplayMode.Sidebar;
				Assert.Equal(UI.Xaml.Controls.NavigationViewPaneDisplayMode.Left, nav.PaneDisplayMode);

				var items = Assert.IsAssignableFrom<IList<NavigationViewItemViewModel>>(nav.MenuItemsSource);
				var references = RemoveMiddleTab(tabs, items);
				await AssertionExtensions.WaitForGC(references);
				GC.KeepAlive(tabs);
			});
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		static WeakReference[] RemoveMiddleTab(TabbedPage tabs, IList<NavigationViewItemViewModel> items)
		{
			var removed = tabs.Children[1];
			var bindingContext = new object();
			removed.BindingContext = bindingContext;
			Assert.NotSame(tabs.CurrentPage, removed);
			Assert.Same(removed, items[1].Data);
			// SyncItems reuses view models by position, so removing the middle tab drops the last item.
			var removedItem = items[^1];
			Assert.NotNull(removedItem.Icon);

			tabs.Children.RemoveAt(1);

			Assert.DoesNotContain(removed, tabs.Children);
			Assert.Equal(2, items.Count);
			Assert.Same(tabs.Children[1], items[1].Data);
			Assert.DoesNotContain(removedItem, items);
			return [new WeakReference(removed), new WeakReference(bindingContext), new WeakReference(removedItem)];
		}

		[Theory]
		[InlineData(TabBarDisplayMode.TabBar)]
		[InlineData(TabBarDisplayMode.Automatic)]
		[InlineData(TabBarDisplayMode.Sidebar)]
		public async Task AdaptiveTopTabsKeepNativeIndicatorWhenSelectedTabColorIsUnset(TabBarDisplayMode initialMode)
		{
			SetupBuilder();
			var tabs = CreateBasicTabbedPage();
			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(tabs), async handler =>
			{
				const string key = "NavigationViewSelectionIndicatorForeground";
				var nav = GetMauiNavigationView(handler.MauiContext);
				nav.Width = nav.MinWidth = nav.MaxWidth = 800;
				await AssertEventually(() => nav.ActualWidth == 800 && nav.TopNavArea is not null);
				var nativeBrush = new WSolidColorBrush(Colors.Green.ToWindowsColor());
				nav.TopNavArea.Resources[key] = nativeBrush;

				tabs.TabBarDisplayMode = initialMode;
				if (initialMode == TabBarDisplayMode.Sidebar)
				{
					Assert.Equal(UI.Xaml.Controls.NavigationViewPaneDisplayMode.Left, nav.PaneDisplayMode);
					tabs.TabBarDisplayMode = TabBarDisplayMode.Automatic;
				}

				Assert.Equal(UI.Xaml.Controls.NavigationViewPaneDisplayMode.Top, nav.PaneDisplayMode);
				Assert.Same(nativeBrush, nav.TopNavArea.Resources[key]);

				tabs.SelectedTabColor = Colors.Orange;
				Assert.Equal(Colors.Orange.ToWindowsColor(), Assert.IsType<WSolidColorBrush>(nav.TopNavArea.Resources[key]).Color);
				tabs.SelectedTabColor = null;
				Assert.False(HasLocalResource(nav.TopNavArea.Resources, key));
			});
		}

		[Theory]
		[InlineData(TabBarDisplayMode.TabBar)]
		[InlineData(TabBarDisplayMode.Automatic)]
		[InlineData(TabBarDisplayMode.Sidebar)]
		public async Task AdaptiveTopTabsKeepNativeTitleColorsWhenManagedColorsAreUnset(TabBarDisplayMode mode)
		{
			(bool Bar, bool Selected, bool Unselected) mapped = default;
			SetupBuilder(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				handlers.AddHandler<TabbedPage>(_ =>
				{
					var mapper = new PropertyMapper<ITabbedView, ITabbedViewHandler>(TabbedViewHandler.Mapper);
					mapper.AppendToMapping(nameof(TabbedPage.BarTextColor), (_, _) => mapped.Bar = true);
					mapper.AppendToMapping(nameof(TabbedPage.SelectedTabColor), (_, _) => mapped.Selected = true);
					mapper.AppendToMapping(nameof(TabbedPage.UnselectedTabColor), (_, _) => mapped.Unselected = true);
					return new TabbedViewHandler(mapper);
				});
			}));
			var tabs = CreateBasicTabbedPage();
			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(tabs), async handler =>
			{
				const string selectedKey = "TopNavigationViewItemForegroundSelected";
				const string unselectedKey = "TopNavigationViewItemForeground";
				var nav = GetMauiNavigationView(handler.MauiContext);
				nav.Width = nav.MinWidth = nav.MaxWidth = 800;
				await AssertEventually(() => nav.ActualWidth == 800 && nav.TopNavArea is not null &&
					nav.SelectedItem is NavigationViewItemViewModel);
				var item = Assert.IsType<NavigationViewItemViewModel>(nav.SelectedItem);
				nav.UpdateTopNavigationViewItemTextSelectedColor(new SolidPaint(Colors.Purple));
				nav.UpdateTopNavigationViewItemTextColor(new SolidPaint(Colors.Green));
				var resources = nav.TopNavArea.Resources;
				var selected = resources[selectedKey];
				var unselected = resources[unselectedKey];

				mapped = default;
				tabs.TabBarDisplayMode = mode;
				Assert.Equal((true, true, true), mapped);
				if (mode == TabBarDisplayMode.Sidebar)
				{
					Assert.Equal(UI.Xaml.Controls.NavigationViewPaneDisplayMode.Left, nav.PaneDisplayMode);
					AssertNativeTitles();
					tabs.TabBarDisplayMode = TabBarDisplayMode.Automatic;
				}
				Assert.Equal(UI.Xaml.Controls.NavigationViewPaneDisplayMode.Top, nav.PaneDisplayMode);
				AssertNativeTitles();

				tabs.BarTextColor = Colors.Orange;
				Assert.Equal(Colors.Orange.ToWindowsColor(), Assert.IsType<WSolidColorBrush>(item.SelectedTitleColor).Color);
				Assert.Equal(Colors.Orange.ToWindowsColor(), Assert.IsType<WSolidColorBrush>(item.UnselectedTitleColor).Color);
				tabs.BarTextColor = null;
				Assert.False(HasLocalResource(resources, selectedKey));
				Assert.False(HasLocalResource(resources, unselectedKey));
				Assert.Null(item.SelectedTitleColor);
				Assert.Null(item.UnselectedTitleColor);

				tabs.SelectedTabColor = Colors.Orange;
				nav.UpdateTopNavigationViewItemTextSelectedColor(new SolidPaint(Colors.Purple));
				nav.UpdateTopNavigationViewItemTextColor(new SolidPaint(Colors.Green));
				unselected = resources[unselectedKey];
				tabs.Handler.UpdateValue(nameof(TabbedPage.TabBarDisplayMode));

				Assert.Equal(Colors.Orange.ToWindowsColor(), Assert.IsType<WSolidColorBrush>(resources[selectedKey]).Color);
				Assert.Same(unselected, resources[unselectedKey]);
				Assert.Same(unselected, item.UnselectedTitleColor);

				void AssertNativeTitles()
				{
					Assert.Same(selected, resources[selectedKey]);
					Assert.Same(unselected, resources[unselectedKey]);
					Assert.Same(selected, item.SelectedTitleColor);
					Assert.Same(unselected, item.UnselectedTitleColor);
				}
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task NativeIconForegroundBindingSurvivesReentrantAdaptiveTabExit(bool exitFromItemNotification)
		{
			SetupBuilder();
			var tabs = CreateBasicTabbedPage();
			tabs.Children[0].IconImageSource = new FontImageSource { Glyph = "A" };
			tabs.SelectedTabColor = Colors.Orange;
			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(tabs), async handler =>
			{
				var nav = GetMauiNavigationView(handler.MauiContext);
				await AssertEventually(() => nav.TopNavArea is not null && nav.SelectedItem is NavigationViewItemViewModel { Icon: not null });
				var item = Assert.IsType<NavigationViewItemViewModel>(nav.SelectedItem);
				var icon = item.Icon!;
				var property = UI.Xaml.Controls.IconElement.ForegroundProperty;
				var native = new WSolidColorBrush(Colors.Green.ToWindowsColor());
				var source = new UI.Xaml.Controls.StackPanel { Background = native };
				var binding = new UI.Xaml.Data.Binding
				{
					Source = source,
					Path = new UI.Xaml.PropertyPath(nameof(source.Background)),
					Mode = UI.Xaml.Data.BindingMode.OneWay,
				};
				icon.SetBinding(property, binding);
				await AssertEventually(() => ReferenceEquals(native, icon.Foreground));
				bool exited = false;
				long token = 0;
				if (exitFromItemNotification)
					item.PropertyChanged += OnItemPropertyChanged;
				else
					token = icon.RegisterPropertyChangedCallback(property, (_, _) => ExitOnOrange(icon.Foreground));

				void OnItemPropertyChanged(object? sender, PropertyChangedEventArgs args)
				{
					if (args.PropertyName == nameof(item.Foreground))
						ExitOnOrange(item.Foreground);
				}

				void ExitOnOrange(UI.Xaml.Media.Brush? foreground)
				{
					if (exited || foreground is not WSolidColorBrush brush || brush.Color != Colors.Orange.ToWindowsColor())
						return;
					if (exitFromItemNotification)
						Assert.Same(binding, icon.GetBindingExpression(property)?.ParentBinding);
					exited = true;
					tabs.ClearValue(TabbedPage.TabBarDisplayModeProperty);
				}

				try
				{
					tabs.TabBarDisplayMode = TabBarDisplayMode.TabBar;

					Assert.True(exited);
					Assert.Equal(TabBarDisplayMode.Default, tabs.TabBarDisplayMode);
					Assert.Same(binding, icon.GetBindingExpression(property)?.ParentBinding);
					Assert.Same(native, icon.Foreground);

					var updated = new WSolidColorBrush(Colors.Purple.ToWindowsColor());
					source.Background = updated;
					await AssertEventually(() => ReferenceEquals(updated, icon.Foreground));
				}
				finally
				{
					if (exitFromItemNotification)
						item.PropertyChanged -= OnItemPropertyChanged;
					else
						icon.UnregisterPropertyChangedCallback(property, token);
				}
			});
		}

		[Theory]
		[InlineData(false, false, false)]
		[InlineData(false, true, false)]
		[InlineData(true, false, false)]
		[InlineData(true, true, false)]
		[InlineData(false, true, true)]
		public async Task NativeIconForegroundRespectsManagedColorOnAdaptiveTabExit(bool clearManagedColor, bool useBinding, bool updateManagedColor)
		{
			SetupBuilder();
			var tabs = CreateBasicTabbedPage();
			tabs.Children[0].IconImageSource = new FontImageSource { Glyph = "A" };
			tabs.SelectedTabColor = Colors.Orange;
			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(tabs), async handler =>
			{
				var nav = GetMauiNavigationView(handler.MauiContext);
				await AssertEventually(() => nav.TopNavArea is not null && nav.SelectedItem is NavigationViewItemViewModel { Icon: not null });
				var icon = Assert.IsType<NavigationViewItemViewModel>(nav.SelectedItem).Icon!;
				var property = UI.Xaml.Controls.IconElement.ForegroundProperty;
				var native = new WSolidColorBrush(Colors.Green.ToWindowsColor());
				var source = new UI.Xaml.Controls.StackPanel { Background = native };
				var binding = new UI.Xaml.Data.Binding
				{
					Source = source,
					Path = new UI.Xaml.PropertyPath(nameof(source.Background)),
					Mode = UI.Xaml.Data.BindingMode.OneWay,
				};
				if (useBinding)
					icon.SetBinding(property, binding);
				else
					icon.Foreground = native;
				await AssertEventually(() => ReferenceEquals(native, icon.Foreground));

				tabs.TabBarDisplayMode = TabBarDisplayMode.TabBar;
				Assert.Equal(Colors.Orange.ToWindowsColor(), Assert.IsType<WSolidColorBrush>(icon.Foreground).Color);
				if (updateManagedColor)
					tabs.SelectedTabColor = Colors.Teal;
				if (clearManagedColor)
					tabs.SelectedTabColor = null;
				else
					tabs.TabBarDisplayMode = TabBarDisplayMode.Default;
				if (updateManagedColor)
				{
					Assert.Null(icon.GetBindingExpression(property));
					Assert.Equal(Colors.Teal.ToWindowsColor(), Assert.IsType<WSolidColorBrush>(icon.Foreground).Color);
					return;
				}
				Assert.Same(useBinding ? binding : null, icon.GetBindingExpression(property)?.ParentBinding);
				Assert.Same(native, icon.Foreground);
				if (useBinding)
				{
					var updated = new WSolidColorBrush(Colors.Purple.ToWindowsColor());
					source.Background = updated;
					await AssertEventually(() => ReferenceEquals(updated, icon.Foreground));
				}
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task ReturningToDefaultRetainsLiveTabForegrounds(bool setBarTextColor)
		{
			SetupBuilder();
			var tabs = CreateBasicTabbedPage();
			tabs.Children[0].IconImageSource = new FontImageSource { Glyph = "A" };
			tabs.SelectedTabColor = Colors.Blue;
			tabs.UnselectedTabColor = Colors.Red;
			if (setBarTextColor)
				tabs.BarTextColor = Colors.Black;
			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(tabs), async handler =>
			{
				var nav = GetMauiNavigationView(handler.MauiContext);
				await AssertEventually(() => nav.SelectedItem is NavigationViewItemViewModel { Icon: not null });
				var item = Assert.IsType<NavigationViewItemViewModel>(nav.SelectedItem);
				tabs.TabBarDisplayMode = TabBarDisplayMode.Sidebar;
				tabs.SelectedTabColor = Colors.Orange;
				tabs.UnselectedTabColor = Colors.Green;
				if (setBarTextColor)
					tabs.BarTextColor = Colors.Purple;
				tabs.TabBarDisplayMode = TabBarDisplayMode.Default;

				AssertColor(Colors.Orange, item.SelectedForeground);
				AssertColor(Colors.Orange, item.Icon!.Foreground);
				AssertColor(Colors.Green, item.UnselectedForeground);
				AssertColor(setBarTextColor ? Colors.Purple : Colors.Orange, item.SelectedTitleColor);
				AssertColor(setBarTextColor ? Colors.Purple : Colors.Green, item.UnselectedTitleColor);
			});

			static void AssertColor(Color color, UI.Xaml.Media.Brush? brush) =>
				Assert.Equal(color.ToWindowsColor(), Assert.IsType<WSolidColorBrush>(brush).Color);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task ClearingReplayedTopTabColorsRestoresNativeForegrounds(bool replaceAfterReplay)
		{
			SetupBuilder();
			var tabs = CreateBasicTabbedPage();
			tabs.SelectedTabColor = Colors.Orange;
			tabs.UnselectedTabColor = Colors.Red;
			tabs.BarTextColor = Colors.Blue;
			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(tabs), async handler =>
			{
				const string indicatorKey = "NavigationViewSelectionIndicatorForeground";
				const string selectedKey = "TopNavigationViewItemForegroundSelected";
				const string unselectedKey = "TopNavigationViewItemForeground";
				var nav = GetMauiNavigationView(handler.MauiContext);
				await AssertEventually(() => nav.TopNavArea is not null && nav.SelectedItem is NavigationViewItemViewModel);
				var item = Assert.IsType<NavigationViewItemViewModel>(nav.SelectedItem);
				var resources = nav.TopNavArea.Resources;
				var indicator = new WSolidColorBrush(Colors.Green.ToWindowsColor());
				var selected = new WSolidColorBrush(Colors.Purple.ToWindowsColor());
				var unselected = new WSolidColorBrush(Colors.Pink.ToWindowsColor());
				var selectedIcon = new WSolidColorBrush(Colors.Brown.ToWindowsColor());
				var unselectedIcon = new WSolidColorBrush(Colors.Gray.ToWindowsColor());
				resources[indicatorKey] = indicator;
				resources[selectedKey] = selected;
				resources[unselectedKey] = unselected;
				item.SelectedTitleColor = selected;
				item.UnselectedTitleColor = unselected;
				item.SelectedForeground = selectedIcon;
				item.UnselectedForeground = unselectedIcon;

				tabs.TabBarDisplayMode = TabBarDisplayMode.TabBar;
				Assert.Equal(Colors.Orange.ToWindowsColor(), Assert.IsType<WSolidColorBrush>(resources[indicatorKey]).Color);
				Assert.Equal(Colors.Blue.ToWindowsColor(), Assert.IsType<WSolidColorBrush>(resources[selectedKey]).Color);
				Assert.Equal(Colors.Blue.ToWindowsColor(), Assert.IsType<WSolidColorBrush>(resources[unselectedKey]).Color);
				Assert.Equal(Colors.Blue.ToWindowsColor(), Assert.IsType<WSolidColorBrush>(item.SelectedTitleColor).Color);
				Assert.Equal(Colors.Blue.ToWindowsColor(), Assert.IsType<WSolidColorBrush>(item.UnselectedTitleColor).Color);
				Assert.Equal(Colors.Orange.ToWindowsColor(), Assert.IsType<WSolidColorBrush>(item.SelectedForeground).Color);
				Assert.Equal(Colors.Red.ToWindowsColor(), Assert.IsType<WSolidColorBrush>(item.UnselectedForeground).Color);

				if (replaceAfterReplay)
				{
					resources[indicatorKey] = indicator = new WSolidColorBrush(Colors.Red.ToWindowsColor());
					item.SelectedForeground = selectedIcon = new WSolidColorBrush(Colors.Green.ToWindowsColor());
				}
				tabs.SelectedTabColor = null;
				tabs.UnselectedTabColor = Colors.Teal;
				Assert.Equal(Colors.Teal.ToWindowsColor(), Assert.IsType<WSolidColorBrush>(item.UnselectedForeground).Color);
				tabs.UnselectedTabColor = null;
				Assert.Same(unselectedIcon, item.UnselectedForeground);
				tabs.Handler.UpdateValue(nameof(TabbedPage.UnselectedTabColor));
				tabs.BarTextColor = null;
				Assert.Equal(UI.Xaml.Controls.NavigationViewPaneDisplayMode.Top, nav.PaneDisplayMode);
				AssertNativeForegrounds();
				tabs.TabBarDisplayMode = TabBarDisplayMode.Default;
				AssertNativeForegrounds();

				void AssertNativeForegrounds()
				{
					Assert.Same(indicator, resources[indicatorKey]);
					Assert.Same(selected, resources[selectedKey]);
					Assert.Same(unselected, resources[unselectedKey]);
					Assert.Same(selected, item.SelectedTitleColor);
					Assert.Same(unselected, item.UnselectedTitleColor);
					Assert.Same(selectedIcon, item.SelectedForeground);
					Assert.Same(unselectedIcon, item.UnselectedForeground);
				}
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task ClearingSelectedTabColorRestoresNativeSidebarIndicator(bool hadNativeIndicator)
		{
			SetupBuilder();
			var tabs = CreateBasicTabbedPage();
			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(tabs), async handler =>
			{
				const string key = "NavigationViewSelectionIndicatorForeground";
				var nav = GetMauiNavigationView(handler.MauiContext);
				await AssertEventually(() => nav.PaneContentGrid is not null);
				var pane = nav.PaneContentGrid;
				var nativeBrush = new WSolidColorBrush(Colors.Green.ToWindowsColor());
				if (hadNativeIndicator)
					pane.Resources[key] = nativeBrush;
				else
					pane.Resources.Remove(key);

				tabs.SelectedTabColor = Colors.Orange;
				tabs.TabBarDisplayMode = TabBarDisplayMode.Sidebar;
				Assert.Equal(Colors.Orange.ToWindowsColor(), Assert.IsType<WSolidColorBrush>(pane.Resources[key]).Color);

				tabs.SelectedTabColor = null;
				Assert.Equal(UI.Xaml.Controls.NavigationViewPaneDisplayMode.Left, nav.PaneDisplayMode);
				if (hadNativeIndicator)
					Assert.Same(nativeBrush, pane.Resources[key]);
				else
					Assert.False(HasLocalResource(pane.Resources, key));

				tabs.SelectedTabColor = Colors.Orange;
				var liveBrush = new WSolidColorBrush(Colors.Purple.ToWindowsColor());
				pane.Resources[key] = liveBrush;
				tabs.SelectedTabColor = null;
				Assert.Same(liveBrush, pane.Resources[key]);

				tabs.SelectedTabColor = Colors.Orange;
				tabs.SelectedTabColor = null;
				Assert.Same(liveBrush, pane.Resources[key]);
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task SidebarIndicatorDoesNotShadowMergedResource(bool clearColor)
		{
			SetupBuilder();
			var tabs = CreateBasicTabbedPage();
			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(tabs), async handler =>
			{
				const string key = "NavigationViewSelectionIndicatorForeground";
				var nav = GetMauiNavigationView(handler.MauiContext);
				await AssertEventually(() => nav.PaneContentGrid is not null);
				var pane = nav.PaneContentGrid;
				pane.Resources.Remove(key);
				var nativeBrush = new WSolidColorBrush(Colors.Green.ToWindowsColor());
				var merged = new UI.Xaml.ResourceDictionary { [key] = nativeBrush };
				pane.Resources.MergedDictionaries.Add(merged);
				Assert.Same(nativeBrush, pane.Resources[key]);

				tabs.SelectedTabColor = Colors.Orange;
				tabs.TabBarDisplayMode = TabBarDisplayMode.Sidebar;
				Assert.Equal(Colors.Orange.ToWindowsColor(), Assert.IsType<WSolidColorBrush>(pane.Resources[key]).Color);

				if (clearColor)
					tabs.SelectedTabColor = null;
				else
					tabs.TabBarDisplayMode = TabBarDisplayMode.Default;

				Assert.Same(nativeBrush, pane.Resources[key]);
				var replacement = new WSolidColorBrush(Colors.Purple.ToWindowsColor());
				merged[key] = replacement;
				Assert.Same(replacement, pane.Resources[key]);
			});
		}

		[Fact]
		public async Task ReplayedTopForegroundDoesNotShadowMergedResource()
		{
			SetupBuilder();
			var tabs = CreateBasicTabbedPage();
			tabs.BarTextColor = Colors.Blue;
			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(tabs), async handler =>
			{
				const string key = "TopNavigationViewItemForegroundSelected";
				var nav = GetMauiNavigationView(handler.MauiContext);
				await AssertEventually(() => nav.TopNavArea is not null);
				var resources = nav.TopNavArea.Resources;
				var native = new WSolidColorBrush(Colors.Green.ToWindowsColor());
				var merged = new UI.Xaml.ResourceDictionary { [key] = native };
				resources.MergedDictionaries.Add(merged);

				tabs.TabBarDisplayMode = TabBarDisplayMode.Sidebar;
				resources.Remove(key);
				Assert.Same(native, resources[key]);
				tabs.Handler.UpdateValue(nameof(TabbedPage.TabBarDisplayMode));
				Assert.Equal(Colors.Blue.ToWindowsColor(), Assert.IsType<WSolidColorBrush>(resources[key]).Color);

				tabs.TabBarDisplayMode = TabBarDisplayMode.Default;
				var replacement = new WSolidColorBrush(Colors.Purple.ToWindowsColor());
				merged[key] = replacement;
				Assert.Same(replacement, resources[key]);
			});
		}

		[Fact]
		public async Task ClearingBarTextColorRestoresNativeSidebarForegrounds()
		{
			SetupBuilder();
			var tabs = CreateBasicTabbedPage();
			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(tabs), async handler =>
			{
				const string selectedKey = "NavigationViewItemForegroundSelected";
				const string unselectedKey = "NavigationViewItemForeground";
				var nav = GetMauiNavigationView(handler.MauiContext);
				await AssertEventually(() => nav.PaneContentGrid is not null);
				var resources = nav.PaneContentGrid.Resources;
				var selected = new WSolidColorBrush(Colors.Green.ToWindowsColor());
				var unselected = new WSolidColorBrush(Colors.Purple.ToWindowsColor());
				resources[selectedKey] = selected;
				resources[unselectedKey] = unselected;

				tabs.BarTextColor = Colors.Orange;
				tabs.TabBarDisplayMode = TabBarDisplayMode.Sidebar;
				Assert.Equal(Colors.Orange.ToWindowsColor(), Assert.IsType<WSolidColorBrush>(resources[selectedKey]).Color);
				Assert.Equal(Colors.Orange.ToWindowsColor(), Assert.IsType<WSolidColorBrush>(resources[unselectedKey]).Color);

				tabs.BarTextColor = null;
				Assert.Equal(UI.Xaml.Controls.NavigationViewPaneDisplayMode.Left, nav.PaneDisplayMode);
				Assert.Same(selected, resources[selectedKey]);
				Assert.Same(unselected, resources[unselectedKey]);
			});
		}

		[Fact]
		public async Task ClearingBarBackgroundColorRestoresNativeSidebarBinding()
		{
			SetupBuilder();
			var tabs = CreateBasicTabbedPage();
			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(tabs), async handler =>
			{
				var nav = GetMauiNavigationView(handler.MauiContext);
				await AssertEventually(() => nav.PaneContentGrid is not null);
				var pane = nav.PaneContentGrid;
				var property = UI.Xaml.Controls.Grid.BackgroundProperty;
				var native = new WSolidColorBrush(Colors.Green.ToWindowsColor());
				var binding = new UI.Xaml.Data.Binding { Source = native };
				pane.SetBinding(property, binding);

				tabs.BarBackgroundColor = Colors.Orange;
				tabs.TabBarDisplayMode = TabBarDisplayMode.Sidebar;
				Assert.Equal(Colors.Orange.ToWindowsColor(), Assert.IsType<WSolidColorBrush>(pane.Background).Color);

				tabs.BarBackgroundColor = null;
				Assert.Equal(UI.Xaml.Controls.NavigationViewPaneDisplayMode.Left, nav.PaneDisplayMode);
				Assert.Same(binding, pane.GetBindingExpression(property)?.ParentBinding);
				Assert.Same(native, pane.Background);
			});
		}

		[Theory]
		[InlineData(TabBarDisplayMode.TabBar, false)]
		[InlineData(TabBarDisplayMode.TabBar, true)]
		[InlineData(TabBarDisplayMode.Automatic, false)]
		[InlineData(TabBarDisplayMode.Sidebar, false)]
		public async Task AdaptiveTopTabsKeepNativeBackgroundBindingWhenManagedBackgroundIsUnset(TabBarDisplayMode mode, bool clearReplayedColor)
		{
			(bool Brush, bool Color) mapped = default;
			SetupBuilder(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				handlers.AddHandler<TabbedPage>(_ =>
				{
					var mapper = new PropertyMapper<ITabbedView, ITabbedViewHandler>(TabbedViewHandler.Mapper);
					mapper.AppendToMapping(nameof(TabbedPage.BarBackground), (_, _) => mapped.Brush = true);
					mapper.AppendToMapping(nameof(TabbedPage.BarBackgroundColor), (_, _) => mapped.Color = true);
					return new TabbedViewHandler(mapper);
				});
			}));
			var tabs = CreateBasicTabbedPage();
			if (clearReplayedColor)
				tabs.BarBackgroundColor = Colors.Orange;
			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(tabs), async handler =>
			{
				const string key = "NavigationViewTopPaneBackground";
				var nav = GetMauiNavigationView(handler.MauiContext);
				nav.Width = nav.MinWidth = nav.MaxWidth = 800;
				await AssertEventually(() => nav.ActualWidth == 800 && nav.TopNavArea is not null && nav.PaneContentGrid is not null);
				var top = nav.TopNavArea;
				var pane = nav.PaneContentGrid;
				var paneBackground = pane.Background = new WSolidColorBrush(Colors.Blue.ToWindowsColor());
				var property = UI.Xaml.Controls.StackPanel.BackgroundProperty;
				var native = new WSolidColorBrush(Colors.Green.ToWindowsColor());
				var fallback = new WSolidColorBrush(Colors.Purple.ToWindowsColor());
				var binding = new UI.Xaml.Data.Binding { Source = native };
				var resources = UI.Xaml.Application.Current.Resources;
				object previousFallback = null;
				foreach (var entry in resources)
				{
					if (Equals(entry.Key, key))
					{
						previousFallback = entry.Value;
						break;
					}
				}
				try
				{
					resources[key] = fallback;
					top.SetBinding(property, binding);

					mapped = default;
					tabs.TabBarDisplayMode = mode;

					Assert.Equal((true, true), mapped);
					Assert.Equal(mode == TabBarDisplayMode.Sidebar ? UI.Xaml.Controls.NavigationViewPaneDisplayMode.Left :
						UI.Xaml.Controls.NavigationViewPaneDisplayMode.Top, nav.PaneDisplayMode);
					if (clearReplayedColor)
					{
						Assert.Equal(Colors.Orange.ToWindowsColor(), Assert.IsType<WSolidColorBrush>(top.Background).Color);
						tabs.BarBackgroundColor = null;
					}
					Assert.Same(binding, top.GetBindingExpression(property)?.ParentBinding);
					Assert.Same(native, top.Background);
					Assert.Same(paneBackground, pane.Background);

					if (clearReplayedColor)
					{
						tabs.TabBarDisplayMode = TabBarDisplayMode.Default;
						Assert.Same(binding, top.GetBindingExpression(property)?.ParentBinding);
						Assert.Same(native, top.Background);
						return;
					}

					top.Background = new WSolidColorBrush(Colors.Pink.ToWindowsColor());
					var liveBackground = top.Background;
					tabs.TabBarDisplayMode = TabBarDisplayMode.Default;
					Assert.Same(liveBackground, top.Background);

					tabs.TabBarDisplayMode = mode;
					tabs.BarBackgroundColor = Colors.Orange;
					Assert.Equal(Colors.Orange.ToWindowsColor(), Assert.IsType<WSolidColorBrush>(top.Background).Color);
					tabs.BarBackgroundColor = null;
					Assert.Same(fallback, top.Background);
				}
				finally
				{
					if (previousFallback is not null)
						resources[key] = previousFallback;
					else
						resources.Remove(key);
				}
			});
		}

		[Fact]
		public async Task ReturningToDefaultPreservesLivePaneAndOriginalTopForeground()
		{
			SetupBuilder();
			var tabs = CreateBasicTabbedPage();
			tabs.BarBackgroundColor = Colors.Blue;
			tabs.SelectedTabColor = Colors.Orange;
			tabs.Children[0].IconImageSource = new FontImageSource { Glyph = "A" };
			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(tabs), async handler =>
			{
				const string key = "NavigationViewSelectionIndicatorForeground";
				var nav = GetMauiNavigationView(handler.MauiContext);
				await AssertEventually(() => nav.TopNavArea is not null && nav.PaneContentGrid is not null);
				nav.UpdateTopNavigationViewItemSelectedColor(new SolidPaint(Colors.Purple));
				var topBrush = nav.TopNavArea.Resources[key];
				var selected = Assert.IsType<NavigationViewItemViewModel>(nav.SelectedItem);
				var iconBrush = Assert.IsType<WSolidColorBrush>(selected.Icon.Foreground);

				tabs.TabBarDisplayMode = TabBarDisplayMode.Sidebar;
				Assert.Equal(Colors.Orange.ToWindowsColor(), Assert.IsType<WSolidColorBrush>(selected.Icon.Foreground).Color);
				var pane = nav.PaneContentGrid;
				var liveBrush = new WSolidColorBrush(Colors.Pink.ToWindowsColor());
				pane.Background = liveBrush;
				pane.Resources[key] = liveBrush;
				tabs.UnselectedTabColor = Colors.Green;
				selected.UnselectedForeground = liveBrush;
				tabs.TabBarDisplayMode = TabBarDisplayMode.Default;

				Assert.Same(liveBrush, pane.Background);
				Assert.Same(liveBrush, pane.Resources[key]);
				Assert.Same(topBrush, nav.TopNavArea.Resources[key]);
				Assert.Same(iconBrush, selected.Icon.Foreground);
				Assert.Same(liveBrush, selected.UnselectedForeground);
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task ReturningToDefaultRestoresNativeItemTitleColors(bool reenterSidebar)
		{
			SetupBuilder();
			var tabs = CreateBasicTabbedPage();
			tabs.BarTextColor = Colors.Blue;
			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(tabs), async handler =>
			{
				var nav = GetMauiNavigationView(handler.MauiContext);
				await AssertEventually(() => nav.SelectedItem is NavigationViewItemViewModel);
				var item = Assert.IsType<NavigationViewItemViewModel>(nav.SelectedItem);
				nav.UpdateTopNavigationViewItemTextSelectedColor(new SolidPaint(Colors.Purple));
				nav.UpdateTopNavigationViewItemTextColor(new SolidPaint(Colors.Green));
				var selected = item.SelectedTitleColor;
				var unselected = item.UnselectedTitleColor;

				tabs.TabBarDisplayMode = TabBarDisplayMode.Sidebar;
				Assert.Equal(Colors.Blue.ToWindowsColor(), Assert.IsType<WSolidColorBrush>(item.SelectedTitleColor).Color);
				Assert.Equal(Colors.Blue.ToWindowsColor(), Assert.IsType<WSolidColorBrush>(item.UnselectedTitleColor).Color);

				if (reenterSidebar)
				{
					bool reentered = false;
					void OnTitleChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
					{
						if (!reentered && args.PropertyName == nameof(NavigationViewItemViewModel.TitleColor) &&
							ReferenceEquals(item.SelectedTitleColor, selected))
						{
							reentered = true;
							tabs.TabBarDisplayMode = TabBarDisplayMode.Sidebar;
						}
					}
					item.PropertyChanged += OnTitleChanged;
					try
					{
						tabs.ClearValue(TabbedPage.TabBarDisplayModeProperty);
						Assert.True(reentered);
						Assert.Equal(TabBarDisplayMode.Sidebar, tabs.TabBarDisplayMode);
					}
					finally
					{
						item.PropertyChanged -= OnTitleChanged;
					}
				}

				tabs.TabBarDisplayMode = TabBarDisplayMode.Default;
				Assert.Same(selected, item.SelectedTitleColor);
				Assert.Same(unselected, item.UnselectedTitleColor);
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task ReturningToDefaultKeepsForegroundChangedBeforeAutomaticBreakpoint(bool changeBarTextColor)
		{
			SetupBuilder();
			var tabs = CreateBasicTabbedPage();
			tabs.SelectedTabColor = Colors.Blue;
			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(tabs), async handler =>
			{
				const string indicator = "NavigationViewSelectionIndicatorForeground";
				const string selectedText = "TopNavigationViewItemForegroundSelected";
				const string selectedPointerOver = "TopNavigationViewItemForegroundSelectedPointerOver";
				const string unselectedText = "TopNavigationViewItemForeground";
				var nav = GetMauiNavigationView(handler.MauiContext);
				nav.Width = nav.MinWidth = nav.MaxWidth = 900;
				await AssertEventually(() => nav.ActualWidth == 900 && nav.TopNavArea is not null);
				nav.UpdateTopNavigationViewItemTextColor(new SolidPaint(Colors.Purple));
				var originalUnselectedBrush = nav.TopNavArea.Resources[unselectedText];

				tabs.TabBarDisplayMode = TabBarDisplayMode.Automatic;
				await AssertEventually(() => nav.PaneDisplayMode == UI.Xaml.Controls.NavigationViewPaneDisplayMode.Left);
				tabs.SelectedTabColor = Colors.Orange;
				if (changeBarTextColor)
					tabs.BarTextColor = Colors.Green;
				var mappedSelectedBrush = nav.TopNavArea.Resources[selectedText];
				Assert.NotSame(mappedSelectedBrush, nav.TopNavArea.Resources[selectedPointerOver]);
				var liveBrush = new WSolidColorBrush(Colors.Pink.ToWindowsColor());
				nav.TopNavArea.Resources[selectedPointerOver] = liveBrush;
				Assert.Same(mappedSelectedBrush, nav.TopNavArea.Resources[selectedText]);
				nav.Width = nav.MinWidth = nav.MaxWidth = 800;
				await AssertEventually(() => nav.ActualWidth == 800 && nav.PaneDisplayMode == UI.Xaml.Controls.NavigationViewPaneDisplayMode.Top);
				tabs.TabBarDisplayMode = TabBarDisplayMode.Default;

				Assert.Equal(Colors.Orange.ToWindowsColor(), Assert.IsType<WSolidColorBrush>(nav.TopNavArea.Resources[indicator]).Color);
				Assert.Equal((changeBarTextColor ? Colors.Green : Colors.Orange).ToWindowsColor(),
					Assert.IsType<WSolidColorBrush>(nav.TopNavArea.Resources[selectedText]).Color);
				Assert.Same(liveBrush, nav.TopNavArea.Resources[selectedPointerOver]);
				if (changeBarTextColor)
					Assert.Equal(Colors.Green.ToWindowsColor(), Assert.IsType<WSolidColorBrush>(nav.TopNavArea.Resources[unselectedText]).Color);
				else
					Assert.Same(originalUnselectedBrush, nav.TopNavArea.Resources[unselectedText]);
			});
		}

		[Fact]
		public async Task AutomaticTabsStayHiddenWhenNavigationRootResizesOverContentPage()
		{
			SetupBuilder();
			var tabs = CreateBasicTabbedPage();
			tabs.TabBarDisplayMode = TabBarDisplayMode.Automatic;
			var navigation = new NavigationPage(tabs);

			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(navigation), async handler =>
			{
				var nav = GetMauiNavigationView(handler.MauiContext);
				nav.Width = nav.MinWidth = nav.MaxWidth = 800;
				await AssertEventually(() => nav.ActualWidth == 800);

				await navigation.PushAsync(new ContentPage(), false);
				Assert.Equal(UI.Xaml.Controls.NavigationViewPaneDisplayMode.LeftMinimal, nav.PaneDisplayMode);

				nav.Width = nav.MinWidth = nav.MaxWidth = 900;
				await AssertEventually(() => nav.ActualWidth == 900);
				Assert.Null(nav.PinPaneDisplayModeTo);
				Assert.Equal(UI.Xaml.Controls.NavigationViewPaneDisplayMode.LeftMinimal, nav.PaneDisplayMode);
				Assert.False(nav.IsPaneOpen);

				tabs.Handler.UpdateValue(nameof(TabbedPage.TabBarDisplayMode));
				Assert.Equal(UI.Xaml.Controls.NavigationViewPaneDisplayMode.LeftMinimal, nav.PaneDisplayMode);

				await navigation.PopAsync(false);
				Assert.Equal(UI.Xaml.Controls.NavigationViewPaneDisplayMode.Left, nav.PaneDisplayMode);
				Assert.True(nav.IsPaneOpen);
			});
		}

		[Fact]
		public async Task ExplicitHandlerAttachmentAppliesTabDisplayModeCustomization()
		{
			SetupBuilder();
			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(new NavigationPage(new ContentPage())), async windowHandler =>
			{
				var nav = GetMauiNavigationView(windowHandler.MauiContext);
				await AssertEventually(() => nav.TopNavArea is not null);
				var originalItems = nav.MenuItemsSource;
				var originalToggleVisibility = nav.IsPaneToggleButtonVisible;
				var tabs = CreateBasicTabbedPage();
				tabs.TabBarDisplayMode = TabBarDisplayMode.Sidebar;
				var appeared = false;
				tabs.Appearing += (_, _) => appeared = true;
				var mapper = new PropertyMapper<ITabbedView, ITabbedViewHandler>(TabbedViewHandler.Mapper);
				mapper.AppendToMapping(nameof(TabbedPage.TabBarDisplayMode), (_, _) => nav.IsPaneToggleButtonVisible = true);
				var handler = new TabbedViewHandler(mapper);
				handler.SetMauiContext(windowHandler.MauiContext);
				try
				{
					tabs.Handler = handler;
					Assert.False(appeared);
					Assert.Equal(UI.Xaml.Controls.NavigationViewPaneDisplayMode.Left, nav.PaneDisplayMode);
					Assert.True(nav.IsPaneToggleButtonVisible);
				}
				finally
				{
					tabs.Handler = null;
					nav.MenuItemsSource = originalItems;
					nav.IsPaneToggleButtonVisible = originalToggleVisibility;
				}
			});
		}

		[Theory]
		[InlineData(false, true)]
		[InlineData(true, true)]
		[InlineData(false, false)]
		public async Task ReturningToSidebarTabbedPagePreservesAppearanceMappings(bool customizeBackgroundColor, bool setBarTextColor)
		{
			int displayModeUpdates = 0;
			SetupBuilder(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				handlers.AddHandler<TabbedPage>(_ =>
				{
					var mapper = new PropertyMapper<ITabbedView, ITabbedViewHandler>(TabbedViewHandler.Mapper);
					mapper.AppendToMapping(nameof(TabbedPage.TabBarDisplayMode), (_, _) => displayModeUpdates++);
					mapper.AppendToMapping(nameof(TabbedPage.BarBackground), (handler, _) =>
					{
						if (handler.MauiContext.GetNavigationRootManager().RootView is WindowRootView { NavigationViewControl: { } nav })
							nav.UpdatePaneBackground(new SolidPaint(Colors.Purple));
					});
					if (customizeBackgroundColor)
						mapper.AppendToMapping(nameof(TabbedPage.BarBackgroundColor), (handler, _) =>
						{
							if (handler.MauiContext.GetNavigationRootManager().RootView is WindowRootView { NavigationViewControl: { } nav })
								nav.UpdatePaneBackground(new SolidPaint(Colors.Orange));
						});
					mapper.AppendToMapping(nameof(TabbedPage.SelectedTabColor), (handler, _) =>
					{
						if (handler.MauiContext.GetNavigationRootManager().RootView is WindowRootView { NavigationViewControl.PaneContentGrid: { } pane })
							pane.Resources["NavigationViewSelectionIndicatorForeground"] = new WSolidColorBrush(Colors.Purple.ToWindowsColor());
					});
					mapper.AppendToMapping(nameof(TabbedPage.BarTextColor), (handler, _) =>
					{
						if (handler.MauiContext.GetNavigationRootManager().RootView is WindowRootView { NavigationViewControl.PaneContentGrid: { } pane })
						{
							pane.Resources["NavigationViewItemForegroundSelected"] = new WSolidColorBrush(Colors.Pink.ToWindowsColor());
							pane.Resources["NavigationViewItemForeground"] = new WSolidColorBrush(Colors.Pink.ToWindowsColor());
						}
					});
					if (setBarTextColor)
						mapper.AppendToMapping(nameof(TabbedPage.UnselectedTabColor), (handler, _) =>
						{
							if (handler.MauiContext.GetNavigationRootManager().RootView is WindowRootView { NavigationViewControl.PaneContentGrid: { } pane })
								pane.Resources["NavigationViewItemForeground"] = new WSolidColorBrush(Colors.Green.ToWindowsColor());
						});
					return new TabbedViewHandler(mapper);
				});
			}));
			var tabs = CreateBasicTabbedPage();
			tabs.TabBarDisplayMode = TabBarDisplayMode.Sidebar;
			tabs.BarBackgroundColor = Colors.Blue;
			if (setBarTextColor)
				tabs.BarTextColor = Colors.Blue;
			tabs.SelectedTabColor = Colors.Orange;
			tabs.UnselectedTabColor = Colors.Red;
			var navigation = new NavigationPage(tabs);

			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(navigation), async handler =>
			{
				var nav = GetMauiNavigationView(handler.MauiContext);
				await AssertEventually(() => nav.PaneContentGrid is not null);
				tabs.Handler.UpdateValue(customizeBackgroundColor ? nameof(TabbedPage.BarBackgroundColor) : nameof(TabbedPage.BarBackground));
				var expectedBackground = (customizeBackgroundColor ? Colors.Orange : Colors.Purple).ToWindowsColor();
				Assert.Equal(expectedBackground,
					Assert.IsType<WSolidColorBrush>(nav.PaneContentGrid.Background).Color);

				await navigation.PushAsync(new ContentPage(), false);
				int updatesBeforePop = displayModeUpdates;
				await navigation.PopAsync(false);

				Assert.True(displayModeUpdates > updatesBeforePop);
				var pane = nav.PaneContentGrid;
				Assert.Equal(expectedBackground, Assert.IsType<WSolidColorBrush>(pane.Background).Color);
				Assert.Equal(Colors.Purple.ToWindowsColor(), Assert.IsType<WSolidColorBrush>(
					pane.Resources["NavigationViewSelectionIndicatorForeground"]).Color);
				Assert.Equal((setBarTextColor ? Colors.Green : Colors.Pink).ToWindowsColor(), Assert.IsType<WSolidColorBrush>(
					pane.Resources["NavigationViewItemForeground"]).Color);
				Assert.Equal(Colors.Pink.ToWindowsColor(), Assert.IsType<WSolidColorBrush>(
					pane.Resources["NavigationViewItemForegroundSelected"]).Color);
				var item = Assert.IsType<NavigationViewItemViewModel>(nav.SelectedItem);
				Assert.Equal(Colors.Orange.ToWindowsColor(), Assert.IsType<WSolidColorBrush>(item.SelectedForeground).Color);
				Assert.Equal(Colors.Red.ToWindowsColor(), Assert.IsType<WSolidColorBrush>(item.UnselectedForeground).Color);
			});
		}

		[Fact]
		public async Task InitialDisplayModeReplayCanDisconnectTabbedPageHandler()
		{
			SetupBuilder();
			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(new NavigationPage(new ContentPage())), async windowHandler =>
			{
				var nav = GetMauiNavigationView(windowHandler.MauiContext);
				await AssertEventually(() => nav.TopNavArea is not null);
				var originalItems = nav.MenuItemsSource;
				var tabs = CreateBasicTabbedPage();
				tabs.TabBarDisplayMode = TabBarDisplayMode.Sidebar;
				var mapper = new PropertyMapper<ITabbedView, ITabbedViewHandler>(TabbedViewHandler.Mapper);
				mapper.AppendToMapping(nameof(TabbedPage.TabBarDisplayMode), (handler, _) =>
				{
					if (!ReferenceEquals(nav.MenuItemsSource, originalItems))
						handler.DisconnectHandler();
				});
				var handler = new TabbedViewHandler(mapper);
				handler.SetMauiContext(windowHandler.MauiContext);

				tabs.Handler = handler;

				Assert.Null(tabs.Handler);
			});
		}

		[Fact]
		public async Task DisplayModeMapperCanDisconnectWhenTabbedPageReappears()
		{
			bool disconnectOnMap = false;
			SetupBuilder(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				handlers.AddHandler<TabbedPage>(_ =>
				{
					var mapper = new PropertyMapper<ITabbedView, ITabbedViewHandler>(TabbedViewHandler.Mapper);
					mapper.AppendToMapping(nameof(TabbedPage.TabBarDisplayMode), (handler, _) =>
					{
						if (disconnectOnMap)
							handler.DisconnectHandler();
					});
					return new TabbedViewHandler(mapper);
				});
			}));
			var tabs = CreateBasicTabbedPage();
			tabs.TabBarDisplayMode = TabBarDisplayMode.Sidebar;
			await CreateHandlerAndAddToWindow<TabbedViewHandler>(tabs, handler =>
			{
				tabs.SendAppearing();
				tabs.SendDisappearing();
				disconnectOnMap = true;

				tabs.SendAppearing();

				Assert.Null(tabs.Handler);
				return Task.CompletedTask;
			});
		}

		[Fact]
		public async Task DefaultDisplayModeKeepsItemsSourceBackgroundOverride()
		{
			SetupBuilder(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				handlers.AddHandler<TabbedPage>(_ =>
				{
					var mapper = new PropertyMapper<ITabbedView, ITabbedViewHandler>(TabbedViewHandler.Mapper);
					mapper.AppendToMapping(nameof(TabbedPage.ItemsSource), (handler, _) =>
					{
						if (handler.MauiContext.GetNavigationRootManager().RootView is WindowRootView { NavigationViewControl: { } nav })
							nav.UpdateTopNavAreaBackground(new SolidPaint(Colors.Purple));
					});
					return new TabbedViewHandler(mapper);
				});
			}));
			var tabs = CreateBasicTabbedPage();
			tabs.BarBackgroundColor = Colors.Blue;
			var navigation = new NavigationPage(tabs);
			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(navigation), async handler =>
			{
				var nav = GetMauiNavigationView(handler.MauiContext);
				await AssertEventually(() => nav.TopNavArea is not null);
				Assert.Equal(Colors.Purple.ToWindowsColor(), Assert.IsType<WSolidColorBrush>(nav.TopNavArea.Background).Color);

				tabs.TabBarDisplayMode = TabBarDisplayMode.Sidebar;
				tabs.TabBarDisplayMode = TabBarDisplayMode.Default;
				Assert.Equal(Colors.Purple.ToWindowsColor(), Assert.IsType<WSolidColorBrush>(nav.TopNavArea.Background).Color);

				await navigation.PushAsync(new ContentPage(), false);
				tabs.BarBackgroundColor = Colors.Orange;
				await navigation.PopAsync(false);
				Assert.Equal(Colors.Purple.ToWindowsColor(), Assert.IsType<WSolidColorBrush>(nav.TopNavArea.Background).Color);
			});
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(false, true)]
		[InlineData(true, true)]
		public async Task ReturningToDefaultPreservesLiveTopBackground(bool replayAtAutomaticBreakpoint, bool mutateBrush)
		{
			SetupBuilder();
			var tabs = CreateBasicTabbedPage();
			tabs.BarBackgroundColor = Colors.Blue;
			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(tabs), async handler =>
			{
				var nav = GetMauiNavigationView(handler.MauiContext);
				if (replayAtAutomaticBreakpoint)
					nav.Width = nav.MinWidth = nav.MaxWidth = 900;
				await AssertEventually(() => nav.TopNavArea is not null);
				if (replayAtAutomaticBreakpoint)
					await AssertEventually(() => nav.ActualWidth == 900);
				var top = nav.TopNavArea;
				top.Background = new WSolidColorBrush(Colors.Purple.ToWindowsColor());

				tabs.TabBarDisplayMode = replayAtAutomaticBreakpoint ? TabBarDisplayMode.Automatic : TabBarDisplayMode.Sidebar;
				await AssertEventually(() => nav.PaneDisplayMode == UI.Xaml.Controls.NavigationViewPaneDisplayMode.Left);
				var liveBrush = mutateBrush ? Assert.IsType<WSolidColorBrush>(top.Background) : new WSolidColorBrush();
				if (mutateBrush)
					Assert.Equal(Colors.Blue.ToWindowsColor(), liveBrush.Color);
				liveBrush.Color = Colors.Pink.ToWindowsColor();
				if (!mutateBrush)
					top.Background = liveBrush;
				if (replayAtAutomaticBreakpoint)
				{
					nav.Width = nav.MinWidth = nav.MaxWidth = 800;
					await AssertEventually(() => nav.ActualWidth == 800 && nav.PaneDisplayMode == UI.Xaml.Controls.NavigationViewPaneDisplayMode.Top);
					Assert.Equal(Colors.Blue.ToWindowsColor(), Assert.IsType<WSolidColorBrush>(top.Background).Color);
				}
				tabs.TabBarDisplayMode = TabBarDisplayMode.Default;

				Assert.Same(liveBrush, nav.TopNavArea.Background);
			});
		}

		public enum GradientEdit
		{
			Stop,
			EndPoint,
			MappingMode,
			RadialCenter,
			SpreadMethod,
			RadialSpreadMethod,
			Transform,
			RelativeTransform,
		}

		[Theory]
		[InlineData(false, GradientEdit.Stop)]
		[InlineData(true, GradientEdit.Stop)]
		[InlineData(false, GradientEdit.EndPoint)]
		[InlineData(true, GradientEdit.EndPoint)]
		[InlineData(false, GradientEdit.MappingMode)]
		[InlineData(true, GradientEdit.MappingMode)]
		[InlineData(false, GradientEdit.RadialCenter)]
		[InlineData(true, GradientEdit.RadialCenter)]
		[InlineData(false, GradientEdit.SpreadMethod)]
		[InlineData(true, GradientEdit.SpreadMethod)]
		[InlineData(false, GradientEdit.RadialSpreadMethod)]
		[InlineData(true, GradientEdit.RadialSpreadMethod)]
		[InlineData(false, GradientEdit.Transform)]
		[InlineData(true, GradientEdit.RelativeTransform)]
		public async Task ReturningToDefaultPreservesEditedTopGradient(bool replayAtAutomaticBreakpoint, GradientEdit edit)
		{
			SetupBuilder();
			var tabs = CreateBasicTabbedPage();
			var stops = new GradientStopCollection { new(Colors.Blue, 0), new(Colors.Red, 1) };
			tabs.BarBackground = edit is GradientEdit.RadialCenter or GradientEdit.RadialSpreadMethod
				? new RadialGradientBrush(stops)
				: new LinearGradientBrush(stops);
			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(tabs), async handler =>
			{
				var nav = GetMauiNavigationView(handler.MauiContext);
				if (replayAtAutomaticBreakpoint)
					nav.Width = nav.MinWidth = nav.MaxWidth = 900;
				await AssertEventually(() => nav.TopNavArea is not null && (!replayAtAutomaticBreakpoint || nav.ActualWidth == 900));
				var top = nav.TopNavArea;
				top.Background = new WSolidColorBrush(Colors.Purple.ToWindowsColor());

				tabs.TabBarDisplayMode = replayAtAutomaticBreakpoint ? TabBarDisplayMode.Automatic : TabBarDisplayMode.Sidebar;
				await AssertEventually(() => nav.PaneDisplayMode == UI.Xaml.Controls.NavigationViewPaneDisplayMode.Left);
				var gradient = top.Background;
				var point = new global::Windows.Foundation.Point(0.75, 0.25);
				switch (edit)
				{
					case GradientEdit.Stop:
						Assert.IsType<UI.Xaml.Media.LinearGradientBrush>(gradient).GradientStops[0].Color = Colors.Pink.ToWindowsColor();
						break;
					case GradientEdit.EndPoint:
						Assert.IsType<UI.Xaml.Media.LinearGradientBrush>(gradient).EndPoint = point;
						break;
					case GradientEdit.MappingMode:
						Assert.IsType<UI.Xaml.Media.LinearGradientBrush>(gradient).MappingMode = UI.Xaml.Media.BrushMappingMode.Absolute;
						break;
					case GradientEdit.RadialCenter:
						Assert.IsType<UI.Xaml.Media.RadialGradientBrush>(gradient).Center = point;
						break;
					case GradientEdit.SpreadMethod:
						Assert.IsType<UI.Xaml.Media.LinearGradientBrush>(gradient).SpreadMethod = UI.Xaml.Media.GradientSpreadMethod.Reflect;
						break;
					case GradientEdit.RadialSpreadMethod:
						Assert.IsType<UI.Xaml.Media.RadialGradientBrush>(gradient).SpreadMethod = UI.Xaml.Media.GradientSpreadMethod.Reflect;
						break;
					case GradientEdit.Transform:
						gradient.Transform = new UI.Xaml.Media.TranslateTransform { X = 10 };
						break;
					case GradientEdit.RelativeTransform:
						gradient.RelativeTransform = new UI.Xaml.Media.TranslateTransform { X = 0.1 };
						break;
				}
				if (replayAtAutomaticBreakpoint)
				{
					nav.Width = nav.MinWidth = nav.MaxWidth = 800;
					await AssertEventually(() => nav.ActualWidth == 800 && nav.PaneDisplayMode == UI.Xaml.Controls.NavigationViewPaneDisplayMode.Top);
					Assert.NotSame(gradient, top.Background);
				}

				tabs.TabBarDisplayMode = TabBarDisplayMode.Default;
				Assert.Same(gradient, nav.TopNavArea.Background);
				if (edit == GradientEdit.Stop)
					Assert.Equal(Colors.Pink.ToWindowsColor(), Assert.IsType<UI.Xaml.Media.LinearGradientBrush>(gradient).GradientStops[0].Color);
			});
		}

		[Fact]
		public async Task ReturningToDefaultPreservesInPlaceTopForegroundAfterReplay()
		{
			const string key = "TopNavigationViewItemForeground";
			SetupBuilder();
			var tabs = CreateBasicTabbedPage();
			tabs.BarTextColor = Colors.Blue;
			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(tabs), async handler =>
			{
				var nav = GetMauiNavigationView(handler.MauiContext);
				nav.Width = nav.MinWidth = nav.MaxWidth = 900;
				await AssertEventually(() => nav.TopNavArea is not null && nav.ActualWidth == 900);
				var resources = nav.TopNavArea.Resources;
				resources[key] = new WSolidColorBrush(Colors.Purple.ToWindowsColor());

				tabs.TabBarDisplayMode = TabBarDisplayMode.Automatic;
				await AssertEventually(() => nav.PaneDisplayMode == UI.Xaml.Controls.NavigationViewPaneDisplayMode.Left);
				var mapped = Assert.IsType<WSolidColorBrush>(resources[key]);
				Assert.Equal(Colors.Blue.ToWindowsColor(), mapped.Color);
				mapped.Opacity = 0.5;

				nav.Width = nav.MinWidth = nav.MaxWidth = 800;
				await AssertEventually(() => nav.ActualWidth == 800 && nav.PaneDisplayMode == UI.Xaml.Controls.NavigationViewPaneDisplayMode.Top);
				Assert.NotSame(mapped, resources[key]);
				tabs.TabBarDisplayMode = TabBarDisplayMode.Default;

				Assert.Same(mapped, resources[key]);
				Assert.Equal(0.5, mapped.Opacity);
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task ReturningToDefaultPreservesInPlaceItemForeground(bool replayAtAutomaticBreakpoint)
		{
			SetupBuilder();
			var tabs = CreateBasicTabbedPage();
			tabs.SelectedTabColor = Colors.Orange;
			tabs.UnselectedTabColor = Colors.Green;
			tabs.BarTextColor = Colors.Blue;
			tabs.Children[0].IconImageSource = new FontImageSource { Glyph = "A" };
			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(tabs), async handler =>
			{
				var nav = GetMauiNavigationView(handler.MauiContext);
				if (replayAtAutomaticBreakpoint)
					nav.Width = nav.MinWidth = nav.MaxWidth = 900;
				await AssertEventually(() => nav.TopNavArea is not null && nav.SelectedItem is NavigationViewItemViewModel &&
					(!replayAtAutomaticBreakpoint || nav.ActualWidth == 900));
				var item = Assert.IsType<NavigationViewItemViewModel>(nav.SelectedItem);
				var native = new WSolidColorBrush(Colors.Purple.ToWindowsColor());
				item.SelectedForeground = item.SelectedTitleColor = native;
				item.UnselectedForeground = item.UnselectedTitleColor = native;

				tabs.TabBarDisplayMode = replayAtAutomaticBreakpoint ? TabBarDisplayMode.Automatic : TabBarDisplayMode.Sidebar;
				await AssertEventually(() => nav.PaneDisplayMode == UI.Xaml.Controls.NavigationViewPaneDisplayMode.Left);
				var selectedIcon = Assert.IsType<WSolidColorBrush>(item.SelectedForeground);
				var unselectedIcon = Assert.IsType<WSolidColorBrush>(item.UnselectedForeground);
				var selectedTitle = Assert.IsType<WSolidColorBrush>(item.SelectedTitleColor);
				var unselectedTitle = Assert.IsType<WSolidColorBrush>(item.UnselectedTitleColor);
				Assert.Equal(Colors.Orange.ToWindowsColor(), selectedIcon.Color);
				Assert.Equal(Colors.Green.ToWindowsColor(), unselectedIcon.Color);
				Assert.Equal(Colors.Blue.ToWindowsColor(), selectedTitle.Color);
				Assert.Equal(Colors.Blue.ToWindowsColor(), unselectedTitle.Color);
				selectedIcon.Color = Colors.Pink.ToWindowsColor();
				unselectedIcon.Opacity = 0.5;
				selectedTitle.Opacity = 0.6;
				unselectedTitle.Color = Colors.Yellow.ToWindowsColor();

				if (replayAtAutomaticBreakpoint)
				{
					nav.Width = nav.MinWidth = nav.MaxWidth = 800;
					await AssertEventually(() => nav.ActualWidth == 800 && nav.PaneDisplayMode == UI.Xaml.Controls.NavigationViewPaneDisplayMode.Top);
					Assert.NotSame(selectedIcon, item.SelectedForeground);
					Assert.NotSame(unselectedIcon, item.UnselectedForeground);
					Assert.NotSame(selectedTitle, item.SelectedTitleColor);
					Assert.NotSame(unselectedTitle, item.UnselectedTitleColor);
				}
				tabs.TabBarDisplayMode = TabBarDisplayMode.Default;

				Assert.Same(selectedIcon, item.SelectedForeground);
				Assert.Same(unselectedIcon, item.UnselectedForeground);
				Assert.Same(selectedTitle, item.SelectedTitleColor);
				Assert.Same(unselectedTitle, item.UnselectedTitleColor);
				Assert.Equal(Colors.Pink.ToWindowsColor(), selectedIcon.Color);
				Assert.Equal(0.5, unselectedIcon.Opacity);
				// WinUI stores brush opacity in single precision, so 0.6 reads back as (float)0.6.
				Assert.Equal((float)0.6, selectedTitle.Opacity);
				Assert.Equal(Colors.Yellow.ToWindowsColor(), unselectedTitle.Color);
			});
		}

		[Fact]
		public async Task ReturningToDefaultKeepsRefreshedMutableBarBackground()
		{
			SetupBuilder();
			var tabs = CreateBasicTabbedPage();
			var stop = new GradientStop(Colors.Blue, 0);
			tabs.BarBackground = new LinearGradientBrush
			{
				GradientStops = new GradientStopCollection { stop, new GradientStop(Colors.Red, 1) },
			};
			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(tabs), async handler =>
			{
				var nav = GetMauiNavigationView(handler.MauiContext);
				await AssertEventually(() => nav.TopNavArea?.Background is UI.Xaml.Media.LinearGradientBrush);

				tabs.TabBarDisplayMode = TabBarDisplayMode.Sidebar;
				stop.Color = Colors.Orange;
				tabs.Handler.UpdateValue(nameof(TabbedPage.BarBackground));
				tabs.TabBarDisplayMode = TabBarDisplayMode.Default;

				var gradient = Assert.IsType<UI.Xaml.Media.LinearGradientBrush>(nav.TopNavArea.Background);
				Assert.Equal(Colors.Orange.ToWindowsColor(), gradient.GradientStops[0].Color);
			});
		}

		[Fact]
		public async Task CoveredDirectRefreshKeepsDerivedHandlerCustomization()
		{
			SetupBuilder(builder => builder.ConfigureMauiHandlers(handlers =>
				handlers.AddHandler<TabbedPage, PurpleTopBackgroundTabbedViewHandler>()));
			var tabs = CreateBasicTabbedPage();
			tabs.BarBackgroundColor = Colors.Blue;
			var navigation = new NavigationPage(tabs);
			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(navigation), async handler =>
			{
				var nav = GetMauiNavigationView(handler.MauiContext);
				await AssertEventually(() => nav.TopNavArea?.Background is WSolidColorBrush);

				var covering = CreateBasicTabbedPage();
				covering.TabBarDisplayMode = TabBarDisplayMode.Sidebar;
				await navigation.PushAsync(covering, false);
				var derived = Assert.IsType<PurpleTopBackgroundTabbedViewHandler>(tabs.Handler);
				derived.Customize = true;
				derived.UpdateValue(nameof(TabbedPage.BarBackgroundColor));
				await navigation.PopAsync(false);

				var brush = Assert.IsType<WSolidColorBrush>(nav.TopNavArea.Background);
				Assert.Equal(Colors.Purple.ToWindowsColor(), brush.Color);
			});
		}

		class PurpleTopBackgroundTabbedViewHandler : TabbedViewHandler
		{
			public bool Customize { get; set; }

			public override void UpdateValue(string property)
			{
				base.UpdateValue(property);
				if (Customize && property == nameof(TabbedPage.BarBackgroundColor) &&
					MauiContext?.GetNavigationRootManager().RootView is WindowRootView { NavigationViewControl.TopNavArea: { } top })
					top.Background = new WSolidColorBrush(Colors.Purple.ToWindowsColor());
			}
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task DefaultTabDisplayModePreservesItemsSourcePaneCustomization(bool optOutWhileCovered)
		{
			var paneMode = UI.Xaml.Controls.NavigationViewPaneDisplayMode.LeftCompact;
			SetupBuilder(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				handlers.AddHandler<TabbedPage>(_ =>
				{
					var mapper = new PropertyMapper<ITabbedView, ITabbedViewHandler>(TabbedViewHandler.Mapper);
					mapper.AppendToMapping(nameof(TabbedPage.ItemsSource), (handler, _) =>
					{
						if (handler.MauiContext.GetNavigationRootManager().RootView is WindowRootView { NavigationViewControl: { } nav })
						{
							nav.PaneDisplayMode = paneMode;
							nav.IsPaneToggleButtonVisible = true;
							if (nav.PaneContentGrid is { } pane)
								pane.Resources["NavigationViewSelectionIndicatorForeground"] = new WSolidColorBrush(Colors.Purple.ToWindowsColor());
						}
					});
					return new TabbedViewHandler(mapper);
				});
			}));
			var tabs = CreateBasicTabbedPage();
			var navigation = new NavigationPage(tabs);
			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(navigation), async handler =>
			{
				var nav = GetMauiNavigationView(handler.MauiContext);
				const string indicator = "NavigationViewSelectionIndicatorForeground";
				await AssertEventually(() => nav.PaneContentGrid?.Resources.ContainsKey(indicator) == true);
				Assert.Equal(UI.Xaml.Controls.NavigationViewPaneDisplayMode.LeftCompact, nav.PaneDisplayMode);
				Assert.True(nav.IsPaneToggleButtonVisible);

				nav.IsPaneOpen = true;
				tabs.TabBarDisplayMode = TabBarDisplayMode.Sidebar;
				Assert.False(nav.IsPaneToggleButtonVisible);

				await navigation.PushAsync(new ContentPage(), false);
				if (optOutWhileCovered)
				{
					paneMode = UI.Xaml.Controls.NavigationViewPaneDisplayMode.Left;
					tabs.ClearValue(TabbedPage.TabBarDisplayModeProperty);
				}
				await navigation.PopAsync(false);

				if (!optOutWhileCovered)
					tabs.TabBarDisplayMode = TabBarDisplayMode.Default;
				Assert.Equal(paneMode, nav.PaneDisplayMode);
				Assert.True(nav.IsPaneToggleButtonVisible);
				if (!optOutWhileCovered)
					Assert.True(nav.IsPaneOpen);
				Assert.Equal(Colors.Purple.ToWindowsColor(),
					Assert.IsType<WSolidColorBrush>(nav.PaneContentGrid.Resources[indicator]).Color);
				nav.PaneDisplayMode = UI.Xaml.Controls.NavigationViewPaneDisplayMode.Top;
				Assert.Equal(UI.Xaml.Controls.NavigationViewPaneDisplayMode.Top, nav.PaneDisplayMode);

				await navigation.PushAsync(new ContentPage(), false);
				await navigation.PopAsync(false);
				Assert.True(nav.IsPaneToggleButtonVisible);
				Assert.Equal(paneMode, nav.PaneDisplayMode);
			});
		}

		[Theory]
		[InlineData(false, false, false)]
		[InlineData(true, false, false)]
		[InlineData(true, true, false)]
		[InlineData(true, true, true)]
		public async Task ReturningToDefaultRestoresPaneToggleLocalState(bool useBinding, bool replaceBinding, bool switchAdaptiveMode)
		{
			SetupBuilder();
			var tabs = CreateBasicTabbedPage();
			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(tabs), handler =>
			{
				var nav = GetMauiNavigationView(handler.MauiContext);
				var source = new UI.Xaml.Controls.ToggleSwitch { IsOn = true };
				var property = UI.Xaml.Controls.NavigationView.IsPaneToggleButtonVisibleProperty;
				var binding = new UI.Xaml.Data.Binding
				{
					Source = source,
					Path = new UI.Xaml.PropertyPath(nameof(source.IsOn)),
					Mode = UI.Xaml.Data.BindingMode.OneWay,
				};
				if (useBinding)
					nav.SetBinding(property, binding);
				else
					nav.ClearValue(property);

				tabs.TabBarDisplayMode = TabBarDisplayMode.Sidebar;
				Assert.False(nav.IsPaneToggleButtonVisible);
				if (replaceBinding)
				{
					source = new UI.Xaml.Controls.ToggleSwitch { IsOn = switchAdaptiveMode };
					binding = new UI.Xaml.Data.Binding
					{
						Source = source,
						Path = new UI.Xaml.PropertyPath(nameof(source.IsOn)),
						Mode = UI.Xaml.Data.BindingMode.OneWay,
					};
					nav.SetBinding(property, binding);
					Assert.Equal(switchAdaptiveMode, nav.IsPaneToggleButtonVisible);
				}
				if (switchAdaptiveMode)
				{
					tabs.TabBarDisplayMode = TabBarDisplayMode.TabBar;
					Assert.False(nav.IsPaneToggleButtonVisible);
				}
				tabs.TabBarDisplayMode = TabBarDisplayMode.Default;
				if (useBinding)
				{
					Assert.Same(binding, nav.GetBindingExpression(property)?.ParentBinding);
					Assert.Equal(source.IsOn, nav.IsPaneToggleButtonVisible);
					source.IsOn = true;
					Assert.True(nav.IsPaneToggleButtonVisible);
					source.IsOn = false;
					Assert.False(nav.IsPaneToggleButtonVisible);
				}
				else
					Assert.Same(UI.Xaml.DependencyProperty.UnsetValue, nav.ReadLocalValue(property));
				return Task.CompletedTask;
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task ReturningToDefaultRestoresPaneModeLocalState(bool useBinding)
		{
			SetupBuilder();
			var tabs = CreateBasicTabbedPage();
			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(tabs), async handler =>
			{
				var nav = GetMauiNavigationView(handler.MauiContext);
				await AssertEventually(() => nav.TopNavArea is not null);
				var property = UI.Xaml.Controls.NavigationView.PaneDisplayModeProperty;
				var source = new UI.Xaml.Controls.ContentControl
				{
					Content = UI.Xaml.Controls.NavigationViewPaneDisplayMode.LeftCompact,
				};
				var binding = new UI.Xaml.Data.Binding
				{
					Source = source,
					Path = new UI.Xaml.PropertyPath(nameof(source.Content)),
					Mode = UI.Xaml.Data.BindingMode.OneWay,
				};
				if (useBinding)
				{
					nav.SetBinding(property, binding);
					Assert.Equal(UI.Xaml.Controls.NavigationViewPaneDisplayMode.LeftCompact, nav.PaneDisplayMode);
				}
				else
					nav.ClearValue(property);

				tabs.TabBarDisplayMode = TabBarDisplayMode.Sidebar;
				Assert.Equal(UI.Xaml.Controls.NavigationViewPaneDisplayMode.Left, nav.PaneDisplayMode);
				tabs.TabBarDisplayMode = TabBarDisplayMode.Default;
				if (useBinding)
				{
					Assert.Same(binding, nav.GetBindingExpression(property)?.ParentBinding);
					Assert.Equal(UI.Xaml.Controls.NavigationViewPaneDisplayMode.LeftCompact, nav.PaneDisplayMode);
					source.Content = UI.Xaml.Controls.NavigationViewPaneDisplayMode.LeftMinimal;
					Assert.Equal(UI.Xaml.Controls.NavigationViewPaneDisplayMode.LeftMinimal, nav.PaneDisplayMode);
				}
				else
					Assert.Same(UI.Xaml.DependencyProperty.UnsetValue, nav.ReadLocalValue(property));
			});
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(false, true)]
		[InlineData(true, true)]
		public async Task ReturningToCoveredDefaultTabbedPagePreservesMutatedMappedBrush(bool replaceBrush, bool activeBinding)
		{
			var covered = CreateBasicTabbedPage();
			int mapped = 0;
			var sidebar = CreateBasicTabbedPage();
			sidebar.TabBarDisplayMode = TabBarDisplayMode.Sidebar;
			sidebar.BarBackgroundColor = Colors.Green;
			SetupBuilder(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				handlers.AddHandler<TabbedPage>(_ =>
				{
					var mapper = new PropertyMapper<ITabbedView, ITabbedViewHandler>(TabbedViewHandler.Mapper);
					mapper.AppendToMapping(nameof(TabbedPage.BarBackgroundColor), (handler, view) =>
					{
						if (ReferenceEquals(view, covered) && covered.BarBackgroundColor == Colors.Orange)
						{
							mapped++;
							var top = GetMauiNavigationView(handler.MauiContext).TopNavArea;
							var background = Assert.IsType<WSolidColorBrush>(top.Background);
							Assert.Equal(Colors.Orange.ToWindowsColor(), background.Color);
							if (replaceBrush)
								top.Background = new WSolidColorBrush(Colors.Purple.ToWindowsColor()) { Opacity = 0.5 };
							else
								background.Opacity = 0.5;
						}
					});
					return new TabbedViewHandler(mapper);
				});
			}));
			var navigation = new NavigationPage(covered);
			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(navigation), async handler =>
			{
				var nav = GetMauiNavigationView(handler.MauiContext);
				await AssertEventually(() => nav.TopNavArea is not null);
				await navigation.PushAsync(sidebar, false);

				var green = Assert.IsType<WSolidColorBrush>(nav.TopNavArea.Background);
				Assert.Equal(Colors.Green.ToWindowsColor(), green.Color);
				var property = UI.Xaml.Controls.StackPanel.BackgroundProperty;
				var activeBrush = activeBinding ? new WSolidColorBrush(Colors.Brown.ToWindowsColor()) : green;
				var binding = new UI.Xaml.Data.Binding { Source = activeBrush };
				if (activeBinding)
					nav.TopNavArea.SetBinding(property, binding);
				covered.BarBackgroundColor = Colors.Orange;
				Assert.Same(activeBrush, nav.TopNavArea.Background);
				if (activeBinding)
					Assert.Same(binding, nav.TopNavArea.GetBindingExpression(property)?.ParentBinding);
				Assert.Equal(1, activeBrush.Opacity);
				await navigation.PopAsync(false);

				var background = Assert.IsType<WSolidColorBrush>(nav.TopNavArea.Background);
				Assert.Equal((replaceBrush ? Colors.Purple : Colors.Orange).ToWindowsColor(), background.Color);
				Assert.Equal(0.5, background.Opacity);
				Assert.Equal(1, mapped);
			});
		}

		[Fact]
		public async Task ClearingCoveredDefaultBackgroundStagesFallbackForAppMapper()
		{
			var covered = CreateBasicTabbedPage();
			covered.BarBackgroundColor = Colors.Orange;
			var sidebar = CreateBasicTabbedPage();
			sidebar.TabBarDisplayMode = TabBarDisplayMode.Sidebar;
			sidebar.BarBackgroundColor = Colors.Green;
			int mapped = 0;
			SetupBuilder(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				handlers.AddHandler<TabbedPage>(_ =>
				{
					var mapper = new PropertyMapper<ITabbedView, ITabbedViewHandler>(TabbedViewHandler.Mapper);
					mapper.AppendToMapping(nameof(TabbedPage.BarBackgroundColor), (handler, view) =>
					{
						if (ReferenceEquals(view, covered) && covered.BarBackgroundColor is null)
						{
							var top = GetMauiNavigationView(handler.MauiContext).TopNavArea;
							var background = Assert.IsType<WSolidColorBrush>(top.Background);
							Assert.Equal(Colors.Blue.ToWindowsColor(), background.Color);
							background.Opacity = 0.5;
							mapped++;
						}
					});
					return new TabbedViewHandler(mapper);
				});
			}));
			var navigation = new NavigationPage(covered);
			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(navigation), async handler =>
			{
				const string key = "NavigationViewTopPaneBackground";
				var resources = UI.Xaml.Application.Current.Resources;
				object previous = null;
				foreach (var entry in resources)
					if (Equals(entry.Key, key))
						previous = entry.Value;

				try
				{
					resources[key] = new WSolidColorBrush(Colors.Blue.ToWindowsColor());
					var nav = GetMauiNavigationView(handler.MauiContext);
					await AssertEventually(() => nav.TopNavArea is not null);
					await navigation.PushAsync(sidebar, false);
					var active = Assert.IsType<WSolidColorBrush>(nav.TopNavArea.Background);
					Assert.Equal(Colors.Green.ToWindowsColor(), active.Color);

					covered.BarBackgroundColor = null;
					Assert.Same(active, nav.TopNavArea.Background);
					Assert.Equal(1, active.Opacity);
					await navigation.PopAsync(false);

					var background = Assert.IsType<WSolidColorBrush>(nav.TopNavArea.Background);
					Assert.Equal(Colors.Blue.ToWindowsColor(), background.Color);
					Assert.Equal(0.5, background.Opacity);
					Assert.Equal(1, mapped);
				}
				finally
				{
					if (previous is not null)
						resources[key] = previous;
					else
						resources.Remove(key);
				}
			});
		}

		[Fact]
		public async Task CoveredDefaultEmptyBrushClearsBackgroundBeforeAppMapper()
		{
			var covered = CreateBasicTabbedPage();
			var sidebar = CreateBasicTabbedPage();
			sidebar.TabBarDisplayMode = TabBarDisplayMode.Sidebar;
			sidebar.BarBackgroundColor = Colors.Green;
			WSolidColorBrush fallback = null;
			SetupBuilder(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				handlers.AddHandler<TabbedPage>(_ =>
				{
					var mapper = new PropertyMapper<ITabbedView, ITabbedViewHandler>(TabbedViewHandler.Mapper);
					mapper.AppendToMapping(nameof(TabbedPage.BarBackground), (handler, view) =>
					{
						if (ReferenceEquals(view, covered) && covered.BarBackground is SolidColorBrush &&
							GetMauiNavigationView(handler.MauiContext).TopNavArea is { } top &&
							ReferenceEquals(top.ReadLocalValue(UI.Xaml.Controls.StackPanel.BackgroundProperty), UI.Xaml.DependencyProperty.UnsetValue))
							top.Background = fallback ??= new WSolidColorBrush(Colors.Purple.ToWindowsColor());
					});
					return new TabbedViewHandler(mapper);
				});
			}));
			var navigation = new NavigationPage(covered);
			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(navigation), async handler =>
			{
				var nav = GetMauiNavigationView(handler.MauiContext);
				await AssertEventually(() => nav.TopNavArea is not null);
				await navigation.PushAsync(sidebar, false);
				var active = Assert.IsType<WSolidColorBrush>(nav.TopNavArea.Background);
				Assert.Equal(Colors.Green.ToWindowsColor(), active.Color);

				covered.BarBackground = new SolidColorBrush();
				Assert.Same(active, nav.TopNavArea.Background);
				await navigation.PopAsync(false);

				Assert.Same(Assert.IsType<WSolidColorBrush>(fallback), nav.TopNavArea.Background);
			});
		}

		[Fact]
		public async Task DefaultTabsWithNativeItemsReceiveAppearanceUpdatesAndHideOnPush()
		{
			SetupBuilder(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				handlers.AddHandler<TabbedPage>(_ =>
				{
					var mapper = new PropertyMapper<ITabbedView, ITabbedViewHandler>(TabbedViewHandler.Mapper);
					mapper.ReplaceMapping<ITabbedView, ITabbedViewHandler>(nameof(TabbedPage.ItemsSource), (handler, _) =>
					{
						if (handler.MauiContext.GetNavigationRootManager().RootView is WindowRootView { NavigationViewControl: { } nav })
						{
							var item = new UI.Xaml.Controls.NavigationViewItem { Content = "Native tab" };
							nav.MenuItemsSource = new List<UI.Xaml.Controls.NavigationViewItem> { item };
							nav.SelectedItem = item;
						}
					});
					return new TabbedViewHandler(mapper);
				});
			}));
			var tabs = CreateBasicTabbedPage();
			var navigation = new NavigationPage(tabs);
			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(navigation), async handler =>
			{
				var nav = GetMauiNavigationView(handler.MauiContext);
				await AssertEventually(() => nav.TopNavArea is not null && nav.SelectedItem is UI.Xaml.Controls.NavigationViewItem);

				tabs.BarBackgroundColor = Colors.Orange;
				Assert.Equal(Colors.Orange.ToWindowsColor(), Assert.IsType<WSolidColorBrush>(nav.TopNavArea.Background).Color);

				await navigation.PushAsync(new ContentPage(), false);
				Assert.Null(nav.SelectedItem);
				Assert.Equal(UI.Xaml.Controls.NavigationViewPaneDisplayMode.LeftMinimal, nav.PaneDisplayMode);

				tabs.BarBackgroundColor = Colors.Blue;
				await navigation.PopAsync(false);
				Assert.IsType<UI.Xaml.Controls.NavigationViewItem>(nav.SelectedItem);
				Assert.Equal(UI.Xaml.Controls.NavigationViewPaneDisplayMode.Top, nav.PaneDisplayMode);
				Assert.Equal(Colors.Blue.ToWindowsColor(), Assert.IsType<WSolidColorBrush>(nav.TopNavArea.Background).Color);
			});
		}

		[Theory]
		[InlineData(nameof(TabbedPage.SelectedTabColor), "NavigationViewSelectionIndicatorForeground", false, false)]
		[InlineData(nameof(TabbedPage.BarTextColor), "TopNavigationViewItemForegroundSelected", false, false)]
		[InlineData(nameof(TabbedPage.BarTextColor), "TopNavigationViewItemForegroundSelected", true, true)]
		[InlineData(nameof(TabbedPage.BarTextColor), "TopNavigationViewItemForegroundSelected", true, false)]
		public async Task CoveredDefaultTabbedPageRunsForegroundMapperAfterFramework(string property, string key, bool replace, bool alreadyInstalled)
		{
			var covered = CreateBasicTabbedPage();
			var active = CreateBasicTabbedPage();
			active.TabBarDisplayMode = TabBarDisplayMode.Sidebar;
			active.SelectedTabColor = Colors.Green;
			active.BarTextColor = Colors.Green;
			WSolidColorBrush? custom = null;
			bool customize = false;
			int mapped = 0;
			SetupBuilder(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				handlers.AddHandler<TabbedPage>(_ =>
				{
					var mapper = new PropertyMapper<ITabbedView, ITabbedViewHandler>(TabbedViewHandler.Mapper);
					mapper.AppendToMapping(property, (handler, view) =>
					{
						if (!customize || !ReferenceEquals(view, covered))
							return;
						mapped++;
						var resources = GetMauiNavigationView(handler.MauiContext).TopNavArea.Resources;
						var brush = Assert.IsType<WSolidColorBrush>(resources[key]);
						Assert.Equal(Colors.Orange.ToWindowsColor(), brush.Color);
						if (replace)
							resources[key] = custom;
						else
							brush.Opacity = 0.5;
					});
					return new TabbedViewHandler(mapper);
				});
			}));
			var navigation = new NavigationPage(covered);
			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(navigation), async handler =>
			{
				var nav = GetMauiNavigationView(handler.MauiContext);
				await AssertEventually(() => nav.TopNavArea is not null);
				await navigation.PushAsync(active, false);
				custom = new WSolidColorBrush(Colors.Purple.ToWindowsColor());
				if (alreadyInstalled)
					nav.TopNavArea.Resources[key] = custom;
				var activeBrush = Assert.IsType<WSolidColorBrush>(nav.TopNavArea.Resources[key]);
				customize = true;
				if (property == nameof(TabbedPage.SelectedTabColor))
					covered.SelectedTabColor = Colors.Orange;
				else
					covered.BarTextColor = Colors.Orange;
				Assert.Same(activeBrush, nav.TopNavArea.Resources[key]);
				Assert.Equal(1, activeBrush.Opacity);
				await navigation.PopAsync(false);

				var restored = Assert.IsType<WSolidColorBrush>(nav.TopNavArea.Resources[key]);
				if (replace)
					Assert.Same(custom, restored);
				else
				{
					Assert.Equal(Colors.Orange.ToWindowsColor(), restored.Color);
					Assert.Equal(0.5, restored.Opacity);
				}
				Assert.Equal(1, mapped);
			});
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(false, true)]
		[InlineData(true, true)]
		public async Task ReturningToCoveredDefaultTabbedPagePreservesBackgroundMapperOverride(bool useBrush, bool changeOnlyOpacity)
		{
			var covered = CreateBasicTabbedPage();
			int mapperUpdates = 0;
			bool customize = false;
			WSolidColorBrush? customBackground = null;
			SetupBuilder(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				handlers.AddHandler<TabbedPage>(_ =>
				{
					var mapper = new PropertyMapper<ITabbedView, ITabbedViewHandler>(TabbedViewHandler.Mapper);
					mapper.AppendToMapping(useBrush ? nameof(TabbedPage.BarBackground) : nameof(TabbedPage.BarBackgroundColor), (handler, view) =>
					{
						if (customize && ReferenceEquals(view, covered) && GetMauiNavigationView(handler.MauiContext).TopNavArea is { } top)
						{
							mapperUpdates++;
							customBackground ??= new WSolidColorBrush(Colors.Purple.ToWindowsColor());
							customBackground.Opacity = mapperUpdates == 1 ? 0.5 : 0.75;
							if (!changeOnlyOpacity)
								top.Background = customBackground;
						}
					});
					return new TabbedViewHandler(mapper);
				});
			}));
			var sidebar = CreateBasicTabbedPage();
			sidebar.TabBarDisplayMode = TabBarDisplayMode.Sidebar;
			var navigation = new NavigationPage(covered);
			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(navigation), async handler =>
			{
				var nav = GetMauiNavigationView(handler.MauiContext);
				await AssertEventually(() => nav.TopNavArea is not null);
				await navigation.PushAsync(sidebar, false);
				nav.TopNavArea.Background = changeOnlyOpacity
					? customBackground = new WSolidColorBrush(Colors.Purple.ToWindowsColor())
					: new WSolidColorBrush(Colors.Blue.ToWindowsColor());
				customize = true;

				if (useBrush)
				{
					covered.BarBackground = new SolidColorBrush(Colors.Orange);
					covered.BarBackground = new SolidColorBrush(Colors.Red);
				}
				else
				{
					covered.BarBackgroundColor = Colors.Orange;
					covered.BarBackgroundColor = Colors.Red;
				}

				Assert.Equal(2, mapperUpdates);
				Assert.Same(customBackground, nav.TopNavArea.Background);
				sidebar.BarBackgroundColor = Colors.Green;
				await navigation.PopAsync(false);

				Assert.Same(customBackground, nav.TopNavArea.Background);
				Assert.Equal(Colors.Purple.ToWindowsColor(), customBackground!.Color);
				Assert.Equal(0.75, customBackground.Opacity);
				Assert.Equal(2, mapperUpdates);
			});
		}

		[Fact]
		public async Task ReturningToCoveredDefaultTabbedPagePreservesAppendedGradientStopEdit()
		{
			var covered = CreateBasicTabbedPage();
			int mapperUpdates = 0;
			bool customize = false;
			SetupBuilder(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				handlers.AddHandler<TabbedPage>(_ =>
				{
					var mapper = new PropertyMapper<ITabbedView, ITabbedViewHandler>(TabbedViewHandler.Mapper);
					mapper.AppendToMapping(nameof(TabbedPage.BarBackground), (handler, view) =>
					{
						if (customize && ReferenceEquals(view, covered))
						{
							var top = GetMauiNavigationView(handler.MauiContext).TopNavArea;
							Assert.IsType<UI.Xaml.Media.LinearGradientBrush>(top.Background).GradientStops[0].Color =
								Colors.Purple.ToWindowsColor();
							mapperUpdates++;
						}
					});
					return new TabbedViewHandler(mapper);
				});
			}));
			var sidebar = CreateBasicTabbedPage();
			sidebar.TabBarDisplayMode = TabBarDisplayMode.Sidebar;
			sidebar.BarBackgroundColor = Colors.Green;
			var navigation = new NavigationPage(covered);
			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(navigation), async handler =>
			{
				var nav = GetMauiNavigationView(handler.MauiContext);
				await AssertEventually(() => nav.TopNavArea is not null);
				await navigation.PushAsync(sidebar, false);
				var sidebarBrush = nav.TopNavArea.Background;
				Assert.Equal(Colors.Green.ToWindowsColor(), Assert.IsType<WSolidColorBrush>(sidebarBrush).Color);

				customize = true;
				covered.BarBackground = new LinearGradientBrush(new GradientStopCollection { new(Colors.Blue, 0), new(Colors.Red, 1) });
				Assert.Same(sidebarBrush, nav.TopNavArea.Background);
				await navigation.PopAsync(false);

				var gradient = Assert.IsType<UI.Xaml.Media.LinearGradientBrush>(nav.TopNavArea.Background);
				Assert.Equal(Colors.Purple.ToWindowsColor(), gradient.GradientStops[0].Color);
				Assert.Equal(1, mapperUpdates);
			});
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(false, true)]
		[InlineData(true, false)]
		[InlineData(true, true)]
		public async Task ReturningToCoveredDefaultTabbedPagePreservesDirectBackgroundMapperOverride(bool useBrush, bool useBinding)
		{
			var property = useBrush ? nameof(TabbedPage.BarBackground) : nameof(TabbedPage.BarBackgroundColor);
			var covered = CreateBasicTabbedPage();
			bool customize = false;
			int mapperUpdates = 0;
			WSolidColorBrush? customBackground = null;
			UI.Xaml.Data.Binding? customBinding = null;
			SetupBuilder(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				handlers.AddHandler<TabbedPage>(_ =>
				{
					var mapper = new PropertyMapper<ITabbedView, ITabbedViewHandler>(TabbedViewHandler.Mapper);
					mapper.AppendToMapping(property, (handler, view) =>
					{
						if (customize && ReferenceEquals(view, covered))
						{
							mapperUpdates++;
							var top = GetMauiNavigationView(handler.MauiContext).TopNavArea;
							customBackground = new WSolidColorBrush(Colors.Purple.ToWindowsColor());
							if (useBinding)
								top.SetBinding(UI.Xaml.Controls.StackPanel.BackgroundProperty,
									customBinding = new UI.Xaml.Data.Binding { Source = customBackground });
							else
								top.Background = customBackground;
						}
					});
					return new TabbedViewHandler(mapper);
				});
			}));
			if (useBrush)
				covered.BarBackground = new SolidColorBrush(Colors.Orange);
			else
				covered.BarBackgroundColor = Colors.Orange;
			var sidebar = CreateBasicTabbedPage();
			sidebar.TabBarDisplayMode = TabBarDisplayMode.Sidebar;
			var navigation = new NavigationPage(covered);
			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(navigation), async handler =>
			{
				var nav = GetMauiNavigationView(handler.MauiContext);
				await AssertEventually(() => nav.TopNavArea is not null);
				await navigation.PushAsync(sidebar, false);
				customize = true;

				covered.Handler.UpdateValue(property);
				Assert.Equal(1, mapperUpdates);
				await navigation.PopAsync(false);

				Assert.Same(customBackground, nav.TopNavArea.Background);
				Assert.Same(customBinding, nav.TopNavArea.GetBindingExpression(UI.Xaml.Controls.StackPanel.BackgroundProperty)?.ParentBinding);
				Assert.Equal(1, mapperUpdates);
			});
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(false, true)]
		[InlineData(true, false)]
		[InlineData(true, true)]
		public async Task ReturningToCoveredDefaultTabbedPageUsesLatestBackgroundMapperOverride(bool reapply, bool useBinding)
		{
			var covered = CreateBasicTabbedPage();
			WSolidColorBrush? customBackground = null;
			UI.Xaml.Data.Binding? customBinding = null;
			int mapperUpdates = 0;
			SetupBuilder(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				handlers.AddHandler<TabbedPage>(_ =>
				{
					var mapper = new PropertyMapper<ITabbedView, ITabbedViewHandler>(TabbedViewHandler.Mapper);
					mapper.AppendToMapping(nameof(TabbedPage.BarBackgroundColor), (handler, view) =>
					{
						if (ReferenceEquals(view, covered) && covered.BarBackgroundColor is not null)
						{
							mapperUpdates++;
							if (covered.BarBackgroundColor == Colors.Orange || reapply)
							{
								var top = GetMauiNavigationView(handler.MauiContext).TopNavArea;
								customBackground ??= new WSolidColorBrush(Colors.Purple.ToWindowsColor());
								if (useBinding)
									top.SetBinding(UI.Xaml.Controls.StackPanel.BackgroundProperty,
										customBinding ??= new UI.Xaml.Data.Binding { Source = customBackground });
								else
									top.Background = customBackground;
							}
						}
					});
					return new TabbedViewHandler(mapper);
				});
			}));
			var sidebar = CreateBasicTabbedPage();
			sidebar.TabBarDisplayMode = TabBarDisplayMode.Sidebar;
			var navigation = new NavigationPage(covered);
			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(navigation), async handler =>
			{
				var nav = GetMauiNavigationView(handler.MauiContext);
				await AssertEventually(() => nav.TopNavArea is not null);
				await navigation.PushAsync(sidebar, false);

				covered.BarBackgroundColor = Colors.Orange;
				Assert.Same(customBackground, nav.TopNavArea.Background);
				covered.BarBackgroundColor = Colors.Red;
				await navigation.PopAsync(false);

				if (reapply)
					Assert.Same(customBackground, nav.TopNavArea.Background);
				else
					Assert.Equal(Colors.Red.ToWindowsColor(), Assert.IsType<WSolidColorBrush>(nav.TopNavArea.Background).Color);
				Assert.Same(reapply ? customBinding : null,
					nav.TopNavArea.GetBindingExpression(UI.Xaml.Controls.StackPanel.BackgroundProperty)?.ParentBinding);
				Assert.Equal(2, mapperUpdates);
			});
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(false, true)]
		public async Task ReturningToCoveredDefaultTabbedPageReplaysBarTextMapperOverride(bool changeOnlyOpacity, bool updateUnselectedColor)
		{
			const string key = "TopNavigationViewItemForegroundSelected";
			var covered = CreateBasicTabbedPage();
			int mapperUpdates = 0;
			bool customize = false;
			WSolidColorBrush? overrideBrush = null;
			SetupBuilder(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				handlers.AddHandler<TabbedPage>(_ =>
				{
					var mapper = new PropertyMapper<ITabbedView, ITabbedViewHandler>(TabbedViewHandler.Mapper);
					mapper.AppendToMapping(nameof(TabbedPage.BarTextColor), (handler, view) =>
					{
						if (customize && ReferenceEquals(view, covered))
						{
							mapperUpdates++;
							if (changeOnlyOpacity)
								overrideBrush!.Opacity = 0.5;
							else
								GetMauiNavigationView(handler.MauiContext)
									.UpdateTopNavigationViewItemTextSelectedColor(new SolidPaint(Colors.Purple));
						}
					});
					return new TabbedViewHandler(mapper);
				});
			}));
			var sidebar = CreateBasicTabbedPage();
			sidebar.TabBarDisplayMode = TabBarDisplayMode.Sidebar;
			var navigation = new NavigationPage(covered);
			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(navigation), async handler =>
			{
				var nav = GetMauiNavigationView(handler.MauiContext);
				await AssertEventually(() => nav.TopNavArea is not null);
				await navigation.PushAsync(sidebar, false);
				customize = true;
				if (changeOnlyOpacity)
					nav.TopNavArea.Resources[key] = overrideBrush = new WSolidColorBrush(Colors.Purple.ToWindowsColor());

				covered.BarTextColor = Colors.Orange;
				var mappedBrush = Assert.IsType<WSolidColorBrush>(nav.TopNavArea.Resources[key]);
				Assert.Equal(Colors.Purple.ToWindowsColor(), mappedBrush.Color);
				Assert.Equal(1, mapperUpdates);

				if (updateUnselectedColor)
					covered.UnselectedTabColor = Colors.Green;
				await navigation.PopAsync(false);

				var restoredBrush = Assert.IsType<WSolidColorBrush>(nav.TopNavArea.Resources[key]);
				if (updateUnselectedColor)
					Assert.Equal(Colors.Orange.ToWindowsColor(), restoredBrush.Color);
				else
					Assert.Same(mappedBrush, restoredBrush);
				if (changeOnlyOpacity)
					Assert.Equal(0.5, restoredBrush.Opacity);
				Assert.Equal(1, mapperUpdates);
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task ReturningToCoveredDefaultTabbedPageKeepsTextMappersBackgroundOverride(bool deferBackground)
		{
			var covered = CreateBasicTabbedPage();
			WSolidColorBrush? custom = null;
			int calls = 0;
			SetupBuilder(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				handlers.AddHandler<TabbedPage>(_ =>
				{
					var mapper = new PropertyMapper<ITabbedView, ITabbedViewHandler>(TabbedViewHandler.Mapper);
					mapper.AppendToMapping(nameof(TabbedPage.BarTextColor), (handler, view) =>
					{
						if (ReferenceEquals(view, covered) && covered.BarTextColor == Colors.Blue)
						{
							calls++;
							GetMauiNavigationView(handler.MauiContext).TopNavArea.Background =
								custom ??= new WSolidColorBrush(Colors.Purple.ToWindowsColor());
						}
					});
					return new TabbedViewHandler(mapper);
				});
			}));
			var sidebar = CreateBasicTabbedPage();
			sidebar.TabBarDisplayMode = TabBarDisplayMode.Sidebar;
			sidebar.BarBackgroundColor = Colors.Green;
			var navigation = new NavigationPage(covered);
			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(navigation), async handler =>
			{
				var nav = GetMauiNavigationView(handler.MauiContext);
				await AssertEventually(() => nav.TopNavArea is not null);
				await navigation.PushAsync(sidebar, false);
				if (deferBackground)
					covered.BarBackgroundColor = Colors.Orange;
				covered.BarTextColor = Colors.Blue;
				Assert.Same(custom, nav.TopNavArea.Background);
				Assert.Equal(1, calls);
				sidebar.BarBackgroundColor = Colors.Red;
				Assert.Equal(Colors.Red.ToWindowsColor(), Assert.IsType<WSolidColorBrush>(nav.TopNavArea.Background).Color);

				await navigation.PopAsync(false);

				Assert.Same(custom, nav.TopNavArea.Background);
				Assert.Equal(1, calls);
			});
		}

		[Fact]
		public async Task ReturningToCoveredDefaultTabbedPageKeepsBackgroundMappersTextOverride()
		{
			const string selectedKey = "TopNavigationViewItemForegroundSelected";
			const string unselectedKey = "TopNavigationViewItemForeground";
			var covered = CreateBasicTabbedPage();
			bool customize = false;
			bool writeSelectedText = true;
			int calls = 0;
			SetupBuilder(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				handlers.AddHandler<TabbedPage>(_ =>
				{
					var mapper = new PropertyMapper<ITabbedView, ITabbedViewHandler>(TabbedViewHandler.Mapper);
					mapper.AppendToMapping(nameof(TabbedPage.BarTextColor), (handler, view) =>
					{
						if (customize && ReferenceEquals(view, covered))
							GetMauiNavigationView(handler.MauiContext)
								.UpdateTopNavigationViewItemTextColor(new SolidPaint(Colors.Green));
					});
					mapper.AppendToMapping(nameof(TabbedPage.BarBackgroundColor), (handler, view) =>
					{
						if (customize && ReferenceEquals(view, covered))
						{
							calls++;
							if (writeSelectedText)
								GetMauiNavigationView(handler.MauiContext)
									.UpdateTopNavigationViewItemTextSelectedColor(new SolidPaint(Colors.Purple));
						}
					});
					return new TabbedViewHandler(mapper);
				});
			}));
			var sidebar = CreateBasicTabbedPage();
			sidebar.TabBarDisplayMode = TabBarDisplayMode.Sidebar;
			var navigation = new NavigationPage(covered);
			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(navigation), async handler =>
			{
				var nav = GetMauiNavigationView(handler.MauiContext);
				await AssertEventually(() => nav.TopNavArea is not null);
				await navigation.PushAsync(sidebar, false);
				customize = true;
				covered.BarTextColor = Colors.Orange;
				covered.BarBackgroundColor = Colors.Blue;
				writeSelectedText = false;
				covered.BarBackgroundColor = Colors.Red;
				Assert.Equal(2, calls);
				Assert.Equal(Colors.Purple.ToWindowsColor(), Assert.IsType<WSolidColorBrush>(nav.TopNavArea.Resources[selectedKey]).Color);

				await navigation.PopAsync(false);

				Assert.Equal(2, calls);
				Assert.Equal(Colors.Purple.ToWindowsColor(), Assert.IsType<WSolidColorBrush>(nav.TopNavArea.Resources[selectedKey]).Color);
				Assert.Equal(Colors.Green.ToWindowsColor(), Assert.IsType<WSolidColorBrush>(nav.TopNavArea.Resources[unselectedKey]).Color);
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task ReturningToCoveredDefaultTabbedPageDistinguishesReappliedTextOverride(bool reapply)
		{
			const string key = "TopNavigationViewItemForegroundSelected";
			var covered = CreateBasicTabbedPage();
			WSolidColorBrush? customBrush = null;
			int mapperUpdates = 0;
			SetupBuilder(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				handlers.AddHandler<TabbedPage>(_ =>
				{
					var mapper = new PropertyMapper<ITabbedView, ITabbedViewHandler>(TabbedViewHandler.Mapper);
					mapper.AppendToMapping(nameof(TabbedPage.BarTextColor), (handler, view) =>
					{
						if (ReferenceEquals(view, covered) && covered.BarTextColor is not null)
						{
							mapperUpdates++;
							if (covered.BarTextColor == Colors.Orange || reapply)
								GetMauiNavigationView(handler.MauiContext).TopNavArea.Resources[key] =
									customBrush ??= new WSolidColorBrush(Colors.Purple.ToWindowsColor());
						}
					});
					return new TabbedViewHandler(mapper);
				});
			}));
			var sidebar = CreateBasicTabbedPage();
			sidebar.TabBarDisplayMode = TabBarDisplayMode.Sidebar;
			var navigation = new NavigationPage(covered);
			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(navigation), async handler =>
			{
				var nav = GetMauiNavigationView(handler.MauiContext);
				await AssertEventually(() => nav.TopNavArea is not null);
				await navigation.PushAsync(sidebar, false);

				covered.BarTextColor = Colors.Orange;
				Assert.Same(customBrush, nav.TopNavArea.Resources[key]);
				covered.BarTextColor = Colors.Red;
				await navigation.PopAsync(false);

				var text = Assert.IsType<WSolidColorBrush>(nav.TopNavArea.Resources[key]);
				if (reapply)
					Assert.Same(customBrush, text);
				else
					Assert.Equal(Colors.Red.ToWindowsColor(), text.Color);
				Assert.Equal(2, mapperUpdates);
			});
		}

		[Fact]
		public async Task ProjectedTabItemsStillReceiveAppearanceUpdatesAndHideOnPush()
		{
			SetupBuilder(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				handlers.AddHandler<TabbedPage>(_ =>
				{
					var mapper = new PropertyMapper<ITabbedView, ITabbedViewHandler>(TabbedViewHandler.Mapper);
					mapper.AppendToMapping(nameof(TabbedPage.ItemsSource), (handler, _) =>
					{
						if (handler.MauiContext.GetNavigationRootManager().RootView is WindowRootView
							{ NavigationViewControl: { MenuItemsSource: IList<NavigationViewItemViewModel> items } nav })
							nav.MenuItemsSource = items.Reverse()
								.Select(item => new NavigationViewItemViewModel { Data = item.Data, Content = item.Content })
								.Append(new NavigationViewItemViewModel { Content = "Command" })
								.ToList();
					});
					return new TabbedViewHandler(mapper);
				});
			}));
			var tabs = CreateBasicTabbedPage();
			var navigation = new NavigationPage(tabs);
			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(navigation), async handler =>
			{
				var nav = GetMauiNavigationView(handler.MauiContext);
				await AssertEventually(() => nav.TopNavArea is not null);
				var items = Assert.IsType<List<NavigationViewItemViewModel>>(nav.MenuItemsSource);
				Assert.Same(tabs.Children[tabs.Children.Count - 1], items[0].Data);
				tabs.BarBackgroundColor = Colors.Orange;
				Assert.Equal(Colors.Orange.ToWindowsColor(), Assert.IsType<WSolidColorBrush>(nav.TopNavArea.Background).Color);

				await navigation.PushAsync(new ContentPage(), false);
				Assert.Null(nav.SelectedItem);
				Assert.Equal(UI.Xaml.Controls.NavigationViewPaneDisplayMode.LeftMinimal, nav.PaneDisplayMode);
			});
		}

		public enum CoveredIndicatorOverride
		{
			None,
			SelectedColorMapper,
			TextColorMapper,
			ReuseBrush,
			SkipSecondOverride,
			MutateBrushColor,
			MutateBrushOpacity
		}

		[Theory]
		[InlineData(CoveredIndicatorOverride.None)]
		[InlineData(CoveredIndicatorOverride.SelectedColorMapper)]
		[InlineData(CoveredIndicatorOverride.TextColorMapper)]
		[InlineData(CoveredIndicatorOverride.ReuseBrush)]
		[InlineData(CoveredIndicatorOverride.SkipSecondOverride)]
		[InlineData(CoveredIndicatorOverride.MutateBrushColor)]
		[InlineData(CoveredIndicatorOverride.MutateBrushOpacity)]
		public async Task CoveredTabbedPageDoesNotChangeVisibleSidebarSelectionColor(CoveredIndicatorOverride indicatorOverride)
		{
			const string key = "NavigationViewSelectionIndicatorForeground";
			var covered = CreateBasicTabbedPage();
			int coveredColorUpdates = 0;
			int coveredTextUpdates = 0;
			bool coveredBySidebar = false;
			bool itemsSawReplayedColor = false;
			MauiNavigationView? navigationView = null;
			WSolidColorBrush? customBrush = null;
			var expectedIndicator = indicatorOverride switch
			{
				CoveredIndicatorOverride.None => Colors.Purple,
				CoveredIndicatorOverride.TextColorMapper or CoveredIndicatorOverride.SkipSecondOverride => Colors.Green,
				_ => Colors.Red
			};
			int expectedColorUpdates = indicatorOverride is CoveredIndicatorOverride.ReuseBrush or CoveredIndicatorOverride.SkipSecondOverride ? 2 : 1;
			SetupBuilder(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				handlers.AddHandler<TabbedPage>(_ =>
				{
					var mapper = new PropertyMapper<ITabbedView, ITabbedViewHandler>(TabbedViewHandler.Mapper);
					mapper.AppendToMapping(nameof(TabbedPage.SelectedTabColor), (handler, view) =>
					{
						if (ReferenceEquals(view, covered))
						{
							coveredColorUpdates++;
							if (!coveredBySidebar || indicatorOverride == CoveredIndicatorOverride.None)
								return;
							if (indicatorOverride == CoveredIndicatorOverride.SkipSecondOverride && coveredColorUpdates == 2)
								return;

							if (indicatorOverride == CoveredIndicatorOverride.MutateBrushColor)
								customBrush!.Color = Colors.Red.ToWindowsColor();
							else if (indicatorOverride == CoveredIndicatorOverride.MutateBrushOpacity)
								customBrush!.Opacity = 0.5;
							else
								GetMauiNavigationView(handler.MauiContext).TopNavArea.Resources[key] =
									customBrush ??= new WSolidColorBrush(
										(indicatorOverride == CoveredIndicatorOverride.SkipSecondOverride ? Colors.Purple : Colors.Red).ToWindowsColor());
						}
					});
					mapper.AppendToMapping(nameof(TabbedPage.BarTextColor), (handler, view) =>
					{
						if (ReferenceEquals(view, covered))
						{
							coveredTextUpdates++;
							if (coveredBySidebar && indicatorOverride == CoveredIndicatorOverride.TextColorMapper)
								GetMauiNavigationView(handler.MauiContext).TopNavArea.Resources[key] =
									new WSolidColorBrush(Colors.Green.ToWindowsColor());
						}
					});
					mapper.AppendToMapping(nameof(TabbedPage.ItemsSource), (_, view) =>
					{
						if (ReferenceEquals(view, covered) &&
							navigationView?.TopNavArea?.Resources.TryGetValue(key, out var value) == true &&
							value is WSolidColorBrush brush && brush.Color == expectedIndicator.ToWindowsColor())
							itemsSawReplayedColor = true;
					});
					return new TabbedViewHandler(mapper);
				});
			}));
			var visible = CreateBasicTabbedPage();
			visible.TabBarDisplayMode = TabBarDisplayMode.Sidebar;
			visible.SelectedTabColor = Colors.Orange;
			visible.Children[0].IconImageSource = new FontImageSource { Glyph = "A" };
			var navigation = new NavigationPage(covered);
			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(navigation), async handler =>
			{
				var nav = navigationView = GetMauiNavigationView(handler.MauiContext);
				await navigation.PushAsync(visible, false);
				var pane = nav.PaneContentGrid;
				var selected = Assert.IsType<NavigationViewItemViewModel>(nav.SelectedItem);
				var icon = Assert.IsAssignableFrom<UI.Xaml.Controls.IconElement>(selected.Icon);
				Assert.Equal(Colors.Orange.ToWindowsColor(), Assert.IsType<WSolidColorBrush>(pane.Resources[key]).Color);
				Assert.Equal(Colors.Orange.ToWindowsColor(), Assert.IsType<WSolidColorBrush>(icon.Foreground).Color);
				Assert.NotNull(covered.Handler);

				coveredColorUpdates = coveredTextUpdates = 0;
				coveredBySidebar = true;
				var items = nav.MenuItemsSource;
				covered.Children.Add(new ContentPage { Title = "Hidden tab" });
				if (indicatorOverride is CoveredIndicatorOverride.MutateBrushColor or CoveredIndicatorOverride.MutateBrushOpacity)
				{
					var initialColor = indicatorOverride == CoveredIndicatorOverride.MutateBrushColor ? Colors.Brown : Colors.Red;
					nav.TopNavArea.Resources[key] = customBrush = new WSolidColorBrush(initialColor.ToWindowsColor());
				}
				covered.SelectedTabColor = indicatorOverride == CoveredIndicatorOverride.SkipSecondOverride ? Colors.Orange : Colors.Purple;
				if (indicatorOverride is CoveredIndicatorOverride.ReuseBrush or CoveredIndicatorOverride.SkipSecondOverride)
					covered.SelectedTabColor = Colors.Green;
				covered.BarTextColor = Colors.Black;

				Assert.Same(items, nav.MenuItemsSource);
				Assert.Same(selected, nav.SelectedItem);
				Assert.Equal(Colors.Orange.ToWindowsColor(), Assert.IsType<WSolidColorBrush>(pane.Resources[key]).Color);
				Assert.Equal(Colors.Orange.ToWindowsColor(), Assert.IsType<WSolidColorBrush>(icon.Foreground).Color);
				Assert.Equal(expectedColorUpdates, coveredColorUpdates);

				visible.SelectedTabColor = Colors.Blue;
				Assert.Equal(Colors.Blue.ToWindowsColor(), Assert.IsType<WSolidColorBrush>(pane.Resources[key]).Color);

				coveredBySidebar = false;
				await navigation.PopAsync(false);

				Assert.True(itemsSawReplayedColor);
				var restoredIndicator = Assert.IsType<WSolidColorBrush>(nav.TopNavArea.Resources[key]);
				Assert.Equal(expectedIndicator.ToWindowsColor(), restoredIndicator.Color);
				if (indicatorOverride is CoveredIndicatorOverride.ReuseBrush or CoveredIndicatorOverride.MutateBrushColor or CoveredIndicatorOverride.MutateBrushOpacity)
					Assert.Same(customBrush, restoredIndicator);
				if (indicatorOverride == CoveredIndicatorOverride.MutateBrushOpacity)
					Assert.Equal(0.5, restoredIndicator.Opacity);
				Assert.Equal(expectedColorUpdates, coveredColorUpdates);
				Assert.Equal(1, coveredTextUpdates);
			});
		}

		[Fact]
		public async Task ResizingProjectedTabsWithinAutomaticSidebarRangeKeepsAppearanceResources()
		{
			SetupBuilder(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				handlers.AddHandler<TabbedPage>(_ =>
				{
					var mapper = new PropertyMapper<ITabbedView, ITabbedViewHandler>(TabbedViewHandler.Mapper);
					mapper.AppendToMapping(nameof(TabbedPage.ItemsSource), (handler, _) =>
					{
						if (handler.MauiContext.GetNavigationRootManager().RootView is WindowRootView
							{ NavigationViewControl: { MenuItemsSource: IList<NavigationViewItemViewModel> items } nav })
							nav.MenuItemsSource = new IndexedTabItems(items);
					});
					return new TabbedViewHandler(mapper);
				});
			}));
			var tabs = CreateBasicTabbedPage();
			tabs.TabBarDisplayMode = TabBarDisplayMode.Automatic;
			tabs.SelectedTabColor = Colors.Orange;

			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(tabs), async handler =>
			{
				var nav = GetMauiNavigationView(handler.MauiContext);
				const string key = "NavigationViewSelectionIndicatorForeground";
				nav.Width = nav.MinWidth = nav.MaxWidth = 800;
				await AssertEventually(() => nav.ActualWidth == 800 && nav.PaneDisplayMode == UI.Xaml.Controls.NavigationViewPaneDisplayMode.Top);
				nav.Width = nav.MinWidth = nav.MaxWidth = 900;
				await AssertEventually(() => nav.ActualWidth == 900 && nav.PaneDisplayMode == UI.Xaml.Controls.NavigationViewPaneDisplayMode.Left);
				nav.UpdateLayout();
				var layoutSettled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
				Assert.True(nav.DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low,
					() => layoutSettled.TrySetResult()));
				await layoutSettled.Task.WaitAsync(System.TimeSpan.FromSeconds(5));
				var brush = Assert.IsType<WSolidColorBrush>(nav.PaneContentGrid.Resources[key]);
				var items = Assert.IsType<IndexedTabItems>(nav.MenuItemsSource);
				int readsBeforeResize = items.IndexerReads;

				nav.Width = nav.MinWidth = nav.MaxWidth = 920;
				await AssertEventually(() => nav.ActualWidth == 920);
				Assert.Same(brush, nav.PaneContentGrid.Resources[key]);
				Assert.Equal(readsBeforeResize, items.IndexerReads);

				tabs.BarBackgroundColor = Colors.Pink;
				Assert.Equal(Colors.Pink.ToWindowsColor(), Assert.IsType<WSolidColorBrush>(nav.PaneContentGrid.Background).Color);
				Assert.Same(brush, nav.PaneContentGrid.Resources[key]);

				tabs.SelectedTabColor = Colors.Purple;
				Assert.Equal(Colors.Purple.ToWindowsColor(),
					Assert.IsType<WSolidColorBrush>(nav.PaneContentGrid.Resources[key]).Color);
			});
		}

		sealed class IndexedTabItems(IEnumerable<NavigationViewItemViewModel> items)
			: List<NavigationViewItemViewModel>(items), IList<NavigationViewItemViewModel>
		{
			internal int IndexerReads { get; private set; }

			NavigationViewItemViewModel IList<NavigationViewItemViewModel>.this[int index]
			{
				get
				{
					IndexerReads++;
					return this[index];
				}
				set => this[index] = value;
			}
		}

		[Fact]
		public async Task ChangingTabBarDisplayModeKeepsCurrentPage()
		{
			SetupBuilder();
			var page = CreateBasicTabbedPage(pages: new[] { new ContentPage(), new ContentPage() });
			page.TabBarDisplayMode = TabBarDisplayMode.Sidebar;
			await CreateHandlerAndAddToWindow<TabbedViewHandler>(page, handler =>
			{
				var nav = GetMauiNavigationView(handler.MauiContext);
				Assert.Equal(UI.Xaml.Controls.NavigationViewPaneDisplayMode.Left, nav.PaneDisplayMode);
				page.CurrentPage = page.Children[1];
				var selected = nav.SelectedItem;
				page.TabBarDisplayMode = TabBarDisplayMode.TabBar;
				Assert.Equal(UI.Xaml.Controls.NavigationViewPaneDisplayMode.Top, nav.PaneDisplayMode);
				Assert.Same(selected, nav.SelectedItem);
				page.TabBarDisplayMode = TabBarDisplayMode.Default;
				Assert.Equal(UI.Xaml.Controls.NavigationViewPaneDisplayMode.Top, nav.PaneDisplayMode);
				Assert.Same(page.Children[1], page.CurrentPage);
				return Task.CompletedTask;
			});
		}

		[Theory]
		[InlineData("TabBarNavigationViewMenuItem")]
		[InlineData("ShellFlyoutBaseShellItemTemplate")]
		[InlineData("ShellFlyoutMenuItemTemplate")]
		public async Task NavigationTemplateUpdatesAndRecyclesItsViewModel(string templateKey)
		{
			SetupBuilder();
			var button = new Button { Text = "Navigation item host" };
			await CreateHandlerAndAddToWindow<ButtonHandler>(button, async handler =>
			{
				var template = Assert.IsType<Microsoft.UI.Xaml.DataTemplate>(UI.Xaml.Application.Current.Resources[templateKey]);
				var item = Assert.IsAssignableFrom<Microsoft.UI.Xaml.Controls.NavigationViewItem>(template.LoadContent());
				var shellItem = item is Controls.Platform.ShellNavigationViewItem;
				var originalContent = item.Content;
				if (shellItem)
					item.IsSelected = true;
				else
					item.Resources[typeof(UI.Xaml.Controls.InfoBadge)] = new UI.Xaml.Style(typeof(UI.Xaml.Controls.InfoBadge))
					{
						Setters = { new UI.Xaml.Setter(UI.Xaml.FrameworkElement.WidthProperty, 123d) },
					};
				var model = new NavigationViewItemViewModel { Content = "First", IsEnabled = true, Data = button };
				item.DataContext = model;
				handler.PlatformView.Content = item;
				await item.OnLoadedAsync();

				var children = new System.Collections.ObjectModel.ObservableCollection<NavigationViewItemViewModel>();
				model.MenuItemsSource = children;
				Assert.Same(children, item.MenuItemsSource);
				if (shellItem)
				{
					var child = Assert.IsType<Controls.Platform.ShellFlyoutItemView>(item.Content);
					Assert.Same(originalContent, child);
					Assert.True(item.IsSelected);
					Assert.True(child.IsSelected);
					item.IsSelected = false;
					Assert.False(child.IsSelected);
					item.IsSelected = true;
					var newChild = new Controls.Platform.ShellFlyoutItemView();
					item.Content = newChild;
					Assert.True(newChild.IsSelected);

					var selection = new UI.Xaml.Controls.ToggleSwitch { IsOn = true };
					var isSelectedProperty = Controls.Platform.ShellFlyoutItemView.IsSelectedProperty;
					newChild.SetBinding(isSelectedProperty, new UI.Xaml.Data.Binding
					{
						Source = selection,
						Path = new UI.Xaml.PropertyPath(nameof(selection.IsOn))
					});
					item.IsSelected = false;
					Assert.True(newChild.IsSelected);
					Assert.NotNull(newChild.GetBindingExpression(isSelectedProperty));
					selection.IsOn = false;
					Assert.False(newChild.IsSelected);
					item.IsSelected = true;
					var literalChild = new Controls.Platform.ShellFlyoutItemView { IsSelected = false };
					item.Content = literalChild;
					Assert.False(literalChild.IsSelected);
					item.Content = newChild;
					Assert.False(newChild.IsSelected);
					selection.IsOn = true;
					Assert.True(newChild.IsSelected);
				}
				else
				{
					model.Content = "Updated";
					model.AutomationId = "UpdatedId";
					var nativeBackground = new WSolidColorBrush(UI.Colors.Green);
					item.Background = nativeBackground;
					item.IsEnabled = false;
					UI.Xaml.Automation.AutomationProperties.SetAccessibilityView(item, UI.Xaml.Automation.Peers.AccessibilityView.Raw);
					await Task.Run(() => model.BadgeText = "7");
					// Drain the UI work posted by the worker-thread property notifications before checking the badge.
					var badgeUpdateDispatched = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
					Assert.True(item.DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low,
						() => badgeUpdateDispatched.TrySetResult()));
					await badgeUpdateDispatched.Task.WaitAsync(TimeSpan.FromSeconds(5));
					Assert.Equal(7, item.InfoBadge.Value);
					Assert.Same(nativeBackground, item.Background);
					Assert.False(item.IsEnabled);
					Assert.Equal(UI.Xaml.Automation.Peers.AccessibilityView.Raw,
						UI.Xaml.Automation.AutomationProperties.GetAccessibilityView(item));
					var badgeBackground = new WSolidColorBrush(UI.Colors.Red);
					var badgeForeground = new WSolidColorBrush(UI.Colors.Blue);
					model.BadgeBackground = badgeBackground;
					model.BadgeForeground = badgeForeground;
					model.IsEnabled = false;
					model.IsSelected = true;
					Assert.Equal("Updated", item.Content);
					Assert.Equal("UpdatedId", Microsoft.UI.Xaml.Automation.AutomationProperties.GetAutomationId(item));
					var (originalWrapper, nativeBadgeTag) = TrackBadgeWrapper(item, badgeBackground, badgeForeground);
					try
					{
						await AssertionExtensions.Collect();
						Assert.Null(originalWrapper.Target);
					}
					finally
					{
						originalWrapper.Free();
					}

					var recreatedBadge = item.InfoBadge;
					Assert.Equal(nativeBadgeTag, Assert.IsType<string>(recreatedBadge.Tag));
					var backgroundProperty = UI.Xaml.Controls.Control.BackgroundProperty;
					var foregroundProperty = UI.Xaml.Controls.Control.ForegroundProperty;
					Assert.NotNull(recreatedBadge.GetBindingExpression(backgroundProperty));
					Assert.NotNull(recreatedBadge.GetBindingExpression(foregroundProperty));
					model.BadgeBackground = null;
					model.BadgeForeground = null;
					Assert.Same(UI.Xaml.DependencyProperty.UnsetValue, recreatedBadge.ReadLocalValue(backgroundProperty));
					Assert.Same(UI.Xaml.DependencyProperty.UnsetValue, recreatedBadge.ReadLocalValue(foregroundProperty));
					await AssertEventually(() => item.InfoBadge.Width == 123d &&
						item.InfoBadge.Background is not null && item.InfoBadge.Foreground is not null);
					Assert.False(item.IsEnabled);
					Assert.True(item.IsSelected);
					item.IsSelected = false;
					Assert.False(model.IsSelected);
					model.IsSelected = true;
					Assert.True(item.IsSelected);
				}

				var replacement = new NavigationViewItemViewModel { Content = "Replacement", IsEnabled = true, Data = button };
				item.DataContext = replacement;
				model.MenuItemsSource = new();
				model.Content = "Obsolete";
				Assert.Null(item.MenuItemsSource);
				UI.Xaml.Controls.Border appearance = null;
				if (!shellItem)
				{
					Assert.Equal("Replacement", item.Content);
					appearance = new UI.Xaml.Controls.Border { Background = new WSolidColorBrush(UI.Colors.Red) };
					item.SetBinding(UI.Xaml.Controls.Control.BackgroundProperty, new UI.Xaml.Data.Binding
					{
						Source = appearance,
						Path = new UI.Xaml.PropertyPath(nameof(appearance.Background))
					});
					Assert.Same(appearance.Background, item.Background);
					replacement.SelectedBackground = new WSolidColorBrush(UI.Colors.Blue);
					replacement.IsSelected = true;
					Assert.Same(appearance.Background, item.Background);
				}
				var unloaded = item.OnUnloadedAsync();
				handler.PlatformView.Content = null;
				await unloaded;
				Assert.False(item.IsLoaded);
				replacement.MenuItemsSource = children;
				Assert.Null(item.MenuItemsSource);
				handler.PlatformView.Content = item;
				await item.OnLoadedAsync();
				Assert.Same(children, item.MenuItemsSource);
				AssertionExtensions.InvokeStaleObserverUnload(typeof(Controls.Platform.NavigationViewItemBinding), item);
				replacement.MenuItemsSource = new();
				Assert.Same(replacement.MenuItemsSource, item.MenuItemsSource);
				if (!shellItem)
				{
					Assert.False(item.IsEnabled);
					Assert.Equal(UI.Xaml.Automation.Peers.AccessibilityView.Raw,
						UI.Xaml.Automation.AutomationProperties.GetAccessibilityView(item));
					Assert.Same(appearance.Background, item.Background);
					appearance.Background = new WSolidColorBrush(UI.Colors.Yellow);
					Assert.NotNull(item.GetBindingExpression(UI.Xaml.Controls.Control.BackgroundProperty));
					Assert.Same(appearance.Background, item.Background);

					var selection = new UI.Xaml.Controls.ToggleSwitch { IsOn = true };
					item.SetBinding(UI.Xaml.Controls.NavigationViewItem.IsSelectedProperty, new UI.Xaml.Data.Binding
					{
						Source = selection,
						Path = new UI.Xaml.PropertyPath(nameof(selection.IsOn)),
						Mode = UI.Xaml.Data.BindingMode.TwoWay
					});
					selection.IsOn = false;
					Assert.False(item.IsSelected);
					Assert.True(replacement.IsSelected);
					replacement.IsSelected = false;
					replacement.IsSelected = true;
					Assert.NotNull(item.GetBindingExpression(UI.Xaml.Controls.NavigationViewItem.IsSelectedProperty));
					Assert.False(item.IsSelected);

					var badgeSource = new UI.Xaml.Controls.InfoBadge { Value = 19 };
					var badge = new UI.Xaml.Controls.InfoBadge();
					badge.SetBinding(UI.Xaml.Controls.InfoBadge.ValueProperty, new UI.Xaml.Data.Binding
					{
						Source = badgeSource,
						Path = new UI.Xaml.PropertyPath(nameof(badgeSource.Value))
					});
					item.InfoBadge = badge;
					replacement.BadgeText = "7";
					Assert.Equal(19, badge.Value);
					badgeSource.Value = 20;
					Assert.Equal(20, badge.Value);
				}
			});
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		static (GCHandle Wrapper, string NativeBadgeTag) TrackBadgeWrapper(
			UI.Xaml.Controls.NavigationViewItem item, WSolidColorBrush background, WSolidColorBrush foreground)
		{
			var badge = item.InfoBadge;
			Assert.Equal(7, badge.Value);
			Assert.Equal(UI.Xaml.Visibility.Visible, badge.Visibility);
			Assert.Same(background, badge.Background);
			Assert.Same(foreground, badge.Foreground);

			var nativeBadgeTag = Guid.NewGuid().ToString();
			badge.Tag = nativeBadgeTag;
			// A weak GC handle tracks only the managed wrapper, without WinRT weak-reference rehydration.
			return (GCHandle.Alloc(badge, GCHandleType.Weak), nativeBadgeTag);
		}

		[Fact]
		public Task CustomShellFlyoutItemKeepsAppOwnedSelection() =>
			InvokeOnMainThreadAsync(() =>
			{
				var item = new Controls.Platform.ShellNavigationViewItem();
				var literalChild = new Controls.Platform.ShellFlyoutItemView { IsSelected = true };
				item.Content = literalChild;
				Assert.True(literalChild.IsSelected);

				var source = new UI.Xaml.Controls.ToggleSwitch { IsOn = true };
				var child = new Controls.Platform.ShellFlyoutItemView();
				var property = Controls.Platform.ShellFlyoutItemView.IsSelectedProperty;
				child.SetBinding(property, new UI.Xaml.Data.Binding
				{
					Source = source,
					Path = new UI.Xaml.PropertyPath(nameof(source.IsOn))
				});
				item.Content = child;
				Assert.True(child.IsSelected);
				Assert.NotNull(child.GetBindingExpression(property));

				item.IsSelected = true;
				source.IsOn = false;
				Assert.False(child.IsSelected);
				item.IsSelected = false;
				source.IsOn = true;
				Assert.True(child.IsSelected);
			});

		[Fact]
		public Task CustomShellFlyoutItemDoesNotTrackParentSelection() =>
			InvokeOnMainThreadAsync(() =>
			{
				var child = new Controls.Platform.ShellFlyoutItemView();
				var item = new Controls.Platform.ShellNavigationViewItem { Content = child };
				var property = Controls.Platform.ShellFlyoutItemView.IsSelectedProperty;
				Assert.Same(UI.Xaml.DependencyProperty.UnsetValue, child.ReadLocalValue(property));
				Assert.Null(child.GetBindingExpression(property));

				item.IsSelected = true;

				Assert.True(item.IsSelected);
				Assert.False(child.IsSelected);
			});

		[Fact]
		public async Task PageControlTitleViewUsesDefaultTemplateConverter()
		{
			SetupBuilder();
			await InvokeOnMainThreadAsync(async () =>
			{
				var control = new Controls.Platform.PageControl
				{
					DataContext = new ContentPage(),
					TitleViewVisibility = Visibility.Visible,
					Width = 320,
					Height = 160,
				};
				control.ApplyTemplate();

				var commandBar = Assert.IsAssignableFrom<UI.Xaml.Controls.CommandBar>(
					control.GetDescendantByName<UI.Xaml.Controls.CommandBar>("CommandBar"));
				var titleArea = Assert.IsType<UI.Xaml.Controls.Border>(commandBar.Content);
				var presenter = Assert.IsType<WContentPresenter>(titleArea.GetDescendantByName<WContentPresenter>("TitleViewContent"));
				// Bottom placement puts the default title presenter directly in the page's visual tree.
				control.ToolbarPlacement = Controls.PlatformConfiguration.WindowsSpecific.ToolbarPlacement.Bottom;
				await control.AttachAndRun(async () =>
				{
					await presenter.OnLoadedAsync();
					Assert.IsAssignableFrom<UI.Xaml.Data.IValueConverter>(presenter.Tag);

					var converter = new TestTitleViewConverter();
					presenter.Tag = converter;
					var view = new Label { Text = "Title" };
					control.TitleView = view;
					Assert.Same(view, converter.Value);
					Assert.Same(converter.Result, presenter.Content);

					var native = new UI.Xaml.Controls.ContentControl { Content = "Native title" };
					var property = WContentPresenter.ContentProperty;
					var binding = new UI.Xaml.Data.Binding
					{
						Source = native,
						Path = new UI.Xaml.PropertyPath(nameof(native.Content)),
						Mode = UI.Xaml.Data.BindingMode.OneWay,
					};
					// WinUI can keep a replacement binding from observing source changes unless the old binding is cleared first.
					presenter.ClearValue(property);
					presenter.SetBinding(property, binding);
					native.Content = "Before TitleView change";
					await AssertEventually(() => Equals("Before TitleView change", presenter.Content));

					control.TitleView = new Label { Text = "Other title" };
					Assert.Same(view, converter.Value);
					Assert.Same(binding, presenter.GetBindingExpression(property)?.ParentBinding);
					native.Content = "Updated native title";
					await AssertEventually(() => Equals("Updated native title", presenter.Content));
				}, MauiContext);
			});
		}

		sealed class TestTitleViewConverter : UI.Xaml.Data.IValueConverter
		{
			public object Value { get; private set; }
			public object Result { get; } = new UI.Xaml.Controls.Border();

			public object Convert(object value, Type targetType, object parameter, string language)
			{
				Value = value;
				return Result;
			}

			public object ConvertBack(object value, Type targetType, object parameter, string language) =>
				throw new NotSupportedException();
		}

		[Fact(DisplayName = "Toolbar Visible When Pushing To TabbedPage")]
		public async Task ToolbarVisibleWhenPushingToTabbedPage()
		{
			SetupBuilder();
			var navPage = new NavigationPage(new ContentPage()) { Title = "App Page" };

			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(navPage), async (handler) =>
			{
				// When the current active page is a TabbedPage then
				// we put to toolbar inside the PaneFooter so it's
				// to the right of the tabs

				await navPage.PushAsync(CreateBasicTabbedPage());
				var navView = GetMauiNavigationView(handler.MauiContext);
				var header = (WFrameworkElement)navView.PaneFooter;
				Assert.NotNull(header);
				Assert.True(header.ActualHeight > 0);
				Assert.True(header.ActualWidth > 0);
				await navPage.PopAsync();
				header = (WFrameworkElement)navView.Header;
				Assert.NotNull(header);
				Assert.True(header.ActualHeight > 0);
				Assert.True(header.ActualWidth > 0);
				await navPage.PushAsync(CreateBasicTabbedPage());
				header = (WFrameworkElement)navView.PaneFooter;
				Assert.NotNull(header);
				Assert.True(header.ActualHeight > 0);
				Assert.True(header.ActualWidth > 0);
			});
		}

		[Fact(DisplayName = "TabbedPage Disconnects")]
		public async Task TabbedViewHandlerDisconnects()
		{
			SetupBuilder();
			var tabbedPage = CreateBasicTabbedPage();

			await CreateHandlerAndAddToWindow<TabbedViewHandler>(tabbedPage, (handler) =>
			{
				// Validate that no exceptions are thrown
				((IElementHandler)handler).DisconnectHandler();
				return Task.CompletedTask;
			});
		}

		[Fact(DisplayName = "Swapping Root Window Content for New Tabbed Page")]
		public async Task SwapWindowContentForNewTabbedPage()
		{
			SetupBuilder();
			var window = new Window()
			{
				Page = CreateBasicTabbedPage()
			};

			await CreateHandlerAndAddToWindow<WindowHandlerStub>(window, async windowHandler =>
			{
				window.Page.Handler.DisconnectHandler();

				// Swap out main page 
				window.Page = CreateBasicTabbedPage();

				// wait for new handler to finish loading
				await ((IPlatformViewHandler)window.Page.Handler).PlatformView.OnLoadedAsync();
				var navView = GetMauiNavigationView(window.Page.Handler.MauiContext);

				// make sure root view is displaying as top tabs
				Assert.Equal(UI.Xaml.Controls.NavigationViewPaneDisplayMode.Top, navView.PaneDisplayMode);
			});
		}

		[Fact(DisplayName = "Tab Title")]
		public async Task TabTitle()
		{
			SetupBuilder();
			await CreateHandlerAndAddToWindow<TabbedViewHandler>(CreateBasicTabbedPage(), async handler =>
			{
				var navView = GetMauiNavigationView(handler.MauiContext);
				var navItem = GetNavigationViewItems(navView).ToList()[0];
				Assert.Equal("Page 1", navItem.Content);
				(handler.VirtualView as TabbedPage).Children[0].Title = "New Page Name";
				// The item only follows the title while it is loaded, and NavigationView can briefly unload it.
				await AssertEventually(() => Equals(navItem.Content, "New Page Name"),
					message: $"The tab title did not update. IsLoaded={navItem.IsLoaded}");
			});
		}

		[Fact(DisplayName = "Badge Properties Update NavigationView Item")]
		public async Task BadgePropertiesUpdateNavigationViewItem()
		{
			SetupBuilder();

			var firstPage = new ContentPage { Title = "First" };
			TabbedPage.SetBadgeText(firstPage, "New");
			var tabbedPage = new TabbedPage { Children = { firstPage } };

			await CreateHandlerAndAddToWindow<TabbedViewHandler>(tabbedPage, async handler =>
			{
				var navView = GetMauiNavigationView(handler.MauiContext);
				var item = Assert.Single((IEnumerable<NavigationViewItemViewModel>)navView.MenuItemsSource);
				var navItem = Assert.Single(GetNavigationViewItems(navView));
				var infoBadge = navItem.InfoBadge;
				Assert.NotNull(infoBadge);
				var defaultBackgroundColor = Assert.IsType<WSolidColorBrush>(infoBadge.Background).Color;
				var defaultForegroundColor = Assert.IsType<WSolidColorBrush>(infoBadge.Foreground).Color;
				Assert.NotEqual(Colors.Blue.ToWindowsColor(), defaultBackgroundColor);
				Assert.NotEqual(Colors.Yellow.ToWindowsColor(), defaultForegroundColor);

				TabbedPage.SetBadgeColor(firstPage, Colors.Blue);
				TabbedPage.SetBadgeTextColor(firstPage, Colors.Yellow);

				Assert.Equal("New", item.BadgeText);
				Assert.Equal(-1, item.BadgeValue);
				Assert.Equal(Colors.Blue.ToWindowsColor(), Assert.IsType<WSolidColorBrush>(item.BadgeBackground).Color);
				Assert.Equal(Colors.Yellow.ToWindowsColor(), Assert.IsType<WSolidColorBrush>(item.BadgeForeground).Color);
				await AssertEventually(() =>
					infoBadge.Background is WSolidColorBrush background &&
					infoBadge.Foreground is WSolidColorBrush foreground &&
					background.Color == Colors.Blue.ToWindowsColor() &&
					foreground.Color == Colors.Yellow.ToWindowsColor());

				TabbedPage.SetBadgeText(firstPage, "42");
				TabbedPage.SetBadgeColor(firstPage, null);
				TabbedPage.SetBadgeTextColor(firstPage, null);

				Assert.Equal("42", item.BadgeText);
				Assert.Equal(42, item.BadgeValue);
				Assert.Null(item.BadgeBackground);
				Assert.Null(item.BadgeForeground);
				await AssertEventually(() =>
					infoBadge.Background is WSolidColorBrush background &&
					infoBadge.Foreground is WSolidColorBrush foreground &&
					background.Color == defaultBackgroundColor &&
					foreground.Color == defaultForegroundColor);
			});
		}

		[Fact(DisplayName = "Adding and Removing Pages Propagates Correctly")]
		public async Task AddingAndRemovingPagesPropagatesCorrectly()
		{
			SetupBuilder();
			await CreateHandlerAndAddToWindow<TabbedViewHandler>(CreateBasicTabbedPage(), async handler =>
			{
				var navView = GetMauiNavigationView(handler.MauiContext);
				var items = GetNavigationViewItems(navView).ToList();
				Assert.Single(items);
				(handler.VirtualView as TabbedPage).Children.Add(new ContentPage());

				// Wait for the navitem to propagate
				await Task.Delay(100);
				items = GetNavigationViewItems(navView).ToList();
				Assert.Equal(2, items.Count);
				(handler.VirtualView as TabbedPage).Children.RemoveAt(1);

				// Wait for the navitem to propagate
				await Task.Delay(100);
				items = GetNavigationViewItems(navView).ToList();
				Assert.Single(items);
			});
		}

		[Fact(DisplayName = "Selected Item Changed Propagates to CurrentPage")]
		public async Task SelectedItemChangedPropagatesToCurrentPage()
		{
			SetupBuilder();

			var tabbedPage = CreateBasicTabbedPage();
			tabbedPage.Children.Add(new ContentPage());



			await CreateHandlerAndAddToWindow<TabbedViewHandler>(tabbedPage, handler =>
			{
				var navView = GetMauiNavigationView(handler.MauiContext);
				var secondItem = (navView.MenuItemsSource as IEnumerable<NavigationViewItemViewModel>).Skip(1).FirstOrDefault();
				navView.SelectedItem = secondItem;

				Assert.Equal(tabbedPage.CurrentPage, tabbedPage.Children[1]);
				return Task.CompletedTask;
			});
		}

		[Theory(DisplayName = "Issue 42447 - ItemsSource Tabs Display Content After Native Selection")]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(false, true)]
		[InlineData(true, true)]
		public async Task ItemsSourceTabsDisplayContentAfterNativeSelection(bool replaceItemsSource, bool cancelFirstNavigation)
		{
			SetupBuilder();

			var items = new[] { "One", "Two", "Three" };
			var tabbedPage = new TabbedPage
			{
				ItemTemplate = new DataTemplate(() =>
				{
					var label = new Label();
					label.SetBinding(Label.TextProperty, ".");
					var page = new ContentPage { Content = label };
					page.SetBinding(Page.TitleProperty, ".");
					return page;
				}),
				ItemsSource = items
			};

			await CreateHandlerAndAddToWindow<TabbedViewHandler>(tabbedPage, handler =>
			{
				var navView = GetMauiNavigationView(handler.MauiContext);
				var frame = Assert.IsType<WFrame>(handler.PlatformView);

				AssertCurrentPageContent(0);

				if (replaceItemsSource)
				{
					var originalPage = tabbedPage.CurrentPage;
					items = new[] { "Four", "Five", "Six" };
					tabbedPage.ItemsSource = items;

					Assert.NotSame(originalPage, tabbedPage.CurrentPage);
					AssertCurrentPageContent(0);
				}

				var navigationItems = ((IEnumerable<NavigationViewItemViewModel>)navView.MenuItemsSource).ToList();
				if (cancelFirstNavigation)
				{
					var retainedPage = Assert.IsType<WPage>(frame.Content);
					var retainedPresenter = Assert.IsType<WContentPresenter>(retainedPage.Content);
					var navigationCancelled = false;
					void CancelNavigation(object sender, UI.Xaml.Navigation.NavigatingCancelEventArgs args)
					{
						args.Cancel = true;
						navigationCancelled = true;
					}

					frame.Navigating += CancelNavigation;
					try
					{
						navView.SelectedItem = navigationItems[1];
					}
					finally
					{
						frame.Navigating -= CancelNavigation;
					}

					Assert.True(navigationCancelled);
					Assert.Same(retainedPage, frame.Content);
					Assert.Same(retainedPresenter, retainedPage.Content);
					AssertCurrentPageContent(1);
				}

				foreach (var index in new[] { 2, 1, 0, 2, 1, 0 })
				{
					var oldPage = Assert.IsType<WPage>(frame.Content);
					var oldPresenter = Assert.IsType<WContentPresenter>(oldPage.Content);

					// Select through WinUI so CurrentPage is updated by the native selection callback.
					navView.SelectedItem = navigationItems[index];

					AssertCurrentPageContent(index);
					Assert.NotSame(oldPage, frame.Content);
					Assert.Null(oldPresenter.Content);
				}

				return Task.CompletedTask;

				void AssertCurrentPageContent(int index)
				{
					var expectedPage = tabbedPage.Children[index];
					Assert.Same(expectedPage, tabbedPage.CurrentPage);
					Assert.Equal(items[index], tabbedPage.SelectedItem);

					var platformPage = Assert.IsType<WPage>(frame.Content);
					var presenter = Assert.IsType<WContentPresenter>(platformPage.Content);
					Assert.NotNull(expectedPage.Handler);
					Assert.Same(expectedPage.ToPlatform(handler.MauiContext), presenter.Content);
				}
			});
		}

		MauiNavigationView GetMauiNavigationView(TabbedPage tabbedPage)
		{
			return (tabbedPage.Handler as IPlatformViewHandler)
				.PlatformView
				.GetParentOfType<MauiNavigationView>();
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
					GetMauiNavigationView(tabbedPage),
					tabText, iconColor, tabbedPage.FindMauiContext());
			}
			else
			{
				await AssertionExtensions.AssertTabItemIconDoesNotContainColor(
					GetMauiNavigationView(tabbedPage),
					tabText, iconColor, tabbedPage.FindMauiContext());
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
					GetMauiNavigationView(tabbedPage),
					tabText, iconColor, tabbedPage.FindMauiContext());
			}
			else
			{
				await AssertionExtensions.AssertTabItemTextDoesNotContainColor(
					GetMauiNavigationView(tabbedPage),
					tabText, iconColor, tabbedPage.FindMauiContext());
			}
		}

		[Fact(DisplayName = "Issue 32824 - Tab Switch Clears Old Content To Prevent Crash")]
		public async Task TabSwitchClearsOldContentToPreventCrash()
		{
			// https://github.com/dotnet/maui/issues/32824
			// When switching tabs, the old ContentPresenter.Content must be cleared
			// before navigation to prevent "Element is already the child of another element" crash.
			SetupBuilder();

			var page1 = new ContentPage { Title = "Tab 1", Content = new Label { Text = "Page 1" } };
			var page2 = new ContentPage { Title = "Tab 2", Content = new Label { Text = "Page 2" } };
			var tabbedPage = new TabbedPage { Children = { page1, page2 } };

			await CreateHandlerAndAddToWindow<TabbedViewHandler>(tabbedPage, handler =>
			{
				var frame = typeof(TabbedPage)
					.GetField("_navigationFrame", BindingFlags.NonPublic | BindingFlags.Instance)
					?.GetValue(tabbedPage) as WFrame;

				Assert.NotNull(frame);

				var oldPresenter = (frame.Content as WPage)?.Content as WContentPresenter;
				Assert.NotNull(oldPresenter);
				Assert.NotNull(oldPresenter.Content);

				// Switch tabs - oldPresenter.Content should be cleared before navigation
				tabbedPage.CurrentPage = page2;

				//old presenter content must be null to prevent crash
				Assert.Null(oldPresenter.Content);

				return Task.CompletedTask;
			});
		}

		[Fact(DisplayName = "Issue 26214 - Nested TabbedPage Back Navigation Keeps Tabs Intact")]
		public async Task NestedTabbedPageBackNavigationKeepsTabsIntact()
		{
			// https://github.com/dotnet/maui/issues/26214
			// TabbedPages pushed onto a NavigationPage share the same root NavigationView.
			// Popping back after switching tabs must not let the hidden TabbedPage steal
			// the visible page's selection, and the tab bar must show the revealed page's tabs.
			SetupBuilder();

			var mainTabbedPage = CreateBasicTabbedPage(pages: new[]
			{
				new ContentPage() { Title = "Home Tab 1" },
				new ContentPage() { Title = "Home Tab 2" }
			});
			var productTabbedPage = CreateBasicTabbedPage(pages: new[]
			{
				new ContentPage() { Title = "Product Tab 1" },
				new ContentPage() { Title = "Product Tab 2" }
			});
			var navPage = new NavigationPage(mainTabbedPage);

			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(navPage), async (handler) =>
			{
				var navView = GetMauiNavigationView(handler.MauiContext);

				await navPage.PushAsync(productTabbedPage);
				productTabbedPage.CurrentPage = productTabbedPage.Children[1];
				await navPage.PopAsync();

				// The popped page must not have adopted the revealed page's tab
				Assert.Equal(productTabbedPage.Children[1], productTabbedPage.CurrentPage);
				Assert.DoesNotContain(mainTabbedPage.Children[0], productTabbedPage.Children);

				// The shared tab bar must be showing this page's tabs with its selection restored
				var items = (navView.MenuItemsSource as IEnumerable<NavigationViewItemViewModel>).ToList();
				Assert.Equal(mainTabbedPage.Children.Count, items.Count);
				Assert.All(items, item => Assert.Contains(item.Data, mainTabbedPage.Children));
				Assert.Equal(mainTabbedPage.CurrentPage, (navView.SelectedItem as NavigationViewItemViewModel)?.Data);
			});
		}

		[Fact(DisplayName = "Issue 26214 - ContentPage Push Pop Keeps TabbedPage Intact")]
		public async Task ContentPagePushPopKeepsTabbedPageIntact()
		{
			// A ContentPage pushed over a TabbedPage must not disturb the shared tab bar:
			// popping back restores this page's tabs and selection.
			SetupBuilder();

			var mainTabbedPage = CreateBasicTabbedPage(pages: new[]
			{
				new ContentPage() { Title = "Home Tab 1" },
				new ContentPage() { Title = "Home Tab 2" }
			});
			var navPage = new NavigationPage(mainTabbedPage);

			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(navPage), async (handler) =>
			{
				var navView = GetMauiNavigationView(handler.MauiContext);

				await navPage.PushAsync(new ContentPage() { Title = "Overlay" });
				mainTabbedPage.CurrentPage = mainTabbedPage.Children[1];
				await navPage.PopAsync();

				var items = (navView.MenuItemsSource as IEnumerable<NavigationViewItemViewModel>).ToList();
				Assert.Equal(mainTabbedPage.Children.Count, items.Count);
				Assert.All(items, item => Assert.Contains(item.Data, mainTabbedPage.Children));
				Assert.Equal(mainTabbedPage.CurrentPage, (navView.SelectedItem as NavigationViewItemViewModel)?.Data);
			});
		}

		[Fact(DisplayName = "Issue 26214 - Revealed TabbedPage Switches Tabs After Pop")]
		public async Task RevealedTabbedPageSwitchesTabsAfterPop()
		{
			// After popping back, the revealed TabbedPage must be fully interactive and
			// the popped page must not observe its tab switches.
			SetupBuilder();

			var mainTabbedPage = CreateBasicTabbedPage(pages: new[]
			{
				new ContentPage() { Title = "Home Tab 1" },
				new ContentPage() { Title = "Home Tab 2" }
			});
			var productTabbedPage = CreateBasicTabbedPage(pages: new[]
			{
				new ContentPage() { Title = "Product Tab 1" },
				new ContentPage() { Title = "Product Tab 2" }
			});
			var navPage = new NavigationPage(mainTabbedPage);

			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(navPage), async (handler) =>
			{
				var navView = GetMauiNavigationView(handler.MauiContext);

				await navPage.PushAsync(productTabbedPage);
				productTabbedPage.CurrentPage = productTabbedPage.Children[1];
				await navPage.PopAsync();

				mainTabbedPage.CurrentPage = mainTabbedPage.Children[1];

				Assert.Equal(mainTabbedPage.Children[1], mainTabbedPage.CurrentPage);
				Assert.Equal(mainTabbedPage.Children[1], (navView.SelectedItem as NavigationViewItemViewModel)?.Data);
				Assert.Equal(productTabbedPage.Children[1], productTabbedPage.CurrentPage);
			});
		}

		[Fact(DisplayName = "Issue 26214 - Empty TabbedPage Pops Cleanly")]
		public async Task EmptyTabbedPagePopsCleanly()
		{
			// A TabbedPage with no children owns no tab items, so its teardown must
			// neither throw nor leave another page's tabs behind.
			SetupBuilder();

			var mainTabbedPage = new TabbedPage();
			var productTabbedPage = CreateBasicTabbedPage(pages: new[]
			{
				new ContentPage() { Title = "Product Tab 1" },
				new ContentPage() { Title = "Product Tab 2" }
			});
			var navPage = new NavigationPage(mainTabbedPage);

			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(navPage), async (handler) =>
			{
				var navView = GetMauiNavigationView(handler.MauiContext);

				await navPage.PushAsync(productTabbedPage);
				productTabbedPage.CurrentPage = productTabbedPage.Children[1];
				await navPage.PopAsync();

				var items = (navView.MenuItemsSource as IEnumerable<NavigationViewItemViewModel>).ToList();
				Assert.Empty(items);
				Assert.Null(navView.SelectedItem);
			});
		}

		[Fact(DisplayName = "Issue 26214 - Disconnect Then Pop Restores Tabs")]
		public async Task DisconnectThenPopRestoresTabs()
		{
			// If the pushed page's handler is torn down before the pop (order
			// variation), the pop's Appearing pass must still restore this page's tabs.
			SetupBuilder();

			var mainTabbedPage = CreateBasicTabbedPage(pages: new[]
			{
				new ContentPage() { Title = "Home Tab 1" },
				new ContentPage() { Title = "Home Tab 2" }
			});
			var productTabbedPage = CreateBasicTabbedPage(pages: new[]
			{
				new ContentPage() { Title = "Product Tab 1" },
				new ContentPage() { Title = "Product Tab 2" }
			});
			var navPage = new NavigationPage(mainTabbedPage);

			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(navPage), async (handler) =>
			{
				var navView = GetMauiNavigationView(handler.MauiContext);

				await navPage.PushAsync(productTabbedPage);
				productTabbedPage.CurrentPage = productTabbedPage.Children[1];

				((IElementHandler)productTabbedPage.Handler).DisconnectHandler();
				Assert.Null(navView.SelectedItem);

				await navPage.PopAsync();

				var items = (navView.MenuItemsSource as IEnumerable<NavigationViewItemViewModel>).ToList();
				Assert.Equal(mainTabbedPage.Children.Count, items.Count);
				Assert.All(items, item => Assert.Contains(item.Data, mainTabbedPage.Children));
				Assert.Equal(mainTabbedPage.CurrentPage, (navView.SelectedItem as NavigationViewItemViewModel)?.Data);
			});
		}
	}
}
