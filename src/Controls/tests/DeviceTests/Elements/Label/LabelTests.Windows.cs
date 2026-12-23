using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Handlers;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Platform;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Xunit;
using ColumnDefinition = Microsoft.Maui.Controls.ColumnDefinition;
using Grid = Microsoft.Maui.Controls.Grid;
using ResourceDictionary = Microsoft.Maui.Controls.ResourceDictionary;
using Setter = Microsoft.Maui.Controls.Setter;
using Style = Microsoft.Maui.Controls.Style;

namespace Microsoft.Maui.DeviceTests
{
	public partial class LabelTests
	{
		sealed class PlatformViewParentTrackingLabelHandler : LabelHandler
		{
			public int ConnectedPlatformViewCount { get; private set; }
			public int SetupContainerCount { get; private set; }
			public bool ConnectedPlatformViewsWereUnparented { get; private set; } = true;

			protected override void SetupContainer()
			{
				SetupContainerCount++;
				base.SetupContainer();
			}

			protected override void ConnectHandler(TextBlock platformView)
			{
				base.ConnectHandler(platformView);
				ConnectedPlatformViewCount++;
				ConnectedPlatformViewsWereUnparented &= platformView.Parent is null;
			}
		}

		TextBlock GetPlatformLabel(LabelHandler labelHandler) =>
			labelHandler.PlatformView;

		[Theory]
		[InlineData(-1)]
		[InlineData(200)]
		public async Task GridStarColumnsKeepNativeLabelWithinCell(double widthRequest)
		{
			SetupBuilder();

			var layout = new VerticalStackLayout
			{
				HorizontalOptions = LayoutOptions.Center,
				WidthRequest = widthRequest
			};

			await AttachAndRun(layout, async (LayoutHandler handler) =>
			{
				(string Title, string Value)[] items =
				[
					("Motion", "2 - Run Monitor"),
					("Calls", "2 - Run Monitor"),
					("Speed", "3 - Selector"),
					("Lockouts", "0 - Automatic"),
					("Automatic", "2 - No Calls"),
					("Run Monitor", "1 - Non-Emergency"),
					("Selector", "1 - Selector lost")
				];
				var grids = new Grid[items.Length];
				var titles = new Label[items.Length];
				var values = new Label[items.Length];
				var layoutCompleted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
				bool rowsAdded = false;

				void OnLayoutUpdated(object sender, object args)
				{
					if (!rowsAdded)
						return;

					for (int i = 0; i < items.Length; i++)
					{
						if (grids[i].Handler?.PlatformView is not FrameworkElement { IsLoaded: true, ActualWidth: > 0 } ||
							values[i].Handler is not LabelHandler label || !label.PlatformView.IsLoaded ||
							label.PlatformView.ActualWidth <= 0 || values[i].Width <= 0 ||
							titles[i].Text != items[i].Title || values[i].Text != items[i].Value)
						{
							return;
						}
					}

					layoutCompleted.TrySetResult();
				}

				handler.PlatformView.LayoutUpdated += OnLayoutUpdated;
				try
				{
					for (int i = 0; i < items.Length; i++)
					{
						var title = new Label { FontSize = 16, VerticalTextAlignment = TextAlignment.Center };
						title.SetBinding(Label.TextProperty, "Title");
						var valueLabel = new Label
						{
							FontSize = 14,
							FontAttributes = FontAttributes.Bold,
							LineBreakMode = LineBreakMode.TailTruncation,
							VerticalTextAlignment = TextAlignment.Center
						};
						valueLabel.SetBinding(Label.TextProperty, "Value");
						var rowGrid = new Grid
						{
							Padding = 10,
							ColumnDefinitions =
							{
								new ColumnDefinition(new GridLength(0.6, GridUnitType.Star)),
								new ColumnDefinition(new GridLength(0.2, GridUnitType.Star)),
								new ColumnDefinition(new GridLength(0.6, GridUnitType.Star))
							}
						};
						rowGrid.Add(title);
						rowGrid.Add(valueLabel, 2, 0);
						grids[i] = rowGrid;
						titles[i] = title;
						values[i] = valueLabel;
						layout.Add(new Microsoft.Maui.Controls.ContentView
						{
							BindingContext = new { items[i].Title, items[i].Value },
							Content = rowGrid
						});
					}

					rowsAdded = true;
					handler.PlatformView.InvalidateMeasure();
					handler.PlatformView.UpdateLayout();
					await layoutCompleted.Task.WaitAsync(TimeSpan.FromSeconds(5));
				}
				finally
				{
					handler.PlatformView.LayoutUpdated -= OnLayoutUpdated;
				}

				var grid = grids[5];
				var value = values[5];
				var labelHandler = Assert.IsType<LabelHandler>(value.Handler);
				var cellWidth = (grid.Width - grid.Padding.HorizontalThickness) * 3 / 7;
				var expectedX = grid.Padding.Left + (grid.Width - grid.Padding.HorizontalThickness) * 4 / 7;

				for (int i = 0; i < items.Length; i++)
				{
					Assert.Equal(grid.Width, grids[i].Width, 1.0);
					Assert.Equal(value.X, values[i].X, 1.0);
				}

				Assert.Equal(expectedX, value.X, 1.0);
				Assert.InRange(labelHandler.PlatformView.ActualWidth, 1, cellWidth + 1);
				Assert.InRange(labelHandler.PlatformView.ActualWidth, 1, value.Width + 1);
				if (labelHandler.ContainerView is not null)
					Assert.InRange(labelHandler.ContainerView.ActualWidth, 1, cellWidth + 1);
				Assert.Equal(TextTrimming.CharacterEllipsis, labelHandler.PlatformView.TextTrimming);
				if (widthRequest > 0)
				{
					Assert.True(labelHandler.PlatformView.IsTextTrimmed);
				}
				else
				{
					Assert.False(labelHandler.PlatformView.IsTextTrimmed);
					Assert.InRange(((IView)value).DesiredSize.Width, 1, value.Width + 1);
				}
			});
		}

		// Yes, this looks wrong (because ultimately, it is)
		// We're returning TextTrimming instead of the obviously more correct TextWrapping because
		// LineBreakMode is a fundamentally incorrect conflation of wrapping and trimming. 
		// But for now we have to preserve the old Forms behavior and make the tests pass, so
		// these tests will consider Windows's "LineBreakMode" to be it's text trimming mode
		TextTrimming GetPlatformLineBreakMode(LabelHandler labelHandler) =>
			GetPlatformLabel(labelHandler).TextTrimming;

		int GetPlatformMaxLines(LabelHandler labelHandler) =>
			GetPlatformLabel(labelHandler).MaxLines;

		Task<float> GetPlatformOpacity(LabelHandler labelHandler)
		{
			return InvokeOnMainThreadAsync(() =>
			{
				var nativeView = GetPlatformLabel(labelHandler);
				return (float)nativeView.Opacity;
			});
		}

		Task<bool> GetPlatformIsVisible(LabelHandler labelHandler)
		{
			return InvokeOnMainThreadAsync(() =>
			{
				var nativeView = GetPlatformLabel(labelHandler);
				return nativeView.Visibility == Microsoft.UI.Xaml.Visibility.Visible;
			});
		}

		[Theory]
		[InlineData(false, true)]
		[InlineData(true, false)]
		public async Task ContainerHitTestingTracksInputTransparent(bool inputTransparent, bool expectedIsHitTestVisible)
		{
			var label = new Label
			{
				BackgroundColor = Colors.Transparent,
				InputTransparent = inputTransparent
			};

			var handler = await CreateHandlerAsync<LabelHandler>(label);

			await InvokeOnMainThreadAsync(() =>
			{
				var container = Assert.IsType<WrapperView>(handler.ContainerView);

				Assert.Equal(expectedIsHitTestVisible, container.IsHitTestVisible);
				Assert.Equal(expectedIsHitTestVisible, handler.PlatformView.IsHitTestVisible);
			});
		}

		[Fact]
		public async Task ContainerHitTestingUpdatesWhenInputTransparentChanges()
		{
			var label = new Label
			{
				BackgroundColor = Colors.Transparent
			};

			var handler = await CreateHandlerAsync<LabelHandler>(label);

			await InvokeOnMainThreadAsync(() =>
			{
				var container = Assert.IsType<WrapperView>(handler.ContainerView);

				label.InputTransparent = true;

				Assert.False(container.IsHitTestVisible);
				Assert.False(handler.PlatformView.IsHitTestVisible);

				label.InputTransparent = false;

				Assert.True(container.IsHitTestVisible);
				Assert.True(handler.PlatformView.IsHitTestVisible);
			});
		}

		[Fact]
		public async Task ContainerCreatedAfterInputTransparentIsNotHitTestVisible()
		{
			var label = new Label
			{
				InputTransparent = true
			};

			var handler = await CreateHandlerAsync<LabelHandler>(label);

			await InvokeOnMainThreadAsync(() =>
			{
				Assert.Null(handler.ContainerView);
				Assert.False(handler.PlatformView.IsHitTestVisible);

				label.BackgroundColor = Colors.Transparent;

				var container = Assert.IsType<WrapperView>(handler.ContainerView);
				Assert.False(container.IsHitTestVisible);
				Assert.False(handler.PlatformView.IsHitTestVisible);
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task ThemeChangeKeepsLabelVisible(bool navigateAway)
		{
			EnsureHandlerCreated(builder => builder.SetupShellHandlers());

			const string styleKey = "Headline";
			const string backgroundKey = "LabelBackgroundColor";
			const string foregroundKey = "LabelTextColor";
			const string text = "Theme label";
			var defaultTheme = CreateTheme(Colors.White, Colors.Black);
			var alternateTheme = CreateTheme(Colors.Black, Colors.White);
			var label = new Label { Text = text };
			label.SetDynamicResource(VisualElement.StyleProperty, styleKey);
			var layout = new VerticalStackLayout { label };
			var page = new ContentPage { Content = layout };
			var shell = new Shell { Items = { page } };
			var themes = shell.Resources.MergedDictionaries;
			themes.Add(defaultTheme);

			await CreateHandlerAndAddToWindow<ShellHandler>(shell, async _ =>
			{
				await AssertHelpers.AssertEventually(IsLabelLaidOut);
				AssertTheme(Colors.White, Colors.Black);
				var initialContainer = Assert.IsType<LabelHandler>(label.Handler).ContainerView;

				var themePage = new ContentPage { Title = "Theme selection" };
				if (navigateAway)
				{
					await shell.Navigation.PushAsync(themePage, false);
					Assert.Same(themePage, shell.CurrentPage);
				}

				themes.Clear();
				themes.Add(alternateTheme);

				if (navigateAway)
				{
					Assert.Same(themePage, await shell.Navigation.PopAsync(false));
					Assert.Same(page, shell.CurrentPage);
				}
				else
				{
					Assert.Same(initialContainer, Assert.IsType<LabelHandler>(label.Handler).ContainerView);
				}

				await AssertHelpers.AssertEventually(IsLabelLaidOut);
				AssertTheme(Colors.Black, Colors.White);

				bool IsLabelLaidOut() =>
					label.Handler is LabelHandler handler &&
					handler.PlatformView is { IsLoaded: true, ActualWidth: > 0, ActualHeight: > 0 } textBlock &&
					textBlock.Visibility == Microsoft.UI.Xaml.Visibility.Visible;

				void AssertTheme(Color background, Color foreground)
				{
					var handler = Assert.IsType<LabelHandler>(label.Handler);
					var container = Assert.IsType<WrapperView>(handler.ContainerView);
					var textBlock = handler.PlatformView;
					Assert.Same(layout.Handler.PlatformView, container.Parent);
					Assert.Same(container, textBlock.Parent);
					Assert.Equal(text, textBlock.Text);
					Assert.Equal(background, Assert.IsType<Microsoft.UI.Xaml.Media.SolidColorBrush>(container.Background).Color.ToColor());
					Assert.Equal(foreground, Assert.IsType<Microsoft.UI.Xaml.Media.SolidColorBrush>(textBlock.Foreground).Color.ToColor());
				}
			});

			static ResourceDictionary CreateTheme(Color background, Color foreground)
			{
				var style = new Style(typeof(Label));
				style.Setters.AddDynamicResource(VisualElement.BackgroundColorProperty, backgroundKey);
				style.Setters.AddDynamicResource(Label.TextColorProperty, foregroundKey);
				return new ResourceDictionary
				{
					{ backgroundKey, background },
					{ foregroundKey, foreground },
					{ styleKey, style }
				};
			}
		}

		[Theory]
		[InlineData(false, 0d)]
		[InlineData(true, 0d)]
		[InlineData(true, 24d)]
		public async Task ClearingBackgroundReplacesContainerWithTextBlock(bool throughStyle, double translationX)
		{
			SetupBuilder();
			var label = new Label { Text = "Label" };
			if (throughStyle)
			{
				label.Style = new Style(typeof(Label))
				{
					Setters = { new Setter { Property = VisualElement.BackgroundColorProperty, Value = Colors.White } }
				};
			}
			else
			{
				label.BackgroundColor = Colors.White;
			}
			var layout = new VerticalStackLayout { label };

			await AttachAndRun(layout, _ =>
			{
				var handler = Assert.IsType<LabelHandler>(label.Handler);
				var container = Assert.IsType<WrapperView>(handler.ContainerView);
				var panel = Assert.IsType<LayoutPanel>(layout.Handler.PlatformView);
				var index = panel.CachedChildren.IndexOf(container);
				Assert.InRange(index, 0, panel.CachedChildren.Count - 1);
				Assert.True(handler.PlatformView.IsLoaded);

				if (throughStyle)
				{
					var replacement = new Style(typeof(Label));
					if (translationX != 0)
					{
						replacement.Setters.Add(new Setter { Property = VisualElement.TranslationXProperty, Value = translationX });
					}

					label.Style = replacement;
				}
				else
				{
					label.ClearValue(VisualElement.BackgroundColorProperty);
				}

				Assert.False(handler.HasContainer);
				Assert.Null(handler.ContainerView);
				Assert.Same(handler.PlatformView, label.ToPlatform(MauiContext));
				Assert.Same(handler.PlatformView, panel.CachedChildren[index]);
				if (translationX != 0)
				{
					var transform = Assert.IsType<Microsoft.UI.Xaml.Media.CompositeTransform>(handler.PlatformView.RenderTransform);
					Assert.Equal(translationX, transform.TranslateX);
				}
			});
		}

		[Fact]
		public async Task StyleRemovingBackgroundMapsToolTipToTextBlock()
		{
			SetupBuilder();
			var label = new Label
			{
				Text = "Label",
				Style = new Style(typeof(Label))
				{
					Setters = { new Setter { Property = VisualElement.BackgroundColorProperty, Value = Colors.White } }
				}
			};

			await AttachAndRun(new VerticalStackLayout { label }, _ =>
			{
				var handler = Assert.IsType<LabelHandler>(label.Handler);
				Assert.IsType<WrapperView>(handler.ContainerView);
				const string toolTip = "Label hint";

				label.Style = new Style(typeof(Label))
				{
					Setters = { new Setter { Property = ToolTipProperties.TextProperty, Value = toolTip } }
				};

				Assert.Null(handler.ContainerView);
				Assert.Equal(toolTip, Assert.IsType<string>(ToolTipService.GetToolTip(handler.PlatformView)));
			});
		}

		[Fact]
		public async Task StyleAddingBackgroundMovesToolTipToContainer()
		{
			SetupBuilder();
			var label = new Label { Text = "Label" };
			const string toolTip = "Label hint";

			await AttachAndRun(new VerticalStackLayout { label }, _ =>
			{
				var handler = Assert.IsType<LabelHandler>(label.Handler);
				Assert.Null(handler.ContainerView);

				label.Style = new Style(typeof(Label))
				{
					Setters =
					{
						new Setter { Property = VisualElement.BackgroundColorProperty, Value = Colors.White },
						new Setter { Property = ToolTipProperties.TextProperty, Value = toolTip }
					}
				};

				var container = Assert.IsType<WrapperView>(handler.ContainerView);
				Assert.Equal(toolTip, Assert.IsType<string>(ToolTipService.GetToolTip(container)));
				Assert.Null(ToolTipService.GetToolTip(handler.PlatformView));

				label.Style = new Style(typeof(Label))
				{
					Setters = { new Setter { Property = VisualElement.BackgroundColorProperty, Value = Colors.White } }
				};

				Assert.Same(container, handler.ContainerView);
				Assert.Null(ToolTipService.GetToolTip(container));
				Assert.Null(ToolTipService.GetToolTip(handler.PlatformView));
			});
		}

		[Theory]
		[InlineData(0d, false)]
		[InlineData(30d, false)]
		[InlineData(0d, true)]
		[InlineData(30d, true)]
		public async Task StyleAddingBackgroundMovesTransformToContainer(double rotationY, bool centerVertically)
		{
			SetupBuilder();
			var label = new Label { Text = "Label" };
			var layout = new VerticalStackLayout { label };
			const double translationX = 24;

			await AttachAndRun(layout, _ =>
			{
				var handler = Assert.IsType<LabelHandler>(label.Handler);
				Assert.Null(handler.ContainerView);

				var style = new Style(typeof(Label))
				{
					Setters =
					{
						new Setter { Property = VisualElement.BackgroundColorProperty, Value = Colors.White },
						new Setter { Property = VisualElement.TranslationXProperty, Value = translationX }
					}
				};
				if (rotationY != 0)
				{
					style.Setters.Add(new Setter { Property = VisualElement.RotationYProperty, Value = rotationY });
				}

				if (centerVertically)
				{
					style.Setters.Add(new Setter { Property = Label.VerticalTextAlignmentProperty, Value = TextAlignment.Center });
				}

				label.Style = style;

				var container = Assert.IsType<WrapperView>(handler.ContainerView);
				Assert.Same(container, handler.PlatformView.Parent);
				Assert.Null(handler.PlatformView.Projection);
				var origin = new global::Windows.Foundation.Point(0, 0);
				var unit = new global::Windows.Foundation.Point(1, 1);
				var childTransform = handler.PlatformView.RenderTransform;
				Assert.Equal(origin, childTransform?.TransformPoint(origin) ?? origin);
				Assert.Equal(unit, childTransform?.TransformPoint(unit) ?? unit);
				if (rotationY == 0)
				{
					var transform = Assert.IsType<Microsoft.UI.Xaml.Media.CompositeTransform>(container.RenderTransform);
					Assert.Equal(translationX, transform.TranslateX);
				}
				else
				{
					var projection = Assert.IsType<Microsoft.UI.Xaml.Media.PlaneProjection>(container.Projection);
					Assert.Equal(translationX, projection.GlobalOffsetX);
					Assert.Equal(-rotationY, projection.RotationY);
				}
			});
		}

		[Fact]
		public async Task StyleAddingContainerClearsChildTransformWhenFinalTranslationIsZero()
		{
			SetupBuilder();
			var label = new Label { Text = "Label" };
			var baseStyle = new Style(typeof(Label))
			{
				Setters =
				{
					new Setter { Property = VisualElement.BackgroundColorProperty, Value = Colors.White },
					new Setter { Property = VisualElement.TranslationXProperty, Value = 24d }
				}
			};
			var style = new Style(typeof(Label))
			{
				BasedOn = baseStyle,
				Setters =
				{
					new Setter { Property = Label.VerticalTextAlignmentProperty, Value = TextAlignment.Center },
					new Setter { Property = VisualElement.TranslationXProperty, Value = 0d }
				}
			};

			await AttachAndRun(new VerticalStackLayout { label }, _ =>
			{
				var handler = Assert.IsType<LabelHandler>(label.Handler);
				Assert.Null(handler.ContainerView);
				var nativeProjection = new Microsoft.UI.Xaml.Media.PlaneProjection { RotationY = 15 };
				handler.PlatformView.Projection = nativeProjection;

				label.Style = style;

				var container = Assert.IsType<WrapperView>(handler.ContainerView);
				Assert.Same(container, handler.PlatformView.Parent);
				Assert.Equal(0d, label.TranslationX);
				var origin = new global::Windows.Foundation.Point(0, 0);
				Assert.Equal(origin, handler.PlatformView.RenderTransform?.TransformPoint(origin) ?? origin);
				Assert.Same(nativeProjection, handler.PlatformView.Projection);
			});
		}

		[Fact]
		public async Task ContainerHitTestingIsRestoredWhenHandlerReconnects()
		{
			var label = new Label
			{
				BackgroundColor = Colors.Transparent,
				InputTransparent = true,
				VerticalTextAlignment = TextAlignment.Center
			};

			await AttachAndRun<PlatformViewParentTrackingLabelHandler>(label, handler =>
			{
				var oldPlatformView = handler.PlatformView;
				var container = Assert.IsType<WrapperView>(handler.ContainerView);
				var parent = Assert.IsAssignableFrom<FrameworkElement>(container.Parent);

				((IElementHandler)handler).DisconnectHandler();
				handler.SetVirtualView(label);

				var reconnectedContainer = Assert.IsType<WrapperView>(handler.ContainerView);
				Assert.NotSame(oldPlatformView, handler.PlatformView);
				Assert.Same(container, reconnectedContainer);
				Assert.Same(parent, reconnectedContainer.Parent);
				Assert.Same(handler.PlatformView, reconnectedContainer.Child);
				Assert.False(reconnectedContainer.IsHitTestVisible);
				Assert.False(handler.PlatformView.IsHitTestVisible);
				Assert.True(double.IsNaN(handler.PlatformView.Height));
				Assert.Equal(Microsoft.UI.Xaml.VerticalAlignment.Center, handler.PlatformView.VerticalAlignment);
				Assert.Equal(2, handler.ConnectedPlatformViewCount);
				Assert.True(handler.ConnectedPlatformViewsWereUnparented);
			});
		}

		[Theory]
		[InlineData("Visibility")]
		[InlineData("Opacity")]
		[InlineData("Transform2D")]
		[InlineData("Projection3D")]
		[InlineData("Clip")]
		[InlineData("Shadow")]
		[InlineData("InputTransparent")]
		public Task ReconnectingContainerRestoresDefaultPropertyValues(string property) =>
			VerifyReconnectedContainerProperty(property, 0);

		[Theory]
		[InlineData("Visibility", 1)]
		[InlineData("Opacity", 1)]
		[InlineData("Opacity", 2)]
		[InlineData("Transform2D", 1)]
		[InlineData("Transform2D", 2)]
		[InlineData("Projection3D", 1)]
		[InlineData("Projection3D", 2)]
		[InlineData("Clip", 1)]
		[InlineData("Clip", 2)]
		[InlineData("Shadow", 1)]
		[InlineData("Shadow", 2)]
		[InlineData("InputTransparent", 1)]
		public Task ReconnectingContainerRestoresNonDefaultPropertyValues(string property, int value) =>
			VerifyReconnectedContainerProperty(property, value);

		async Task VerifyReconnectedContainerProperty(string property, int value)
		{
			var label = new Label
			{
				Text = "Reconnect",
				BackgroundColor = Colors.Transparent,
				WidthRequest = 100,
				HeightRequest = 50
			};

			await AttachAndRun<PlatformViewParentTrackingLabelHandler>(label, handler =>
			{
				SetProperty(1);
				var wrapper = Assert.IsType<WrapperView>(handler.ContainerView);
				var parent = wrapper.Parent;
				var oldPlatformView = handler.PlatformView;
				var setupCount = handler.SetupContainerCount;
				AssertProperty(1);

				((IElementHandler)handler).DisconnectHandler();
				SetProperty(value);
				AssertProperty(1);
				handler.SetVirtualView(label);

				Assert.Same(wrapper, handler.ContainerView);
				Assert.Same(parent, wrapper.Parent);
				Assert.NotSame(oldPlatformView, handler.PlatformView);
				Assert.Same(handler.PlatformView, wrapper.Child);
				Assert.Equal(setupCount, handler.SetupContainerCount);
				AssertProperty(value);

				void SetProperty(int state)
				{
					switch (property)
					{
						case "Visibility":
							label.IsVisible = state == 0;
							break;
						case "Opacity":
							label.Opacity = state == 0 ? 1 : 0.25 * state;
							break;
						case "Transform2D":
							label.TranslationX = 12 * state;
							label.TranslationY = 4 * state;
							label.Rotation = 10 * state;
							label.Scale = state == 0 ? 1 : 0.8;
							label.AnchorX = 0.25;
							label.AnchorY = 0.75;
							break;
						case "Projection3D":
							label.RotationX = 15 * state;
							break;
						case "Clip":
							label.Clip = state == 0 ? null : new Microsoft.Maui.Controls.Shapes.RectangleGeometry
							{
								Rect = new Rect(0, 0, 40 * state, 20)
							};
							break;
						case "Shadow":
							label.Shadow = state == 0 ? null : new Shadow
							{
								Brush = new SolidColorBrush(Colors.Black),
								Radius = 8 * state
							};
							break;
						case "InputTransparent":
							label.InputTransparent = state != 0;
							break;
						default:
							throw new System.ArgumentOutOfRangeException(nameof(property));
					}
				}

				void AssertProperty(int state)
				{
					switch (property)
					{
						case "Visibility":
							Assert.Equal(state == 0 ? Microsoft.UI.Xaml.Visibility.Visible : Microsoft.UI.Xaml.Visibility.Collapsed,
								wrapper.Visibility);
							break;
						case "Opacity":
							Assert.Equal(state == 0 ? 1 : 0.25 * state, wrapper.Opacity, 6);
							break;
						case "Transform2D":
							if (state == 0)
							{
								var origin = new global::Windows.Foundation.Point(0, 0);
								var xAxis = new global::Windows.Foundation.Point(1, 0);
								var yAxis = new global::Windows.Foundation.Point(0, 1);
								var transform = wrapper.RenderTransform;
								Assert.Equal(origin, transform?.TransformPoint(origin) ?? origin);
								Assert.Equal(xAxis, transform?.TransformPoint(xAxis) ?? xAxis);
								Assert.Equal(yAxis, transform?.TransformPoint(yAxis) ?? yAxis);
							}
							else
							{
								var transform = Assert.IsType<Microsoft.UI.Xaml.Media.CompositeTransform>(wrapper.RenderTransform);
								Assert.Equal(12 * state, transform.TranslateX, 6);
								Assert.Equal(4 * state, transform.TranslateY, 6);
								Assert.Equal(10 * state, transform.Rotation, 6);
								Assert.Equal(0.8, transform.ScaleX, 6);
								Assert.Equal(0.8, transform.ScaleY, 6);
								Assert.Equal(0.25, wrapper.RenderTransformOrigin.X, 6);
								Assert.Equal(0.75, wrapper.RenderTransformOrigin.Y, 6);
							}
							break;
						case "Projection3D":
							if (state == 0)
								Assert.Null(wrapper.Projection);
							else
								Assert.Equal(-15 * state,
									Assert.IsType<Microsoft.UI.Xaml.Media.PlaneProjection>(wrapper.Projection).RotationX, 6);
							break;
						case "Clip":
							if (state == 0)
								Assert.Null(wrapper.Clip);
							else
								Assert.Equal(new Rect(0, 0, 40 * state, 20),
									Assert.IsType<Microsoft.Maui.Controls.Shapes.RectangleGeometry>(wrapper.Clip).Rect);
							break;
						case "Shadow":
							if (state == 0)
								Assert.Null(wrapper.Shadow);
							else
								Assert.Equal(8 * state, Assert.IsType<Shadow>(wrapper.Shadow).Radius, 6);
							break;
						case "InputTransparent":
							Assert.Equal(state == 0, wrapper.IsHitTestVisible);
							break;
					}
				}
			});
		}

		[Fact]
		public async Task ReconnectingVisibleContainerRestoresShadowHostVisibility()
		{
			var label = new Label
			{
				Text = "Shadow visibility",
				BackgroundColor = Colors.Transparent,
				WidthRequest = 100,
				HeightRequest = 50,
				Shadow = new Shadow
				{
					Brush = new SolidColorBrush(Colors.Black),
					Radius = 8,
					Offset = new Point(4, 4)
				}
			};

			await AttachAndRun(label, async (LabelHandler handler) =>
			{
				var wrapper = Assert.IsType<WrapperView>(handler.ContainerView);
				var parent = wrapper.Parent;
				await AssertHelpers.AssertEventually(
					() => wrapper.CachedChildren.OfType<Canvas>().Any(),
					message: "The attached Label did not create a shadow canvas.");
				var originalCanvas = Assert.Single(wrapper.CachedChildren.OfType<Canvas>());
				var hosts = originalCanvas.Children;
				await AssertHelpers.AssertEventually(
					() => hosts.Count == 1
						&& Microsoft.UI.Xaml.Hosting.ElementCompositionPreview.GetElementChildVisual(hosts[0]) is not null,
					message: "The initial shadow host did not finish composition initialization.");
				var originalHost = Assert.Single(hosts);
				Assert.Equal(Microsoft.UI.Xaml.Visibility.Visible, originalHost.Visibility);

				label.IsVisible = false;
				Assert.Equal(Microsoft.UI.Xaml.Visibility.Collapsed, wrapper.Visibility);
				Assert.Equal(Microsoft.UI.Xaml.Visibility.Collapsed, handler.PlatformView.Visibility);
				Assert.Equal(Microsoft.UI.Xaml.Visibility.Collapsed, originalHost.Visibility);

				var oldPlatformView = handler.PlatformView;
				var shadow = label.Shadow;
				((IElementHandler)handler).DisconnectHandler();
				Assert.Null(label.Handler);
				label.IsVisible = true;
				Assert.Equal(Microsoft.UI.Xaml.Visibility.Collapsed, originalHost.Visibility);
				handler.SetVirtualView(label);

				Assert.Same(wrapper, handler.ContainerView);
				Assert.Same(parent, wrapper.Parent);
				Assert.NotSame(oldPlatformView, handler.PlatformView);
				Assert.Same(handler.PlatformView, wrapper.Child);
				Assert.Same(shadow, label.Shadow);
				Assert.Equal(Microsoft.UI.Xaml.Visibility.Visible, wrapper.Visibility);
				Assert.Equal(Microsoft.UI.Xaml.Visibility.Visible, handler.PlatformView.Visibility);
				Assert.Same(originalCanvas, Assert.Single(wrapper.CachedChildren.OfType<Canvas>()));
				Assert.Same(originalHost, Assert.Single(hosts));
				Assert.NotNull(Microsoft.UI.Xaml.Hosting.ElementCompositionPreview.GetElementChildVisual(originalHost));
				Assert.Equal(Microsoft.UI.Xaml.Visibility.Visible, originalHost.Visibility);
			});
		}

		[Fact]
		public async Task ReconnectingContainerRemovesShadowCanvasWithoutAccumulation()
		{
			var shadow = new Shadow
			{
				Brush = new SolidColorBrush(Colors.Black),
				Radius = 8,
				Offset = new Point(4, 4)
			};
			var label = new Label
			{
				Text = "Shadow removal",
				BackgroundColor = Colors.Transparent,
				WidthRequest = 100,
				HeightRequest = 50,
				Shadow = shadow
			};

			await AttachAndRun(label, async (LabelHandler handler) =>
			{
				var wrapper = Assert.IsType<WrapperView>(handler.ContainerView);
				var parent = wrapper.Parent;

				for (int cycle = 0; cycle < 3; cycle++)
				{
					await AssertHelpers.AssertEventually(
		() => wrapper.CachedChildren.OfType<Canvas>().Any(),
		message: "The Label did not create a shadow canvas.");
					var originalCanvas = Assert.Single(wrapper.CachedChildren.OfType<Canvas>());
					await AssertHelpers.AssertEventually(
		() => Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChildrenCount(originalCanvas) == 1
		&& Microsoft.UI.Xaml.Hosting.ElementCompositionPreview.GetElementChildVisual(
		(Microsoft.UI.Xaml.UIElement)Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChild(originalCanvas, 0)) is not null,
		message: "The shadow host did not finish composition initialization.");

					((IElementHandler)handler).DisconnectHandler();
					Assert.Null(label.Handler);
					label.Shadow = null;
					Assert.Contains(originalCanvas, wrapper.CachedChildren);
					handler.SetVirtualView(label);

					Assert.Same(wrapper, handler.ContainerView);
					Assert.Same(parent, wrapper.Parent);
					Assert.Same(handler.PlatformView, wrapper.Child);
					Assert.Null(wrapper.Shadow);
					Assert.DoesNotContain(originalCanvas, wrapper.CachedChildren);
					Assert.Null(originalCanvas.Parent);
					Assert.Empty(wrapper.CachedChildren.OfType<Canvas>());

					if (cycle < 2)
					{
						((IElementHandler)handler).DisconnectHandler();
						label.Shadow = shadow;
						handler.SetVirtualView(label);
						Assert.Same(wrapper, handler.ContainerView);
						Assert.Same(parent, wrapper.Parent);
					}
				}
			});
		}

		[Fact]
		public async Task ReconnectingImageContainerRestoresDefaultOpacityWithBaseMapper()
		{
			var image = new Microsoft.Maui.Controls.Image
			{
				BackgroundColor = Colors.Transparent,
				WidthRequest = 100,
				HeightRequest = 50,
				Opacity = 0.25
			};

			await AttachAndRun(image, (ImageHandler handler) =>
			{
				var wrapper = Assert.IsType<WrapperView>(handler.ContainerView);
				var parent = wrapper.Parent;
				var oldPlatformView = handler.PlatformView;
				Assert.Equal(0.25, wrapper.Opacity, 6);
				Assert.Equal(1, oldPlatformView.Opacity, 6);

				((IElementHandler)handler).DisconnectHandler();
				Assert.Null(image.Handler);
				image.Opacity = 1;
				Assert.Equal(0.25, wrapper.Opacity, 6);

				handler.SetVirtualView(image);

				Assert.Same(wrapper, handler.ContainerView);
				Assert.Same(parent, wrapper.Parent);
				Assert.NotSame(oldPlatformView, handler.PlatformView);
				Assert.Same(handler.PlatformView, wrapper.Child);
				Assert.Equal(1, wrapper.Opacity, 6);
				Assert.Equal(1, handler.PlatformView.Opacity, 6);
			});
		}

		[Fact]
		public async Task ReconnectingContainerPreservesWrapperInDifferentPanel()
		{
			var label = new Label
			{
				BackgroundColor = Colors.Transparent,
				InputTransparent = true
			};

			await AttachAndRun(label, (LabelHandler handler) =>
			{
				var container = Assert.IsType<WrapperView>(handler.ContainerView);
				var originalParent = Assert.IsAssignableFrom<Panel>(container.Parent);
				var newParent = new Microsoft.UI.Xaml.Controls.Grid();

#pragma warning disable RS0030 // Do not use banned APIs; MauiPanel might not be used everywhere.
				var originalChildren = originalParent is MauiPanel mauiPanel
					? mauiPanel.CachedChildren
					: originalParent.Children;
				var newParentChildren = newParent.Children;
#pragma warning restore RS0030 // Do not use banned APIs

				var originalIndex = originalChildren.IndexOf(container);
				Assert.InRange(originalIndex, 0, originalChildren.Count - 1);
				originalChildren.RemoveAt(originalIndex);
				originalChildren.Insert(originalIndex, newParent);
				newParentChildren.Add(container);
				Assert.Same(newParent, container.Parent);

				((IElementHandler)handler).DisconnectHandler();
				handler.SetVirtualView(label);

				Assert.Same(container, handler.ContainerView);
				Assert.Same(newParent, container.Parent);
				Assert.Same(handler.PlatformView, container.Child);
				Assert.Same(container, handler.PlatformView.Parent);
			});
		}

		[Fact]
		public async Task ReconnectingContainerPreservesDetachedWrapper()
		{
			var label = new Label
			{
				BackgroundColor = Colors.Transparent,
				InputTransparent = true
			};

			await AttachAndRun(label, (LabelHandler handler) =>
			{
				var container = Assert.IsType<WrapperView>(handler.ContainerView);
				var parent = Assert.IsAssignableFrom<Panel>(container.Parent);

#pragma warning disable RS0030 // Do not use banned APIs; MauiPanel might not be used everywhere.
				var children = parent is MauiPanel mauiPanel
					? mauiPanel.CachedChildren
					: parent.Children;
#pragma warning restore RS0030 // Do not use banned APIs

				children.Remove(container);
				Assert.Null(container.Parent);

				((IElementHandler)handler).DisconnectHandler();
				handler.SetVirtualView(label);

				Assert.Same(container, handler.ContainerView);
				Assert.Null(container.Parent);
				Assert.Same(handler.PlatformView, container.Child);
				Assert.Contains(handler.PlatformView, container.CachedChildren);
			});
		}

		[Fact]
		public async Task FormattedTextDoesNotHangOrCrashWhenLabelIsShownAfterBeingSetWhileHidden()
		{
			SetupBuilder();

			var label = new Label
			{
				IsVisible = false,
				WidthRequest = 30,
				HorizontalOptions = LayoutOptions.Start,
				LineBreakMode = LineBreakMode.WordWrap,
			};

			var layout = new VerticalStackLayout { label };

			await AttachAndRun(layout, async (handler) =>
			{
				label.FormattedText = new FormattedString
				{
					Spans =
					{
						new Span { Text = "Aa Bb Cc" },
						new Span { Text = "\n" },
					}
				};

				await Task.Delay(50);

				// Showing the label triggers a real arrange pass, which calls
				// RecalculateSpanPositions(). Before the fix, this would hang the UI thread and
				// eventually crash with an OutOfMemoryException because the label wraps to 3
				// lines ("Aa", "Bb", "Cc") at this width. Simply completing (instead of hanging or
				// throwing) proves the fix works.
				label.IsVisible = true;

				await Task.Delay(250);
			});
		}
	}
}
