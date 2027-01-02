using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Handlers;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Hosting;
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
		public async Task PrependedDisplayModeMappingCanDisconnectShellItemHandler()
		{
			SetupBuilder();
			var tabs = new DisconnectingTabBar
			{
				Items = { new ShellContent { Content = new ContentPage() }, new ShellContent { Content = new ContentPage() } },
			};
			var shell = await CreateShellAsync(shell => shell.Items.Add(tabs));
			await CreateHandlerAndAddToWindow(shell, () =>
			{
				Assert.IsType<ShellItemHandler>(tabs.Handler);
				Shell.SetTabBarDisplayMode(tabs, TabBarDisplayMode.Sidebar);
				Assert.Null(tabs.Handler);
				return Task.CompletedTask;
			});
		}

		sealed class DisconnectingTabBar : TabBar, IPropertyMapperView
		{
			PropertyMapper IPropertyMapperView.GetPropertyMapperOverrides()
			{
				var mapper = new PropertyMapper<ShellItem, ShellItemHandler>(ShellItemHandler.Mapper);
				mapper.PrependToMapping(Shell.TabBarDisplayModeProperty.PropertyName, (handler, item) =>
				{
					if (Shell.GetTabBarDisplayMode(item) == TabBarDisplayMode.Sidebar)
						((IElementHandler)handler).DisconnectHandler();
				});
				return mapper;
			}
		}

		[Fact]
		public async Task SidebarBackgroundChangesDoNotReplaceForegroundResources()
		{
			await RunShellTabBarTests(shell =>
			{
				Shell.SetTabBarDisplayMode(shell, TabBarDisplayMode.Sidebar);
				Shell.SetTabBarForegroundColor(shell, Colors.Purple);
			}, async shell =>
			{
				const string key = "NavigationViewSelectionIndicatorForeground";
				var nav = Assert.IsType<MauiNavigationView>(shell.CurrentItem.Handler.PlatformView);
				await AssertEventually(() => nav.PaneContentGrid?.Resources.ContainsKey(key) == true);
				var indicator = nav.PaneContentGrid.Resources[key];

				Shell.SetTabBarBackgroundColor(shell, Colors.Pink);
				Assert.Equal(Colors.Pink.ToWindowsColor(),
					Assert.IsType<UI.Xaml.Media.SolidColorBrush>(nav.PaneContentGrid.Background).Color);
				Assert.Same(indicator, nav.PaneContentGrid.Resources[key]);

				Shell.SetTabBarForegroundColor(shell, Colors.Orange);
				Assert.NotSame(indicator, nav.PaneContentGrid.Resources[key]);
			});
		}

		[Theory]
		[InlineData(839, UI.Xaml.Controls.NavigationViewPaneDisplayMode.Top)]
		[InlineData(840, UI.Xaml.Controls.NavigationViewPaneDisplayMode.Left)]
		[InlineData(1024, UI.Xaml.Controls.NavigationViewPaneDisplayMode.Left)]
		public async Task AutomaticTabBarAdaptsToAvailableWidth(double width, UI.Xaml.Controls.NavigationViewPaneDisplayMode expected)
		{
			await RunShellTabBarTests(shell => Shell.SetTabBarDisplayMode(shell, TabBarDisplayMode.Automatic),
				async shell =>
				{
					var nav = (MauiNavigationView)shell.CurrentItem.Handler.PlatformView;
					var selected = nav.SelectedItem;
					nav.Width = nav.MinWidth = nav.MaxWidth = width;
					await AssertEventually(() => nav.ActualWidth == width && nav.PaneDisplayMode == expected);
					Assert.Same(selected, nav.SelectedItem);

					nav.Width = nav.MinWidth = nav.MaxWidth = 500;
					await AssertEventually(() => nav.ActualWidth == 500 &&
						nav.PaneDisplayMode == UI.Xaml.Controls.NavigationViewPaneDisplayMode.Top);
					Assert.Same(selected, nav.SelectedItem);
				});
		}

		[Fact]
		public async Task SidebarForegroundChangesKeepBackgroundBrush()
		{
			await RunShellTabBarTests(shell =>
			{
				Shell.SetTabBarDisplayMode(shell, TabBarDisplayMode.Sidebar);
				Shell.SetTabBarBackgroundColor(shell, Colors.Purple);
			}, async shell =>
			{
				var nav = Assert.IsType<MauiNavigationView>(shell.CurrentItem.Handler.PlatformView);
				await AssertEventually(() => nav.PaneContentGrid?.Background is not null);
				var background = nav.PaneContentGrid.Background;

				Shell.SetTabBarForegroundColor(shell, Colors.Orange);
				Shell.SetTabBarForegroundColor(shell, Colors.Green);

				Assert.Same(background, nav.PaneContentGrid.Background);
			});
		}

		[Fact]
		public async Task SidebarBackgroundCallbackCanDisconnectHandler()
		{
			await RunShellTabBarTests(shell => Shell.SetTabBarDisplayMode(shell, TabBarDisplayMode.Sidebar), async shell =>
			{
				var item = shell.CurrentItem;
				var handler = item.Handler;
				var nav = Assert.IsType<MauiNavigationView>(handler.PlatformView);
				await AssertEventually(() => nav.PaneContentGrid is not null);
				var pane = nav.PaneContentGrid;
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
					Shell.SetTabBarBackgroundColor(shell, Colors.Pink);
					Assert.True(disconnected);
					Assert.Null(item.Handler);
				}
				finally
				{
					pane.UnregisterPropertyChangedCallback(UI.Xaml.Controls.Grid.BackgroundProperty, token);
				}
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task SidebarBackgroundCallbackKeepsNewerForeground(bool callbackOnTopArea)
		{
			await RunShellTabBarTests(shell =>
			{
				Shell.SetTabBarDisplayMode(shell, TabBarDisplayMode.Sidebar);
				Shell.SetTabBarForegroundColor(shell, Colors.Orange);
			}, async shell =>
			{
				const string key = "NavigationViewSelectionIndicatorForeground";
				var nav = Assert.IsType<MauiNavigationView>(shell.CurrentItem.Handler.PlatformView);
				await AssertEventually(() => nav.PaneContentGrid?.Resources.ContainsKey(key) == true && nav.TopNavArea is not null);
				var pane = nav.PaneContentGrid;
				UI.Xaml.Controls.Panel area = callbackOnTopArea ? nav.TopNavArea : pane;
				var backgroundProperty = callbackOnTopArea ? UI.Xaml.Controls.StackPanel.BackgroundProperty : UI.Xaml.Controls.Grid.BackgroundProperty;
				bool updated = false;
				long token = area.RegisterPropertyChangedCallback(backgroundProperty, (_, _) =>
				{
					if (updated)
						return;
					updated = true;
					Shell.SetTabBarForegroundColor(shell, Colors.Green);
				});
				try
				{
					Shell.SetTabBarBackgroundColor(shell, Colors.Pink);
					Assert.True(updated);
					Assert.Equal(Colors.Green.ToWindowsColor(), Assert.IsType<UI.Xaml.Media.SolidColorBrush>(pane.Resources[key]).Color);
					Assert.Equal(Colors.Green.ToWindowsColor(), Assert.IsType<UI.Xaml.Media.SolidColorBrush>(nav.TopNavArea.Resources[key]).Color);
				}
				finally
				{
					area.UnregisterPropertyChangedCallback(backgroundProperty, token);
				}
			});
		}

		[Fact]
		public async Task TabBarDisplayModePreservesSelectionAndVisibility()
		{
			await RunShellTabBarTests(shell => Shell.SetTabBarDisplayMode(shell, TabBarDisplayMode.Sidebar),
				shell =>
				{
					var nav = (MauiNavigationView)shell.CurrentItem.Handler.PlatformView;
					Assert.Equal(UI.Xaml.Controls.NavigationViewPaneDisplayMode.Left, nav.PaneDisplayMode);
					shell.CurrentItem.CurrentItem = shell.CurrentItem.Items[1];
					var selected = nav.SelectedItem;

					Shell.SetTabBarDisplayMode(shell.CurrentItem, TabBarDisplayMode.TabBar);
					Assert.Equal(UI.Xaml.Controls.NavigationViewPaneDisplayMode.Top, nav.PaneDisplayMode);
					Assert.Same(selected, nav.SelectedItem);

					shell.CurrentItem.ClearValue(Shell.TabBarDisplayModeProperty);
					Assert.Equal(UI.Xaml.Controls.NavigationViewPaneDisplayMode.Left, nav.PaneDisplayMode);
					Shell.SetTabBarIsVisible(shell.CurrentPage, false);
					Assert.Equal(UI.Xaml.Controls.NavigationViewPaneDisplayMode.LeftMinimal, nav.PaneDisplayMode);
					Shell.SetTabBarIsVisible(shell.CurrentPage, true);
					Assert.Equal(UI.Xaml.Controls.NavigationViewPaneDisplayMode.Left, nav.PaneDisplayMode);
					Assert.Same(selected, nav.SelectedItem);
					return Task.CompletedTask;
				});
		}

		[Fact]
		public async Task HidingTabsDuringSidebarModeChangeKeepsPaneClosed()
		{
			await RunShellTabBarTests(_ => { }, shell =>
			{
				var item = shell.CurrentItem;
				var nav = Assert.IsType<MauiNavigationView>(item.Handler.PlatformView);
				nav.IsPaneOpen = false;
				bool hidden = false;
				long token = nav.RegisterPropertyChangedCallback(NavigationView.PaneDisplayModeProperty, (_, _) =>
				{
					if (hidden || nav.PaneDisplayMode != UI.Xaml.Controls.NavigationViewPaneDisplayMode.Left)
						return;

					hidden = true;
					Shell.SetTabBarIsVisible(shell.CurrentPage, false);
				});
				try
				{
					Shell.SetTabBarDisplayMode(item, TabBarDisplayMode.Sidebar);

					Assert.True(hidden);
					Assert.Equal(UI.Xaml.Controls.NavigationViewPaneDisplayMode.LeftMinimal, nav.PaneDisplayMode);
					Assert.False(nav.IsPaneOpen);
				}
				finally
				{
					nav.UnregisterPropertyChangedCallback(NavigationView.PaneDisplayModeProperty, token);
				}
				return Task.CompletedTask;
			});
		}

		[Fact]
		public async Task ReturningToDefaultDuringTopModeChangePreservesPaneToggle()
		{
			await RunShellTabBarTests(_ => { }, shell =>
			{
				var item = shell.CurrentItem;
				var nav = Assert.IsType<MauiNavigationView>(item.Handler.PlatformView);
				nav.IsPaneToggleButtonVisible = true;
				Shell.SetTabBarDisplayMode(shell, TabBarDisplayMode.Sidebar);
				Assert.False(nav.IsPaneToggleButtonVisible);

				long token = nav.RegisterPropertyChangedCallback(NavigationView.PaneDisplayModeProperty, (_, _) =>
				{
					if (nav.PaneDisplayMode == UI.Xaml.Controls.NavigationViewPaneDisplayMode.Top)
						Shell.SetTabBarDisplayMode(item, TabBarDisplayMode.Default);
				});
				try
				{
					Shell.SetTabBarDisplayMode(shell, TabBarDisplayMode.TabBar);

					Assert.Equal<TabBarDisplayMode?>(TabBarDisplayMode.Default, Shell.GetTabBarDisplayMode(item));
					Assert.Equal(UI.Xaml.Controls.NavigationViewPaneDisplayMode.Top, nav.PaneDisplayMode);
					Assert.True(nav.IsPaneToggleButtonVisible);
				}
				finally
				{
					nav.UnregisterPropertyChangedCallback(NavigationView.PaneDisplayModeProperty, token);
				}
				return Task.CompletedTask;
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task ReturningToDefaultRestoresShellPaneToggleLocalState(bool useBinding)
		{
			await RunShellTabBarTests(_ => { }, shell =>
			{
				var nav = Assert.IsType<MauiNavigationView>(shell.CurrentItem.Handler.PlatformView);
				var source = new UI.Xaml.Controls.ToggleSwitch { IsOn = true };
				var property = NavigationView.IsPaneToggleButtonVisibleProperty;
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

				Shell.SetTabBarDisplayMode(shell, TabBarDisplayMode.Sidebar);
				Assert.False(nav.IsPaneToggleButtonVisible);
				Shell.SetTabBarDisplayMode(shell, TabBarDisplayMode.Default);
				if (useBinding)
				{
					Assert.Same(binding, nav.GetBindingExpression(property)?.ParentBinding);
					Assert.True(nav.IsPaneToggleButtonVisible);
					source.IsOn = false;
					Assert.False(nav.IsPaneToggleButtonVisible);
				}
				else
					Assert.Same(UI.Xaml.DependencyProperty.UnsetValue, nav.ReadLocalValue(property));
				return Task.CompletedTask;
			});
		}

		[Fact]
		public async Task DefaultTabBarVisibilityRefreshDoesNotResetNativePane()
		{
			await RunShellTabBarTests(shell => Shell.SetTabBarIsVisible(shell.CurrentPage, false),
				shell =>
				{
					var handler = shell.CurrentItem.Handler;
					var nav = Assert.IsType<MauiNavigationView>(handler.PlatformView);
					nav.IsPaneToggleButtonVisible = true;
					nav.IsPaneOpen = true;

					handler.UpdateValue(Shell.TabBarIsVisibleProperty.PropertyName);

					Assert.Equal(UI.Xaml.Controls.NavigationViewPaneDisplayMode.LeftMinimal, nav.PaneDisplayMode);
					Assert.True(nav.IsPaneToggleButtonVisible);
					Assert.True(nav.IsPaneOpen);
					return Task.CompletedTask;
				});
		}

		[Fact]
		public async Task DefaultTabBarVisibilityRetainsNativeBackground()
		{
			await RunShellTabBarTests(shell => Shell.SetTabBarBackgroundColor(shell, Colors.Blue), async shell =>
			{
				var nav = Assert.IsType<MauiNavigationView>(shell.CurrentItem.Handler.PlatformView);
				await AssertEventually(() => nav.TopNavArea is not null);
				nav.UpdateTopNavAreaBackground(new SolidPaint(Colors.Purple));
				var background = nav.TopNavArea.Background;

				Shell.SetTabBarIsVisible(shell.CurrentPage, false);
				Shell.SetTabBarIsVisible(shell.CurrentPage, true);

				Assert.Same(background, nav.TopNavArea.Background);
			});
		}

		[Fact]
		public async Task ReturningToDefaultTabBarRestoresNativePaneCustomization()
		{
			await RunShellTabBarTests(_ => { }, shell =>
			{
				var item = shell.CurrentItem;
				var nav = Assert.IsType<MauiNavigationView>(item.Handler.PlatformView);
				nav.IsPaneToggleButtonVisible = true;
				nav.IsPaneOpen = false;

				Shell.SetTabBarDisplayMode(item, TabBarDisplayMode.Sidebar);
				Assert.False(nav.IsPaneToggleButtonVisible);
				Assert.True(nav.IsPaneOpen);

				Shell.SetTabBarIsVisible(shell.CurrentPage, false);
				Shell.SetTabBarDisplayMode(item, TabBarDisplayMode.Default);
				Assert.Equal(UI.Xaml.Controls.NavigationViewPaneDisplayMode.LeftMinimal, nav.PaneDisplayMode);

				Shell.SetTabBarIsVisible(shell.CurrentPage, true);
				Assert.Equal(UI.Xaml.Controls.NavigationViewPaneDisplayMode.Top, nav.PaneDisplayMode);
				Assert.True(nav.IsPaneToggleButtonVisible);
				Assert.False(nav.IsPaneOpen);
				return Task.CompletedTask;
			});
		}

		[Fact]
		public async Task ReturningToDefaultRestoresNativeTabAppearance()
		{
			await RunShellTabBarTests(shell =>
			{
				Shell.SetTabBarBackgroundColor(shell, Colors.Blue);
				Shell.SetTabBarForegroundColor(shell, Colors.Orange);
			}, async shell =>
			{
				const string indicatorKey = "NavigationViewSelectionIndicatorForeground";
				var item = shell.CurrentItem;
				var nav = Assert.IsType<MauiNavigationView>(item.Handler.PlatformView);
				await AssertEventually(() => nav.TopNavArea is not null && nav.PaneContentGrid is not null);
				var pane = nav.PaneContentGrid;
				nav.UpdateTopNavAreaBackground(new SolidPaint(Colors.Purple));
				var topBackground = nav.TopNavArea.Background;
				var brush = new UI.Xaml.Media.SolidColorBrush(Colors.Green.ToWindowsColor());
				pane.Resources[indicatorKey] = brush;
				var binding = new UI.Xaml.Data.Binding { Source = brush };
				pane.SetBinding(UI.Xaml.Controls.Grid.BackgroundProperty, binding);

				Shell.SetTabBarDisplayMode(item, TabBarDisplayMode.Sidebar);
				Assert.NotSame(brush, pane.Resources[indicatorKey]);
				Assert.Equal(Colors.Blue.ToWindowsColor(),
					Assert.IsType<UI.Xaml.Media.SolidColorBrush>(pane.Background).Color);

				Shell.SetTabBarDisplayMode(item, TabBarDisplayMode.Default);
				Assert.Same(topBackground, nav.TopNavArea.Background);
				Assert.Same(binding, pane.GetBindingExpression(UI.Xaml.Controls.Grid.BackgroundProperty)?.ParentBinding);
				Assert.Same(brush, pane.Resources[indicatorKey]);

				Shell.SetTabBarDisplayMode(item, TabBarDisplayMode.Sidebar);
				var liveBrush = new UI.Xaml.Media.SolidColorBrush(Colors.Pink.ToWindowsColor());
				pane.Resources[indicatorKey] = liveBrush;
				var liveBinding = new UI.Xaml.Data.Binding { Source = liveBrush };
				pane.SetBinding(UI.Xaml.Controls.Grid.BackgroundProperty, liveBinding);

				Shell.SetTabBarDisplayMode(item, TabBarDisplayMode.Default);
				Assert.Same(liveBinding, pane.GetBindingExpression(UI.Xaml.Controls.Grid.BackgroundProperty)?.ParentBinding);
				Assert.Same(liveBrush, pane.Resources[indicatorKey]);
			});
		}

		[Fact]
		public async Task ReenteringSidebarDuringBackgroundRestorationReappliesShellAppearance()
		{
			await RunShellTabBarTests(shell =>
			{
				Shell.SetTabBarBackgroundColor(shell, Colors.Blue);
				Shell.SetTabBarForegroundColor(shell, Colors.Orange);
			}, async shell =>
			{
				const string key = "NavigationViewSelectionIndicatorForeground";
				var item = shell.CurrentItem;
				var nav = Assert.IsType<MauiNavigationView>(item.Handler.PlatformView);
				await AssertEventually(() => nav.PaneContentGrid is not null);
				var pane = nav.PaneContentGrid;
				var property = UI.Xaml.Controls.Grid.BackgroundProperty;
				var nativeBackground = new UI.Xaml.Media.SolidColorBrush(Colors.Purple.ToWindowsColor());
				var nativeIndicator = new UI.Xaml.Media.SolidColorBrush(Colors.Green.ToWindowsColor());
				var binding = new UI.Xaml.Data.Binding { Source = nativeBackground };
				pane.SetBinding(property, binding);
				pane.Resources[key] = nativeIndicator;
				Shell.SetTabBarDisplayMode(shell, TabBarDisplayMode.Sidebar);

				var reentered = false;
				var token = pane.RegisterPropertyChangedCallback(property, (_, _) =>
				{
					if (reentered || !ReferenceEquals(pane.Background, nativeBackground))
						return;
					reentered = true;
					Shell.SetTabBarDisplayMode(item, TabBarDisplayMode.Sidebar);
				});
				try
				{
					Shell.SetTabBarDisplayMode(shell, TabBarDisplayMode.Default);
					Assert.True(reentered);
					Assert.Equal(UI.Xaml.Controls.NavigationViewPaneDisplayMode.Left, nav.PaneDisplayMode);
					Assert.Equal(Colors.Blue.ToWindowsColor(), Assert.IsType<UI.Xaml.Media.SolidColorBrush>(pane.Background).Color);
					Assert.Equal(Colors.Orange.ToWindowsColor(), Assert.IsType<UI.Xaml.Media.SolidColorBrush>(pane.Resources[key]).Color);

					Shell.SetTabBarDisplayMode(item, TabBarDisplayMode.Default);
					Assert.Equal(UI.Xaml.Controls.NavigationViewPaneDisplayMode.Top, nav.PaneDisplayMode);
					Assert.Same(binding, pane.GetBindingExpression(property)?.ParentBinding);
					Assert.Same(nativeBackground, pane.Background);
					Assert.Same(nativeIndicator, pane.Resources[key]);
				}
				finally
				{
					pane.UnregisterPropertyChangedCallback(property, token);
				}
			});
		}

		[Fact]
		public async Task ReapplyingNavigationViewTemplateReplaysShellSidebarAppearance()
		{
			await RunShellTabBarTests(shell =>
			{
				Shell.SetTabBarDisplayMode(shell, TabBarDisplayMode.Sidebar);
				Shell.SetTabBarBackgroundColor(shell, Colors.Blue);
				Shell.SetTabBarForegroundColor(shell, Colors.Orange);
			}, async shell =>
			{
				const string key = "NavigationViewSelectionIndicatorForeground";
				var nav = Assert.IsType<MauiNavigationView>(shell.CurrentItem.Handler.PlatformView);
				await AssertEventually(() => nav.PaneContentGrid?.Background is UI.Xaml.Media.SolidColorBrush);
				var original = nav.PaneContentGrid;
				var template = nav.Template;
				nav.Template = null;
				nav.Template = template;
				nav.ApplyTemplate();
				await AssertEventually(() => nav.PaneContentGrid is not null && !ReferenceEquals(original, nav.PaneContentGrid));
				Assert.Equal(Colors.Blue.ToWindowsColor(), Assert.IsType<UI.Xaml.Media.SolidColorBrush>(nav.PaneContentGrid.Background).Color);
				Assert.Equal(Colors.Orange.ToWindowsColor(), Assert.IsType<UI.Xaml.Media.SolidColorBrush>(nav.PaneContentGrid.Resources[key]).Color);
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task ClearingShellForegroundRestoresNativeSidebarIndicator(bool useMergedDictionary)
		{
			await RunShellTabBarTests(_ => { }, async shell =>
			{
				const string key = "NavigationViewSelectionIndicatorForeground";
				var nav = Assert.IsType<MauiNavigationView>(shell.CurrentItem.Handler.PlatformView);
				await AssertEventually(() => nav.PaneContentGrid is not null);
				var resources = nav.PaneContentGrid.Resources;
				var native = new UI.Xaml.Media.SolidColorBrush(Colors.Green.ToWindowsColor());
				var source = resources;
				if (useMergedDictionary)
				{
					resources.Remove(key);
					source = new UI.Xaml.ResourceDictionary();
					resources.MergedDictionaries.Add(source);
				}
				source[key] = native;

				Shell.SetTabBarForegroundColor(shell, Colors.Orange);
				Shell.SetTabBarDisplayMode(shell, TabBarDisplayMode.Sidebar);
				Assert.Equal(Colors.Orange.ToWindowsColor(), Assert.IsType<UI.Xaml.Media.SolidColorBrush>(resources[key]).Color);

				shell.ClearValue(Shell.TabBarForegroundColorProperty);
				Assert.Equal(UI.Xaml.Controls.NavigationViewPaneDisplayMode.Left, nav.PaneDisplayMode);
				Assert.Same(native, resources[key]);
				if (useMergedDictionary)
				{
					var replacement = new UI.Xaml.Media.SolidColorBrush(Colors.Purple.ToWindowsColor());
					source[key] = replacement;
					Assert.Same(replacement, resources[key]);
				}
			});
		}

		[Fact]
		public async Task ClearingShellBackgroundRestoresNativeSidebarBinding()
		{
			await RunShellTabBarTests(_ => { }, async shell =>
			{
				var nav = Assert.IsType<MauiNavigationView>(shell.CurrentItem.Handler.PlatformView);
				await AssertEventually(() => nav.PaneContentGrid is not null);
				var pane = nav.PaneContentGrid;
				var property = UI.Xaml.Controls.Grid.BackgroundProperty;
				var native = new UI.Xaml.Media.SolidColorBrush(Colors.Green.ToWindowsColor());
				var binding = new UI.Xaml.Data.Binding { Source = native };
				pane.SetBinding(property, binding);

				Shell.SetTabBarBackgroundColor(shell, Colors.Orange);
				Shell.SetTabBarDisplayMode(shell, TabBarDisplayMode.Sidebar);
				Assert.Equal(Colors.Orange.ToWindowsColor(), Assert.IsType<UI.Xaml.Media.SolidColorBrush>(pane.Background).Color);

				shell.ClearValue(Shell.TabBarBackgroundColorProperty);
				Assert.Equal(UI.Xaml.Controls.NavigationViewPaneDisplayMode.Left, nav.PaneDisplayMode);
				Assert.Same(binding, pane.GetBindingExpression(property)?.ParentBinding);
				Assert.Same(native, pane.Background);
			});
		}

		[Fact]
		public async Task TabBarVisibilityRefreshUsesDisplayModeMapping()
		{
			SetupBuilder();
			var shell = await CreateShellAsync(shell =>
			{
				Shell.SetTabBarDisplayMode(shell, TabBarDisplayMode.Sidebar);
				shell.Items.Add(new SidebarToggleTabBar
				{
					AutomationId = "sidebar",
					Items =
					{
						new ShellContent { Content = new ContentPage() },
						new ShellContent { Content = new ContentPage() },
					}
				});
			});

			await CreateHandlerAndAddToWindow<ShellHandler>(shell, _ =>
			{
				var nav = Assert.IsType<MauiNavigationView>(shell.CurrentItem.Handler.PlatformView);
				Assert.True(nav.IsPaneToggleButtonVisible);
				Shell.SetTabBarIsVisible(shell.CurrentPage, false);
				Assert.Empty(NativeAutomationProperties.GetAutomationId(nav) ?? string.Empty);
				Shell.SetTabBarIsVisible(shell.CurrentPage, true);
				Assert.Equal(UI.Xaml.Controls.NavigationViewPaneDisplayMode.Left, nav.PaneDisplayMode);
				Assert.True(nav.IsPaneToggleButtonVisible);
				Assert.Equal("sidebar", NativeAutomationProperties.GetAutomationId(nav));
				return Task.CompletedTask;
			});
		}

		sealed class SidebarToggleTabBar : TabBar, IPropertyMapperView
		{
			PropertyMapper IPropertyMapperView.GetPropertyMapperOverrides()
			{
				var mapper = new PropertyMapper<ShellItem, ShellItemHandler>(ShellItemHandler.Mapper);
				mapper.AppendToMapping(Shell.TabBarDisplayModeProperty.PropertyName, (handler, _) =>
				{
					if (handler.PlatformView is MauiNavigationView
						{ PaneDisplayMode: UI.Xaml.Controls.NavigationViewPaneDisplayMode.Left } nav)
						nav.IsPaneToggleButtonVisible = true;
				});
				return mapper;
			}
		}

		[Fact]
		public async Task AutomaticTabBarCanDisconnectDuringResize()
		{
			SetupBuilder(builder => builder.ConfigureMauiHandlers(handlers =>
				handlers.AddHandler<ShellItem>(_ => new DisconnectOnResizeShellItemHandler())));
			var shell = await CreateShellAsync(shell =>
			{
				Shell.SetTabBarDisplayMode(shell, TabBarDisplayMode.Automatic);
				shell.Items.Add(new TabBar
				{
					Items =
					{
						new ShellContent { Content = new ContentPage() },
						new ShellContent { Content = new ContentPage() }
					}
				});
			});

			await CreateHandlerAndAddToWindow<ShellHandler>(shell, async _ =>
			{
				var handler = Assert.IsType<DisconnectOnResizeShellItemHandler>(shell.CurrentItem.Handler);
				var nav = Assert.IsType<MauiNavigationView>(handler.PlatformView);
				handler.DisconnectOnNextResize = true;
				nav.Width = nav.MinWidth = nav.MaxWidth = nav.ActualWidth == 500 ? 900 : 500;

				await AssertEventually(() => ((IElementHandler)handler).VirtualView is null);
			});
		}

		sealed class DisconnectOnResizeShellItemHandler : ShellItemHandler
		{
			public bool DisconnectOnNextResize { get; set; }

			protected override void ConnectHandler(WFrameworkElement platformView)
			{
				platformView.SizeChanged += DisconnectDuringResize;
				base.ConnectHandler(platformView);
			}

			protected override void DisconnectHandler(WFrameworkElement platformView)
			{
				platformView.SizeChanged -= DisconnectDuringResize;
				base.DisconnectHandler(platformView);
			}

			void DisconnectDuringResize(object sender, UI.Xaml.SizeChangedEventArgs args)
			{
				if (DisconnectOnNextResize)
					((IElementHandler)this).DisconnectHandler();
			}
		}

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

		[Fact]
		public async Task InvokingInactiveTabAndSiblingKeepsRetainedShellStack()
		{
			SetupBuilder();
			var homeRoot = new ContentPage();
			var settingsRoot = new ContentPage();
			var home = new Tab
			{
				Title = "Home", Route = "home",
				Items = { new ShellContent { Title = "Home", Route = "homeRoot", Content = homeRoot } }
			};
			var general = new ShellContent { Title = "General", Route = "general", Content = settingsRoot };
			var advanced = new ShellContent { Title = "Advanced", Route = "advanced", Content = new ContentPage() };
			var settings = new Tab { Title = "Settings", Route = "settings", Items = { general, advanced } };
			var tabs = new TabBar { Route = "tabs", Items = { home, settings } };
			var shell = await CreateShellAsync(s => s.Items.Add(tabs));

			await CreateHandlerAndAddToWindow<ShellHandler>(shell, async _ =>
			{
				await OnLoadedAsync(homeRoot);
				var navView = Assert.IsType<MauiNavigationView>(tabs.Handler.PlatformView);
				async Task<WNavigationViewItem> GetTabAsync(BaseShellItem item)
				{
					WNavigationViewItem container = null;
					await AssertEventually(() => (container = GetPopupMenuItem(navView, item) ??
						navView.GetChildren<WNavigationViewItem>()
							.FirstOrDefault(candidate => IsNavigationViewItemFor(candidate, item) && candidate.IsLoaded)) is not null,
						message: $"WinUI did not realize {item.Title}.");
					Assert.True(container.SelectsOnInvoked);
					return container;
				}

				ClickNavigationViewItem(await GetTabAsync(settings));
				await AssertEventually(() => tabs.CurrentItem == settings && shell.CurrentPage == settingsRoot);
				var first = new ContentPage();
				var second = new ContentPage();
				var detailPath = $"{Routing.GetRoute(first)}/{Routing.GetRoute(second)}";
				await shell.Navigation.PushAsync(first, animated: false);
				await shell.Navigation.PushAsync(second, animated: false);
				Assert.Equal($"//tabs/settings/general/{detailPath}", shell.CurrentState.Location.OriginalString);

				ClickNavigationViewItem(await GetTabAsync(home));
				await AssertEventually(() => tabs.CurrentItem == home && shell.CurrentPage == homeRoot);
				Assert.Equal(new Page[] { null, first, second }, settings.Stack);

				var proposals = new List<ShellNavigatingEventArgs>();
				var notifications = new List<ShellNavigatedEventArgs>();
				shell.Navigating += (_, args) => proposals.Add(args);
				shell.Navigated += (_, args) => notifications.Add(args);

				ClickNavigationViewItem(await GetTabAsync(settings));
				await AssertEventually(() => tabs.CurrentItem == settings);
				await WaitForCompositionRendering();
				Assert.Same(second, shell.CurrentPage);
				Assert.Same(settingsRoot, general.Content);
				Assert.Equal(new Page[] { null, first, second }, shell.Navigation.NavigationStack);
				var sectionChange = Assert.Single(proposals);
				Assert.Equal(ShellNavigationSource.ShellSectionChanged, sectionChange.Source);
				Assert.Equal($"//tabs/settings/general/{detailPath}", sectionChange.Target.Location.OriginalString);

				proposals.Clear();
				(await GetTabAsync(settings)).IsExpanded = true;
				ClickNavigationViewItem(await GetTabAsync(advanced));
				await AssertEventually(() => settings.CurrentItem == advanced);
				await WaitForCompositionRendering();
				Assert.Same(second, shell.CurrentPage);
				var contentChange = Assert.Single(proposals);
				Assert.Equal(ShellNavigationSource.ShellContentChanged, contentChange.Source);
				Assert.Equal($"//tabs/settings/advanced/{detailPath}", contentChange.Target.Location.OriginalString);
				Assert.Equal(new Page[] { null, first, second }, shell.Navigation.NavigationStack);
				Assert.DoesNotContain(notifications, args => args.Source is ShellNavigationSource.Pop or ShellNavigationSource.PopToRoot);
			});
		}

		[Fact]
		public async Task InvokingActiveTabHeaderWithSelectedChildPopsToRoot()
		{
			SetupBuilder();
			var root = new ContentPage();
			var general = new ShellContent { Title = "General", Route = "general", Content = root };
			var settings = new Tab
			{
				Title = "Settings",
				Route = "settings",
				Items = { general, new ShellContent { Title = "Advanced", Route = "advanced", Content = new ContentPage() } }
			};
			var tabs = new TabBar
			{
				Route = "tabs",
				Items = { settings, new Tab { Title = "Home", Items = { new ShellContent { Content = new ContentPage() } } } }
			};
			var shell = await CreateShellAsync(s => s.Items.Add(tabs));

			await CreateHandlerAndAddToWindow<ShellHandler>(shell, async _ =>
			{
				await OnLoadedAsync(root);
				var first = new ContentPage();
				var second = new ContentPage();
				var detailPath = $"{Routing.GetRoute(first)}/{Routing.GetRoute(second)}";
				await shell.Navigation.PushAsync(first, animated: false);
				await shell.Navigation.PushAsync(second, animated: false);
				Assert.Same(second, shell.CurrentPage);
				var navView = Assert.IsType<MauiNavigationView>(tabs.Handler.PlatformView);
				WNavigationViewItem header = null;
				await AssertEventually(() =>
					(header = navView.GetChildren<WNavigationViewItem>()
						.FirstOrDefault(item => IsNavigationViewItemFor(item, settings) && item.IsLoaded)) is not null &&
					navView.SelectedItem is NavigationViewItemViewModel selected && ReferenceEquals(selected.Data, general),
					message: "WinUI did not realize the active Settings header with General selected.");
				Assert.True(header.SelectsOnInvoked);

				var proposals = new List<ShellNavigatingEventArgs>();
				var notifications = new List<ShellNavigatedEventArgs>();
				shell.Navigating += (_, args) => proposals.Add(args);
				shell.Navigated += (_, args) => notifications.Add(args);

				ClickNavigationViewItem(header);
				await AssertEventually(() => notifications.Count != 0 && shell.CurrentPage == root);
				var proposal = Assert.Single(proposals);
				Assert.Equal(ShellNavigationSource.ShellSectionChanged, proposal.Source);
				Assert.Equal($"//tabs/settings/general/{detailPath}", proposal.Current.Location.OriginalString);
				Assert.Equal("//tabs/settings/general", proposal.Target.Location.OriginalString);
				Assert.Equal(ShellNavigationSource.PopToRoot, Assert.Single(notifications).Source);
				Assert.Single(shell.Navigation.NavigationStack);
				Assert.Same(general, settings.CurrentItem);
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
			await AssertEventually(() => (item = GetPopupMenuItem(navView, shellItem)) is not null, message: $"\"{shellItem.Title}\" is not in the overflow menu");
			return item;
		}

		static WNavigationViewItem GetPopupMenuItem(NavigationView navView, BaseShellItem shellItem) =>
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
