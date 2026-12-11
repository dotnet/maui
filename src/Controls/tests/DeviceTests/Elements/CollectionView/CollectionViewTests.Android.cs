using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Threading.Tasks;
using Android.Content;
using Android.Widget;
using AndroidX.Core.View;
using AndroidX.RecyclerView.Widget;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Handlers.Items;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform;
using Xunit;
using static Microsoft.Maui.DeviceTests.AssertHelpers;
using AInsets = AndroidX.Core.Graphics.Insets;
using AView = Android.Views.View;
using Button = Microsoft.Maui.Controls.Button;
using ScrollView = Microsoft.Maui.Controls.ScrollView;

namespace Microsoft.Maui.DeviceTests
{
	public partial class CollectionViewTests : ControlsHandlerTestBase
	{
		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task WrappedButtonFitsGridWithMaximumWidthAndMargin(bool useCachedSize)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var collectionHandler = CreateHandler<CollectionViewHandler>(new CollectionView());
				var context = collectionHandler.PlatformView.Context;
				var button = new Button
				{
					LineBreakMode = LineBreakMode.WordWrap,
					Text = "The wrapped button should have enough height for every line of text. " +
						"The root grid's maximum width and horizontal margins both limit the available width."
				};
				var grid = new Grid
				{
					MaximumWidthRequest = 300,
					Margin = new Thickness(50, 0),
					Children = { button }
				};
				using var itemView = new ItemContentView(context);
				try
				{
					itemView.RealizeContent(grid, collectionHandler.VirtualView);
					var platformButton = Assert.IsAssignableFrom<IButtonHandler>(button.Handler).PlatformView;
					platformButton.SetMaxWidth((int)context.ToPixels(150));

					int itemWidth = (int)context.ToPixels(600);
					if (useCachedSize)
					{
						itemView.HandleItemSizingStrategy(null, new Size(itemWidth, context.ToPixels(600)));
					}

					itemView.Measure(
						AView.MeasureSpec.MakeMeasureSpec(itemWidth, global::Android.Views.MeasureSpecMode.Exactly),
						AView.MeasureSpec.MakeMeasureSpec(0, global::Android.Views.MeasureSpecMode.Unspecified));
					itemView.Layout(0, 0, itemWidth, itemView.MeasuredHeight);

					int expectedButtonWidth = (int)context.ToPixels(200);
					Assert.InRange(platformButton.Width, expectedButtonWidth - 1, expectedButtonWidth + 1);
					Assert.NotNull(platformButton.Layout);
					Assert.True(platformButton.LineCount > 1);
					int textHeight = System.Math.Max(platformButton.MinimumHeight,
						platformButton.Layout.Height + platformButton.CompoundPaddingTop + platformButton.CompoundPaddingBottom);
					double desiredHeight = context.ToPixels(button.DesiredSize.Height);
					Assert.InRange(desiredHeight, textHeight - 1d, textHeight + 1d);
					if (!useCachedSize)
					{
						Assert.InRange(platformButton.Height, textHeight - 1, textHeight + 1);
					}
				}
				finally
				{
					itemView.Recycle();
					((IElementHandler)collectionHandler).DisconnectHandler();
				}
			});
		}

		[Theory]
		[InlineData(ItemSizingStrategy.MeasureAllItems, double.PositiveInfinity)]
		[InlineData(ItemSizingStrategy.MeasureFirstItem, double.PositiveInfinity)]
		[InlineData(ItemSizingStrategy.MeasureAllItems, 350)]
		[InlineData(ItemSizingStrategy.MeasureFirstItem, 350)]
		public async Task WrappedButtonItemResizesWithCollectionView(ItemSizingStrategy sizingStrategy, double maximumWidth)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				CollectionView CreateCollectionView() => new CollectionView
				{
					ItemSizingStrategy = sizingStrategy,
					SelectionMode = SelectionMode.None,
					ItemsSource = new[] { "First", "Second", "Third", "Fourth" },
					ItemTemplate = new DataTemplate(() =>
					{
						var grid = new Grid
						{
							ColumnDefinitions =
							{
								new ColumnDefinition(GridLength.Auto),
								new ColumnDefinition(GridLength.Auto),
								new ColumnDefinition(GridLength.Auto),
								new ColumnDefinition(GridLength.Star),
								new ColumnDefinition(GridLength.Auto),
								new ColumnDefinition(GridLength.Auto),
								new ColumnDefinition(GridLength.Auto)
							}
						};

						for (int column = 0; column < 7; column++)
						{
							View child = column == 3
								? new Button
								{
									LineBreakMode = LineBreakMode.WordWrap,
									MaximumWidthRequest = maximumWidth,
									Text = "A long button text that must wrap onto multiple lines. " +
										"Changing the available width must recalculate the item height " +
										"without leaving the space from the previous layout."
								}
								: new Label { Text = $"C{column + 1}" };
							Grid.SetColumn(child, column);
							grid.Children.Add(child);
						}

						return grid;
					})
				};

				int MeasureAndLayout(RecyclerView recyclerView, int width, int height)
				{
					int pixelWidth = (int)recyclerView.Context.ToPixels(width);
					int pixelHeight = (int)recyclerView.Context.ToPixels(height);
					recyclerView.Measure(
						AView.MeasureSpec.MakeMeasureSpec(pixelWidth, global::Android.Views.MeasureSpecMode.Exactly),
						AView.MeasureSpec.MakeMeasureSpec(pixelHeight, global::Android.Views.MeasureSpecMode.Exactly));
					recyclerView.Layout(0, 0, pixelWidth, pixelHeight);

					var holder = Assert.IsType<TemplatedItemViewHolder>(recyclerView.FindViewHolderForAdapterPosition(0));
					var grid = Assert.IsType<Grid>(holder.View);
					var button = Assert.IsType<Button>(grid.Children[3]);
					var platformButton = Assert.IsAssignableFrom<IButtonHandler>(button.Handler).PlatformView;
					Assert.NotNull(platformButton.Layout);

					int contentHeight = System.Math.Max(platformButton.MinimumHeight,
						platformButton.Layout.Height + platformButton.CompoundPaddingTop + platformButton.CompoundPaddingBottom);
					Assert.InRange(platformButton.Height, contentHeight - 1, contentHeight + 1);
					Assert.InRange(holder.ItemView.Height, contentHeight - 1, contentHeight + 1);
					if (!double.IsPositiveInfinity(maximumWidth))
					{
						Assert.True(platformButton.Context.FromPixels(platformButton.Width) <= maximumWidth + 1);
					}

					return holder.ItemView.Height;
				}

				var collectionView = CreateCollectionView();
				var handler = CreateHandler<CollectionViewHandler>(collectionView);
				int portraitHeight = MeasureAndLayout(handler.PlatformView, 300, 600);
				Assert.True(portraitHeight > 0);

				for (int iteration = 0; iteration < 2; iteration++)
				{
					int landscapeHeight = MeasureAndLayout(handler.PlatformView, 600, 300);
					Assert.True(landscapeHeight < portraitHeight, "Wider items should need less height for wrapped text.");

					Assert.Equal(portraitHeight, MeasureAndLayout(handler.PlatformView, 300, 600));
				}

				((IElementHandler)handler).DisconnectHandler();
			});
		}

		[Theory]
		[InlineData(ItemsLayoutOrientation.Vertical, ItemSizingStrategy.MeasureAllItems)]
		[InlineData(ItemsLayoutOrientation.Vertical, ItemSizingStrategy.MeasureFirstItem)]
		[InlineData(ItemsLayoutOrientation.Horizontal, ItemSizingStrategy.MeasureAllItems)]
		[InlineData(ItemsLayoutOrientation.Horizontal, ItemSizingStrategy.MeasureFirstItem)]
		public async Task GridItemOffsetsExcludeCrossAxisOuterSpacing(ItemsLayoutOrientation orientation, ItemSizingStrategy sizingStrategy)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var layout = new GridItemsLayout(2, orientation);
				var collectionView = new CollectionView
				{
					ItemsLayout = layout,
					ItemSizingStrategy = sizingStrategy,
					FlowDirection = FlowDirection.LeftToRight,
					ItemTemplate = new DataTemplate(() => new Grid
					{
						WidthRequest = 40,
						HeightRequest = 40
					}),
					ItemsSource = new[] { "First", "Second", "Third", "Fourth" }
				};
				var handler = CreateHandler<CollectionViewHandler>(collectionView);
				var recyclerView = handler.PlatformView;

				// Use exact native constraints, not the AtMost click-test helper. Keep both
				// groups visible even at high densities, with two equal cross-axis spans.
				int itemSize = (int)recyclerView.Context.ToPixels(40);
				int viewportSize = 8 * itemSize;
				void MeasureAndLayout()
				{
					int spec = AView.MeasureSpec.MakeMeasureSpec(viewportSize, global::Android.Views.MeasureSpecMode.Exactly);
					recyclerView.Measure(spec, spec);
					recyclerView.Layout(0, 0, viewportSize, viewportSize);
				}

				void AssertChildBounds(int spacing)
				{
					for (int position = 0; position < 4; position++)
					{
						var holder = recyclerView.FindViewHolderForAdapterPosition(position);
						Assert.NotNull(holder);
						var child = holder.ItemView;
						int span = position % 2;
						int group = position / 2;
						int crossStart = span == 0 ? 0 : viewportSize / 2 + spacing / 2;
						int crossEnd = span == 0 ? viewportSize / 2 - spacing / 2 : viewportSize;
						if (orientation == ItemsLayoutOrientation.Vertical && collectionView.FlowDirection == FlowDirection.RightToLeft)
						{
							(crossStart, crossEnd) = (viewportSize - crossEnd, viewportSize - crossStart);
						}
						int mainStart = group * (itemSize + spacing);

						// Raw child bounds exclude decorations: these assert flush outer edges,
						// the full inter-span/inter-group gaps, and remeasured cell dimensions.
						Assert.Equal(crossStart, orientation == ItemsLayoutOrientation.Vertical ? child.Left : child.Top);
						Assert.Equal(crossEnd, orientation == ItemsLayoutOrientation.Vertical ? child.Right : child.Bottom);
						Assert.Equal(mainStart, orientation == ItemsLayoutOrientation.Vertical ? child.Top : child.Left);
						Assert.Equal(mainStart + itemSize, orientation == ItemsLayoutOrientation.Vertical ? child.Bottom : child.Right);
					}
				}

				// Realize and verify the zero-spacing layout before changing either property.
				MeasureAndLayout();
				AssertChildBounds(0);

				double requestedSpacing = recyclerView.Context.FromPixels(40);
				// Android truncates each half-gap separately; derive the expected pixel gap
				// from density conversion rather than assuming a dp/pixel round trip is exact.
				int expectedSpacing = 2 * (int)recyclerView.Context.ToPixels(requestedSpacing / 2);
				Assert.True(expectedSpacing > 0);
				layout.HorizontalItemSpacing = requestedSpacing;
				layout.VerticalItemSpacing = requestedSpacing;

				// Let the handler replace/invalidate its own decoration via property changes.
				// Do not construct a decoration or manually invalidate decoration/size caches.
				MeasureAndLayout();
				AssertChildBounds(expectedSpacing);

				if (orientation == ItemsLayoutOrientation.Vertical)
				{
					collectionView.FlowDirection = FlowDirection.RightToLeft;
					MeasureAndLayout();
					AssertChildBounds(expectedSpacing);

					collectionView.FlowDirection = FlowDirection.LeftToRight;
					MeasureAndLayout();
					AssertChildBounds(expectedSpacing);
				}
			});
		}

		public static TheoryData<System.Type> SafeAreaItemViewTypes
		{
			get
			{
				var data = new TheoryData<System.Type>();
				data.Add(typeof(LayoutViewGroup));
				data.Add(typeof(ContentViewGroup));
				return data;
			}
		}

		[Fact]
		public async Task PushAndPopPageWithCollectionView()
		{
			NavigationPage rootPage = new NavigationPage(new ContentPage());
			ContentPage modalPage = new ContentPage();

			var collectionView = new CollectionView
			{
				ItemsSource = new string[]
				{
				  "Item 1",
				  "Item 2",
				  "Item 3",
				}
			};

			modalPage.Content = collectionView;

			SetupBuilder();

			await CreateHandlerAndAddToWindow<IWindowHandler>(rootPage,
				async (_) =>
				{
					var currentPage = (rootPage as IPageContainer<Page>).CurrentPage;

					await currentPage.Navigation.PushModalAsync(modalPage);
					await OnLoadedAsync(modalPage);

					await currentPage.Navigation.PopModalAsync();
					await OnUnloadedAsync(modalPage);

					// Navigate a second time
					await currentPage.Navigation.PushModalAsync(modalPage);
					await OnLoadedAsync(modalPage);

					await currentPage.Navigation.PopModalAsync();
					await OnUnloadedAsync(modalPage);
				});


			// Without Exceptions here, the test has passed.
			Assert.Empty((rootPage as IPageContainer<Page>).CurrentPage.Navigation.ModalStack);
		}

		[Fact]
		public async Task NullItemsSourceDisplaysHeaderFooterAndEmptyView()
		{
			SetupBuilder();

			var emptyView = new Label { Text = "Empty" };
			var header = new Label { Text = "Header" };
			var footer = new Label { Text = "Footer" };

			var collectionView = new CollectionView
			{
				ItemsSource = null,
				EmptyView = emptyView,
				Header = header,
				Footer = footer
			};

			ContentPage contentPage = new ContentPage() { Content = collectionView };

			var frame = collectionView.Frame;

			await CreateHandlerAndAddToWindow<IWindowHandler>(contentPage,
				async (_) =>
				{
					await WaitForUIUpdate(frame, collectionView);

					Assert.True(emptyView.Height > 0, "EmptyView should be arranged");
					Assert.True(header.Height > 0, "Header should be arranged");
					Assert.True(footer.Height > 0, "Footer should be arranged");
				});
		}

		[Theory]
		[InlineData(true, false)]
		[InlineData(false, false)]
		[InlineData(true, true)]
		[InlineData(false, true)]
		public async Task RemovingHeaderOrFooterRestoresEmptyViewHeight(bool isHeader, bool useTemplate)
		{
			SetupBuilder();

			var initialEmptyView = new Grid();
			var collectionView = new CollectionView
			{
				EmptyView = initialEmptyView,
				HeightRequest = 400,
				WidthRequest = 400
			};
			var property = useTemplate
				? (isHeader ? StructuredItemsView.HeaderTemplateProperty : StructuredItemsView.FooterTemplateProperty)
				: (isHeader ? StructuredItemsView.HeaderProperty : StructuredItemsView.FooterProperty);
			object content = useTemplate
				? new DataTemplate(() => new Grid { HeightRequest = 60 })
				: new Grid { HeightRequest = 60 };
			collectionView.SetValue(property, content);
			var frame = collectionView.Frame;

			await CreateHandlerAndAddToWindow<CollectionViewHandler>(collectionView, async handler =>
			{
				var recyclerView = handler.PlatformView;

				bool FillsViewport(Grid expectedView)
				{
					return recyclerView.GetAdapter()?.ItemCount == 1 &&
						recyclerView.Height > 1 &&
						recyclerView.FindViewHolderForAdapterPosition(0) is SimpleViewHolder holder &&
						ReferenceEquals(holder.View, expectedView) &&
						// EmptyView sizing round-trips through device-independent units.
						System.Math.Abs(holder.ItemView.Height - recyclerView.Height) <= 1;
				}

				await WaitForUIUpdate(frame, collectionView);
				await AssertEventually(() =>
				{
					var headerOrFooter = recyclerView.FindViewHolderForAdapterPosition(isHeader ? 0 : 1);
					return headerOrFooter?.ItemView.Height > 0 &&
						recyclerView.FindViewHolderForAdapterPosition(isHeader ? 1 : 0) is SimpleViewHolder holder &&
						ReferenceEquals(holder.View, initialEmptyView) &&
						holder.ItemView.Height > 0 &&
						holder.ItemView.Height < recyclerView.Height - 1;
				});

				collectionView.SetValue(property, null);
				await AssertEventually(() => FillsViewport(initialEmptyView));

				var replacementEmptyView = new Grid();
				collectionView.EmptyView = replacementEmptyView;
				await AssertEventually(() => FillsViewport(replacementEmptyView));
			});
		}

		[Fact(DisplayName = "CollectionView accessibility item count excludes Header and Footer")]
		public async Task AccessibilityItemCountExcludesHeaderAndFooter()
		{
			SetupBuilder();

			const int itemsSourceCount = 5;

			var collectionView = new CollectionView
			{
				ItemsSource = Enumerable.Range(0, itemsSourceCount).Select(i => $"Item {i}").ToList(),
				Header = new Label { Text = "Header" },
				Footer = new Label { Text = "Footer" }
			};

			ContentPage contentPage = new ContentPage() { Content = collectionView };

			var frame = collectionView.Frame;

			await CreateHandlerAndAddToWindow<IWindowHandler>(contentPage,
				async (_) =>
				{
					await WaitForUIUpdate(frame, collectionView);

					var handler = collectionView.Handler as CollectionViewHandler;
					var recyclerView = handler?.PlatformView as AndroidX.RecyclerView.Widget.RecyclerView;

					Assert.NotNull(recyclerView);

					var nodeInfo = recyclerView.CreateAccessibilityNodeInfo();
					var rowCount = nodeInfo?.GetCollectionInfo()?.RowCount ?? -1;

					Assert.Equal(itemsSourceCount, rowCount);
				});
		}

		[Fact(DisplayName = "CollectionView accessibility item count excludes Header, EmptyView and Footer")]
		public async Task AccessibilityItemCountExcludesHeaderEmptyViewAndFooter()
		{
			SetupBuilder();

			const int itemsSourceCount = 0;

			var collectionView = new CollectionView
			{
				ItemsSource = System.Array.Empty<string>(),
				Header = new Label { Text = "Header" },
				EmptyView = new Label { Text = "Empty" },
				Footer = new Label { Text = "Footer" }
			};

			ContentPage contentPage = new ContentPage() { Content = collectionView };

			var frame = collectionView.Frame;

			await CreateHandlerAndAddToWindow<IWindowHandler>(contentPage,
				async (_) =>
				{
					await WaitForUIUpdate(frame, collectionView);

					var handler = collectionView.Handler as CollectionViewHandler;
					var recyclerView = handler?.PlatformView as AndroidX.RecyclerView.Widget.RecyclerView;

					Assert.NotNull(recyclerView);
					Assert.IsType<EmptyViewAdapter>(recyclerView.GetAdapter());

					using var nodeInfo = recyclerView.CreateAccessibilityNodeInfo();
					var rowCount = nodeInfo?.GetCollectionInfo()?.RowCount ?? -1;

					Assert.Equal(itemsSourceCount, rowCount);
				});
		}

		[Fact]
		public async Task ReloadingItemsWithEmptyViewKeepsHeaderFooterAndItemsInPlace()
		{
			SetupBuilder();

			var header = new Label { Text = "Header" };
			var footer = new Label { Text = "Footer" };
			var emptyView = new Label { Text = "Empty" };
			var items = new[] { "Item 1", "Item 2", "Item 3" };

			var collectionView = new CollectionView
			{
				Header = header,
				Footer = footer,
				EmptyView = emptyView,
				ItemTemplate = new DataTemplate(() =>
				{
					var label = new Label();
					label.SetBinding(Label.TextProperty, ".");
					return label;
				}),
				ItemsSource = items
			};

			await InvokeOnMainThreadAsync(() =>
			{
				var handler = CreateHandler<CollectionViewHandler>(collectionView);
				var recyclerView = handler.PlatformView;

				// Every reload swaps the RecyclerView between the empty view adapter and the items adapter,
				// which take their view holders from the same pool
				for (var reload = 0; reload < 30; reload++)
				{
					collectionView.ItemsSource = null;
					LayoutAndGetViewHolder(recyclerView);
					AssertShowsView(header, 0, reload);
					AssertShowsView(emptyView, 1, reload);
					AssertShowsView(footer, 2, reload);

					collectionView.ItemsSource = items;
					LayoutAndGetViewHolder(recyclerView);
					AssertShowsView(header, 0, reload);

					for (var i = 0; i < items.Length; i++)
					{
						var viewHolder = recyclerView.FindViewHolderForAdapterPosition(i + 1);
						Assert.True(viewHolder is TemplatedItemViewHolder templatedViewHolder && Equals(templatedViewHolder.View?.BindingContext, items[i]),
							$"Reload {reload}: position {i + 1} should show {items[i]}, but shows {Describe(viewHolder)}");
					}

					AssertShowsView(footer, items.Length + 1, reload);
				}

				static string Describe(global::AndroidX.RecyclerView.Widget.RecyclerView.ViewHolder viewHolder) => viewHolder switch
				{
					SimpleViewHolder s => $"{(s.View as Label)?.Text} (view type {viewHolder.ItemViewType})",
					TemplatedItemViewHolder t => $"{t.View?.BindingContext} (view type {viewHolder.ItemViewType})",
					_ => $"{viewHolder}",
				};

				void AssertShowsView(View view, int position, int reload)
				{
					var viewHolder = recyclerView.FindViewHolderForAdapterPosition(position);
					Assert.True(viewHolder is SimpleViewHolder simpleViewHolder && simpleViewHolder.View == view,
						$"Reload {reload}: position {position} should show {((Label)view).Text}, but shows {Describe(viewHolder)}");
				}
			});
		}

		[Fact]
		public async Task Issue40308EmptyViewDoesNotLogImproperRequestLayoutWhenSiblingChanges()
		{
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				RegisterCommonHandlers(handlers);
				handlers.AddHandler<CollectionView, CollectionViewHandler>();
				handlers.AddHandler<ScrollView, ScrollViewHandler>();
				handlers.AddHandler<BoxView, Microsoft.Maui.Controls.Handlers.BoxViewHandler>();
			}));

			var photos = new ObservableCollection<string>();
			var sibling = new Label { Text = "Sibling control" };
			var expanded = false;
			var changeLayout = new Microsoft.Maui.Controls.Button { Text = "Change sibling layout" };
			changeLayout.Clicked += (_, _) =>
			{
				expanded = !expanded;
				sibling.HeightRequest = expanded ? 100 : -1;
			};
			var collectionView = new CollectionView
			{
				ItemsSource = photos,
				HeightRequest = 180,
				ItemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Horizontal) { ItemSpacing = 8 },
				EmptyView = new Label
				{
					Text = "No photo yet",
					HorizontalOptions = LayoutOptions.Center,
					VerticalOptions = LayoutOptions.Center
				},
				ItemTemplate = new DataTemplate(() =>
				{
					var image = new Image { HeightRequest = 150, WidthRequest = 150 };
					image.SetBinding(Image.SourceProperty, ".");
					return image;
				})
			};
			var page = new ContentPage
			{
				Content = new ScrollView
				{
					Content = new VerticalStackLayout
					{
						Padding = 16,
						Spacing = 12,
						Children =
						{
							changeLayout,
							sibling,
							collectionView,
							new BoxView { HeightRequest = 900, Color = Colors.LightGray },
							new Label { Text = "Scroll back up to bring the CollectionView into view again." }
						}
					}
				}
			};

			await CreateHandlerAndAddToWindow<IWindowHandler>(page, async _ =>
			{
				var recyclerView = Assert.IsType<CollectionViewHandler>(collectionView.Handler).PlatformView;
				await WaitForIssue40308Frames(recyclerView);
				var itemView = Assert.IsType<EmptyViewContentView>(
					recyclerView.FindViewHolderForAdapterPosition(0)?.ItemView);
				Assert.True(itemView.IsAttachedToWindow);

				// View.toString() starts with the native class and instance hash, before changing bounds/flags.
				var nativeIdentity = itemView.ToString().Split(' ')[0];
				var marker = $"Issue40308-{System.Guid.NewGuid():N}";
				var arrangedDuringLayout = false;
				System.EventHandler<AView.LayoutChangeEventArgs> onLayout = (_, _) =>
				{
					arrangedDuringLayout |= itemView.IsInLayout;
				};

				recyclerView.LayoutChange += onLayout;
				try
				{
					global::Android.Util.Log.Warn("Maui40308", $"{marker}-start");
					for (var pass = 0; pass < 2; pass++)
					{
						arrangedDuringLayout = false;
						var previousY = collectionView.Y;
						((IButtonController)changeLayout).SendClicked();
						await WaitForIssue40308Frames(recyclerView);

						Assert.True(arrangedDuringLayout, "The attached EmptyView must participate in native layout.");
						Assert.NotEqual(previousY, collectionView.Y);
					}
					global::Android.Util.Log.Warn("Maui40308", $"{marker}-end");

					// Observe the real ViewRootImpl diagnostic, including requests RecyclerView may
					// intercept before they reach an ancestor RequestLayout override. Never clear logcat.
					var log = await ReadIssue40308Logcat();
					var start = log.IndexOf($"{marker}-start", System.StringComparison.Ordinal);
					var end = log.IndexOf($"{marker}-end", System.StringComparison.Ordinal);
					Assert.True(start >= 0 && end > start,
						$"Both log markers must be readable; missing/truncated logcat is not a pass.\n{log}");
					var warnings = log.Substring(start, end - start).Split('\n').Where(line =>
						line.Contains("requestLayout() improperly called", System.StringComparison.Ordinal) &&
						line.Contains(nativeIdentity, System.StringComparison.Ordinal));
					Assert.True(!warnings.Any(), string.Join("\n", warnings));
				}
				finally
				{
					recyclerView.LayoutChange -= onLayout;
				}
			});
		}

		[Fact]
		public async Task DisconnectingWhileEmptyViewLayoutIsQueuedDoesNotCrash()
		{
			SetupBuilder();

			var host = new Grid();

			await CreateHandlerAndAddToWindow<LayoutHandler>(host, async _ =>
			{
				var collectionView = new CollectionView
				{
					ItemsSource = System.Array.Empty<string>(),
					EmptyView = new Label { Text = "Empty" }
				};

				host.Add(collectionView);

				var handler = Assert.IsType<CollectionViewHandler>(collectionView.Handler);
				var platformView = handler.PlatformView;

				Assert.True(platformView.IsAttachedToWindow);
				Assert.IsType<EmptyViewAdapter>(platformView.GetAdapter());
				Assert.Null(platformView.FindViewHolderForAdapterPosition(0));

				handler.GetDesiredSize(317, 241);

				host.Remove(collectionView);
				((IElementHandler)handler).DisconnectHandler();

				Assert.Null(((IElementHandler)handler).PlatformView);

				var nextLooperTurn = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
				MauiContext.Context.GetActivity().Window.DecorView.Post(() => nextLooperTurn.SetResult(true));
				await nextLooperTurn.Task.WaitAsync(System.TimeSpan.FromSeconds(5));
			});
		}

		[Theory(DisplayName = "ItemSpacing matches an up-front list after items are added, removed or replaced at runtime")]
		[InlineData(false, "Append")]
		[InlineData(false, "InsertAtStart")]
		[InlineData(false, "RemoveFromEnd")]
		[InlineData(false, "RemoveFromStart")]
		[InlineData(false, "Replace")]
		[InlineData(true, "Append")]
		[InlineData(true, "InsertAtStart")]
		[InlineData(true, "RemoveFromEnd")]
		[InlineData(true, "RemoveFromStart")]
		[InlineData(true, "Replace")]
		public async Task ItemSpacingIsUpdatedWhenItemsChangeAtRuntime(bool grid, string change)
		{
			SetupBuilder();

			var finalItems = grid ? new[] { "0", "1", "2", "3" } : new[] { "0", "1", "2" };

			var collectionView = new CollectionView
			{
				ItemsLayout = grid
					? new GridItemsLayout(2, ItemsLayoutOrientation.Vertical) { VerticalItemSpacing = 8 }
					: new LinearItemsLayout(ItemsLayoutOrientation.Vertical) { ItemSpacing = 8 },
				ItemTemplate = new DataTemplate(() => new Label { HeightRequest = 30 }),
			};

			// The CollectionView sizes to its content here, so spacing left on an outer edge shows up in its height
			var layout = new VerticalStackLayout { collectionView };

			await CreateHandlerAndAddToWindow<LayoutHandler>(layout, async _ =>
			{
				var recyclerView = (RecyclerView)collectionView.Handler.PlatformView;

				collectionView.ItemsSource = new ObservableCollection<string>(finalItems);
				var expected = await GetSettledItemLayout(recyclerView, finalItems.Length);

				var items = new ObservableCollection<string>(change switch
				{
					"Append" => finalItems.Take(grid ? 2 : 1),
					"InsertAtStart" => finalItems.Skip(1),
					"RemoveFromEnd" => finalItems.Append("extra"),
					"RemoveFromStart" => finalItems.Prepend("extra"),
					_ => finalItems.Select((item, index) => index == 1 ? "replaced" : item),
				});
				collectionView.ItemsSource = items;
				await GetSettledItemLayout(recyclerView, items.Count);

				switch (change)
				{
					case "Append":
						while (items.Count < finalItems.Length)
						{
							items.Add(finalItems[items.Count]);
							await GetSettledItemLayout(recyclerView, items.Count);
						}
						break;
					case "InsertAtStart":
						items.Insert(0, finalItems[0]);
						break;
					case "RemoveFromEnd":
						items.RemoveAt(items.Count - 1);
						break;
					case "RemoveFromStart":
						items.RemoveAt(0);
						break;
					default:
						items[1] = finalItems[1];
						break;
				}

				Assert.Equal(expected, await GetSettledItemLayout(recyclerView, finalItems.Length));
			});

			static async Task<string> GetSettledItemLayout(RecyclerView recyclerView, int itemCount)
			{
				await AssertEventually(() => recyclerView.ChildCount == itemCount && !recyclerView.IsAnimating && !recyclerView.IsLayoutRequested, timeout: 5000);

				var tops = new int[itemCount];
				for (var i = 0; i < itemCount; i++)
				{
					var child = recyclerView.GetChildAt(i);
					tops[recyclerView.GetChildAdapterPosition(child)] = child.Top;
				}

				return $"item tops [{string.Join(", ", tops)}], height {recyclerView.Height}";
			}
		}

		[Fact(DisplayName = "Replacing an off-screen item does not recompute the spacing of the visible items")]
		public async Task ReplacingAnItemDoesNotRecomputeOtherItemOffsets()
		{
			SetupBuilder();

			var items = new ObservableCollection<string>(Enumerable.Range(0, 100).Select(i => $"{i}"));
			var collectionView = new CollectionView
			{
				ItemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Vertical) { ItemSpacing = 8 },
				ItemTemplate = new DataTemplate(() => new Label { HeightRequest = 30 }),
				ItemsSource = items,
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler>(collectionView, async handler =>
			{
				var recyclerView = handler.PlatformView;
				var offsets = new ItemOffsetsCounter();
				recyclerView.AddItemDecoration(offsets);
				await AssertEventually(() => offsets.Count > 0 && !recyclerView.IsLayoutRequested);

				offsets.Count = 0;
				items[items.Count - 1] = "replaced";
				await AssertEventually(() => !recyclerView.IsLayoutRequested);

				// RecyclerView only recomputes the offsets of children whose decorations were invalidated
				Assert.Equal(0, offsets.Count);
			});
		}

		[Theory(DisplayName = "The ItemSpacing observer only reports insertions and removals in the last row")]
		[InlineData("Insert", 0, 1, false)]
		[InlineData("Insert", 98, 1, false)]
		[InlineData("Insert", 99, 1, true)]
		[InlineData("Remove", 0, 1, false)]
		[InlineData("Remove", 99, 1, false)]
		[InlineData("Remove", 100, 1, true)]
		[InlineData("Change", 99, 1, false)]
		[InlineData("Move", 99, 0, false)]
		[InlineData("Reset", 0, 0, false)]
		public void ItemSpacingObserverOnlyReportsLastRowChanges(string change, int positionStart, int itemCount, bool expected)
		{
			var calls = 0;

			// ItemCount is the count at the last layout pass; the change leaves 100 items in a list, so the last row starts at 99
			using var observer = new DataChangeObserver(_ => calls++, () => 1)
			{
				ItemCount = change switch { "Insert" => 100 - itemCount, "Remove" => 100 + itemCount, _ => 100 },
			};

			switch (change)
			{
				case "Insert":
					observer.OnItemRangeInserted(positionStart, itemCount);
					break;
				case "Remove":
					observer.OnItemRangeRemoved(positionStart, itemCount);
					break;
				case "Change":
					observer.OnItemRangeChanged(positionStart, itemCount);
					break;
				case "Move":
					observer.OnItemRangeMoved(positionStart, itemCount, 1);
					break;
				default:
					observer.OnChanged();
					break;
			}

			Assert.Equal(expected ? 1 : 0, calls);
		}

		[Fact(DisplayName = "The ItemSpacing observer applies every change since the last layout pass")]
		public void ItemSpacingObserverAppliesChangesSinceLastLayout()
		{
			var calls = 0;

			// One item at the last layout pass, then two appends dispatched before the next one
			using var observer = new DataChangeObserver(_ => calls++, () => 1) { ItemCount = 1 };
			observer.OnItemRangeInserted(1, 1);
			observer.OnItemRangeInserted(2, 1);
			Assert.Equal(2, calls);

			observer.OnItemRangeInserted(0, 1);
			observer.OnItemRangeRemoved(3, 1);
			Assert.Equal(3, calls);
			Assert.Equal(3, observer.ItemCount);

			// A reset can change the count in any way, so changes are reported until the next layout pass sets it again
			observer.OnChanged();
			observer.OnItemRangeInserted(0, 1);
			Assert.Equal(4, calls);
		}

		[Fact(DisplayName = "Inserting into the first group of a grouped CollectionView with item spacing does not count all groups")]
		public async Task GroupedInsertWithItemSpacingDoesNotCountAllGroups()
		{
			SetupBuilder();

			var groups = Enumerable.Range(0, 5).Select(g => new EnumerationCountingGroup(Enumerable.Range(0, 3).Select(i => $"{g}-{i}"))).ToList();
			var collectionView = new CollectionView
			{
				IsGrouped = true,
				ItemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Vertical) { ItemSpacing = 8 },
				ItemTemplate = new DataTemplate(() => new Label { HeightRequest = 30 }),
				ItemsSource = groups,
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler>(collectionView, async handler =>
			{
				var recyclerView = handler.PlatformView;
				await AssertEventually(() => recyclerView.ChildCount > 0 && !recyclerView.IsLayoutRequested);

				var lastGroup = groups[groups.Count - 1];
				lastGroup.Enumerations = 0;
				groups[0].Add("new");

				// The notification uses the count from the last layout pass instead of counting every group again
				Assert.Equal(0, lastGroup.Enumerations);
			});
		}

		[Theory(DisplayName = "Inserting or removing an off-screen middle item does not recompute the spacing of the visible items")]
		[InlineData(true)]
		[InlineData(false)]
		public async Task OffscreenMiddleChangeDoesNotRecomputeOffsets(bool insert)
		{
			SetupBuilder();

			var items = new ObservableCollection<string>(Enumerable.Range(0, 100).Select(i => $"{i}"));
			var collectionView = new CollectionView
			{
				ItemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Vertical) { ItemSpacing = 8 },
				ItemTemplate = new DataTemplate(() => new Label { HeightRequest = 30 }),
				ItemsSource = items,
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler>(collectionView, async handler =>
			{
				var recyclerView = handler.PlatformView;
				var offsets = new ItemOffsetsCounter();
				recyclerView.AddItemDecoration(offsets);
				await AssertEventually(() => offsets.Count > 0 && !recyclerView.IsLayoutRequested);

				offsets.Count = 0;
				if (insert)
					items.Insert(50, "new");
				else
					items.RemoveAt(50);
				await AssertEventually(() => !recyclerView.IsLayoutRequested);

				// The count from the last layout pass shows the change is far from the last row, so nothing is invalidated
				Assert.Equal(0, offsets.Count);
			});
		}

		[Fact(DisplayName = "Appending to a grid with only cross-axis spacing does not recompute the spacing of the visible items")]
		public async Task AppendingToGridWithCrossAxisSpacingDoesNotRecomputeOffsets()
		{
			SetupBuilder();

			var items = new ObservableCollection<string>(Enumerable.Range(0, 100).Select(i => $"{i}"));
			var collectionView = new CollectionView
			{
				ItemsLayout = new GridItemsLayout(2, ItemsLayoutOrientation.Vertical) { HorizontalItemSpacing = 8 },
				ItemTemplate = new DataTemplate(() => new Label { HeightRequest = 30 }),
				ItemsSource = items,
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler>(collectionView, async handler =>
			{
				var recyclerView = handler.PlatformView;
				var offsets = new ItemOffsetsCounter();
				recyclerView.AddItemDecoration(offsets);
				await AssertEventually(() => offsets.Count > 0 && !recyclerView.IsLayoutRequested);

				offsets.Count = 0;
				items.Add("new");
				await AssertEventually(() => !recyclerView.IsLayoutRequested);

				// HorizontalItemSpacing is the same for every row, so the off-screen append changes no visible item's spacing
				Assert.Equal(0, offsets.Count);
			});
		}

		[Theory(DisplayName = "Inserting into a grouped CollectionView without scrolling-axis spacing does not count all groups")]
		[InlineData(0)]
		[InlineData(8)]
		public async Task GroupedInsertWithoutScrollingAxisSpacingDoesNotCountAllGroups(double crossAxisSpacing)
		{
			SetupBuilder();

			var groups = Enumerable.Range(0, 5).Select(g => new EnumerationCountingGroup(Enumerable.Range(0, 3).Select(i => $"{g}-{i}"))).ToList();
			var collectionView = new CollectionView
			{
				IsGrouped = true,
				ItemsLayout = new GridItemsLayout(2, ItemsLayoutOrientation.Vertical) { HorizontalItemSpacing = crossAxisSpacing },
				ItemTemplate = new DataTemplate(() => new Label { HeightRequest = 30 }),
				ItemsSource = groups,
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler>(collectionView, async handler =>
			{
				var recyclerView = handler.PlatformView;
				await AssertEventually(() => recyclerView.ChildCount > 0 && !recyclerView.IsLayoutRequested);

				var lastGroup = groups[groups.Count - 1];
				lastGroup.Enumerations = 0;
				groups[0].Add("new");

				// Counting the items (ItemsViewAdapter.ItemCount) walks every group, so it would enumerate the last group
				Assert.Equal(0, lastGroup.Enumerations);
			});
		}

		class EnumerationCountingGroup : IEnumerable<string>, System.Collections.Specialized.INotifyCollectionChanged
		{
			readonly List<string> _items;

			public EnumerationCountingGroup(IEnumerable<string> items) => _items = new List<string>(items);

			public int Enumerations { get; set; }

			public event System.Collections.Specialized.NotifyCollectionChangedEventHandler CollectionChanged;

			public void Add(string item)
			{
				_items.Add(item);
				CollectionChanged?.Invoke(this, new System.Collections.Specialized.NotifyCollectionChangedEventArgs(
					System.Collections.Specialized.NotifyCollectionChangedAction.Add, item, _items.Count - 1));
			}

			public IEnumerator<string> GetEnumerator()
			{
				Enumerations++;
				return _items.GetEnumerator();
			}

			System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
		}

		class ItemOffsetsCounter : RecyclerView.ItemDecoration
		{
			public int Count { get; set; }

			public override void GetItemOffsets(global::Android.Graphics.Rect outRect, AView view, RecyclerView parent, RecyclerView.State state) => Count++;
		}

		[Fact]
		public async Task Issue30481CollectionViewProgressWidthUpdatesAfterScrolling()
		{
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				RegisterCommonHandlers(handlers);
				handlers.AddHandler<CollectionView, CollectionViewHandler>();
				handlers.AddHandler<BoxView, Microsoft.Maui.Controls.Handlers.BoxViewHandler>();
				handlers.AddHandler<ContentView, ContentViewHandler>();
			}));

			const int itemCount = 24;
			const int lastPosition = itemCount - 1;
			var items = new ObservableCollection<Issue30481Item>(
				Enumerable.Range(0, itemCount).Select(index => new Issue30481Item(index, 50)));

			var collectionView = new CollectionView
			{
				HeightRequest = 144,
				WidthRequest = 200,
				ItemSizingStrategy = ItemSizingStrategy.MeasureFirstItem,
				ItemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Vertical),
				ItemsSource = items,
				ItemTemplate = new DataTemplate(() =>
				{
					var row = new Grid { HeightRequest = 40 };
					row.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
					row.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(80)));

					var label = new Label();
					label.SetBinding(Label.TextProperty, nameof(Issue30481Item.JobNumber));
					row.Add(label);

					var progressBar = new Issue30481ProgressView
					{
						HeightRequest = 20,
						WidthRequest = 80,
						VerticalOptions = LayoutOptions.Center
					};
					progressBar.SetBinding(Issue30481ProgressView.ValueProperty, nameof(Issue30481Item.Percent));
					Grid.SetColumn(progressBar, 1);
					row.Add(progressBar);

					return row;
				})
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler>(collectionView, async handler =>
			{
				var recyclerView = handler.PlatformView;
				await AssertProgressWidth(0, 40);

				for (var i = 0; i < items.Count; i++)
					items[i].Percent = 10 + i * 3;

				await AssertProgressWidth(0, 8);
				await AssertProgressWidth(1, 10.4);

				var layoutManager = Assert.IsType<LinearLayoutManager>(recyclerView.GetLayoutManager());
				var scrollStep = (int)recyclerView.Context.ToPixels(20);
				for (var step = 0; step < itemCount * 2; step++)
				{
					await InvokeOnMainThreadAsync(() => recyclerView.ScrollBy(0, scrollStep));
					var position = layoutManager.FindLastVisibleItemPosition();
					Assert.InRange(position, 0, lastPosition);
					await AssertProgressWidth(position, 80 * items[position].Percent / 100);
					if (position == lastPosition)
						break;
				}
				Assert.Equal(lastPosition, layoutManager.FindLastVisibleItemPosition());

				await InvokeOnMainThreadAsync(() => recyclerView.ScrollToPosition(0));
				await AssertProgressWidth(0, 8);
				await AssertProgressWidth(1, 10.4);

				async Task AssertProgressWidth(int position, double expectedWidth)
				{
					await AssertEventually(() =>
					{
						if (recyclerView.FindViewHolderForAdapterPosition(position) is not TemplatedItemViewHolder holder ||
							holder.View is not Grid row ||
							row.Children.Count < 2 ||
							row.Children[1] is not Issue30481ProgressView progressBar)
						{
							return false;
						}

						return System.Math.Abs(progressBar.Progress.Width - expectedWidth) < 1;
					},
					timeout: 5000,
					message: $"Progress width for item {position} did not reach {expectedWidth}.");
				}
			});
		}

		[Fact]
		public async Task GroupedCollectionViewEmptyViewTracksOuterGroupCount()
		{
			SetupBuilder();

			var groups = new ObservableCollection<ObservableCollection<string>>
			{
				new()
			};
			var collectionView = new CollectionView
			{
				IsGrouped = true,
				ItemsSource = groups,
				EmptyView = new Label { Text = "Empty" }
			};
			var frame = collectionView.Frame;

			await CreateHandlerAndAddToWindow<CollectionViewHandler>(collectionView, async handler =>
			{
				await WaitForUIUpdate(frame, collectionView);
				Assert.IsNotType<EmptyViewAdapter>(handler.PlatformView.GetAdapter());

				groups.RemoveAt(0);
				await AssertEventually(() => handler.PlatformView.GetAdapter() is EmptyViewAdapter);

				groups.Add(new());
				await AssertEventually(() => handler.PlatformView.GetAdapter() is not EmptyViewAdapter);

				groups[0].Add("Item 1");
				await AssertEventually(() => handler.PlatformView.GetAdapter().ItemCount == 1);

				groups[0].RemoveAt(0);
				await AssertEventually(() =>
					handler.PlatformView.GetAdapter() is not EmptyViewAdapter &&
					handler.PlatformView.GetAdapter().ItemCount == 0);

				groups.Add(new() { "Item 1", "Item 2" });
				await AssertEventually(() => handler.PlatformView.GetAdapter().ItemCount == 2);

				groups.RemoveAt(1);
				await AssertEventually(() =>
					handler.PlatformView.GetAdapter() is not EmptyViewAdapter &&
					handler.PlatformView.GetAdapter().ItemCount == 0);

				groups.Add(new() { "Item 1", "Item 2" });
				await AssertEventually(() => handler.PlatformView.GetAdapter().ItemCount == 2);

				groups.RemoveAt(0);
				await AssertEventually(() =>
					handler.PlatformView.GetAdapter() is not EmptyViewAdapter &&
					handler.PlatformView.GetAdapter().ItemCount == 2);

				groups.RemoveAt(0);
				await AssertEventually(() => handler.PlatformView.GetAdapter() is EmptyViewAdapter);
			});
		}

		[Fact]
		public async Task GroupedCollectionViewWithHeaderEmptyViewTracksOuterGroupCount()
		{
			SetupBuilder();

			var groups = new ObservableCollection<ObservableCollection<string>>
			{
				new()
			};
			var collectionView = new CollectionView
			{
				IsGrouped = true,
				GroupHeaderTemplate = new DataTemplate(() => new Label { Text = "Group" }),
				ItemsSource = groups,
				EmptyView = new Label { Text = "Empty" }
			};
			var frame = collectionView.Frame;

			await CreateHandlerAndAddToWindow<CollectionViewHandler>(collectionView, async handler =>
			{
				await WaitForUIUpdate(frame, collectionView);
				await AssertEventually(() =>
				{
					var adapter = handler.PlatformView.GetAdapter();
					return adapter is not EmptyViewAdapter && adapter.ItemCount == 1;
				});

				groups.RemoveAt(0);
				await AssertEventually(() => handler.PlatformView.GetAdapter() is EmptyViewAdapter);
			});
		}

		//src/Compatibility/Core/tests/Android/RendererTests.cs
		[Fact(DisplayName = "EmptySource should have a count of zero")]
		[Trait("Category", "CollectionView")]
		public void EmptySourceCountIsZero()
		{
			var emptySource = new EmptySource();
			var count = emptySource.Count;
			Assert.Equal(0, count);
		}

		//src/Compatibility/Core/tests/Android/ObservableItemsSourceTests.cs#L52
		[Fact(DisplayName = "CollectionView with SnapPointsType set should not crash")]
		public async Task SnapPointsDoNotCrashOnOlderAPIs()
		{
			SetupBuilder();

			var collectionView = new CollectionView();

			var itemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Vertical)
			{
				SnapPointsType = SnapPointsType.Mandatory
			};
			collectionView.ItemsLayout = itemsLayout;

			await InvokeOnMainThreadAsync(() =>
			{
				var handler = CreateHandler<CollectionViewHandler>(collectionView);

				var platformView = handler.PlatformView;

				collectionView.Handler = null;
			});
		}

		//src/Compatibility/Core/tests/Android/ObservableItemsSourceTests.cs#L52
		[Fact(DisplayName = "ObservableCollection modifications are reflected after UI thread processes them")]
		public async Task ObservableSourceItemsCountConsistent()
		{
			SetupBuilder();

			var source = new ObservableCollection<string>();
			source.Add("Item 1");
			source.Add("Item 2");
			var ois = ItemsSourceFactory.Create(source, Application.Current, new MockCollectionChangedNotifier());

			Assert.Equal(2, ois.Count);

			source.Add("Item 3");
			var count = 0;
			await InvokeOnMainThreadAsync(() =>
			{
				count = ois.Count;
				Assert.Equal(3, ois.Count);
			});
		}

		[Theory]
		[InlineData(-1)]
		[InlineData(2)]
		[InlineData(int.MaxValue)]
		public void ObservableSourceInvalidIndexReturnsNull(int index)
		{
			SetupBuilder();
			var items = new ObservableCollection<string> { "First", "Second" };
			using var source = new ObservableItemsSource(items, Application.Current, new MockCollectionChangedNotifier());

			Assert.Null(source.ElementAt(index));
			Assert.Equal("First", source.ElementAt(0));
			Assert.Equal("Second", source.ElementAt(1));
		}

		[Fact]
		public async Task ObservableSourceClearedCollectionReturnsNull()
		{
			SetupBuilder();
			await InvokeOnMainThreadAsync(() =>
			{
				var items = new ObservableCollection<string> { "First" };
				using var source = new ObservableItemsSource(items, Application.Current, new MockCollectionChangedNotifier());
				items.Clear();

				Assert.Null(source.ElementAt(0));
				Assert.Equal(0, source.Count);
			});
		}

		[Fact(DisplayName = "CollectionView with SelectionMode None should not have click listeners")]
		public async Task SelectionModeNoneDoesNotSetClickListeners()
		{
			SetupBuilder();

			var collectionView = new CollectionView
			{
				ItemsSource = new[] { "Item 1", "Item 2", "Item 3" },
				SelectionMode = SelectionMode.None
			};

			await InvokeOnMainThreadAsync(() =>
			{
				var handler = CreateHandler<CollectionViewHandler>(collectionView);
				var viewHolder = LayoutAndGetViewHolder(handler.PlatformView);

				Assert.False(viewHolder.ItemView.HasOnClickListeners,
					"Items should not have click listeners when SelectionMode is None");
			});
		}

		[Fact(DisplayName = "CollectionView SelectionMode Single → None removes click listeners")]
		public async Task SelectionModeSingleToNoneRemovesClickListeners()
		{
			SetupBuilder();

			var collectionView = new CollectionView
			{
				ItemsSource = new[] { "Item 1", "Item 2", "Item 3" },
				SelectionMode = SelectionMode.Single
			};

			await InvokeOnMainThreadAsync(() =>
			{
				var handler = CreateHandler<CollectionViewHandler>(collectionView);
				var viewHolder = LayoutAndGetViewHolder(handler.PlatformView);

				Assert.True(viewHolder.ItemView.HasOnClickListeners,
					"Items should have click listeners when SelectionMode is Single");

				collectionView.SelectionMode = SelectionMode.None;

				Assert.False(viewHolder.ItemView.HasOnClickListeners,
					"Items should not have click listeners after changing SelectionMode to None");
			});
		}

		[Fact(DisplayName = "CollectionView SelectionMode None → Single attaches click listeners")]
		public async Task SelectionModeNoneToSingleAttachesClickListeners()
		{
			SetupBuilder();

			var collectionView = new CollectionView
			{
				ItemsSource = new[] { "Item 1", "Item 2", "Item 3" },
				SelectionMode = SelectionMode.None
			};

			await InvokeOnMainThreadAsync(() =>
			{
				var handler = CreateHandler<CollectionViewHandler>(collectionView);
				var viewHolder = LayoutAndGetViewHolder(handler.PlatformView);

				Assert.False(viewHolder.ItemView.HasOnClickListeners,
					"Items should not have click listeners when SelectionMode is None");

				collectionView.SelectionMode = SelectionMode.Single;

				Assert.True(viewHolder.ItemView.HasOnClickListeners,
					"Items should have click listeners after changing SelectionMode from None to Single");
			});
		}

		[Fact(DisplayName = "CollectionView SelectionMode Single → Multiple keeps click listeners")]
		public async Task SelectionModeSingleToMultipleKeepsClickListeners()
		{
			SetupBuilder();

			var collectionView = new CollectionView
			{
				ItemsSource = new[] { "Item 1", "Item 2", "Item 3" },
				SelectionMode = SelectionMode.Single
			};

			await InvokeOnMainThreadAsync(() =>
			{
				var handler = CreateHandler<CollectionViewHandler>(collectionView);
				var viewHolder = LayoutAndGetViewHolder(handler.PlatformView);

				Assert.True(viewHolder.ItemView.HasOnClickListeners,
					"Items should have click listeners when SelectionMode is Single");

				collectionView.SelectionMode = SelectionMode.Multiple;

				Assert.True(viewHolder.ItemView.HasOnClickListeners,
					"Items should still have click listeners after changing SelectionMode from Single to Multiple");
			});
		}

		[Theory]
		[MemberData(nameof(SafeAreaItemViewTypes))]
		public async Task RecyclerItemWithoutExplicitSafeAreaEdgesDoesNotUseInsetListener(System.Type itemViewType)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var layout = new Grid();
				var root = CreateRecyclerSafeAreaHierarchy(itemViewType, layout, out var itemView, out _);

				try
				{
					Assert.False(((ISafeAreaView2)layout).HasExplicitSafeAreaEdges);
					Assert.False(MauiWindowInsetListener.ShouldSetMauiWindowInsetListener(itemView));
					Assert.False(MauiWindowInsetListenerExtensions.TrySetMauiWindowInsetListener(itemView, MauiContext.Context));
					Assert.Null(MauiWindowInsetListener.FindListenerForView(itemView));
				}
				finally
				{
					MauiWindowInsetListener.RemoveViewWithLocalListener(root);
				}
			});
		}

		[Theory]
		[MemberData(nameof(SafeAreaItemViewTypes))]
		public async Task RecyclerItemWithExplicitSafeAreaEdgesUsesInsetListener(System.Type itemViewType)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var layout = new Grid
				{
					SafeAreaEdges = SafeAreaEdges.None
				};
				var root = CreateRecyclerSafeAreaHierarchy(itemViewType, layout, out var itemView, out var listener);

				try
				{
					Assert.True(((ISafeAreaView2)layout).HasExplicitSafeAreaEdges);
					Assert.True(MauiWindowInsetListener.ShouldSetMauiWindowInsetListener(itemView));
					Assert.True(MauiWindowInsetListenerExtensions.TrySetMauiWindowInsetListener(itemView, MauiContext.Context));
					Assert.Same(listener, MauiWindowInsetListener.FindListenerForView(itemView));
				}
				finally
				{
					MauiWindowInsetListener.RemoveViewWithLocalListener(root);
				}
			});
		}

		[Theory]
		[MemberData(nameof(SafeAreaItemViewTypes))]
		public async Task RecyclerEmptyViewWithoutExplicitSafeAreaEdgesUsesInsetListener(System.Type itemViewType)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var layout = new Grid();
				var root = CreateRecyclerSafeAreaHierarchy(itemViewType, layout, out var itemView, out var listener, wrapInEmptyView: true);

				try
				{
					Assert.False(((ISafeAreaView2)layout).HasExplicitSafeAreaEdges);
					Assert.True(MauiWindowInsetListener.ShouldSetMauiWindowInsetListener(itemView));
					Assert.True(MauiWindowInsetListenerExtensions.TrySetMauiWindowInsetListener(itemView, MauiContext.Context));
					Assert.Same(listener, MauiWindowInsetListener.FindListenerForView(itemView));
				}
				finally
				{
					MauiWindowInsetListener.RemoveViewWithLocalListener(root);
				}
			});
		}

		[Theory]
		[MemberData(nameof(SafeAreaItemViewTypes))]
		public async Task RecyclerItemSafeAreaRefreshAttachesWhenSafeAreaEdgesBecomesExplicit(System.Type itemViewType)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var layout = new Grid();
				var root = CreateRecyclerSafeAreaHierarchy(itemViewType, layout, out var itemView, out var listener);

				try
				{
					Assert.False(MauiWindowInsetListenerExtensions.TrySetMauiWindowInsetListener(itemView, MauiContext.Context));

					layout.SafeAreaEdges = SafeAreaEdges.None;

					Assert.True(MauiWindowInsetListenerExtensions.RefreshMauiWindowInsetListener(itemView, MauiContext.Context));
					Assert.Same(listener, MauiWindowInsetListener.FindListenerForView(itemView));
				}
				finally
				{
					MauiWindowInsetListener.RemoveViewWithLocalListener(root);
				}
			});
		}

		[Theory]
		[MemberData(nameof(SafeAreaItemViewTypes))]
		public async Task RecyclerItemSafeAreaRefreshResetsWhenSafeAreaEdgesIsCleared(System.Type itemViewType)
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var layout = new Grid
				{
					SafeAreaEdges = SafeAreaEdges.All
				};
				var root = CreateRecyclerSafeAreaHierarchy(itemViewType, layout, out var itemView, out _);

				try
				{
					itemView.SetPadding(1, 2, 3, 4);
					Assert.True(MauiWindowInsetListenerExtensions.TrySetMauiWindowInsetListener(itemView, MauiContext.Context));

					var insets = new WindowInsetsCompat.Builder()
						.SetInsets(WindowInsetsCompat.Type.SystemBars(), AInsets.Of(0, 20, 0, 0))
						.Build();
					((IHandleWindowInsets)itemView).HandleWindowInsets(itemView, insets);
					Assert.NotEqual(2, itemView.PaddingTop);

					layout.ClearValue(Layout.SafeAreaEdgesProperty);

					Assert.False(((ISafeAreaView2)layout).HasExplicitSafeAreaEdges);
					Assert.False(MauiWindowInsetListenerExtensions.RefreshMauiWindowInsetListener(itemView, MauiContext.Context));
					Assert.Null(MauiWindowInsetListener.FindListenerForView(itemView));
					Assert.Equal(1, itemView.PaddingLeft);
					Assert.Equal(2, itemView.PaddingTop);
					Assert.Equal(3, itemView.PaddingRight);
					Assert.Equal(4, itemView.PaddingBottom);
				}
				finally
				{
					MauiWindowInsetListener.RemoveViewWithLocalListener(root);
				}
			});
		}

		[Fact]
		public async Task RecyclerItemSafeAreaEdgesChangeThroughHandlerAppliesAndResetsPadding()
		{
			SetupBuilder();

			Grid itemLayout = null;
			var collectionView = new CollectionView
			{
				ItemsSource = new[] { "Item 1" },
				ItemTemplate = new DataTemplate(() =>
				{
					itemLayout = new Grid
					{
						HeightRequest = 60,
						WidthRequest = 60
					};
					itemLayout.Add(new Label { Text = "Item 1" });
					return itemLayout;
				}),
				HeightRequest = 120,
				WidthRequest = 120
			};
			var frame = collectionView.Frame;

			await CreateHandlerAndAddToWindow<CollectionViewHandler>(collectionView, async handler =>
			{
				await WaitForUIUpdate(frame, collectionView);
				_ = LayoutAndGetViewHolder(handler.PlatformView);

				Assert.NotNull(itemLayout);
				var itemPlatformView = Assert.IsType<LayoutViewGroup>(itemLayout.ToPlatform());
				Assert.NotNull(MauiWindowInsetListener.FindRegisteredListenerForView(itemPlatformView));
				Assert.False(((ISafeAreaView2)itemLayout).HasExplicitSafeAreaEdges);
				Assert.Null(MauiWindowInsetListener.FindListenerForView(itemPlatformView));

				itemPlatformView.SetPadding(1, 2, 3, 4);
				var insets = CreateLeftSystemBarInsetOverlapping(itemPlatformView, 20);

				ViewCompat.DispatchApplyWindowInsets(itemPlatformView, insets);
				Assert.Equal(1, itemPlatformView.PaddingLeft);

				itemLayout.SafeAreaEdges = SafeAreaEdges.All;

				Assert.True(((ISafeAreaView2)itemLayout).HasExplicitSafeAreaEdges);
				Assert.NotNull(MauiWindowInsetListener.FindListenerForView(itemPlatformView));

				ViewCompat.DispatchApplyWindowInsets(itemPlatformView, insets);
				Assert.NotEqual(1, itemPlatformView.PaddingLeft);

				itemLayout.ClearValue(Layout.SafeAreaEdgesProperty);

				Assert.False(((ISafeAreaView2)itemLayout).HasExplicitSafeAreaEdges);
				Assert.Null(MauiWindowInsetListener.FindListenerForView(itemPlatformView));
				Assert.Equal(1, itemPlatformView.PaddingLeft);
				Assert.Equal(2, itemPlatformView.PaddingTop);
				Assert.Equal(3, itemPlatformView.PaddingRight);
				Assert.Equal(4, itemPlatformView.PaddingBottom);

				ViewCompat.DispatchApplyWindowInsets(itemPlatformView, insets);
				Assert.Equal(1, itemPlatformView.PaddingLeft);
			});
		}

		[Fact(DisplayName = "Grouped CollectionView header rebind does not grow logical children")]
		public async Task GroupHeaderRebindDoesNotGrowLogicalChildren()
		{
			SetupBuilder();

			var collectionView = new CollectionView
			{
				IsGrouped = true,
				GroupHeaderTemplate = new DataTemplate(() => new Label { HeightRequest = 30 }),
				ItemTemplate = new DataTemplate(() => new Label { HeightRequest = 30 }),
				ItemsSource = new[]
				{
					new List<string> { "Item 1", "Item 2" },
					new List<string> { "Item 3", "Item 4" },
				}
			};

			await InvokeOnMainThreadAsync(() =>
			{
				var handler = CreateHandler<CollectionViewHandler>(collectionView);
				var viewHolder = LayoutAndGetViewHolder(handler.PlatformView);
				var adapter = handler.PlatformView.GetAdapter();
				var initialCount = ((IElementController)collectionView).LogicalChildren.Count;

				for (var n = 0; n < 5; n++)
				{
					adapter.OnViewRecycled(viewHolder);
					adapter.OnBindViewHolder(viewHolder, 0);
					Assert.Equal(initialCount, ((IElementController)collectionView).LogicalChildren.Count);
				}
			});
		}

		[Fact(DisplayName = "Grouped CollectionView footer rebind does not grow logical children")]
		public async Task GroupFooterRebindDoesNotGrowLogicalChildren()
		{
			const int footerPosition = 2;

			SetupBuilder();

			var collectionView = new CollectionView
			{
				IsGrouped = true,
				GroupFooterTemplate = new DataTemplate(() => new Label { HeightRequest = 30 }),
				ItemTemplate = new DataTemplate(() => new Label { HeightRequest = 30 }),
				ItemsSource = new[]
				{
					new List<string> { "Item 1", "Item 2" },
					new List<string> { "Item 3", "Item 4" },
				}
			};

			await InvokeOnMainThreadAsync(() =>
			{
				var handler = CreateHandler<CollectionViewHandler>(collectionView);
				LayoutAndGetViewHolder(handler.PlatformView);

				var adapter = handler.PlatformView.GetAdapter();
				var footerViewType = adapter.GetItemViewType(footerPosition);
				Assert.Equal(Microsoft.Maui.Controls.Handlers.Items.ItemViewType.GroupFooter, footerViewType);
				var footerHolder = adapter.OnCreateViewHolder(handler.PlatformView, footerViewType);

				adapter.OnBindViewHolder(footerHolder, footerPosition);
				var initialCount = ((IElementController)collectionView).LogicalChildren.Count;

				for (var n = 0; n < 5; n++)
				{
					adapter.OnViewRecycled(footerHolder);
					adapter.OnBindViewHolder(footerHolder, footerPosition);
					Assert.Equal(initialCount, ((IElementController)collectionView).LogicalChildren.Count);
				}
			});
		}

		[Fact(DisplayName = "CollectionView header content update preserves adapter")]
		public async Task HeaderContentUpdatePreservesAdapter()
		{
			var headerTemplate = new DataTemplate(() => new Label());

			var collectionView = new CollectionView
			{
				HeaderTemplate = headerTemplate,
				Header = "Header 1",
				ItemTemplate = new DataTemplate(() => new Label()),
				ItemsSource = new[] { "Item 1", "Item 2" }
			};

			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var handler = CreateHandler<CollectionViewHandler>(collectionView);
				LayoutAndGetViewHolder(handler.PlatformView);

				var adapterBefore = handler.PlatformView.GetAdapter();

				collectionView.Header = "Header 2";

				Assert.Same(adapterBefore, handler.PlatformView.GetAdapter());
			});
		}

		[Fact(DisplayName = "CollectionView footer content update preserves adapter")]
		public async Task FooterContentUpdatePreservesAdapter()
		{
			var footerTemplate = new DataTemplate(() => new Label());

			var collectionView = new CollectionView
			{
				FooterTemplate = footerTemplate,
				Footer = "Footer 1",
				ItemTemplate = new DataTemplate(() => new Label()),
				ItemsSource = new[] { "Item 1", "Item 2" }
			};

			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var handler = CreateHandler<CollectionViewHandler>(collectionView);
				LayoutAndGetViewHolder(handler.PlatformView);

				var adapterBefore = handler.PlatformView.GetAdapter();

				collectionView.Footer = "Footer 2";

				Assert.Same(adapterBefore, handler.PlatformView.GetAdapter());
			});
		}

		[Fact(DisplayName = "CollectionView header template change recreates adapter")]
		public async Task HeaderTemplateChangeRecreatesAdapter()
		{
			var collectionView = new CollectionView
			{
				HeaderTemplate = new DataTemplate(() => new Label()),
				Header = "Header",
				ItemTemplate = new DataTemplate(() => new Label()),
				ItemsSource = new[] { "Item 1", "Item 2" }
			};

			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var handler = CreateHandler<CollectionViewHandler>(collectionView);
				LayoutAndGetViewHolder(handler.PlatformView);

				var adapterBefore = handler.PlatformView.GetAdapter();

				collectionView.HeaderTemplate = new DataTemplate(() => new Label());

				Assert.NotSame(adapterBefore, handler.PlatformView.GetAdapter());
			});
		}

		[Fact(DisplayName = "CollectionView footer template change recreates adapter")]
		public async Task FooterTemplateChangeRecreatesAdapter()
		{
			var collectionView = new CollectionView
			{
				FooterTemplate = new DataTemplate(() => new Label()),
				Footer = "Footer",
				ItemTemplate = new DataTemplate(() => new Label()),
				ItemsSource = new[] { "Item 1", "Item 2" }
			};

			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var handler = CreateHandler<CollectionViewHandler>(collectionView);
				LayoutAndGetViewHolder(handler.PlatformView);

				var adapterBefore = handler.PlatformView.GetAdapter();

				collectionView.FooterTemplate = new DataTemplate(() => new Label());

				Assert.NotSame(adapterBefore, handler.PlatformView.GetAdapter());
			});
		}

		[Fact(DisplayName = "CollectionView with preconfigured HeaderTemplate does not treat initial mapper pass as a template change")]
		public async Task PreconfiguredHeaderTemplateSeedsBaselineOnConnect()
		{
			// Regression test: HeaderProperty and HeaderTemplateProperty share the same mapper action, so a
			// CollectionView that already has a HeaderTemplate set before the handler connects must not be
			// treated as a "template change" on the very first mapper pass (there's no prior snapshot yet).
			var headerTemplate = new DataTemplate(() => new Label());

			var collectionView = new CollectionView
			{
				HeaderTemplate = headerTemplate,
				Header = "Header",
				ItemTemplate = new DataTemplate(() => new Label()),
				ItemsSource = new[] { "Item 1", "Item 2" }
			};

			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var handler = CreateHandler<CollectionViewHandler>(collectionView);
				LayoutAndGetViewHolder(handler.PlatformView);

				var handlerType = typeof(StructuredItemsViewHandler<ReorderableItemsView>);
				var seenField = handlerType.GetField("_headerTemplateSeen", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
				var lastTemplateField = handlerType.GetField("_lastHeaderTemplate", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);

				Assert.NotNull(seenField);
				Assert.NotNull(lastTemplateField);
				Assert.True((bool)seenField.GetValue(handler));
				Assert.Same(headerTemplate, lastTemplateField.GetValue(handler));
			});
		}

		class MockCollectionChangedNotifier : ICollectionChangedNotifier
		{
			public int InsertCount;
			public int RemoveCount;

			public void NotifyDataSetChanged()
			{
			}

			public void NotifyItemChanged(IItemsViewSource source, int startIndex)
			{
			}

			public void NotifyItemInserted(IItemsViewSource source, int startIndex)
			{
				InsertCount += 1;
			}

			public void NotifyItemMoved(IItemsViewSource source, int fromPosition, int toPosition)
			{
			}

			public void NotifyItemRangeChanged(IItemsViewSource source, int start, int end)
			{
			}

			public void NotifyItemRangeInserted(IItemsViewSource source, int startIndex, int count)
			{
			}

			public void NotifyItemRangeRemoved(IItemsViewSource source, int startIndex, int count)
			{
			}

			public void NotifyItemRemoved(IItemsViewSource source, int startIndex)
			{
				RemoveCount += 1;
			}
		}

		// Forces the RecyclerView to measure and lay itself out at 500×500 dp, then
		// returns the ViewHolder at position 0. Centralises boilerplate shared by all
		// click-listener tests so each test stays focused on its assertion.
		static global::AndroidX.RecyclerView.Widget.RecyclerView.ViewHolder LayoutAndGetViewHolder(
			global::AndroidX.RecyclerView.Widget.RecyclerView recyclerView)
		{
			recyclerView.Measure(
				global::Android.Views.View.MeasureSpec.MakeMeasureSpec(500, global::Android.Views.MeasureSpecMode.AtMost),
				global::Android.Views.View.MeasureSpec.MakeMeasureSpec(500, global::Android.Views.MeasureSpecMode.AtMost));
			recyclerView.Layout(0, 0, 500, 500);

			var viewHolder = recyclerView.FindViewHolderForAdapterPosition(0);
			Assert.NotNull(viewHolder);
			return viewHolder!;
		}

		Rect GetCollectionViewCellBounds(IView cellContent)
		{
			if (!cellContent.ToPlatform().IsLoaded())
			{
				throw new System.Exception("The cell is not in the visual tree");
			}

			return cellContent.ToPlatform().GetParentOfType<ItemContentView>().GetBoundingBox();
		}

		FrameLayout CreateRecyclerSafeAreaHierarchy(System.Type itemViewType, ICrossPlatformLayout layout, out AView itemView, out MauiWindowInsetListener listener, bool wrapInEmptyView = false)
		{
			var context = MauiContext.Context;
			var root = new FrameLayout(context);
			var recyclerView = new TestRecyclerView(context);
			itemView = CreateSafeAreaItemView(itemViewType, context, layout);

			root.AddView(recyclerView);

			if (wrapInEmptyView)
			{
				var emptyView = new TestRecyclerEmptyView(context);
				recyclerView.AddView(emptyView);
				emptyView.AddView(itemView);
			}
			else
			{
				recyclerView.AddView(itemView);
			}

			listener = MauiWindowInsetListener.RegisterParentForChildViews(root);

			return root;
		}

		static AView CreateSafeAreaItemView(System.Type itemViewType, Context context, ICrossPlatformLayout layout)
		{
			AView itemView = itemViewType == typeof(LayoutViewGroup)
				? new LayoutViewGroup(context)
				: itemViewType == typeof(ContentViewGroup)
					? new ContentViewGroup(context)
					: throw new System.ArgumentOutOfRangeException(nameof(itemViewType), itemViewType, null);

			((ICrossPlatformLayoutBacking)itemView).CrossPlatformLayout = layout;
			return itemView;
		}

		static WindowInsetsCompat CreateLeftSystemBarInsetOverlapping(AView view, int overlap)
		{
			var location = new int[2];
			view.GetLocationOnScreen(location);
			var leftInset = System.Math.Max(overlap, location[0] + overlap);

			return new WindowInsetsCompat.Builder()
				.SetInsets(WindowInsetsCompat.Type.SystemBars(), AInsets.Of(leftInset, 0, 0, 0))
				.Build();
		}

		class TestRecyclerView : FrameLayout, IMauiRecyclerView
		{
			public TestRecyclerView(Context context) : base(context)
			{
			}
		}

		static async Task WaitForIssue40308Frames(AView view)
		{
			// Include subsequent traversals and requests posted by RequestLayoutIfNeeded.
			for (var frame = 0; frame < 6; frame++)
			{
				var completed = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
				using var callback = new Java.Lang.Runnable(() => view.Post(() => completed.TrySetResult(true)));
				view.PostOnAnimation(callback);
				await completed.Task.WaitAsync(System.TimeSpan.FromSeconds(5));
			}
		}

		static Task<string> ReadIssue40308Logcat() => Task.Run(async () =>
		{
			// Android permits reading this app's own logs without READ_LOGS or adb privileges.
			using var builder = new Java.Lang.ProcessBuilder("/system/bin/logcat", "-d", "-b", "main",
				"-v", "raw", $"--pid={(global::Android.OS.Process.MyPid())}", "*:W");
			builder.RedirectErrorStream(true);
			using var process = builder.Start();
			try
			{
				using var reader = new System.IO.StreamReader(process.InputStream);
				return await reader.ReadToEndAsync().WaitAsync(System.TimeSpan.FromSeconds(5));
			}
			finally
			{
				process.Destroy();
			}
		});

		class TestRecyclerEmptyView : FrameLayout, IMauiRecyclerViewEmptyView
		{
			public TestRecyclerEmptyView(Context context) : base(context)
			{
			}
		}

		class Issue30481Item : INotifyPropertyChanged
		{
			double _percent;

			public Issue30481Item(int index, double percent)
			{
				JobNumber = $"J {index}";
				_percent = percent;
			}

			public string JobNumber { get; }

			public double Percent
			{
				get => _percent;
				set
				{
					if (_percent == value)
						return;

					_percent = value;
					PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Percent)));
				}
			}

			public event PropertyChangedEventHandler PropertyChanged;
		}

		class Issue30481ProgressView : ContentView
		{
			public static readonly BindableProperty ValueProperty =
				BindableProperty.Create(nameof(Value), typeof(double), typeof(Issue30481ProgressView), 0d,
					propertyChanged: (bindable, _, _) => ((Issue30481ProgressView)bindable).UpdateProgressWidth());

			public Issue30481ProgressView()
			{
				var grid = new Grid();
				grid.Add(new BoxView { Color = Colors.Gray, HorizontalOptions = LayoutOptions.Fill });
				Progress = new BoxView { Color = Colors.Green, HorizontalOptions = LayoutOptions.Start };
				grid.Add(Progress);
				Content = grid;
			}

			public BoxView Progress { get; }

			public double Value
			{
				get => (double)GetValue(ValueProperty);
				set => SetValue(ValueProperty, value);
			}

			protected override void OnPropertyChanged(string propertyName = null)
			{
				base.OnPropertyChanged(propertyName);
				if (propertyName == nameof(Width))
					UpdateProgressWidth();
			}

			void UpdateProgressWidth()
			{
				if (Width > 0)
					Progress.WidthRequest = Width * Value / 100;
			}
		}

		public static TheoryData<bool, bool, bool, bool> GroupedSourceLayouts
		{
			get
			{
				var data = new TheoryData<bool, bool, bool, bool>();

				foreach (var header in new[] { false, true })
					foreach (var footer in new[] { false, true })
						foreach (var groupHeader in new[] { false, true })
							foreach (var groupFooter in new[] { false, true })
								data.Add(header, footer, groupHeader, groupFooter);

				return data;
			}
		}

		[Theory(DisplayName = "ObservableGroupedSource resolves every position to the group that owns it")]
		[MemberData(nameof(GroupedSourceLayouts))]
		public async Task GroupedSourceGetGroupAndIndexMatchesGroupContents(bool hasHeader, bool hasFooter, bool hasGroupHeader, bool hasGroupFooter)
		{
			SetupBuilder();

			// Uneven sizes and an empty group in the middle: the previous position-by-position walk
			// returned the empty group's index for positions that belong to the group after it.
			var groups = new ObservableCollection<ObservableCollection<string>>
			{
				new ObservableCollection<string> { "0.0", "0.1", "0.2" },
				new ObservableCollection<string>(),
				new ObservableCollection<string> { "2.0" },
				new ObservableCollection<string> { "3.0", "3.1", "3.2", "3.3", "3.4" },
			};

			await InvokeOnMainThreadAsync(() =>
			{
				var collectionView = new CollectionView
				{
					IsGrouped = true,
					ItemsSource = groups,
					GroupHeaderTemplate = hasGroupHeader ? new DataTemplate(() => new Label()) : null,
					GroupFooterTemplate = hasGroupFooter ? new DataTemplate(() => new Label()) : null,
				};

				// The adapter flips these from the ItemsView's Header/Footer; set them directly here.
				var source = new ObservableGroupedSource(collectionView, new MockCollectionChangedNotifier())
				{
					HasHeader = hasHeader,
					HasFooter = hasFooter
				};

				var expected = ExpectedGroupedPositions(groups, hasHeader, hasFooter, hasGroupHeader, hasGroupFooter);

				Assert.Equal(expected.Count, source.Count);

				for (int position = 0; position < expected.Count; position++)
				{
					var (expectedGroup, expectedIndex, expectedItem, isGroupHeader, isGroupFooter) = expected[position];

					if (source.IsHeader(position) || source.IsFooter(position))
					{
						continue;
					}

					var (group, index) = source.GetGroupAndIndex(position);

					Assert.True(expectedGroup == group && expectedIndex == index,
						$"Position {position}: expected ({expectedGroup}, {expectedIndex}) but got ({group}, {index})");
					Assert.Equal(isGroupHeader, source.IsGroupHeader(position));
					Assert.Equal(isGroupFooter, source.IsGroupFooter(position));
					Assert.Same(expectedItem, source.GetItem(position));
				}
			});
		}

		// Brute-force reference: lays the adapter positions out in order, exactly as the RecyclerView sees them.
		static List<(int group, int index, object item, bool isGroupHeader, bool isGroupFooter)> ExpectedGroupedPositions(
			IList<ObservableCollection<string>> groups, bool hasHeader, bool hasFooter, bool hasGroupHeader, bool hasGroupFooter)
		{
			var positions = new List<(int, int, object, bool, bool)>();

			if (hasHeader)
			{
				positions.Add((0, 0, null, false, false));
			}

			for (int g = 0; g < groups.Count; g++)
			{
				var index = 0;

				if (hasGroupHeader)
				{
					positions.Add((g, index++, groups[g], true, false));
				}

				foreach (var item in groups[g])
				{
					positions.Add((g, index++, item, false, false));
				}

				if (hasGroupFooter)
				{
					positions.Add((g, index, groups[g], false, true));
				}
			}

			if (hasFooter)
			{
				positions.Add((0, 0, null, false, false));
			}

			return positions;
		}

		public static TheoryData<bool, bool, bool, bool, int> SpanLookupLayouts
		{
			get
			{
				var data = new TheoryData<bool, bool, bool, bool, int>();

				foreach (var grouped in new[] { false, true })
					foreach (var header in new[] { false, true })
						foreach (var footer in new[] { false, true })
							foreach (var groupHeaderFooter in new[] { false, true })
								foreach (var span in new[] { 1, 2, 3, 4 })
									data.Add(grouped, header, footer, groupHeaderFooter, span);

				return data;
			}
		}

		[Theory(DisplayName = "GridLayoutSpanSizeLookup answers span index and row exactly like GridLayoutManager's greedy assignment")]
		[MemberData(nameof(SpanLookupLayouts))]
		public async Task GridSpanLookupMatchesGreedySpanAssignment(bool grouped, bool hasHeader, bool hasFooter, bool hasGroupHeaderFooter, int span)
		{
			SetupBuilder();

			// Uneven group sizes (including an empty one) so runs end mid-row and rows straddle full-span items.
			var groups = new ObservableCollection<ObservableCollection<string>>
			{
				new ObservableCollection<string>(Enumerable.Range(0, 7).Select(i => $"0.{i}")),
				new ObservableCollection<string>(),
				new ObservableCollection<string> { "2.0" },
				new ObservableCollection<string>(Enumerable.Range(0, 10).Select(i => $"3.{i}")),
			};

			var collectionView = new CollectionView
			{
				IsGrouped = grouped,
				ItemsSource = grouped ? groups : groups.SelectMany(g => g).ToList(),
				ItemsLayout = new GridItemsLayout(span, ItemsLayoutOrientation.Vertical),
				Header = hasHeader ? "Header" : null,
				Footer = hasFooter ? "Footer" : null,
				GroupHeaderTemplate = hasGroupHeaderFooter ? new DataTemplate(() => new Label()) : null,
				GroupFooterTemplate = hasGroupHeaderFooter ? new DataTemplate(() => new Label()) : null,
			};

			await InvokeOnMainThreadAsync(() =>
			{
				var handler = CreateHandler<CollectionViewHandler>(collectionView);
				var layoutManager = Assert.IsType<GridLayoutManager>(handler.PlatformView.GetLayoutManager());
				var lookup = layoutManager.GetSpanSizeLookup();
				var itemCount = handler.PlatformView.GetAdapter().ItemCount;

				Assert.True(itemCount > 0);

				// Reference: the greedy assignment GridLayoutManager performs from GetSpanSize alone.
				var spanUsed = 0;
				var row = 0;

				for (int position = 0; position < itemCount; position++)
				{
					var size = lookup.GetSpanSize(position);

					if (spanUsed + size > span)
					{
						spanUsed = 0;
						row++;
					}

					Assert.True(lookup.GetSpanIndex(position, span) == spanUsed,
						$"span index at {position}: expected {spanUsed}, got {lookup.GetSpanIndex(position, span)}");
					Assert.True(lookup.GetSpanGroupIndex(position, span) == row,
						$"row at {position}: expected {row}, got {lookup.GetSpanGroupIndex(position, span)}");

					spanUsed += size;

					if (spanUsed == span)
					{
						spanUsed = 0;
						row++;
					}
				}

				collectionView.Handler = null;
			});
		}

		[Fact(DisplayName = "GridLayoutSpanSizeLookup follows data changes made to a grouped source")]
		public async Task GridSpanLookupTracksGroupedSourceChanges()
		{
			SetupBuilder();

			var groups = new ObservableCollection<ObservableCollection<string>>
			{
				new ObservableCollection<string> { "0.0", "0.1", "0.2" },
				new ObservableCollection<string> { "1.0", "1.1" },
			};

			var collectionView = new CollectionView
			{
				IsGrouped = true,
				ItemsSource = groups,
				ItemsLayout = new GridItemsLayout(2, ItemsLayoutOrientation.Vertical),
				GroupHeaderTemplate = new DataTemplate(() => new Label()),
			};

			await InvokeOnMainThreadAsync(async () =>
			{
				var handler = CreateHandler<CollectionViewHandler>(collectionView);
				var lookup = ((GridLayoutManager)handler.PlatformView.GetLayoutManager()).GetSpanSizeLookup();

				// [H0][0.0 0.1][0.2 _][H1][1.0 1.1] → position 4 (H1) is on row 3
				Assert.Equal(3, lookup.GetSpanGroupIndex(4, 2));

				groups[0].Add("0.3");
				await Task.Yield();

				// [H0][0.0 0.1][0.2 0.3][H1][1.0 1.1] → H1 moved to position 5, still row 3; 0.3 at position 4, span index 1
				Assert.Equal(3, lookup.GetSpanGroupIndex(5, 2));
				Assert.Equal(1, lookup.GetSpanIndex(4, 2));

				groups.Insert(0, new ObservableCollection<string> { "n.0" });
				await Task.Yield();

				// [Hn][n.0 _][H0]... → H0 at position 2, row 2
				Assert.Equal(2, lookup.GetSpanGroupIndex(2, 2));

				collectionView.Handler = null;
			});
		}
	}
}
