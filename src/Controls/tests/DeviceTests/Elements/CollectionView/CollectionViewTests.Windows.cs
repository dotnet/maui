using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Handlers.Items;
using Microsoft.Maui.Controls.Handlers.Items2;
using Microsoft.Maui.Controls.Platform;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform;
using Microsoft.UI.Xaml;
using Xunit;
using static Microsoft.Maui.DeviceTests.AssertHelpers;
using WSetter = Microsoft.UI.Xaml.Setter;
using System.Reflection;

namespace Microsoft.Maui.DeviceTests
{
	public partial class CollectionViewTests
	{
		const string InteractiveGroupFooterSwitch = "Microsoft.Maui.Controls.Windows.EnableLegacyCollectionViewGroupFooterInteraction";

		[Theory]
		[InlineData("Background")]
		[InlineData("Remove")]
		[InlineData("Selected")]
		[InlineData("Shadow")]
		[InlineData("Clip")]
		[InlineData("Image")]
		[InlineData("Header")]
		[InlineData("Footer")]
		[InlineData("Empty")]
		public async Task CollectionView2RetainsNonLayoutRootWhenContainerChanges(string scenario)
		{
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				RegisterCommonHandlers(handlers);
				handlers.AddHandler<CollectionView, CollectionViewHandler2>();
				handlers.AddHandler<Image, ImageHandler>();
			}));

			var label = new Label { Text = "Item", HeightRequest = 50 };
			View root = label;
			var collectionView = new CollectionView
			{
				HeightRequest = 300,
				WidthRequest = 300,
				ItemsSource = new[] { "item" }
			};

			if (scenario == "Remove")
				label.BackgroundColor = Colors.Red;
			else if (scenario == "Selected")
			{
				var group = new Controls.VisualStateGroup { Name = "CommonStates" };
				group.States.Add(new Controls.VisualState { Name = "Normal" });
				var selected = new Controls.VisualState { Name = "Selected" };
				selected.Setters.Add(new Controls.Setter { Property = VisualElement.BackgroundColorProperty, Value = Colors.Red });
				group.States.Add(selected);
				Controls.VisualStateManager.SetVisualStateGroups(label, new VisualStateGroupList { group });
				collectionView.SelectionMode = SelectionMode.Single;
			}
			else if (scenario == "Image")
				root = new Image { HeightRequest = 50, WidthRequest = 50 };

			switch (scenario)
			{
				case "Header":
					collectionView.Header = root;
					break;
				case "Footer":
					collectionView.Footer = root;
					break;
				case "Empty":
					collectionView.ItemsSource = Array.Empty<string>();
					collectionView.EmptyView = root;
					break;
				default:
					collectionView.ItemTemplate = new Controls.DataTemplate(() => root);
					break;
			}

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
			{
				await AssertEventually(() => root.Handler?.PlatformView is FrameworkElement { IsLoaded: true });
				var viewHandler = Assert.IsAssignableFrom<IViewHandler>(root.Handler);
				var native = Assert.IsAssignableFrom<FrameworkElement>(viewHandler.PlatformView);
				Assert.Equal(scenario == "Remove", viewHandler.ContainerView != null);

				bool IsAttached()
				{
					if (!native.IsLoaded)
						return false;
					for (DependencyObject parent = native; parent != null; parent = UI.Xaml.Media.VisualTreeHelper.GetParent(parent))
					{
						if (ReferenceEquals(parent, handler.PlatformView))
							return true;
					}
					return false;
				}

				Assert.True(IsAttached());
				var templateProperty = scenario switch
				{
					"Header" => nameof(StructuredItemsView.HeaderTemplate),
					"Footer" => nameof(StructuredItemsView.FooterTemplate),
					"Empty" => nameof(ItemsView.EmptyViewTemplate),
					_ => null
				};
				if (templateProperty is not null)
				{
					handler.UpdateValue(templateProperty);
					await AssertEventually(() => viewHandler.ContainerView == null && IsAttached());
				}

				switch (scenario)
				{
					case "Remove":
						label.BackgroundColor = null;
						break;
					case "Selected":
						collectionView.SelectedItem = "item";
						break;
					case "Shadow":
						label.Shadow = new Shadow { Brush = Brush.Black, Offset = new Point(2, 2), Radius = 4, Opacity = 1 };
						break;
					case "Clip":
						label.Clip = new Controls.Shapes.RectangleGeometry { Rect = new Rect(0, 0, 20, 20) };
						break;
					case "Image":
						((Image)root).Aspect = Aspect.AspectFill;
						break;
					default:
						label.BackgroundColor = Colors.Red;
						break;
				}

				await AssertEventually(() => (viewHandler.ContainerView != null) == (scenario != "Remove") && IsAttached());

				if (templateProperty is not null)
				{
					handler.UpdateValue(templateProperty);
					await AssertEventually(() => viewHandler.ContainerView != null && IsAttached());
					label.BackgroundColor = null;
					await AssertEventually(() => viewHandler.ContainerView == null && IsAttached());
					handler.UpdateValue(templateProperty);
					await AssertEventually(() => viewHandler.ContainerView == null && IsAttached());

					var contentProperty = scenario switch
					{
						"Header" => StructuredItemsView.HeaderProperty,
						"Footer" => StructuredItemsView.FooterProperty,
						_ => ItemsView.EmptyViewProperty
					};
					collectionView.ClearValue(contentProperty);
					await AssertEventually(() => UI.Xaml.Media.VisualTreeHelper.GetParent(native) is null);
					collectionView.SetValue(contentProperty, root);
					await AssertEventually(IsAttached);
				}

				if (scenario == "Background")
				{
					label.BackgroundColor = null;
					await AssertEventually(() => viewHandler.ContainerView == null && IsAttached());
					label.BackgroundColor = Colors.Red;
					await AssertEventually(() => viewHandler.ContainerView != null && IsAttached());
				}
			});
		}

		[Fact(DisplayName = "CollectionView ContentView has valid dimensions during tap gesture (issue #32587)")]
		public async Task ContentViewInCollectionViewTemplateHasSizeDuringTapGesture()
		{
			SetupBuilder();

			var tapSize = new Size(double.NaN, double.NaN);
			var tap = new TapGestureRecognizer();
			var contentView = new ContentView
			{
				WidthRequest = 120,
				HeightRequest = 80,
				Content = new Label { Text = "Tap target" },
				GestureRecognizers = { tap }
			};
			tap.Tapped += (_, _) => tapSize = new Size(contentView.Width, contentView.Height);

			var collectionView = new CollectionView
			{
				WidthRequest = 300,
				HeightRequest = 200,
				ItemsSource = new[] { "item" },
				ItemTemplate = new Controls.DataTemplate(() => contentView)
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler>(collectionView, async _ =>
			{
				await AssertEventually(() =>
					contentView.Handler?.PlatformView is FrameworkElement { IsLoaded: true, ActualWidth: > 0, ActualHeight: > 0 });

				// Dispatch through the gesture recognizer after the template root is arranged, then
				// capture the MAUI bounds from inside Tapped rather than inspecting them afterward.
				tap.SendTapped(contentView);

				Assert.True(tapSize.Width > 0, $"Expected ContentView.Width to be positive during Tapped; got {tapSize.Width}.");
				Assert.True(tapSize.Height > 0, $"Expected ContentView.Height to be positive during Tapped; got {tapSize.Height}.");
			});
		}

		[Fact(DisplayName = "CollectionView2 ContentView has valid dimensions during tap gesture (issue #32587)")]
		public async Task ContentViewInCollectionView2TemplateHasSizeDuringTapGesture()
		{
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				RegisterCommonHandlers(handlers);
				handlers.AddHandler<CollectionView, CollectionViewHandler2>();
			}));

			var tapSize = new Size(double.NaN, double.NaN);
			var tap = new TapGestureRecognizer();
			var contentView = new ContentView
			{
				WidthRequest = 120,
				HeightRequest = 80,
				Content = new Label { Text = "Tap target" },
				GestureRecognizers = { tap }
			};
			tap.Tapped += (_, _) => tapSize = new Size(contentView.Width, contentView.Height);

			var collectionView = new CollectionView
			{
				WidthRequest = 300,
				HeightRequest = 200,
				ItemsSource = new[] { "item" },
				ItemTemplate = new Controls.DataTemplate(() => contentView)
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async _ =>
			{
				await AssertEventually(() =>
					contentView.Handler?.PlatformView is FrameworkElement { IsLoaded: true, ActualWidth: > 0, ActualHeight: > 0 });

				tap.SendTapped(contentView);

				Assert.True(tapSize.Width > 0, $"Expected ContentView.Width to be positive during Tapped; got {tapSize.Width}.");
				Assert.True(tapSize.Height > 0, $"Expected ContentView.Height to be positive during Tapped; got {tapSize.Height}.");
			});
		}

		[Fact(DisplayName = "CollectionView2 applies header ContentView margin once")]
		public async Task CollectionView2AppliesHeaderContentViewMarginOnce()
		{
			SetupBuilderCollectionView2();

			var header = new ContentView
			{
				HeightRequest = 40,
				Margin = new Thickness(0, 12, 0, 12),
				Content = new Label { Text = "Header" }
			};
			var collectionView = new CollectionView
			{
				WidthRequest = 300,
				HeightRequest = 200,
				Header = header,
				ItemsSource = new[] { "item" },
				ItemTemplate = new Controls.DataTemplate(() => new Label { HeightRequest = 40 })
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
			{
				var scrollViewer = Assert.IsType<UI.Xaml.Controls.ScrollViewer>(
					handler.PlatformView.GetFirstDescendant<UI.Xaml.Controls.ScrollViewer>());
				UI.Xaml.Controls.ItemContainer firstItem = null;

				await AssertEventually(() =>
				{
					firstItem = handler.PlatformView.GetChildren<UI.Xaml.Controls.ItemContainer>()
						.FirstOrDefault(item => item.IsLoaded && item.ActualHeight > 0);
					return firstItem is not null;
				});

				var realizedFirstItem = Assert.IsType<UI.Xaml.Controls.ItemContainer>(firstItem);
				var firstItemTop = realizedFirstItem.TransformToVisual(scrollViewer).TransformPoint(default).Y;
				var expectedTop = header.HeightRequest + header.Margin.VerticalThickness;
				Assert.Equal(expectedTop, firstItemTop, 1);
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task CollapsedContentViewItemDoesNotMeasureItsMargin(bool useCollectionView2)
		{
			if (useCollectionView2)
				SetupBuilderCollectionView2();
			else
				SetupBuilder();

			var row = new ContentView
			{
				HeightRequest = 40,
				Margin = new Thickness(0, 8),
				Content = new Label { Text = "Item" },
			};
			var collectionView = new CollectionView
			{
				HeightRequest = 200,
				ItemsSource = new[] { "item" },
				ItemSizingStrategy = ItemSizingStrategy.MeasureAllItems,
				ItemTemplate = new Controls.DataTemplate(() => row),
			};

			async Task VerifyLayout()
			{
				await AssertEventually(() => row.Handler?.PlatformView is FrameworkElement { IsLoaded: true, ActualHeight: > 0 });
				var native = Assert.IsAssignableFrom<FrameworkElement>(row.Handler.PlatformView);
				var host = Assert.IsAssignableFrom<FrameworkElement>(UI.Xaml.Media.VisualTreeHelper.GetParent(native));
				var constraint = new global::Windows.Foundation.Size(300, double.PositiveInfinity);
				host.Measure(constraint);
				var visibleHeight = host.DesiredSize.Height;
				Assert.True(visibleHeight > 0);

				row.IsVisible = false;
				host.Measure(constraint);
				Assert.Equal(0d, host.DesiredSize.Height);

				row.IsVisible = true;
				host.Measure(constraint);
				Assert.Equal(visibleHeight, host.DesiredSize.Height);
			}

			if (useCollectionView2)
				await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, _ => VerifyLayout());
			else
				await CreateHandlerAndAddToWindow<CollectionViewHandler>(collectionView, _ => VerifyLayout());
		}

		[Theory]
		[InlineData("Empty", false, false)]
		[InlineData("Empty", false, true)]
		[InlineData("Empty", true, false)]
		[InlineData("Empty", true, true)]
		[InlineData("Header", false, false)]
		[InlineData("Header", false, true)]
		[InlineData("Header", true, false)]
		[InlineData("Header", true, true)]
		[InlineData("Footer", false, false)]
		[InlineData("Footer", false, true)]
		[InlineData("Footer", true, false)]
		[InlineData("Footer", true, true)]
		public async Task CollectionView2RetiredSupplementaryViewCanMoveToLayout(string location, bool replace, bool hasContainer)
		{
			SetupBuilderCollectionView2();

			var label = new Label { Text = "Movable", HeightRequest = 50 };
			if (hasContainer)
				label.BackgroundColor = Colors.Red;
			var collectionView = new CollectionView
			{
				HeightRequest = 200,
				WidthRequest = 300,
				ItemsSource = location == "Empty" ? Array.Empty<string>() : new[] { "item" }
			};
			void SetSupplementary(View view)
			{
				switch (location)
				{
					case "Empty":
						collectionView.EmptyView = view;
						break;
					case "Header":
						collectionView.Header = view;
						break;
					case "Footer":
						collectionView.Footer = view;
						break;
				}
			}

			SetSupplementary(label);
			var destination = new Grid { HeightRequest = 60 };
			var layout = new VerticalStackLayout { Children = { collectionView, destination } };

			await CreateHandlerAndAddToWindow<LayoutHandler>(layout, async _ =>
			{
				await AssertEventually(() => label.Handler?.PlatformView is FrameworkElement { IsLoaded: true });
				var viewHandler = Assert.IsAssignableFrom<IViewHandler>(label.Handler);
				var nativeLabel = Assert.IsAssignableFrom<FrameworkElement>(viewHandler.PlatformView);
				var nativeRoot = Assert.IsAssignableFrom<FrameworkElement>(viewHandler.ContainerView ?? viewHandler.PlatformView);
				var panel = UI.Xaml.Media.VisualTreeHelper.GetParent(nativeRoot);
				Assert.NotNull(panel);
				Assert.Equal(hasContainer, viewHandler.ContainerView != null);

				var templateProperty = location switch
				{
					"Empty" => nameof(ItemsView.EmptyViewTemplate),
					"Header" => nameof(StructuredItemsView.HeaderTemplate),
					_ => nameof(StructuredItemsView.FooterTemplate)
				};
				collectionView.Handler.UpdateValue(templateProperty);
				Assert.Same(nativeRoot, viewHandler.ContainerView ?? viewHandler.PlatformView);
				Assert.Same(panel, UI.Xaml.Media.VisualTreeHelper.GetParent(nativeRoot));

				SetSupplementary(replace ? new Label { Text = "Replacement" } : null);
				Assert.Null(UI.Xaml.Media.VisualTreeHelper.GetParent(nativeRoot));

				destination.Children.Add(label);
				await AssertEventually(() =>
				{
					if (label.Handler?.PlatformView is not FrameworkElement { IsLoaded: true } native)
						return false;
					for (DependencyObject parent = native; parent != null; parent = UI.Xaml.Media.VisualTreeHelper.GetParent(parent))
					{
						if (ReferenceEquals(parent, destination.Handler?.PlatformView))
							return true;
					}
					return false;
				});
				Assert.Same(nativeLabel, label.Handler.PlatformView);
			});
		}

		[Fact]
		public async Task LegacyHorizontalListKeepsItemWidthWhenRealized()
		{
			SetupBuilder();

			var template = new Controls.DataTemplate(() => new Grid
			{
				WidthRequest = 230,
				HeightRequest = 60
			});
			var collectionView = new CollectionView
			{
				WidthRequest = 400,
				HeightRequest = 100,
				ItemsLayout = LinearItemsLayout.Horizontal,
				ItemsSource = Enumerable.Range(0, 20).ToArray(),
				ItemTemplate = template
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler>(collectionView, async handler =>
			{
				ItemContentControl realizedItem = null;
				await AssertEventually(() =>
				{
					realizedItem = handler.PlatformView.GetChildren<ItemContentControl>()
						.FirstOrDefault(item => item.Content is not null && item.DesiredSize.Width > 200);
					var scrollViewer = handler.PlatformView.GetFirstDescendant<UI.Xaml.Controls.ScrollViewer>();
					return realizedItem is not null && scrollViewer is not null &&
						scrollViewer.ViewportWidth > 0 && scrollViewer.ExtentWidth > scrollViewer.ViewportWidth;
				});

				var measuredWidth = realizedItem.DesiredSize.Width;
				Assert.InRange(measuredWidth, 229, 231);

				// Attach an unrealized item to the same native list before applying its bindings.
				var placeholder = new ItemContentControl();
				handler.PlatformView.Header = placeholder;
				try
				{
					await AssertEventually(() => placeholder.IsLoaded);
					Assert.Null(placeholder.Content);
					var availableSize = new global::Windows.Foundation.Size(double.PositiveInfinity, 100);
					placeholder.InvalidateMeasure();
					placeholder.Measure(availableSize);
					var unrealizedWidth = placeholder.DesiredSize.Width;

					placeholder.FormsDataTemplate = template;
					placeholder.FormsContainer = collectionView;
					placeholder.FormsDataContext = 0;
					placeholder.MauiContext = handler.MauiContext;
					Assert.NotNull(placeholder.Content);

					placeholder.InvalidateMeasure();
					placeholder.Measure(availableSize);
					Assert.InRange(unrealizedWidth, measuredWidth - 1, measuredWidth + 1);
					Assert.InRange(placeholder.DesiredSize.Width, measuredWidth - 1, measuredWidth + 1);
				}
				finally
				{
					placeholder.FormsDataContext = null;
					handler.PlatformView.Header = null;
				}
			});
		}

		[Theory]
		[InlineData(false, 140)]
		[InlineData(true, 88)]
		public async Task LegacyItemEstimateFollowsNativeListAfterReparentingWithoutOverwritingIt(bool moveToCarousel, int expectedWidth)
		{
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				RegisterCommonHandlers(handlers);
				handlers.AddHandler<CollectionView, CollectionViewHandler>();
				handlers.AddHandler<CarouselView, CarouselViewHandler>();
			}));

			var items = Enumerable.Range(0, 20).ToArray();
			static Controls.DataTemplate SizedTemplate(double width) =>
				new(() => new Grid { WidthRequest = width, HeightRequest = 60 });

			CollectionView CreateCollectionView(double itemWidth) => new()
			{
				WidthRequest = 400,
				HeightRequest = 100,
				ItemsLayout = LinearItemsLayout.Horizontal,
				ItemsSource = items,
				ItemTemplate = SizedTemplate(itemWidth)
			};

			var source = CreateCollectionView(230);
			ItemsView destination = moveToCarousel ? new CarouselView
			{
				WidthRequest = 400,
				HeightRequest = 100,
				ItemsSource = items,
				ItemTemplate = SizedTemplate(140)
			} : CreateCollectionView(140);
			var layout = new VerticalStackLayout { source, destination };

			await CreateHandlerAndAddToWindow<LayoutHandler>(layout, async _ =>
			{
				var sourceList = Assert.IsType<CollectionViewHandler>(source.Handler).PlatformView;
				var destinationList = moveToCarousel
					? Assert.IsType<CarouselViewHandler>(destination.Handler).PlatformView
					: Assert.IsType<CollectionViewHandler>(destination.Handler).PlatformView;
				var placeholder = new ItemContentControl();
				var realizedItem = new ItemContentControl();
				// Move an ancestor so the items' immediate parent stays the same.
				var header = new UI.Xaml.Controls.Grid { Children = { placeholder, realizedItem } };

				static double MeasureWidth(ItemContentControl item)
				{
					item.InvalidateMeasure();
					item.Measure(new global::Windows.Foundation.Size(double.PositiveInfinity, 100));
					return item.DesiredSize.Width;
				}

				void Realize(ItemContentControl item, ItemsView owner, int width)
				{
					item.FormsDataTemplate = SizedTemplate(width);
					item.FormsContainer = owner;
					item.FormsDataContext = items[0];
					item.MauiContext = owner.Handler.MauiContext;
					Assert.NotNull(item.Content);
				}

				try
				{
					if (!moveToCarousel)
					{
						// Seed the estimate without waiting for virtualization to realize a row.
						var seed = new ItemContentControl();
						destinationList.Header = seed;
						try
						{
							await AssertEventually(() => seed.IsLoaded && destinationList.GetChildren<ItemContentControl>().Contains(seed),
								message: "The destination seed did not enter the native visual tree.");
							Realize(seed, destination, 140);
							Assert.InRange(MeasureWidth(seed), 139, 141);
						}
						finally
						{
							destinationList.Header = null;
							seed.FormsDataContext = null;
						}

						await AssertEventually(() => UI.Xaml.Media.VisualTreeHelper.GetParent(seed) is null,
							message: "The destination seed did not detach.");
					}

					sourceList.Header = header;
					await AssertEventually(() => placeholder.IsLoaded && realizedItem.IsLoaded &&
						sourceList.GetChildren<ItemContentControl>().Contains(placeholder),
						message: "The source header did not enter the native visual tree.");
					Assert.Null(placeholder.Content);
					Realize(realizedItem, source, 260);
					Assert.InRange(MeasureWidth(realizedItem), 259, 261);
					Assert.InRange(MeasureWidth(placeholder), 259, 261);

					sourceList.Header = null;
					await AssertEventually(() => UI.Xaml.Media.VisualTreeHelper.GetParent(header) is null);
					destinationList.Header = header;
					await AssertEventually(() => placeholder.IsLoaded && realizedItem.IsLoaded &&
						destinationList.GetChildren<ItemContentControl>().Contains(placeholder),
						message: "The moved header did not enter the destination's native visual tree.");
					Assert.Same(source, realizedItem.FormsContainer);
					Assert.NotNull(realizedItem.Content);
					Assert.Null(placeholder.Content);
					Assert.InRange(MeasureWidth(realizedItem), 259, 261);
					// Read immediately so a destination row cannot overwrite an incorrect estimate.
					Assert.InRange(MeasureWidth(placeholder), expectedWidth - 1, expectedWidth + 1);
				}
				finally
				{
					realizedItem.FormsDataContext = null;
					sourceList.Header = null;
					destinationList.Header = null;
				}
			});
		}

		[Theory]
		[InlineData(88)]
		[InlineData(140)]
		public async Task LegacyHorizontalListClearsEstimateWhenItemTemplateChanges(int replacementWidth)
		{
			SetupBuilder();

			var originalTemplate = new Controls.DataTemplate(() => new Grid
			{
				WidthRequest = 600,
				HeightRequest = 60
			});
			var collectionView = new CollectionView
			{
				WidthRequest = 400,
				HeightRequest = 100,
				ItemsLayout = LinearItemsLayout.Horizontal,
				ItemsSource = Enumerable.Range(0, 20).ToArray(),
				ItemTemplate = originalTemplate
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler>(collectionView, async handler =>
			{
				var listView = Assert.IsType<FormsListView>(handler.PlatformView);
				await AssertEventually(() => listView.GetChildren<ItemContentControl>().Any(item =>
					ReferenceEquals(item.FormsDataTemplate, originalTemplate) &&
					item.Content is not null && Math.Abs(item.DesiredSize.Width - 600) <= 1));

				var placeholder = new ItemContentControl();
				listView.Header = placeholder;
				try
				{
					await AssertEventually(() => placeholder.IsLoaded);
					Assert.Null(placeholder.Content);
					var availableSize = new global::Windows.Foundation.Size(double.PositiveInfinity, 100);
					placeholder.InvalidateMeasure();
					placeholder.Measure(availableSize);
					Assert.InRange(placeholder.DesiredSize.Width, 599, 601);

					var replacementTemplate = new Controls.DataTemplate(() => new Grid
					{
						WidthRequest = replacementWidth,
						HeightRequest = 60
					});
					collectionView.ItemTemplate = replacementTemplate;
					Assert.Same(listView, handler.PlatformView);

					// Measure before yielding to the layout pass that realizes the replacement rows.
					placeholder.InvalidateMeasure();
					placeholder.Measure(availableSize);
					Assert.InRange(placeholder.DesiredSize.Width, 87, 89);

					await AssertEventually(() => listView.GetChildren<ItemContentControl>().Any(item =>
						ReferenceEquals(item.FormsDataTemplate, replacementTemplate) &&
						item.Content is not null && Math.Abs(item.DesiredSize.Width - replacementWidth) <= 1));

					placeholder.InvalidateMeasure();
					placeholder.Measure(availableSize);
					Assert.InRange(placeholder.DesiredSize.Width, replacementWidth - 1, replacementWidth + 1);
				}
				finally
				{
					listView.Header = null;
				}
			});
		}

		[Fact]
		public async Task LegacyHorizontalListClearsEstimateWhenItemsSourceChanges()
		{
			SetupBuilder();

			var template = new Controls.DataTemplate(() =>
			{
				var grid = new Grid { HeightRequest = 60 };
				grid.SetBinding(VisualElement.WidthRequestProperty, nameof(ItemWithWidth.Width));
				return grid;
			});
			var collectionView = new CollectionView
			{
				WidthRequest = 400,
				HeightRequest = 100,
				ItemsLayout = LinearItemsLayout.Horizontal,
				ItemsSource = Enumerable.Range(0, 20).Select(_ => new ItemWithWidth(600)).ToArray(),
				ItemTemplate = template
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler>(collectionView, async handler =>
			{
				var list = Assert.IsType<FormsListView>(handler.PlatformView);
				var placeholder = new ItemContentControl();
				list.Header = placeholder;
				try
				{
					var availableSize = new global::Windows.Foundation.Size(double.PositiveInfinity, 100);
					double MeasurePlaceholder()
					{
						placeholder.InvalidateMeasure();
						placeholder.Measure(availableSize);
						return placeholder.DesiredSize.Width;
					}

					bool HasMeasuredRow(double width) => list.GetChildren<ItemContentControl>().Any(item =>
						item.Content is not null && item.ItemDataContext is ItemWithWidth data && data.Width == width &&
						Math.Abs(item.DesiredSize.Width - width) <= 1);

					await AssertEventually(() => placeholder.IsLoaded && HasMeasuredRow(600));
					Assert.Null(placeholder.Content);
					Assert.InRange(MeasurePlaceholder(), 599, 601);

					collectionView.ItemsSource = Enumerable.Range(0, 20).Select(_ => new ItemWithWidth(140)).ToArray();
					Assert.Same(list, handler.PlatformView);
					Assert.Same(template, collectionView.ItemTemplate);
					// Measure before yielding to the layout pass that realizes the replacement rows.
					Assert.InRange(MeasurePlaceholder(), 87, 89);

					await AssertEventually(() => HasMeasuredRow(140));
					Assert.InRange(MeasurePlaceholder(), 139, 141);
				}
				finally
				{
					list.Header = null;
				}
			});
		}

		sealed class ItemWithWidth(double width)
		{
			public double Width { get; } = width;
		}

		[Fact]
		public async Task LegacyGroupedListIgnoresDecorationsWhenEstimatingRowHeight()
		{
			SetupBuilder();

			static Controls.DataTemplate SizedTemplate(double height) =>
				new(() => new Grid { HeightRequest = height });

			var rowTemplate = SizedTemplate(40);
			var headerTemplate = SizedTemplate(120);
			var footerTemplate = SizedTemplate(160);
			var collectionView = new CollectionView
			{
				WidthRequest = 200,
				HeightRequest = 400,
				ItemsLayout = LinearItemsLayout.Vertical,
				IsGrouped = true,
				ItemsSource = new[] { new[] { "Row" } },
				ItemTemplate = rowTemplate,
				GroupHeaderTemplate = headerTemplate,
				GroupFooterTemplate = footerTemplate
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler>(collectionView, async handler =>
			{
				var list = Assert.IsType<FormsListView>(handler.PlatformView);
				var placeholder = new ItemContentControl();
				list.Header = placeholder;
				try
				{
					ItemContentControl FindPart(Controls.DataTemplate template) => list.GetChildren<ItemContentControl>()
						.FirstOrDefault(item => ReferenceEquals(item.FormsDataTemplate, template) && item.Content is not null);

					await AssertEventually(() => placeholder.IsLoaded && FindPart(rowTemplate) is not null &&
						FindPart(headerTemplate) is not null && FindPart(footerTemplate) is not null);
					Assert.Null(placeholder.Content);
					var availableSize = new global::Windows.Foundation.Size(200, double.PositiveInfinity);
					double MeasureHeight(ItemContentControl item)
					{
						item.InvalidateMeasure();
						item.Measure(availableSize);
						return item.DesiredSize.Height;
					}

					Assert.InRange(MeasureHeight(FindPart(rowTemplate)), 39, 41);
					Assert.InRange(MeasureHeight(placeholder), 39, 41);

					Assert.InRange(MeasureHeight(FindPart(headerTemplate)), 119, 121);
					Assert.InRange(MeasureHeight(placeholder), 39, 41);

					Assert.InRange(MeasureHeight(FindPart(footerTemplate)), 159, 161);
					Assert.InRange(MeasureHeight(placeholder), 39, 41);
				}
				finally
				{
					list.Header = null;
				}
			});
		}

		[Theory]
		[InlineData(true, 120)]
		[InlineData(false, 160)]
		public async Task LegacyListIgnoresHeaderAndFooterTemplatesWhenEstimatingRowHeight(bool testHeader, int decorationHeight)
		{
			SetupBuilder();

			var rowTemplate = new Controls.DataTemplate(() => new Grid { HeightRequest = 40 });
			var decorationTemplate = new Controls.DataTemplate(() => new Grid { HeightRequest = decorationHeight });
			var collectionView = new CollectionView
			{
				WidthRequest = 200,
				HeightRequest = 400,
				ItemsLayout = LinearItemsLayout.Vertical,
				ItemsSource = new[] { "Row" },
				ItemTemplate = rowTemplate,
				Header = testHeader ? "Header" : null,
				HeaderTemplate = testHeader ? decorationTemplate : null,
				Footer = testHeader ? null : "Footer",
				FooterTemplate = testHeader ? null : decorationTemplate
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler>(collectionView, async handler =>
			{
				var list = Assert.IsType<FormsListView>(handler.PlatformView);
				var placeholder = new ItemContentControl();
				// Put the probe on the same list without replacing the template under test.
				if (testHeader)
					list.Footer = placeholder;
				else
					list.Header = placeholder;

				try
				{
					ItemContentControl FindPart(Controls.DataTemplate template) => list.GetChildren<ItemContentControl>()
						.FirstOrDefault(item => item.IsLoaded && item.Content is not null &&
							ReferenceEquals(item.FormsDataTemplate, template));

					await AssertEventually(() => placeholder.IsLoaded && FindPart(rowTemplate) is not null &&
						FindPart(decorationTemplate) is not null);
					Assert.Null(placeholder.Content);

					var availableSize = new global::Windows.Foundation.Size(200, double.PositiveInfinity);
					double MeasureHeight(ItemContentControl item)
					{
						item.InvalidateMeasure();
						item.Measure(availableSize);
						return item.DesiredSize.Height;
					}

					Assert.InRange(MeasureHeight(FindPart(rowTemplate)), 39, 41);
					Assert.InRange(MeasureHeight(placeholder), 39, 41);

					// Measure the probe before another layout pass can remeasure the row.
					Assert.InRange(MeasureHeight(FindPart(decorationTemplate)), decorationHeight - 1, decorationHeight + 1);
					Assert.InRange(MeasureHeight(placeholder), 39, 41);
				}
				finally
				{
					if (testHeader)
						list.Footer = null;
					else
						list.Header = null;
				}
			});
		}

		[Fact]
		public async Task LegacyHorizontalListIsScrollableDuringInitialLayoutIssue32579()
		{
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				RegisterCommonHandlers(handlers);
				handlers.AddHandler<CollectionView, CollectionViewHandler>();
				handlers.AddHandler<Image, ImageHandler>();
			}));

			await InvokeOnMainThreadAsync(async () =>
			{
				UI.Xaml.Controls.ScrollViewer scrollViewer = null;
				UI.Dispatching.DispatcherQueueTimer observationTimer = null;
				var subscriptions = new List<(DependencyProperty Property, long Token)>();
				var samples = new List<(TimeSpan Time, string Source, double Extent, double Viewport, UI.Xaml.Visibility Bar)>();
				var clock = Stopwatch.StartNew();
				var settlementWindow = TimeSpan.FromMilliseconds(500);
				var observationWindow = settlementWindow + TimeSpan.FromSeconds(2);
				var observing = true;
				TimeSpan? firstViewportSample = null;
				TimeSpan? firstArrangedItemSample = null;
				var startupComplete = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

				void Capture(string source)
				{
					if (observing && scrollViewer is not null)
					{
						var now = clock.Elapsed;
						var viewport = scrollViewer.ViewportWidth;
						samples.Add((now, source, scrollViewer.ExtentWidth, viewport, scrollViewer.ComputedHorizontalScrollBarVisibility));
						// Property notifications can see intermediate values; a timer also works when WinUI is idle.
						if (viewport > 0 && source is "Layout" or "Rendering" or "Timer")
							firstViewportSample ??= now;
					}
				}

				void OnLayoutUpdated(object sender, object args) => Capture("Layout");

				void OnRendering(object sender, object args) => Capture("Rendering");

				void OnObservationTick(UI.Dispatching.DispatcherQueueTimer sender, object args)
				{
					Capture("Timer");
					// Observe the arranged template root rather than a managed child SizeChanged event.
					if (firstViewportSample.HasValue && firstArrangedItemSample is null &&
						scrollViewer.GetChildren<ItemContentControl>().Any(item =>
							item?.Content is UI.Xaml.FrameworkElement { IsLoaded: true, ActualWidth: > 0, ActualHeight: > 0 }))
					{
						firstArrangedItemSample = clock.Elapsed;
					}

					if (firstViewportSample is { } viewport && firstArrangedItemSample is { } arranged &&
						clock.Elapsed - (viewport > arranged ? viewport : arranged) >= observationWindow)
						startupComplete.TrySetResult();
				}

				var collectionView = new CollectionView
				{
					WidthRequest = 400,
					HeightRequest = 100,
					HorizontalScrollBarVisibility = ScrollBarVisibility.Default,
					ItemsLayout = LinearItemsLayout.Horizontal,
					ItemsSource = Enumerable.Range(1, 20).Select(i => $"Monkey {i}").ToArray(),
					ItemTemplate = new Controls.DataTemplate(CreateItem)
				};

				// Match the content-sized HorizontalListPage template without a network image.
				Grid CreateItem()
				{
					var grid = new Grid
					{
						Padding = 10,
						RowDefinitions = new RowDefinitionCollection { new(35), new(35) },
						ColumnDefinitions = new ColumnDefinitionCollection { new(70), new(140) }
					};
					var image = new Image { Source = "white.png", Aspect = Aspect.AspectFill, HeightRequest = 60, WidthRequest = 60 };
					Grid.SetRowSpan(image, 2);
					grid.Add(image);
					var name = new Label { FontAttributes = FontAttributes.Bold, LineBreakMode = LineBreakMode.TailTruncation };
					name.SetBinding(Label.TextProperty, ".");
					grid.Add(name, 1, 0);
					grid.Add(new Label
					{
						Text = "Location",
						FontAttributes = FontAttributes.Italic,
						LineBreakMode = LineBreakMode.TailTruncation,
						VerticalOptions = LayoutOptions.End
					}, 1, 1);
					return grid;
				}

				void OnHandlerChanged(object sender, EventArgs args)
				{
					if (collectionView.Handler is not CollectionViewHandler handler || scrollViewer is not null)
						return;

					var list = Assert.IsType<FormsListView>(handler.PlatformView);
					Assert.False(list.IsLoaded);

					// Expand only the control template, not layout or item realization. Hook the
					// real viewer before the window helper attaches the list and runs first layout.
					list.ApplyTemplate();
					scrollViewer = list.GetFirstDescendant<UI.Xaml.Controls.ScrollViewer>();
					Assert.NotNull(scrollViewer);
					Assert.Equal(0, scrollViewer.ViewportWidth);

					foreach (var property in new[]
					{
						UI.Xaml.Controls.ScrollViewer.ExtentWidthProperty,
						UI.Xaml.Controls.ScrollViewer.ViewportWidthProperty,
						UI.Xaml.Controls.ScrollViewer.ComputedHorizontalScrollBarVisibilityProperty
					})
					{
						var token = scrollViewer.RegisterPropertyChangedCallback(property,
							(_, changed) => Capture(changed == UI.Xaml.Controls.ScrollViewer.ExtentWidthProperty
								? "Extent" : changed == UI.Xaml.Controls.ScrollViewer.ViewportWidthProperty ? "Viewport" : "Bar"));
						subscriptions.Add((property, token));
					}

					scrollViewer.LayoutUpdated += OnLayoutUpdated;
					Capture("BeforeAttachment");
					// An idle WinUI window need not produce frames throughout the observation.
					observationTimer = list.DispatcherQueue.CreateTimer();
					observationTimer.Interval = TimeSpan.FromMilliseconds(16);
					observationTimer.IsRepeating = true;
					observationTimer.Tick += OnObservationTick;
					observationTimer.Start();
				}

				collectionView.HandlerChanged += OnHandlerChanged;
				UI.Xaml.Media.CompositionTarget.Rendering += OnRendering;
				try
				{
					await CreateHandlerAndAddToWindow<CollectionViewHandler>(collectionView, async handler =>
					{
						try
						{
							await startupComplete.Task.WaitAsync(TimeSpan.FromSeconds(5));
						}
						catch (TimeoutException)
						{
							Assert.Fail($"Startup did not complete the {observationWindow.TotalSeconds:F1}-second observation window. First viewport: {firstViewportSample?.TotalMilliseconds:F0}ms; first arranged item: {firstArrangedItemSample?.TotalMilliseconds:F0}ms. {DescribeSamples()}");
						}

						observing = false;
						Assert.Same(scrollViewer, handler.PlatformView.GetFirstDescendant<UI.Xaml.Controls.ScrollViewer>());
						Assert.Contains(samples, sample => sample.Source == "BeforeAttachment" && sample.Viewport == 0);
						Assert.True(scrollViewer.ViewportWidth > 0, $"The native viewport was lost during startup. {DescribeSamples()}");

						// Property notifications can contain intermediate, inconsistent extent/viewport
						// pairs within one layout pass. Assert completed layouts and observation samples,
						// while retaining all notifications in the diagnostic history.
						var layouts = samples.Where(sample => sample.Viewport > 0 &&
							sample.Source is "Layout" or "Rendering" or "Timer").ToArray();
						Assert.NotEmpty(layouts);
						foreach (var sample in layouts)
						{
							if (!double.IsFinite(sample.Extent) || !(sample.Extent > sample.Viewport) || sample.Bar != UI.Xaml.Visibility.Visible)
								Assert.Fail($"Horizontal scrolling collapsed during startup (issue #32579): {DescribeSample(sample)}. {DescribeSamples()}");
						}

						// Allow estimates to converge in one direction during initial settlement,
						// but catch reversals even then and repeated resizing after settlement.
						const double tolerance = 1;
						var observations = layouts.Where(sample => sample.Source is "Rendering" or "Timer").ToArray();
						var previous = observations[0];
						var settlementDirection = 0;
						var postSettlementChanges = 0;
						foreach (var sample in observations.Skip(1))
						{
							if (Math.Abs(sample.Viewport - previous.Viewport) > tolerance)
							{
								previous = sample;
								settlementDirection = 0;
								continue;
							}

							var delta = sample.Extent - previous.Extent;
							if (Math.Abs(delta) <= tolerance)
								continue;

							var direction = Math.Sign(delta);
							var isSettling = sample.Time - firstViewportSample.Value < settlementWindow;
							if (isSettling)
							{
								if (settlementDirection != 0 && settlementDirection != direction)
									Assert.Fail($"Horizontal extent reversed during startup settlement (issue #32579): {DescribeSample(previous)} -> {DescribeSample(sample)}. {DescribeSamples()}");
								settlementDirection = direction;
							}
							else if (++postSettlementChanges > 1)
								Assert.Fail($"Horizontal extent changed repeatedly at a stable viewport (issue #32579): {DescribeSample(previous)} -> {DescribeSample(sample)}. {DescribeSamples()}");

							previous = sample;
						}
					});
				}
				finally
				{
					observing = false;
					collectionView.HandlerChanged -= OnHandlerChanged;
					UI.Xaml.Media.CompositionTarget.Rendering -= OnRendering;
					if (observationTimer is not null)
					{
						observationTimer.Stop();
						observationTimer.Tick -= OnObservationTick;
					}
					if (scrollViewer is not null)
					{
						scrollViewer.LayoutUpdated -= OnLayoutUpdated;
						foreach (var subscription in subscriptions)
							scrollViewer.UnregisterPropertyChangedCallback(subscription.Property, subscription.Token);
					}
				}

				string DescribeSamples() => string.Join("; ", samples.Take(40)
					.Concat(samples.Skip(Math.Max(40, samples.Count - 40))).Select(DescribeSample));

				static string DescribeSample((TimeSpan Time, string Source, double Extent, double Viewport, UI.Xaml.Visibility Bar) sample) =>
					$"{sample.Source}@{sample.Time.TotalMilliseconds:F0}ms, extent={sample.Extent:F1}, viewport={sample.Viewport:F1}, bar={sample.Bar}";
			});
		}

		[Fact]
		public async Task CollectionView2ResynchronizesInitiallySelectedItemVisualState()
		{
			SetupBuilderCollectionView2();
			var items = new[] { "First", "Second" };
			await InvokeOnMainThreadAsync(() =>
			{
				var template = new Controls.DataTemplate(() =>
				{
					var row = new Label();
					var commonStates = new Controls.VisualStateGroup { Name = "CommonStates" };
					commonStates.States.Add(new Controls.VisualState { Name = "Normal" });
					commonStates.States.Add(new Controls.VisualState { Name = "Selected" });
					Controls.VisualStateManager.SetVisualStateGroups(row, new VisualStateGroupList { commonStates });
					return row;
				});
				var collectionView = new CollectionView
				{
					SelectionMode = SelectionMode.Single,
					ItemsSource = items,
					SelectedItem = items[0],
					ItemTemplate = template
				};
				var handler = CreateHandler<CollectionViewHandler2>(collectionView);

				// Bind before WinUI layout can run the handler's separate selection update.
				var factory = Assert.IsType<ItemFactory>(handler.PlatformView.ItemTemplate);
				var args = new ElementFactoryGetArgs
				{
					Data = new ItemTemplateContext2(template, items[0], collectionView)
				};
				var container = factory.GetElement(args);
				try
				{
					var row = Assert.Single(collectionView.LogicalChildrenInternal.OfType<Label>());
					var commonStates = Assert.Single(Controls.VisualStateManager.GetVisualStateGroups(row));
					Assert.Equal("Selected", commonStates.CurrentState?.Name);
					Assert.True(row.IsItemSelected);

					var original = container;
					factory.RecycleElement(new ElementFactoryRecycleArgs { Element = original });
					container = null;
					Assert.True(Controls.VisualStateManager.GoToState(row, "Normal"));
					Assert.Equal("Normal", commonStates.CurrentState?.Name);
					Assert.True(row.IsItemSelected);
					container = factory.GetElement(args);

					Assert.Same(original, container);
					Assert.True(row.IsItemSelected);
					Assert.Equal("Selected", commonStates.CurrentState?.Name);

					collectionView.SelectedItem = items[1];
					factory.RecycleElement(new ElementFactoryRecycleArgs { Element = container });
					container = null;
					container = factory.GetElement(args);

					Assert.Same(original, container);
					Assert.Same(row, Assert.Single(collectionView.LogicalChildrenInternal.OfType<Label>()));
					Assert.False(row.IsItemSelected);
					Assert.Equal("Normal", commonStates.CurrentState?.Name);
				}
				finally
				{
					if (container is not null)
						factory.RecycleElement(new ElementFactoryRecycleArgs { Element = container });
					((IElementHandler)handler).DisconnectHandler();
				}
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task CollectionView2RecyclesSharedContentViewTemplateOnlyWithinItsRole(bool footerFirst)
		{
			SetupBuilderCollectionView2();
			await InvokeOnMainThreadAsync(() =>
			{
				var template = new Controls.DataTemplate(() => new ContentView());
				var collectionView = new CollectionView { IsGrouped = true, ItemTemplate = template, GroupFooterTemplate = template };
				var handler = CreateHandler<CollectionViewHandler2>(collectionView);
				var factory = Assert.IsType<ItemFactory>(handler.PlatformView.ItemTemplate);
				try
				{
					var first = RecycleForRole(footerFirst);
					var second = RecycleForRole(!footerFirst);

					Assert.NotSame(first, second);
					Assert.Same(first, RecycleForRole(footerFirst));
					Assert.Same(second, RecycleForRole(!footerFirst));
				}
				finally
				{
					((IElementHandler)handler).DisconnectHandler();
				}

				UIElement RecycleForRole(bool isFooter)
				{
					var element = factory.GetElement(new ElementFactoryGetArgs
					{
						Data = new ItemTemplateContext2(template, new object(), collectionView, isFooter: isFooter),
					});
					Assert.IsType<UI.Xaml.Controls.ItemContainer>(element);
					factory.RecycleElement(new ElementFactoryRecycleArgs { Element = element });
					return element;
				}
			});
		}

		[Theory]
		[InlineData(null, "Normal")]
		[InlineData("CommonStates", "Disabled")]
		[InlineData("AvailabilityStates", "Normal")]
		public async Task CollectionView2ClearsSelectionWhenReboundToDisabledItem(
			string disabledGroupName, string expectedState)
		{
			SetupBuilderCollectionView2();
			var selectedItem = new { IsEnabled = true };
			var disabledItem = new { IsEnabled = false };
			await InvokeOnMainThreadAsync(() =>
			{
				var template = new Controls.DataTemplate(() =>
				{
					var row = new Label { TextColor = Colors.Black };
					row.SetBinding(Label.IsEnabledProperty, new Controls.Binding(nameof(selectedItem.IsEnabled)));
					var commonStates = new Controls.VisualStateGroup { Name = "CommonStates" };
					commonStates.States.Add(new Controls.VisualState { Name = "Normal" });
					commonStates.States.Add(new Controls.VisualState
					{
						Name = "Selected",
						Setters =
						{
							new Controls.Setter { Property = Label.TextColorProperty, Value = Colors.Red },
							new Controls.Setter { Property = Label.OpacityProperty, Value = 0.75 }
						}
					});
					var groups = new VisualStateGroupList { commonStates };
					if (disabledGroupName is not null)
					{
						var disabledGroup = commonStates;
						if (disabledGroupName != commonStates.Name)
						{
							disabledGroup = new Controls.VisualStateGroup { Name = disabledGroupName };
							groups.Add(disabledGroup);
						}

						disabledGroup.States.Add(new Controls.VisualState
						{
							Name = "Disabled",
							Setters = { new Controls.Setter { Property = Label.OpacityProperty, Value = 0.5 } }
						});
					}

					Controls.VisualStateManager.SetVisualStateGroups(row, groups);
					return row;
				});
				var collectionView = new CollectionView
				{
					SelectionMode = SelectionMode.Single,
					ItemsSource = new[] { selectedItem, disabledItem },
					SelectedItem = selectedItem,
					ItemTemplate = template
				};
				var handler = CreateHandler<CollectionViewHandler2>(collectionView);
				var factory = Assert.IsType<ItemFactory>(handler.PlatformView.ItemTemplate);
				var container = factory.GetElement(new ElementFactoryGetArgs
				{
					Data = new ItemTemplateContext2(template, selectedItem, collectionView)
				});

				try
				{
					var row = Assert.Single(collectionView.LogicalChildrenInternal.OfType<Label>());
					var groups = Controls.VisualStateManager.GetVisualStateGroups(row);
					var commonStates = Assert.Single(groups, group => group.Name == "CommonStates");
					Assert.True(row.IsEnabled);
					Assert.True(row.IsItemSelected);
					Assert.Equal("Selected", commonStates.CurrentState?.Name);
					Assert.Equal(Colors.Red, row.TextColor);
					Assert.Equal(0.75, row.Opacity);

					var original = container;
					factory.RecycleElement(new ElementFactoryRecycleArgs { Element = original });
					container = null;
					container = factory.GetElement(new ElementFactoryGetArgs
					{
						Data = new ItemTemplateContext2(template, disabledItem, collectionView)
					});

					Assert.Same(original, container);
					Assert.Same(row, Assert.Single(collectionView.LogicalChildrenInternal.OfType<Label>()));
					Assert.False(row.IsEnabled);
					Assert.False(row.IsItemSelected);
					Assert.Equal(expectedState, commonStates.CurrentState?.Name);
					Assert.Equal(Colors.Black, row.TextColor);
					if (disabledGroupName is not null)
					{
						var disabledGroup = Assert.Single(groups, group => group.Name == disabledGroupName);
						Assert.Equal("Disabled", disabledGroup.CurrentState?.Name);
						Assert.Equal(0.5, row.Opacity);
					}
					else
					{
						Assert.Equal(1d, row.Opacity);
					}
				}
				finally
				{
					if (container is not null)
						factory.RecycleElement(new ElementFactoryRecycleArgs { Element = container });
					((IElementHandler)handler).DisconnectHandler();
				}
			});
		}

		[Fact]
		public async Task LegacyCollectionResetRefreshesWholeItemBinding()
		{
			SetupBuilder();

			var first = new StringBuilder("First item");
			var second = new StringBuilder("Second item");
			var items = new ResettableItems<StringBuilder> { first, second };
			var collectionView = new CollectionView
			{
				HeightRequest = 400,
				WidthRequest = 400,
				Header = new Label { Text = "Items" },
				ItemsSource = items,
				ItemTemplate = new Controls.DataTemplate(() =>
				{
					var label = new Label();
					label.SetBinding(Label.TextProperty, new Binding(".", converter: new ToStringValueConverter()));
					return label;
				}),
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler>(collectionView, async handler =>
			{
				bool HasNativeText(string text) => handler.PlatformView.GetChildren<UI.Xaml.Controls.TextBlock>()
					.Any(label => label.IsLoaded && label.Text == text);

				await AssertEventually(() => HasNativeText("First item") && HasNativeText("Second item"));

				first.Append(" updated");
				second.Append(" updated");
				items.RaiseReset();

				await AssertEventually(() => HasNativeText("First item updated") && HasNativeText("Second item updated"));
			});
		}

		[Fact]
		public async Task LegacyRowRebindRealizesFromOneTemplateContext()
		{
			SetupBuilder();

			var collectionView = new CollectionView();
			await CreateHandlerAndAddToWindow<CollectionViewHandler>(collectionView, async handler =>
			{
				var listView = Assert.IsType<FormsListView>(handler.PlatformView);
				var firstItem = "First item";
				var secondItem = new ResetBindingItem { Text = "Second item" };
				var firstTemplate = new Controls.DataTemplate(() => new Label());
				var secondTemplate = new RecordingTemplateSelector(new Controls.DataTemplate(() => new Label()));
				var secondContainer = new CollectionView();
				var secondMauiContext = new MauiContext(handler.MauiContext.Services);
				var nativeRow = new ItemContentControl();

				static void Bind(ItemContentControl row, DependencyProperty property, string path) =>
					row.SetBinding(property, new UI.Xaml.Data.Binding { Path = new PropertyPath(path) });

				Bind(nativeRow, ItemContentControl.FormsDataTemplateProperty, nameof(ItemTemplateContext.FormsDataTemplate));
				Bind(nativeRow, ItemContentControl.FormsContainerProperty, nameof(ItemTemplateContext.Container));
				Bind(nativeRow, ItemContentControl.MauiContextProperty, nameof(ItemTemplateContext.MauiContext));
				nativeRow.DataContext = new ItemTemplateContext(firstTemplate, firstItem, collectionView, mauiContext: handler.MauiContext);

				listView.Header = nativeRow;
				try
				{
					await AssertEventually(() => nativeRow.IsLoaded && ReferenceEquals(nativeRow.FormsDataTemplate, firstTemplate));
					var firstView = nativeRow.GetVisualElement();
					Assert.Same(firstItem, firstView.BindingContext);

					nativeRow.DataContext = new ItemTemplateContext(secondTemplate, secondItem, secondContainer, mauiContext: secondMauiContext);

					var selection = Assert.Single(secondTemplate.Selections);
					Assert.Same(secondItem, selection.Item);
					Assert.Same(secondContainer, selection.Container);
					var secondView = nativeRow.GetVisualElement();
					Assert.NotSame(firstView, secondView);
					Assert.Same(secondItem, secondView.BindingContext);
					Assert.Same(secondContainer, secondView.Parent);
					Assert.Same(secondMauiContext, secondView.Handler.MauiContext);
					Assert.Null(firstView.Parent);
				}
				finally
				{
					listView.Header = null;
				}
			});
		}

		[Fact]
		public async Task LegacyCollectionViewReparentsSharedContentViewTemplateBetweenRowAndFooter()
		{
			SetupBuilder();
			var template = new Controls.DataTemplate(() => new ContentView { HeightRequest = 40, Content = new Label { Text = "Item" } });
			var collectionView = new CollectionView { IsGrouped = true, ItemTemplate = template, GroupFooterTemplate = template };
			await CreateHandlerAndAddToWindow<CollectionViewHandler>(collectionView, async handler =>
			{
				var listView = Assert.IsType<FormsListView>(handler.PlatformView);
				var footerItem = new object();
				var nativeRow = new ItemContentControl
				{
					DataContext = new ItemTemplateContext(template, new object(), collectionView, mauiContext: handler.MauiContext),
				};
				listView.Header = nativeRow;
				try
				{
					var row = Assert.IsType<ContentView>(nativeRow.GetVisualElement());
					var native = Assert.IsAssignableFrom<FrameworkElement>(row.Handler.PlatformView);
					var rowHost = Assert.IsAssignableFrom<FrameworkElement>(nativeRow.Content);
					await AssertEventually(() => native.IsLoaded && ReferenceEquals(UI.Xaml.Media.VisualTreeHelper.GetParent(native), rowHost));

					nativeRow.DataContext = new GroupFooterItemTemplateContext(template, footerItem, collectionView, mauiContext: handler.MauiContext);
					Assert.Same(row, nativeRow.GetVisualElement());
					Assert.Same(native, nativeRow.Content);
					await AssertEventually(() => native.IsLoaded && native.GetParentOfType<ItemContentControl>() == nativeRow);

					nativeRow.DataContext = new ItemTemplateContext(template, footerItem, collectionView, mauiContext: handler.MauiContext);
					var reboundHost = Assert.IsAssignableFrom<FrameworkElement>(nativeRow.Content);
					Assert.NotSame(native, reboundHost);
					Assert.Same(row, nativeRow.GetVisualElement());
					await AssertEventually(() => native.IsLoaded && ReferenceEquals(UI.Xaml.Media.VisualTreeHelper.GetParent(native), reboundHost));
				}
				finally
				{
					listView.Header = null;
				}
			});
		}

		sealed class RecordingTemplateSelector(Controls.DataTemplate template) : Controls.DataTemplateSelector
		{
			public List<(object Item, BindableObject Container)> Selections { get; } = new();

			protected override Controls.DataTemplate OnSelectTemplate(object item, BindableObject container)
			{
				Selections.Add((item, container));
				return template;
			}
		}

		[Fact]
		public async Task LegacyCollectionResetRefreshesRetainedRowWithoutReapplyingOneTimeOrSourceOnlyBindings()
		{
			SetupBuilder();

			var item = new ResetBindingItem { Text = "Before reset" };
			var items = new ResettableItems<ResetBindingItem> { item };
			var collectionView = new CollectionView();

			await CreateHandlerAndAddToWindow<CollectionViewHandler>(collectionView, handler =>
			{
				var live = new Label();
				live.SetBinding(Label.TextProperty, nameof(ResetBindingItem.Text));
				var once = new Label();
				once.SetBinding(Label.TextProperty, new Binding(nameof(ResetBindingItem.Text), mode: BindingMode.OneTime));
				var sourceOnly = new Label { Text = "From the row" };
				sourceOnly.SetBinding(Label.TextProperty, new Binding(nameof(ResetBindingItem.Sink), mode: BindingMode.OneWayToSource));

				var span = new Span();
				span.SetBinding(Span.TextProperty, new Binding(".", converter: new ToStringValueConverter()));
				var formatted = new Label { FormattedText = new FormattedString { Spans = { span } } };

				var row = new VerticalStackLayout { Children = { live, once, sourceOnly, formatted } };
				var template = new Controls.DataTemplate(() => row);
				using var contexts = new ObservableItemTemplateCollection(items, template, collectionView, mauiContext: handler.MauiContext);
				var nativeRow = new ItemContentControl
				{
					DataContext = contexts[0],
				};
				var retainedContent = nativeRow.Content;
				Assert.NotNull(retainedContent);
				Assert.Equal("Before reset", live.Text);
				Assert.Equal("Before reset", once.Text);
				Assert.Equal("Before reset", span.Text);
				Assert.True(item.SinkWrites > 0);
				var sinkWrites = item.SinkWrites;

				item.Text = "After reset";
				items.RaiseReset();
				// Deliver the new wrapper to the same realized container, independent of WinUI recycling.
				nativeRow.DataContext = contexts[0];

				Assert.Same(retainedContent, nativeRow.Content);
				Assert.Same(item, row.BindingContext);
				Assert.Equal("After reset", live.Text);
				Assert.Equal("Before reset", once.Text);
				Assert.Equal(sinkWrites, item.SinkWrites);
				Assert.Equal("After reset", span.Text);
			});
		}

		sealed class ResetBindingItem
		{
			public string Text { get; set; }
			public int SinkWrites { get; private set; }

			public string Sink
			{
				set => SinkWrites++;
			}

			public override string ToString() => Text;
		}

		sealed class ResettableItems<T> : ObservableCollection<T>
		{
			public void RaiseReset() => OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
		}

		[Fact]
		public async Task LegacyHeaderAndFooterTemplatesAreCleanedUpOnDisconnect()
		{
			SetupBuilder();

			var header = new Label { Text = "Header" };
			var footer = new Label { Text = "Footer" };
			Label realizedHeader = null;
			Label realizedFooter = null;
			var collectionView = new CollectionView
			{
				HeightRequest = 400,
				WidthRequest = 400,
				ItemsSource = new[] { "Item" },
				Header = header,
				Footer = footer,
				HeaderTemplate = new Controls.DataTemplate(() =>
				{
					realizedHeader = new Label();
					realizedHeader.SetBinding(Label.TextProperty, nameof(Label.Text));
					return realizedHeader;
				}),
				FooterTemplate = new Controls.DataTemplate(() =>
				{
					realizedFooter = new Label();
					realizedFooter.SetBinding(Label.TextProperty, nameof(Label.Text));
					return realizedFooter;
				})
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler>(collectionView, async handler =>
			{
				await AssertEventually(() => realizedHeader?.IsLoaded == true && realizedFooter?.IsLoaded == true);

				var headerView = realizedHeader;
				var footerView = realizedFooter;
				var headerHandler = Assert.IsAssignableFrom<IElementHandler>(headerView.Handler);
				var footerHandler = Assert.IsAssignableFrom<IElementHandler>(footerView.Handler);
				Assert.Same(headerView, headerHandler.VirtualView);
				Assert.Same(footerView, footerHandler.VirtualView);
				Assert.Contains(headerView, collectionView.LogicalChildrenInternal);
				Assert.Contains(footerView, collectionView.LogicalChildrenInternal);

				((IElementHandler)handler).DisconnectHandler();

				Assert.Null(headerHandler.VirtualView);
				Assert.Null(footerHandler.VirtualView);
				Assert.DoesNotContain(headerView, collectionView.LogicalChildrenInternal);
				Assert.DoesNotContain(footerView, collectionView.LogicalChildrenInternal);
			});
		}

		[Fact]
		public async Task LegacyGroupFooterIsCleanedUpWhenItemsSourceIsCleared()
		{
			SetupBuilder();

			var group = new[] { "Item" };
			Label realizedFooter = null;
			var collectionView = new CollectionView
			{
				HeightRequest = 300,
				WidthRequest = 300,
				IsGrouped = true,
				ItemsSource = new[] { group },
				ItemTemplate = new Controls.DataTemplate(() => new Label { Text = "Item" }),
				GroupFooterTemplate = new Controls.DataTemplate(() => realizedFooter = new Label { Text = "Group footer" })
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler>(collectionView, async handler =>
			{
				await AssertEventually(() => realizedFooter?.IsLoaded == true);

				var footer = realizedFooter;
				var footerHandler = Assert.IsAssignableFrom<IElementHandler>(footer.Handler);
				Assert.Same(footer, footerHandler.VirtualView);
				Assert.Same(group, footer.BindingContext);
				Assert.Contains(footer, collectionView.LogicalChildrenInternal);

				collectionView.ItemsSource = null;

				Assert.Null(footerHandler.VirtualView);
				Assert.DoesNotContain(footer, collectionView.LogicalChildrenInternal);
			});
		}

		[Fact]
		public async Task LegacyHorizontalGridGrowsWhenRealizedItemTextChanges()
		{
			SetupBuilder();

			var item = new NotifyingTextItem();
			var collectionView = new CollectionView
			{
				WidthRequest = 400,
				HeightRequest = 160,
				ItemsSource = new[] { new NotifyingTextItem(), item },
				ItemsLayout = new GridItemsLayout(1, ItemsLayoutOrientation.Horizontal),
				ItemSizingStrategy = ItemSizingStrategy.MeasureAllItems,
				ItemTemplate = new Controls.DataTemplate(() =>
				{
					var label = new Label { LineBreakMode = LineBreakMode.NoWrap };
					label.SetBinding(Label.TextProperty, nameof(NotifyingTextItem.Text));
					return label;
				})
			};

			await RunLegacyHorizontalGridSizingTest(collectionView, async handler =>
			{
				var grid = Assert.IsType<FormsGridView>(handler.PlatformView);
				await AssertEventually(() =>
					grid.ItemsPanelRoot is UI.Xaml.Controls.ItemsWrapGrid { ItemHeight: > 0, ItemWidth: > 0 } &&
					grid.ContainerFromIndex(0) is UI.Xaml.Controls.GridViewItem { ActualWidth: > 0 } &&
					grid.ContainerFromIndex(1) is UI.Xaml.Controls.GridViewItem { ActualWidth: > 0 } realized &&
					realized.GetFirstDescendant<UI.Xaml.Controls.TextBlock>() is { IsLoaded: true, Text: "Short" });

				var panel = Assert.IsType<UI.Xaml.Controls.ItemsWrapGrid>(grid.ItemsPanelRoot);
				var first = Assert.IsType<UI.Xaml.Controls.GridViewItem>(grid.ContainerFromIndex(0));
				var container = Assert.IsType<UI.Xaml.Controls.GridViewItem>(grid.ContainerFromIndex(1));
				var text = container.GetFirstDescendant<UI.Xaml.Controls.TextBlock>();
				var initialWidth = panel.ItemWidth;
				var initialHeight = panel.ItemHeight;
				const string longText = "A much longer item name";
				var widthProbe = new UI.Xaml.Controls.TextBlock
				{
					Text = longText,
					FontFamily = text.FontFamily,
					FontSize = text.FontSize,
					FontWeight = text.FontWeight,
					FontStyle = text.FontStyle
				};
				widthProbe.Measure(new global::Windows.Foundation.Size(double.PositiveInfinity, double.PositiveInfinity));
				var requiredWidth = widthProbe.DesiredSize.Width;
				Assert.True(requiredWidth > initialWidth + 1);

				item.Text = longText;

				await AssertEventually(() => text.Text == longText && panel.ItemWidth >= requiredWidth - 1 &&
					container.ActualWidth >= requiredWidth - 1 && first.ActualWidth >= requiredWidth - 1);
				Assert.Same(container, grid.ContainerFromIndex(1));
				Assert.Same(text, container.GetFirstDescendant<UI.Xaml.Controls.TextBlock>());
				Assert.Equal(initialHeight, panel.ItemHeight);
			});
		}

		sealed class NotifyingTextItem : BindableObject
		{
			string _text = "Short";

			public string Text
			{
				get => _text;
				set
				{
					_text = value;
					OnPropertyChanged();
				}
			}
		}

		[Fact]
		public async Task LegacyHorizontalGridRemeasuresItemWidthsWhenRowHeightChanges()
		{
			SetupBuilder();

			var collectionView = new CollectionView
			{
				WidthRequest = 400,
				HeightRequest = 100,
				ItemsSource = new[] { "Item" },
				ItemsLayout = new GridItemsLayout(1, ItemsLayoutOrientation.Horizontal),
				ItemTemplate = new Controls.DataTemplate(() => new HeightDependentGridItem())
			};

			await RunLegacyHorizontalGridSizingTest(collectionView, async handler =>
			{
				var gridView = Assert.IsType<FormsGridView>(handler.PlatformView);
				await AssertEventually(() =>
					gridView.ItemsPanelRoot is UI.Xaml.Controls.ItemsWrapGrid { ItemHeight: > 0, ItemWidth: > 0 } &&
					gridView.ContainerFromIndex(0) is UI.Xaml.Controls.GridViewItem { ActualWidth: > 0 });

				var panel = Assert.IsType<UI.Xaml.Controls.ItemsWrapGrid>(gridView.ItemsPanelRoot);
				var initialHeight = panel.ItemHeight;
				var initialWidth = panel.ItemWidth;

				collectionView.HeightRequest = 200;
				await AssertEventually(() => panel.ItemHeight > initialHeight + 50 && panel.ItemWidth > initialWidth + 50);

				collectionView.HeightRequest = 100;
				await AssertEventually(() => Math.Abs(panel.ItemHeight - initialHeight) < 1);
				await AssertEventually(() => Math.Abs(panel.ItemWidth - initialWidth) < 1);
			});
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(false, true)]
		public async Task LegacyHorizontalGridOffscreenWideItemsDoNotMoveVisibleItem(bool includeHeader, bool growTwice)
		{
			SetupBuilder();

			// WinUI can run the phase-1 container callbacks of the two wide items in separate dispatcher turns,
			// letting the first scroll correction run between the width increases. Every attempt still checks that
			// the visible item stays put; only the batched two-growth scenario needs another attempt.
			const int maxAttempts = 3;
			for (var attempt = 1; ; attempt++)
			{
				var growthsBeforeFirstCorrection = await RunLegacyHorizontalGridOffscreenWideItemsScenario(includeHeader, growTwice);
				if (!growTwice || growthsBeforeFirstCorrection >= 2)
				{
					return;
				}

				Assert.True(attempt < maxAttempts, "Both width increases must occur before the first scroll correction.");
			}
		}

		async Task<int> RunLegacyHorizontalGridOffscreenWideItemsScenario(bool includeHeader, bool growTwice)
		{
			const int span = 4;
			const double headerWidth = 120;
			// Keep the wide items beyond WinUI's initial realization cache after scrolling to the anchor.
			const double minimumItemWidth = 120;
			var items = Enumerable.Repeat("Item", 80)
				.Append(new string('W', 24));
			if (growTwice)
			{
				items = items.Append(new string('W', 48));
			}
			var itemArray = items.ToArray();
			var lastItemIndex = itemArray.Length - 1;
			var collectionView = new CollectionView
			{
				WidthRequest = 360,
				HeightRequest = 320,
				ItemsSource = itemArray,
				ItemsLayout = new GridItemsLayout(span, ItemsLayoutOrientation.Horizontal),
				ItemSizingStrategy = ItemSizingStrategy.MeasureAllItems,
				Header = includeHeader ? "Leading header" : null,
				HeaderTemplate = includeHeader
					? new Controls.DataTemplate(() => new Label { Text = "Leading header", WidthRequest = headerWidth, HeightRequest = 40 })
					: null,
				ItemTemplate = new Controls.DataTemplate(() =>
				{
					var label = new Label { LineBreakMode = LineBreakMode.NoWrap, MinimumWidthRequest = minimumItemWidth };
					label.SetBinding(Label.TextProperty, ".");
					return label;
				})
			};

			var observedGrowthsBeforeFirstCorrection = 0;
			await RunLegacyHorizontalGridSizingTest(collectionView, async handler =>
			{
				var gridView = Assert.IsType<FormsGridView>(handler.PlatformView);
				var scrollViewer = gridView.GetFirstDescendant<UI.Xaml.Controls.ScrollViewer>();
				Assert.NotNull(scrollViewer);
				var wrapGrid = Assert.IsType<UI.Xaml.Controls.ItemsWrapGrid>(gridView.ItemsPanelRoot);
				await AssertEventually(() => wrapGrid.ItemWidth > 0 && scrollViewer.ViewportWidth > 0 && scrollViewer.ScrollableWidth > 0);
				Assert.Null(gridView.ContainerFromIndex(lastItemIndex));

				var initialWidth = wrapGrid.ItemWidth;
				var requestedOffset = Math.Min((includeHeader ? headerWidth : 0) + initialWidth * 2 + 2, scrollViewer.ScrollableWidth);
				scrollViewer.ChangeView(requestedOffset, null, null, true);
				await AssertEventually(() => scrollViewer.HorizontalOffset > 0 && Math.Abs(scrollViewer.HorizontalOffset - requestedOffset) < 1);
				gridView.UpdateLayout();
				Assert.Null(gridView.ContainerFromIndex(lastItemIndex));

				var anchorIndex = -1;
				var anchorPosition = double.PositiveInfinity;
				for (var index = 0; index < lastItemIndex; index++)
				{
					if (gridView.ContainerFromIndex(index) is not UI.Xaml.Controls.GridViewItem container || container.ActualWidth <= 0)
					{
						continue;
					}

					var x = container.TransformToVisual(scrollViewer).TransformPoint(new global::Windows.Foundation.Point()).X;
					if (x + container.ActualWidth > 0 && x < scrollViewer.ViewportWidth && x < anchorPosition)
					{
						anchorIndex = index;
						anchorPosition = x;
					}
				}

				Assert.True(anchorIndex >= 0);
				var measuredWidth = initialWidth;
				var growths = 0;
				var growthsBeforeFirstCorrection = 0;
				var firstBatchObserved = false;
				var firstBatchQueued = false;
				var widthCallback = wrapGrid.RegisterPropertyChangedCallback(UI.Xaml.Controls.ItemsWrapGrid.ItemWidthProperty, (_, _) =>
				{
					if (wrapGrid.ItemWidth > measuredWidth + 1)
					{
						measuredWidth = wrapGrid.ItemWidth;
						if (++growths == 1)
						{
							firstBatchQueued = gridView.DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
							{
								growthsBeforeFirstCorrection = growths;
								firstBatchObserved = true;
							});
						}
					}
				});

				try
				{
					wrapGrid.CacheLength = 100;
					await AssertEventually(() => firstBatchQueued && firstBatchObserved, message: "Measuring the off-screen items did not increase the grid item width.");
					await AssertEventually(() =>
						gridView.ContainerFromIndex(lastItemIndex) is UI.Xaml.Controls.GridViewItem { ActualWidth: > 0 },
						message: "The off-screen item container was not realized.");
				}
				finally
				{
					wrapGrid.UnregisterPropertyChangedCallback(UI.Xaml.Controls.ItemsWrapGrid.ItemWidthProperty, widthCallback);
				}

				var correctionQueueDrained = false;
				Assert.True(gridView.DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () => correctionQueueDrained = true));
				await AssertEventually(() => correctionQueueDrained);
				gridView.UpdateLayout();
				await AssertEventually(() =>
					gridView.ContainerFromIndex(anchorIndex) is UI.Xaml.Controls.GridViewItem anchor &&
					Math.Abs(anchor.TransformToVisual(scrollViewer)
						.TransformPoint(new global::Windows.Foundation.Point()).X - anchorPosition) < 1,
					message: "The visible item moved when the off-screen item widened the grid.");
				observedGrowthsBeforeFirstCorrection = growthsBeforeFirstCorrection;
			});

			return observedGrowthsBeforeFirstCorrection;
		}

		[Fact]
		public async Task LegacyHorizontalGridQueuedWidthCorrectionDoesNotOverrideNewScrollRequest()
		{
			SetupBuilder();

			const int lastItemIndex = 80;
			const double minimumItemWidth = 120;
			var items = Enumerable.Repeat("Item", lastItemIndex)
				.Append(new string('W', 48)).ToArray();
			var collectionView = new CollectionView
			{
				WidthRequest = 360,
				HeightRequest = 320,
				ItemsSource = items,
				ItemsLayout = new GridItemsLayout(4, ItemsLayoutOrientation.Horizontal),
				ItemSizingStrategy = ItemSizingStrategy.MeasureAllItems,
				ItemTemplate = new Controls.DataTemplate(() =>
				{
					var label = new Label { LineBreakMode = LineBreakMode.NoWrap, MinimumWidthRequest = minimumItemWidth };
					label.SetBinding(Label.TextProperty, ".");
					return label;
				})
			};

			await RunLegacyHorizontalGridSizingTest(collectionView, async handler =>
			{
				var gridView = Assert.IsType<FormsGridView>(handler.PlatformView);
				var scrollViewer = gridView.GetFirstDescendant<UI.Xaml.Controls.ScrollViewer>();
				Assert.NotNull(scrollViewer);
				var wrapGrid = Assert.IsType<UI.Xaml.Controls.ItemsWrapGrid>(gridView.ItemsPanelRoot);
				await AssertEventually(() => wrapGrid.ItemWidth > 0 && scrollViewer.ViewportWidth > 0 && scrollViewer.ScrollableWidth > 0);
				Assert.Null(gridView.ContainerFromIndex(lastItemIndex));

				var initialWidth = wrapGrid.ItemWidth;
				var initialOffset = Math.Min(initialWidth * 2.25, scrollViewer.ScrollableWidth);
				scrollViewer.ChangeView(initialOffset, null, null, true);
				await AssertEventually(() => scrollViewer.HorizontalOffset > 0 && Math.Abs(scrollViewer.HorizontalOffset - initialOffset) < 1);
				initialOffset = scrollViewer.HorizontalOffset;
				gridView.UpdateLayout();
				Assert.Null(gridView.ContainerFromIndex(lastItemIndex));

				var requestedOffset = initialOffset / 2;
				var measuredWidth = 0d;
				var newScrollRequestQueued = false;
				var newScrollRequestAccepted = false;
				var anchorCorrectionRequested = false;
				var lowPriorityDrainQueued = false;
				var lowPriorityWorkDrained = false;
				void TrackScrollTarget(object sender, UI.Xaml.Controls.ScrollViewerViewChangingEventArgs args)
				{
					if (measuredWidth > initialWidth + 1 &&
						args.NextView.HorizontalOffset > initialOffset + (measuredWidth - initialWidth) / 2)
					{
						anchorCorrectionRequested = true;
					}
				}

				var widthCallback = wrapGrid.RegisterPropertyChangedCallback(UI.Xaml.Controls.ItemsWrapGrid.ItemWidthProperty, (_, _) =>
				{
					if (measuredWidth > initialWidth + 1 || wrapGrid.ItemWidth <= initialWidth + 1)
					{
						return;
					}

					measuredWidth = wrapGrid.ItemWidth;
					newScrollRequestQueued = gridView.DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Normal, () =>
					{
						newScrollRequestAccepted = scrollViewer.ChangeView(requestedOffset, null, null, true);
						lowPriorityDrainQueued = gridView.DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () => lowPriorityWorkDrained = true);
					});
				});

				scrollViewer.ViewChanging += TrackScrollTarget;
				try
				{
					wrapGrid.CacheLength = 100;
					await AssertEventually(() => measuredWidth > initialWidth + 1, message: "Measuring the off-screen item did not widen the grid.");
					await AssertEventually(() => newScrollRequestQueued && lowPriorityDrainQueued && lowPriorityWorkDrained,
						message: "The scroll request and width correction did not get their dispatcher turns.");
					Assert.True(newScrollRequestAccepted, "The native ScrollViewer rejected the newer scroll request.");
					await AssertEventually(() => Math.Abs(scrollViewer.HorizontalOffset - requestedOffset) < 1,
						message: "The queued width correction overrode a newer scroll request.");
					Assert.False(anchorCorrectionRequested, "The grid requested the stale anchor offset after the item width grew.");
				}
				finally
				{
					scrollViewer.ViewChanging -= TrackScrollTarget;
					wrapGrid.UnregisterPropertyChangedCallback(UI.Xaml.Controls.ItemsWrapGrid.ItemWidthProperty, widthCallback);
				}
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task LegacyVerticalGridPreservesColumnWidthWhenSourceOrTemplateChanges(bool replaceTemplate)
		{
			SetupBuilder();

			var collectionView = new CollectionView
			{
				WidthRequest = 400,
				HeightRequest = 200,
				ItemsSource = new[] { "A", "B" },
				ItemsLayout = new GridItemsLayout(2, ItemsLayoutOrientation.Vertical)
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler>(collectionView, async handler =>
			{
				var gridView = Assert.IsType<FormsGridView>(handler.PlatformView);
				await AssertEventually(() =>
					gridView.ItemsPanelRoot is UI.Xaml.Controls.ItemsWrapGrid { ItemWidth: > 0 });

				var panel = Assert.IsType<UI.Xaml.Controls.ItemsWrapGrid>(gridView.ItemsPanelRoot);
				var columnWidth = panel.ItemWidth;

				if (replaceTemplate)
				{
					collectionView.ItemTemplate = new Controls.DataTemplate(() => new Label { Text = "Updated" });
				}
				else
				{
					collectionView.ItemsSource = new[] { "C", "D" };
				}

				await AssertEventually(() =>
					gridView.ItemsPanelRoot is UI.Xaml.Controls.ItemsWrapGrid currentPanel &&
					Math.Abs(currentPanel.ItemWidth - columnWidth) < 1);
			});
		}

		sealed class HeightDependentGridItem : Grid, ICrossPlatformLayout
		{
			public new Size CrossPlatformMeasure(double widthConstraint, double heightConstraint)
			{
				var side = double.IsFinite(heightConstraint) ? heightConstraint : 40;
				return new Size(side, side);
			}

			public new Size CrossPlatformArrange(Rect bounds) => base.CrossPlatformArrange(bounds);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task LegacyHeaderAndFooterStayBoundAfterRowRefresh(bool changeItemTemplate)
		{
			SetupBuilder();

			var header = new Label { Text = "Header before refresh" };
			var footer = new Label { Text = "Footer before refresh" };

			static Controls.DataTemplate CreateTemplate(string path) => new(() =>
			{
				var label = new Label();
				label.SetBinding(Label.TextProperty, path);
				return label;
			});

			var collectionView = new CollectionView
			{
				HeightRequest = 400,
				WidthRequest = 400,
				ItemsSource = new[] { "Original item" },
				ItemTemplate = CreateTemplate("."),
				Header = header,
				Footer = footer,
				HeaderTemplate = CreateTemplate(nameof(Label.Text)),
				FooterTemplate = CreateTemplate(nameof(Label.Text)),
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler>(collectionView, async handler =>
			{
				bool HasNativeText(string text) => handler.PlatformView.GetChildren<UI.Xaml.Controls.TextBlock>()
					.Any(label => label.IsLoaded && label.Text == text);

				bool HasBoundTemplate(Label source) => collectionView.LogicalChildrenInternal.OfType<Label>().Any(label =>
					ReferenceEquals(label.BindingContext, source) &&
					label.Handler?.PlatformView is UI.Xaml.Controls.TextBlock nativeLabel &&
					nativeLabel.IsLoaded && nativeLabel.Text == source.Text);

				await AssertEventually(() => HasBoundTemplate(header) && HasBoundTemplate(footer) &&
					HasNativeText("Original item"));

				if (changeItemTemplate)
				{
					collectionView.ItemTemplate = new Controls.DataTemplate(() => new Label { Text = "New item template" });
					await AssertEventually(() => HasNativeText("New item template"));
				}
				else
				{
					collectionView.ItemsSource = new[] { "Replacement item" };
					await AssertEventually(() => HasNativeText("Replacement item"));
				}

				header.Text = "Header after refresh";
				footer.Text = "Footer after refresh";

				await AssertEventually(() => HasBoundTemplate(header) && HasBoundTemplate(footer));
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task LegacyHeaderAndFooterTemplatesTakePrecedence(bool useViewContent)
		{
			SetupBuilder();

			object header = useViewContent ? new Label { Text = "Header" } : "Header";
			object footer = useViewContent ? new Label { Text = "Footer" } : "Footer";
			var headerTemplate = new Controls.DataTemplate(() => new Label { Text = "HeaderTemplate" });
			var footerTemplate = new Controls.DataTemplate(() => new Label { Text = "FooterTemplate" });
			var collectionView = new CollectionView
			{
				HeightRequest = 400,
				ItemsSource = new[] { "Item" },
				Header = header,
				Footer = footer,
				HeaderTemplate = headerTemplate,
				FooterTemplate = footerTemplate
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler>(collectionView, async handler =>
			{
				var control = handler.PlatformView;

				void AssertTemplateContexts()
				{
					var headerContext = Assert.IsType<ItemTemplateContext>(control.Header);
					Assert.Same(headerTemplate, headerContext.FormsDataTemplate);
					Assert.Same(header, headerContext.Item);
					var footerContext = Assert.IsType<ItemTemplateContext>(control.Footer);
					Assert.Same(footerTemplate, footerContext.FormsDataTemplate);
					Assert.Same(footer, footerContext.Item);
				}

				AssertTemplateContexts();
				await AssertEventually(() =>
					collectionView.LogicalChildrenInternal.OfType<Label>()
						.Any(label => label.Text == "HeaderTemplate" && label.IsLoaded && ReferenceEquals(label.BindingContext, header)) &&
					collectionView.LogicalChildrenInternal.OfType<Label>()
						.Any(label => label.Text == "FooterTemplate" && label.IsLoaded && ReferenceEquals(label.BindingContext, footer)));

				collectionView.HeaderTemplate = null;
				collectionView.FooterTemplate = null;

				if (useViewContent)
				{
					Assert.Same(header, control.Header);
					Assert.Same(footer, control.Footer);
					Assert.Contains((View)header, collectionView.LogicalChildrenInternal);
					Assert.Contains((View)footer, collectionView.LogicalChildrenInternal);
				}
				else
				{
					Assert.Equal("Header", Assert.IsType<UI.Xaml.Controls.TextBlock>(control.Header).Text);
					Assert.Equal("Footer", Assert.IsType<UI.Xaml.Controls.TextBlock>(control.Footer).Text);
				}

				collectionView.HeaderTemplate = headerTemplate;
				collectionView.FooterTemplate = footerTemplate;
				AssertTemplateContexts();

				if (useViewContent)
				{
					Assert.DoesNotContain((View)header, collectionView.LogicalChildrenInternal);
					Assert.DoesNotContain((View)footer, collectionView.LogicalChildrenInternal);
				}

				header = "Updated header";
				footer = "Updated footer";
				collectionView.Header = header;
				collectionView.Footer = footer;
				AssertTemplateContexts();
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task LegacyHeaderAndFooterTemplatesDoNotInheritRowSelection(bool useViewContent)
		{
			SetupBuilder();

			object content = useViewContent ? new Label { Text = "Content" } : "Content";
			var collectionView = new CollectionView
			{
				HeightRequest = 400,
				WidthRequest = 400,
				ItemsSource = new[] { content },
				ItemTemplate = new Controls.DataTemplate(() => new Label { Text = "Row" }),
				SelectionMode = Controls.SelectionMode.Single,
				SelectedItem = content,
				Header = content,
				HeaderTemplate = new Controls.DataTemplate(() => new Label { Text = "Header template" }),
				Footer = content,
				FooterTemplate = new Controls.DataTemplate(() => new Label { Text = "Footer template" }),
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler>(collectionView, async _ =>
			{
				Label FindLoadedLabel(string text) => collectionView.LogicalChildrenInternal.OfType<Label>()
					.FirstOrDefault(label => label.IsLoaded && label.Text == text && ReferenceEquals(label.BindingContext, content));

				void AssertHeaderAndFooterNotSelected()
				{
					Assert.False(Assert.IsType<Label>(FindLoadedLabel("Header template")).IsItemSelected);
					Assert.False(Assert.IsType<Label>(FindLoadedLabel("Footer template")).IsItemSelected);
				}

				await AssertEventually(() => FindLoadedLabel("Row")?.IsItemSelected == true &&
					FindLoadedLabel("Header template") is not null && FindLoadedLabel("Footer template") is not null);
				AssertHeaderAndFooterNotSelected();

				collectionView.SelectedItem = null;
				await AssertEventually(() => FindLoadedLabel("Row")?.IsItemSelected == false);

				collectionView.SelectedItem = content;
				await AssertEventually(() => FindLoadedLabel("Row")?.IsItemSelected == true);
				AssertHeaderAndFooterNotSelected();
			});
		}

		[Theory]
		[InlineData(0)]
		[InlineData(1)]
		[InlineData(2)]
		[InlineData(3)]
		[InlineData(4)]
		public async Task TemplatedSourcesCrossWinRTBoundary(int sourceKind)
		{
			CollectionView2MemoryTests.SetupHandlers(this);
			var items = new ObservableCollection<string> { "First", "Second" };
			System.Collections.IEnumerable source = sourceKind switch
			{
				0 => items,
				1 => new[] { "First", "Second" },
				2 or 4 => items.Where(static _ => true),
				_ => new[] { items }
			};
			var collectionView = new CollectionView
			{
				ItemsSource = source,
				IsGrouped = sourceKind == 3,
				HeightRequest = 240,
				ItemTemplate = sourceKind == 4 ? null : new Controls.DataTemplate(() =>
				{
					var label = new Label { HeightRequest = 40 };
					label.SetBinding(Label.TextProperty, static (string item) => item);
					return label;
				})
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
			{
				await AssertEventually(() => handler.PlatformView.GetChildren<UI.Xaml.Controls.TextBlock>()
					.Any(block => block.Text == "First"));
				collectionView.SelectionMode = SelectionMode.Single;
				Assert.Equal(UI.Xaml.Controls.ItemsViewSelectionMode.Single, handler.PlatformView.SelectionMode);
				handler.PlatformView.SelectionMode = UI.Xaml.Controls.ItemsViewSelectionMode.Multiple;
				Assert.Equal(SelectionMode.Multiple, collectionView.SelectionMode);
				if (sourceKind is 0 or 3)
				{
					items[0] = "Replaced";
					await AssertEventually(() => handler.PlatformView.GetChildren<UI.Xaml.Controls.TextBlock>()
						.Any(block => block.Text == "Replaced"));
				}
			});
		}

		[Fact]
		public async Task CollectionView2PreservesNativeSelectionModeBinding()
		{
			CollectionView2MemoryTests.SetupHandlers(this);
			var collectionView = new CollectionView
			{
				ItemsSource = new[] { "First" },
				SelectionMode = SelectionMode.Single,
				ItemTemplate = new Controls.DataTemplate(() => new Label { Text = "First", HeightRequest = 40 }),
				HeightRequest = 120,
				WidthRequest = 120
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
			{
				var native = handler.PlatformView;
				bool HasItemMargin(double left) => native.GetChildren<UI.Xaml.Controls.ItemContainer>()
					.Any(container => container?.Child is ElementWrapper wrapper && wrapper.Margin.Left == left);

				await AssertEventually(() => HasItemMargin(0), message: "The CollectionView item was not realized.");
				native.SelectionMode = UI.Xaml.Controls.ItemsViewSelectionMode.Multiple;
				Assert.Equal(SelectionMode.Multiple, collectionView.SelectionMode);
				collectionView.SelectionMode = SelectionMode.Single;
				Assert.Equal(UI.Xaml.Controls.ItemsViewSelectionMode.Single, native.SelectionMode);

				var source = new CollectionViewSelectionModeSource
				{
					Value = UI.Xaml.Controls.ItemsViewSelectionMode.Single
				};
				var property = UI.Xaml.Controls.ItemsView.SelectionModeProperty;
				native.SetBinding(property, new UI.Xaml.Data.Binding
				{
					Source = source,
					Path = new UI.Xaml.PropertyPath(nameof(CollectionViewSelectionModeSource.Value)),
					Mode = UI.Xaml.Data.BindingMode.OneWay
				});

				collectionView.ClearValue(SelectableItemsView.SelectionModeProperty);
				Assert.Same(source, native.GetBindingExpression(property)?.ParentBinding.Source);
				Assert.Equal(UI.Xaml.Controls.ItemsViewSelectionMode.Single, native.SelectionMode);
				Assert.Equal(SelectionMode.None, collectionView.SelectionMode);

				source.Value = UI.Xaml.Controls.ItemsViewSelectionMode.Multiple;
				await AssertEventually(() => native.SelectionMode == UI.Xaml.Controls.ItemsViewSelectionMode.Multiple,
					message: "The replacement binding did not update the native mode to Multiple.");
				await AssertEventually(() => HasItemMargin(CollectionViewHandler2.MultiSelectContentMargin.Left),
					message: "The realized item did not reserve space for the native selection checkbox.");
				Assert.Equal(SelectionMode.None, collectionView.SelectionMode);

				source.Value = UI.Xaml.Controls.ItemsViewSelectionMode.Single;
				await AssertEventually(() => native.SelectionMode == UI.Xaml.Controls.ItemsViewSelectionMode.Single,
					message: "The replacement binding did not update the native mode to Single.");
				await AssertEventually(() => HasItemMargin(0),
					message: "The realized item retained the selection checkbox margin in Single mode.");

				((IElementHandler)handler).DisconnectHandler();
				Assert.Same(source, native.GetBindingExpression(property)?.ParentBinding.Source);
				Assert.Equal(UI.Xaml.Controls.ItemsViewSelectionMode.Single, native.SelectionMode);
			});
		}

		[Theory]
		[InlineData(UI.Xaml.Controls.ItemsViewSelectionMode.Single)]
		[InlineData(UI.Xaml.Controls.ItemsViewSelectionMode.Multiple)]
		public async Task CollectionView2PreservesNativeSelectionModeLiteral(UI.Xaml.Controls.ItemsViewSelectionMode nativeMode)
		{
			CollectionView2MemoryTests.SetupHandlers(this);
			var collectionView = new CollectionView { SelectionMode = SelectionMode.Single };

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, handler =>
			{
				var native = handler.PlatformView;
				var property = UI.Xaml.Controls.ItemsView.SelectionModeProperty;
				native.ClearValue(property);
				native.SelectionMode = nativeMode;
				Assert.Equal(SelectionMode.Single, collectionView.SelectionMode);

				collectionView.ClearValue(SelectableItemsView.SelectionModeProperty);
				Assert.Equal(SelectionMode.None, collectionView.SelectionMode);
				Assert.Equal(nativeMode, native.SelectionMode);

				((IElementHandler)handler).DisconnectHandler();
				Assert.NotEqual(DependencyProperty.UnsetValue, native.ReadLocalValue(property));
				Assert.Equal(nativeMode, native.SelectionMode);
			});
		}

		[Theory]
		[InlineData(true)]
		[InlineData(false)]
		public async Task GroupedReorderRetainsContextAndSelection(bool enableReflectiveMove)
		{
			CollectionView2MemoryTests.SetupHandlers(this);
			const string switchName = "Microsoft.Maui.RuntimeFeature.IsWindowsCollectionViewReflectiveMoveEnabled";
			var hasPreviousValue = AppContext.TryGetSwitch(switchName, out var previousValue);
			var group = new ObservableCollection<string> { "First", "Second", "Third" };
			var groups = new[] { group };
			var collectionView = new CollectionView
			{
				IsGrouped = true,
				CanReorderItems = true,
				ItemsSource = groups,
				ItemTemplate = new Controls.DataTemplate(() => new Label { HeightRequest = 40 }),
				SelectionMode = SelectionMode.Single,
				HeightRequest = 240,
				WidthRequest = 240
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
			{
				var native = Assert.IsType<MauiItemsView>(handler.PlatformView);
				var adapter = Assert.IsType<GroupedItemTemplateCollection2>(native.GroupedTemplateCollection);
				var movedItem = group[0];
				var originalContext = adapter[0];
				collectionView.SelectedItem = movedItem;
				await AssertEventually(() => native.SelectedItems.Count == 1 &&
					ReferenceEquals(native.SelectedItems[0], originalContext));

				var actions = new List<NotifyCollectionChangedAction>();
				group.CollectionChanged += (_, e) => actions.Add(e.Action);
				AppContext.SetSwitch(switchName, enableReflectiveMove);
				try
				{
					Assert.True(native.PerformGroupedReorder(groups, movedItem, 3, insertAfter: true));
				}
				finally
				{
					AppContext.SetSwitch(switchName, !hasPreviousValue || previousValue);
				}

				Assert.Equal(new[] { "Second", "Third", "First" }, group);
				Assert.Equal(enableReflectiveMove
					? new[] { NotifyCollectionChangedAction.Move }
					: new[] { NotifyCollectionChangedAction.Remove, NotifyCollectionChangedAction.Add }, actions);
				Assert.Same(originalContext, adapter[2]);
				var drained = new TaskCompletionSource();
				Assert.True(native.DispatcherQueue.TryEnqueue(() => drained.SetResult()));
				await drained.Task;
				Assert.Same(movedItem, collectionView.SelectedItem);
				Assert.Same(originalContext, Assert.Single(native.SelectedItems));

				group.Insert(2, movedItem);
				Assert.NotSame(originalContext, adapter[2]);
				Assert.Same(originalContext, adapter[3]);
			});
		}

		[Theory]
		[InlineData(false, 1, true, true, 0, 1)]  // After the first group's only item.
		[InlineData(false, 1, false, true, 1, 0)] // Before the second group's first item, at the same insertion slot.
		[InlineData(true, 3, false, true, 1, 0)]  // Header of the second group.
		[InlineData(true, 6, false, true, 1, 2)]  // Footer of the second group.
		[InlineData(true, 8, true, true, 2, 0)]   // Header of the empty group.
		[InlineData(false, 1, false, false, 1, 0)]
		public async Task GroupedReorderUsesHoveredGroup(bool useGroupTemplates, int insertionIndex,
			bool insertAfter, bool canMixGroups, int targetGroup, int targetIndex)
		{
			CollectionView2MemoryTests.SetupHandlers(this);
			var expected = new List<string>[]
			{
				new() { "One" }, new() { "Two", "Three" }, new(), new() { "Moving", "Stay" }
			};
			var groups = expected.Select(group => new ObservableCollection<string>(group)).ToArray();
			var template = new Controls.DataTemplate(() => new Label { HeightRequest = 40 });
			var collectionView = new CollectionView
			{
				IsGrouped = true,
				CanReorderItems = true,
				CanMixGroups = canMixGroups,
				ItemsSource = groups,
				ItemTemplate = template,
				GroupHeaderTemplate = useGroupTemplates ? template : null,
				GroupFooterTemplate = useGroupTemplates ? template : null,
				HeightRequest = 300,
				WidthRequest = 240
			};
			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, handler =>
			{
				var native = Assert.IsType<MauiItemsView>(handler.PlatformView);
				Assert.Equal(canMixGroups, native.PerformGroupedReorder(groups, "Moving", insertionIndex, insertAfter));
				if (canMixGroups)
				{
					expected[3].RemoveAt(0);
					expected[targetGroup].Insert(targetIndex, "Moving");
				}
				for (var i = 0; i < groups.Length; i++)
					Assert.Equal(expected[i], groups[i]);
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task LegacyGridLayoutReplacementUpdatesPanelAndSubscription(bool useItemTemplate)
		{
			SetupBuilder();

			var items = new[] { "First", "Second", "Third", "Fourth", "Fifth", "Sixth", "Seventh", "Eighth" };
			var originalLayout = new GridItemsLayout(2, ItemsLayoutOrientation.Vertical);
			var collectionView = new CollectionView
			{
				WidthRequest = 400,
				HeightRequest = 400,
				ItemsSource = items,
				ItemsLayout = originalLayout,
				SelectionMode = Controls.SelectionMode.Single,
				SelectedItem = items[0]
			};

			if (useItemTemplate)
			{
				collectionView.ItemTemplate = new Controls.DataTemplate(() =>
				{
					var label = new Label();
					label.SetBinding(Label.TextProperty, ".");
					return label;
				});
			}

			await CreateHandlerAndAddToWindow<CollectionViewHandler>(collectionView, async handler =>
			{
				var gridView = Assert.IsType<FormsGridView>(handler.PlatformView);
				await AssertEventually(() => gridView.IsLoaded && gridView.ItemsPanelRoot is UI.Xaml.Controls.ItemsWrapGrid);

				var replacementLayout = new GridItemsLayout(4, ItemsLayoutOrientation.Horizontal);
				collectionView.ItemsLayout = replacementLayout;
				gridView.UpdateLayout();

				await AssertEventually(() =>
					gridView.ItemsPanelRoot is UI.Xaml.Controls.ItemsWrapGrid panel &&
					panel.Orientation == UI.Xaml.Controls.Orientation.Vertical &&
					panel.MaximumRowsOrColumns == 4 &&
					gridView.ContainerFromIndex(3) is UI.Xaml.Controls.GridViewItem item &&
					item.ActualHeight > 0);

				var first = Assert.IsType<UI.Xaml.Controls.GridViewItem>(gridView.ContainerFromIndex(0));
				var firstPosition = first.TransformToVisual(gridView).TransformPoint(new global::Windows.Foundation.Point());
				var previousY = firstPosition.Y;
				for (int i = 1; i < 4; i++)
				{
					var item = Assert.IsType<UI.Xaml.Controls.GridViewItem>(gridView.ContainerFromIndex(i));
					var position = item.TransformToVisual(gridView).TransformPoint(new global::Windows.Foundation.Point());
					Assert.Equal(firstPosition.X, position.X, 1);
					Assert.True(position.Y > previousY);
					previousY = position.Y;
				}

				Assert.Same(gridView, handler.PlatformView);
				Assert.Same(items[0], collectionView.SelectedItem);
				Assert.Single(gridView.SelectedItems);
				Assert.Equal(UI.Xaml.Controls.ScrollMode.Enabled, UI.Xaml.Controls.ScrollViewer.GetHorizontalScrollMode(gridView));
				Assert.Equal(UI.Xaml.Controls.ScrollMode.Disabled, UI.Xaml.Controls.ScrollViewer.GetVerticalScrollMode(gridView));

				replacementLayout.Span = 3;
				await AssertEventually(() =>
					gridView.ItemsPanelRoot is UI.Xaml.Controls.ItemsWrapGrid panel && panel.MaximumRowsOrColumns == 3);
				originalLayout.Span = 7;
				Assert.Equal(3, gridView.Span);

				replacementLayout.HorizontalItemSpacing = 10;
				replacementLayout.VerticalItemSpacing = 6;
				var margin = Assert.Single(gridView.ItemContainerStyle.Setters.OfType<WSetter>(),
					setter => setter.Property == FrameworkElement.MarginProperty);
				Assert.Equal(new UI.Xaml.Thickness(5, 3, 5, 3), Assert.IsType<UI.Xaml.Thickness>(margin.Value));

				collectionView.ItemsLayout = new GridItemsLayout(2, ItemsLayoutOrientation.Vertical);
				gridView.UpdateLayout();
				await AssertEventually(() =>
					gridView.ItemsPanelRoot is UI.Xaml.Controls.ItemsWrapGrid panel &&
					panel.Orientation == UI.Xaml.Controls.Orientation.Horizontal &&
					panel.MaximumRowsOrColumns == 2);

				Assert.Equal(UI.Xaml.Controls.ScrollMode.Disabled, UI.Xaml.Controls.ScrollViewer.GetHorizontalScrollMode(gridView));
				Assert.Equal(UI.Xaml.Controls.ScrollMode.Enabled, UI.Xaml.Controls.ScrollViewer.GetVerticalScrollMode(gridView));
				Assert.Equal(UI.Xaml.Controls.ScrollBarVisibility.Disabled, UI.Xaml.Controls.ScrollViewer.GetHorizontalScrollBarVisibility(gridView));
				Assert.Same(items[0], collectionView.SelectedItem);
				Assert.Single(gridView.SelectedItems);
			});
		}

		[Fact(DisplayName = "Legacy CollectionView Keeps Custom ScrollBar Mapping After Orientation Change")]
		public async Task LegacyOrientationChangeKeepsCustomScrollBarMapping()
		{
			var mapper = new PropertyMapper<CollectionView, CollectionViewHandler>(CollectionViewHandler.Mapper);
			mapper.AppendToMapping(nameof(CollectionView.HorizontalScrollBarVisibility), (handler, view) =>
				UI.Xaml.Controls.ScrollViewer.SetHorizontalScrollBarVisibility(handler.PlatformView, UI.Xaml.Controls.ScrollBarVisibility.Hidden));
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				RegisterCommonHandlers(handlers);
				handlers.AddHandler<CollectionView>(_ => new CollectionViewHandler(mapper));
			}));

			var collectionView = new CollectionView
			{
				ItemsSource = Enumerable.Range(0, 30).ToArray(),
				ItemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Vertical)
			};
			var layout = new Grid { WidthRequest = 400, HeightRequest = 400, Children = { collectionView } };

			await CreateHandlerAndAddToWindow<LayoutHandler>(layout, async _ =>
			{
				var handler = (CollectionViewHandler)collectionView.Handler;
				await AssertEventually(() => handler.PlatformView.IsLoaded);

				collectionView.ItemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Horizontal);

				var horizontalList = Assert.IsType<FormsListView>(handler.PlatformView);
				Assert.Equal(UI.Xaml.Controls.ScrollBarVisibility.Hidden, UI.Xaml.Controls.ScrollViewer.GetHorizontalScrollBarVisibility(horizontalList));
			});
		}

		[Theory]
		[InlineData(ItemsLayoutOrientation.Vertical)]
		[InlineData(ItemsLayoutOrientation.Horizontal)]
		public async Task LegacyCustomItemsPanelDoesNotReplaceMatchingList(ItemsLayoutOrientation initialOrientation)
		{
			var mappingCount = 0;
			var mapper = new PropertyMapper<CollectionView, CollectionViewHandler>(CollectionViewHandler.Mapper);
			mapper.AppendToMapping(nameof(CollectionView.ItemsSource), (handler, view) =>
			{
				// Stop a faulty replay before it can overflow the test process's stack.
				if (++mappingCount > 8)
					throw new InvalidOperationException("ItemsSource mapping repeatedly replayed for a matching custom panel.");

				if (view.ItemsLayout is LinearItemsLayout linearLayout)
				{
					handler.PlatformView.ItemsPanel = (UI.Xaml.Controls.ItemsPanelTemplate)UI.Xaml.Markup.XamlReader.Load(
						$"<ItemsPanelTemplate xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\"><ItemsStackPanel Orientation=\"{linearLayout.Orientation}\" /></ItemsPanelTemplate>");
				}
			});
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				RegisterCommonHandlers(handlers);
				handlers.AddHandler<CollectionView>(_ => new CollectionViewHandler(mapper));
			}));

			var collectionView = new CollectionView
			{
				ItemsSource = Enumerable.Range(0, 30).ToArray(),
				ItemsLayout = new LinearItemsLayout(initialOrientation)
			};
			var layout = new Grid { WidthRequest = 400, HeightRequest = 400, Children = { collectionView } };

			await CreateHandlerAndAddToWindow<LayoutHandler>(layout, async _ =>
			{
				var handler = (CollectionViewHandler)collectionView.Handler;
				await AssertEventually(() => handler.PlatformView.IsLoaded);

				async Task AssertMatchingList(ItemsLayoutOrientation orientation)
				{
					var list = Assert.IsType<FormsListView>(handler.PlatformView);
					await AssertEventually(() => list.ItemsPanelRoot is UI.Xaml.Controls.ItemsStackPanel panel &&
						panel.Orientation == (orientation == ItemsLayoutOrientation.Horizontal
							? UI.Xaml.Controls.Orientation.Horizontal : UI.Xaml.Controls.Orientation.Vertical));
					var count = mappingCount;
					handler.UpdateValue(nameof(CollectionView.ItemsLayout));
					Assert.Same(list, handler.PlatformView);
					Assert.Equal(count, mappingCount);
				}

				await AssertMatchingList(initialOrientation);
				var oppositeOrientation = initialOrientation == ItemsLayoutOrientation.Vertical
					? ItemsLayoutOrientation.Horizontal : ItemsLayoutOrientation.Vertical;
				var originalList = handler.PlatformView;
				collectionView.ItemsLayout = new LinearItemsLayout(oppositeOrientation);
				Assert.NotSame(originalList, handler.PlatformView);
				await AssertMatchingList(oppositeOrientation);

				foreach (var orientation in new[] { ItemsLayoutOrientation.Horizontal, ItemsLayoutOrientation.Vertical })
				{
					collectionView.ItemsLayout = new GridItemsLayout(2, ItemsLayoutOrientation.Vertical);
					Assert.IsType<FormsGridView>(handler.PlatformView);
					collectionView.ItemsLayout = new LinearItemsLayout(orientation);
					await AssertMatchingList(orientation);
				}
			});
		}

		[Fact(DisplayName = "Legacy CollectionView Replaces Platform View When Layout Kind Changes")]
		public async Task LegacyLayoutKindChangeReplacesPlatformView()
		{
			SetupBuilder();

			var items = Enumerable.Range(0, 8).Select(i => $"Item {i}").ToArray();
			var header = new Label { Text = "Header" };
			var footer = new Label { Text = "Footer" };
			var collectionView = new CollectionView
			{
				ItemsSource = items,
				Header = header,
				Footer = footer,
				SelectionMode = Controls.SelectionMode.Single,
				SelectedItem = items[1],
				ItemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Vertical),
				ItemTemplate = new Controls.DataTemplate(() =>
				{
					var label = new Label { HeightRequest = 40 };
					label.SetBinding(Label.TextProperty, ".");
					return label;
				})
			};
			var layout = new Grid { WidthRequest = 400, HeightRequest = 400, Children = { collectionView } };

			await CreateHandlerAndAddToWindow<LayoutHandler>(layout, async layoutHandler =>
			{
				var handler = (CollectionViewHandler)collectionView.Handler;
				var verticalList = Assert.IsType<FormsListView>(handler.PlatformView);
				await AssertEventually(() => verticalList.IsLoaded && verticalList.ItemsPanelRoot is UI.Xaml.Controls.ItemsStackPanel);

				collectionView.ItemsLayout = new GridItemsLayout(2, ItemsLayoutOrientation.Vertical);

				var gridView = Assert.IsType<FormsGridView>(handler.PlatformView);
				Assert.Same(layoutHandler.PlatformView, gridView.Parent);
				Assert.Null(verticalList.Parent);
				Assert.Null(verticalList.Header);
				Assert.Null(verticalList.Footer);
				await AssertEventually(() =>
					gridView.ItemsPanelRoot is UI.Xaml.Controls.ItemsWrapGrid { MaximumRowsOrColumns: 2 } &&
					gridView.ContainerFromIndex(1) is UI.Xaml.Controls.GridViewItem { ActualWidth: > 0 });

				var first = Assert.IsType<UI.Xaml.Controls.GridViewItem>(gridView.ContainerFromIndex(0));
				var second = Assert.IsType<UI.Xaml.Controls.GridViewItem>(gridView.ContainerFromIndex(1));
				var firstPosition = first.TransformToVisual(gridView).TransformPoint(new global::Windows.Foundation.Point());
				var secondPosition = second.TransformToVisual(gridView).TransformPoint(new global::Windows.Foundation.Point());
				Assert.Equal(firstPosition.Y, secondPosition.Y, 1);
				Assert.True(secondPosition.X > firstPosition.X);
				Assert.Same(header, gridView.Header);
				Assert.Same(footer, gridView.Footer);
				await AssertEventually(() => ((FrameworkElement)header.Handler.PlatformView).IsLoaded);
				Assert.Same(items[1], collectionView.SelectedItem);
				Assert.Single(gridView.SelectedItems);

				collectionView.ItemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Horizontal);

				var horizontalList = Assert.IsType<FormsListView>(handler.PlatformView);
				Assert.Same(layoutHandler.PlatformView, horizontalList.Parent);
				Assert.Null(gridView.Parent);
				await AssertEventually(() =>
					horizontalList.ItemsPanelRoot is UI.Xaml.Controls.ItemsStackPanel { Orientation: UI.Xaml.Controls.Orientation.Horizontal });

				collectionView.ItemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Vertical);

				var finalList = Assert.IsType<FormsListView>(handler.PlatformView);
				Assert.NotSame(horizontalList, finalList);
				Assert.Same(layoutHandler.PlatformView, finalList.Parent);
				await AssertEventually(() =>
					finalList.ItemsPanelRoot is UI.Xaml.Controls.ItemsStackPanel { Orientation: UI.Xaml.Controls.Orientation.Vertical });
				Assert.Same(header, finalList.Header);
				Assert.Single(finalList.SelectedItems);
			});
		}

		[Fact(DisplayName = "Legacy CollectionView In Border Stays Hosted And Scrollable When Orientation Changes")]
		public async Task LegacyOrientationChangeInBorderKeepsContentAndScrolling()
		{
			EnsureHandlerCreated(builder =>
			{
				builder.ConfigureMauiHandlers(handlers =>
				{
					RegisterCommonHandlers(handlers);
					handlers.AddHandler<CollectionView, CollectionViewHandler>();
					handlers.AddHandler<Border, BorderHandler>();
				});
			});

			var collectionView = new CollectionView
			{
				ItemsSource = Enumerable.Range(0, 30).Select(i => $"Item {i}").ToArray(),
				ItemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Vertical),
				ItemTemplate = new Controls.DataTemplate(() =>
				{
					var label = new Label { WidthRequest = 100, HeightRequest = 40 };
					label.SetBinding(Label.TextProperty, ".");
					return label;
				})
			};
			var border = new Border
			{
				WidthRequest = 400,
				HeightRequest = 400,
				StrokeShape = new Controls.Shapes.RoundRectangle { CornerRadius = 10 },
				Content = collectionView
			};

			await CreateHandlerAndAddToWindow<BorderHandler>(border, async borderHandler =>
			{
				var handler = (CollectionViewHandler)collectionView.Handler;
				var contentPanel = Assert.IsType<ContentPanel>(borderHandler.PlatformView);
				var verticalList = Assert.IsType<FormsListView>(handler.PlatformView);
				await AssertEventually(() => verticalList.IsLoaded);

				collectionView.ItemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Horizontal);

				var horizontalList = Assert.IsType<FormsListView>(handler.PlatformView);
				Assert.NotSame(verticalList, horizontalList);
				Assert.Same(horizontalList, contentPanel.Content);
				Assert.Null(verticalList.Parent);
				Assert.NotEqual(UI.Xaml.Controls.ScrollBarVisibility.Disabled, UI.Xaml.Controls.ScrollViewer.GetHorizontalScrollBarVisibility(horizontalList));
				await AssertEventually(() =>
					horizontalList.GetFirstDescendant<UI.Xaml.Controls.ScrollViewer>() is { ScrollableWidth: > 0 });
			});
		}

		[Fact(DisplayName = "Legacy CollectionView Restores Native ScrollBar Default After Orientation Change")]
		public async Task LegacyOrientationChangeRestoresNativeScrollBarDefault()
		{
			SetupBuilder();

			var collectionView = new CollectionView
			{
				ItemsSource = Enumerable.Range(0, 30).Select(i => $"Item {i}").ToArray(),
				HorizontalScrollBarVisibility = ScrollBarVisibility.Never,
				ItemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Vertical)
			};
			var layout = new Grid { WidthRequest = 400, HeightRequest = 400, Children = { collectionView } };

			await CreateHandlerAndAddToWindow<LayoutHandler>(layout, async _ =>
			{
				var handler = (CollectionViewHandler)collectionView.Handler;
				await AssertEventually(() => handler.PlatformView.IsLoaded);

				collectionView.ItemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Horizontal);
				var horizontalList = Assert.IsType<FormsListView>(handler.PlatformView);
				Assert.Equal(UI.Xaml.Controls.ScrollBarVisibility.Hidden, UI.Xaml.Controls.ScrollViewer.GetHorizontalScrollBarVisibility(horizontalList));

				collectionView.HorizontalScrollBarVisibility = ScrollBarVisibility.Default;
				Assert.Equal(UI.Xaml.Controls.ScrollBarVisibility.Auto, UI.Xaml.Controls.ScrollViewer.GetHorizontalScrollBarVisibility(horizontalList));
			});
		}

		[Theory(DisplayName = "Legacy CollectionView Restores Native ScrollBar Defaults After Switching To Grid")]
		[InlineData(ItemsLayoutOrientation.Vertical)]
		[InlineData(ItemsLayoutOrientation.Horizontal)]
		public async Task LegacyLinearToGridRestoresNativeScrollBarDefaults(ItemsLayoutOrientation gridOrientation)
		{
			SetupBuilder();

			var items = Enumerable.Range(0, 30).Select(i => $"Item {i}").ToArray();
			var collectionView = new CollectionView
			{
				ItemsSource = items,
				HorizontalScrollBarVisibility = ScrollBarVisibility.Never,
				VerticalScrollBarVisibility = ScrollBarVisibility.Never,
				ItemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Vertical)
			};
			var reference = new CollectionView
			{
				ItemsSource = items,
				ItemsLayout = new GridItemsLayout(2, gridOrientation)
			};
			var layout = new Grid
			{
				WidthRequest = 400,
				HeightRequest = 400,
				RowDefinitions = new RowDefinitionCollection(new RowDefinition(), new RowDefinition()),
				Children = { collectionView, reference }
			};
			Grid.SetRow(reference, 1);

			await CreateHandlerAndAddToWindow<LayoutHandler>(layout, async _ =>
			{
				var handler = (CollectionViewHandler)collectionView.Handler;
				var referenceView = ((CollectionViewHandler)reference.Handler).PlatformView;
				await AssertEventually(() => handler.PlatformView.IsLoaded && referenceView.IsLoaded);

				collectionView.ItemsLayout = new GridItemsLayout(2, gridOrientation);
				var gridView = Assert.IsType<FormsGridView>(handler.PlatformView);
				Assert.Equal(UI.Xaml.Controls.ScrollBarVisibility.Hidden, UI.Xaml.Controls.ScrollViewer.GetHorizontalScrollBarVisibility(gridView));
				Assert.Equal(UI.Xaml.Controls.ScrollBarVisibility.Hidden, UI.Xaml.Controls.ScrollViewer.GetVerticalScrollBarVisibility(gridView));

				collectionView.HorizontalScrollBarVisibility = ScrollBarVisibility.Default;
				collectionView.VerticalScrollBarVisibility = ScrollBarVisibility.Default;

				Assert.Equal(UI.Xaml.Controls.ScrollViewer.GetHorizontalScrollBarVisibility(referenceView), UI.Xaml.Controls.ScrollViewer.GetHorizontalScrollBarVisibility(gridView));
				Assert.Equal(UI.Xaml.Controls.ScrollViewer.GetVerticalScrollBarVisibility(referenceView), UI.Xaml.Controls.ScrollViewer.GetVerticalScrollBarVisibility(gridView));
			});
		}

		[Fact(DisplayName = "Legacy CollectionView Scroll Deltas Start From New View After Orientation Change")]
		public async Task LegacyOrientationChangeResetsScrollDeltaBaseline()
		{
			SetupBuilder();

			var collectionView = new CollectionView
			{
				ItemsSource = Enumerable.Range(0, 50).Select(i => $"Item {i}").ToArray(),
				ItemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Vertical),
				ItemTemplate = new Controls.DataTemplate(() =>
				{
					var label = new Label { WidthRequest = 100, HeightRequest = 40 };
					label.SetBinding(Label.TextProperty, ".");
					return label;
				})
			};
			var layout = new Grid { WidthRequest = 400, HeightRequest = 400, Children = { collectionView } };
			var scrolledEvents = new List<ItemsViewScrolledEventArgs>();
			collectionView.Scrolled += (_, e) => scrolledEvents.Add(e);

			await CreateHandlerAndAddToWindow<LayoutHandler>(layout, async _ =>
			{
				var handler = (CollectionViewHandler)collectionView.Handler;
				var verticalList = handler.PlatformView;
				await AssertEventually(() => verticalList.GetFirstDescendant<UI.Xaml.Controls.ScrollViewer>() is { ScrollableHeight: > 500 });
				var verticalScrollViewer = verticalList.GetFirstDescendant<UI.Xaml.Controls.ScrollViewer>();
				verticalScrollViewer.ChangeView(null, 500, null, true);
				await AssertEventually(() => verticalScrollViewer.VerticalOffset > 400 && scrolledEvents.Count > 0 && scrolledEvents[^1].VerticalOffset > 400);

				collectionView.ItemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Horizontal);
				var horizontalList = handler.PlatformView;
				await AssertEventually(() => horizontalList.GetFirstDescendant<UI.Xaml.Controls.ScrollViewer>() is { ScrollableWidth: > 100 });
				scrolledEvents.Clear();

				horizontalList.GetFirstDescendant<UI.Xaml.Controls.ScrollViewer>().ChangeView(100, null, null, true);
				await AssertEventually(() => scrolledEvents.Count > 0);

				Assert.Equal(0, scrolledEvents[0].VerticalDelta);
				Assert.Equal(scrolledEvents[0].HorizontalOffset, scrolledEvents[0].HorizontalDelta);
			});
		}

		[Fact(DisplayName = "Legacy CollectionView Keeps EmptyView When Layout Kind Changes")]
		public async Task LegacyLayoutKindChangeKeepsEmptyView()
		{
			SetupBuilder();

			var emptyView = new Label { Text = "No items" };
			var collectionView = new CollectionView
			{
				ItemsSource = new ObservableCollection<string>(),
				EmptyView = emptyView,
				ItemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Vertical)
			};
			var layout = new Grid { WidthRequest = 400, HeightRequest = 400, Children = { collectionView } };

			await CreateHandlerAndAddToWindow<LayoutHandler>(layout, async layoutHandler =>
			{
				var handler = (CollectionViewHandler)collectionView.Handler;
				await AssertEventually(() => ((FrameworkElement)emptyView.Handler.PlatformView).IsLoaded);

				collectionView.ItemsLayout = new GridItemsLayout(2, ItemsLayoutOrientation.Vertical);

				var gridView = Assert.IsType<FormsGridView>(handler.PlatformView);
				Assert.Equal(UI.Xaml.Visibility.Visible, gridView.EmptyViewVisibility);
				await AssertEventually(() =>
					emptyView.Handler?.PlatformView is FrameworkElement { IsLoaded: true } platformEmptyView &&
					platformEmptyView.ActualWidth > 0);
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task LegacyHorizontalGridOnlyMeasuresAllItemWidthsWhenOptedIn(bool optIn)
		{
			SetupBuilder();

			var items = new[] { "A", "Capuchin Monkey Squirrel Monkey" };
			var itemsLayout = new GridItemsLayout(1, ItemsLayoutOrientation.Horizontal);
			var collectionView = new CollectionView
			{
				WidthRequest = 400,
				HeightRequest = 300,
				ItemsSource = items,
				ItemsLayout = itemsLayout,
				ItemTemplate = new Controls.DataTemplate(() =>
				{
					var label = new Label { LineBreakMode = LineBreakMode.WordWrap };
					label.SetBinding(Label.TextProperty, ".");
					return label;
				})
			};

			await RunLegacyHorizontalGridSizingTest(collectionView, async handler =>
			{
				var gridView = Assert.IsType<FormsGridView>(handler.PlatformView);
				await AssertEventually(() => gridView.IsLoaded &&
					gridView.ContainerFromIndex(1) is UI.Xaml.Controls.GridViewItem { ActualHeight: > 0 });

				var first = Assert.IsType<UI.Xaml.Controls.GridViewItem>(gridView.ContainerFromIndex(0));
				var longerItem = Assert.IsType<UI.Xaml.Controls.GridViewItem>(gridView.ContainerFromIndex(1));
				var scrollViewer = gridView.GetFirstDescendant<UI.Xaml.Controls.ScrollViewer>();
				Assert.NotNull(scrollViewer);
				var text = longerItem.GetFirstDescendant<UI.Xaml.Controls.TextBlock>();
				Assert.NotNull(text);

				var widthProbe = new UI.Xaml.Controls.TextBlock
				{
					Text = items[1],
					FontFamily = text.FontFamily,
					FontSize = text.FontSize,
					FontWeight = text.FontWeight,
					FontStyle = text.FontStyle
				};
				widthProbe.Measure(new global::Windows.Foundation.Size(double.PositiveInfinity, double.PositiveInfinity));
				var requiredWidth = widthProbe.DesiredSize.Width;

				if (!optIn)
				{
					Assert.True(text.ActualHeight > widthProbe.DesiredSize.Height);
					Assert.True(longerItem.ActualWidth < requiredWidth);
					return;
				}

				await AssertEventually(() =>
				{
					return first.ActualWidth >= requiredWidth - 1 &&
						longerItem.ActualWidth >= requiredWidth - 1 &&
						first.ActualWidth < scrollViewer.ViewportWidth - 1;
				});
			}, optIn);
		}

		async Task RunLegacyHorizontalGridSizingTest(CollectionView view, Func<CollectionViewHandler, Task> action, bool optIn = true)
		{
			const string switchName = FormsGridView.MeasureAllHorizontalGridItemsSwitch;
			AppContext.TryGetSwitch(switchName, out var previousValue);
			AppContext.SetSwitch(switchName, optIn);
			try
			{
				await CreateHandlerAndAddToWindow(view, action);
			}
			finally
			{
				AppContext.SetSwitch(switchName, previousValue);
			}
		}

		[Theory]
		[InlineData(NotifyCollectionChangedAction.Remove, false)]
		[InlineData(NotifyCollectionChangedAction.Replace, false)]
		[InlineData(NotifyCollectionChangedAction.Reset, false)]
		[InlineData(NotifyCollectionChangedAction.Remove, true)]
		[InlineData(NotifyCollectionChangedAction.Replace, true)]
		[InlineData(NotifyCollectionChangedAction.Reset, true)]
		public async Task LegacyHorizontalGridRecalculatesItemWidthAfterCollectionChanges(NotifyCollectionChangedAction change, bool isGrouped)
		{
			SetupBuilder();

			const string shortItem = "A";
			var items = new ObservableCollection<string> { shortItem, new string('W', 48) };
			var collectionView = new CollectionView
			{
				WidthRequest = 400,
				HeightRequest = 200,
				IsGrouped = isGrouped,
				ItemsSource = isGrouped ? new ObservableCollection<ObservableCollection<string>> { items } : items,
				ItemsLayout = new GridItemsLayout(1, ItemsLayoutOrientation.Horizontal),
				ItemSizingStrategy = ItemSizingStrategy.MeasureAllItems,
				ItemTemplate = new Controls.DataTemplate(() =>
				{
					var label = new Label { LineBreakMode = LineBreakMode.NoWrap };
					label.SetBinding(Label.TextProperty, ".");
					return label;
				})
			};

			await RunLegacyHorizontalGridSizingTest(collectionView, async handler =>
			{
				var gridView = Assert.IsType<FormsGridView>(handler.PlatformView);
				await AssertEventually(() =>
					gridView.ContainerFromIndex(1) is UI.Xaml.Controls.GridViewItem { ActualWidth: > 100 });

				var wideWidth = Assert.IsType<UI.Xaml.Controls.GridViewItem>(gridView.ContainerFromIndex(1)).ActualWidth;

				switch (change)
				{
					case NotifyCollectionChangedAction.Remove:
						items.RemoveAt(1);
						break;
					case NotifyCollectionChangedAction.Replace:
						items[1] = shortItem;
						break;
					case NotifyCollectionChangedAction.Reset:
						items.Clear();
						items.Add(shortItem);
						break;
				}

				await AssertEventually(() =>
					gridView.ContainerFromIndex(0) is UI.Xaml.Controls.GridViewItem { ActualWidth: > 0 } item &&
					item.ActualWidth < wideWidth - 1);
			});
		}

		[Fact(DisplayName = "CollectionView2 reset does not scroll its parent (issue #42361)")]
		public async Task CollectionView2ResetDoesNotScrollParentWhenAllItemsFit()
		{
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				RegisterCommonHandlers(handlers);
				handlers.AddHandler<CollectionView, CollectionViewHandler2>();
				handlers.AddHandler<ScrollView, ScrollViewHandler>();
			}));

			var items = new ObservableCollection<string>(Enumerable.Range(0, 100).Select(index => $"Item {index}"));
			var collectionView = new CollectionView
			{
				ItemsSource = items,
				ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepItemsInView,
				SelectionMode = SelectionMode.Single,
				ItemTemplate = new Controls.DataTemplate(() =>
				{
					var label = new Label { HeightRequest = 40 };
					label.SetBinding(Label.TextProperty, ".");
					return label;
				})
			};
			var reset = new Button { Text = "Reset", Margin = new Thickness(0, 100, 0, 0) };
			reset.Clicked += (_, _) =>
			{
				items.Clear();
				for (var index = 0; index < 100; index++)
					items.Add($"Reset item {index}");
			};
			var grid = new Grid
			{
				RowDefinitions = new RowDefinitionCollection(new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Star))
			};
			grid.Add(new VerticalStackLayout { Children = { reset } });
			grid.Add(collectionView, row: 1);
			var scrollView = new ScrollView { Content = grid, WidthRequest = 300, HeightRequest = 300 };

			await CreateHandlerAndAddToWindow<ScrollViewHandler>(scrollView, async handler =>
			{
				var parent = handler.PlatformView;
				var native = Assert.IsType<CollectionViewHandler2>(collectionView.Handler).PlatformView;
				await AssertEventually(() => native.IsLoaded &&
					native.GetFirstDescendant<UI.Xaml.Controls.ScrollViewer>() is { ViewportHeight: > 0 } &&
					parent.ScrollableHeight > 1000,
					timeout: 5000, message: "The populated CollectionView must overflow the outer ScrollView.");
				var inner = native.GetFirstDescendant<UI.Xaml.Controls.ScrollViewer>();
				Assert.NotSame(parent, inner);
				Assert.Equal(0, inner.ScrollableHeight);
				Assert.True(collectionView.Y >= 100, "The first item must be below the parent's initial scroll position.");

				async Task SettleLayoutAsync()
				{
					// ItemsChanged waits for LayoutUpdated, then dispatches StartBringItemIntoView.
					// Drain that work at low priority and allow subsequent native view changes to complete.
					for (var pass = 0; pass < 3; pass++)
					{
						parent.UpdateLayout();
						native.UpdateLayout();
						var drained = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
						Assert.True(parent.DispatcherQueue.TryEnqueue(UI.Dispatching.DispatcherQueuePriority.Low,
							() => drained.SetResult()));
						await drained.Task.WaitAsync(TimeSpan.FromSeconds(2));
						await Task.Delay(100);
					}
				}

				await SettleLayoutAsync();
				parent.ChangeView(null, 0, null, true);
				await SettleLayoutAsync();
				Assert.Equal(0, parent.VerticalOffset);
				var baseline = parent.VerticalOffset;
				var largestOffsetChange = 0d;
				void OnViewChanged(object sender, UI.Xaml.Controls.ScrollViewerViewChangedEventArgs args)
					=> largestOffsetChange = Math.Max(largestOffsetChange, Math.Abs(parent.VerticalOffset - baseline));

				parent.ViewChanged += OnViewChanged;
				try
				{
					((IButtonController)reset).SendClicked();
					await AssertEventually(() => collectionView.LogicalChildrenInternal.OfType<Label>().Any(label =>
						label.Text == "Reset item 0" &&
						label.Handler?.PlatformView is FrameworkElement { IsLoaded: true, ActualHeight: > 0 }),
						timeout: 5000, message: "The repopulated item template was not laid out.");
					await SettleLayoutAsync();

					Assert.Equal(100, items.Count);
					Assert.True(parent.ScrollableHeight > 1000);
					Assert.Equal(0, inner.ScrollableHeight);
					Assert.Equal(baseline, parent.VerticalOffset, precision: 1);
					Assert.True(largestOffsetChange < 0.5,
						$"Resetting the CollectionView moved the outer ScrollViewer by {largestOffsetChange}.");
				}
				finally
				{
					parent.ViewChanged -= OnViewChanged;
				}
			});
		}

		[Theory]
		[InlineData(ItemsUpdatingScrollMode.KeepItemsInView, false)]
		[InlineData(ItemsUpdatingScrollMode.KeepItemsInView, true)]
		[InlineData(ItemsUpdatingScrollMode.KeepLastItemInView, false)]
		[InlineData(ItemsUpdatingScrollMode.KeepLastItemInView, true)]
		public async Task CollectionView2SharedItemsSourceUpdatesWhileHidden(ItemsUpdatingScrollMode scrollMode, bool hiddenFirst)
		{
			SetupBuilderCollectionView2();

			var items = new ObservableCollection<string> { "Item 1", "Item 2", "Item 3" };
			var itemTemplate = new Controls.DataTemplate(() =>
			{
				var label = new Label { HeightRequest = 40 };
				label.SetBinding(Label.TextProperty, ".");
				return label;
			});
			var visible = new CollectionView
			{
				ItemsSource = items,
				ItemTemplate = itemTemplate,
				ItemsUpdatingScrollMode = scrollMode,
				HeightRequest = 200
			};
			var hidden = new CollectionView
			{
				ItemsSource = items,
				ItemTemplate = itemTemplate,
				ItemsUpdatingScrollMode = scrollMode,
				HeightRequest = 200,
				IsVisible = false
			};
			var layout = new VerticalStackLayout();
			layout.Add(hiddenFirst ? hidden : visible);
			layout.Add(hiddenFirst ? visible : hidden);

			await CreateHandlerAndAddToWindow<LayoutHandler>(layout, async handler =>
			{
				var visiblePlatformView = Assert.IsType<CollectionViewHandler2>(visible.Handler).PlatformView;
				var hiddenPlatformView = Assert.IsType<CollectionViewHandler2>(hidden.Handler).PlatformView;
				await AssertEventually(() => visiblePlatformView.IsLoaded && hiddenPlatformView.IsLoaded);

				items.Add("Item 4");
				handler.PlatformView.UpdateLayout();
				await Task.Delay(100);

				Assert.Equal(items, Assert.IsAssignableFrom<System.Collections.IEnumerable>(visiblePlatformView.ItemsSource)
					.Cast<ItemTemplateContext2>().Select(context => Assert.IsType<string>(context.Item)));
				Assert.Equal(items, Assert.IsAssignableFrom<System.Collections.IEnumerable>(hiddenPlatformView.ItemsSource)
					.Cast<ItemTemplateContext2>().Select(context => Assert.IsType<string>(context.Item)));

				hidden.IsVisible = true;
				await AssertEventually(() => hidden.LogicalChildrenInternal.OfType<Label>()
					.Any(label => label.Text == "Item 4" && label.IsLoaded));

				// Hide after layout has queued a scroll but before the dispatcher executes it.
				items.Add("Item 5");
				handler.PlatformView.UpdateLayout();
				hidden.IsVisible = false;
				await Task.Delay(100);

				items.RemoveAt(0);
				items[0] = "Updated item";
				items.Move(0, items.Count - 1);
				items.Clear();
				items.Add("After reset");
				handler.PlatformView.UpdateLayout();
				await Task.Delay(100);

				Assert.Equal(items, Assert.IsAssignableFrom<System.Collections.IEnumerable>(visiblePlatformView.ItemsSource)
					.Cast<ItemTemplateContext2>().Select(context => Assert.IsType<string>(context.Item)));
				Assert.Equal(items, Assert.IsAssignableFrom<System.Collections.IEnumerable>(hiddenPlatformView.ItemsSource)
					.Cast<ItemTemplateContext2>().Select(context => Assert.IsType<string>(context.Item)));

				hidden.IsVisible = true;
				await AssertEventually(() => hidden.LogicalChildrenInternal.OfType<Label>()
					.Any(label => label.Text == "After reset" && label.IsLoaded));
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task GroupStyleDoesNotRequireManagedSelector(bool isGrouped)
		{
			SetupBuilder();

			var collectionView = new CollectionView
			{
				IsGrouped = isGrouped,
				ItemsSource = isGrouped ? new[] { new[] { "Item" } } : new object[] { "Item" },
				ItemTemplate = new Controls.DataTemplate(() => new Label { Text = "Item" })
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler>(collectionView, handler =>
			{
				var control = handler.PlatformView;

				void AssertGroupStyle()
				{
					Assert.Null(control.GroupStyleSelector);
					var style = Assert.Single(control.GroupStyle);
					Assert.Same(UI.Xaml.Application.Current.Resources["GroupHeaderTemplate"], style.HeaderTemplate);
				}

				AssertGroupStyle();
				for (int i = 0; i < 3; i++)
				{
					collectionView.ItemTemplate = new Controls.DataTemplate(() => new Label { Text = "Updated item" });
					collectionView.ItemsLayout = i % 2 == 0
						? new GridItemsLayout(2, ItemsLayoutOrientation.Vertical)
						: new LinearItemsLayout(ItemsLayoutOrientation.Vertical);
					AssertGroupStyle();
				}

				collectionView.ItemsSource = null;
				collectionView.IsGrouped = !isGrouped;
				collectionView.ItemsSource = isGrouped ? new object[] { "Item" } : new[] { new[] { "Item" } };
				AssertGroupStyle();

				return Task.CompletedTask;
			});
		}

		[Theory]
		[InlineData(false, SelectionMode.Single, false)]
		[InlineData(false, SelectionMode.Single, true)]
		[InlineData(false, SelectionMode.Multiple, false)]
		[InlineData(false, SelectionMode.Multiple, true)]
		[InlineData(true, SelectionMode.Single, false)]
		[InlineData(true, SelectionMode.Single, true)]
		[InlineData(true, SelectionMode.Multiple, false)]
		[InlineData(true, SelectionMode.Multiple, true)]
		public async Task LegacyGroupFooterPreservesSelectionAndHitTestingUnlessOptedIn(bool useGridLayout, SelectionMode selectionMode, bool enableInteraction)
		{
			SetupBuilder();

			var group = new[] { "Item" };
			Label realizedFooter = null;
			var collectionView = new CollectionView
			{
				WidthRequest = 300,
				HeightRequest = 300,
				IsGrouped = true,
				ItemsLayout = useGridLayout
					? new GridItemsLayout(1, ItemsLayoutOrientation.Vertical)
					: new LinearItemsLayout(ItemsLayoutOrientation.Vertical),
				ItemsSource = new[] { group },
				SelectionMode = selectionMode,
				ItemTemplate = new Controls.DataTemplate(() => new Label { Text = "Item" }),
				GroupFooterTemplate = new Controls.DataTemplate(() => realizedFooter = new Label { Text = "Group footer" })
			};

			AppContext.TryGetSwitch(InteractiveGroupFooterSwitch, out var previousValue);
			if (enableInteraction)
				AppContext.SetSwitch(InteractiveGroupFooterSwitch, true);
			try
			{
				await CreateHandlerAndAddToWindow<CollectionViewHandler>(collectionView, async handler =>
				{
					var list = handler.PlatformView;

					await AssertEventually(() => realizedFooter?.IsLoaded == true && list.Items.Count == 2 &&
						list.ContainerFromIndex(0) is UIElement && list.ContainerFromIndex(1) is UIElement);

					var footer = Assert.Single(list.Items.OfType<GroupFooterItemTemplateContext>());
					var row = Assert.Single(list.Items.OfType<ItemTemplateContext>().Where(item => !ReferenceEquals(item, footer)));

					Assert.Same(group, realizedFooter.BindingContext);
					Assert.Equal(enableInteraction, ((UIElement)list.ContainerFromItem(footer)).IsHitTestVisible);
					Assert.True(((UIElement)list.ContainerFromItem(row)).IsHitTestVisible);

					if (selectionMode == SelectionMode.Single)
					{
						collectionView.SelectedItem = group;
						Assert.Same(group, collectionView.SelectedItem);
						Assert.Same(enableInteraction ? null : footer, list.SelectedItem);
					}
					else
					{
						collectionView.SelectedItems.Add(group);
						Assert.Same(group, Assert.Single(collectionView.SelectedItems));
						if (enableInteraction)
							Assert.Empty(list.SelectedItems);
						else
							Assert.Same(footer, Assert.Single(list.SelectedItems));
					}

					Assert.Equal(!enableInteraction, realizedFooter.IsItemSelected);

					if (selectionMode == SelectionMode.Single)
					{
						collectionView.SelectedItem = null;
						Assert.Null(list.SelectedItem);
					}
					else
					{
						collectionView.SelectedItems.Clear();
						Assert.Empty(list.SelectedItems);
					}

					Assert.False(realizedFooter.IsItemSelected);
				});
			}
			finally
			{
				if (enableInteraction)
					AppContext.SetSwitch(InteractiveGroupFooterSwitch, previousValue);
			}
		}

		[Theory]
		[InlineData(false, SelectionMode.None)]
		[InlineData(false, SelectionMode.Single)]
		[InlineData(false, SelectionMode.Multiple)]
		[InlineData(true, SelectionMode.None)]
		[InlineData(true, SelectionMode.Single)]
		[InlineData(true, SelectionMode.Multiple)]
		public async Task LegacyGroupFooterAllowsInputWithoutChangingSelection(bool useGridLayout, SelectionMode selectionMode)
		{
			SetupBuilder();

			var animal = "Bear";
			var collectionView = new CollectionView
			{
				WidthRequest = 300,
				HeightRequest = 300,
				IsGrouped = true,
				ItemsLayout = useGridLayout
					? new GridItemsLayout(1, ItemsLayoutOrientation.Vertical)
					: new LinearItemsLayout(ItemsLayoutOrientation.Vertical),
				ItemsSource = new[] { new[] { animal }, new[] { animal } },
				SelectionMode = selectionMode,
				ItemTemplate = new Controls.DataTemplate(() => new Label { Text = "Animal" }),
				GroupFooterTemplate = new Controls.DataTemplate(() => new Button { Text = "Footer button" })
			};

			AppContext.TryGetSwitch(InteractiveGroupFooterSwitch, out var previousValue);
			AppContext.SetSwitch(InteractiveGroupFooterSwitch, true);
			try
			{
				await RunInteractiveFooterTest();
			}
			finally
			{
				AppContext.SetSwitch(InteractiveGroupFooterSwitch, previousValue);
			}

			Task RunInteractiveFooterTest() => CreateHandlerAndAddToWindow<CollectionViewHandler>(collectionView, async handler =>
			{
				var list = handler.PlatformView;
				GroupFooterItemTemplateContext footer = null;
				UIElement footerContainer = null;

				await AssertEventually(() =>
				{
					footer = list.Items.OfType<GroupFooterItemTemplateContext>().LastOrDefault();
					footerContainer = footer is null ? null : list.ContainerFromItem(footer) as UIElement;
					return footerContainer is not null;
				});

				Assert.True(footerContainer.IsHitTestVisible);
				if (selectionMode == SelectionMode.None)
					return;

				var rows = list.Items.OfType<ItemTemplateContext>().Where(item => item is not GroupFooterItemTemplateContext).ToArray();
				Assert.Equal(2, rows.Length);
				var row = rows[1];
				if (selectionMode == SelectionMode.Single)
				{
					list.SelectedItem = row;
					Assert.Same(row, list.SelectedItem);
				}
				else
					list.SelectedItems.Add(row);

				int selectionChanges = 0;
				collectionView.SelectionChanged += (_, _) => selectionChanges++;

				if (selectionMode == SelectionMode.Single)
				{
					Assert.Equal(animal, collectionView.SelectedItem);
					list.SelectedItem = footer;
					Assert.Same(row, list.SelectedItem);
					Assert.Equal(animal, collectionView.SelectedItem);
				}
				else
				{
					Assert.Contains(animal, collectionView.SelectedItems);
					list.SelectedItems.Add(footer);
					Assert.DoesNotContain(footer, list.SelectedItems);
					Assert.Single(collectionView.SelectedItems);
					Assert.Contains(animal, collectionView.SelectedItems);
				}

				Assert.Equal(0, selectionChanges);
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task GroupHeadersAndFootersRenderWithoutSelector(bool useGridLayout)
		{
			SetupBuilder();

			var collectionView = new CollectionView
			{
				IsGrouped = true,
				ItemsSource = new[] { new[] { "First item" }, new[] { "Second item" } },
				ItemsLayout = useGridLayout
					? new GridItemsLayout(2, ItemsLayoutOrientation.Vertical)
					: new LinearItemsLayout(ItemsLayoutOrientation.Vertical),
				ItemTemplate = new Controls.DataTemplate(() =>
				{
					var label = new Label();
					label.SetBinding(Label.TextProperty, ".");
					return label;
				}),
				GroupHeaderTemplate = new Controls.DataTemplate(() => new Label { Text = "Group header" }),
				GroupFooterTemplate = new Controls.DataTemplate(() => new Label { Text = "Group footer" })
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler>(collectionView, async handler =>
			{
				var control = handler.PlatformView;

				bool HasText(string text) => control.GetChildren<UI.Xaml.Controls.TextBlock>().Any(label => label.Text == text);

				await AssertEventually(() => HasText("Group header") && HasText("Group footer") &&
					HasText("First item") && HasText("Second item"));

				collectionView.ItemTemplate = new Controls.DataTemplate(() => new Label { Text = "Updated item" });
				collectionView.GroupHeaderTemplate = new Controls.DataTemplate(() => new Label { Text = "Updated header" });
				collectionView.GroupFooterTemplate = new Controls.DataTemplate(() => new Label { Text = "Updated footer" });

				await AssertEventually(() => HasText("Updated header") && HasText("Updated footer") && HasText("Updated item"));
				Assert.Null(control.GroupStyleSelector);
				Assert.Single(control.GroupStyle);

				collectionView.ItemsSource = null;
				collectionView.IsGrouped = false;
				collectionView.ItemTemplate = new Controls.DataTemplate(() => new Label { Text = "Ungrouped item" });
				collectionView.ItemsSource = new[] { "Ungrouped item" };
				await AssertEventually(() => HasText("Ungrouped item") && !HasText("Updated header"));

				collectionView.ItemsSource = null;
				collectionView.IsGrouped = true;
				collectionView.ItemTemplate = new Controls.DataTemplate(() => new Label { Text = "Regrouped item" });
				collectionView.ItemsSource = new[] { new[] { "Regrouped item" } };
				await AssertEventually(() => HasText("Updated header") && HasText("Updated footer") && HasText("Regrouped item"));
			});
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(false, true)]
		[InlineData(true, false)]
		[InlineData(true, true)]
		public async Task EmptyViewDisplayedWhenItemsSourceIsNull(bool useTemplate, bool initiallyNull)
		{
			SetupBuilder();

			var items = new ObservableCollection<string> { "Item 1" };
			var collectionView = new CollectionView
			{
				ItemsSource = initiallyNull ? null : items,
				HeightRequest = 200,
				WidthRequest = 200
			};

			if (useTemplate)
			{
				collectionView.EmptyViewTemplate = new Controls.DataTemplate(() => new Label { Text = "No items" });
			}
			else
			{
				collectionView.EmptyView = new Label { Text = "No items" };
			}

			await CreateHandlerAndAddToWindow<CollectionViewHandler>(collectionView, async handler =>
			{
				var emptyView = Assert.IsAssignableFrom<IEmptyView>(handler.PlatformView);

				if (!initiallyNull)
				{
					Assert.Equal(UI.Xaml.Visibility.Collapsed, emptyView.EmptyViewVisibility);
					collectionView.ItemsSource = null;
				}

				Assert.Null(handler.PlatformView.ItemsSource);
				Assert.Equal(UI.Xaml.Visibility.Visible, emptyView.EmptyViewVisibility);

				await AssertEventually(() => handler.PlatformView
					.GetChildren<UI.Xaml.Controls.TextBlock>()
					.Any(textBlock => textBlock.Text == "No items" && textBlock.ActualHeight > 0));

				collectionView.ItemsSource = items;
				Assert.Equal(UI.Xaml.Visibility.Collapsed, emptyView.EmptyViewVisibility);
				Assert.Single(handler.PlatformView.Items);

				collectionView.ItemsSource = null;
				Assert.Null(handler.PlatformView.ItemsSource);
				Assert.Equal(UI.Xaml.Visibility.Visible, emptyView.EmptyViewVisibility);

				collectionView.ItemsSource = items;
				items.Clear();
				Assert.Equal(UI.Xaml.Visibility.Visible, emptyView.EmptyViewVisibility);

				items.Add("Item 2");
				Assert.Equal(UI.Xaml.Visibility.Collapsed, emptyView.EmptyViewVisibility);
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task CollectionView2ItemsSourceCanBeClearedAndRestored(bool useItemTemplate)
		{
			SetupBuilderCollectionView2();

			var items = new List<string> { "Item 1", "Item 2", "Item 3" };
			var collectionView = new CollectionView
			{
				ItemsSource = items,
				EmptyView = new Label { Text = "No items" },
				HeightRequest = 300,
				WidthRequest = 300
			};

			if (useItemTemplate)
			{
				collectionView.ItemTemplate = new Controls.DataTemplate(() =>
				{
					var label = new Label();
					label.SetBinding(Label.TextProperty, ".");
					return label;
				});
			}

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
			{
				for (int i = 0; i < 2; i++)
				{
					handler.PlatformView.UpdateLayout();
					Assert.Equal(items.Count,
						Assert.IsAssignableFrom<System.Collections.IEnumerable>(handler.PlatformView.ItemsSource)
							.Cast<object>().Count());
					var platformItemTemplate = handler.PlatformView.ItemTemplate;
					Assert.NotNull(platformItemTemplate);

					collectionView.ItemsSource = null;
					handler.PlatformView.UpdateLayout();
					Assert.Null(handler.PlatformView.ItemsSource);
					Assert.Contains((View)collectionView.EmptyView, collectionView.LogicalChildrenInternal);
					if (!useItemTemplate)
					{
						Assert.Same(platformItemTemplate, handler.PlatformView.ItemTemplate);
					}
					await Task.Yield();

					items = new List<string>(items);
					collectionView.ItemsSource = items;
					handler.PlatformView.UpdateLayout();
					Assert.DoesNotContain((View)collectionView.EmptyView, collectionView.LogicalChildrenInternal);
					if (!useItemTemplate)
					{
						Assert.Same(platformItemTemplate, handler.PlatformView.ItemTemplate);
					}
				}

				Assert.Equal(items.Count,
					Assert.IsAssignableFrom<System.Collections.IEnumerable>(handler.PlatformView.ItemsSource)
						.Cast<object>().Count());
			});
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(true, true)]
		public async Task CollectionView2CanClearAndRestoreItemTemplate(bool initiallyHasItems, bool clearTemplateFirst)
		{
			SetupBuilderCollectionView2();

			var items = new ObservableCollection<string> { "Original item" };
			var itemTemplate = new Controls.DataTemplate(() => new Label { Text = "Templated item" });
			var collectionView = new CollectionView
			{
				ItemsSource = initiallyHasItems ? items : null,
				ItemTemplate = itemTemplate,
				EmptyView = new Label { Text = "No items" },
				HeightRequest = 300,
				WidthRequest = 300
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
			{
				await AssertEventually(() => handler.PlatformView.IsLoaded);
				if (initiallyHasItems)
				{
					await AssertEventually(() => CollectionView2HasRealizedText(handler, "Templated item"));
				}

				if (clearTemplateFirst)
				{
					collectionView.ItemTemplate = null;
					await AssertEventually(() => CollectionView2HasRealizedText(handler, "Original item"));
				}

				collectionView.ItemsSource = null;
				if (!clearTemplateFirst)
				{
					collectionView.ItemTemplate = null;
				}

				Assert.Null(collectionView.ItemTemplate);
				Assert.Null(collectionView.ItemsSource);
				Assert.Null(handler.PlatformView.ItemsSource);
				var emptyView = Assert.IsAssignableFrom<IEmptyView>(handler.PlatformView);
				Assert.Equal(UI.Xaml.Visibility.Visible, emptyView.EmptyViewVisibility);

				var restoredItems = new ObservableCollection<string>();
				collectionView.ItemsSource = restoredItems;
				Assert.Equal(UI.Xaml.Visibility.Visible, emptyView.EmptyViewVisibility);
				collectionView.ItemTemplate = itemTemplate;
				collectionView.ItemTemplate = null;
				restoredItems.Add("Restored item");
				await AssertEventually(() => CollectionView2HasRealizedText(handler, "Restored item"));
				Assert.Equal(UI.Xaml.Visibility.Collapsed, emptyView.EmptyViewVisibility);

				collectionView.ItemTemplate = itemTemplate;
				await AssertEventually(() => CollectionView2HasRealizedText(handler, "Templated item"));
				collectionView.ItemTemplate = null;
				await AssertEventually(() => CollectionView2HasRealizedText(handler, "Restored item"));
			});
		}

		[Fact]
		public async Task CollectionView2ClearingTemplateRestoresNativeTemplate()
		{
			SetupBuilderCollectionView2();

			var collectionView = new CollectionView
			{
				ItemsSource = new[] { "Original item" },
				HeightRequest = 300,
				WidthRequest = 300
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
			{
				await AssertEventually(() => CollectionView2HasRealizedText(handler, "Original item"));
				var nativeTemplate = Assert.IsType<UI.Xaml.DataTemplate>(handler.PlatformView.ItemTemplate);

				for (int i = 0; i < 2; i++)
				{
					collectionView.ItemTemplate = new Controls.DataTemplate(() => new Label { Text = "Templated item" });
					await AssertEventually(() => CollectionView2HasRealizedText(handler, "Templated item"));
					collectionView.ItemTemplate = null;
					Assert.Same(nativeTemplate, handler.PlatformView.ItemTemplate);
					await AssertEventually(() => CollectionView2HasRealizedText(handler, "Original item"));
				}
			});
		}

		[Fact]
		public async Task CollectionView2ClearingTemplateBeforeRepeaterCreationPreservesNativeItems()
		{
			SetupBuilderCollectionView2();

			var collectionView = new CollectionView
			{
				ItemTemplate = new Controls.DataTemplate(() => new Label { Text = "Templated item" }),
				HeightRequest = 300,
				WidthRequest = 300
			};

			await InvokeOnMainThreadAsync(async () =>
			{
				var child = new UI.Xaml.Controls.Button { Content = "Native child" };
				var nativeItem = new UI.Xaml.Controls.ItemContainer { Child = child };
				var handler = new CollectionViewHandler2();
				handler.SetMauiContext(MauiContext);

				try
				{
					// CreateHandler arranges the native view, which can apply its control template.
					handler.SetVirtualView(collectionView);
					var platformView = (MauiItemsView)handler.PlatformView;
					Assert.Null(platformView.ItemsRepeaterControl);
					Assert.IsType<ItemFactory>(platformView.ItemTemplate);
					collectionView.ItemTemplate = null;
					collectionView.ItemsSource = new[] { nativeItem };
					Assert.Null(platformView.ItemTemplate);

					await platformView.AttachAndRun(async () =>
					{
						await AssertEventually(() =>
							ReferenceEquals(nativeItem, platformView.GetChildren<UI.Xaml.Controls.ItemsRepeater>()
								.FirstOrDefault()?.TryGetElement(0)));
						Assert.Same(child, nativeItem.Child);
					}, MauiContext);
				}
				finally
				{
					((IElementHandler)handler).DisconnectHandler();
				}
			});
		}

		[Fact]
		public async Task CollectionView2ClearingTemplateWithNoSourcePreservesNativeItemsAddedLater()
		{
			SetupBuilderCollectionView2();

			var collectionView = new CollectionView
			{
				ItemTemplate = new Controls.DataTemplate(() => new Label { Text = "Templated item" }),
				HeightRequest = 300,
				WidthRequest = 300
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
			{
				var child = new UI.Xaml.Controls.Button { Content = "Native child" };
				var nativeItem = new UI.Xaml.Controls.ItemContainer { Child = child };
				await AssertEventually(() => handler.PlatformView.IsLoaded);
				collectionView.ItemTemplate = null;
				collectionView.ItemsSource = new[] { nativeItem };

				await AssertEventually(() =>
					ReferenceEquals(nativeItem, handler.PlatformView
						.GetChildren<UI.Xaml.Controls.ItemsRepeater>().FirstOrDefault()?.TryGetElement(0)));
				Assert.Same(child, nativeItem.Child);

				collectionView.ItemsSource = new[] { "Data item" };
				await AssertEventually(() =>
					handler.PlatformView.GetChildren<UI.Xaml.Controls.ItemsRepeater>()
						.FirstOrDefault()?.TryGetElement(0) is UI.Xaml.Controls.ItemContainer
					{
						Child: UI.Xaml.Controls.TextBlock { Text: "Data item" }
					});

				collectionView.ItemsSource = new[] { nativeItem };
				await AssertEventually(() =>
					ReferenceEquals(nativeItem, handler.PlatformView
						.GetChildren<UI.Xaml.Controls.ItemsRepeater>().FirstOrDefault()?.TryGetElement(0)));
			});
		}

		static bool CollectionView2HasRealizedText(CollectionViewHandler2 handler, string text)
		{
			var repeater = handler.PlatformView.GetChildren<UI.Xaml.Controls.ItemsRepeater>().FirstOrDefault();
			return repeater?.TryGetElement(0) is UI.Xaml.Controls.ItemContainer item &&
				item.GetChildren<UI.Xaml.Controls.TextBlock>()
					.Any(textBlock => textBlock is not null && textBlock.Text == text && textBlock.ActualHeight > 0);
		}

		[Fact(DisplayName = "CollectionView Header Keeps Its BindingContext")]
		public async Task CollectionViewHeaderKeepsItsBindingContext()
		{
			SetupBuilder();

			var context = new object();
			var header = new Label();
			var footer = new Label();
			var lostContext = 0;
			header.BindingContextChanged += (_, _) => { if (header.BindingContext is null) lostContext++; };
			footer.BindingContextChanged += (_, _) => { if (footer.BindingContext is null) lostContext++; };

			var collectionView = new CollectionView
			{
				BindingContext = context,
				Header = header,
				Footer = footer,
				ItemsSource = new ObservableCollection<string> { "Item 1" },
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler>(collectionView, handler =>
			{
				Assert.Same(context, header.BindingContext);
				Assert.Same(context, footer.BindingContext);
				Assert.Equal(0, lostContext);
				return Task.CompletedTask;
			});
		}

		[Theory]
		[InlineData(false, false, false)]
		[InlineData(false, true, true)]
		[InlineData(true, false, true)]
		[InlineData(true, true, false)]
		public async Task CollectionViewEmptyViewIsArrangedBetweenHeaderAndFooter(bool grid, bool horizontal, bool templates)
		{
			SetupBuilder();

			var header = new Label { Text = "Header", HeightRequest = 50, WidthRequest = 50 };
			var footer = new Label { Text = "Footer", HeightRequest = 50, WidthRequest = 50 };
			var emptyView = new Label { Text = "Empty" };
			var orientation = horizontal ? ItemsLayoutOrientation.Horizontal : ItemsLayoutOrientation.Vertical;

			var collectionView = new CollectionView
			{
				HeightRequest = 400,
				WidthRequest = 300,
				Header = header,
				Footer = footer,
				EmptyView = emptyView,
				ItemsSource = null,
				ItemsLayout = grid ? new GridItemsLayout(2, orientation) : new LinearItemsLayout(orientation),
			};

			if (templates)
			{
				collectionView.Header = new object();
				collectionView.HeaderTemplate = new Controls.DataTemplate(() =>
					header = new Label { Text = "Header", HeightRequest = 50, WidthRequest = 50 });
				collectionView.Footer = new object();
				collectionView.FooterTemplate = new Controls.DataTemplate(() =>
					footer = new Label { Text = "Footer", HeightRequest = 50, WidthRequest = 50 });
			}

			await CreateHandlerAndAddToWindow<CollectionViewHandler>(collectionView, async handler =>
			{
				var listView = handler.PlatformView;
				await AssertEventually(() => listView.IsLoaded && emptyView.Handler?.PlatformView is FrameworkElement { ActualHeight: > 0 });

				Rect Bounds(View view)
				{
					var element = (FrameworkElement)view.Handler.PlatformView;
					var bounds = element.TransformToVisual(listView).TransformBounds(
						new global::Windows.Foundation.Rect(0, 0, element.ActualWidth, element.ActualHeight));
					return new Rect(bounds.X, bounds.Y, bounds.Width, bounds.Height);
				}

				void AssertEmptyViewBounds()
				{
					listView.UpdateLayout();
					var headerBounds = Bounds(header);
					var emptyBounds = Bounds(emptyView);
					var footerBounds = Bounds(footer);

					Assert.True(emptyBounds.Width > 0 && emptyBounds.Height > 0, $"EmptyView is not visible: {emptyBounds}");
					Assert.True(horizontal ? emptyBounds.Left >= headerBounds.Right - 1 : emptyBounds.Top >= headerBounds.Bottom - 1,
						$"EmptyView {emptyBounds} overlaps header {headerBounds}");
					Assert.True(horizontal ? emptyBounds.Right <= footerBounds.Left + 1 : emptyBounds.Bottom <= footerBounds.Top + 1,
						$"EmptyView {emptyBounds} overlaps footer {footerBounds}");
				}

				AssertEmptyViewBounds();
			});
		}

		[Fact(DisplayName = "CollectionView Renders KeyValuePair Items With Composite Values")]
		public async Task CollectionViewRendersKeyValuePairItemsWithCompositeValues()
		{
			SetupBuilder();

			var items = new List<KeyValuePair<string, KeyValuePairItemModel>>
			{
				new("first", new KeyValuePairItemModel { Name = "First Model" }),
				new("second", new KeyValuePairItemModel { Name = "Second Model" }),
			};

			var collectionView = new CollectionView
			{
				ItemTemplate = new Controls.DataTemplate(() =>
				{
					var label = new Label();
					label.SetBinding(Label.TextProperty, new Binding("Value.Name"));
					return label;
				}),
				ItemsSource = items,
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler>(collectionView, async handler =>
			{
				bool itemsRendered()
				{
					var texts = handler.PlatformView.GetChildren<UI.Xaml.Controls.TextBlock>()
						.Select(textBlock => textBlock.Text)
						.ToList();

					return texts.Contains("First Model") && texts.Contains("Second Model");
				}

				await AssertEventually(itemsRendered, timeout: 5000);

				var boundItems = handler.PlatformView.GetChildren<ItemContentControl>()
					.Select(control => control.GetVisualElement()?.BindingContext)
					.ToList();

				Assert.Contains(items[0], boundItems);
				Assert.Contains(items[1], boundItems);
			});
		}

		class KeyValuePairItemModel
		{
			public string Name { get; set; } = string.Empty;
		}

		[Fact(DisplayName = "CollectionView Disconnects Correctly")]
		public async Task CollectionViewHandlerDisconnects()
		{
			SetupBuilder();

			ObservableCollection<string> data = new ObservableCollection<string>()
			{
				"Item 1",
				"Item 2",
				"Item 3"
			};

			var collectionView = new CollectionView()
			{
				ItemTemplate = new Controls.DataTemplate(() =>
				{
					return new VerticalStackLayout()
					{
						new Label()
					};
				}),
				SelectionMode = SelectionMode.Single,
				ItemsSource = data
			};

			var layout = new VerticalStackLayout()
			{
				collectionView
			};

			await CreateHandlerAndAddToWindow<LayoutHandler>(layout, (handler) =>
			{
				// Validate that no exceptions are thrown
				var collectionViewHandler = (IElementHandler)collectionView.Handler;
				collectionViewHandler.DisconnectHandler();

				((IElementHandler)handler).DisconnectHandler();

				return Task.CompletedTask;
			});
		}

		[Fact(DisplayName = "CollectionView Disconnects Correctly with MultiSelection")]
		public async Task CollectionViewHandlerDisconnectsWithMultiSelect()
		{
			SetupBuilder();

			ObservableCollection<string> data = new ObservableCollection<string>()
			{
				"Item 1",
				"Item 2",
				"Item 3"
			};

			var collectionView = new CollectionView()
			{
				ItemTemplate = new Controls.DataTemplate(() =>
				{
					return new VerticalStackLayout()
					{
						new Label()
					};
				}),
				SelectionMode = SelectionMode.Multiple,
				ItemsSource = data
			};

			var layout = new VerticalStackLayout()
			{
				collectionView
			};

			await CreateHandlerAndAddToWindow<LayoutHandler>(layout, (handler) =>
			{
				collectionView.SelectedItems.Add(data[0]);
				collectionView.SelectedItems.Add(data[2]);

				// Validate that no exceptions are thrown
				var collectionViewHandler = (IElementHandler)collectionView.Handler;
				collectionViewHandler.DisconnectHandler();

				((IElementHandler)handler).DisconnectHandler();

				return Task.CompletedTask;
			});
		}

		[Fact]
		public async Task ValidateItemContainerDefaultHeight()
		{
			SetupBuilder();
			ObservableCollection<string> data = new ObservableCollection<string>()
			{
				"Item 1",
				"Item 2",
				"Item 3"
			};

			var collectionView = new CollectionView()
			{
				ItemTemplate = new Controls.DataTemplate(() =>
				{
					return new VerticalStackLayout()
					{
						new Label()
					};
				}),
				ItemsSource = data
			};

			var layout = new VerticalStackLayout()
			{
				collectionView
			};

			await CreateHandlerAndAddToWindow<LayoutHandler>(layout, async (handler) =>
			{
				await Task.Delay(100);
				ValidateItemContainerStyle(collectionView);
			});
		}

		void ValidateItemContainerStyle(CollectionView collectionView)
		{
			var handler = (CollectionViewHandler)collectionView.Handler;
			var control = handler.PlatformView;

			var minHeight = control.ItemContainerStyle.Setters
				.OfType<WSetter>()
				.FirstOrDefault(X => X.Property == FrameworkElement.MinHeightProperty).Value;

			Assert.Equal(0d, minHeight);
		}

		[Theory]
		[InlineData(ItemsLayoutOrientation.Vertical, 0)]
		[InlineData(ItemsLayoutOrientation.Vertical, 7.5)]
		[InlineData(ItemsLayoutOrientation.Vertical, 30)]
		[InlineData(ItemsLayoutOrientation.Horizontal, 0)]
		[InlineData(ItemsLayoutOrientation.Horizontal, 7.5)]
		[InlineData(ItemsLayoutOrientation.Horizontal, 30)]
		public async Task LinearItemSpacingMatchesRenderedGap(ItemsLayoutOrientation orientation, double spacing)
		{
			SetupBuilder();

			var itemsLayout = new LinearItemsLayout(orientation) { ItemSpacing = spacing };
			var labels = new List<Label>();
			var collectionView = new CollectionView
			{
				WidthRequest = 400,
				HeightRequest = 400,
				ItemsLayout = itemsLayout,
				ItemsSource = new[] { "First", "Second" },
				ItemTemplate = new Controls.DataTemplate(() =>
				{
					var label = new Label { WidthRequest = 80, HeightRequest = 40, BackgroundColor = Colors.Blue };
					label.SetBinding(Label.TextProperty, ".");
					labels.Add(label);
					return label;
				})
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler>(collectionView, async handler =>
			{
				async Task AssertGap(double expected)
				{
					double gap = double.NaN;
					FrameworkElement first = null;
					var matched = await Wait(() =>
					{
						first = FindRealizedSpacingItem(labels, "First", handler.PlatformView);
						var second = FindRealizedSpacingItem(labels, "Second", handler.PlatformView);
						if (first is null || second is null)
							return false;

						var firstPosition = first.TransformToVisual(handler.PlatformView).TransformPoint(default);
						var secondPosition = second.TransformToVisual(handler.PlatformView).TransformPoint(default);
						gap = orientation == ItemsLayoutOrientation.Vertical
							? secondPosition.Y - firstPosition.Y - first.ActualHeight
							: secondPosition.X - firstPosition.X - first.ActualWidth;

						return first.ActualWidth > 0 && first.ActualHeight > 0 && Math.Abs(gap - expected) <= 1;
					});
					Assert.True(matched, $"Expected {expected} DIP gap, got {gap}; first item {first?.ActualWidth}x{first?.ActualHeight}.");
					Assert.Equal(80, first.ActualWidth, 1d);
					Assert.Equal(40, first.ActualHeight, 1d);
				}

				await AssertGap(spacing);
				foreach (var updatedSpacing in new[] { 10d, 0d, 30d })
				{
					itemsLayout.ItemSpacing = updatedSpacing;
					await AssertGap(updatedSpacing);
				}
			});
		}

		[Theory]
		[InlineData(ItemsLayoutOrientation.Vertical)]
		[InlineData(ItemsLayoutOrientation.Horizontal)]
		public async Task GridItemSpacingMatchesRenderedGap(ItemsLayoutOrientation orientation)
		{
			SetupBuilder();

			var labels = new List<Label>();
			var itemsLayout = new GridItemsLayout(2, orientation)
			{
				HorizontalItemSpacing = 30,
				VerticalItemSpacing = 10
			};
			var collectionView = new CollectionView
			{
				WidthRequest = 400,
				HeightRequest = 400,
				ItemsLayout = itemsLayout,
				ItemsSource = new[] { "First", "Second", "Third", "Fourth" },
				ItemTemplate = new Controls.DataTemplate(() =>
				{
					var label = new Label
					{
						BackgroundColor = Colors.Blue,
						WidthRequest = orientation == ItemsLayoutOrientation.Horizontal ? 80 : -1,
						HeightRequest = orientation == ItemsLayoutOrientation.Vertical ? 80 : -1
					};
					label.SetBinding(Label.TextProperty, ".");
					labels.Add(label);
					return label;
				})
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler>(collectionView, async handler =>
			{
				async Task AssertSpacing(double horizontal, double vertical)
				{
					var margin = (UI.Xaml.Thickness)handler.PlatformView.ItemContainerStyle.Setters
						.OfType<WSetter>().Single(setter => setter.Property == FrameworkElement.MarginProperty).Value;
					Assert.Equal(horizontal / 2, margin.Left);
					Assert.Equal(horizontal / 2, margin.Right);
					Assert.Equal(vertical / 2, margin.Top);
					Assert.Equal(vertical / 2, margin.Bottom);
					double horizontalGap = double.NaN;
					double verticalGap = double.NaN;
					FrameworkElement first = null;
					var matched = await Wait(() =>
					{
						first = FindRealizedSpacingItem(labels, "First", handler.PlatformView);
						var second = FindRealizedSpacingItem(labels, "Second", handler.PlatformView);
						var third = FindRealizedSpacingItem(labels, "Third", handler.PlatformView);
						if (first is null || second is null || third is null)
							return false;

						var horizontalNeighbor = orientation == ItemsLayoutOrientation.Vertical ? second : third;
						var verticalNeighbor = orientation == ItemsLayoutOrientation.Vertical ? third : second;
						var origin = first.TransformToVisual(handler.PlatformView).TransformPoint(default);
						var right = horizontalNeighbor.TransformToVisual(handler.PlatformView).TransformPoint(default);
						var below = verticalNeighbor.TransformToVisual(handler.PlatformView).TransformPoint(default);
						horizontalGap = right.X - origin.X - first.ActualWidth;
						verticalGap = below.Y - origin.Y - first.ActualHeight;
						return first.ActualWidth > 0 && first.ActualHeight > 0 &&
							Math.Abs(horizontalGap - horizontal) <= 1 &&
							Math.Abs(verticalGap - vertical) <= 1;
					});
					Assert.True(matched, $"Expected gaps {horizontal}/{vertical}, got {horizontalGap}/{verticalGap}; first item {first?.ActualWidth}x{first?.ActualHeight}.");
				}

				await AssertSpacing(30, 10);
				itemsLayout.HorizontalItemSpacing = 7.5;
				await AssertSpacing(7.5, 10);
				itemsLayout.VerticalItemSpacing = 3.5;
				await AssertSpacing(7.5, 3.5);
				itemsLayout.HorizontalItemSpacing = 0;
				itemsLayout.VerticalItemSpacing = 0;
				await AssertSpacing(0, 0);
			});
		}

		[Theory]
		[InlineData(ItemsLayoutOrientation.Vertical)]
		[InlineData(ItemsLayoutOrientation.Horizontal)]
		public async Task UntemplatedLinearItemSpacingIsSharedBetweenAdjacentContainers(ItemsLayoutOrientation orientation)
		{
			SetupBuilder();

			var itemsLayout = new LinearItemsLayout(orientation) { ItemSpacing = 7.5 };
			var collectionView = new CollectionView
			{
				ItemsLayout = itemsLayout,
				ItemsSource = new[] { "First", "Second" }
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler>(collectionView, handler =>
			{
				void AssertSpacing(double spacing)
				{
					var property = orientation == ItemsLayoutOrientation.Vertical
						? FrameworkElement.MarginProperty
						: UI.Xaml.Controls.Control.PaddingProperty;
					var thickness = (UI.Xaml.Thickness)handler.PlatformView.ItemContainerStyle.Setters
						.OfType<WSetter>().Single(setter => setter.Property == property).Value;
					Assert.Equal(orientation == ItemsLayoutOrientation.Horizontal ? spacing / 2 : 0, thickness.Left);
					Assert.Equal(orientation == ItemsLayoutOrientation.Horizontal ? spacing / 2 : 0, thickness.Right);
					Assert.Equal(orientation == ItemsLayoutOrientation.Vertical ? spacing / 2 : 0, thickness.Top);
					Assert.Equal(orientation == ItemsLayoutOrientation.Vertical ? spacing / 2 : 0, thickness.Bottom);
				}

				AssertSpacing(7.5);
				itemsLayout.ItemSpacing = 0;
				AssertSpacing(0);
				return Task.CompletedTask;
			});
		}

		static FrameworkElement FindRealizedSpacingItem(List<Label> labels, string text, UI.Xaml.Controls.ListViewBase collectionView)
		{
			// Changing the container style can replace the realized item templates.
			for (int i = labels.Count - 1; i >= 0; i--)
			{
				var label = labels[i];
				if (label.Text != text || !label.IsLoaded || label.Handler is null)
					continue;

				var platformView = label.ToPlatform();
				if (!platformView.IsLoaded)
					continue;

				for (DependencyObject parent = platformView; parent != null; parent = UI.Xaml.Media.VisualTreeHelper.GetParent(parent))
				{
					if (parent == collectionView)
						return platformView;
				}
			}

			return null;
		}

		[Fact]
		public async Task ValidateItemsVirtualize()
		{
			SetupBuilder();

			const int listItemCount = 1000;

			var collectionView = new CollectionView()
			{
				ItemTemplate = new Controls.DataTemplate(() =>
				{
					var template = new Grid()
					{
						ColumnDefinitions = new ColumnDefinitionCollection(
						[
							new ColumnDefinition(25),
							new ColumnDefinition(25),
							new ColumnDefinition(25),
							new ColumnDefinition(25),
							new ColumnDefinition(25),
						])
					};

					for (int i = 0; i < 5; i++)
					{
						var label = new Label();
						label.SetBinding(Label.TextProperty, new Binding("Symbol"));
						Grid.SetColumn(label, i);
						template.Add(label);
					}

					return template;
				}),
				ItemsSource = Enumerable.Range(0, listItemCount)
					.Select(x => new { Symbol = x })
					.ToList()
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler>(collectionView, async handler =>
			{
				var listView = (UI.Xaml.Controls.ListView)collectionView.Handler.PlatformView;

				int childCount = 0;
				int prevChildCount = -1;

				await Task.Delay(2000);

				bool listIsDoneGrowing()
				{
					prevChildCount = childCount;
					childCount = listView.GetChildren<UI.Xaml.Controls.TextBlock>().Count();
					return childCount == prevChildCount;
				}

				await AssertEventually(listIsDoneGrowing, timeout: 10000);

				// If this is broken we'll get way more than 1000 elements
				Assert.True(childCount < 1000);
			});
		}

		[Fact]
		public async Task ValidateCorrectHorzScroll()
		{
			SetupBuilder();
			ObservableCollection<string> data = new ObservableCollection<string>()
			{
				"Item 1",
				"Item 2",
				"Item 3"
			};

			var collectionView = new CollectionView()
			{
				ItemTemplate = new Controls.DataTemplate(() =>
				{
					return new VerticalStackLayout()
					{
						new Label()
					};
				}),
				ItemsSource = data,
				ItemsLayout = new GridItemsLayout(ItemsLayoutOrientation.Horizontal)
				{
					Span = 2,
					HorizontalItemSpacing = 4,
					VerticalItemSpacing = 4
				}
			};

			var layout = new VerticalStackLayout()
			{
				collectionView
			};
			await CreateHandlerAndAddToWindow<LayoutHandler>(layout, async (handler) =>
			{
				await Task.Delay(100);

				var cvHandler = (CollectionViewHandler)collectionView.Handler;
				var control = cvHandler.PlatformView;

				var horzScrollMode = (Microsoft.UI.Xaml.Controls.ScrollMode)control.GetValue(UI.Xaml.Controls.ScrollViewer.HorizontalScrollModeProperty);
				var vertScrollMode = (Microsoft.UI.Xaml.Controls.ScrollMode)control.GetValue(UI.Xaml.Controls.ScrollViewer.VerticalScrollModeProperty);
				Assert.True(horzScrollMode == UI.Xaml.Controls.ScrollMode.Enabled);
				Assert.True(vertScrollMode == UI.Xaml.Controls.ScrollMode.Disabled);
			});
		}

		[Fact]
		public async Task ValidateSendRemainingItemsThresholdReached()
		{
			SetupBuilder();
			ObservableCollection<string> data = new();
			for (int i = 0; i < 20; i++)
			{
				data.Add($"Item {i + 1}");
			}

			CollectionView collectionView = new();
			collectionView.ItemsSource = data;
			collectionView.HeightRequest = 200;

			var layout = new VerticalStackLayout()
			{
				collectionView
			};

			collectionView.RemainingItemsThreshold = 1;
			collectionView.RemainingItemsThresholdReached += (s, e) =>
			{
				for (int i = 20; i < 30; i++)
				{
					data.Add($"Item {i + 1}");
				}
			};

			await CreateHandlerAndAddToWindow<LayoutHandler>(layout, async (handler) =>
			{
				await Task.Delay(200);
				collectionView.ScrollTo(19, -1, position: ScrollToPosition.End, false);
				await Task.Delay(200);
				Assert.True(data.Count == 30);
			});
		}

		[Theory(DisplayName = "Grid CollectionView Scrolled reports source item indexes after containers are recycled")]
		[InlineData(ItemsLayoutOrientation.Vertical)]
		[InlineData(ItemsLayoutOrientation.Horizontal)]
		public async Task GridScrolledReportsSourceIndexesAfterRecycling(ItemsLayoutOrientation orientation)
		{
			SetupBuilder();

			const int itemCount = 1000;
			var collectionView = CreateGridThresholdCollectionView(orientation, Enumerable.Range(0, itemCount).Select(i => $"Item {i}").ToList());

			ItemsViewScrolledEventArgs lastScrolledArgs = null;
			collectionView.Scrolled += (_, args) => lastScrolledArgs = args;

			await CreateHandlerAndAddToWindow<CollectionViewHandler>(collectionView, async handler =>
			{
				Assert.IsType<UI.Xaml.Controls.ItemsWrapGrid>(handler.PlatformView.ItemsPanelRoot);

				// Only part of the source stays realized at the end of a long virtualized list,
				// so positions among realized containers differ from source indexes.
				collectionView.ScrollTo(itemCount - 1, position: ScrollToPosition.End, animate: false);
				await AssertEventually(() => lastScrolledArgs?.LastVisibleItemIndex == itemCount - 1,
					timeout: 5000,
					message: $"Expected LastVisibleItemIndex {itemCount - 1}, got {lastScrolledArgs?.LastVisibleItemIndex}");

				Assert.InRange(lastScrolledArgs.FirstVisibleItemIndex, itemCount - 40, itemCount - 1);
				Assert.InRange(lastScrolledArgs.CenterItemIndex, lastScrolledArgs.FirstVisibleItemIndex, lastScrolledArgs.LastVisibleItemIndex);

				const int middleIndex = itemCount / 2;
				collectionView.ScrollTo(middleIndex, position: ScrollToPosition.Start, animate: false);
				await AssertEventually(() => lastScrolledArgs?.FirstVisibleItemIndex == middleIndex,
					timeout: 5000,
					message: $"Expected FirstVisibleItemIndex {middleIndex}, got {lastScrolledArgs?.FirstVisibleItemIndex}");

				Assert.InRange(lastScrolledArgs.LastVisibleItemIndex, middleIndex + 1, middleIndex + 40);
				Assert.InRange(lastScrolledArgs.CenterItemIndex, lastScrolledArgs.FirstVisibleItemIndex, lastScrolledArgs.LastVisibleItemIndex);
			});
		}

		[Fact(DisplayName = "Grid CollectionView raises RemainingItemsThresholdReached for every loaded page")]
		public async Task GridRemainingItemsThresholdReachedFiresForEveryPage()
		{
			SetupBuilder();

			const int pageSize = 40;
			const int maxItems = pageSize * 5;
			var data = new ObservableCollection<string>();
			void AddPage()
			{
				int start = data.Count;
				for (int i = start; i < start + pageSize; i++)
				{
					data.Add($"Item {i}");
				}
			}
			AddPage();

			var collectionView = CreateGridThresholdCollectionView(ItemsLayoutOrientation.Vertical, data);
			collectionView.RemainingItemsThreshold = 5;

			// Scrolled can fire repeatedly at the end; load each page only once.
			int lastLoadedCount = -1;
			collectionView.RemainingItemsThresholdReached += (_, _) =>
			{
				if (data.Count == lastLoadedCount || data.Count >= maxItems)
				{
					return;
				}

				lastLoadedCount = data.Count;
				AddPage();
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler>(collectionView, async handler =>
			{
				for (int expectedCount = pageSize * 2; expectedCount <= maxItems; expectedCount += pageSize)
				{
					collectionView.ScrollTo(data.Count - 1, position: ScrollToPosition.End, animate: false);
					await AssertEventually(() => data.Count == expectedCount,
						timeout: 5000,
						message: $"Expected {expectedCount} items after reaching the end, got {data.Count}");
				}
			});
		}

		[Theory(DisplayName = "Grid scrolling reports source indexes and reaches the remaining-items threshold after recycling")]
		[InlineData(ItemsLayoutOrientation.Vertical)]
		[InlineData(ItemsLayoutOrientation.Horizontal)]
		public async Task GridScrollReportsSourceIndexesAndRaisesThresholdAfterRecycling(ItemsLayoutOrientation orientation)
		{
			SetupBuilder();

			const int itemCount = 1000;
			const int threshold = 5;
			var collectionView = CreateGridThresholdCollectionView(
				orientation,
				Enumerable.Range(0, itemCount).Select(index => $"Item {index}").ToList());
			collectionView.RemainingItemsThreshold = threshold;

			UI.Xaml.Controls.ItemsWrapGrid panel = null;
			var requestedIndex = itemCount / 2;
			int scrolledFirstVisibleItemIndex = -1;
			int scrolledLastVisibleItemIndex = -1;
			int panelFirstVisibleIndex = -1;
			int panelLastVisibleIndex = -1;
			int thresholdReachedCount = 0;

			collectionView.Scrolled += (_, args) =>
			{
				if (panel is null || panel.LastVisibleIndex < requestedIndex)
				{
					return;
				}

				scrolledFirstVisibleItemIndex = args.FirstVisibleItemIndex;
				scrolledLastVisibleItemIndex = args.LastVisibleItemIndex;
				panelFirstVisibleIndex = panel.FirstVisibleIndex;
				panelLastVisibleIndex = panel.LastVisibleIndex;
			};
			collectionView.RemainingItemsThresholdReached += (_, _) => thresholdReachedCount++;

			await CreateHandlerAndAddToWindow<CollectionViewHandler>(collectionView, async handler =>
			{
				var control = handler.PlatformView;
				panel = Assert.IsType<UI.Xaml.Controls.ItemsWrapGrid>(control.ItemsPanelRoot);
				var scrollViewer = control.GetFirstDescendant<UI.Xaml.Controls.ScrollViewer>();
				Assert.NotNull(scrollViewer);
				await AssertEventually(() => scrollViewer.ViewportWidth > 0 && scrollViewer.ViewportHeight > 0);

				collectionView.ScrollTo(requestedIndex, position: ScrollToPosition.Start, animate: false);
				await AssertEventually(
					() => panelFirstVisibleIndex >= requestedIndex / 2 && panelLastVisibleIndex >= requestedIndex,
					timeout: 5000,
					message: "The grid did not scroll to the middle of the source.");

				Assert.Equal(panelFirstVisibleIndex, scrolledFirstVisibleItemIndex);
				Assert.Equal(panelLastVisibleIndex, scrolledLastVisibleItemIndex);
				Assert.Equal(0, thresholdReachedCount);

				requestedIndex = itemCount - 1;
				scrolledFirstVisibleItemIndex = -1;
				scrolledLastVisibleItemIndex = -1;
				panelFirstVisibleIndex = -1;
				panelLastVisibleIndex = -1;

				collectionView.ScrollTo(requestedIndex, position: ScrollToPosition.End, animate: false);
				await AssertEventually(
					() => panelLastVisibleIndex == itemCount - 1 && thresholdReachedCount > 0,
					timeout: 5000,
					message: "Scrolling to the last item should reach RemainingItemsThreshold.");

				Assert.Equal(panelFirstVisibleIndex, scrolledFirstVisibleItemIndex);
				Assert.Equal(itemCount - 1, scrolledLastVisibleItemIndex);
			});
		}

		static CollectionView CreateGridThresholdCollectionView(ItemsLayoutOrientation orientation, System.Collections.IEnumerable itemsSource) =>
			new()
			{
				HeightRequest = 300,
				WidthRequest = 300,
				ItemsLayout = new GridItemsLayout(2, orientation),
				ItemsSource = itemsSource,
				ItemTemplate = new Controls.DataTemplate(() =>
				{
					var label = new Label { HeightRequest = 50, WidthRequest = 100 };
					label.SetBinding(Label.TextProperty, ".");
					return label;
				})
			};

		[Fact]
		public async Task VerifyGroupCollectionDoesntLeak()
		{
			var groupHeaderTemplate = new Controls.DataTemplate(() =>
			{
				var label = new Label();
				label.SetBinding(Label.TextProperty, new Binding("Name"));
				return label;
			});
			var footerTemplate = new Controls.DataTemplate(() =>
			{
				var label = new Label();
				label.SetBinding(Label.TextProperty, new Binding("Count"));
				return label;
			});
			var itemTemplate = new Controls.DataTemplate(() =>
			{
				var label = new Label();
				label.SetBinding(Label.TextProperty, new Binding("Name"));
				return label;
			});

			WeakReference reference;
			var itemSource = new ObservableCollection<string>() { "Hello", "World" };
			{
				var collection = new GroupedItemTemplateCollection(itemSource,
					itemTemplate, groupHeaderTemplate, footerTemplate, null);

				reference = new WeakReference(collection);
				collection.Dispose();
			}

			await Task.Yield();
			GC.Collect();
			GC.WaitForPendingFinalizers();

			Assert.False(reference.IsAlive, "Subscriber should not be alive!");
		}

		[Fact]
		public async Task CollectionViewContentHeightChanged()
		{
			// Tests that when a control's HeightRequest is changed, the control is rendered using the new value https://github.com/dotnet/maui/issues/18078

			SetupBuilder();

			var collectionView = new CollectionView
			{
				ItemTemplate = new Controls.DataTemplate(() =>
				{
					var label = new Label { WidthRequest = 450 };
					label.SetBinding(Label.TextProperty, new Binding("."));
					return label;
				}),
				ItemsSource = new ObservableCollection<string>()
				{
					"Item 1",
				}
			};

			var layout = new Grid
			{
				collectionView
			};

			var frame = collectionView.Frame;

			await CreateHandlerAndAddToWindow<LayoutHandler>(layout, async handler =>
			{
				await WaitForUIUpdate(frame, collectionView);
				frame = collectionView.Frame;

				var labels = collectionView.LogicalChildrenInternal;
				var originalHeight = ((Label)labels[0]).Height;
				var expectedHeight = originalHeight + 10;

				((Label)labels[0]).HeightRequest = expectedHeight;

				await WaitForUIUpdate(frame, collectionView);

				var finalHeight = ((Label)labels[0]).Height;

				// The first label's height should be smaller than the second one since the text won't wrap
				Assert.Equal(expectedHeight, finalHeight);
			});
		}

		Rect GetCollectionViewCellBounds(IView cellContent)
		{
			if (!cellContent.ToPlatform().IsLoaded())
			{
				throw new System.Exception("The cell is not in the visual tree");
			}

			return cellContent.ToPlatform().GetParentOfType<ItemContentControl>().GetBoundingBox();
		}

		[Fact(DisplayName = "CollectionView2 restores focus to CollectionView")]
		public async Task CollectionView2RestoresFocusToCollectionView()
		{
			SetupBuilderCollectionView2();

			var data = new ObservableCollection<string>
			{
			"Item 1", "Item 2", "Item 3", "Item 4", "Item 5"
			};

			var collectionView = new CollectionView
			{
				ItemTemplate = new Controls.DataTemplate(() => new Label()),
				SelectionMode = SelectionMode.None,
				ItemsSource = data
			};

			var button = new Button { Text = "After" };
			var layout = new VerticalStackLayout { collectionView, button };

			await CreateHandlerAndAddToWindow<LayoutHandler>(layout, async handler =>
			{
				var mauiItemsView = (MauiItemsView)collectionView.Handler.PlatformView;

				await AssertEventually(
					() => mauiItemsView.IsTabStop,
					timeout: 5000);

				mauiItemsView.Focus(FocusState.Keyboard);
				await Task.Delay(100);

				button.ToPlatform().Focus(FocusState.Keyboard);
				await Task.Delay(100);

				mauiItemsView.Focus(FocusState.Keyboard);

				await AssertEventually(() =>
				{
					var focused =
						UI.Xaml.Input.FocusManager.GetFocusedElement(mauiItemsView.XamlRoot);

					return object.ReferenceEquals(focused, mauiItemsView);
				},
				timeout: 3000,
				message: "Focus was not restored to CollectionView");

				var finalFocused =
					UI.Xaml.Input.FocusManager.GetFocusedElement(mauiItemsView.XamlRoot);

				Assert.Same(mauiItemsView, finalFocused);
			});
		}

		[Fact(DisplayName = "CollectionView2 receives focus on first keyboard entry")]
		public async Task CollectionView2ReceivesFocusOnFirstKeyboardEntry()
		{
			SetupBuilderCollectionView2();

			var data = new ObservableCollection<string>
			{
			"Item 1", "Item 2", "Item 3", "Item 4", "Item 5"
			};

			var collectionView = new CollectionView
			{
				ItemTemplate = new Controls.DataTemplate(() => new Label()),
				SelectionMode = SelectionMode.Single,
				ItemsSource = data,
				SelectedItem = data[3]
			};

			var button = new Button { Text = "Before" };
			var layout = new VerticalStackLayout { button, collectionView };

			await CreateHandlerAndAddToWindow<LayoutHandler>(layout, async handler =>
			{
				var mauiItemsView = (MauiItemsView)collectionView.Handler.PlatformView;

				await AssertEventually(
					() => mauiItemsView.IsTabStop,
					timeout: 5000);

				button.ToPlatform().Focus(FocusState.Keyboard);
				await Task.Delay(100);

				mauiItemsView.Focus(FocusState.Keyboard);

				await AssertEventually(() =>
				{
					var focused =
						UI.Xaml.Input.FocusManager.GetFocusedElement(mauiItemsView.XamlRoot);

					return object.ReferenceEquals(focused, mauiItemsView);
				},
				timeout: 3000,
				message: "CollectionView did not receive keyboard focus");

				var finalFocused =
					UI.Xaml.Input.FocusManager.GetFocusedElement(mauiItemsView.XamlRoot);

				Assert.Same(mauiItemsView, finalFocused);
			});
		}

		[Theory(DisplayName = "CollectionView2 does not take focus back when its items change right after focus leaves")]
		[InlineData("ClearSource")]
		[InlineData("ReplaceSource")]
		[InlineData("ReplaceTemplate")]
		[InlineData("Reset")]
		public async Task CollectionView2DoesNotTakeFocusBackWhenItemsChange(string change)
		{
			SetupBuilderCollectionView2();

			var data = new ResettableCollection { "Item 1", "Item 2", "Item 3" };

			var collectionView = new CollectionView
			{
				ItemTemplate = new Controls.DataTemplate(() => new Label()),
				SelectionMode = SelectionMode.Single,
				ItemsSource = data
			};

			var button = new Button { Text = "Before" };
			var layout = new VerticalStackLayout { button, collectionView };

			await CreateHandlerAndAddToWindow<LayoutHandler>(layout, async handler =>
			{
				var mauiItemsView = (MauiItemsView)collectionView.Handler.PlatformView;
				var platformButton = button.ToPlatform();

				await AssertEventually(
					() => mauiItemsView.IsTabStop && mauiItemsView.ItemsRepeaterControl?.TryGetElement(0) is not null,
					timeout: 5000);

				var container = (UI.Xaml.Controls.ItemContainer)mauiItemsView.ItemsRepeaterControl.TryGetElement(0);
				var gotFocus = false;
				container.GotFocus += (_, _) => gotFocus = true;
				container.Focus(FocusState.Keyboard);
				await AssertEventually(() => gotFocus, message: "The item did not receive focus");

				// Change the items in the same turn, before WinUI raises LostFocus for the item.
				platformButton.Focus(FocusState.Keyboard);
				switch (change)
				{
					case "ClearSource":
						collectionView.ItemsSource = null;
						break;
					case "ReplaceSource":
						collectionView.ItemsSource = new ObservableCollection<string> { "Item A", "Item B", "Item C" };
						break;
					case "ReplaceTemplate":
						collectionView.ItemTemplate = new Controls.DataTemplate(() => new Label());
						break;
					case "Reset":
						data.Reset();
						break;
				}

				// Give a queued focus request the chance to run.
				await Task.Delay(200);

				Assert.Same(platformButton, UI.Xaml.Input.FocusManager.GetFocusedElement(mauiItemsView.XamlRoot));
			});
		}

		[Theory(DisplayName = "CollectionView2 can receive focus again after its items changed while it had focus")]
		[InlineData("ReplaceSource", true)]
		[InlineData("ReplaceSource", false)]
		[InlineData("ReplaceTemplate", true)]
		[InlineData("ReplaceTemplate", false)]
		[InlineData("Reset", true)]
		[InlineData("Reset", false)]
		public async Task CollectionView2CanReceiveFocusAgainAfterItemsChange(string change, bool leaveFirst)
		{
			SetupBuilderCollectionView2();

			var data = new ResettableCollection { "Item 1", "Item 2", "Item 3" };

			var collectionView = new CollectionView
			{
				ItemTemplate = new Controls.DataTemplate(() => new Label()),
				SelectionMode = SelectionMode.Single,
				ItemsSource = data
			};

			var button = new Button { Text = "Before" };
			var layout = new VerticalStackLayout { button, collectionView };

			await CreateHandlerAndAddToWindow<LayoutHandler>(layout, async handler =>
			{
				var mauiItemsView = (MauiItemsView)collectionView.Handler.PlatformView;
				var platformButton = button.ToPlatform();

				UI.Xaml.Controls.ItemContainer FirstContainer() =>
					mauiItemsView.ItemsRepeaterControl?.TryGetElement(0) as UI.Xaml.Controls.ItemContainer;
				bool HasFocus(object element) =>
					ReferenceEquals(element, UI.Xaml.Input.FocusManager.GetFocusedElement(mauiItemsView.XamlRoot));

				await AssertEventually(() => mauiItemsView.IsTabStop && FirstContainer() is not null, timeout: 5000);

				FirstContainer().Focus(FocusState.Keyboard);
				await AssertEventually(() => HasFocus(FirstContainer()), message: "The item did not receive focus");
				await Task.Delay(100);

				if (leaveFirst)
				{
					platformButton.Focus(FocusState.Keyboard);
				}

				switch (change)
				{
					case "ReplaceSource":
						collectionView.ItemsSource = new ObservableCollection<string> { "Item A", "Item B", "Item C" };
						break;
					case "ReplaceTemplate":
						collectionView.ItemTemplate = new Controls.DataTemplate(() => new Label());
						break;
					case "Reset":
						data.Reset();
						break;
				}

				await Task.Delay(200);
				platformButton.Focus(FocusState.Keyboard);
				await Task.Delay(100);
				Assert.True(HasFocus(platformButton));

				await AssertEventually(() => FirstContainer() is { IsLoaded: true }, message: "The items were not realized again");
				// The list may pass focus on to the item that had it last.
				FirstContainer().Focus(FocusState.Keyboard);
				await AssertEventually(() => HasFocusWithin(mauiItemsView), message: "The list did not receive focus again");
			});
		}

		[Fact(DisplayName = "CollectionView2 can be entered with the keyboard right after its items changed")]
		public async Task CollectionView2CanBeEnteredRightAfterItemsChange()
		{
			SetupBuilderCollectionView2();

			var collectionView = new CollectionView
			{
				ItemTemplate = new Controls.DataTemplate(() => new Label()),
				SelectionMode = SelectionMode.Single,
				ItemsSource = new ObservableCollection<string> { "Item 1", "Item 2", "Item 3" }
			};

			var button = new Button { Text = "Before" };
			var layout = new VerticalStackLayout { button, collectionView };

			await CreateHandlerAndAddToWindow<LayoutHandler>(layout, async handler =>
			{
				var mauiItemsView = (MauiItemsView)collectionView.Handler.PlatformView;

				UI.Xaml.Controls.ItemContainer FirstContainer() =>
					mauiItemsView.ItemsRepeaterControl?.TryGetElement(0) as UI.Xaml.Controls.ItemContainer;

				await AssertEventually(() => mauiItemsView.IsTabStop && FirstContainer() is not null, timeout: 5000);

				FirstContainer().Focus(FocusState.Keyboard);
				await AssertEventually(() => HasFocusWithin(mauiItemsView), message: "The item did not receive focus");
				await Task.Delay(100);

				// LostFocus is raised asynchronously, so the list has not seen it yet when the user moves focus back.
				button.ToPlatform().Focus(FocusState.Keyboard);
				collectionView.ItemsSource = new ObservableCollection<string> { "Item A", "Item B", "Item C" };
				Assert.False(HasFocusWithin(mauiItemsView));

				UI.Xaml.Input.FocusManager.TryMoveFocus(
					UI.Xaml.Input.FocusNavigationDirection.Down,
					new UI.Xaml.Input.FindNextElementOptions { SearchRoot = layout.ToPlatform() });

				await AssertEventually(() => HasFocusWithin(mauiItemsView), message: "The user could not move focus into the list");
			});
		}

		[Fact(DisplayName = "CollectionView2 header can receive programmatic focus immediately after a row is removed")]
		public async Task CollectionView2HeaderCanReceiveProgrammaticFocusAfterRemovingFocusedRow()
		{
			SetupBuilderCollectionView2();

			const int focusedRowIndex = 1;
			var data = new ObservableCollection<string> { "Item 1", "Item 2" };
			var header = new Button { Text = "Header" };
			var collectionView = new CollectionView
			{
				Header = header,
				ItemTemplate = new Controls.DataTemplate(() => new Label { HeightRequest = 40 }),
				SelectionMode = SelectionMode.Single,
				ItemsSource = data
			};

			var sibling = new Button { Text = "Before" };
			var layout = new VerticalStackLayout { sibling, collectionView };

			await CreateHandlerAndAddToWindow<LayoutHandler>(layout, async handler =>
			{
				var itemsView = (MauiItemsView)collectionView.Handler.PlatformView;

				await AssertEventually(() => itemsView.IsTabStop &&
					header.Handler?.PlatformView is FrameworkElement { IsLoaded: true } &&
					itemsView.ItemsRepeaterControl?.TryGetElement(focusedRowIndex) is UI.Xaml.Controls.ItemContainer { IsLoaded: true });

				var repeater = itemsView.ItemsRepeaterControl;
				var row = (UI.Xaml.Controls.ItemContainer)repeater.TryGetElement(focusedRowIndex);
				var platformHeader = header.ToPlatform();
				var platformSibling = sibling.ToPlatform();
				object FocusedElement() => UI.Xaml.Input.FocusManager.GetFocusedElement(itemsView.XamlRoot);

				platformSibling.Focus(FocusState.Keyboard);
				Assert.Same(platformSibling, FocusedElement());

				var gotRowFocus = false;
				void OnGotFocus(object sender, RoutedEventArgs args) => gotRowFocus |= ReferenceEquals(row, FocusedElement());

				itemsView.GotFocus += OnGotFocus;
				try
				{
					row.Focus(FocusState.Keyboard);
					await AssertEventually(() => gotRowFocus);
				}
				finally
				{
					itemsView.GotFocus -= OnGotFocus;
				}

				// Do not yield: the row's LostFocus is still pending when the header requests focus.
				Assert.True(platformSibling.Focus(FocusState.Keyboard));
				Assert.Same(platformSibling, FocusedElement());
				data.RemoveAt(focusedRowIndex);
				Assert.Equal(-1, repeater.GetElementIndex(row));
				Assert.Same(platformSibling, FocusedElement());

				Assert.True(platformHeader.Focus(FocusState.Programmatic));
				Assert.Same(platformHeader, FocusedElement());
			});
		}

		static bool HasFocusWithin(FrameworkElement element)
		{
			var current = UI.Xaml.Input.FocusManager.GetFocusedElement(element.XamlRoot) as DependencyObject;
			while (current is not null && !ReferenceEquals(current, element))
			{
				current = UI.Xaml.Media.VisualTreeHelper.GetParent(current);
			}

			return current is not null;
		}

		class ResettableCollection : ObservableCollection<string>
		{
			public void Reset() => OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
		}

		class Subscriber
		{
			public void OnCollectionChanged(object sender, NotifyCollectionChangedEventArgs e) { }
		}

		private interface IItem { }

		private class AnimalGroup : ObservableCollection<IItem>, IItem
		{
			internal string Name { get; }

			internal AnimalGroup(string name, ObservableCollection<IItem> animals) : base(animals)
			{
				Name = name;
			}
		}

		private class Animal : IItem
		{
			internal string Name { get; }
			internal string Location { get; }

			internal Animal(string name, string location)
			{
				Name = name;
				Location = location;
			}
		}

		[Fact(DisplayName = "Replacing ItemsSource Releases Old Item Content")]
		public async Task ReplacingItemsSourceReleasesOldItemContent()
		{
			SetupBuilder();

			// https://github.com/dotnet/maui/issues/40193
			var items = new[] { "First", "Second", "Third" };
			var rows = new List<Grid>();

			var collectionView = new CollectionView
			{
				WidthRequest = 400,
				HeightRequest = 400,
				ItemsSource = new ObservableCollection<string>(items),
				ItemTemplate = new Controls.DataTemplate(() =>
				{
					var label = new Label { Shadow = CreateShadow() };
					label.SetBinding(Label.TextProperty, ".");
					var row = new Grid { HeightRequest = 80, Shadow = CreateShadow(), Children = { label } };
					rows.Add(row);
					return row;
				})
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler>(collectionView, async handler =>
			{
				for (int i = 0; i < 2; i++)
				{
					await AssertEventually(() => rows.Count(IsRealized) == items.Length);
					var oldRows = rows.Where(IsRealized).ToArray();
					var oldContents = oldRows.Select(row =>
					{
						var wrapper = Assert.IsType<WrapperView>(Assert.IsAssignableFrom<IViewHandler>(row.Handler).ContainerView);
						var container = wrapper.GetParentOfType<ItemContentControl>();
						Assert.NotNull(container);
						Assert.Same(wrapper, container.Content);
						return (wrapper, container);
					}).ToArray();

					var sorted = i % 2 == 0 ? items.Reverse().ToArray() : items;
					collectionView.ItemsSource = new ObservableCollection<string>(sorted);
					foreach (var (wrapper, container) in oldContents)
						Assert.NotSame(wrapper, container.Content);

					await AssertEventually(() => rows.Except(oldRows).Count(IsRealized) == items.Length);

					foreach (var row in oldRows)
					{
						Assert.Null(row.Handler);
						Assert.DoesNotContain(row, collectionView.LogicalChildrenInternal);
					}
				}
			});

			static bool IsRealized(Grid row) =>
				row.Handler?.PlatformView is FrameworkElement { IsLoaded: true, ActualHeight: > 0 };

			static Shadow CreateShadow() => new Shadow
			{
				Brush = new SolidColorBrush(Colors.Black),
				Offset = new Point(2, 2),
				Radius = 4,
				Opacity = 0.5f
			};
		}

		[Fact]
		public async Task LegacyCollectionHeaderAndFooterSurviveGroupFooterTemplateChange()
		{
			SetupBuilder();

			var collectionView = new CollectionView
			{
				WidthRequest = 400,
				HeightRequest = 400,
				Header = new object(),
				HeaderTemplate = new Controls.DataTemplate(() => new Label { Text = "Collection header" }),
				Footer = new object(),
				FooterTemplate = new Controls.DataTemplate(() => new Label { Text = "Collection footer" }),
				IsGrouped = true,
				ItemsSource = new[] { new[] { "Item" } },
				ItemTemplate = new Controls.DataTemplate(() => new Label { Text = "Item" }),
				GroupFooterTemplate = new Controls.DataTemplate(() => new Label { Text = "Group footer" }),
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler>(collectionView, async handler =>
			{
				bool HasText(string text) => handler.PlatformView.GetChildren<UI.Xaml.Controls.TextBlock>()
					.Any(label => label.Text == text && label.IsLoaded);

				await AssertEventually(() => HasText("Collection header") && HasText("Collection footer") &&
					HasText("Group footer"));

				var labels = collectionView.LogicalChildrenInternal.OfType<Label>();
				var header = Assert.Single(labels, label => label.Text == "Collection header");
				var footer = Assert.Single(labels, label => label.Text == "Collection footer");
				var headerHandler = header.Handler;
				var footerHandler = footer.Handler;
				Assert.NotNull(headerHandler);
				Assert.NotNull(footerHandler);

				collectionView.GroupFooterTemplate = new Controls.DataTemplate(() => new Label { Text = "Updated group footer" });

				await AssertEventually(() => HasText("Updated group footer") && HasText("Collection header") &&
					HasText("Collection footer"));
				Assert.Same(headerHandler, header.Handler);
				Assert.Same(footerHandler, footer.Handler);
				Assert.Contains(header, collectionView.LogicalChildrenInternal);
				Assert.Contains(footer, collectionView.LogicalChildrenInternal);
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task CollectionView2AnimatedScrollToItemAfterAppendOverridesKeepItemsInView(bool queueAutomaticScroll)
		{
			SetupBuilderCollectionView2();

			var items = new ObservableCollection<string>(Enumerable.Range(0, 30).Select(i => $"Item {i}"));

			// Matches the report: default KeepItemsInView and no ItemTemplate.
			var collectionView = new CollectionView
			{
				ItemsSource = items,
				HeightRequest = 200
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
			{
				await AssertEventually(() => handler.PlatformView.IsLoaded);
				var scrollViewer = handler.PlatformView.GetFirstDescendant<UI.Xaml.Controls.ScrollViewer>()!;

				for (int i = 0; i < 3; i++)
				{
					var item = $"Added {i}";
					await ScrollAndWaitForSettle(handler.PlatformView, scrollViewer, () =>
					{
						items.Add(item);
						if (queueAutomaticScroll)
							ForceCollectionLayout(handler.PlatformView);
						collectionView.ScrollTo(item, position: ScrollToPosition.End, animate: true);
					});

					Assert.True(scrollViewer.ScrollableHeight > 0 && scrollViewer.VerticalOffset >= scrollViewer.ScrollableHeight - 1,
						$"Attempt {i}: expected the end, but offset was {scrollViewer.VerticalOffset} of {scrollViewer.ScrollableHeight}.");
				}

				// Without an explicit ScrollTo, KeepItemsInView still returns to the first item.
				items.Add("Not scrolled");
				await AssertEventually(() => scrollViewer.VerticalOffset < 1);
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task CollectionView2AnimatedScrollToNonLastItemAfterAppendOverridesKeepLastItemInView(bool queueAutomaticScroll)
		{
			SetupBuilderCollectionView2();

			var items = new ObservableCollection<string>(Enumerable.Range(0, 30).Select(i => $"Item {i}"));
			var collectionView = new CollectionView
			{
				ItemsSource = items,
				ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepLastItemInView,
				HeightRequest = 200
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
			{
				await AssertEventually(() => handler.PlatformView.IsLoaded);
				var scrollViewer = handler.PlatformView.GetFirstDescendant<UI.Xaml.Controls.ScrollViewer>()!;
				var repeater = handler.PlatformView.GetFirstDescendant<UI.Xaml.Controls.ItemsRepeater>()!;

				// Targeting a non-last item distinguishes the explicit scroll from KeepLastItemInView.
				foreach (var targetIndex in new[] { 5, 10, 15 })
				{
					await ScrollAndWaitForSettle(handler.PlatformView, scrollViewer, () =>
					{
						items.Add($"Added before {targetIndex}");
						if (queueAutomaticScroll)
							ForceCollectionLayout(handler.PlatformView);
						collectionView.ScrollTo(items[targetIndex], position: ScrollToPosition.Start, animate: true);
					});

					Assert.True(scrollViewer.VerticalOffset < scrollViewer.ScrollableHeight - 1,
						$"Target {targetIndex}: KeepLastItemInView overrode ScrollTo (offset {scrollViewer.VerticalOffset} of {scrollViewer.ScrollableHeight}).");
					var target = repeater.TryGetElement(targetIndex);
					Assert.NotNull(target);
					var top = target.TransformToVisual(scrollViewer).TransformPoint(new global::Windows.Foundation.Point()).Y;
					Assert.True(Math.Abs(top) <= 1, $"Target {targetIndex}: expected it at the top, but it was at {top}.");
				}
			});
		}

		[Fact]
		public async Task CollectionView2CanceledKeepLastItemInViewDoesNotConsumeNewerScroll()
		{
			SetupBuilderCollectionView2();

			var items = new ObservableCollection<string>(Enumerable.Range(0, 30).Select(i => $"Item {i}"));
			var collectionView = new CollectionView
			{
				ItemsSource = items,
				ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepLastItemInView,
				HeightRequest = 200
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
			{
				var platformView = handler.PlatformView;
				await AssertEventually(() => platformView.IsLoaded);
				await WaitForUIQueueIdle(platformView);
				var pendingIndex = typeof(ItemsViewHandler2<ReorderableItemsView>)
					.GetField("_pendingScrollToIndex", BindingFlags.Instance | BindingFlags.NonPublic);
				Assert.NotNull(pendingIndex);

				var indexAfterCanceledScroll = new TaskCompletionSource<object>(TaskCreationOptions.RunContinuationsAsynchronously);
				var indexAfterNewerScroll = new TaskCompletionSource<object>(TaskCreationOptions.RunContinuationsAsynchronously);
				var dispatcher = collectionView.Dispatcher;
				items.Add("Canceled target");
				ForceCollectionLayout(platformView);
				Assert.Equal(items.Count - 1, Assert.IsType<int>(pendingIndex.GetValue(handler)));
				collectionView.ScrollTo(15, position: ScrollToPosition.Start, animate: false);
				Assert.Equal(-1, Assert.IsType<int>(pendingIndex.GetValue(handler)));

				// Observe which dispatcher callback consumes the target, independent of WinUI's final scroll offset.
				Assert.True(dispatcher.Dispatch(() => indexAfterCanceledScroll.SetResult(pendingIndex.GetValue(handler))));

				items.Add("New target");
				ForceCollectionLayout(platformView);
				Assert.Equal(items.Count - 1, Assert.IsType<int>(pendingIndex.GetValue(handler)));
				Assert.True(dispatcher.Dispatch(() => indexAfterNewerScroll.SetResult(pendingIndex.GetValue(handler))));

				Assert.Equal(items.Count - 1,
					Assert.IsType<int>(await indexAfterCanceledScroll.Task.WaitAsync(TimeSpan.FromSeconds(5))));
				Assert.Equal(-1,
					Assert.IsType<int>(await indexAfterNewerScroll.Task.WaitAsync(TimeSpan.FromSeconds(5))));
			});
		}

		[Theory]
		[InlineData(ItemsUpdatingScrollMode.KeepItemsInView)]
		[InlineData(ItemsUpdatingScrollMode.KeepLastItemInView)]
		public async Task CollectionView2ScrollToFromEarlierLayoutUpdatedOverridesItemsUpdatingScrollMode(ItemsUpdatingScrollMode mode)
		{
			SetupBuilderCollectionView2();

			var items = new ObservableCollection<string>(Enumerable.Range(0, 30).Select(i => $"Item {i}"));
			var collectionView = new CollectionView
			{
				ItemsSource = items,
				ItemsUpdatingScrollMode = mode,
				HeightRequest = 200
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
			{
				await AssertEventually(() => handler.PlatformView.IsLoaded);
				var scrollViewer = handler.PlatformView.GetFirstDescendant<UI.Xaml.Controls.ScrollViewer>()!;
				var repeater = handler.PlatformView.GetFirstDescendant<UI.Xaml.Controls.ItemsRepeater>()!;
				const int targetIndex = 15;

				// Subscribed before the add, so this runs before the handler's own LayoutUpdated callback
				// has a chance to queue an automatic scroll.
				void OnLayoutUpdated(object sender, object e)
				{
					handler.PlatformView.LayoutUpdated -= OnLayoutUpdated;
					collectionView.ScrollTo(targetIndex, position: ScrollToPosition.Start, animate: false);
				}

				await ScrollAndWaitForSettle(handler.PlatformView, scrollViewer, () =>
				{
					handler.PlatformView.LayoutUpdated += OnLayoutUpdated;
					items.Add("Added");
				});

				var target = repeater.TryGetElement(targetIndex);
				Assert.NotNull(target);
				var top = target.TransformToVisual(scrollViewer).TransformPoint(new global::Windows.Foundation.Point()).Y;
				Assert.True(Math.Abs(top) <= 1, $"Expected item {targetIndex} at the top, but it was at {top}.");
			});
		}

		static void ForceCollectionLayout(FrameworkElement platformView)
		{
			bool layoutUpdated = false;
			void OnLayoutUpdated(object sender, object args) => layoutUpdated = true;

			platformView.LayoutUpdated += OnLayoutUpdated;
			try
			{
				platformView.InvalidateMeasure();
				platformView.UpdateLayout();
			}
			finally
			{
				platformView.LayoutUpdated -= OnLayoutUpdated;
			}

			Assert.True(layoutUpdated, "Expected a synchronous layout pass before calling ScrollTo or yielding to the dispatcher.");
		}

		// Runs the action, then waits until a scroll has completed and a full UI-queue and layout pass
		// starts no further scroll, so a later automatic scroll cannot go unnoticed.
		static async Task ScrollAndWaitForSettle(UI.Xaml.FrameworkElement platformView, UI.Xaml.Controls.ScrollViewer scrollViewer, Action action)
		{
			int viewChanges = 0;
			bool scrolled = false;
			void OnViewChanged(object sender, UI.Xaml.Controls.ScrollViewerViewChangedEventArgs e)
			{
				viewChanges++;
				scrolled = !e.IsIntermediate;
			}

			scrollViewer.ViewChanged += OnViewChanged;
			try
			{
				action();
				for (int i = 0; i < 100; i++)
				{
					var before = viewChanges;
					await WaitForUIQueueIdle(platformView);
					platformView.UpdateLayout();
					await WaitForUIQueueIdle(platformView);
					if (scrolled && viewChanges == before)
					{
						return;
					}

					await Task.Delay(50);
				}

				Assert.Fail($"Scrolling did not settle (offset {scrollViewer.VerticalOffset} of {scrollViewer.ScrollableHeight}).");
			}
			finally
			{
				scrollViewer.ViewChanged -= OnViewChanged;
			}
		}

		static Task WaitForUIQueueIdle(UI.Xaml.FrameworkElement element)
		{
			var idle = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			if (!element.DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () => idle.TrySetResult()))
			{
				throw new InvalidOperationException("Unable to queue work on the UI thread.");
			}

			return idle.Task.WaitAsync(TimeSpan.FromSeconds(5));
		}

		[Fact]
		public async Task MakeVisibleForAlreadyVisibleItemCompletesWithoutScrolling()
		{
			SetupBuilder();

			var collectionView = new CollectionView
			{
				HeightRequest = 200,
				WidthRequest = 200,
				ItemsSource = Enumerable.Range(0, 10).ToArray(),
				ItemTemplate = new Controls.DataTemplate(() => new Label { HeightRequest = 40 })
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler>(collectionView, async handler =>
			{
				var list = handler.PlatformView;
				var scrollViewer = list.GetFirstDescendant<UI.Xaml.Controls.ScrollViewer>();
				Assert.NotNull(scrollViewer);
				await AssertEventually(() =>
				{
					if (!list.IsLoaded || list.ContainerFromIndex(1) is not FrameworkElement { IsLoaded: true } container ||
						scrollViewer.Content is not UIElement content)
						return false;

					var top = container.TransformToVisual(content).TransformPoint(default).Y;
					return container.DesiredSize.Height > 0 && top > scrollViewer.VerticalOffset &&
						top + container.DesiredSize.Height < scrollViewer.VerticalOffset + scrollViewer.ViewportHeight;
				}, timeout: 5000, message: "The target must be realized and fully visible before scrolling.");

				var target = Assert.IsAssignableFrom<FrameworkElement>(list.ContainerFromIndex(1));
				var item = list.ItemFromContainer(target);
				Assert.NotNull(list.ContainerFromItem(item));
				var offset = scrollViewer.VerticalOffset;
				for (int i = 0; i < 2; i++)
				{
					var scroll = ScrollHelpers.AnimateToItemAsync(list, item, ScrollToPosition.MakeVisible);
					Assert.True(scroll.IsCompletedSuccessfully, "An already-visible item should not wait for ViewChanged.");
					Assert.Equal(offset, scrollViewer.VerticalOffset);
				}
			});
		}

		[Theory(DisplayName = "MakeVisible aligns bottom-clipped items and keeps them at the viewport end")]
		[InlineData(ItemsLayoutOrientation.Vertical, false, false, 0)]
		[InlineData(ItemsLayoutOrientation.Vertical, false, true, 0)]
		[InlineData(ItemsLayoutOrientation.Vertical, true, false, 0)]
		[InlineData(ItemsLayoutOrientation.Vertical, true, true, 0)]
		[InlineData(ItemsLayoutOrientation.Horizontal, false, false, 0)]
		[InlineData(ItemsLayoutOrientation.Horizontal, false, true, 0)]
		[InlineData(ItemsLayoutOrientation.Vertical, false, false, 20)]
		[InlineData(ItemsLayoutOrientation.Vertical, false, true, 20)]
		[InlineData(ItemsLayoutOrientation.Vertical, true, false, 20)]
		[InlineData(ItemsLayoutOrientation.Vertical, true, true, 20)]
		[InlineData(ItemsLayoutOrientation.Horizontal, false, false, 20)]
		[InlineData(ItemsLayoutOrientation.Horizontal, false, true, 20)]
		public async Task MakeVisibleKeepsItemAtViewportEnd(ItemsLayoutOrientation orientation, bool grouped, bool byObject, double clippedLength)
		{
			SetupBuilder();

			var items = Enumerable.Range(0, 40).Select(i => $"Item {i}").ToArray();
			var collectionView = new CollectionView
			{
				HeightRequest = 200,
				WidthRequest = 200,
				ItemsLayout = new LinearItemsLayout(orientation),
				IsGrouped = grouped,
				ItemsSource = grouped ? (System.Collections.IEnumerable)new[] { items } : items,
				ItemTemplate = new Controls.DataTemplate(() =>
				{
					var label = new Label { HeightRequest = 40, WidthRequest = 40 };
					label.SetBinding(Label.TextProperty, ".");
					return label;
				})
			};

			const int targetIndex = 6;
			void ScrollToTarget(ScrollToPosition position, bool animate)
			{
				if (byObject)
					collectionView.ScrollTo(items[targetIndex], grouped ? items : null, position, animate);
				else
					collectionView.ScrollTo(targetIndex, grouped ? 0 : -1, position, animate);
			}

			await CreateHandlerAndAddToWindow<CollectionViewHandler>(collectionView, async handler =>
			{
				var list = handler.PlatformView;
				var scrollViewer = list.GetFirstDescendant<UI.Xaml.Controls.ScrollViewer>();
				Assert.NotNull(scrollViewer);
				await AssertEventually(() => list.IsLoaded && scrollViewer.ViewportWidth > 0 && scrollViewer.ViewportHeight > 0);

				double GetOffset() => orientation == ItemsLayoutOrientation.Vertical
					? scrollViewer.VerticalOffset : scrollViewer.HorizontalOffset;
				double GetViewportLength() => orientation == ItemsLayoutOrientation.Vertical
					? scrollViewer.ViewportHeight : scrollViewer.ViewportWidth;
				bool TryGetBounds(out global::Windows.Foundation.Rect bounds)
				{
					if (list.ContainerFromIndex(targetIndex) is not FrameworkElement container ||
						!container.IsLoaded || container.ActualWidth <= 0 || container.ActualHeight <= 0)
					{
						bounds = default;
						return false;
					}

					bounds = container.TransformToVisual(scrollViewer).TransformBounds(
						new global::Windows.Foundation.Rect(0, 0, container.ActualWidth, container.ActualHeight));
					return true;
				}
				double GetLeading(global::Windows.Foundation.Rect bounds) =>
					orientation == ItemsLayoutOrientation.Vertical ? bounds.Top : bounds.Left;
				double GetTrailing(global::Windows.Foundation.Rect bounds) =>
					orientation == ItemsLayoutOrientation.Vertical ? bounds.Bottom : bounds.Right;

				bool ChangeOffset(double offset) => scrollViewer.ChangeView(
					orientation == ItemsLayoutOrientation.Horizontal ? offset : null,
					orientation == ItemsLayoutOrientation.Vertical ? offset : null,
					null, true);

				// Keep the target near the initial viewport to avoid a large virtualized jump.
				Assert.True(ChangeOffset(160), "The initial scroll should be accepted.");
				var targetVisible = await Wait(() => TryGetBounds(out var bounds) &&
					GetLeading(bounds) < GetViewportLength() && GetTrailing(bounds) > 0,
					timeout: 5000);
				var hasBounds = TryGetBounds(out var visibleBounds);
				Assert.True(targetVisible, $"The target container should be realized and visible. " +
					$"Has bounds: {hasBounds}, bounds: {visibleBounds}, offset: {GetOffset()}, viewport: {GetViewportLength()}.");

				// WinUI can revise virtualized item offsets during a scroll, so position from
				// the current viewport bounds rather than a previously calculated content offset.
				for (int attempt = 0; attempt < 10; attempt++)
				{
					Assert.True(TryGetBounds(out var bounds), "The target container should remain realized.");
					var adjustment = GetTrailing(bounds) - GetViewportLength() - clippedLength;
					if (Math.Abs(adjustment) < 1)
						break;

					Assert.True(ChangeOffset(GetOffset() + adjustment), "The target positioning scroll should be accepted.");
					await Task.Delay(100);
				}

				Assert.True(TryGetBounds(out var initialBounds), "The target container should remain realized.");
				Assert.InRange(Math.Abs(GetTrailing(initialBounds) - GetViewportLength() - clippedLength), 0, 1);
				Assert.True(GetLeading(initialBounds) >= 0, "The target's leading edge should be visible.");

				for (int i = 0; i < 2; i++)
				{
					ScrollToTarget(ScrollToPosition.MakeVisible, true);
					await AssertEventually(() => TryGetBounds(out var bounds) &&
						Math.Abs(GetTrailing(bounds) - GetViewportLength()) < 1,
						timeout: 5000, message: "MakeVisible should align the target with the viewport end.");
					await Task.Delay(1000);
					Assert.True(TryGetBounds(out var bounds), "The target container should remain realized.");
					Assert.InRange(Math.Abs(GetTrailing(bounds) - GetViewportLength()), 0, 1);
				}

				Assert.True(TryGetBounds(out var beforeStartBounds), "The target container should remain realized.");
				ScrollToTarget(ScrollToPosition.Start, false);
				await AssertEventually(() => TryGetBounds(out var bounds) &&
					GetLeading(bounds) < GetLeading(beforeStartBounds) - 5,
					timeout: 5000, message: "Start should still reposition the visible item.");
			});
		}

		[Theory]
		[InlineData(ItemsLayoutOrientation.Vertical, false)]
		[InlineData(ItemsLayoutOrientation.Horizontal, false)]
		[InlineData(ItemsLayoutOrientation.Vertical, true)]
		public async Task MakeVisibleAlignsLeadingEdgeOfOversizedItemInViewport(ItemsLayoutOrientation orientation, bool grouped)
		{
			SetupBuilder();

			var vertical = orientation == ItemsLayoutOrientation.Vertical;
			var items = new[] { 40d, grouped ? 170d : 300d, 200d };
			var collectionView = new CollectionView
			{
				HeightRequest = 200,
				WidthRequest = 200,
				ItemsLayout = new LinearItemsLayout(orientation),
				IsGrouped = grouped,
				ItemsSource = grouped ? (System.Collections.IEnumerable)new[] { items } : items,
				GroupHeaderTemplate = grouped ? new Controls.DataTemplate(() => new Label { HeightRequest = 60 }) : null,
				ItemTemplate = new Controls.DataTemplate(() =>
				{
					var label = new Label { HeightRequest = 40, WidthRequest = 40 };
					label.SetBinding(vertical ? VisualElement.HeightRequestProperty : VisualElement.WidthRequestProperty, ".");
					return label;
				})
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler>(collectionView, async handler =>
			{
				var list = handler.PlatformView;
				var scrollViewer = list.GetFirstDescendant<UI.Xaml.Controls.ScrollViewer>();
				Assert.NotNull(scrollViewer);
				double GetOffset() => vertical ? scrollViewer.VerticalOffset : scrollViewer.HorizontalOffset;
				double GetViewportLength() => vertical ? scrollViewer.ViewportHeight : scrollViewer.ViewportWidth;
				double GetLeading(FrameworkElement container, UIElement content)
				{
					var point = container.TransformToVisual(content).TransformPoint(default);
					return (vertical ? point.Y : point.X) - GetOffset();
				}
				double GetHeaderHeight(FrameworkElement container) =>
					grouped && list.GroupHeaderContainerFromItemContainer(container) is UI.Xaml.Controls.ListViewHeaderItem header
						? header.ActualHeight : 0;

				await AssertEventually(() =>
				{
					if (!list.IsLoaded || list.ContainerFromIndex(1) is not FrameworkElement { IsLoaded: true } container ||
						scrollViewer.Content is not UIElement content)
						return false;

					var leading = GetLeading(container, content);
					var headerHeight = GetHeaderHeight(container);
					var viewport = GetViewportLength();
					var length = vertical ? container.DesiredSize.Height : container.DesiredSize.Width;
					return (!grouped || (headerHeight > 0 && length < viewport)) &&
						leading > headerHeight + 1 && leading < viewport - 1 &&
						length > viewport - headerHeight + 1;
				}, timeout: 5000, message: "The oversized target must start inside the usable viewport.");

				var target = Assert.IsAssignableFrom<FrameworkElement>(list.ContainerFromIndex(1));
				var item = list.ItemFromContainer(target);
				Assert.NotNull(list.ContainerFromItem(item));
				await ScrollHelpers.AnimateToItemAsync(list, item, ScrollToPosition.MakeVisible)
					.WaitAsync(TimeSpan.FromSeconds(5));
				// The scroll completes from ScrollViewer.ViewChanged, which WinUI can raise during layout.
				// Leave that callback before the test ends so the window is not closed mid-layout.
				await Task.Yield();

				var aligned = Assert.IsAssignableFrom<FrameworkElement>(list.ContainerFromIndex(1));
				var alignedContent = Assert.IsAssignableFrom<UIElement>(scrollViewer.Content);
				Assert.InRange(Math.Abs(GetLeading(aligned, alignedContent) - GetHeaderHeight(aligned)), 0, 1);
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task CollectionView2CancelsQueuedFocusWithoutCrashing(bool disconnectHandler)
		{
			SetupBuilderCollectionView2();

			var collectionView = new CollectionView
			{
				HeightRequest = 200,
				ItemTemplate = new Controls.DataTemplate(() => new Label { Text = "Item", HeightRequest = 40 }),
				ItemsSource = new[] { "First", "Second" }
			};
			var button = new Button { Text = "Before" };
			var layout = new VerticalStackLayout { button, collectionView };

			await CreateHandlerAndAddToWindow<LayoutHandler>(layout, async _ =>
			{
				var collectionViewHandler = Assert.IsType<CollectionViewHandler2>(collectionView.Handler);
				var mauiItemsView = Assert.IsType<MauiItemsView>(collectionViewHandler.PlatformView);
				await AssertEventually(() =>
					mauiItemsView.IsLoaded && mauiItemsView.IsTabStop &&
					mauiItemsView.ItemsRepeaterControl is UI.Xaml.Controls.ItemsRepeater realizedRepeater &&
					realizedRepeater.TryGetElement(0) is UI.Xaml.Controls.ItemContainer { IsLoaded: true });

				var repeater = Assert.IsType<UI.Xaml.Controls.ItemsRepeater>(mauiItemsView.ItemsRepeaterControl);
				var container = Assert.IsType<UI.Xaml.Controls.ItemContainer>(repeater.TryGetElement(0));
				var platformButton = button.ToPlatform();
				// Programmatic Focus() is not keyboard input, so it doesn't trigger the GettingFocus
				// redirect; queue the container focus directly. An uncancelled request must land.
				Assert.True(platformButton.Focus(FocusState.Keyboard));
				mauiItemsView.QueueAccessibilityFocus(container);
				await AssertEventually(() =>
					ReferenceEquals(container, UI.Xaml.Input.FocusManager.GetFocusedElement(mauiItemsView.XamlRoot)));

				Assert.True(platformButton.Focus(FocusState.Keyboard));
				// ItemsRepeater tracks its last focused child from the async LostFocus event and, if that
				// child is cleared by a source reset, moves focus to a neighbouring container. Let that
				// event run so the reset below can only observe our queued request.
				await DrainDispatcherAsync(mauiItemsView);
				Assert.Same(platformButton, UI.Xaml.Input.FocusManager.GetFocusedElement(mauiItemsView.XamlRoot));

				// Invalidate the queued focus request before yielding to the dispatcher.
				mauiItemsView.QueueAccessibilityFocus(container);
				if (disconnectHandler)
				{
					((IElementHandler)collectionViewHandler).DisconnectHandler();
				}
				else
				{
					collectionView.ItemsSource = new[] { "Replacement" };
				}

				await DrainDispatcherAsync(mauiItemsView);

				Assert.Same(platformButton, UI.Xaml.Input.FocusManager.GetFocusedElement(mauiItemsView.XamlRoot));
			});

			static async Task DrainDispatcherAsync(MauiItemsView view)
			{
				var drained = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
				Assert.True(view.DispatcherQueue.TryEnqueue(
					Microsoft.UI.Dispatching.DispatcherQueuePriority.Low,
					() => drained.TrySetResult(true)));
				await drained.Task.WaitAsync(TimeSpan.FromSeconds(3));
			}
		}
	}
}
