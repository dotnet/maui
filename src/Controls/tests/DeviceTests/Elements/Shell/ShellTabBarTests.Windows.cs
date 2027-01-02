using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Handlers;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Automation.Provider;
using Xunit;
using static Microsoft.Maui.DeviceTests.AssertHelpers;
using NativeAutomationProperties = Microsoft.UI.Xaml.Automation.AutomationProperties;
using NavigationView = Microsoft.UI.Xaml.Controls.NavigationView;
using WButton = Microsoft.UI.Xaml.Controls.Button;
using WFrameworkElement = Microsoft.UI.Xaml.FrameworkElement;
using WNavigationViewItem = Microsoft.UI.Xaml.Controls.NavigationViewItem;
using WVisualTreeHelper = Microsoft.UI.Xaml.Media.VisualTreeHelper;


namespace Microsoft.Maui.DeviceTests
{
	[Category(TestCategory.Shell)]
	public partial class ShellTests
	{
		[Fact]
		public Task TabSelectionBeforeLoadedIsPreserved() => InvokeOnMainThreadAsync(async () =>
		{
			SetupBuilder();
			var model = new NavigationViewItemViewModel { Content = "Selected tab", IsEnabled = true };
			var template = (UI.Xaml.DataTemplate)UI.Xaml.Application.Current.Resources["TabBarNavigationViewMenuItem"];
			var item = Assert.IsType<WNavigationViewItem>(template.LoadContent());
			item.DataContext = model;

			Assert.False(item.IsLoaded);
			item.IsSelected = true;

			var host = new UI.Xaml.Controls.Grid { Children = { item } };
			await host.AttachAndRun(async () =>
			{
				await AssertEventually(() => item.IsLoaded);
				Assert.True(item.IsSelected);
				Assert.True(model.IsSelected);

				model.IsSelected = false;
				Assert.False(item.IsSelected);
				item.IsSelected = true;
				Assert.True(model.IsSelected);

				host.Children.Clear();
				await AssertEventually(() => !item.IsLoaded);
				var previousSelection = model.IsSelected;
				var nextModel = new NavigationViewItemViewModel { IsEnabled = true };
				item.DataContext = nextModel;
				host.Children.Add(item);
				await AssertEventually(() => item.IsLoaded);
				Assert.False(item.IsSelected);
				Assert.False(nextModel.IsSelected);
				Assert.Equal(previousSelection, model.IsSelected);
			}, MauiContext);
		});

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task StockTabSelectionPreservesNativeSelectionBinding(bool bindBeforeLoaded) => InvokeOnMainThreadAsync(async () =>
		{
			SetupBuilder();
			var template = (UI.Xaml.DataTemplate)UI.Xaml.Application.Current.Resources["TabBarNavigationViewMenuItem"];
			var item = Assert.IsType<WNavigationViewItem>(template.LoadContent());
			var model = new NavigationViewItemViewModel { IsEnabled = true, Content = "Tab" };
			item.DataContext = model;
			var source = new WButton { IsEnabled = true };
			var property = WNavigationViewItem.IsSelectedProperty;
			var binding = new UI.Xaml.Data.Binding
			{
				Source = source,
				Path = new UI.Xaml.PropertyPath(nameof(WButton.IsEnabled)),
				Mode = UI.Xaml.Data.BindingMode.OneWay
			};
			if (bindBeforeLoaded)
				item.SetBinding(property, binding);

			await item.AttachAndRun(async () =>
			{
				await AssertEventually(() => Equals(item.Content, model.Content));
				if (!bindBeforeLoaded)
					item.SetBinding(property, binding);

				await AssertEventually(() => item.IsSelected);
				Assert.False(model.IsSelected);

				item.DataContext = null;
				Assert.Same(source, item.GetBindingExpression(property)?.ParentBinding.Source);
				Assert.True(item.IsSelected);

				item.DataContext = model;
				Assert.Same(source, item.GetBindingExpression(property)?.ParentBinding.Source);
				Assert.True(item.IsSelected);

				source.IsEnabled = false;
				await AssertEventually(() => !item.IsSelected);
				model.IsSelected = true;
				Assert.False(item.IsSelected);
				source.IsEnabled = true;
				await AssertEventually(() => item.IsSelected);
			}, MauiContext);
		});

		[Fact]
		public Task StockTabSelectionPreservesLiteralSelection() => InvokeOnMainThreadAsync(async () =>
		{
			SetupBuilder();
			var template = (UI.Xaml.DataTemplate)UI.Xaml.Application.Current.Resources["TabBarNavigationViewMenuItem"];
			var item = Assert.IsType<WNavigationViewItem>(template.LoadContent());
			var model = new NavigationViewItemViewModel { Content = "Tab", IsEnabled = true };
			item.DataContext = model;
			await item.AttachAndRun(async () =>
			{
				await AssertEventually(() => Equals(item.Content, model.Content));
				var property = WNavigationViewItem.IsSelectedProperty;
				item.ClearValue(property);
				item.IsSelected = true;
				item.DataContext = null;
				Assert.True(item.IsSelected);
				item.DataContext = new NavigationViewItemViewModel { IsEnabled = true };
				Assert.True(item.IsSelected);
				Assert.Null(item.GetBindingExpression(property));
			}, MauiContext);
		});

		[Fact]
		public Task StockTabSelectionPreservesNativeBackgroundBinding() => InvokeOnMainThreadAsync(async () =>
		{
			SetupBuilder();
			var template = (UI.Xaml.DataTemplate)UI.Xaml.Application.Current.Resources["TabBarNavigationViewMenuItem"];
			var item = Assert.IsType<WNavigationViewItem>(template.LoadContent());
			var model = new NavigationViewItemViewModel
			{
				IsEnabled = true,
				SelectedBackground = new UI.Xaml.Media.SolidColorBrush(UI.Colors.Blue),
				UnselectedBackground = new UI.Xaml.Media.SolidColorBrush(UI.Colors.Transparent)
			};
			item.DataContext = model;
			await item.AttachAndRun(async () =>
			{
				await AssertEventually(() => ReferenceEquals(item.Background, model.UnselectedBackground));
				var brand = new UI.Xaml.Media.SolidColorBrush(UI.Colors.Red);
				var source = new UI.Xaml.Controls.Border { Background = brand };
				var property = WNavigationViewItem.BackgroundProperty;
				item.SetBinding(property, new UI.Xaml.Data.Binding
				{
					Source = source,
					Path = new UI.Xaml.PropertyPath(nameof(source.Background)),
					Mode = UI.Xaml.Data.BindingMode.OneWay
				});
				await AssertEventually(() => ReferenceEquals(item.Background, brand));

				item.IsSelected = true;
				Assert.True(model.IsSelected);
				Assert.Same(brand, item.Background);
				item.IsSelected = false;
				Assert.False(model.IsSelected);
				Assert.NotNull(item.GetBindingExpression(property));
				Assert.Same(brand, item.Background);

				item.DataContext = null;
				Assert.NotNull(item.GetBindingExpression(property));
				Assert.Same(brand, item.Background);

				var updatedBrand = new UI.Xaml.Media.SolidColorBrush(UI.Colors.Green);
				source.Background = updatedBrand;
				await AssertEventually(() => ReferenceEquals(item.Background, updatedBrand));
			}, MauiContext);
		});

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task StockTabRefreshReconcilesReentrantDataContextChanges(bool replaceContext) => InvokeOnMainThreadAsync(async () =>
		{
			SetupBuilder();
			var template = (UI.Xaml.DataTemplate)UI.Xaml.Application.Current.Resources["TabBarNavigationViewMenuItem"];
			var item = Assert.IsType<WNavigationViewItem>(template.LoadContent());
			item.DataContext = new NavigationViewItemViewModel { Content = "Initial tab" };
			await item.AttachAndRun(async () =>
			{
				await AssertEventually(() => Equals(item.Content, "Initial tab"));
				var intermediate = new NavigationViewItemViewModel
				{
					AutomationId = "Intermediate",
					Content = "Intermediate tab",
					Icon = new UI.Xaml.Controls.SymbolIcon()
				};
				var replacement = replaceContext ? new NavigationViewItemViewModel
				{
					AutomationId = "Final",
					Content = "Final tab",
					Icon = new UI.Xaml.Controls.SymbolIcon()
				} : null;
				var property = WNavigationViewItem.ContentProperty;
				bool reentered = false;
				long token = item.RegisterPropertyChangedCallback(property, (_, _) =>
				{
					if (Equals(item.Content, intermediate.Content))
					{
						reentered = true;
						item.DataContext = replacement;
					}
				});
				try
				{
					item.DataContext = intermediate;
					Assert.True(reentered);
					Assert.Same(replacement, item.DataContext);
					Assert.Equal(replacement?.Content, item.Content);
					Assert.Same(replacement?.Icon, item.Icon);
					Assert.Equal(replacement?.AutomationId ?? string.Empty, NativeAutomationProperties.GetAutomationId(item));
				}
				finally
				{
					item.UnregisterPropertyChangedCallback(property, token);
				}
			}, MauiContext);
		});

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task ClearingStockTabModelRestoresStyleBackground(bool clearWhileUnloaded) => InvokeOnMainThreadAsync(async () =>
		{
			SetupBuilder();
			var template = (UI.Xaml.DataTemplate)UI.Xaml.Application.Current.Resources["TabBarNavigationViewMenuItem"];
			var item = Assert.IsAssignableFrom<WNavigationViewItem>(template.LoadContent());
			var styleBrush = new UI.Xaml.Media.SolidColorBrush(UI.Colors.Green);
			var modelBrush = new UI.Xaml.Media.SolidColorBrush(UI.Colors.Blue);
			var property = WNavigationViewItem.BackgroundProperty;
			var style = new UI.Xaml.Style(typeof(WNavigationViewItem));
			style.Setters.Add(new UI.Xaml.Setter(property, styleBrush));
			style.Setters.Add(new UI.Xaml.Setter(WNavigationViewItem.FontSizeProperty, 24d));
			var host = new UI.Xaml.Controls.Grid { Resources = { [typeof(WNavigationViewItem)] = style }, Children = { item } };
			await host.AttachAndRun(async () =>
			{
				bool HasBackground(UI.Xaml.Media.SolidColorBrush expected) =>
					item.Background is UI.Xaml.Media.SolidColorBrush brush && brush.Color == expected.Color;

				await AssertEventually(() => HasBackground(styleBrush), message: "The isolated tab did not acquire its style background.");
				Assert.Equal(24d, item.FontSize);
				var model = new NavigationViewItemViewModel
				{
					IsEnabled = true,
					SelectedBackground = modelBrush,
					UnselectedBackground = modelBrush
				};
				item.DataContext = model;
				await AssertEventually(() => HasBackground(modelBrush), message: "The tab did not acquire its model background.");

				if (clearWhileUnloaded)
					await ChangeAttachmentAsync(attach: false);

				item.DataContext = null;

				if (clearWhileUnloaded)
					await ChangeAttachmentAsync(attach: true);

				Assert.Null(item.GetBindingExpression(property));
				Assert.True(HasBackground(styleBrush));

				item.DataContext = model;
				await AssertEventually(() => HasBackground(modelBrush), message: "The reloaded tab did not reacquire its model background.");

				async Task ChangeAttachmentAsync(bool attach)
				{
					var changed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
					void OnChanged(object sender, UI.Xaml.RoutedEventArgs args) => changed.TrySetResult();

					if (attach)
						item.Loaded += OnChanged;
					else
						item.Unloaded += OnChanged;

					try
					{
						if (attach)
							host.Children.Add(item);
						else
							host.Children.Remove(item);
						await changed.Task.WaitAsync(TimeSpan.FromSeconds(5));
					}
					finally
					{
						if (attach)
							item.Loaded -= OnChanged;
						else
							item.Unloaded -= OnChanged;
					}
				}
			}, MauiContext);
		});

		[Fact]
		public Task StockTabSelectionPreservesLiteralBackground() => InvokeOnMainThreadAsync(async () =>
		{
			SetupBuilder();
			var template = (UI.Xaml.DataTemplate)UI.Xaml.Application.Current.Resources["TabBarNavigationViewMenuItem"];
			var item = Assert.IsType<WNavigationViewItem>(template.LoadContent());
			var brand = new UI.Xaml.Media.SolidColorBrush(UI.Colors.Red);
			item.DataContext = new NavigationViewItemViewModel
			{
				IsEnabled = true,
				SelectedBackground = new UI.Xaml.Media.SolidColorBrush(UI.Colors.Blue),
				UnselectedBackground = brand
			};
			await item.AttachAndRun(async () =>
			{
				await AssertEventually(() => ReferenceEquals(item.Background, brand));
				item.ClearValue(WNavigationViewItem.BackgroundProperty);
				item.Background = brand;
				item.IsSelected = true;
				Assert.Same(brand, item.Background);
				item.DataContext = null;
				Assert.Same(brand, item.Background);
			}, MauiContext);
		});

		[Fact]
		public Task StockTabKeepsNativeIconAndAccessibilityBindings() => InvokeOnMainThreadAsync(async () =>
		{
			SetupBuilder();
			var template = (UI.Xaml.DataTemplate)UI.Xaml.Application.Current.Resources["TabBarNavigationViewMenuItem"];
			var item = Assert.IsType<WNavigationViewItem>(template.LoadContent());
			var model = new NavigationViewItemViewModel { IsEnabled = true, Icon = new UI.Xaml.Controls.SymbolIcon() };
			item.DataContext = model;
			var host = new UI.Xaml.Controls.Grid { Children = { item } };
			await host.AttachAndRun(async () =>
			{
				await AssertEventually(() => ReferenceEquals(item.Icon, model.Icon));
				var brandIcon = new UI.Xaml.Controls.SymbolIcon();
				var source = new UI.Xaml.Controls.ContentControl { Tag = brandIcon, Content = AccessibilityView.Raw };
				item.SetBinding(WNavigationViewItem.IconProperty, new UI.Xaml.Data.Binding
				{
					Source = source,
					Path = new UI.Xaml.PropertyPath(nameof(source.Tag))
				});
				item.SetBinding(NativeAutomationProperties.AccessibilityViewProperty, new UI.Xaml.Data.Binding
				{
					Source = source,
					Path = new UI.Xaml.PropertyPath(nameof(source.Content))
				});
				await AssertEventually(() => ReferenceEquals(item.Icon, brandIcon) &&
					NativeAutomationProperties.GetAccessibilityView(item) == AccessibilityView.Raw);

				model.Icon = new UI.Xaml.Controls.SymbolIcon();
				model.AccessibilityView = AccessibilityView.Control;
				Assert.Same(brandIcon, item.Icon);
				Assert.Equal(AccessibilityView.Raw, NativeAutomationProperties.GetAccessibilityView(item));

				host.Children.Clear();
				await AssertEventually(() => !item.IsLoaded);
				host.Children.Add(item);
				await AssertEventually(() => item.IsLoaded);
				Assert.Same(brandIcon, item.Icon);

				item.DataContext = null;
				Assert.NotNull(item.GetBindingExpression(WNavigationViewItem.IconProperty));
				Assert.NotNull(item.GetBindingExpression(NativeAutomationProperties.AccessibilityViewProperty));
				item.DataContext = new NavigationViewItemViewModel { IsEnabled = true };
				Assert.Same(brandIcon, item.Icon);
				Assert.Equal(AccessibilityView.Raw, NativeAutomationProperties.GetAccessibilityView(item));

				var updatedIcon = new UI.Xaml.Controls.SymbolIcon();
				source.Tag = updatedIcon;
				source.Content = AccessibilityView.Control;
				await AssertEventually(() => ReferenceEquals(item.Icon, updatedIcon) &&
					NativeAutomationProperties.GetAccessibilityView(item) == AccessibilityView.Control);
			}, MauiContext);
		});

		[Fact]
		public Task StockTabUpdatesPreserveNativeIconLiteral() => InvokeOnMainThreadAsync(async () =>
		{
			SetupBuilder();
			var template = (UI.Xaml.DataTemplate)UI.Xaml.Application.Current.Resources["TabBarNavigationViewMenuItem"];
			var item = Assert.IsType<WNavigationViewItem>(template.LoadContent());
			var model = new NavigationViewItemViewModel { Icon = new UI.Xaml.Controls.SymbolIcon() };
			item.DataContext = model;
			await item.AttachAndRun(async () =>
			{
				await AssertEventually(() => ReferenceEquals(item.Icon, model.Icon));
				model.Icon = null;
				await AssertEventually(() => item.Icon is null);
				model.Icon = new UI.Xaml.Controls.SymbolIcon();
				await AssertEventually(() => ReferenceEquals(item.Icon, model.Icon));

				var brandIcon = new UI.Xaml.Controls.SymbolIcon();
				item.ClearValue(WNavigationViewItem.IconProperty);
				item.Icon = brandIcon;
				model.Icon = new UI.Xaml.Controls.SymbolIcon();
				Assert.Same(brandIcon, item.Icon);

				item.DataContext = null;
				Assert.Same(brandIcon, item.Icon);
			}, MauiContext);
		});

		[Fact]
		public Task StockTabReloadPreservesNativeAutomationIdBinding() => InvokeOnMainThreadAsync(async () =>
		{
			SetupBuilder();
			var template = (UI.Xaml.DataTemplate)UI.Xaml.Application.Current.Resources["TabBarNavigationViewMenuItem"];
			var item = Assert.IsType<WNavigationViewItem>(template.LoadContent());
			var model = new NavigationViewItemViewModel { AutomationId = "Model id" };
			item.DataContext = model;
			var host = new UI.Xaml.Controls.Grid { Children = { item } };
			await host.AttachAndRun(async () =>
			{
				await AssertEventually(() => NativeAutomationProperties.GetAutomationId(item) == "Model id");
				var source = new UI.Xaml.Controls.TextBlock { Text = "App id" };
				item.SetBinding(NativeAutomationProperties.AutomationIdProperty, new UI.Xaml.Data.Binding
				{
					Source = source,
					Path = new UI.Xaml.PropertyPath(nameof(source.Text))
				});
				await AssertEventually(() => NativeAutomationProperties.GetAutomationId(item) == "App id");

				host.Children.Clear();
				await AssertEventually(() => !item.IsLoaded);
				model.AutomationId = "New model id";
				host.Children.Add(item);
				await AssertEventually(() => item.IsLoaded);
				Assert.Equal("App id", NativeAutomationProperties.GetAutomationId(item));

				item.DataContext = null;
				source.Text = "New app id";
				await AssertEventually(() => NativeAutomationProperties.GetAutomationId(item) == "New app id");

				item.ClearValue(NativeAutomationProperties.AutomationIdProperty);
				NativeAutomationProperties.SetAutomationId(item, "Literal id");
				item.DataContext = model;
				Assert.Equal("Literal id", NativeAutomationProperties.GetAutomationId(item));
				item.DataContext = null;
				Assert.Equal("Literal id", NativeAutomationProperties.GetAutomationId(item));
			}, MauiContext);
		});

		[Theory]
		[InlineData("TabBarNavigationViewMenuItem")]
		[InlineData("ShellFlyoutBaseShellItemTemplate")]
		public Task StockTabReloadPreservesNativeMenuItemsSourceBinding(string templateKey) => InvokeOnMainThreadAsync(async () =>
		{
			SetupBuilder();
			var template = (UI.Xaml.DataTemplate)UI.Xaml.Application.Current.Resources[templateKey];
			var item = Assert.IsAssignableFrom<WNavigationViewItem>(template.LoadContent());
			var flyoutItem = templateKey == "ShellFlyoutBaseShellItemTemplate" ? new FlyoutItem() : null;
			var model = new NavigationViewItemViewModel
			{
				Data = flyoutItem,
				MenuItemsSource = new() { new NavigationViewItemViewModel() }
			};
			item.DataContext = model;
			var host = new UI.Xaml.Controls.Grid { Children = { item } };
			await host.AttachAndRun(async () =>
			{
				await AssertEventually(() => ReferenceEquals(item.MenuItemsSource, model.MenuItemsSource));
				var submenu = new[] { "App submenu" };
				var source = new UI.Xaml.Controls.Border { Tag = submenu };
				item.SetBinding(WNavigationViewItem.MenuItemsSourceProperty, new UI.Xaml.Data.Binding
				{
					Source = source,
					Path = new UI.Xaml.PropertyPath(nameof(source.Tag))
				});
				await AssertEventually(() => ReferenceEquals(item.MenuItemsSource, submenu));

				host.Children.Clear();
				await AssertEventually(() => !item.IsLoaded);
				host.Children.Add(item);
				await AssertEventually(() => item.IsLoaded);
				Assert.Same(submenu, item.MenuItemsSource);

				item.DataContext = null;
				var replacement = new[] { "Replacement submenu" };
				source.Tag = replacement;
				await AssertEventually(() => ReferenceEquals(item.MenuItemsSource, replacement));

				item.ClearValue(WNavigationViewItem.MenuItemsSourceProperty);
				item.MenuItemsSource = submenu;
				item.DataContext = model;
				Assert.Same(submenu, item.MenuItemsSource);
			}, MauiContext);

			// The navigation view model holds Data weakly.
			GC.KeepAlive(flyoutItem);
		});

		[Fact]
		public Task StockTabUpdatesPreserveNativeContentBinding() => InvokeOnMainThreadAsync(async () =>
		{
			SetupBuilder();
			var template = (UI.Xaml.DataTemplate)UI.Xaml.Application.Current.Resources["TabBarNavigationViewMenuItem"];
			var item = Assert.IsType<WNavigationViewItem>(template.LoadContent());
			var model = new NavigationViewItemViewModel { Content = "Initial tab", IsEnabled = true };
			item.DataContext = model;
			await item.AttachAndRun(async () =>
			{
				await AssertEventually(() => Equals(item.Content, "Initial tab"));
				var source = new UI.Xaml.Controls.TextBlock { Text = "Brand tab" };
				var property = WNavigationViewItem.ContentProperty;
				item.SetBinding(property, new UI.Xaml.Data.Binding
				{
					Source = source,
					Path = new UI.Xaml.PropertyPath(nameof(source.Text)),
					Mode = UI.Xaml.Data.BindingMode.OneWay
				});
				await AssertEventually(() => Equals(item.Content, "Brand tab"));

				model.Content = "Renamed tab";
				Assert.NotNull(item.GetBindingExpression(property));
				Assert.Equal("Brand tab", item.Content);

				item.DataContext = null;
				Assert.NotNull(item.GetBindingExpression(property));
				Assert.Equal("Brand tab", item.Content);

				source.Text = "Updated brand tab";
				await AssertEventually(() => Equals(item.Content, "Updated brand tab"));
			}, MauiContext);
		});

		[Fact]
		public Task StockTabUpdatesPreserveNativeValuesAndEnabledBinding() => InvokeOnMainThreadAsync(async () =>
		{
			SetupBuilder();
			var template = (UI.Xaml.DataTemplate)UI.Xaml.Application.Current.Resources["TabBarNavigationViewMenuItem"];
			var item = Assert.IsType<WNavigationViewItem>(template.LoadContent());
			var badge = Assert.IsType<UI.Xaml.Controls.InfoBadge>(item.InfoBadge);
			var modelBrush = new UI.Xaml.Media.SolidColorBrush(UI.Colors.Blue);
			var model = new NavigationViewItemViewModel
			{
				Content = "Initial tab",
				IsEnabled = true,
				AccessibilityView = AccessibilityView.Control,
				BadgeText = "1",
				BadgeBackground = modelBrush,
				BadgeForeground = modelBrush
			};
			item.DataContext = model;
			await item.AttachAndRun(async () =>
			{
				await AssertEventually(() => Equals(item.Content, "Initial tab") && item.IsEnabled &&
					NativeAutomationProperties.GetAccessibilityView(item) == AccessibilityView.Control &&
					ReferenceEquals(badge.Background, modelBrush) && ReferenceEquals(badge.Foreground, modelBrush));

				item.ClearValue(WNavigationViewItem.ContentProperty);
				item.Content = "Brand tab";
				item.ClearValue(NativeAutomationProperties.AccessibilityViewProperty);
				NativeAutomationProperties.SetAccessibilityView(item, AccessibilityView.Raw);
				var brand = new UI.Xaml.Media.SolidColorBrush(UI.Colors.Red);
				badge.ClearValue(UI.Xaml.Controls.InfoBadge.BackgroundProperty);
				badge.Background = brand;
				badge.ClearValue(UI.Xaml.Controls.InfoBadge.ForegroundProperty);
				badge.Foreground = brand;
				var enabledSource = new UI.Xaml.Controls.Button { IsEnabled = false };
				var enabledProperty = WNavigationViewItem.IsEnabledProperty;
				item.SetBinding(enabledProperty, new UI.Xaml.Data.Binding
				{
					Source = enabledSource,
					Path = new UI.Xaml.PropertyPath(nameof(enabledSource.IsEnabled)),
					Mode = UI.Xaml.Data.BindingMode.OneWay
				});
				await AssertEventually(() => !item.IsEnabled);

				model.Content = "Renamed tab";
				model.IsEnabled = false;
				model.IsEnabled = true;
				model.BadgeBackground = null;
				model.BadgeForeground = null;
				AssertOverrides();

				item.DataContext = null;
				AssertOverrides();
				item.DataContext = new NavigationViewItemViewModel
				{
					Content = "Replacement tab",
					IsEnabled = true,
					BadgeBackground = modelBrush,
					BadgeForeground = modelBrush
				};
				AssertOverrides();
				enabledSource.IsEnabled = true;
				await AssertEventually(() => item.IsEnabled);

				void AssertOverrides()
				{
					Assert.Equal("Brand tab", item.Content);
					Assert.Equal(AccessibilityView.Raw, NativeAutomationProperties.GetAccessibilityView(item));
					Assert.NotNull(item.GetBindingExpression(enabledProperty));
					Assert.False(item.IsEnabled);
					Assert.Same(brand, badge.Background);
					Assert.Same(brand, badge.Foreground);
				}
			}, MauiContext);
		});

		[Fact]
		public Task StockTabBadgeUpdatesPreserveNativeColorBindings() => InvokeOnMainThreadAsync(async () =>
		{
			SetupBuilder();
			var template = (UI.Xaml.DataTemplate)UI.Xaml.Application.Current.Resources["TabBarNavigationViewMenuItem"];
			var item = Assert.IsType<WNavigationViewItem>(template.LoadContent());
			var badge = Assert.IsType<UI.Xaml.Controls.InfoBadge>(item.InfoBadge);
			var modelBrush = new UI.Xaml.Media.SolidColorBrush(UI.Colors.Blue);
			var styleBackground = new UI.Xaml.Media.SolidColorBrush(UI.Colors.Green);
			var styleForeground = new UI.Xaml.Media.SolidColorBrush(UI.Colors.Yellow);
			var background = UI.Xaml.Controls.InfoBadge.BackgroundProperty;
			var foreground = UI.Xaml.Controls.InfoBadge.ForegroundProperty;
			var style = new UI.Xaml.Style(typeof(UI.Xaml.Controls.InfoBadge));
			style.Setters.Add(new UI.Xaml.Setter(background, styleBackground));
			style.Setters.Add(new UI.Xaml.Setter(foreground, styleForeground));
			badge.Style = style;
			var model = new NavigationViewItemViewModel
			{
				BadgeText = "1",
				BadgeBackground = modelBrush,
				BadgeForeground = modelBrush
			};
			item.DataContext = model;
			await item.AttachAndRun(async () =>
			{
				await AssertEventually(() => ReferenceEquals(badge.Background, modelBrush) &&
					ReferenceEquals(badge.Foreground, modelBrush));
				model.BadgeBackground = null;
				model.BadgeForeground = null;
				Assert.Null(badge.GetBindingExpression(background));
				Assert.Null(badge.GetBindingExpression(foreground));
				Assert.Same(styleBackground, badge.Background);
				Assert.Same(styleForeground, badge.Foreground);
				model.BadgeBackground = modelBrush;
				model.BadgeForeground = modelBrush;
				await AssertEventually(() => ReferenceEquals(badge.Background, modelBrush) &&
					ReferenceEquals(badge.Foreground, modelBrush));

				var brand = new UI.Xaml.Media.SolidColorBrush(UI.Colors.Red);
				var source = new UI.Xaml.Controls.ContentControl { Background = brand, Foreground = brand };
				badge.SetBinding(background, new UI.Xaml.Data.Binding
				{
					Source = source,
					Path = new UI.Xaml.PropertyPath(nameof(source.Background)),
					Mode = UI.Xaml.Data.BindingMode.OneWay
				});
				badge.SetBinding(foreground, new UI.Xaml.Data.Binding
				{
					Source = source,
					Path = new UI.Xaml.PropertyPath(nameof(source.Foreground)),
					Mode = UI.Xaml.Data.BindingMode.OneWay
				});
				await AssertEventually(() => ReferenceEquals(badge.Background, brand) &&
					ReferenceEquals(badge.Foreground, brand));

				model.BadgeBackground = null;
				model.BadgeForeground = null;
				AssertBrandColors();

				model.BadgeBackground = modelBrush;
				model.BadgeForeground = modelBrush;
				AssertBrandColors();

				var updatedBrand = new UI.Xaml.Media.SolidColorBrush(UI.Colors.Green);
				source.Background = updatedBrand;
				source.Foreground = updatedBrand;
				await AssertEventually(() => ReferenceEquals(badge.Background, updatedBrand) &&
					ReferenceEquals(badge.Foreground, updatedBrand));

				void AssertBrandColors()
				{
					Assert.NotNull(badge.GetBindingExpression(background));
					Assert.NotNull(badge.GetBindingExpression(foreground));
					Assert.Same(brand, badge.Background);
					Assert.Same(brand, badge.Foreground);
				}
			}, MauiContext);
		});

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task StockTabBadgePreservesNativeValueAndVisibility(bool useBinding) => InvokeOnMainThreadAsync(async () =>
		{
			SetupBuilder();
			var template = (UI.Xaml.DataTemplate)UI.Xaml.Application.Current.Resources["TabBarNavigationViewMenuItem"];
			var item = Assert.IsType<WNavigationViewItem>(template.LoadContent());
			var badge = Assert.IsType<UI.Xaml.Controls.InfoBadge>(item.InfoBadge);
			var model = new NavigationViewItemViewModel { BadgeText = "1" };
			await item.AttachAndRun(async () =>
			{
				await AssertEventually(() => item.IsLoaded && badge.Visibility == UI.Xaml.Visibility.Collapsed);
				item.DataContext = model;
				await AssertEventually(() => badge.Value == 1 && badge.Visibility == UI.Xaml.Visibility.Visible);
				var source = new UI.Xaml.Controls.InfoBadge { Value = 42, Visibility = UI.Xaml.Visibility.Collapsed };
				var valueProperty = UI.Xaml.Controls.InfoBadge.ValueProperty;
				var visibilityProperty = UI.Xaml.UIElement.VisibilityProperty;
				if (useBinding)
				{
					badge.SetBinding(valueProperty, new UI.Xaml.Data.Binding
					{
						Source = source,
						Path = new UI.Xaml.PropertyPath(nameof(source.Value))
					});
					badge.SetBinding(visibilityProperty, new UI.Xaml.Data.Binding
					{
						Source = source,
						Path = new UI.Xaml.PropertyPath(nameof(source.Visibility))
					});
				}
				else
				{
					badge.ClearValue(valueProperty);
					badge.ClearValue(visibilityProperty);
					badge.Value = source.Value;
					badge.Visibility = source.Visibility;
				}
				await AssertEventually(() => badge.Value == 42 && badge.Visibility == UI.Xaml.Visibility.Collapsed);

				model.BadgeText = "2";
				Assert.Equal(42, badge.Value);
				Assert.Equal(UI.Xaml.Visibility.Collapsed, badge.Visibility);
				item.DataContext = null;
				Assert.Equal(42, badge.Value);
				Assert.Equal(UI.Xaml.Visibility.Collapsed, badge.Visibility);
				if (useBinding)
				{
					source.Value = 7;
					source.Visibility = UI.Xaml.Visibility.Visible;
					await AssertEventually(() => badge.Value == 7 && badge.Visibility == UI.Xaml.Visibility.Visible);
				}
			}, MauiContext);
		});

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task ReplacingStockTabBadgePreservesAppOwnership(bool replaceBeforeLoad) => InvokeOnMainThreadAsync(async () =>
		{
			SetupBuilder();
			var template = (UI.Xaml.DataTemplate)UI.Xaml.Application.Current.Resources["TabBarNavigationViewMenuItem"];
			var item = Assert.IsType<WNavigationViewItem>(template.LoadContent());
			var stockBadge = Assert.IsType<UI.Xaml.Controls.InfoBadge>(item.InfoBadge);
			var appBadge = new UI.Xaml.Controls.InfoBadge { Value = 42 };
			var model = new NavigationViewItemViewModel { Content = "Initial tab" };
			item.DataContext = model;
			if (replaceBeforeLoad)
				item.InfoBadge = appBadge;

			await item.AttachAndRun(async () =>
			{
				await AssertEventually(() => item.IsLoaded && Equals(item.Content, "Initial tab"));
				if (!replaceBeforeLoad)
				{
					await AssertEventually(() => stockBadge.Visibility == UI.Xaml.Visibility.Collapsed);
					item.InfoBadge = appBadge;
				}

				Assert.Equal(UI.Xaml.Visibility.Visible, appBadge.Visibility);
				Assert.Null(appBadge.GetBindingExpression(UI.Xaml.UIElement.VisibilityProperty));

				model.Content = "Renamed tab";
				model.BadgeText = "7";
				await AssertEventually(() => Equals(item.Content, "Renamed tab"));
				Assert.Same(appBadge, item.InfoBadge);
				Assert.Equal(42, appBadge.Value);
				Assert.Equal(UI.Xaml.Visibility.Visible, appBadge.Visibility);

				item.InfoBadge = stockBadge;
				await AssertEventually(() => stockBadge.Value == 7 && stockBadge.Visibility == UI.Xaml.Visibility.Visible);
			}, MauiContext);
		});

		[Fact]
		public Task ReparentedStockTabItemKeepsFollowingItsModel() => InvokeOnMainThreadAsync(async () =>
		{
			SetupBuilder();
			var template = (UI.Xaml.DataTemplate)UI.Xaml.Application.Current.Resources["TabBarNavigationViewMenuItem"];
			var item = Assert.IsType<WNavigationViewItem>(template.LoadContent());
			var model = new NavigationViewItemViewModel { Content = "Tab 0" };
			item.DataContext = model;
			var first = new UI.Xaml.Controls.Grid { Children = { item } };
			var second = new UI.Xaml.Controls.Grid();
			var host = new UI.Xaml.Controls.StackPanel { Children = { first, second } };

			await host.AttachAndRun(async () =>
			{
				await AssertEventually(() => item.IsLoaded && Equals(item.Content, "Tab 0"));

				for (int i = 1; i <= 5; i++)
				{
					var (source, target) = i % 2 == 1 ? (first, second) : (second, first);
					source.Children.Remove(item);
					target.Children.Add(item);

					// Let WinUI raise the Loaded and Unloaded events of the move.
					await Task.Delay(100);
					await AssertEventually(() => item.IsLoaded);

					model.Content = $"Tab {i}";
					await AssertEventually(() => Equals(item.Content, $"Tab {i}"),
						message: $"The tab item stopped following its model after move {i}.");
				}
			}, MauiContext);
		});

		[Fact]
		public Task DetachingStockTabBadgeRestoresNativeStyleColors() => InvokeOnMainThreadAsync(async () =>
		{
			SetupBuilder();
			var template = (UI.Xaml.DataTemplate)UI.Xaml.Application.Current.Resources["TabBarNavigationViewMenuItem"];
			var item = Assert.IsType<WNavigationViewItem>(template.LoadContent());
			var badge = Assert.IsType<UI.Xaml.Controls.InfoBadge>(item.InfoBadge);
			var styleBrush = new UI.Xaml.Media.SolidColorBrush(UI.Colors.Green);
			var modelBrush = new UI.Xaml.Media.SolidColorBrush(UI.Colors.Blue);
			var background = UI.Xaml.Controls.InfoBadge.BackgroundProperty;
			var foreground = UI.Xaml.Controls.InfoBadge.ForegroundProperty;
			var style = new UI.Xaml.Style(typeof(UI.Xaml.Controls.InfoBadge));
			style.Setters.Add(new UI.Xaml.Setter(background, styleBrush));
			style.Setters.Add(new UI.Xaml.Setter(foreground, styleBrush));
			badge.Style = style;
			var model = new NavigationViewItemViewModel { BadgeText = "1", BadgeBackground = modelBrush, BadgeForeground = modelBrush };
			item.DataContext = model;
			await item.AttachAndRun(async () =>
			{
				await AssertEventually(() => ReferenceEquals(badge.Background, modelBrush) &&
					ReferenceEquals(badge.Foreground, modelBrush));
				item.InfoBadge = null;
				item.InfoBadge = badge;
				model.BadgeBackground = null;
				model.BadgeForeground = null;
				Assert.Null(badge.GetBindingExpression(background));
				Assert.Null(badge.GetBindingExpression(foreground));
				Assert.Same(styleBrush, badge.Background);
				Assert.Same(styleBrush, badge.Foreground);

				model.BadgeBackground = modelBrush;
				await AssertEventually(() => ReferenceEquals(badge.Background, modelBrush));
				var source = new UI.Xaml.Controls.Border { Background = styleBrush };
				badge.SetBinding(background, new UI.Xaml.Data.Binding
				{
					Source = source,
					Path = new UI.Xaml.PropertyPath(nameof(source.Background))
				});
				await AssertEventually(() => ReferenceEquals(badge.Background, styleBrush));
				item.InfoBadge = null;
				Assert.NotNull(badge.GetBindingExpression(background));
				source.Background = modelBrush;
				await AssertEventually(() => ReferenceEquals(badge.Background, modelBrush));
			}, MauiContext);
		});

		[Fact]
		public Task CustomFlyoutItemKeepsWrappedNativeContent() => InvokeOnMainThreadAsync(async () =>
		{
			SetupBuilder();
			var content = new UI.Xaml.Controls.Border
			{
				Child = new Controls.Platform.ShellFlyoutItemView()
			};
			var item = new Controls.Platform.ShellNavigationViewItem
			{
				Content = content,
				InfoBadge = new UI.Xaml.Controls.InfoBadge(),
				DataContext = new NavigationViewItemViewModel { Data = new ShellContent() }
			};
			var navigation = new NavigationView { MenuItems = { item } };
			await navigation.AttachAndRun(async () =>
			{
				await AssertEventually(() => item.IsLoaded);
				Assert.Same(content, item.Content);
				Assert.True(item.IsEnabled);
			}, MauiContext);
		});

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(false, true)]
		public Task DirectCustomFlyoutItemPreservesNativeSelection(bool useBinding, bool useStyle) => InvokeOnMainThreadAsync(async () =>
		{
			SetupBuilder();
			var content = new Controls.Platform.ShellFlyoutItemView();
			var property = Controls.Platform.ShellFlyoutItemView.IsSelectedProperty;
			var source = new UI.Xaml.Controls.Border { IsHitTestVisible = false };
			if (useBinding)
			{
				content.SetBinding(property, new UI.Xaml.Data.Binding
				{
					Source = source,
					Path = new UI.Xaml.PropertyPath(nameof(source.IsHitTestVisible)),
					Mode = UI.Xaml.Data.BindingMode.OneWay,
				});
			}
			else if (useStyle)
			{
				content.Style = new UI.Xaml.Style(typeof(Controls.Platform.ShellFlyoutItemView))
				{
					Setters = { new UI.Xaml.Setter(property, false) }
				};
			}
			else
			{
				content.IsSelected = false;
			}

			var item = new Controls.Platform.ShellNavigationViewItem { Content = content, IsSelected = true };
			await item.AttachAndRun(async () =>
			{
				await AssertEventually(() => item.IsLoaded);
				Assert.True(item.IsSelected);
				Assert.False(content.IsSelected);
				if (useStyle)
					Assert.Same(UI.Xaml.DependencyProperty.UnsetValue, content.ReadLocalValue(property));

				item.IsSelected = false;
				item.IsSelected = true;
				Assert.False(content.IsSelected);
				item.IsSelected = false;

				if (useBinding)
				{
					Assert.Same(source, content.GetBindingExpression(property)?.ParentBinding.Source);
					source.IsHitTestVisible = true;
					await AssertEventually(() => content.IsSelected);
				}
				else
				{
					content.IsSelected = true;
				}

				Assert.False(item.IsSelected);
			}, MauiContext);
		});

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task StockFlyoutItemPreservesNativeSelectionOverride(bool useBinding) => InvokeOnMainThreadAsync(async () =>
		{
			SetupBuilder();
			var template = (UI.Xaml.DataTemplate)UI.Xaml.Application.Current.Resources["ShellFlyoutBaseShellItemTemplate"];
			var item = Assert.IsType<Controls.Platform.ShellNavigationViewItem>(template.LoadContent());
			var content = Assert.IsType<Controls.Platform.ShellFlyoutItemView>(item.Content);
			var property = Controls.Platform.ShellFlyoutItemView.IsSelectedProperty;
			var source = new UI.Xaml.Controls.Border { IsHitTestVisible = false };
			var host = new UI.Xaml.Controls.Grid { Children = { item } };

			await host.AttachAndRun(async () =>
			{
				item.IsSelected = true;
				await AssertEventually(() => content.IsSelected);
				content.IsSelected = false;
				await AssertEventually(() => !item.IsSelected);
				item.IsSelected = true;
				await AssertEventually(() => content.IsSelected);

				content.ClearValue(property);
				if (useBinding)
				{
					content.SetBinding(property, new UI.Xaml.Data.Binding
					{
						Source = source,
						Path = new UI.Xaml.PropertyPath(nameof(source.IsHitTestVisible)),
						Mode = UI.Xaml.Data.BindingMode.OneWay,
					});
				}
				else
				{
					content.IsSelected = false;
				}

				item.IsSelected = false;
				item.IsSelected = true;
				Assert.False(content.IsSelected);

				host.Children.Clear();
				await AssertEventually(() => !item.IsLoaded);
				host.Children.Add(item);
				await AssertEventually(() => item.IsLoaded);
				Assert.True(item.IsSelected);
				Assert.False(content.IsSelected);
				if (useBinding)
				{
					Assert.Same(source, content.GetBindingExpression(property)?.ParentBinding.Source);
					item.IsSelected = false;
					source.IsHitTestVisible = true;
					await AssertEventually(() => content.IsSelected);
					Assert.False(item.IsSelected);
				}
			}, MauiContext);
		});

		[Fact]
		public Task TabBadgeTracksWorkerThreadUpdates() =>
			RunShellTabBarTests(_ => { }, async shell =>
			{
				var navView = (MauiNavigationView)shell.CurrentItem.Handler.PlatformView;
				WNavigationViewItem tab = null;
				await AssertEventually(() =>
					(tab = navView.GetChildren<WNavigationViewItem>().FirstOrDefault(
						item => item.IsLoaded && item.InfoBadge is not null &&
							item.DataContext is NavigationViewItemViewModel)) is not null);
				var model = (NavigationViewItemViewModel)tab.DataContext;

				var dispatcher = tab.DispatcherQueue;
				var brush = new UI.Xaml.Media.SolidColorBrush(UI.Colors.Green);
				var badgeChange = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
				var backgroundChange = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
				void OnModelChanged(object sender, System.ComponentModel.PropertyChangedEventArgs args)
				{
					if (args.PropertyName == nameof(NavigationViewItemViewModel.BadgeValue))
						badgeChange.TrySetResult(dispatcher.HasThreadAccess);
					else if (args.PropertyName == nameof(NavigationViewItemViewModel.BadgeBackground))
						backgroundChange.TrySetResult(dispatcher.HasThreadAccess);
				}
				model.PropertyChanged += OnModelChanged;

				try
				{
					await Task.Run(() =>
					{
						model.BadgeText = "7";
						Assert.Equal("7", model.BadgeText);
						model.BadgeBackground = brush;
					});
					Assert.True(await badgeChange.Task.WaitAsync(TimeSpan.FromSeconds(5)));
					Assert.True(await backgroundChange.Task.WaitAsync(TimeSpan.FromSeconds(5)));
					await AssertEventually(() => tab.InfoBadge.Value == 7 &&
						tab.InfoBadge.Visibility == UI.Xaml.Visibility.Visible &&
						tab.InfoBadge.Background is UI.Xaml.Media.SolidColorBrush background && background.Color == brush.Color);
				}
				finally
				{
					model.PropertyChanged -= OnModelChanged;
				}
			});

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task InitialPageRedirectKeepsSelectedTab(bool hideTabs)
		{
			SetupBuilder();

			var initialPage = new ContentPage { Content = new Label { Text = "Initial" } };
			var destinationPage = new ContentPage { Content = new Label { Text = "Destination" } };
			foreach (var page in new[] { initialPage, destinationPage })
			{
				Shell.SetFlyoutBehavior(page, FlyoutBehavior.Disabled);
				Shell.SetNavBarIsVisible(page, false);
				Shell.SetTabBarIsVisible(page, !hideTabs);
			}

			var initialNavigations = 0;
			var destinationNavigations = 0;
			Task redirect = null;
			var shell = await CreateShellAsync(shell =>
			{
				initialPage.NavigatedTo += (_, _) =>
				{
					if (++initialNavigations == 1)
						redirect = shell.GoToAsync("//destination");
				};
				destinationPage.NavigatedTo += (_, _) => destinationNavigations++;
				shell.Items.Add(new TabBar
				{
					Items =
					{
						new ShellContent { Route = "initial", ContentTemplate = new DataTemplate(() => initialPage) },
						new ShellContent { Route = "destination", ContentTemplate = new DataTemplate(() => destinationPage) }
					}
				});
				shell.Items.Add(new ShellContent { Route = "items", ContentTemplate = new DataTemplate(() => new ContentPage()) });
			});

			await CreateHandlerAndAddToWindow<ShellHandler>(shell, async _ =>
			{
				await AssertEventually(() => redirect is not null);
				await redirect;
				// WinUI can deliver an old SelectionChanged after the redirect has completed.
				await Task.Delay(250);

				Assert.Equal(1, initialNavigations);
				Assert.Equal(1, destinationNavigations);
				Assert.Same(destinationPage, shell.CurrentPage);
				Assert.Equal("//destination", shell.CurrentState.Location.OriginalString);
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task TabBarSelectionKeepsDestinationIndicatorVisible(bool invokeTab)
		{
			await RunShellTabBarTests(_ => { }, async shell =>
			{
				var navView = (MauiNavigationView)shell.CurrentItem.Handler.PlatformView;
				await Task.Delay(750);
				var items = navView.GetChildren<WNavigationViewItem>()
					.Where(item => item.DataContext is NavigationViewItemViewModel vm && vm.Data is ShellContent)
					.ToArray();
				Assert.True(items.Length >= 2);
				var indicators = items.Select(item => item.GetDescendantByName<WFrameworkElement>("SelectionIndicator")).ToArray();
				Assert.All(indicators, indicator => Assert.NotNull(indicator));
				for (int round = 0; round < 2; round++)
				{
					int from = round % 2, to = 1 - from;
					var timer = System.Diagnostics.Stopwatch.StartNew();
					if (invokeTab)
						ClickNavigationViewItem(items[to]);
					else
						shell.CurrentItem.CurrentItem = (ShellContent)((NavigationViewItemViewModel)items[to].DataContext).Data;

					// A redundant PaneDisplayMode assignment hides the incoming indicator until the animation ends.
					while (timer.ElapsedMilliseconds < 750)
					{
						Assert.Equal(1d, indicators[to].Opacity);
						await Task.Delay(25);
					}
					Assert.True(items[to].IsSelected);
					await AssertEventually(() => indicators[from].Opacity == 0d && indicators[to].Opacity == 1d,
						message: "The tab selection indicator animation did not complete");
				}
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task TabBarDisabledColorCanBeAppliedChangedAndCleared(bool setTextColors)
		{
			await RunShellTabBarTests(shell =>
			{
				if (setTextColors)
				{
					Shell.SetTabBarUnselectedColor(shell, Colors.Red);
					Shell.SetTabBarTitleColor(shell, Colors.Blue);
				}
			}, shell =>
			{
				var navigationView = (MauiNavigationView)shell.CurrentItem.Handler.PlatformView;
				var resources = navigationView.TopNavArea.Resources;
				var resourceKeys = new[]
				{
					"TopNavigationViewItemForegroundDisabled",
					"TopNavigationViewItemForegroundSelectedDisabled"
				};
				var originalResources = new Dictionary<string, object>();
				foreach (var key in resourceKeys)
				{
					if (resources.TryGetValue(key, out var value))
						originalResources.Add(key, value);
				}
				var items = ((IEnumerable<NavigationViewItemViewModel>)navigationView.MenuItemsSource).ToArray();
				var originalDisabledForegrounds = items.Select(item => item.DisabledForeground).ToArray();

				Shell.SetTabBarDisabledColor(shell, Colors.Green);
				Assert.True(HasColor((UI.Xaml.Media.Brush)resources["TopNavigationViewItemForegroundDisabled"], Colors.Green));
				Assert.True(HasColor((UI.Xaml.Media.Brush)resources["TopNavigationViewItemForegroundSelectedDisabled"], Colors.Green));

				Shell.SetTabBarDisabledColor(shell, Colors.Purple);
				Assert.True(HasColor((UI.Xaml.Media.Brush)resources["TopNavigationViewItemForegroundDisabled"], Colors.Purple));
				Assert.True(HasColor((UI.Xaml.Media.Brush)resources["TopNavigationViewItemForegroundSelectedDisabled"], Colors.Purple));

				Shell.SetTabBarDisabledColor(shell, null);
				// Clearing the override restores the effective Shell appearance, which may
				// include inherited DisabledColor or text colors rather than missing keys.
				foreach (var key in resourceKeys)
				{
					var hadOriginal = originalResources.TryGetValue(key, out var original);
					Assert.Equal(hadOriginal, resources.TryGetValue(key, out var restored));
					if (hadOriginal)
						AssertBrushRestored(original, restored);
				}

				for (var i = 0; i < items.Length; i++)
					AssertBrushRestored(originalDisabledForegrounds[i], items[i].DisabledForeground);

				return Task.CompletedTask;
			});

			static void AssertBrushRestored(object expected, object actual)
			{
				if (expected is UI.Xaml.Media.SolidColorBrush expectedBrush)
					Assert.Equal(expectedBrush.Color, Assert.IsType<UI.Xaml.Media.SolidColorBrush>(actual).Color);
				else
					Assert.Equal(expected, actual);
			}
		}

		[Theory(DisplayName = "Shell TabBar visibility toggle")]
		[InlineData(false)]
		[InlineData(true)]
		public async Task ShellTabBarVisibilityToggleWorks(bool initiallyVisible)
		{
			await RunShellTabBarTests(shell =>
			{
				shell.CurrentItem.AutomationId = "tab_bar";
				Shell.SetTabBarIsVisible(shell.CurrentPage, initiallyVisible);
			},
			(shell) =>
			{
				var navView = Assert.IsType<MauiNavigationView>(shell.CurrentItem.Handler.PlatformView);
				foreach (var visible in new[] { initiallyVisible, !initiallyVisible, initiallyVisible, !initiallyVisible })
				{
					Shell.SetTabBarIsVisible(shell.CurrentPage, visible);
					Assert.Equal(visible
						? UI.Xaml.Controls.NavigationViewPaneDisplayMode.Top
						: UI.Xaml.Controls.NavigationViewPaneDisplayMode.LeftMinimal, navView.PaneDisplayMode);
					if (visible)
						Assert.True(navView.IsPaneVisible);
					Assert.Equal(visible ? "tab_bar" : string.Empty, NativeAutomationProperties.GetAutomationId(navView) ?? string.Empty);
				}

				return Task.CompletedTask;
			});
		}

		[Fact(DisplayName = "Shell TabBar visibility toggles when removing current")]
		public async Task ShellTabBarVisibilityToggleWorksRemovingCurrentItem()
		{
			await RunShellTabBarTests(shell => { },
			(shell) =>
			{
				var shellItemHandler = shell.CurrentItem.Handler as ShellItemHandler;
				var navView = shellItemHandler.PlatformView as MauiNavigationView;

				// Set page to have the tabbar be hidden, then switch to it
				Shell.SetTabBarIsVisible(shell.Items[0].Items[1], false);
				shell.CurrentItem = shell.Items[0].Items[1];

				Assert.True(navView.PaneDisplayMode == UI.Xaml.Controls.NavigationViewPaneDisplayMode.LeftMinimal);

				// Tabbar should now be hidden, remove the current page which should cause
				// us to switch to another page where the tabbar is not hidden (default)
				shell.Items[0].Items.RemoveAt(1);

				Assert.True(navView.PaneDisplayMode == UI.Xaml.Controls.NavigationViewPaneDisplayMode.Top);
				return Task.FromResult(true);
			});
		}

		[Theory(DisplayName = "TabBar Badge Follows Runtime Changes")]
		[InlineData(false)]
		[InlineData(true)]
		public async Task TabBarBadgeFollowsRuntimeChanges(bool isInsideTab)
		{
			// https://github.com/dotnet/maui/issues/42889
			SetupBuilder();

			var content = new ShellContent() { Title = "Badge", Content = new ContentPage() };
			BaseShellItem tabItem = isInsideTab ? new Tab() { Title = "Badge", Items = { content } } : content;
			tabItem.BadgeText = "1";

			var shell = await CreateShellAsync(shell =>
			{
				var tabBar = new TabBar() { Items = { new ShellContent() { Title = "Other", Content = new ContentPage() } } };
				tabBar.Items.Add(tabItem is Tab tab ? tab : content);
				shell.Items.Add(tabBar);
			});

			await CreateHandlerAndAddToWindow(shell, async () =>
			{
				var navView = (MauiNavigationView)shell.CurrentItem.Handler.PlatformView;
				WNavigationViewItem navItem = null;
				await AssertEventually(() => (navItem = navView.GetChildren<WNavigationViewItem>().FirstOrDefault(item => IsNavigationViewItemFor(item, tabItem))) is not null, message: "The tab is not shown");
				await AssertEventually(() => navItem.InfoBadge?.Value == 1, message: "The tab does not show its first badge");

				// Each change updates the whole badge, so check one before making the next
				tabItem.BadgeText = "2";
				await AssertEventually(() => navItem.InfoBadge.Value == 2 && navItem.InfoBadge.Visibility == UI.Xaml.Visibility.Visible, message: "The badge text did not change");

				tabItem.BadgeColor = Colors.Green;
				await AssertEventually(() => HasColor(navItem.InfoBadge.Background, Colors.Green), message: "The badge color did not change");

				tabItem.BadgeTextColor = Colors.Yellow;
				await AssertEventually(() => HasColor(navItem.InfoBadge.Foreground, Colors.Yellow), message: "The badge text color did not change");

				tabItem.BadgeText = null;
				await AssertEventually(() => navItem.InfoBadge.Visibility == UI.Xaml.Visibility.Collapsed, message: "The badge was not removed");
			});
		}

		[Fact(DisplayName = "TabBar Shows Badge Set On Implicit ShellSection")]
		public async Task TabBarShowsBadgeSetOnImplicitShellSection()
		{
			// https://github.com/dotnet/maui/issues/42889
			SetupBuilder();

			var content = new ShellContent() { Title = "Badge", Content = new ContentPage() };
			var tabBar = new TabBar() { Items = { new ShellContent() { Title = "Other", Content = new ContentPage() }, content } };
			var shell = await CreateShellAsync(shell => shell.Items.Add(tabBar));

			await CreateHandlerAndAddToWindow(shell, async () =>
			{
				var navView = (MauiNavigationView)shell.CurrentItem.Handler.PlatformView;
				WNavigationViewItem navItem = null;
				await AssertEventually(() => (navItem = navView.GetChildren<WNavigationViewItem>().FirstOrDefault(item => IsNavigationViewItemFor(item, content))) is not null, message: "The tab is not shown");

				var implicitSection = tabBar.Items[1];
				implicitSection.BadgeText = "2";
				implicitSection.BadgeColor = Colors.Green;
				await AssertEventually(ShowsBadge, message: "The badge is not shown");

				// The badge of the section wins over the one of its content
				content.BadgeText = "3";
				content.BadgeColor = Colors.Red;

				// A tab switch fills all tabs again
				tabBar.CurrentItem = implicitSection;
				await AssertEventually(() => (navView.SelectedItem as NavigationViewItemViewModel)?.Data == content, message: "The tab was not selected");
				Assert.True(ShowsBadge(), "The badge did not survive a tab switch");

				implicitSection.BadgeText = null;
				await AssertEventually(() => navItem.InfoBadge.Visibility == UI.Xaml.Visibility.Collapsed, message: "The badge was not removed");

				bool ShowsBadge() =>
					navItem.InfoBadge is { Value: 2, Visibility: UI.Xaml.Visibility.Visible } &&
					HasColor(navItem.InfoBadge.Background, Colors.Green);
			});
		}

		[Theory(DisplayName = "TabBar Shows Values Of Replaced ShellContent")]
		[InlineData(false)]
		[InlineData(true)]
		public async Task TabBarShowsValuesOfReplacedShellContent(bool isReplacedAtRuntime)
		{
			// https://github.com/dotnet/maui/pull/42891#discussion_r5121658645
			SetupBuilder();

			var original = new ShellContent() { Title = "Old", BadgeText = "1", Content = new ContentPage() };
			var replacement = new ShellContent() { Title = "Old", BadgeText = "1", AutomationId = "ReplacementTab", Content = new ContentPage() };
			var tabBar = new TabBar() { Items = { new ShellContent() { Title = "Other", Content = new ContentPage() }, original } };
			var implicitSection = tabBar.Items[1];

			if (!isReplacedAtRuntime)
				ReplaceContent();

			var shell = await CreateShellAsync(shell => shell.Items.Add(tabBar));

			await CreateHandlerAndAddToWindow(shell, async () =>
			{
				var navView = (MauiNavigationView)shell.CurrentItem.Handler.PlatformView;

				if (isReplacedAtRuntime)
				{
					await AssertEventually(() => ShowsTab(original, "Old", 1), message: "The first tab is not shown");
					ReplaceContent();
				}

				Assert.Same(tabBar.Items[0], tabBar.CurrentItem);
				await AssertEventually(() => GetNavigationViewItem(navView, replacement)?.AutomationId == "ReplacementTab",
					message: "The inactive tab still represents the original content");

				replacement.Title = "New";
				replacement.BadgeText = "2";
				replacement.IsEnabled = false;
				await AssertEventually(() => ShowsTab(replacement, "New", 2, isEnabled: false),
					message: "The tab does not show the values of the new content");

				replacement.IsEnabled = true;
				await AssertEventually(() => ShowsTab(replacement, "New", 2));
				navView.SelectedItem = GetNavigationViewItem(navView, replacement);
				await AssertEventually(() => ReferenceEquals(shell.CurrentPage, replacement.Content), message: "Selecting the tab did not open the new content");

				bool ShowsTab(ShellContent content, string title, int badge, bool isEnabled = true) =>
					navView.GetChildren<WNavigationViewItem>().FirstOrDefault(item => IsNavigationViewItemFor(item, content)) is WNavigationViewItem navItem &&
					Equals(navItem.Content, title) &&
					navItem.InfoBadge?.Value == badge &&
					navItem.IsEnabled == isEnabled;
			});

			void ReplaceContent()
			{
				implicitSection.Items.Add(replacement);
				implicitSection.Items.Remove(original);
			}
		}

		[Fact]
		public async Task TabBarCanReplaceClearedContentInSelectedImplicitSection()
		{
			SetupBuilder();

			var original = new ShellContent { Title = "Original", Content = new ContentPage() };
			var replacement = new ShellContent { Title = "Replacement", Content = new ContentPage() };
			var tabBar = new TabBar { Items = { new ShellContent { Title = "Other", Content = new ContentPage() }, original } };
			var section = tabBar.Items[1];
			var shell = await CreateShellAsync(shell => shell.Items.Add(tabBar));

			await CreateHandlerAndAddToWindow(shell, async () =>
			{
				var navView = (MauiNavigationView)tabBar.Handler.PlatformView;
				tabBar.CurrentItem = section;
				await AssertEventually(() => (navView.SelectedItem as NavigationViewItemViewModel)?.Data == original);

				section.Items.Clear();
				await AssertEventually(() => GetNavigationViewItem(navView, original) is null);

				section.Items.Add(replacement);
				await AssertEventually(() => Equals(GetNavigationViewItem(navView, replacement)?.Content, replacement.Title));
			});
		}

		[Theory(DisplayName = "TabBar Title Follows Runtime Changes")]
		[InlineData(false, false)]
		[InlineData(false, true)]
		[InlineData(true, false)]
		[InlineData(true, true)]
		public async Task TabBarTitleFollowsRuntimeChanges(bool isInsideTab, bool isSelected)
		{
			// https://github.com/dotnet/maui/issues/42892
			await RunTabBarRuntimeChangeTest(isInsideTab, isSelected, async (tabItem, navItem) =>
			{
				Assert.Equal("Title", navItem.Content);

				tabItem.Title = "New title";

				await AssertEventually(() => Equals(navItem.Content, "New title"), message: "The tab still shows the old title");
			});
		}

		[Theory(DisplayName = "TabBar IsEnabled Follows Runtime Changes")]
		[InlineData(false, false)]
		[InlineData(false, true)]
		[InlineData(true, false)]
		[InlineData(true, true)]
		public async Task TabBarIsEnabledFollowsRuntimeChanges(bool isInsideTab, bool isSelected)
		{
			// https://github.com/dotnet/maui/issues/42892
			await RunTabBarRuntimeChangeTest(isInsideTab, isSelected, async (tabItem, navItem) =>
			{
				Assert.True(navItem.IsEnabled);

				tabItem.IsEnabled = false;
				await AssertEventually(() => !navItem.IsEnabled, message: "The tab is still enabled");

				tabItem.IsEnabled = true;
				await AssertEventually(() => navItem.IsEnabled, message: "The tab is still disabled");
			});
		}

		[Fact(DisplayName = "TabBar Shows Title And IsEnabled Set On Implicit ShellSection")]
		public async Task TabBarShowsTitleAndIsEnabledSetOnImplicitShellSection()
		{
			await RunTabBarRuntimeChangeTest(isInsideTab: false, isSelected: false, async (tabItem, navItem) =>
			{
				var implicitSection = (ShellSection)tabItem.Parent;
				implicitSection.Title = "New title";
				implicitSection.IsEnabled = false;
				await AssertEventually(ShowsValues, message: "The tab does not show the values of the section");

				// A new tab fills all tabs again
				var tabBar = (ShellItem)implicitSection.Parent;
				var navView = (MauiNavigationView)tabBar.Handler.PlatformView;
				tabBar.Items.Add(new ShellContent() { Title = "Added", Content = new ContentPage() });
				await AssertEventually(() => navView.GetChildren<WNavigationViewItem>().Any(item => Equals(item.Content, "Added")), message: "The new tab is not shown");
				Assert.True(ShowsValues(), "The values did not survive a new tab");

				bool ShowsValues() => Equals(navItem.Content, "New title") && !navItem.IsEnabled;
			});
		}

		async Task RunTabBarRuntimeChangeTest(bool isInsideTab, bool isSelected, Func<BaseShellItem, WNavigationViewItem, Task> test)
		{
			SetupBuilder();

			var content = new ShellContent() { Title = "Title", Content = new ContentPage() };
			var tab = isInsideTab ? new Tab() { Title = "Title", Items = { content } } : null;
			BaseShellItem tabItem = isInsideTab ? tab : content;

			var shell = await CreateShellAsync(shell =>
			{
				var tabBar = new TabBar() { Items = { new ShellContent() { Title = "Other", Content = new ContentPage() } } };
				tabBar.Items.Add(isInsideTab ? tab : content);
				if (isSelected)
					tabBar.CurrentItem = tabBar.Items[1];

				shell.Items.Add(tabBar);
			});

			await CreateHandlerAndAddToWindow(shell, async () =>
			{
				Assert.Equal(isSelected, shell.CurrentItem.CurrentItem == shell.CurrentItem.Items[1]);

				var navView = (MauiNavigationView)shell.CurrentItem.Handler.PlatformView;
				WNavigationViewItem navItem = null;
				await AssertEventually(() => (navItem = navView.GetChildren<WNavigationViewItem>().FirstOrDefault(item => IsNavigationViewItemFor(item, tabItem))) is not null, message: "The tab is not shown");

				await test(tabItem, navItem);
			});
		}

		[Fact(DisplayName = "Tab With Several ShellContents Opens From TabBar Overflow Menu")]
		public async Task TabWithSeveralShellContentsOpensFromTabBarOverflowMenu()
		{
			// https://github.com/dotnet/maui/issues/37985
			// Clicking such a tab in the overflow menu of the tab bar crashed the app with E_BOUNDS
			var subTabB = new ShellContent() { Title = "Sub B", Content = new ContentPage() };
			var nestedTab = new Tab()
			{
				Title = "Nested",
				Items =
				{
					new ShellContent() { Title = "Sub A", Content = new ContentPage() },
					subTabB
				}
			};

			await RunTabBarOverflowMenuTest(nestedTab, async (shell, navView, overflowButton) =>
			{
				// A tab with one ShellContent still gets selected right away
				var singleTab = shell.CurrentItem.Items[6];
				var singleTabItem = await OpenOverflowMenuAndGetItem(navView, overflowButton, singleTab);
				Assert.True(singleTabItem.SelectsOnInvoked);
				await ClickOverflowMenuItemThatClosesMenu(overflowButton, singleTabItem);
				await AssertEventually(() => shell.CurrentItem.CurrentItem == singleTab, message: "Did not navigate to \"Tab 7\"");

				var nestedItem = await OpenOverflowMenuAndGetItem(navView, overflowButton, nestedTab);

				// When the click selects this tab, WinUI fails fast and takes the whole test app down.
				// Check it first, so the test just fails instead.
				Assert.False(nestedItem.SelectsOnInvoked, "Clicking \"Nested\" in the overflow menu selects it");

				ClickNavigationViewItem(nestedItem);

				// The tab only expands to show its sub tabs, the current page stays the same
				Assert.True(nestedItem.IsExpanded);
				Assert.Equal(singleTab, shell.CurrentItem.CurrentItem);

				WNavigationViewItem subTabBItem = null;
				await AssertEventually(() => (subTabBItem = nestedItem.GetChildren<WNavigationViewItem>().FirstOrDefault(item => IsNavigationViewItemFor(item, subTabB))) is not null, message: "\"Sub B\" is not shown");

				await ClickOverflowMenuItemThatClosesMenu(overflowButton, subTabBItem);
				await AssertEventually(() => shell.CurrentItem.CurrentItem == nestedTab && nestedTab.CurrentItem == subTabB, message: "Did not navigate to \"Sub B\"");

				// Opening and closing the overflow menu again keeps working
				overflowButton.Flyout.ShowAt(overflowButton);
				await AssertEventually(() => overflowButton.Flyout.IsOpen, message: "The overflow menu did not open again");
				overflowButton.Flyout.Hide();
				await AssertEventually(() => !overflowButton.Flyout.IsOpen, message: "The overflow menu did not close");
				Assert.Equal(subTabB, nestedTab.CurrentItem);
			});
		}

		[Fact(DisplayName = "TabBar Overflow Menu Tab Follows Its ShellContent Changes")]
		public async Task TabBarOverflowMenuTabFollowsItsShellContentChanges()
		{
			// https://github.com/dotnet/maui/issues/37985
			// A tab can get or lose its sub tabs while it already sits in the overflow menu
			var subTabB = new ShellContent() { Title = "Sub B", Content = new ContentPage() };
			var changingTab = new Tab()
			{
				Title = "Changing",
				Items = { new ShellContent() { Title = "Sub A", Content = new ContentPage() } }
			};

			await RunTabBarOverflowMenuTest(changingTab, async (shell, navView, overflowButton) =>
			{
				var changingItem = await OpenOverflowMenuAndGetItem(navView, overflowButton, changingTab);
				Assert.True(changingItem.SelectsOnInvoked);

				// The tab bar picks up the sub tabs of other tabs when it refreshes, a title change is enough for that
				changingTab.Items.Add(subTabB);
				shell.CurrentItem.Title = "Refreshed";
				Assert.NotNull(changingItem.MenuItemsSource);
				Assert.False(changingItem.SelectsOnInvoked, "Clicking \"Changing\" in the overflow menu selects it");

				changingTab.Items.Remove(subTabB);
				shell.CurrentItem.Title = "Refreshed again";
				Assert.Null(changingItem.MenuItemsSource);
				Assert.True(changingItem.SelectsOnInvoked);

				ClickNavigationViewItem(changingItem);
				await AssertEventually(() => shell.CurrentItem.CurrentItem == changingTab, message: "Did not navigate to \"Changing\"");
			});
		}

		[Fact(DisplayName = "Tab With Several ShellContents Is Selected Again After Leaving TabBar Overflow Menu")]
		public async Task TabWithSeveralShellContentsIsSelectedAgainAfterLeavingTabBarOverflowMenu()
		{
			// https://github.com/dotnet/maui/issues/37985
			// Such a tab only expands while it sits in the overflow menu, back in the bar it gets selected like before
			var nestedTab = new Tab()
			{
				Title = "Nested",
				Items =
				{
					new ShellContent() { Title = "Sub A", Content = new ContentPage() },
					new ShellContent() { Title = "Sub B", Content = new ContentPage() }
				}
			};

			await RunTabBarOverflowMenuTest(nestedTab, async (shell, navView, overflowButton) =>
			{
				var nestedItem = await OpenOverflowMenuAndGetItem(navView, overflowButton, nestedTab);
				Assert.False(nestedItem.SelectsOnInvoked, "Clicking \"Nested\" in the overflow menu selects it");
				overflowButton.Flyout.Hide();

				// Wide enough for all three tabs, so "Nested" moves into the bar
				navView.Width = 400;
				WNavigationViewItem barItem = null;
				await AssertEventually(() => (barItem = GetNavigationViewItems(navView).FirstOrDefault(item => IsNavigationViewItemFor(item, nestedTab))) is not null, message: "\"Nested\" did not move into the tab bar");
				Assert.True(barItem.SelectsOnInvoked);

				ClickNavigationViewItem(barItem);
				await AssertEventually(() => shell.CurrentItem.CurrentItem == nestedTab, message: "Did not navigate to \"Nested\"");
			}, singleTabCount: 2, tabBarWidth: 150);
		}

		[Fact(DisplayName = "Tab With Several ShellContents Only Expands In New TabBar Overflow Menu After Template Is Applied Again")]
		public async Task TabWithSeveralShellContentsOnlyExpandsInNewTabBarOverflowMenuAfterTemplateIsAppliedAgain()
		{
			// https://github.com/dotnet/maui/issues/37985
			// Applying the template again creates a new overflow menu, the handler has to follow it
			var nestedTab = new Tab()
			{
				Title = "Nested",
				Items =
				{
					new ShellContent() { Title = "Sub A", Content = new ContentPage() },
					new ShellContent() { Title = "Sub B", Content = new ContentPage() }
				}
			};

			await RunTabBarOverflowMenuTest(nestedTab, async (shell, navView, overflowButton) =>
			{
				var nestedItem = await OpenOverflowMenuAndGetItem(navView, overflowButton, nestedTab);
				Assert.False(nestedItem.SelectsOnInvoked, "Clicking \"Nested\" in the overflow menu selects it");
				overflowButton.Flyout.Hide();
				await AssertEventually(() => !overflowButton.Flyout.IsOpen, message: "The overflow menu did not close");

				var template = navView.Template;
				navView.Template = null;
				navView.Template = template;
				navView.ApplyTemplate();

				WButton newOverflowButton = null;
				await AssertEventually(() => (newOverflowButton = navView.GetDescendantByName<WButton>("TopNavOverflowButton")) is not null && newOverflowButton != overflowButton && newOverflowButton.Visibility == UI.Xaml.Visibility.Visible, message: "The tab bar has no new overflow menu");

				nestedItem = await OpenOverflowMenuAndGetItem(navView, newOverflowButton, nestedTab);
				Assert.False(nestedItem.SelectsOnInvoked, "Clicking \"Nested\" in the new overflow menu selects it");

				ClickNavigationViewItem(nestedItem);

				// The tab only expands to show its sub tabs, the current page stays the same
				Assert.True(nestedItem.IsExpanded);
				Assert.Equal(shell.CurrentItem.Items[0], shell.CurrentItem.CurrentItem);
			});
		}

		[Fact(DisplayName = "Tab Bar Can Overflow After Its Template Is Applied Again And The Old One Is Collected")]
		public async Task TabBarCanOverflowAfterItsTemplateIsAppliedAgainAndTheOldOneIsCollected()
		{
			var lastTab = new Tab() { Title = "Last", Items = { new ShellContent() { Content = new ContentPage() } } };

			await RunTabBarOverflowMenuTest(lastTab, async (shell, navView, overflowButton) =>
			{
				var tabCount = shell.CurrentItem.Items.Count;

				for (int i = 0; i < 5; i++)
				{
					navView.Width = 2000;
					await AssertEventually(() => navView.TopNavMenuItemsHost.ItemsSourceView.Count == tabCount, message: "The wide tab bar does not show all tabs");

					ApplyTemplateAgain(navView);
					navView.UpdateLayout();
					await AssertEventually(() => navView.TopNavMenuItemsHost.ItemsSourceView?.Count == tabCount && navView.TopNavMenuItemsHost.TryGetElement(tabCount - 1) is not null, message: "The new tab bar does not show all tabs");

					// Move tabs to the overflow menu right after the collection, before XAML can release the old repeaters
					GC.Collect();
					navView.Width = 400;
					navView.UpdateLayout();

					await AssertEventually(() => navView.TopNavMenuItemsHost.ItemsSourceView.Count < tabCount, message: "The narrow tab bar does not overflow");
				}
			});
		}

		// Not inlined, so that the async test doesn't keep the old repeaters alive
		[MethodImpl(MethodImplOptions.NoInlining)]
		static void ApplyTemplateAgain(MauiNavigationView navView)
		{
			var oldHost = navView.TopNavMenuItemsHost;
			var oldOverflowHost = navView.TopNavMenuItemsOverflowHost;

			var template = navView.Template;
			navView.Template = null;
			navView.Template = template;
			navView.ApplyTemplate();

			Assert.NotSame(oldHost, navView.TopNavMenuItemsHost);
			Assert.NotSame(oldOverflowHost, navView.TopNavMenuItemsOverflowHost);
			Assert.Null(oldHost.ItemsSource);
			Assert.Null(oldOverflowHost.ItemsSource);
		}

		// Tabs with one ShellContent each and then lastTab, in a tab bar narrow enough
		// to push the last tabs into the overflow menu
		async Task RunTabBarOverflowMenuTest(Tab lastTab, Func<Shell, MauiNavigationView, WButton, Task> runTest, int singleTabCount = 7, double tabBarWidth = 400)
		{
			SetupBuilder();

			var shell = await CreateShellAsync((shell) =>
			{
				var tabBar = new TabBar();
				for (int i = 1; i <= singleTabCount; i++)
				{
					tabBar.Items.Add(new Tab()
					{
						Title = $"Tab {i}",
						Items = { new ShellContent() { Content = new ContentPage() } }
					});
				}

				tabBar.Items.Add(lastTab);
				shell.Items.Add(tabBar);
			});

			await CreateHandlerAndAddToWindow<ShellHandler>(shell, async (handler) =>
			{
				var navView = shell.CurrentItem.Handler.PlatformView as MauiNavigationView;
				var overflowButton = navView.GetDescendantByName<WButton>("TopNavOverflowButton");

				navView.Width = tabBarWidth;
				await AssertEventually(() => overflowButton.Visibility == UI.Xaml.Visibility.Visible, message: "The tab bar has no overflow menu");

				try
				{
					await runTest(shell, navView, overflowButton);
				}
				finally
				{
					// Invoking a nested tab queues WinUI's ShowHideChildren on CompositionTarget.Rendering.
					// Navigation can finish synchronously, before that callback uses the tab's live template.
					await WaitForCompositionRendering();

					// The test can apply the template again, so look the button up again
					var flyout = navView.GetDescendantByName<WButton>("TopNavOverflowButton")?.Flyout;
					if (flyout?.IsOpen == true)
					{
						var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
						void OnClosed(object sender, object args) => closed.TrySetResult();

						flyout.Closed += OnClosed;
						try
						{
							flyout.Hide();
							await closed.Task.WaitAsync(TimeSpan.FromSeconds(5));
						}
						finally
						{
							flyout.Closed -= OnClosed;
						}
					}

					// Closing the flyout can queue more native rendering work; keep the window alive for it.
					await WaitForCompositionRendering();
				}
			});
		}

		static async Task WaitForCompositionRendering()
		{
			var rendered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			void OnRendering(object sender, object args) => rendered.TrySetResult();

			UI.Xaml.Media.CompositionTarget.Rendering += OnRendering;
			try
			{
				await rendered.Task.WaitAsync(TimeSpan.FromSeconds(5));
			}
			finally
			{
				UI.Xaml.Media.CompositionTarget.Rendering -= OnRendering;
			}
		}

		static async Task<WNavigationViewItem> OpenOverflowMenuAndGetItem(NavigationView navView, WButton overflowButton, BaseShellItem shellItem)
		{
			// Clicking a tab without sub tabs closes the menu, wait for that before opening it again
			await AssertEventually(() => !overflowButton.Flyout.IsOpen, message: "The overflow menu did not close");
			overflowButton.Flyout.ShowAt(overflowButton);

			WNavigationViewItem item = null;
			await AssertEventually(() => (item = GetOverflowMenuItem(navView, shellItem)) is not null, message: $"\"{shellItem.Title}\" is not in the overflow menu");
			return item;
		}

		static WNavigationViewItem GetOverflowMenuItem(NavigationView navView, BaseShellItem shellItem) =>
			WVisualTreeHelper.GetOpenPopupsForXamlRoot(navView.XamlRoot)
				.Where(popup => popup.Child is not null)
				.SelectMany(popup => popup.Child.GetChildren<WNavigationViewItem>())
				.FirstOrDefault(item => IsNavigationViewItemFor(item, shellItem));

		static bool IsNavigationViewItemFor(WNavigationViewItem item, BaseShellItem shellItem) =>
			(item?.DataContext as NavigationViewItemViewModel)?.Data == shellItem;

		// Clicking such a tab hides the menu, which only closes its popup. WinUI ignores ShowAt for the same menu
		// until the menu has unloaded and raised Closed, so wait for Closed before the menu is opened again.
		static async Task ClickOverflowMenuItemThatClosesMenu(WButton overflowButton, WNavigationViewItem item)
		{
			var closed = false;
			void OnClosed(object sender, object e) => closed = true;

			overflowButton.Flyout.Closed += OnClosed;
			try
			{
				ClickNavigationViewItem(item);
				await AssertEventually(() => closed, message: "The overflow menu did not close");
			}
			finally
			{
				overflowButton.Flyout.Closed -= OnClosed;
			}
		}

		// Same path as a mouse click. The automation peer doesn't report the Invoke pattern, but it implements it.
		static void ClickNavigationViewItem(WNavigationViewItem item) =>
			((IInvokeProvider)FrameworkElementAutomationPeer.CreatePeerForElement(item)).Invoke();

		[Fact(DisplayName = "Disabled tab added dynamically after appearance inherits TabBarDisabledColor (Windows)")]
		public async Task DynamicallyAddedDisabledTabInheritsTabBarDisabledColor()
		{
			SetupBuilder();

			var disabledColor = Color.FromArgb("#FF00FF00");

			var tab1 = new ShellContent
			{
				Route = "Tab1",
				Title = "Tab1",
				Content = new ContentPage(),
				Icon = "white_tab.png"
			};

			var shell = await CreateShellAsync((shell) =>
			{
				Shell.SetTabBarDisabledColor(shell, disabledColor);
				shell.Items.Add(new TabBar() { Items = { tab1 } });
			});

			await CreateHandlerAndAddToWindow<ShellHandler>(shell, async (handler) =>
			{
				// The appearance observer has fired and _shellAppearanceElement is set.
				// Add a disabled tab after the Shell handler has been initialized.
				var tab2 = new ShellContent
				{
					Route = "Tab2",
					Title = "Tab2",
					Content = new ContentPage(),
					Icon = "white_tab.png",
					IsEnabled = false
				};

				((TabBar)shell.Items[0]).Items.Add(tab2);

				var navigationView = GetTabBarItems(shell.CurrentSection);
				NavigationViewItemViewModel disabledItem = null;


				var found = await WaitUntilAsync(() =>
		{
			disabledItem = GetNavigationViewItem(navigationView, tab2);

			return disabledItem is not null &&
				HasDisabledColor(disabledItem, disabledColor);
		});

				Assert.True(
			found,
			"The dynamically added disabled tab should use TabBarDisabledColor.");


				Assert.NotNull(disabledItem);
				Assert.True(
					HasDisabledColor(disabledItem!, disabledColor),
					"The dynamically added disabled tab should use TabBarDisabledColor.");
			});
		}

		static async Task<bool> WaitUntilAsync(
			Func<bool> condition,
			int timeoutMilliseconds = 5000)
		{
			var start = DateTime.UtcNow;

			while (DateTime.UtcNow - start <
				   TimeSpan.FromMilliseconds(timeoutMilliseconds))
			{
				if (condition())
					return true;

				await Task.Delay(100);
			}

			return condition();
		}

		static NavigationViewItemViewModel GetNavigationViewItem(
			NavigationView navigationView,
			BaseShellItem item) =>
			(navigationView.MenuItemsSource as
				IEnumerable<NavigationViewItemViewModel>)?
				.FirstOrDefault(viewModel => viewModel.Data == item);

		static bool HasDisabledColor(
			NavigationViewItemViewModel item,
			Color expectedColor) =>
			HasColor(item.DisabledForeground, expectedColor) &&
			HasColor(item.Foreground, expectedColor) &&
			HasColor(item.Icon?.Foreground, expectedColor);

		static bool HasColor(
			Microsoft.UI.Xaml.Media.Brush brush,
			Color expectedColor) =>
			brush is Microsoft.UI.Xaml.Media.SolidColorBrush solidColorBrush &&
			expectedColor.Equals(solidColorBrush.Color.ToColor());

		NavigationView GetTabBarItems(ShellSection section)
		{
			var shellItemHandler = section.FindParentOfType<Shell>().CurrentItem.Handler as ShellItemHandler;
			var navView = shellItemHandler.PlatformView as MauiNavigationView;

			return navView;
		}

		async Task ValidateTabBarIconColor(
			ShellSection item,
			Color iconColor,
			bool hasColor)
		{
			if (hasColor)
			{
				await AssertionExtensions.AssertTabItemIconContainsColor(GetTabBarItems(item),
					item.Title, iconColor, item.FindMauiContext());
			}
			else
			{
				await AssertionExtensions.AssertTabItemIconDoesNotContainColor(GetTabBarItems(item),
					item.Title, iconColor, item.FindMauiContext());
			}
		}

		async Task ValidateTabBarTextColor(
				ShellSection item,
				Color textColor,
				bool hasColor)
		{
			if (hasColor)
			{
				await AssertionExtensions.AssertTabItemTextContainsColor(GetTabBarItems(item),
					item.Title, textColor, item.FindMauiContext());
			}
			else
			{
				await AssertionExtensions.AssertTabItemTextDoesNotContainColor(GetTabBarItems(item),
					item.Title, textColor, item.FindMauiContext());
			}
		}
	}
}
