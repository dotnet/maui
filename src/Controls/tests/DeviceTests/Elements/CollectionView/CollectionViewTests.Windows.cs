using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Handlers.Items;
using Microsoft.Maui.Controls.Handlers.Items2;
using Microsoft.Maui.Controls.Platform;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Platform;
using Microsoft.UI.Xaml;
using Xunit;
using static Microsoft.Maui.DeviceTests.AssertHelpers;
using WSetter = Microsoft.UI.Xaml.Setter;

namespace Microsoft.Maui.DeviceTests
{
	public partial class CollectionViewTests
	{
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

			var (nativeItem, child) = await InvokeOnMainThreadAsync(() =>
			{
				var child = new UI.Xaml.Controls.Button { Content = "Native child" };
				var nativeItem = new UI.Xaml.Controls.ItemContainer { Child = child };
				var createdHandler = CreateHandler<CollectionViewHandler2>(collectionView);
				Assert.Null(((MauiItemsView)createdHandler.PlatformView).ItemsRepeaterControl);
				collectionView.ItemTemplate = null;
				collectionView.ItemsSource = new[] { nativeItem };
				Assert.Null(createdHandler.PlatformView.ItemTemplate);
				return (nativeItem, child);
			});

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async windowHandler =>
			{
				await AssertEventually(() =>
					windowHandler.PlatformView.GetChildren<UI.Xaml.Controls.ItemsRepeater>()
						.FirstOrDefault()?.TryGetElement(0) is { } element &&
					ReferenceEquals(nativeItem, element));
				Assert.Same(child, nativeItem.Child);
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
	}
}