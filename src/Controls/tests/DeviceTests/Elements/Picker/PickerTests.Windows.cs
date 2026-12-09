using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Threading.Tasks;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Platform;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Automation.Provider;
using Microsoft.UI.Xaml.Markup;
using Microsoft.UI.Xaml.Media;
using Xunit;
using AutomationProperties = Microsoft.UI.Xaml.Automation.AutomationProperties;
using ContentPresenter = Microsoft.UI.Xaml.Controls.ContentPresenter;
using WGrid = Microsoft.UI.Xaml.Controls.Grid;
using static Microsoft.Maui.DeviceTests.AssertHelpers;

namespace Microsoft.Maui.DeviceTests
{
	public partial class PickerTests : ControlsHandlerTestBase
	{
		[Fact]
		public async Task PickerInheritsApplicationComboBoxStyle()
		{
			await InvokeOnMainThreadAsync(async () =>
			{
				var resources = UI.Xaml.Application.Current.Resources;
				var hasOriginalStyle = resources.TryGetValue(typeof(ComboBox), out var originalStyle);
				var style = new UI.Xaml.Style(typeof(ComboBox));
				style.Setters.Add(new UI.Xaml.Setter
				{
					Property = UI.Xaml.Controls.Control.CornerRadiusProperty,
					Value = new UI.Xaml.CornerRadius(12)
				});
				resources[typeof(ComboBox)] = style;

				try
				{
					var picker = new Picker { Items = { "One" } };
					var handler = CreateHandler<PickerHandler>(picker);
					var host = new StackPanel { Children = { handler.PlatformView } };

					await host.AttachAndRun(async () =>
					{
						await AssertEventually(() => handler.PlatformView.IsLoaded);
						Assert.Equal(new UI.Xaml.CornerRadius(12), handler.PlatformView.CornerRadius);
					}, MauiContext);
				}
				finally
				{
					if (hasOriginalStyle)
						resources[typeof(ComboBox)] = originalStyle!;
					else
						resources.Remove(typeof(ComboBox));
				}
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task PickerRestoresImplicitComboBoxStyleAfterClearingExplicitStyle(bool scoped) =>
			InvokeOnMainThreadAsync(async () =>
			{
				var resources = UI.Xaml.Application.Current.Resources;
				var hasOriginalStyle = resources.TryGetValue(typeof(ComboBox), out var originalStyle);
				var applicationStyle = CreateStyle(12);
				var implicitStyle = scoped ? CreateStyle(24) : applicationStyle;
				var implicitRadius = new UI.Xaml.CornerRadius(scoped ? 24 : 12);
				var handler = CreateHandler<PickerHandler>(new Picker());
				var native = handler.PlatformView;
				var explicitStyle = CreateStyle(36);
				var host = new WGrid { Children = { native } };
				if (scoped)
					host.Resources[typeof(ComboBox)] = implicitStyle;

				resources[typeof(ComboBox)] = applicationStyle;
				try
				{
					await host.AttachAndRun(async () =>
					{
						await AssertEventually(HasImplicitStyle);
						native.Style = explicitStyle;
						Assert.Equal(new UI.Xaml.CornerRadius(36), native.CornerRadius);

						native.ClearValue(UI.Xaml.FrameworkElement.StyleProperty);
						Assert.Same(implicitStyle, native.Style);
						Assert.Equal(implicitRadius, native.CornerRadius);

						native.Style = explicitStyle;
						native.ClearValue(UI.Xaml.FrameworkElement.StyleProperty);
						var source = new ComboBox { Style = CreateStyle(48) };
						native.SetBinding(UI.Xaml.FrameworkElement.StyleProperty, new UI.Xaml.Data.Binding
						{
							Source = source,
							Path = new UI.Xaml.PropertyPath(nameof(ComboBox.Style))
						});
						var dispatched = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
						Assert.True(native.DispatcherQueue.TryEnqueue(() => dispatched.SetResult()));
						await dispatched.Task.WaitAsync(TimeSpan.FromSeconds(5));
						Assert.NotNull(native.GetBindingExpression(UI.Xaml.FrameworkElement.StyleProperty));
						Assert.Equal(new UI.Xaml.CornerRadius(48), native.CornerRadius);
					}, MauiContext);
				}
				finally
				{
					if (hasOriginalStyle)
						resources[typeof(ComboBox)] = originalStyle!;
					else
						resources.Remove(typeof(ComboBox));
				}

				bool HasImplicitStyle() =>
					ReferenceEquals(native.Style, implicitStyle) && native.CornerRadius.Equals(implicitRadius);

				static UI.Xaml.Style CreateStyle(double radius)
				{
					var style = new UI.Xaml.Style(typeof(ComboBox));
					style.Setters.Add(new UI.Xaml.Setter
					{
						Property = UI.Xaml.Controls.Control.CornerRadiusProperty,
						Value = new UI.Xaml.CornerRadius(radius)
					});
					return style;
				}
			});

		[Fact]
		public Task PickerPrefersNearestScopedComboBoxStyle() =>
			VerifyApplicationStylePrecedence(explicitStyle: false);

		[Fact]
		public Task PickerPreservesExplicitApplicationComboBoxStyle() =>
			VerifyApplicationStylePrecedence(explicitStyle: true);

		Task VerifyApplicationStylePrecedence(bool explicitStyle)
		{
			return InvokeOnMainThreadAsync(async () =>
			{
				var resources = UI.Xaml.Application.Current.Resources;
				var hasOriginalStyle = resources.TryGetValue(typeof(ComboBox), out var originalStyle);
				var applicationStyle = new UI.Xaml.Style(typeof(ComboBox));
				applicationStyle.Setters.Add(new UI.Xaml.Setter
				{
					Property = UI.Xaml.Controls.Control.CornerRadiusProperty,
					Value = new UI.Xaml.CornerRadius(12)
				});
				resources[typeof(ComboBox)] = applicationStyle;

				try
				{
					var scopedStyle = new UI.Xaml.Style(typeof(ComboBox));
					scopedStyle.Setters.Add(new UI.Xaml.Setter
					{
						Property = UI.Xaml.Controls.Control.CornerRadiusProperty,
						Value = new UI.Xaml.CornerRadius(24)
					});
					var picker = new Picker { Items = { "One" } };
					var handler = CreateHandler<PickerHandler>(picker);
					if (explicitStyle)
						handler.PlatformView.Style = applicationStyle;
					var host = new StackPanel { Children = { handler.PlatformView } };
					host.Resources[typeof(ComboBox)] = scopedStyle;

					await host.AttachAndRun(async () =>
					{
						await AssertEventually(() => handler.PlatformView.IsLoaded);
						if (explicitStyle)
							Assert.Same(applicationStyle, handler.PlatformView.Style);
						else
							Assert.Same(scopedStyle, handler.PlatformView.Style);
						Assert.Equal(new UI.Xaml.CornerRadius(explicitStyle ? 12 : 24), handler.PlatformView.CornerRadius);
					}, MauiContext);
				}
				finally
				{
					if (hasOriginalStyle)
						resources[typeof(ComboBox)] = originalStyle!;
					else
						resources.Remove(typeof(ComboBox));
				}
			});
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(true, true)]
		public Task PickerUsesExplicitOrNewScopedStyleOnReattach(bool setExplicitStyle, bool restoreEffectiveStyle) =>
			InvokeOnMainThreadAsync(async () =>
			{
				var handler = CreateHandler<PickerHandler>(new Picker { Items = { "One" } });
				var native = handler.PlatformView;
				var styleA = CreateRadiusStyle(12);
				var firstHost = new StackPanel { Children = { native } };
				firstHost.Resources[typeof(ComboBox)] = styleA;
				var styleB = CreateRadiusStyle(24);
				var secondHost = new StackPanel();
				secondHost.Resources[typeof(ComboBox)] = styleB;
				var root = new StackPanel { Children = { firstHost, secondHost } };
				await root.AttachAndRun(async () =>
				{
					await AssertEventually(() => native.IsLoaded);
					Assert.Equal(new UI.Xaml.CornerRadius(12), native.CornerRadius);
					var effectiveStyle = native.Style;
					Assert.NotNull(effectiveStyle);
					var saved = restoreEffectiveStyle ? effectiveStyle : CreateRadiusStyle(36);
					if (restoreEffectiveStyle)
						native.Style = native.Style;
					else if (setExplicitStyle)
						native.Style = saved;

					firstHost.Children.Remove(native);
					await AssertEventually(() => !native.IsLoaded);
					secondHost.Children.Add(native);
					await AssertEventually(() => native.IsLoaded);
					if (setExplicitStyle)
						Assert.Same(saved, native.Style);
					else
						Assert.Same(styleB, native.Style);
					Assert.Equal(new UI.Xaml.CornerRadius(!setExplicitStyle ? 24 : restoreEffectiveStyle ? 12 : 36), native.CornerRadius);

					if (restoreEffectiveStyle)
					{
						native.ClearValue(UI.Xaml.FrameworkElement.StyleProperty);
						await AssertEventually(() => ReferenceEquals(native.Style, styleB) &&
							native.CornerRadius.Equals(new UI.Xaml.CornerRadius(24)));
					}
				}, MauiContext);

				static UI.Xaml.Style CreateRadiusStyle(double radius)
				{
					var style = new UI.Xaml.Style(typeof(ComboBox));
					style.Setters.Add(new UI.Xaml.Setter
					{
						Property = UI.Xaml.Controls.Control.CornerRadiusProperty,
						Value = new UI.Xaml.CornerRadius(radius)
					});
					return style;
				}
			});

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task PickerPreservesExplicitComboBoxStyleOverScopedStyle(bool bindStyle) =>
			InvokeOnMainThreadAsync(async () =>
			{
				var handler = CreateHandler<PickerHandler>(new Picker());
				var native = handler.PlatformView;
				var selection = new ComboBox { Style = CreateStyle(12) };
				if (bindStyle)
				{
					native.SetBinding(UI.Xaml.FrameworkElement.StyleProperty, new UI.Xaml.Data.Binding
					{
						Source = selection,
						Path = new UI.Xaml.PropertyPath(nameof(ComboBox.Style)),
						Mode = UI.Xaml.Data.BindingMode.OneWay
					});
				}
				else
				{
					native.Style = selection.Style;
				}

				var host = new StackPanel { Children = { native } };
				host.Resources[typeof(ComboBox)] = CreateStyle(24);
				await host.AttachAndRun(async () =>
				{
					await AssertEventually(() => native.IsLoaded);
					Assert.Equal(new UI.Xaml.CornerRadius(12), native.CornerRadius);
					if (bindStyle)
					{
						Assert.NotNull(native.GetBindingExpression(UI.Xaml.FrameworkElement.StyleProperty));
						selection.Style = CreateStyle(36);
						await AssertEventually(() => native.CornerRadius.Equals(new UI.Xaml.CornerRadius(36)));
					}
				}, MauiContext);

				static UI.Xaml.Style CreateStyle(double radius)
				{
					var style = new UI.Xaml.Style(typeof(ComboBox));
					style.Setters.Add(new UI.Xaml.Setter
					{
						Property = UI.Xaml.Controls.Control.CornerRadiusProperty,
						Value = new UI.Xaml.CornerRadius(radius)
					});
					return style;
				}
			});

		[Theory]
		[InlineData(false, false)]
		[InlineData(false, true)]
		[InlineData(true, false)]
		[InlineData(true, true)]
		public async Task WindowsClearButtonPreservesOpenState(bool open, bool rtl)
		{
			var selection = new WindowsPickerSelection();
			var picker = new Picker
			{
				Items = { "One", "Two" },
				IsClearButtonVisible = true,
				WidthRequest = 240,
				FlowDirection = rtl ? FlowDirection.RightToLeft : FlowDirection.LeftToRight
			};
			picker.SetBinding(Picker.SelectedIndexProperty,
				new Binding(nameof(WindowsPickerSelection.SelectedIndex), BindingMode.TwoWay, source: selection));
			var selectionChanges = 0;
			picker.SelectedIndexChanged += (_, _) => selectionChanges++;

			await AttachAndRun<PickerHandler>(picker, async handler =>
			{
				var native = Assert.IsType<MauiPicker>(handler.PlatformView);
				await AssertEventually(() => native.ClearButton?.IsLoaded == true);
				Assert.Equal(UI.Xaml.Visibility.Visible, native.ClearButton.Visibility);
				Assert.False(string.IsNullOrEmpty(AutomationProperties.GetName(native.ClearButton)));
				Assert.Equal(rtl ? UI.Xaml.FlowDirection.RightToLeft : UI.Xaml.FlowDirection.LeftToRight, native.FlowDirection);
				native.UpdateLayout();
				var presenter = native.GetDescendantByName<ContentPresenter>("ContentPresenter");
				// Compare physical positions outside the picker's mirrored RTL coordinate space.
				var root = native.XamlRoot.Content;
				var presenterBounds = presenter.TransformToVisual(root).TransformBounds(
					new global::Windows.Foundation.Rect(0, 0, presenter.ActualWidth, presenter.ActualHeight));
				var buttonBounds = native.ClearButton.TransformToVisual(root).TransformBounds(
					new global::Windows.Foundation.Rect(0, 0, native.ClearButton.ActualWidth, native.ClearButton.ActualHeight));
				Assert.True(native.ClearButton.ActualWidth >= 32);
				Assert.True(rtl ? buttonBounds.Right <= presenterBounds.Left : presenterBounds.Right <= buttonBounds.Left);

				if (open)
				{
					picker.IsOpen = true;
					await AssertEventually(() => native.PopupClearButton?.IsLoaded == true);
				}

				try
				{
					var button = open ? native.PopupClearButton : native.ClearButton;
					var peer = new ButtonAutomationPeer(button);
					Assert.IsAssignableFrom<IInvokeProvider>(peer.GetPattern(PatternInterface.Invoke)).Invoke();
					await AssertEventually(() => picker.SelectedIndex == -1);

					Assert.Null(picker.SelectedItem);
					Assert.Equal(-1, selection.SelectedIndex);
					Assert.Equal(-1, native.SelectedIndex);
					Assert.Equal(1, selectionChanges);
					Assert.Equal(open, native.IsDropDownOpen);
					Assert.Equal(open, picker.IsOpen);
					Assert.Equal(UI.Xaml.Visibility.Collapsed, native.ClearButton.Visibility);
					Assert.Equal(UI.Xaml.Visibility.Collapsed, native.PopupClearButton.Visibility);

					picker.IsOpen = false;
					Assert.Equal(-1, picker.SelectedIndex);
					selection.SelectedIndex = 0;
					Assert.Equal(0, native.SelectedIndex);
					Assert.Equal(UI.Xaml.Visibility.Visible, native.ClearButton.Visibility);
				}
				finally
				{
					picker.IsOpen = false;
				}
			});
		}

		[Fact]
		public async Task WindowsClearSelectionPersistsAfterClosingDropDown()
		{
			var selection = new WindowsPickerSelection();
			var picker = new Picker
			{
				Items = { "One", "Two" },
				IsClearButtonVisible = true
			};
			picker.SetBinding(Picker.SelectedIndexProperty,
				new Binding(nameof(WindowsPickerSelection.SelectedIndex), BindingMode.TwoWay, source: selection));

			await AttachAndRun<PickerHandler>(picker, async handler =>
			{
				var native = Assert.IsType<MauiPicker>(handler.PlatformView);
				await AssertEventually(() => native.ClearButton?.IsLoaded == true);
				picker.IsOpen = true;
				await AssertEventually(() => native.PopupClearButton?.IsLoaded == true);

				try
				{
					var peer = new ButtonAutomationPeer(native.PopupClearButton);
					Assert.IsAssignableFrom<IInvokeProvider>(peer.GetPattern(PatternInterface.Invoke)).Invoke();
					await AssertEventually(() => picker.SelectedIndex == -1);

					Assert.Null(picker.SelectedItem);
					Assert.Equal(-1, selection.SelectedIndex);
					Assert.Equal(-1, native.SelectedIndex);

					picker.IsOpen = false;
					await AssertEventually(() => !native.IsDropDownOpen);

					Assert.Equal(-1, native.SelectedIndex);
					Assert.Equal(-1, picker.SelectedIndex);
					Assert.Null(picker.SelectedItem);
					Assert.Equal(-1, selection.SelectedIndex);
				}
				finally
				{
					picker.IsOpen = false;
				}
			});
		}

		class WindowsPickerSelection : BindableObject
		{
			int _selectedIndex = 1;

			public int SelectedIndex
			{
				get => _selectedIndex;
				set
				{
					if (_selectedIndex == value)
						return;

					_selectedIndex = value;
					OnPropertyChanged();
				}
			}
		}

		[Fact]
		public async Task WindowsClearButtonRestoresTemplateOnOptOutAndDisconnect()
		{
			var picker = new Picker { Items = { "One", "Two" }, SelectedIndex = 1 };
			await AttachAndRun<PickerHandler>(picker, async handler =>
			{
				var native = Assert.IsType<MauiPicker>(handler.PlatformView);
				await AssertEventually(() => native.IsLoaded);
				Assert.Null(native.ClearButton);
				var presenter = native.GetDescendantByName<ContentPresenter>("ContentPresenter");
				var originalParent = VisualTreeHelper.GetParent(presenter);

				picker.IsClearButtonVisible = true;
				Assert.NotNull(native.ClearButton);
				Assert.NotSame(originalParent, VisualTreeHelper.GetParent(presenter));
				picker.IsEnabled = false;
				Assert.False(native.ClearButton.IsEnabled);
				Assert.False(native.PopupClearButton.IsEnabled);
				picker.IsEnabled = true;
				Assert.True(native.ClearButton.IsEnabled);

				picker.SelectedIndex = -1;
				Assert.Equal(UI.Xaml.Visibility.Collapsed, native.ClearButton.Visibility);
				picker.SelectedIndex = 1;
				picker.Items.RemoveAt(1);
				Assert.Equal(0, picker.SelectedIndex);
				Assert.Equal(UI.Xaml.Visibility.Visible, native.ClearButton.Visibility);
				Assert.Equal(UI.Xaml.Visibility.Visible, native.PopupClearButton.Visibility);
				picker.Items.Clear();
				Assert.Equal(-1, picker.SelectedIndex);
				Assert.Equal(UI.Xaml.Visibility.Collapsed, native.ClearButton.Visibility);
				Assert.Equal(UI.Xaml.Visibility.Collapsed, native.PopupClearButton.Visibility);
				picker.Items.Add("One");
				picker.SelectedIndex = 0;
				Assert.Equal(UI.Xaml.Visibility.Visible, native.ClearButton.Visibility);

				picker.IsClearButtonVisible = false;
				Assert.Null(native.ClearButton);
				Assert.Null(native.PopupClearButton);
				Assert.Same(originalParent, VisualTreeHelper.GetParent(presenter));
				picker.IsClearButtonVisible = true;
				((IElementHandler)handler).DisconnectHandler();
				Assert.Null(native.ClearButton);
				Assert.Null(native.PopupClearButton);
				Assert.Null(native.ClearSelectionRequested);
				Assert.Same(originalParent, VisualTreeHelper.GetParent(presenter));
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task WindowsClearButtonsPreserveTemplateGridBindings(bool replacePopupChild)
		{
			var picker = new Picker { Items = { "One", "Two" }, SelectedIndex = 0 };
			await AttachAndRun<PickerHandler>(picker, async handler =>
			{
				var native = Assert.IsType<MauiPicker>(handler.PlatformView);
				await AssertEventually(() => native.IsLoaded);
				native.Template = (UI.Xaml.Controls.ControlTemplate)XamlReader.Load("""
					<ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
					                 xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
					                 TargetType="ComboBox">
					    <Grid>
					        <Grid.RowDefinitions>
					            <RowDefinition />
					            <RowDefinition />
					            <RowDefinition />
					            <RowDefinition />
					        </Grid.RowDefinitions>
					        <Grid.ColumnDefinitions>
					            <ColumnDefinition />
					            <ColumnDefinition />
					            <ColumnDefinition />
					            <ColumnDefinition />
					        </Grid.ColumnDefinitions>
					        <ContentPresenter x:Name="ContentPresenter"
					                          Grid.Row="{Binding SelectedIndex}" Grid.Column="{Binding SelectedIndex}"
					                          Grid.RowSpan="{Binding SelectedIndex}" Grid.ColumnSpan="{Binding SelectedIndex}"
					                          Canvas.ZIndex="{Binding SelectedIndex}" />
					        <Popup x:Name="Popup">
					            <Border x:Name="PopupBorder">
					                <ScrollViewer x:Name="ScrollViewer">
					                    <ItemsPresenter />
					                </ScrollViewer>
					            </Border>
					        </Popup>
					    </Grid>
					</ControlTemplate>
					""");
				var source = new ComboBox { ItemsSource = new[] { "Zero", "One", "Two" }, SelectedIndex = 2 };
				native.DataContext = source;
				native.ApplyTemplate();
				var presenter = native.GetDescendantByName<ContentPresenter>("ContentPresenter");
				var originalParent = Assert.IsType<WGrid>(VisualTreeHelper.GetParent(presenter));
				var popup = Assert.IsType<UI.Xaml.Controls.Primitives.Popup>(originalParent.Children[1]);
				var popupBorder = Assert.IsType<UI.Xaml.Controls.Border>(popup.Child);
				var popupContent = Assert.IsType<ScrollViewer>(popupBorder.Child);
				popupContent.SetBinding(WGrid.RowProperty, new UI.Xaml.Data.Binding
				{
					Source = source,
					Path = new UI.Xaml.PropertyPath(nameof(ComboBox.SelectedIndex))
				});
				await AssertEventually(() => GetPlacement(presenter) == (2, 2, 2, 2, 2) && WGrid.GetRow(popupContent) == 2);

				picker.IsClearButtonVisible = true;
				var host = Assert.IsType<WGrid>(VisualTreeHelper.GetParent(native.ClearButton));
				Assert.NotSame(popupContent, popupBorder.Child);
				Assert.Same(originalParent, VisualTreeHelper.GetParent(host));
				Assert.NotNull(presenter.GetBindingExpression(WGrid.ColumnProperty));
				Assert.NotNull(popupContent.GetBindingExpression(WGrid.RowProperty));
				Assert.Equal((2, 2, 2, 2, 2), GetPlacement(host));
				source.SelectedIndex = 1;
				await AssertEventually(() => GetPlacement(host) == (1, 1, 1, 1, 1) && WGrid.GetRow(popupContent) == 1);

				var replacement = replacePopupChild ? new ScrollViewer() : null;
				if (replacement is not null)
					popupBorder.Child = replacement;

				picker.IsClearButtonVisible = false;
				Assert.Same(originalParent, VisualTreeHelper.GetParent(presenter));
				Assert.Same(replacement ?? popupContent, popupBorder.Child);
				if (replacement is not null)
					Assert.Null(VisualTreeHelper.GetParent(popupContent));
				Assert.NotNull(presenter.GetBindingExpression(WGrid.ColumnProperty));
				Assert.NotNull(presenter.GetBindingExpression(Canvas.ZIndexProperty));
				Assert.NotNull(popupContent.GetBindingExpression(WGrid.RowProperty));
				source.SelectedIndex = 2;
				await AssertEventually(() => GetPlacement(presenter) == (2, 2, 2, 2, 2) && WGrid.GetRow(popupContent) == 2);
				Assert.Equal((1, 1, 1, 1, 1), GetPlacement(host));

				static (int Row, int Column, int RowSpan, int ColumnSpan, int ZIndex) GetPlacement(UI.Xaml.FrameworkElement element) =>
					(WGrid.GetRow(element), WGrid.GetColumn(element), WGrid.GetRowSpan(element), WGrid.GetColumnSpan(element), Canvas.GetZIndex(element));
			});
		}

		[Fact]
		public async Task WindowsClearButtonsPreserveTemplateCanvasBindings()
		{
			var picker = new Picker { Items = { "One", "Two" }, SelectedIndex = 0 };
			await AttachAndRun<PickerHandler>(picker, async handler =>
			{
				var native = Assert.IsType<MauiPicker>(handler.PlatformView);
				await AssertEventually(() => native.IsLoaded);
				native.Template = (UI.Xaml.Controls.ControlTemplate)XamlReader.Load("""
					<ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
					                 xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
					                 TargetType="ComboBox">
					    <Canvas>
					        <ContentPresenter x:Name="ContentPresenter"
					                          Canvas.Left="{Binding SelectedIndex}" Canvas.Top="{Binding SelectedIndex}"
					                          Canvas.ZIndex="{Binding SelectedIndex}" />
					        <Popup x:Name="Popup">
					            <Border x:Name="PopupBorder">
					                <ScrollViewer x:Name="ScrollViewer">
					                    <ItemsPresenter />
					                </ScrollViewer>
					            </Border>
					        </Popup>
					    </Canvas>
					</ControlTemplate>
					""");
				var source = new ComboBox { ItemsSource = new[] { "Zero", "One", "Two" }, SelectedIndex = 2 };
				native.DataContext = source;
				native.ApplyTemplate();
				var presenter = native.GetDescendantByName<ContentPresenter>("ContentPresenter");
				var canvas = Assert.IsType<Canvas>(VisualTreeHelper.GetParent(presenter));
				await AssertEventually(() => GetPlacement(presenter) == (2d, 2d, 2));

				picker.IsClearButtonVisible = true;
				var host = Assert.IsType<WGrid>(VisualTreeHelper.GetParent(native.ClearButton));
				Assert.Same(canvas, VisualTreeHelper.GetParent(host));
				Assert.Equal((2d, 2d, 2), GetPlacement(host));
				Assert.NotNull(presenter.GetBindingExpression(Canvas.LeftProperty));

				source.SelectedIndex = 1;
				await AssertEventually(() => GetPlacement(host) == (1d, 1d, 1));

				picker.IsClearButtonVisible = false;
				Assert.Same(canvas, VisualTreeHelper.GetParent(presenter));
				Assert.NotNull(presenter.GetBindingExpression(Canvas.LeftProperty));
				source.SelectedIndex = 2;
				await AssertEventually(() => GetPlacement(presenter) == (2d, 2d, 2));
				Assert.Equal((1d, 1d, 1), GetPlacement(host));

				static (double Left, double Top, int ZIndex) GetPlacement(UI.Xaml.FrameworkElement element) =>
					(Canvas.GetLeft(element), Canvas.GetTop(element), Canvas.GetZIndex(element));
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task WindowsClearButtonsForwardBoundPanelPlacement(bool useWrapGrid)
		{
			var picker = new Picker { Items = { "One", "Two" }, SelectedIndex = 0 };
			await AttachAndRun<PickerHandler>(picker, async handler =>
			{
				var native = Assert.IsType<MauiPicker>(handler.PlatformView);
				await AssertEventually(() => native.IsLoaded);
				var panel = useWrapGrid ? "VariableSizedWrapGrid" : "StackPanel";
				var spans = useWrapGrid
					? """VariableSizedWrapGrid.RowSpan="{Binding SelectedIndex}" VariableSizedWrapGrid.ColumnSpan="{Binding SelectedIndex}" """
					: string.Empty;
				native.Template = (UI.Xaml.Controls.ControlTemplate)XamlReader.Load($$"""
					<ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
					                 xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
					                 TargetType="ComboBox">
					    <{{panel}}>
					        <ContentPresenter x:Name="ContentPresenter"
					                          Canvas.ZIndex="{Binding SelectedIndex}" {{spans}} />
					        <Popup x:Name="Popup">
					            <Border x:Name="PopupBorder">
					                <ScrollViewer x:Name="ScrollViewer">
					                    <ItemsPresenter />
					                </ScrollViewer>
					            </Border>
					        </Popup>
					    </{{panel}}>
					</ControlTemplate>
					""");
				var source = new ComboBox { ItemsSource = new[] { "Zero", "One", "Two" }, SelectedIndex = 2 };
				native.DataContext = source;
				native.ApplyTemplate();
				var presenter = native.GetDescendantByName<ContentPresenter>("ContentPresenter");
				var parent = Assert.IsAssignableFrom<Panel>(VisualTreeHelper.GetParent(presenter));
				await AssertEventually(() => HasPlacement(presenter, 2));

				picker.IsClearButtonVisible = true;
				var host = Assert.IsType<WGrid>(VisualTreeHelper.GetParent(native.ClearButton));
				Assert.Same(parent, VisualTreeHelper.GetParent(host));
				Assert.True(HasPlacement(host, 2));

				source.SelectedIndex = 1;
				await AssertEventually(() => HasPlacement(host, 1));

				picker.IsClearButtonVisible = false;
				Assert.Same(parent, VisualTreeHelper.GetParent(presenter));
				Assert.NotNull(presenter.GetBindingExpression(Canvas.ZIndexProperty));
				source.SelectedIndex = 2;
				await AssertEventually(() => HasPlacement(presenter, 2));
				Assert.True(HasPlacement(host, 1));

				bool HasPlacement(UI.Xaml.FrameworkElement element, int value) =>
					Canvas.GetZIndex(element) == value && (!useWrapGrid ||
						(VariableSizedWrapGrid.GetRowSpan(element) == value && VariableSizedWrapGrid.GetColumnSpan(element) == value));
			});
		}

		[Fact]
		public async Task WindowsClearButtonsRejectRelativePanelWithoutChangingTemplate()
		{
			var picker = new Picker { Items = { "One" }, SelectedIndex = 0 };
			await AttachAndRun<PickerHandler>(picker, async handler =>
			{
				var native = Assert.IsType<MauiPicker>(handler.PlatformView);
				await AssertEventually(() => native.IsLoaded);
				native.Template = (UI.Xaml.Controls.ControlTemplate)XamlReader.Load("""
					<ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
					                 xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
					                 TargetType="ComboBox">
					    <RelativePanel>
					        <ContentPresenter x:Name="ContentPresenter" Width="48"
					                          RelativePanel.AlignRightWithPanel="True" />
					        <Border RelativePanel.AlignLeftWith="ContentPresenter" />
					        <Popup x:Name="Popup">
					            <Border x:Name="PopupBorder">
					                <ScrollViewer x:Name="ScrollViewer">
					                    <ItemsPresenter />
					                </ScrollViewer>
					            </Border>
					        </Popup>
					    </RelativePanel>
					</ControlTemplate>
					""");
				native.ApplyTemplate();
				var presenter = native.GetDescendantByName<ContentPresenter>("ContentPresenter");
				var panel = Assert.IsType<RelativePanel>(VisualTreeHelper.GetParent(presenter));
				var sibling = panel.Children[1];
				var popup = Assert.IsType<UI.Xaml.Controls.Primitives.Popup>(panel.Children[2]);
				var border = Assert.IsType<UI.Xaml.Controls.Border>(popup.Child);
				var popupContent = border.Child;

				var error = Assert.Throws<NotSupportedException>(() => { picker.IsClearButtonVisible = true; });
				Assert.Contains(nameof(RelativePanel), error.Message, StringComparison.Ordinal);
				Assert.Same(presenter, panel.Children[0]);
				Assert.Same(sibling, panel.Children[1]);
				Assert.True(RelativePanel.GetAlignRightWithPanel(presenter));
				Assert.Same(popupContent, border.Child);
				Assert.Null(native.ClearButton);
				Assert.Null(native.PopupClearButton);
			});
		}

		[Fact]
		public async Task WindowsClearButtonsAreRecreatedWhenTemplateChanges()
		{
			var picker = new Picker
			{
				Items = { "One", "Two" },
				SelectedIndex = 1,
				IsClearButtonVisible = true
			};
			await AttachAndRun<PickerHandler>(picker, async handler =>
			{
				var native = Assert.IsType<MauiPicker>(handler.PlatformView);
				await AssertEventually(() => native.ClearButton?.IsLoaded == true);
				var originalTemplate = native.Template;
				var oldButton = native.ClearButton;
				native.Template = (UI.Xaml.Controls.ControlTemplate)XamlReader.Load("""
					<ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
					                 xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
					                 TargetType="ComboBox">
					    <Grid>
					        <ContentPresenter x:Name="ContentPresenter" />
					        <Popup x:Name="Popup">
					            <Border x:Name="PopupBorder">
					                <ScrollViewer x:Name="ScrollViewer">
					                    <ItemsPresenter />
					                </ScrollViewer>
					            </Border>
					        </Popup>
					    </Grid>
					</ControlTemplate>
					""");
				native.ApplyTemplate();
				Assert.NotSame(oldButton, native.ClearButton);
				Assert.NotNull(native.PopupClearButton);
				native.Template = originalTemplate;
				native.ApplyTemplate();
				Assert.NotNull(native.ClearButton);
				Assert.Equal(UI.Xaml.Visibility.Visible, native.ClearButton.Visibility);
				Assert.Equal(1, picker.SelectedIndex);
			});
		}

		[Fact(DisplayName = "HorizontalOptions Initializes Correctly")]
		public async Task HorizontalOptionsInitializesCorrectly()
		{
			var items = new ObservableCollection<string>()
			{
				"Item 1",
				"Item 2"
			};

			Picker picker = new Picker()
			{
				HorizontalOptions = LayoutOptions.End,
				ItemsSource = items,
				SelectedIndex = 0
			};

			var handler = await CreateHandlerAsync<PickerHandler>(picker);

			await InvokeOnMainThreadAsync(() => Assert.Equal(UI.Xaml.HorizontalAlignment.Right, GetPlatformHorizontalOptions(handler.PlatformView)));

		}

		[Fact(DisplayName = "VerticalOptions Initializes Correctly")]
		public async Task VerticalOptionsInitializesCorrectly()
		{
			var items = new ObservableCollection<string>()
			{
				"Item 1",
				"Item 2"
			};

			Picker picker = new Picker()
			{
				VerticalOptions = LayoutOptions.End,
				ItemsSource = items,
				SelectedIndex = 0
			};

			var handler = await CreateHandlerAsync<PickerHandler>(picker);

			await InvokeOnMainThreadAsync(() => Assert.Equal(UI.Xaml.VerticalAlignment.Bottom, GetPlatformVerticalOptions(handler.PlatformView)));
		}

		protected Task<string> GetPlatformControlText(ComboBox platformView)
		{
			return InvokeOnMainThreadAsync(() =>
			{
				// these will only work if you've attached the combobox to a window
				var textBlock =
					platformView
						.GetDescendantByName<UI.Xaml.Controls.ContentPresenter>("ContentPresenter")
						?.GetFirstDescendant<TextBlock>();

				if (textBlock != null)
					return textBlock.Text;

				return platformView.SelectedItem?.ToString();
			});
		}

		UI.Xaml.HorizontalAlignment GetPlatformHorizontalOptions(ComboBox platformView)
		{
			return platformView.HorizontalAlignment;
		}

		UI.Xaml.VerticalAlignment GetPlatformVerticalOptions(ComboBox platformView)
		{
			return platformView.VerticalAlignment;
		}

		ComboBox GetPlatformPicker(PickerHandler pickerHandler) =>
			pickerHandler.PlatformView;

		Task<float> GetPlatformOpacity(PickerHandler pickerHandler)
		{
			return InvokeOnMainThreadAsync(() =>
			{
				var nativeView = GetPlatformPicker(pickerHandler);
				return (float)nativeView.Opacity;
			});
		}
	}
}