using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Handlers.Compatibility;
using Microsoft.Maui.Controls.Handlers.Items2;
using Microsoft.Maui.DeviceTests.Stubs;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform;
using Xunit;
using static Microsoft.Maui.DeviceTests.AssertHelpers;

namespace Microsoft.Maui.DeviceTests
{
	public partial class CarouselViewTests
	{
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

				var start = collectionView.ContentOffset.Y;
				var pageHeight = collectionView.Bounds.Height;
				if (setPosition)
					carousel.Position = 8;
				else
					carousel.CurrentItem = items[8];

				await AssertEventually(() => collectionView.ContentOffset.Y - start > 2 * pageHeight &&
					collectionView.ContentOffset.Y - start < 8 * pageHeight,
					interval: 10, message: "The property-driven animation did not move past page 2.");

				var previousPosition = setPosition ? 8 : 0;
				var previousItem = setPosition ? items[0] : items[8];
				Assert.Equal(previousPosition, carousel.Position);
				Assert.Same(previousItem, carousel.CurrentItem);
				var positionChanges = new List<PositionChangedEventArgs>();
				var itemChanges = new List<CurrentItemChangedEventArgs>();
				carousel.PositionChanged += (_, args) => positionChanges.Add(args);
				carousel.CurrentItemChanged += (_, args) => itemChanges.Add(args);

				carousel.ScrollTo(items[1], position: ScrollToPosition.Center, animate: true);
				// Force the return trip's exact-page callback even if UIKit skips that frame.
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