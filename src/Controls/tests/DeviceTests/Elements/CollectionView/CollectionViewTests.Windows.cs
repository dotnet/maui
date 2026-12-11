using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Linq;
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
		[Fact]
		public async Task CollectionView2HorizontalGroupHeaderAlignmentDoesNotOverrideNewerItemScroll()
		{
			SetupBuilderCollectionView2();

			const int groupSize = 5;
			var groups = Enumerable.Range(0, 16)
				.Select(_ => new[] { 56d, 96d, 144d, 56d, 96d }).ToArray();
			var collectionView = new CollectionView
			{
				WidthRequest = 300,
				HeightRequest = 120,
				IsGrouped = true,
				ItemsSource = groups,
				ItemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Horizontal),
				ItemSizingStrategy = ItemSizingStrategy.MeasureAllItems,
				ItemTemplate = new Controls.DataTemplate(() =>
				{
					var item = new Label { Text = "Item" };
					item.SetBinding(VisualElement.WidthRequestProperty, ".");
					return item;
				}),
				GroupHeaderTemplate = new Controls.DataTemplate(() => new Label { WidthRequest = 48, Text = "Group" })
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
			{
				var native = Assert.IsType<MauiItemsView>(handler.PlatformView);
				await AssertEventually(() => native.ScrollViewerControl is { ViewportWidth: > 0 } viewer &&
					viewer.ScrollableWidth > 2 * viewer.ViewportWidth);
				var scroll = native.ScrollViewerControl;
				const int nextGroup = 5;
				const int nextHeaderIndex = nextGroup * (groupSize + 1);

				// Put the target well to the left without first requiring another group-header correction.
				Assert.True(scroll.ChangeView(scroll.ScrollableWidth, null, null, disableAnimation: true));
				await AssertEventually(() => scroll.HorizontalOffset > scroll.ScrollableWidth / 2);
				await DrainDispatcher();
				Assert.Null(native.ItemsRepeaterControl.TryGetElement(nextHeaderIndex));
				double previousOffset = scroll.HorizontalOffset;

				var itemRequested = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
				scroll.ViewChanged += OnHeaderScrollCompleted;
				try
				{
					collectionView.ScrollToGroup(nextGroup, animate: false);
					await itemRequested.Task.WaitAsync(TimeSpan.FromSeconds(5));
					await AssertEventually(() => IsAligned(nextHeaderIndex - 1), timeout: 5000);
					await DrainDispatcher();
					Assert.True(IsAligned(nextHeaderIndex - 1));
					var supersededHeader = Assert.IsAssignableFrom<FrameworkElement>(native.ItemsRepeaterControl.TryGetElement(nextHeaderIndex));
					Assert.InRange(supersededHeader.TransformToVisual(scroll).TransformPoint(default).X, 2, scroll.ViewportWidth);
				}
				finally
				{
					scroll.ViewChanged -= OnHeaderScrollCompleted;
				}

				void OnHeaderScrollCompleted(object sender, Microsoft.UI.Xaml.Controls.ScrollViewerViewChangedEventArgs args)
				{
					if (args.IsIntermediate || scroll.HorizontalOffset >= previousOffset - 1)
						return;

					// The handler queues the header correction on the same final ViewChanged, before this listener.
					scroll.ViewChanged -= OnHeaderScrollCompleted;
					collectionView.ScrollTo(groupSize - 1, nextGroup - 1, ScrollToPosition.Start, animate: false);
					scroll.UpdateLayout();
					itemRequested.SetResult();
				}

				bool IsAligned(int index) =>
					native.ItemsRepeaterControl?.TryGetElement(index) is FrameworkElement { ActualWidth: > 0 } item &&
					Math.Abs(item.TransformToVisual(scroll).TransformPoint(default).X) <= 1;

				Task DrainDispatcher()
				{
					var idle = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
					Assert.True(scroll.DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () => idle.SetResult()));
					return idle.Task.WaitAsync(TimeSpan.FromSeconds(5));
				}
			});
		}

		[Fact]
		public async Task CollectionView2AlignedGroupHeaderDoesNotOverrideLaterNativeScroll()
		{
			SetupBuilderCollectionView2();
			var collectionView = new CollectionView
			{
				WidthRequest = 300,
				HeightRequest = 120,
				IsGrouped = true,
				ItemsSource = new[] { Enumerable.Range(0, 20).ToArray() },
				ItemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Horizontal),
				ItemTemplate = new Controls.DataTemplate(() => new Label { WidthRequest = 60, Text = "Item" }),
				GroupHeaderTemplate = new Controls.DataTemplate(() => new Label { WidthRequest = 80, Text = "Group" })
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
			{
				var native = Assert.IsType<MauiItemsView>(handler.PlatformView);
				await AssertEventually(() => native.ScrollViewerControl is { ScrollableWidth: > 30 } &&
					native.ItemsRepeaterControl.TryGetElement(0) is FrameworkElement { ActualWidth: > 30 });
				var scroll = native.ScrollViewerControl;
				Assert.Equal(0, scroll.HorizontalOffset);

				collectionView.ScrollToGroup(0, animate: false);
				await DrainDispatcher();
				var completed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
				scroll.ViewChanged += OnScrollCompleted;
				try
				{
					Assert.True(scroll.ChangeView(30, null, null, disableAnimation: true));
					await completed.Task.WaitAsync(TimeSpan.FromSeconds(5));
					await DrainDispatcher();
					var header = Assert.IsAssignableFrom<FrameworkElement>(native.ItemsRepeaterControl.TryGetElement(0));
					Assert.InRange(header.TransformToVisual(scroll).TransformPoint(default).X, -31, -29);
					Assert.InRange(scroll.HorizontalOffset, 29, 31);
				}
				finally
				{
					scroll.ViewChanged -= OnScrollCompleted;
				}

				void OnScrollCompleted(object sender, Microsoft.UI.Xaml.Controls.ScrollViewerViewChangedEventArgs args)
				{
					if (!args.IsIntermediate && Math.Abs(scroll.HorizontalOffset - 30) < 1)
						completed.TrySetResult();
				}

				Task DrainDispatcher()
				{
					var idle = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
					Assert.True(scroll.DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () => idle.SetResult()));
					return idle.Task.WaitAsync(TimeSpan.FromSeconds(5));
				}
			});
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(false, true)]
		[InlineData(true, false)]
		[InlineData(true, true)]
		public async Task CollectionView2ScrollToGroupAlignsEmptyGroupHeader(bool byObject, bool animate)
		{
			SetupBuilderCollectionView2();

			var first = Enumerable.Range(0, 30).ToArray();
			var empty = Array.Empty<int>();
			var last = Enumerable.Range(30, 30).ToArray();
			var collectionView = new CollectionView
			{
				WidthRequest = 300,
				HeightRequest = 240,
				IsGrouped = true,
				ItemsSource = new[] { first, empty, last },
				ItemTemplate = new Controls.DataTemplate(() => new Label { HeightRequest = 48, Text = "Item" }),
				GroupHeaderTemplate = new Controls.DataTemplate(() => new Label { HeightRequest = 32, Text = "Group" })
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
			{
				var native = Assert.IsType<MauiItemsView>(handler.PlatformView);
				await AssertEventually(() => native.ScrollViewerControl is { ScrollableHeight: > 0 } &&
					native.ItemsRepeaterControl.TryGetElement(0) is FrameworkElement { IsLoaded: true, ActualHeight: > 0 });
				var scroll = native.ScrollViewerControl;
				var repeater = native.ItemsRepeaterControl;
				int emptyHeaderIndex = first.Length + 1;
				Assert.Null(repeater.TryGetElement(emptyHeaderIndex));

				var scrollCompleted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
				scroll.ViewChanged += OnScrollCompleted;
				try
				{
					if (byObject)
						collectionView.ScrollToGroup(empty, animate);
					else
						collectionView.ScrollToGroup(1, animate);

					await scrollCompleted.Task.WaitAsync(TimeSpan.FromSeconds(5));
					await AssertEventually(() =>
						scroll.VerticalOffset > 1 && scroll.VerticalOffset < scroll.ScrollableHeight - 1 &&
						repeater.TryGetElement(emptyHeaderIndex) is FrameworkElement { IsLoaded: true, ActualHeight: > 0 } header &&
						Math.Abs(header.TransformToVisual(scroll).TransformPoint(default).Y) <= 1, timeout: 5000);
				}
				finally
				{
					scroll.ViewChanged -= OnScrollCompleted;
				}

				var context = Assert.IsType<ItemTemplateContext2>(repeater.ItemsSourceView.GetAt(emptyHeaderIndex));
				Assert.True(context.IsHeader);
				Assert.Same(empty, context.Item);

				void OnScrollCompleted(object sender, Microsoft.UI.Xaml.Controls.ScrollViewerViewChangedEventArgs args)
				{
					if (!args.IsIntermediate && scroll.VerticalOffset > 1)
						scrollCompleted.TrySetResult();
				}
			});
		}

		[Theory]
		[InlineData(global::Windows.System.VirtualKey.Right, 40d)]
		[InlineData(global::Windows.System.VirtualKey.A, 0d)]
		public async Task CollectionView2OnlyNavigationKeysCancelQueuedGroupHeaderAlignment(global::Windows.System.VirtualKey key, double expectedOffset)
		{
			SetupBuilderCollectionView2();
			var collectionView = new CollectionView
			{
				WidthRequest = 300,
				HeightRequest = 120,
				IsGrouped = true,
				ItemsSource = new[] { Enumerable.Range(0, 20).ToArray() },
				ItemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Horizontal),
				ItemTemplate = new Controls.DataTemplate(() => new Label { WidthRequest = 60, Text = "Item" }),
				GroupHeaderTemplate = new Controls.DataTemplate(() => new Label { WidthRequest = 80, Text = "Group" })
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
			{
				var native = Assert.IsType<MauiItemsView>(handler.PlatformView);
				await AssertEventually(() => native.ScrollViewerControl is { ScrollableWidth: > 40 } &&
					native.ItemsRepeaterControl.TryGetElement(0) is FrameworkElement { ActualWidth: > 40 });
				var scroll = native.ScrollViewerControl;
				Assert.True(scroll.ChangeView(20, null, null, disableAnimation: true));
				await AssertEventually(() => Math.Abs(scroll.HorizontalOffset - 20) <= 1);
				await DrainDispatcher();
				Assert.True(IsHeaderAt(-20));

				var newerScroll = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
				var replacementCompleted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
				scroll.ViewChanged += OnHeaderScrollCompleted;
				scroll.ViewChanged += OnReplacementCompleted;
				try
				{
					collectionView.ScrollToGroup(0, animate: false);
					Assert.True(await newerScroll.Task.WaitAsync(TimeSpan.FromSeconds(5)));
					await replacementCompleted.Task.WaitAsync(TimeSpan.FromSeconds(5));
					await AssertEventually(() => Math.Abs(scroll.HorizontalOffset - expectedOffset) <= 1);
					await DrainDispatcher();
					Assert.InRange(scroll.HorizontalOffset, expectedOffset - 1, expectedOffset + 1);
					Assert.True(IsHeaderAt(-expectedOffset));
				}
				finally
				{
					scroll.ViewChanged -= OnHeaderScrollCompleted;
					scroll.ViewChanged -= OnReplacementCompleted;
				}

				void OnHeaderScrollCompleted(object sender, Microsoft.UI.Xaml.Controls.ScrollViewerViewChangedEventArgs args)
				{
					if (args.IsIntermediate || Math.Abs(scroll.HorizontalOffset) > 1)
						return;

					// The handler queues its correction before this listener sees the final ViewChanged.
					scroll.ViewChanged -= OnHeaderScrollCompleted;
					handler.CancelHeaderAlignmentForNavigationKey(key);
					bool moved = scroll.ChangeView(40, null, null, disableAnimation: true);
					scroll.UpdateLayout();
					newerScroll.SetResult(moved);
				}

				void OnReplacementCompleted(object sender, Microsoft.UI.Xaml.Controls.ScrollViewerViewChangedEventArgs args)
				{
					if (!args.IsIntermediate && Math.Abs(scroll.HorizontalOffset - 40) <= 1)
						replacementCompleted.TrySetResult();
				}

				bool IsHeaderAt(double offset) =>
					native.ItemsRepeaterControl.TryGetElement(0) is FrameworkElement { ActualWidth: > 0 } header &&
					Math.Abs(header.TransformToVisual(scroll).TransformPoint(default).X - offset) <= 1;

				Task DrainDispatcher()
				{
					var idle = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
					Assert.True(scroll.DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () => idle.SetResult()));
					return idle.Task.WaitAsync(TimeSpan.FromSeconds(5));
				}
			});
		}

		[Theory]
		[InlineData(SnapPointsType.None, false)]
		[InlineData(SnapPointsType.MandatorySingle, false)]
		[InlineData(SnapPointsType.MandatorySingle, true)]
		public async Task CollectionView2ScrollToGroupRealizesNeighborsAfterDistantGridJumps(SnapPointsType snapPoints, bool animate)
		{
			SetupBuilderCollectionView2();

			const int groupSize = 10;
			var groups = Enumerable.Range(0, 18)
				.Select(group => Enumerable.Range(0, groupSize).Select(item => $"{group}: {item}").ToArray())
				.ToList<object>();
			groups.Insert(1, null);
			var collectionView = new CollectionView
			{
				WidthRequest = 300,
				HeightRequest = 240,
				IsGrouped = true,
				ItemsSource = groups,
				ItemsLayout = new GridItemsLayout(2, ItemsLayoutOrientation.Vertical) { SnapPointsType = snapPoints },
				ItemTemplate = new Controls.DataTemplate(() => new Label { HeightRequest = 50, Text = "Item" }),
				GroupHeaderTemplate = new Controls.DataTemplate(() => new Label { HeightRequest = 32, Text = "Group" })
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
			{
				var native = Assert.IsType<MauiItemsView>(handler.PlatformView);
				await AssertEventually(() => native.ScrollViewerControl is { ScrollableHeight: > 0 });
				var scroll = native.ScrollViewerControl;
				const int distantGroup = 12;
				int distantHeader = distantGroup * (groupSize + 1);

				foreach (var (sourceIndex, headerIndex) in new[] { (distantGroup + 1, distantHeader), (0, 0) })
				{
					collectionView.ScrollToGroup(sourceIndex, animate);
					await AssertEventually(() =>
					{
						var repeater = native.ItemsRepeaterControl;
						return repeater?.TryGetElement(headerIndex) is FrameworkElement { ActualHeight: > 0 } header &&
							Math.Abs(header.TransformToVisual(scroll).TransformPoint(default).Y) <= 1 &&
							HasVisibleNeighbor(headerIndex + 1) && HasVisibleNeighbor(headerIndex + 2) &&
							HasVisibleNeighbor(headerIndex + 7) && HasVisibleNeighbor(headerIndex + 8);

						bool HasVisibleNeighbor(int index)
						{
							if (repeater.TryGetElement(index) is not FrameworkElement { ActualHeight: > 0, ActualWidth: > 0 } item)
								return false;

							double top = item.TransformToVisual(scroll).TransformPoint(default).Y;
							return top > 0 && top + item.ActualHeight <= scroll.ViewportHeight + 1;
						}
					});
				}
			});
		}

		[Fact]
		public async Task CollectionView2ScrollToGroupedItemUsesUpdatedRanges()
		{
			SetupBuilderCollectionView2();

			var first = new ObservableCollection<string>(Enumerable.Range(0, 20).Select(i => $"First {i}"));
			var second = new ObservableCollection<string>(Enumerable.Range(0, 20).Select(i => $"Second {i}"));
			var collectionView = new CollectionView
			{
				HeightRequest = 240,
				IsGrouped = true,
				ItemsSource = new System.Collections.IEnumerable[] { first, second, first.ToArray() },
				ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset,
				ItemTemplate = new Controls.DataTemplate(() => new Label { HeightRequest = 50, Text = "Item" }),
				GroupHeaderTemplate = new Controls.DataTemplate(() => new Label { HeightRequest = 32, Text = "Group" }),
				GroupFooterTemplate = new Controls.DataTemplate(() => new Label { HeightRequest = 32, Text = "End of group" })
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
			{
				var native = Assert.IsType<MauiItemsView>(handler.PlatformView);
				await AssertEventually(() => native.ScrollViewerControl is { ScrollableHeight: > 0 });
				var scroll = native.ScrollViewerControl;

				first.Insert(0, "Inserted");
				collectionView.ScrollTo(12, 1, ScrollToPosition.Start, animate: false);
				await AssertEventually(() => IsAligned(first.Count + 3 + 12));

				first.RemoveAt(0);
				collectionView.ScrollTo(second[4], second, ScrollToPosition.Start, animate: false);
				await AssertEventually(() => IsAligned(first.Count + 3 + 4));

				double previousOffset = scroll.VerticalOffset;
				collectionView.ScrollTo(second.Count, 1, ScrollToPosition.Start, animate: false);
				native.UpdateLayout();
				await Task.Yield();
				Assert.InRange(scroll.VerticalOffset - previousOffset, -1, 1);

				bool IsAligned(int index) =>
					native.ItemsRepeaterControl?.TryGetElement(index) is FrameworkElement { ActualHeight: > 0 } item &&
					Math.Abs(item.TransformToVisual(scroll).TransformPoint(default).Y) <= 1;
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