using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Reflection;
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
					await AssertionExtensions.AssertEventually(() => item.InfoBadge.Value == 7);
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
					Assert.Equal(7, item.InfoBadge.Value);
					Assert.Equal(UI.Xaml.Visibility.Visible, item.InfoBadge.Visibility);
					Assert.Same(badgeBackground, item.InfoBadge.Background);
					Assert.Same(badgeForeground, item.InfoBadge.Foreground);
					model.BadgeBackground = null;
					model.BadgeForeground = null;
					Assert.Same(UI.Xaml.DependencyProperty.UnsetValue,
						item.InfoBadge.ReadLocalValue(UI.Xaml.Controls.Control.BackgroundProperty));
					Assert.Same(UI.Xaml.DependencyProperty.UnsetValue,
						item.InfoBadge.ReadLocalValue(UI.Xaml.Controls.Control.ForegroundProperty));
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
			var button = new Button { Text = "Title view host" };
			await CreateHandlerAndAddToWindow<ButtonHandler>(button, async handler =>
			{
				var control = new Controls.Platform.PageControl();
				handler.PlatformView.Content = control;
				await control.OnLoadedAsync();
				control.ApplyTemplate();

				var presenter = Assert.IsType<WContentPresenter>(control.GetDescendantByName<WContentPresenter>("TitleViewContent"));
				Assert.IsAssignableFrom<UI.Xaml.Data.IValueConverter>(presenter.Tag);

				var converter = new TestTitleViewConverter();
				presenter.Tag = converter;
				var view = new Label { Text = "Title" };
				control.TitleView = view;
				Assert.Same(view, converter.Value);
				Assert.Same(converter.Result, presenter.Content);

				var native = new UI.Xaml.Controls.ContentControl { Content = "Native title" };
				presenter.SetBinding(WContentPresenter.ContentProperty, new UI.Xaml.Data.Binding
				{
					Source = native,
					Path = new UI.Xaml.PropertyPath(nameof(native.Content))
				});
				control.TitleView = new Label { Text = "Other title" };
				Assert.Same(view, converter.Value);
				Assert.NotNull(presenter.GetBindingExpression(WContentPresenter.ContentProperty));
				native.Content = "Updated native title";
				Assert.Equal("Updated native title", presenter.Content);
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
			await CreateHandlerAndAddToWindow<TabbedViewHandler>(CreateBasicTabbedPage(), handler =>
			{
				var navView = GetMauiNavigationView(handler.MauiContext);
				var navItem = GetNavigationViewItems(navView).ToList()[0];
				Assert.Equal("Page 1", navItem.Content);
				(handler.VirtualView as TabbedPage).Children[0].Title = "New Page Name";
				Assert.Equal("New Page Name", navItem.Content);
				return Task.CompletedTask;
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
