using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using CoreGraphics;
using Foundation;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Handlers.Compatibility;
using Microsoft.Maui.Controls.Handlers.Items2;
using Microsoft.Maui.DeviceTests.Stubs;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform;
using UIKit;
using Xunit;
using static Microsoft.Maui.DeviceTests.AssertHelpers;

namespace Microsoft.Maui.DeviceTests
{
	public partial class CarouselViewTests
	{
		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task ScrolledDoesNotReportLayoutOnlyItems(bool loop)
		{
			return InvokeOnMainThreadAsync(() =>
			{
				var carousel = new CarouselView { Loop = loop, ItemsSource = new[] { 1, 2 } };
				var layout = new LayoutWithUnrealizedItem();
				using var controller = new CarouselViewController2(carousel, layout);
				var collectionView = controller.CollectionView;
				collectionView.Frame = new CGRect(0, 0, 300, 200);
				Assert.False(collectionView.Bounds.IsEmpty);
				Assert.Empty(collectionView.IndexPathsForVisibleItems);
				Assert.Empty(collectionView.VisibleCells);

				layout.ReportItem = true;
				int? firstVisibleItemIndex = null;
				carousel.Scrolled += (_, args) => firstVisibleItemIndex = args.FirstVisibleItemIndex;
				var delegator = Assert.IsType<CarouselViewDelegator2>(collectionView.Delegate);
				delegator.Scrolled(collectionView);

				Assert.Equal<int?>(-1, firstVisibleItemIndex);
			});
		}

		sealed class LayoutWithUnrealizedItem : UICollectionViewFlowLayout
		{
			public bool ReportItem { get; set; }

			public override UICollectionViewLayoutAttributes[] LayoutAttributesForElementsInRect(CGRect rect)
			{
				if (!ReportItem)
					return Array.Empty<UICollectionViewLayoutAttributes>();

				using var index = NSIndexPath.FromItemSection(0, 0);
				var item = UICollectionViewLayoutAttributes.CreateForCell(index);
				item.Frame = rect;
				return new[] { item };
			}
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(false, true)]
		[InlineData(true, false)]
		[InlineData(true, true)]
		public async Task TemplateSelectorPreservesCellWhenMeasureIsInvalidated(bool loop, bool createsNewTemplates)
		{
			EnsureHandlerCreated(builder =>
			{
				builder.ConfigureMauiHandlers(handlers =>
				{
					handlers.AddHandler<CarouselView, CarouselViewHandler2>();
					handlers.AddHandler<Label, LabelHandler>();
				});
			});

			var carouselView = new CarouselView
			{
				Loop = loop,
				HeightRequest = 200,
				WidthRequest = 300,
				ItemsSource = new[] { 1, 2 },
				ItemTemplate = createsNewTemplates
					? new NewCarouselTemplateSelector()
					: new CustomDataTemplateSelectorSelector
					{
						Template1 = new DataTemplate(() => new Label { Text = "Item 1" }),
						Template2 = new DataTemplate(() => new Label { Text = "Item 2" })
					}
			};

			await CreateHandlerAndAddToWindow<CarouselViewHandler2>(carouselView, async handler =>
			{
				var controller = Assert.IsType<CarouselViewController2>(handler.Controller);
				var collectionView = controller.CollectionView;
				using var indexPath = Foundation.NSIndexPath.FromItemSection(loop ? 1 : 0, 0);

				await AssertEventually(() => controller.InitialPositionSet &&
					collectionView.CellForItem(indexPath) is TemplatedCell2,
					message: "The first carousel item was not displayed.");

				var cell = Assert.IsAssignableFrom<TemplatedCell2>(collectionView.CellForItem(indexPath));
				var label = Assert.IsType<Label>(cell.PlatformHandler.VirtualView);
				Assert.Equal("Item 1", label.Text);
				var reuseIdentifier = cell.ReuseIdentifier;

				label.Text = "Item 1 with updated content";
				((IPlatformMeasureInvalidationController)cell).InvalidateMeasure();
				((IPlatformMeasureInvalidationController)collectionView).InvalidateMeasure(isPropagating: true);
				Assert.True(cell.MeasureInvalidated);

				controller.ViewWillLayoutSubviews();
				collectionView.LayoutIfNeeded();

				Assert.Same(cell, collectionView.CellForItem(indexPath));
				Assert.Equal(reuseIdentifier, cell.ReuseIdentifier);
				Assert.Equal("Item 1 with updated content", label.Text);
				Assert.Equal(1, label.BindingContext);

				carouselView.Position = 1;
				using var nextIndexPath = Foundation.NSIndexPath.FromItemSection(loop ? 2 : 1, 0);
				await AssertEventually(() =>
					collectionView.CellForItem(nextIndexPath) is TemplatedCell2 nextCell &&
					nextCell.PlatformHandler?.VirtualView is Label { Text: "Item 2" } &&
					carouselView.CurrentItem is 2,
					message: "The second carousel template was not displayed after scrolling.");
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task DetachedCarouselPreservesNativeItemIndexMapping(bool loop)
		{
			SetupBuilder();
			var carousel = new CarouselView
			{
				Loop = loop,
				HeightRequest = 200,
				WidthRequest = 300,
				ItemsSource = new[] { 1, 2 },
				ItemTemplate = new DataTemplate(() => new Label())
			};

			await CreateHandlerAndAddToWindow<CarouselViewHandler2>(carousel, async handler =>
			{
				var controller = Assert.IsType<CarouselViewController2>(handler.Controller);
				await AssertEventually(() => controller.InitialPositionSet);
				var expectedIndices = loop ? new[] { 1, 0, 1, 0 } : new[] { 0, 1 };

				for (int i = 0; i < expectedIndices.Length; i++)
				{
					using var index = Foundation.NSIndexPath.FromItemSection(i, 0);
					Assert.Equal(expectedIndices[i], controller.GetIndexFromIndexPath(index));
				}

				controller.CollectionView.RemoveFromSuperview();
				Assert.Null(controller.CollectionView.Window);

				for (int i = 0; i < expectedIndices.Length; i++)
				{
					using var index = Foundation.NSIndexPath.FromItemSection(i, 0);
					Assert.Equal(expectedIndices[i], controller.GetIndexFromIndexPath(index));
				}
			});
		}

		sealed class NewCarouselTemplateSelector : DataTemplateSelector
		{
			protected override DataTemplate OnSelectTemplate(object item, BindableObject container)
				=> new DataTemplate(() => new Label { Text = $"Item {item}" });
		}

		void SetupBuilderForDetachedItemsSourceReplacement()
		{
			EnsureHandlerCreated(builder =>
			{
				builder.ConfigureMauiHandlers(handlers =>
				{
					handlers.AddHandler(typeof(Toolbar), typeof(ToolbarHandler));
					handlers.AddHandler(typeof(NavigationPage), typeof(NavigationRenderer));
					handlers.AddHandler<Page, PageHandler>();
					handlers.AddHandler<Window, WindowHandlerStub>();
					handlers.AddHandler<CarouselView, CarouselViewHandler2>();
					handlers.AddHandler<IContentView, ContentViewHandler>();
					handlers.AddHandler<Grid, LayoutHandler>();
					handlers.AddHandler<Label, LabelHandler>();
				});
			});
		}

		// Reproduces https://github.com/dotnet/maui/issues/36602:
		// While a CarouselView using CarouselViewHandler2 is detached (navigated away from),
		// replacing its ItemsSource and setting a new CurrentItem must NOT be overridden by the
		// stale Position value once the CarouselView is reattached.
		[Fact(DisplayName = "CarouselView Honors CurrentItem Over Stale Position After Detached ItemsSource Replacement")]
		public async Task CarouselViewHonorsCurrentItemOverStalePositionAfterDetachedItemsSourceReplacement()
		{
			SetupBuilderForDetachedItemsSourceReplacement();

			var catalogA = new List<string> { "A0", "A1", "A2", "A3", "A4" };
			var catalogB = new List<string> { "B0", "B1", "B2", "B3", "B4" };

			var indicator = new IndicatorView();
			var carouselView = new CarouselView
			{
				ItemsSource = catalogA,
				ItemTemplate = new DataTemplate(() => new Label()),
				IndicatorView = indicator
			};

			var navPage = new NavigationPage(new ContentPage { Content = carouselView });

			await CreateHandlerAndAddToWindow<WindowHandlerStub>(new Window(navPage), async _ =>
			{
				// Establish the initial, valid selection: Position 3 / CurrentItem "A3".
				carouselView.Position = 3;
				carouselView.CurrentItem = "A3";

				await AssertEventually(
					() => carouselView.Position == 3 && (string)carouselView.CurrentItem == "A3",
					message: "Initial CarouselView state failed to synchronize to Position 3 / CurrentItem A3");

				// Navigate away — this detaches the CarouselView's native view from the window.
				await navPage.PushAsync(new ContentPage { Content = new Label { Text = "Away" } });

				// While detached, replace ItemsSource with catalog B and select "B1" via CurrentItem.
				// Position is intentionally left untouched (still 3), mirroring the real-world scenario.
				carouselView.ItemsSource = catalogB;
				carouselView.CurrentItem = "B1";

				// Navigate back — this reattaches the CarouselView's native view and triggers position sync.
				await navPage.PopAsync();

				await AssertEventually(
					() => carouselView.Position == 1 && (string)carouselView.CurrentItem == "B1",
					timeout: 3000,
					message: "CarouselView did not resolve CurrentItem 'B1' at Position 1 after reattaching; " +
						$"actual Position={carouselView.Position}, CurrentItem={carouselView.CurrentItem}");

				// Expected (fixed behavior): CurrentItem "B1" wins, Position resolves to 1, and the
				// linked IndicatorView stays in sync. Regressed behavior restores stale Position 3,
				// which would make CurrentItem resolve to "B3" instead.
				Assert.Equal("B1", carouselView.CurrentItem);
				Assert.Equal(1, carouselView.Position);
				Assert.Equal(1, indicator.Position);
			});
		}

		[Theory]
		[InlineData(false, ScrollToPosition.Center, false)]
		[InlineData(true, ScrollToPosition.Center, false)]
		[InlineData(true, ScrollToPosition.Center, true)]
		[InlineData(true, ScrollToPosition.MakeVisible, false)]
		public async Task ScrollToItemWithLoopDisplaysRequestedItem(bool animate, ScrollToPosition alignment, bool replaceByIndex)
		{
			SetupBuilder();

			var items = Enumerable.Range(0, 17).Select(_ => new object()).ToArray();
			const int targetIndex = 8;
			var carousel = new CarouselView
			{
				Loop = true,
				HeightRequest = 100,
				WidthRequest = 300,
				ItemsSource = items,
				ItemTemplate = new DataTemplate(() => new Label())
			};
			if (replaceByIndex)
				carousel.ItemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Vertical);

			await CreateHandlerAndAddToWindow<CarouselViewHandler2>(carousel, async handler =>
			{
				var controller = Assert.IsType<CarouselViewController2>(handler.Controller);
				var collectionView = controller.CollectionView;
				using var firstIndexPath = Foundation.NSIndexPath.FromItemSection(1, 0);
				await AssertEventually(() => controller.InitialPositionSet &&
					carousel.Position == 0 &&
					ReferenceEquals(carousel.CurrentItem, items[0]) &&
					collectionView.CellForItem(firstIndexPath) is TemplatedCell2,
					message: "The looping carousel did not display the initial item.");
				await WaitForQueuedInitialPositionPasses();

				var positions = new List<PositionChangedEventArgs>();
				var currentItems = new List<CurrentItemChangedEventArgs>();
				carousel.PositionChanged += (_, args) => positions.Add(args);
				carousel.CurrentItemChanged += (_, args) => currentItems.Add(args);

				await AssertSelection(0, targetIndex, 1, 2, 7);
				if (animate)
				{
					await AssertSelection(targetIndex, 0, 7, 2, 1);
					if (replaceByIndex)
					{
						var start = collectionView.ContentOffset.Y;
						var pageHeight = collectionView.Bounds.Height;
						carousel.ScrollTo(items[targetIndex], position: alignment, animate: true);
						await AssertEventually(() => collectionView.ContentOffset.Y - start > 2 * pageHeight &&
							collectionView.ContentOffset.Y - start < targetIndex * pageHeight,
							interval: 10, message: "The item animation did not move past page 2.");
						Assert.Equal(0, carousel.Position);
					}
					else
					{
						carousel.ScrollTo(items[4], position: alignment, animate: true);
						controller.SetPosition(3);
					}
					// The native animation can now pass page 2 on its way back to page 1.
					await AssertSelection(0, 1, 2);
				}

				async Task AssertSelection(int originIndex, int destinationIndex, params int[] intermediatePositions)
				{
					positions.Clear();
					currentItems.Clear();
					var destination = items[destinationIndex];
					if (replaceByIndex && destinationIndex == 1)
						carousel.ScrollTo(destinationIndex, position: alignment, animate: animate);
					else
						carousel.ScrollTo(destination, position: alignment, animate: animate);
					if (animate)
					{
						// Force the exact-page callbacks without relying on animation frame timing.
						foreach (var position in intermediatePositions)
						{
							Assert.True(controller.ShouldSuppressLoopScrollToPosition(position));
							controller.SetPosition(position);
						}
					}

					using var indexPath = Foundation.NSIndexPath.FromItemSection(destinationIndex + 1, 0);
					await AssertEventually(() => carousel.Position == destinationIndex &&
						ReferenceEquals(carousel.CurrentItem, destination) &&
						collectionView.CellForItem(indexPath) is TemplatedCell2 cell &&
						Array.IndexOf(collectionView.VisibleCells, cell) >= 0 &&
						cell.PlatformHandler?.VirtualView is Label label &&
						ReferenceEquals(label.BindingContext, destination),
						message: "The looping carousel did not display the requested item.");

					var positionChange = Assert.Single(positions);
					Assert.Equal(originIndex, positionChange.PreviousPosition);
					Assert.Equal(destinationIndex, positionChange.CurrentPosition);
					var itemChange = Assert.Single(currentItems);
					Assert.Same(items[originIndex], itemChange.PreviousItem);
					Assert.Same(destination, itemChange.CurrentItem);
				}
			});
		}

		[Theory]
		[InlineData(0, 7)]
		[InlineData(15, 9)]
		public async Task ScrollToItemWithLoopSupersedesPendingPosition(int targetIndex, int intermediateIndex)
		{
			if (!OperatingSystem.IsIOSVersionAtLeast(26))
				return;

			SetupBuilder();
			var items = Enumerable.Range(0, 17).Select(_ => new object()).ToArray();
			var carousel = new CarouselView
			{
				Loop = true,
				Position = 8,
				WidthRequest = 300,
				HeightRequest = 100,
				ItemsSource = items,
				ItemTemplate = new DataTemplate(() => new Label())
			};

			await CreateHandlerAndAddToWindow<CarouselViewHandler2>(carousel, async handler =>
			{
				var controller = Assert.IsType<CarouselViewController2>(handler.Controller);
				using var startPath = Foundation.NSIndexPath.FromItemSection(9, 0);
				await AssertEventually(() => controller.InitialPositionSet &&
					carousel.Position == 8 && ReferenceEquals(carousel.CurrentItem, items[8]) &&
					controller.CollectionView.CellForItem(startPath) is TemplatedCell2);
				await WaitForQueuedInitialPositionPasses();

				var itemChanges = new List<object>();
				carousel.CurrentItemChanged += (_, args) => itemChanges.Add(args.CurrentItem);
				carousel.Position = 16;
				carousel.ScrollTo(items[targetIndex], position: ScrollToPosition.Center, animate: true);
				foreach (var position in new[] { 8, intermediateIndex })
				{
					Assert.True(controller.ShouldSuppressLoopScrollToPosition(position));
					controller.SetPosition(position);
				}
				Assert.Equal(16, carousel.Position);
				Assert.Empty(itemChanges);

				using var targetPath = Foundation.NSIndexPath.FromItemSection(targetIndex + 1, 0);
				await AssertEventually(() => carousel.Position == targetIndex &&
					ReferenceEquals(carousel.CurrentItem, items[targetIndex]) &&
					controller.CollectionView.CellForItem(targetPath) is TemplatedCell2 cell &&
					Array.IndexOf(controller.CollectionView.VisibleCells, cell) >= 0);
				await Task.Delay(500);
				Assert.Equal(targetIndex, carousel.Position);
				Assert.Same(items[targetIndex], Assert.Single(itemChanges));
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task ScrollToItemWithLoopSupersedesActivePropertyScroll(bool setPosition)
		{
			SetupBuilder();
			var items = Enumerable.Range(0, 17).Select(_ => new object()).ToArray();
			var carousel = new CarouselView
			{
				Loop = true,
				HeightRequest = 100,
				WidthRequest = 300,
				ItemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Vertical),
				ItemsSource = items,
				ItemTemplate = new DataTemplate(() => new Label())
			};

			await CreateHandlerAndAddToWindow<CarouselViewHandler2>(carousel, async handler =>
			{
				var controller = Assert.IsType<CarouselViewController2>(handler.Controller);
				var collectionView = controller.CollectionView;
				using var initialPath = Foundation.NSIndexPath.FromItemSection(1, 0);
				await AssertEventually(() => controller.InitialPositionSet &&
					carousel.Position == 0 && ReferenceEquals(carousel.CurrentItem, items[0]) &&
					collectionView.CellForItem(initialPath) is TemplatedCell2);
				await WaitForQueuedInitialPositionPasses();

				if (setPosition)
					carousel.Position = 8;
				else
					carousel.CurrentItem = items[8];

				await AssertEventually(() => controller.ShouldSuppressLoopScrollToPosition(2),
					interval: 10, message: "The property-driven scroll did not become active.");

				var previousPosition = setPosition ? 8 : 0;
				var previousItem = setPosition ? items[0] : items[8];
				Assert.Equal(previousPosition, carousel.Position);
				Assert.Same(previousItem, carousel.CurrentItem);
				var positionChanges = new List<PositionChangedEventArgs>();
				var itemChanges = new List<CurrentItemChangedEventArgs>();
				carousel.PositionChanged += (_, args) => positionChanges.Add(args);
				carousel.CurrentItemChanged += (_, args) => itemChanges.Add(args);

				carousel.ScrollTo(items[1], position: ScrollToPosition.Center, animate: true);
				// Simulate a callback from the superseded path without relying on UIKit's frame timing.
				Assert.True(controller.ShouldSuppressLoopScrollToPosition(2));
				controller.SetPosition(2);
				Assert.Empty(positionChanges);
				Assert.Empty(itemChanges);

				using var targetPath = Foundation.NSIndexPath.FromItemSection(2, 0);
				await AssertEventually(() => carousel.Position == 1 && ReferenceEquals(carousel.CurrentItem, items[1]) &&
					collectionView.CellForItem(targetPath) is TemplatedCell2 cell &&
					Array.IndexOf(collectionView.VisibleCells, cell) >= 0);
				var positionChange = Assert.Single(positionChanges);
				Assert.Equal(previousPosition, positionChange.PreviousPosition);
				Assert.Equal(1, positionChange.CurrentPosition);
				var itemChange = Assert.Single(itemChanges);
				Assert.Same(previousItem, itemChange.PreviousItem);
				Assert.Same(items[1], itemChange.CurrentItem);
			});
		}

		// https://github.com/dotnet/maui/issues/29544: while an animated ScrollTo passes over items,
		// UIKit can land a frame exactly on an intermediate page, which reports that page through
		// SetPosition. Only the requested target must be reported.
		[Fact(DisplayName = "Animated ScrollTo Does Not Report Positions It Passes Over")]
		public async Task AnimatedScrollToDoesNotReportPositionsItPassesOver()
		{
			EnsureHandlerCreated(builder =>
			{
				builder.ConfigureMauiHandlers(handlers =>
				{
					handlers.AddHandler<CarouselView, CarouselViewHandler2>();
					handlers.AddHandler<Label, LabelHandler>();
				});
			});

			var carouselView = new CarouselView
			{
				Loop = false,
				HeightRequest = 100,
				WidthRequest = 300,
				ItemsSource = new List<string> { "Item 0", "Item 1", "Item 2", "Item 3", "Item 4" },
				ItemTemplate = new DataTemplate(() =>
				{
					var label = new Label();
					label.SetBinding(Label.TextProperty, ".");
					return label;
				})
			};

			var positionChanges = new List<(int Previous, int Current)>();
			carouselView.PositionChanged += (_, e) => positionChanges.Add((e.PreviousPosition, e.CurrentPosition));

			await CreateHandlerAndAddToWindow<CarouselViewHandler2>(carouselView, async handler =>
			{
				var controller = Assert.IsType<CarouselViewController2>(handler.Controller);
				await AssertEventually(() => controller.InitialPositionSet &&
					controller.CollectionView.VisibleCells.Length > 0,
					message: "The carousel did not finish its initial layout.");
				await WaitForQueuedInitialPositionPasses();

				await AssertOnlyTargetIsReported(origin: 0, target: 3, passedOver: new[] { 1, 2 });
				await AssertOnlyTargetIsReported(origin: 3, target: 1, passedOver: new[] { 2 });

				async Task AssertOnlyTargetIsReported(int origin, int target, int[] passedOver)
				{
					Assert.Equal(origin, carouselView.Position);
					positionChanges.Clear();

					carouselView.ScrollTo(target);
					foreach (var position in passedOver)
					{
						controller.SetPosition(position);
					}

					await Wait(() => carouselView.Position == target, timeout: 3000);
					await Task.Delay(300);

					Assert.Equal(new[] { (origin, target) }, positionChanges);
					Assert.Equal(target, carouselView.Position);
				}
			});
		}

		// Every layout pass before the initial position is set queues its own delayed (100ms) pass, which scrolls to the
		// initial position without animation. One still queued after InitialPositionSet turns true would cancel an
		// animated ScrollTo started now, so let them all run first.
		static Task WaitForQueuedInitialPositionPasses() => Task.Delay(300);

		// UIScrollView's Tracking/Dragging/Decelerating are read-only, so the controller's user-scroll
		// detection is overridden to emulate a drag interrupting an animated ScrollTo.
		[Theory(DisplayName = "Animated ScrollTo Reports Pages The User Scrolls To")]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(true, true)]
		public async Task AnimatedScrollToReportsPagesTheUserScrollsTo(bool loop, bool interruptAtOrigin)
		{
			EnsureHandlerCreated(builder =>
			{
				builder.ConfigureMauiHandlers(handlers =>
				{
					handlers.AddHandler<CarouselView, UserScrollingCarouselViewHandler2>();
					handlers.AddHandler<Label, LabelHandler>();
				});
			});

			var items = new List<string> { "Item 0", "Item 1", "Item 2", "Item 3", "Item 4" };
			var carouselView = new CarouselView
			{
				Loop = loop,
				HeightRequest = 100,
				WidthRequest = 300,
				ItemsSource = items,
				ItemTemplate = new DataTemplate(() =>
				{
					var label = new Label();
					label.SetBinding(Label.TextProperty, ".");
					return label;
				})
			};

			var positionChanges = new List<(int Previous, int Current)>();
			carouselView.PositionChanged += (_, e) => positionChanges.Add((e.PreviousPosition, e.CurrentPosition));

			await CreateHandlerAndAddToWindow<UserScrollingCarouselViewHandler2>(carouselView, async handler =>
			{
				var controller = Assert.IsType<UserScrollingCarouselViewController2>(handler.Controller);
				await AssertEventually(() => controller.InitialPositionSet &&
					controller.CollectionView.VisibleCells.Length > 0,
					message: "The carousel did not finish its initial layout.");
				await WaitForQueuedInitialPositionPasses();

				Assert.Equal(0, carouselView.Position);
				positionChanges.Clear();

				if (loop)
					carouselView.ScrollTo(items[3]);
				else
					carouselView.ScrollTo(3);

				controller.UserIsScrolling = true;
				if (interruptAtOrigin)
				{
					controller.SetPosition(0);
					Assert.Empty(positionChanges);
					controller.UserIsScrolling = false;
				}

				controller.SetPosition(1);

				Assert.Equal(new[] { (0, 1) }, positionChanges);
				Assert.Equal(1, carouselView.Position);
				Assert.Equal(items[1], carouselView.CurrentItem);

				controller.UserIsScrolling = false;
				controller.SetPosition(2);

				Assert.Equal(new[] { (0, 1), (1, 2) }, positionChanges);
				Assert.Equal(2, carouselView.Position);
				Assert.Equal(items[2], carouselView.CurrentItem);

				await Task.Delay(500);
			});
		}

		// A horizontal carousel scrolls inside its section's orthogonal scroll view, which never calls
		// the collection view's Scrolled delegate, so neither event was raised.
		[Theory(DisplayName = "Horizontal CarouselView Raises Scrolled And RemainingItemsThresholdReached")]
		[InlineData(false)]
		[InlineData(true)]
		public async Task HorizontalCarouselViewRaisesScrolledAndRemainingItemsThresholdReached(bool loop)
		{
			SetupCarouselViewHandler2();

			var carouselView = CreateThresholdCarouselView(loop);
			int scrolledCount = 0, lastVisibleItemIndex = -1, thresholdReachedCount = 0;
			carouselView.Scrolled += (_, e) =>
			{
				scrolledCount++;
				lastVisibleItemIndex = e.LastVisibleItemIndex;
			};
			carouselView.RemainingItemsThresholdReached += (_, _) => thresholdReachedCount++;

			await CreateHandlerAndAddToWindow<CarouselViewHandler2>(carouselView, async handler =>
			{
				var controller = Assert.IsType<CarouselViewController2>(handler.Controller);
				await AssertEventually(() => controller.InitialPositionSet &&
					controller.CollectionView.VisibleCells.Length > 0,
					message: "The carousel did not finish its initial layout.");
				await WaitForQueuedInitialPositionPasses();

				Assert.Equal(0, thresholdReachedCount);
				scrolledCount = 0;

				carouselView.ScrollTo(3, animate: false);
				await AssertEventually(() => scrolledCount > 0 && lastVisibleItemIndex == 3,
					message: $"Scrolled was not raised for item 3 (raised {scrolledCount} times, last visible item {lastVisibleItemIndex}).");
				Assert.Equal(0, thresholdReachedCount);

				carouselView.ScrollTo(7, animate: false);
				await AssertEventually(() => thresholdReachedCount > 0,
					message: $"RemainingItemsThresholdReached was not raised for item 7 (last visible item {lastVisibleItemIndex}).");
			});
		}

		// Incremental loading adds items from RemainingItemsThresholdReached. The event must not be
		// raised during a layout pass, where changing the items corrupted UICollectionView.
		[Theory(DisplayName = "Horizontal CarouselView Loads Items Incrementally")]
		[InlineData(false)]
		[InlineData(true)]
		public async Task HorizontalCarouselViewLoadsItemsIncrementally(bool loop)
		{
			SetupCarouselViewHandler2();

			var items = new ObservableCollection<string>(Enumerable.Range(0, 10).Select(i => $"Item {i}"));
			var carouselView = CreateThresholdCarouselView(loop, items);
			carouselView.ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset;
			carouselView.RemainingItemsThresholdReached += (_, _) =>
			{
				var start = items.Count;
				for (int i = start; i < start + 10; i++)
				{
					items.Add($"Item {i}");
				}
			};

			await CreateHandlerAndAddToWindow<CarouselViewHandler2>(carouselView, async handler =>
			{
				var controller = Assert.IsType<CarouselViewController2>(handler.Controller);
				await WaitForInitialPosition(controller);
				Assert.Equal(10, items.Count);

				carouselView.ScrollTo(7, animate: false);
				await AssertEventually(() => items.Count == 20, message: $"The items weren't loaded at item 7 ({items.Count} items).");
				await AssertEventually(() => controller.CollectionView.NumberOfItemsInSection(0) == (loop ? 22 : 20),
					message: $"The collection view has {controller.CollectionView.NumberOfItemsInSection(0)} items.");

				carouselView.ScrollTo(17, animate: false);
				await AssertEventually(() => items.Count == 30, message: $"The items weren't loaded at item 17 ({items.Count} items).");
				await AssertEventually(() => controller.CollectionView.NumberOfItemsInSection(0) == (loop ? 32 : 30),
					message: $"The collection view has {controller.CollectionView.NumberOfItemsInSection(0)} items.");
			});
		}

		// The events are raised after the layout pass that reported the scroll. If the items change
		// in between, the reported indexes no longer match the items, so the threshold isn't checked.
		[Theory(DisplayName = "Horizontal CarouselView Drops Threshold Check When Scrolled Changes Items")]
		[InlineData(false)]
		[InlineData(true)]
		public async Task HorizontalCarouselViewDropsThresholdCheckWhenScrolledChangesItems(bool loop)
		{
			SetupCarouselViewHandler2();

			var items = new ObservableCollection<string>(Enumerable.Range(0, 10).Select(i => $"Item {i}"));
			var carouselView = CreateThresholdCarouselView(loop, items);
			bool moved = false;
			int thresholdReachedCount = 0;
			carouselView.Scrolled += (_, e) =>
			{
				if (!moved && e.LastVisibleItemIndex == 7)
				{
					moved = true;
					items.Move(7, 0);
				}
			};
			carouselView.RemainingItemsThresholdReached += (_, _) => thresholdReachedCount++;

			await CreateHandlerAndAddToWindow<CarouselViewHandler2>(carouselView, async handler =>
			{
				var controller = Assert.IsType<CarouselViewController2>(handler.Controller);
				await WaitForInitialPosition(controller);

				carouselView.ScrollTo(7, animate: false);
				await AssertEventually(() => moved, message: "Scrolled was not raised for item 7.");
				await Task.Delay(500);

				Assert.Equal(0, thresholdReachedCount);
			});
		}

		// With a peek area, a looping carousel shows the copy of the last item next to the first item
		// and the copy of the first item next to the last item. Only the real items count.
		[Fact(DisplayName = "Looping CarouselView With Peek Area Ignores Copied Items For Threshold")]
		public async Task LoopingCarouselViewWithPeekAreaIgnoresCopiedItemsForThreshold()
		{
			SetupCarouselViewHandler2();

			var carouselView = CreateThresholdCarouselView(loop: true);
			carouselView.PeekAreaInsets = new Thickness(60, 0);
			ItemsViewScrolledEventArgs lastScrolled = null;
			int thresholdReachedCount = 0;
			carouselView.Scrolled += (_, e) => lastScrolled = e;
			carouselView.RemainingItemsThresholdReached += (_, _) => thresholdReachedCount++;

			await CreateHandlerAndAddToWindow<CarouselViewHandler2>(carouselView, async handler =>
			{
				var controller = Assert.IsType<CarouselViewController2>(handler.Controller);
				await WaitForInitialPosition(controller);

				carouselView.ScrollTo(1, animate: false);
				await AssertEventually(() => lastScrolled?.CenterItemIndex == 1, message: "Scrolled was not raised for item 1.");

				carouselView.ScrollTo(0, animate: false);
				await AssertEventually(() => lastScrolled?.CenterItemIndex == 0, message: "Scrolled was not raised for item 0.");
				Assert.Equal(9, lastScrolled.FirstVisibleItemIndex);
				Assert.Equal(0, thresholdReachedCount);

				carouselView.ScrollTo(9, animate: false);
				await AssertEventually(() => lastScrolled?.CenterItemIndex == 9, message: "Scrolled was not raised for item 9.");
				Assert.Equal(0, lastScrolled.LastVisibleItemIndex);
				await AssertEventually(() => thresholdReachedCount > 0,
					message: "RemainingItemsThresholdReached was not raised for item 9.");
			});
		}

		// A handler can replace the carousel layout with one that scrolls the collection view itself.
		// Its Scrolled delegate calls must still raise the events.
		[Theory(DisplayName = "Horizontal CarouselView With Custom Flow Layout Raises RemainingItemsThresholdReached")]
		[InlineData(false)]
		[InlineData(true)]
		public async Task HorizontalCarouselViewWithCustomFlowLayoutRaisesRemainingItemsThresholdReached(bool switchLayout)
		{
			EnsureHandlerCreated(builder =>
			{
				builder.ConfigureMauiHandlers(handlers =>
				{
					handlers.AddHandler<CarouselView>(_ => new FlowLayoutCarouselViewHandler2 { UseFlowLayout = !switchLayout });
					handlers.AddHandler<Label, LabelHandler>();
				});
			});

			var carouselView = CreateThresholdCarouselView(loop: false);
			int scrolledCount = 0, thresholdReachedCount = 0;
			carouselView.Scrolled += (_, _) => scrolledCount++;
			carouselView.RemainingItemsThresholdReached += (_, _) => thresholdReachedCount++;

			await CreateHandlerAndAddToWindow<FlowLayoutCarouselViewHandler2>(carouselView, async handler =>
			{
				var controller = Assert.IsType<CarouselViewController2>(handler.Controller);
				await WaitForInitialPosition(controller);
				if (switchLayout)
				{
					Assert.True(controller.UsesOrthogonalSectionScrolling);
					handler.UseFlowLayout = true;
					carouselView.ItemTemplate = new DataTemplate(() => new Label());
					await AssertEventually(() => controller.CollectionView.CollectionViewLayout is UIKit.UICollectionViewFlowLayout &&
						controller.CollectionView.VisibleCells.Length > 0,
						message: "The carousel did not install the flow layout.");
				}

				scrolledCount = thresholdReachedCount = 0;
				controller.CollectionView.SetContentOffset(new CoreGraphics.CGPoint(300 * 7, 0), false);

				await AssertEventually(() => scrolledCount > 0, message: "Scrolled was not raised.");
				await AssertEventually(() => thresholdReachedCount > 0,
					message: "RemainingItemsThresholdReached was not raised for item 7.");
			});
		}

		public class FlowLayoutCarouselViewHandler2 : CarouselViewHandler2
		{
			public bool UseFlowLayout { get; set; }

			protected override UIKit.UICollectionViewLayout SelectLayout() => UseFlowLayout
				? new UIKit.UICollectionViewFlowLayout
				{
					ScrollDirection = UIKit.UICollectionViewScrollDirection.Horizontal,
					ItemSize = new CoreGraphics.CGSize(300, 100),
					MinimumLineSpacing = 0,
				}
				: base.SelectLayout();
		}

		// Swiping past the last or first item lands on a copy of an item, and the carousel then
		// jumps to the real item. That jump is not a scroll: Scrolled must report one page per swipe.
		[Fact(DisplayName = "Looping CarouselView Doesn't Report Loop Correction As A Scroll")]
		public async Task LoopingCarouselViewDoesNotReportLoopCorrectionAsAScroll()
		{
			SetupCarouselViewHandler2();

			var carouselView = CreateThresholdCarouselView(loop: true);
			var scrolled = new List<ItemsViewScrolledEventArgs>();
			carouselView.Scrolled += (_, e) => scrolled.Add(e);

			await CreateHandlerAndAddToWindow<CarouselViewHandler2>(carouselView, async handler =>
			{
				var controller = Assert.IsType<CarouselViewController2>(handler.Controller);
				await WaitForInitialPosition(controller);

				// The section scrolls in a scroll view that UIKit adds inside the collection view.
				var sectionScrollView = FindSectionScrollView(controller.CollectionView);
				Assert.NotNull(sectionScrollView);
				var pageWidth = sectionScrollView.Bounds.Width;

				// Rows: 0 is the copy of item 9, 1-10 are items 0-9, 11 is the copy of item 0.
				// The first report after loading has no earlier offset to compare with.
				await SwipeToRow(2, expectedItem: 1, expectedDelta: null);
				await SwipeToRow(1, expectedItem: 0, expectedDelta: -pageWidth);
				await SwipeToRow(0, expectedItem: 9, expectedDelta: -pageWidth);
				await SwipeToRow(9, expectedItem: 8, expectedDelta: -pageWidth);
				await SwipeToRow(10, expectedItem: 9, expectedDelta: pageWidth);
				await SwipeToRow(11, expectedItem: 0, expectedDelta: pageWidth);
				await SwipeToRow(2, expectedItem: 1, expectedDelta: pageWidth);

				async Task SwipeToRow(int row, int expectedItem, double? expectedDelta)
				{
					// After the loop correction the section is on the real item, so step from there.
					var currentRow = Math.Round(sectionScrollView.ContentOffset.X / pageWidth);
					if (expectedDelta is double delta)
					{
						Assert.Equal(row - Math.Sign(delta), currentRow);
					}

					scrolled.Clear();
					sectionScrollView.SetContentOffset(new CoreGraphics.CGPoint(row * pageWidth, 0), false);
					await AssertEventually(() => scrolled.Count > 0 && scrolled[^1].CenterItemIndex == expectedItem,
						message: $"Scrolled was not raised for item {expectedItem} (got {string.Join(", ", scrolled.Select(e => e.CenterItemIndex))}).");
					await Task.Delay(300);

					Assert.All(scrolled, e => Assert.True(Math.Abs(e.HorizontalDelta) <= pageWidth + 1,
						$"Scrolled reported a delta of {e.HorizontalDelta} for one page of {pageWidth}."));
					if (expectedDelta is double totalDelta)
					{
						Assert.True(Math.Abs(totalDelta - scrolled.Sum(e => e.HorizontalDelta)) < 1,
							$"Swiping to row {row} reported deltas [{string.Join(", ", scrolled.Select(e => $"{e.CenterItemIndex}:{e.HorizontalDelta}@{e.HorizontalOffset}"))}], expected {totalDelta} in total.");
					}
				}
			});
		}

		// Toggling Loop adds or removes the copies of the first and last items, which moves the section
		// offset by a page. That move is not a scroll: Scrolled must not report it as a delta.
		[Theory(DisplayName = "Toggling Loop Doesn't Report The Offset Change As A Scroll")]
		[InlineData(true)]
		[InlineData(false)]
		public async Task TogglingLoopDoesNotReportOffsetChangeAsAScroll(bool loop)
		{
			SetupCarouselViewHandler2();

			var carouselView = CreateThresholdCarouselView(loop);
			var scrolled = new List<ItemsViewScrolledEventArgs>();
			carouselView.Scrolled += (_, e) => scrolled.Add(e);

			await CreateHandlerAndAddToWindow<CarouselViewHandler2>(carouselView, async handler =>
			{
				var controller = Assert.IsType<CarouselViewController2>(handler.Controller);
				await WaitForInitialPosition(controller);
				await Task.Delay(300);

				scrolled.Clear();
				carouselView.Loop = !loop;
				await Task.Delay(500);

				Assert.Equal(0, carouselView.Position);
				Assert.All(scrolled, e => Assert.True(e.HorizontalDelta == 0 && e.VerticalDelta == 0,
					$"Toggling Loop reported a scroll delta of ({e.HorizontalDelta}, {e.VerticalDelta}) at offset {e.HorizontalOffset}."));
			});
		}

		static UIKit.UIScrollView FindSectionScrollView(UIKit.UIView view)
		{
			foreach (var subview in view.Subviews)
			{
				if (subview is UIKit.UIScrollView scrollView && subview is not UIKit.UICollectionView)
				{
					return scrollView;
				}

				if (FindSectionScrollView(subview) is { } nested)
				{
					return nested;
				}
			}

			return null;
		}

		async Task WaitForInitialPosition(CarouselViewController2 controller)
		{
			await AssertEventually(() => controller.InitialPositionSet &&
				controller.CollectionView.VisibleCells.Length > 0,
				message: "The carousel did not finish its initial layout.");
			await WaitForQueuedInitialPositionPasses();
		}

		void SetupCarouselViewHandler2()
		{
			EnsureHandlerCreated(builder =>
			{
				builder.ConfigureMauiHandlers(handlers =>
				{
					handlers.AddHandler<CarouselView, CarouselViewHandler2>();
					handlers.AddHandler<Label, LabelHandler>();
				});
			});
		}

		static CarouselView CreateThresholdCarouselView(bool loop, IEnumerable<string> items = null)
		{
			items ??= Enumerable.Range(0, 10).Select(i => $"Item {i}").ToList();

			return new CarouselView
			{
				Loop = loop,
				HeightRequest = 100,
				WidthRequest = 300,
				RemainingItemsThreshold = 2,
				ItemsSource = items,
				ItemTemplate = new DataTemplate(() =>
				{
					var label = new Label();
					label.SetBinding(Label.TextProperty, ".");
					return label;
				})
			};
		}

		public class UserScrollingCarouselViewHandler2 : CarouselViewHandler2
		{
			protected override CarouselViewController2 CreateController(CarouselView newElement, UIKit.UICollectionViewLayout layout) =>
				new UserScrollingCarouselViewController2(newElement, layout);
		}

		class UserScrollingCarouselViewController2 : CarouselViewController2
		{
			public UserScrollingCarouselViewController2(CarouselView itemsView, UIKit.UICollectionViewLayout layout)
				: base(itemsView, layout)
			{
			}

			public bool UserIsScrolling { get; set; }

			private protected override bool IsUserScrolling() => UserIsScrolling || base.IsUserScrolling();
		}

		[Fact(DisplayName = "CarouselView Does Not Leak With Default ItemsLayout")]
		public async Task CarouselViewDoesNotLeakWithDefaultItemsLayout()
		{
			SetupBuilder();

			WeakReference weakCarouselView = null;
			WeakReference weakHandler = null;

			await InvokeOnMainThreadAsync(async () =>
			{
				var carouselView = new CarouselView
				{
					ItemsSource = new List<string> { "Item 1", "Item 2", "Item 3" },
					ItemTemplate = new DataTemplate(() => new Label())
					// Note: Not setting ItemsLayout - using the default
				};

				weakCarouselView = new WeakReference(carouselView);

				var handler = await CreateHandlerAsync<CarouselViewHandler2>(carouselView);

				// Verify handler is created
				Assert.NotNull(handler);

				// Store weak reference to the handler
				weakHandler = new WeakReference(handler);

				// Disconnect the handler
				((IElementHandler)handler).DisconnectHandler();
			});

			// Allow UIKit to release controller-owned references before forcing managed GC.
			await Task.Delay(100);

			// Force garbage collection
			await AssertionExtensions.WaitForGC(weakCarouselView, weakHandler);

			// Verify the CarouselView was collected
			Assert.False(weakCarouselView.IsAlive, "CarouselView should have been garbage collected");

			// Verify the handler was collected
			Assert.False(weakHandler.IsAlive, "CarouselViewHandler2 should have been garbage collected");
		}

#pragma warning disable CS0618 // The Items (v1) handler is obsolete on iOS but still ships.
		// Pins when the carousel visual states and VisibleViews update, for both iOS handlers. Equal items take the
		// state of the first matching index, which is what GetIndexForItem reports.
		[Theory]
		[InlineData(true, false, false)]
		[InlineData(true, false, true)]
		[InlineData(true, true, false)]
		[InlineData(true, true, true)]
		[InlineData(false, false, false)]
		[InlineData(false, false, true)]
		[InlineData(false, true, false)]
		[InlineData(false, true, true)]
		public async Task CarouselVisualStatesFollowPositionAndVisibleCells(bool items2, bool loop, bool observable)
		{
			var items = CreateVisualStateItems(observable);

			await RunWithVisualStateCarousel(items2, loop, items, async (carousel, collectionView, updateVisualStates) =>
			{
				foreach (var position in new[] { 0, 1, 2, 3, 4, 1 })
				{
					carousel.Position = position;
					await AssertVisualStatesEventually(carousel, collectionView, items, position);
				}

				// A layout pass re-applies the carousel state even when neither Position nor the visible cells changed.
				var view = carousel.VisibleViews[0];
				var expectedState = GetCarouselVisualState(view);
				var otherState = expectedState == CarouselView.DefaultItemVisualState ? CarouselView.CurrentItemVisualState : CarouselView.DefaultItemVisualState;
				VisualStateManager.GoToState(view, otherState);
				Assert.Equal(otherState, GetCarouselVisualState(view));
				LayoutCollectionView(collectionView);
				Assert.Equal(expectedState, GetCarouselVisualState(view));

				// So does a direct update after an app removes a view from VisibleViews.
				carousel.VisibleViews.Remove(view);
				updateVisualStates();
				Assert.Contains(view, carousel.VisibleViews);
				Assert.Null(GetVisualStateMismatch(carousel, collectionView, items));
			});
		}

		// VisibleViews handlers can run UpdateVisualStates again while an outer call is still enumerating its lists.
		[Theory]
		[InlineData(true)]
		[InlineData(false)]
		public async Task CarouselVisualStatesSupportNestedUpdatesFromVisibleViewsHandlers(bool items2)
		{
			var items = CreateVisualStateItems(observable: false);

			await RunWithVisualStateCarousel(items2, loop: false, items, async (carousel, collectionView, updateVisualStates) =>
			{
				await AssertVisualStatesEventually(carousel, collectionView, items, 0);

				int nestedUpdates = 0;
				void OnVisibleViewsChanged(object sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e)
				{
					nestedUpdates++;
					updateVisualStates();
				}

				carousel.VisibleViews.CollectionChanged += OnVisibleViewsChanged;
				try
				{
					foreach (var position in new[] { 2, 4, 1 })
					{
						carousel.Position = position;
						await AssertVisualStatesEventually(carousel, collectionView, items, position);
					}

					carousel.VisibleViews.Clear();
					updateVisualStates();
				}
				finally
				{
					carousel.VisibleViews.CollectionChanged -= OnVisibleViewsChanged;
				}

				Assert.True(nestedUpdates > 0);
				Assert.Null(GetVisualStateMismatch(carousel, collectionView, items));
			});
		}

		// UpdateVisualStates runs on every scroll-driven layout pass. Apart from the VisibleCells array it has to read,
		// it must not allocate (it used to allocate a List and an NSIndexPath per visible cell on every pass).
		[Theory]
		[InlineData(true, false)]
		[InlineData(true, true)]
		[InlineData(false, false)]
		[InlineData(false, true)]
		public async Task CarouselUpdateVisualStatesOnlyAllocatesTheVisibleCellsArray(bool items2, bool observable)
		{
			var items = CreateVisualStateItems(observable);

			await RunWithVisualStateCarousel(items2, loop: false, items, async (carousel, collectionView, updateVisualStates) =>
			{
				carousel.Position = 1;
				await AssertVisualStatesEventually(carousel, collectionView, items, 1);
				Assert.True(collectionView.VisibleCells.Length >= 2, "More than one item should be visible.");

				updateVisualStates();
				long visibleCellsBytes = MinAllocatedBytes(() => _ = collectionView.VisibleCells);
				long updateBytes = MinAllocatedBytes(updateVisualStates);

				Assert.True(updateBytes <= visibleCellsBytes,
					$"100 UpdateVisualStates calls allocated {updateBytes} bytes; reading VisibleCells 100 times allocates {visibleCellsBytes} bytes.");
				Assert.Null(GetVisualStateMismatch(carousel, collectionView, items));
				GC.KeepAlive(carousel);
			});

			static long MinAllocatedBytes(Action action)
			{
				long min = long.MaxValue;
				for (int attempt = 0; attempt < 5; attempt++)
				{
					long before = GC.GetAllocatedBytesForCurrentThread();
					for (int i = 0; i < 100; i++)
					{
						action();
					}
					min = Math.Min(min, GC.GetAllocatedBytesForCurrentThread() - before);
				}
				return min;
			}
		}

		// "A" appears twice so that equal items are covered.
		static IList<string> CreateVisualStateItems(bool observable)
		{
			var items = new[] { "A", "B", "A", "C", "D" };
			return observable ? new ObservableCollection<string>(items) : new List<string>(items);
		}

		async Task RunWithVisualStateCarousel(bool items2, bool loop, IList<string> items, Func<CarouselView, UICollectionView, Action, Task> test)
		{
			EnsureHandlerCreated(builder =>
			{
				builder.ConfigureMauiHandlers(handlers =>
				{
					if (items2)
					{
						handlers.AddHandler<CarouselView, CarouselViewHandler2>();
					}
					else
					{
						handlers.AddHandler<CarouselView, Microsoft.Maui.Controls.Handlers.Items.CarouselViewHandler>();
					}
					handlers.AddHandler<Label, LabelHandler>();
				});
			});

			var carousel = new CarouselView
			{
				Loop = loop,
				HeightRequest = 200,
				WidthRequest = 300,
				// Peeking keeps the previous and next items visible next to the current one.
				PeekAreaInsets = new Thickness(60, 0),
				ItemsSource = items,
				ItemTemplate = new DataTemplate(() =>
				{
					var label = new Label();
					label.SetBinding(Label.TextProperty, ".");
					var group = new VisualStateGroup { Name = "CommonStates" };
					group.States.Add(new VisualState { Name = CarouselView.CurrentItemVisualState });
					group.States.Add(new VisualState { Name = CarouselView.PreviousItemVisualState });
					group.States.Add(new VisualState { Name = CarouselView.NextItemVisualState });
					group.States.Add(new VisualState { Name = CarouselView.DefaultItemVisualState });
					VisualStateManager.SetVisualStateGroups(label, new VisualStateGroupList { group });
					return label;
				})
			};

			if (items2)
			{
				await CreateHandlerAndAddToWindow<CarouselViewHandler2>(carousel, handler =>
				{
					var controller = Assert.IsType<CarouselViewController2>(handler.Controller);
					return RunAndSettle(test(carousel, controller.CollectionView, controller.UpdateVisualStates));
				});
			}
			else
			{
				await CreateHandlerAndAddToWindow<Microsoft.Maui.Controls.Handlers.Items.CarouselViewHandler>(carousel, handler =>
				{
					var controller = Assert.IsType<Microsoft.Maui.Controls.Handlers.Items.CarouselViewController>(handler.Controller);
					return RunAndSettle(test(carousel, controller.CollectionView, controller.UpdateVisualStates));
				});
			}
		}

		// Position changes queue delayed scroll corrections; let them run before the handler's MauiContext is disposed.
		static async Task RunAndSettle(Task test)
		{
			try
			{
				await test;
			}
			finally
			{
				await Task.Delay(1000);
			}
		}

		static async Task AssertVisualStatesEventually(CarouselView carousel, UICollectionView collectionView, IList<string> items, int position)
		{
			string mismatch = null;
			await AssertEventually(() =>
			{
				// Let UIKit run a layout pass, as it does on every scroll frame.
				LayoutCollectionView(collectionView);
				mismatch = carousel.Position == position ? GetVisualStateMismatch(carousel, collectionView, items) : $"Position is {carousel.Position}";
				return mismatch is null;
			}, timeout: 5000, message: $"Visual states did not settle at Position {position}: {mismatch}");
		}

		static void LayoutCollectionView(UICollectionView collectionView)
		{
			collectionView.SetNeedsLayout();
			collectionView.LayoutIfNeeded();
		}

		static string GetVisualStateMismatch(CarouselView carousel, UICollectionView collectionView, IList<string> items)
		{
			var visibleViews = new List<View>();
			foreach (var cell in collectionView.VisibleCells)
			{
				var view = ((cell as TemplatedCell2)?.PlatformHandler ?? (cell as Microsoft.Maui.Controls.Handlers.Items.TemplatedCell)?.PlatformHandler)?.VirtualView as View;
				if (view is null)
				{
					return "A visible cell has no view.";
				}

				visibleViews.Add(view);

				var index = items.IndexOf((string)view.BindingContext);
				var position = carousel.Position;
				var expected = index == position ? CarouselView.CurrentItemVisualState
					: index == position - 1 ? CarouselView.PreviousItemVisualState
					: index == position + 1 ? CarouselView.NextItemVisualState
					: CarouselView.DefaultItemVisualState;
				var actual = GetCarouselVisualState(view);
				if (actual != expected)
				{
					return $"'{view.BindingContext}' (first index {index}) is in state {actual ?? "<none>"}, expected {expected}.";
				}
			}

			if (visibleViews.Count < 2)
			{
				return $"Only {visibleViews.Count} cell(s) are visible.";
			}

			if (carousel.VisibleViews.Count != visibleViews.Count || !visibleViews.All(carousel.VisibleViews.Contains))
			{
				return $"VisibleViews has {carousel.VisibleViews.Count} view(s), which do not match the {visibleViews.Count} visible cells.";
			}

			return null;
		}

		static string GetCarouselVisualState(View view) =>
			VisualStateManager.GetVisualStateGroups(view)[0].CurrentState?.Name;
#pragma warning restore CS0618

		[Fact(DisplayName = "IsEnabled Updates Native Interaction State On Both Container And CollectionView")]
		public async Task IsEnabledUpdatesNativeInteractionStateOnBothContainerAndCollectionView()
		{
			SetupBuilder();

			var carouselView = new CarouselView
			{
				IsEnabled = false,
				ItemsSource = new List<string> { "Item 1", "Item 2", "Item 3" },
				ItemTemplate = new DataTemplate(() => new Label())
			};

			var handler = await CreateHandlerAsync<CarouselViewHandler2>(carouselView);

			await InvokeOnMainThreadAsync(() =>
			{
				Assert.False(handler.Controller.CollectionView.UserInteractionEnabled);
				Assert.False(handler.PlatformView.UserInteractionEnabled);

				carouselView.IsEnabled = true;
				handler.UpdateValue(nameof(IView.IsEnabled));

				// Both the inner CollectionView and the outer Controller.View (handler.PlatformView)
				// must become interactive - if only the inner one updates, swiping stays blocked
				// because Controller.View is the outer view that gates touch delivery.
				Assert.True(handler.Controller.CollectionView.UserInteractionEnabled);
				Assert.True(handler.PlatformView.UserInteractionEnabled);
			});
		}
	}
}