using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using Android.Views;
using Android.Widget;
using AndroidX.RecyclerView.Widget;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Handlers.Items;
using Microsoft.Maui.Controls.Platform;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Platform;
using Xunit;
using static Microsoft.Maui.DeviceTests.AssertHelpers;

namespace Microsoft.Maui.DeviceTests
{
	public partial class CarouselViewTests
	{
		[Theory(DisplayName = "Position Initializes Correctly")]
		[InlineData(0)]
		[InlineData(1)]
		[InlineData(2)]
		public async Task PositionInitializesCorrectly(int position)
		{
			SetupBuilder();

			var expected = position;

			ObservableCollection<int> data = new ObservableCollection<int>()
			{
				1,
				2,
				3
			};

			var template = new DataTemplate(() =>
			{
				var label = new Label();

				return new Grid()
				{
					label
				};
			});

			var carouselView = new CarouselView()
			{
				ItemTemplate = template,
				ItemsSource = data,
				Position = expected
			};

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carouselView, async (handler) =>
			{
				await handler.PlatformView.WaitForLayoutOrNonZeroSize();

				var platformPosition = GetPlatformPosition(handler);
				Assert.True(CheckPosition(platformPosition, position));
			});
		}

		[Theory(DisplayName = "Position Initializes Correctly When ItemsSource Creates New Items On Each Enumeration")]
		[InlineData(0, true)]
		[InlineData(1, true)]
		[InlineData(2, true)]
		[InlineData(0, false)]
		[InlineData(1, false)]
		[InlineData(2, false)]
		public async Task PositionInitializesCorrectlyWhenItemsSourceCreatesNewItems(int position, bool loop)
		{
			// https://github.com/dotnet/maui/issues/32037
			SetupBuilder();

			// Each enumeration creates new item instances, so the CurrentItem picked from one
			// enumeration is not found in the next one
			var data = Enumerable.Range(0, 3).Select(index => new CarouselItem(index));

			var template = new DataTemplate(() =>
			{
				var label = new Label();

				return new Grid()
				{
					label
				};
			});

			var carouselView = new CarouselView()
			{
				ItemTemplate = template,
				ItemsSource = data,
				Loop = loop,
				Position = position
			};

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carouselView, async (handler) =>
			{
				await handler.PlatformView.WaitForLayoutOrNonZeroSize();

				Assert.Equal(position, carouselView.Position);
				var currentItem = Assert.IsType<CarouselItem>(carouselView.CurrentItem);
				Assert.Equal(position, currentItem.Index);

				var platformPosition = GetPlatformPosition(handler);
				Assert.True(CheckPosition(platformPosition, position));
			});
		}

		[Fact]
		public async Task ScrollToItemWithLoopSnapsToRequestedItem()
		{
			SetupBuilder();

			var items = new ObservableCollection<CarouselItem>(Enumerable.Range(0, 17)
				.Select(index => new CarouselItem(index)));
			const int targetIndex = 8;
			var target = items[targetIndex];
			var carousel = new CarouselView
			{
				Loop = true,
				ItemsSource = items,
				ItemTemplate = new DataTemplate(() => new Label())
			};

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carousel, async handler =>
			{
				var recyclerView = handler.PlatformView;
				await recyclerView.WaitForLayoutOrNonZeroSize();

				await AssertEventually(() => recyclerView.ScrollState == RecyclerView.ScrollStateIdle &&
					carousel.Position == 0 &&
					ReferenceEquals(carousel.CurrentItem, items[0]) &&
					GetPlatformPosition(handler) >= items.Count &&
					GetPlatformPosition(handler) % items.Count == 0,
					message: "The carousel did not settle on the first item in the loop.");

				var expectedAdapterPosition = GetPlatformPosition(handler) + targetIndex;
				var positions = new List<PositionChangedEventArgs>();
				var currentItems = new List<CurrentItemChangedEventArgs>();
				carousel.PositionChanged += (_, args) => positions.Add(args);
				carousel.CurrentItemChanged += (_, args) => currentItems.Add(args);

				carousel.ScrollTo(target, position: ScrollToPosition.MakeVisible, animate: true);

				await AssertEventually(() => recyclerView.ScrollState == RecyclerView.ScrollStateIdle &&
					carousel.Position == targetIndex &&
					ReferenceEquals(carousel.CurrentItem, target) &&
					GetPlatformPosition(handler) == expectedAdapterPosition,
					message: "The carousel did not snap to the nearest copy of the requested item.");

				var positionChange = Assert.Single(positions);
				Assert.Equal(0, positionChange.PreviousPosition);
				Assert.Equal(targetIndex, positionChange.CurrentPosition);
				var itemChange = Assert.Single(currentItems);
				Assert.Same(items[0], itemChange.PreviousItem);
				Assert.Same(target, itemChange.CurrentItem);
			});
		}

		[Theory]
		[InlineData(false, ScrollToPosition.MakeVisible)]
		[InlineData(true, ScrollToPosition.MakeVisible)]
		[InlineData(true, ScrollToPosition.Start)]
		public async Task ScrollToItemWithLoopSettlesOnLatestRequest(bool supersede, ScrollToPosition alignment)
		{
			SetupBuilder();

			var items = Enumerable.Range(0, 17).Select(index => new CarouselItem(index)).ToArray();
			var carousel = new CarouselView
			{
				Loop = true,
				ItemsSource = items,
				ItemTemplate = new DataTemplate(() => new Label())
			};

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carousel, async handler =>
			{
				var recyclerView = handler.PlatformView;
				await recyclerView.WaitForLayoutOrNonZeroSize();
				await AssertEventually(() => carousel.Position == 0 &&
					GetPlatformPosition(handler) >= items.Length &&
					GetPlatformPosition(handler) % items.Length == 0);

				var initialAdapterPosition = GetPlatformPosition(handler);
				carousel.ScrollTo(items[8]);
				if (supersede && alignment == ScrollToPosition.Start)
				{
					var layoutManager = Assert.IsAssignableFrom<LinearLayoutManager>(recyclerView.GetLayoutManager());
					await AssertEventually(() => recyclerView.ScrollState == RecyclerView.ScrollStateSettling &&
						layoutManager.IsSmoothScrolling, interval: 16,
						message: "The original item scroll did not start.");
					carousel.ScrollTo(items[1], position: alignment, animate: false);
					Assert.False(layoutManager.IsSmoothScrolling);
				}
				else if (supersede)
				{
					carousel.ScrollTo(items[1], animate: false);
				}

				var targetIndex = supersede ? 1 : 8;
				bool IsAtTarget() => recyclerView.ScrollState == RecyclerView.ScrollStateIdle &&
					carousel.Position == targetIndex &&
					ReferenceEquals(carousel.CurrentItem, items[targetIndex]) &&
					GetPlatformPosition(handler) == initialAdapterPosition + targetIndex;

				await AssertEventually(IsAtTarget, timeout: 5000);
				if (alignment == ScrollToPosition.Start)
				{
					await Task.Delay(500);
					Assert.True(IsAtTarget(), "The canceled animation changed the settled selection.");
				}
			});
		}

		[Fact]
		public async Task ScrollToStartWithLoopStopsMotionFromCurrentItemChanged()
		{
			SetupBuilder();

			var items = Enumerable.Range(0, 17).Select(index => new CarouselItem(index)).ToArray();
			var carousel = new CarouselView
			{
				Loop = true,
				ItemsSource = items,
				ItemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Horizontal) { SnapPointsType = SnapPointsType.None },
				ItemTemplate = new DataTemplate(() => new Label())
			};

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carousel, async handler =>
			{
				var recyclerView = handler.PlatformView;
				await recyclerView.WaitForLayoutOrNonZeroSize();
				await AssertEventually(() => recyclerView.ScrollState == RecyclerView.ScrollStateIdle &&
					ReferenceEquals(carousel.CurrentItem, items[0]) &&
					GetPlatformPosition(handler) >= items.Length &&
					GetPlatformPosition(handler) % items.Length == 0);

				var expectedAdapterPosition = GetPlatformPosition(handler) + 1;
				var layoutManager = Assert.IsAssignableFrom<LinearLayoutManager>(recyclerView.GetLayoutManager());
				var replaced = false;
				var wasMoving = false;
				var stopped = false;
				carousel.CurrentItemChanged += (_, args) =>
				{
					if (replaced || !ReferenceEquals(args.CurrentItem, items[8]))
						return;

					replaced = true;
					wasMoving = recyclerView.ScrollState == RecyclerView.ScrollStateSettling || layoutManager.IsSmoothScrolling;
					carousel.ScrollTo(items[1], position: ScrollToPosition.Start, animate: false);
					stopped = recyclerView.ScrollState == RecyclerView.ScrollStateIdle && !layoutManager.IsSmoothScrolling;
				};

				carousel.ScrollTo(items[8]);
				await AssertEventually(() => replaced);
				Assert.True(wasMoving, "The original animation was not active when the target was selected.");
				Assert.True(stopped, "The Start jump did not stop the original animation.");
				await AssertEventually(() => recyclerView.ScrollState == RecyclerView.ScrollStateIdle &&
					carousel.Position == 1 && ReferenceEquals(carousel.CurrentItem, items[1]) &&
					GetPlatformPosition(handler) == expectedAdapterPosition);
			});
		}

		[Fact]
		public async Task ScrollToItemWithLoopResolvesDeferredItemAfterReordering()
		{
			SetupBuilder();

			var items = Enumerable.Range(0, 9).Select(index => new CarouselItem(index)).ToArray();
			var target = items[3];
			var carousel = new CarouselView
			{
				Loop = true,
				ItemsSource = items,
				ItemTemplate = new DataTemplate(() => new Label())
			};

			await RunDeferredScrollTest(carousel, items, target, () =>
			{
				carousel.ScrollTo(target, position: ScrollToPosition.Center);
				(items[1], items[3]) = (items[3], items[1]);
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task NewerScrollToItemWithLoopSupersedesDeferredRequest(bool duringFirstScroll)
		{
			SetupBuilder();

			var items = Enumerable.Range(0, 9).Select(index => new CarouselItem(index)).ToArray();
			var carousel = new CarouselView
			{
				Loop = true,
				ItemsSource = items,
				ItemTemplate = new DataTemplate(() => new Label())
			};

			await RunDeferredScrollTest(carousel, items, items[1], () =>
			{
				carousel.ScrollTo(items[3], animate: false);

				if (duringFirstScroll)
				{
					carousel.Scrolled += RequestLatestItem;
				}
				else
				{
					carousel.ScrollTo(items[1], animate: false);
				}
			});

			void RequestLatestItem(object sender, ItemsViewScrolledEventArgs args)
			{
				if (args.CenterItemIndex < 0)
				{
					return;
				}

				carousel.Scrolled -= RequestLatestItem;
				carousel.ScrollTo(items[1], animate: false);
			}
		}

		Task RunDeferredScrollTest(CarouselView carousel, CarouselItem[] items, CarouselItem target, System.Action queueRequests)
		{
			CarouselViewHandler queuedHandler = null;
			// Queue on the window's handler before MAUI measures or arranges it.
			carousel.HandlerChanged += OnHandlerChanged;
			return CreateHandlerAndAddToWindow<CarouselViewHandler>(carousel, handler =>
			{
				Assert.Same(queuedHandler, handler);
				return AssertDeferredScrollReachedItem(handler, carousel, items, target);
			});

			void OnHandlerChanged(object sender, System.EventArgs args)
			{
				if (carousel.Handler is not CarouselViewHandler handler)
				{
					return;
				}

				carousel.HandlerChanged -= OnHandlerChanged;
				Assert.Equal(0, handler.PlatformView.ChildCount);
				queueRequests();
				queuedHandler = handler;
			}
		}

		async Task AssertDeferredScrollReachedItem(CarouselViewHandler handler, CarouselView carousel, CarouselItem[] items, CarouselItem target)
		{
			var recyclerView = handler.PlatformView;
			var reachedTarget = await Wait(() =>
				recyclerView.ScrollState == RecyclerView.ScrollStateIdle &&
				carousel.Position == 1 &&
				ReferenceEquals(carousel.CurrentItem, target) &&
				GetPlatformPosition(handler) % items.Length == 1);

			Assert.True(reachedTarget,
				$"Expected the deferred scroll to reach position 1. Position: {carousel.Position}, " +
				$"current item index: {System.Array.IndexOf(items, carousel.CurrentItem)}, adapter position: {GetPlatformPosition(handler)}, " +
				$"scroll state: {recyclerView.ScrollState}, viewport: {recyclerView.Width}x{recyclerView.Height}, children: {recyclerView.ChildCount}.");
		}

		[Theory]
		[InlineData(false, 2, false, false, false)]
		[InlineData(true, 0, false, false, false)]
		[InlineData(true, 1, true, false, false)]
		[InlineData(true, 0, true, false, false)]
		[InlineData(true, 1, true, true, false)]
		[InlineData(false, 2, true, false, true)]
		public async Task LatestStartupSelectionSupersedesCurrentItemWithoutBlockingLaterScroll(
			bool selectByCurrentItem, int expectedIndex, bool afterReplay, bool animateReplacement, bool explicitScrollTo)
		{
			SetupBuilder();

			var items = new[] { "A", "B", "C", "D", "E" };
			var carouselView = new CarouselView
			{
				ItemsSource = items,
				Loop = true,
				IsScrollAnimated = false,
				ItemTemplate = new DataTemplate(() =>
				{
					var label = new Label();
					label.SetBinding(Label.TextProperty, ".");
					return label;
				})
			};

			bool selectedBeforeLayout = false;
			bool selectedBeforeReplayWasLaidOut = false;
			bool animatedReplacement = false;
			carouselView.Scrolled += (_, _) => animatedReplacement |= carouselView.IsScrolling;
			carouselView.HandlerChanged += SelectBeforeLayout;
			void SelectBeforeLayout(object sender, System.EventArgs args)
			{
				if (carouselView.Handler?.PlatformView is not RecyclerView recyclerView)
					return;

				carouselView.HandlerChanged -= SelectBeforeLayout;
				selectedBeforeLayout = !recyclerView.IsLaidOut;
				carouselView.CurrentItem = items[4];
				if (afterReplay)
				{
					// The handler's global layout listener runs first and requests the replayed jump.
					new GenericGlobalLayoutListener((listener, _) =>
					{
						listener.Invalidate();
						selectedBeforeReplayWasLaidOut = recyclerView.IsLayoutRequested &&
							recyclerView.GetCenteredView() is ItemContentView { View: VisualElement element } &&
							Equals(element.BindingContext, items[0]);
						carouselView.IsScrollAnimated = animateReplacement;
						if (explicitScrollTo)
							carouselView.ScrollTo(expectedIndex, position: ScrollToPosition.Center, animate: false);
						else
							carouselView.CurrentItem = items[expectedIndex];
					}, recyclerView);
				}
				else if (selectByCurrentItem)
					carouselView.CurrentItem = items[expectedIndex];
				else
					carouselView.Position = expectedIndex;
			}

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carouselView, async handler =>
			{
				var recyclerView = handler.PlatformView;
				Assert.True(selectedBeforeLayout, "The initial startup selection should be requested before the first native layout.");
				await AssertEventually(() => (!afterReplay || (!recyclerView.IsLayoutRequested && !carouselView.IsScrolling)) && IsSelected(expectedIndex),
					timeout: 5000, message: "The latest startup selection should be centered.");
				if (afterReplay)
					Assert.True(selectedBeforeReplayWasLaidOut, "The new selection should be made after replay but before the jump is laid out.");
				if (animateReplacement)
					Assert.True(animatedReplacement, "The replacement selection should scroll with animation.");

				carouselView.Position = 3;
				await AssertEventually(() => IsSelected(3), timeout: 5000, message: "A later Position should select and center D.");

				bool IsSelected(int index) =>
					carouselView.Position == index &&
					Equals(carouselView.CurrentItem, items[index]) &&
					recyclerView.GetCenteredView() is ItemContentView { View: VisualElement element } &&
					Equals(element.BindingContext, items[index]);
			});
		}

		[Theory]
		[InlineData(true, 1)]
		[InlineData(false, 4)]
		public async Task LatestSelectionWinsDuringItemsSourceReset(bool positionLast, int expectedIndex)
		{
			SetupBuilder();

			var items = new[] { "A", "B", "C", "D", "E" };
			var carouselView = new CarouselView
			{
				ItemsSource = items,
				Position = 2,
				Loop = true,
				IsScrollAnimated = false,
				ItemTemplate = new DataTemplate(() => new Label())
			};

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carouselView, async handler =>
			{
				var recyclerView = handler.PlatformView;
				await AssertEventually(() => IsSelected(2), timeout: 5000, message: "The initial carousel should center C.");

				bool selectedDuringReset = false;
				carouselView.CurrentItemChanged += SelectDuringReset;
				carouselView.ItemsSource = items.ToArray();

				Assert.True(selectedDuringReset, "The new selection should be requested during the adapter reset.");
				await AssertEventually(() => IsSelected(expectedIndex), timeout: 5000, message: "The new adapter should center the latest selection.");

				void SelectDuringReset(object sender, CurrentItemChangedEventArgs args)
				{
					if (args.CurrentItem is not null)
						return;

					carouselView.CurrentItemChanged -= SelectDuringReset;
					selectedDuringReset = true;
					if (positionLast)
						carouselView.CurrentItem = items[4];
					else
						carouselView.PositionChanged += SelectFromPositionChanged;

					carouselView.Position = 1;
				}

				void SelectFromPositionChanged(object sender, PositionChangedEventArgs args)
				{
					carouselView.PositionChanged -= SelectFromPositionChanged;
					carouselView.CurrentItem = items[4];
				}

				bool IsSelected(int index) =>
					carouselView.Position == index &&
					Equals(carouselView.CurrentItem, items[index]) &&
					recyclerView.GetCenteredView() is ItemContentView { View: VisualElement element } &&
					Equals(element.BindingContext, items[index]);
			});
		}

		[Theory]
		[InlineData(0)]
		[InlineData(2)]
		public async Task PositionAssignmentAfterRemovingCurrentItemIsPreserved(int initialPosition)
		{
			SetupBuilder();

			var items = new ObservableCollection<string> { "A", "B", "C", "D", "E" };
			var carouselView = new CarouselView
			{
				ItemsSource = items,
				Position = initialPosition,
				Loop = true,
				ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepItemsInView,
				IsScrollAnimated = false,
				ItemTemplate = new DataTemplate(() =>
				{
					var label = new Label();
					label.SetBinding(Label.TextProperty, ".");
					return label;
				})
			};

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carouselView, async handler =>
			{
				var recyclerView = handler.PlatformView;
				await AssertEventually(() => IsSelected(initialPosition), timeout: 5000,
					message: "The initial carousel should center the selected item.");

				await InvokeOnMainThreadAsync(() =>
				{
					items.RemoveAt(initialPosition);
					carouselView.Position = 3;
					Assert.Equal("E", carouselView.CurrentItem);
				});

				await AssertEventually(() => IsSelected(3), timeout: 5000,
					message: "The Position assigned after removing the current item should remain selected.");

				bool IsSelected(int index) =>
					carouselView.Position == index &&
					Equals(carouselView.CurrentItem, items[index]) &&
					recyclerView.GetCenteredView() is ItemContentView { View: VisualElement element } &&
					Equals(element.BindingContext, items[index]);
			});
		}

		[Fact]
		public async Task LoopingCarouselItemsUpdatingScrollModeControlsAppend()
		{
			SetupBuilder();

			var items = new ObservableCollection<string> { "A", "B" };
			var carouselView = new CarouselView
			{
				ItemsSource = items,
				Loop = true,
				ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepItemsInView,
				IsScrollAnimated = false,
				ItemTemplate = new DataTemplate(() =>
				{
					var label = new Label();
					label.SetBinding(Label.TextProperty, ".");
					return label;
				})
			};

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carouselView, async handler =>
			{
				var recyclerView = handler.PlatformView;
				await AssertEventually(() => IsSelected(0), timeout: 5000,
					message: "The initial carousel should center A.");

				await InvokeOnMainThreadAsync(() => items.Add("C"));
				await AssertEventually(() => IsSelected(0), timeout: 5000,
					message: "KeepItemsInView should retain the first item after an append.");

				await InvokeOnMainThreadAsync(() =>
				{
					carouselView.ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepLastItemInView;
					items.Add("D");
				});
				await AssertEventually(() => IsSelected(3), timeout: 5000,
					message: "KeepLastItemInView should select the appended item.");

				await InvokeOnMainThreadAsync(() => items.Add("E"));
				await AssertEventually(() => IsSelected(4), timeout: 5000,
					message: "Repeated KeepLastItemInView appends should select the new last item.");

				await InvokeOnMainThreadAsync(() =>
				{
					carouselView.ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset;
					items.Add("F");
				});
				await AssertEventually(() => IsSelected(4), timeout: 5000,
					message: "KeepScrollOffset should retain the currently centered item.");

				await InvokeOnMainThreadAsync(() =>
				{
					carouselView.ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepItemsInView;
					items.Add("G");
				});
				await AssertEventually(() => IsSelected(0), timeout: 5000,
					message: "Switching back to KeepItemsInView should select the first item.");

				bool IsSelected(int index) =>
					!recyclerView.IsLayoutRequested &&
					recyclerView.ScrollState == RecyclerView.ScrollStateIdle &&
					carouselView.Position == index &&
					Equals(carouselView.CurrentItem, items[index]) &&
					recyclerView.GetCenteredView() is ItemContentView { View: VisualElement element } &&
					Equals(element.BindingContext, items[index]);
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task SelectingCurrentItemInsideCurrentItemChangedUpdatesRenderedItem(bool loop)
		{
			SetupBuilder();

			var items = new[] { "A", "B", "C" };
			var carouselView = new CarouselView
			{
				ItemsSource = items,
				Loop = loop,
				IsScrollAnimated = false,
				ItemTemplate = new DataTemplate(() =>
				{
					var label = new Label();
					label.SetBinding(Label.TextProperty, ".");
					return label;
				})
			};

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carouselView, async handler =>
			{
				var recyclerView = handler.PlatformView;
				await recyclerView.WaitForLayoutOrNonZeroSize();

				Label GetCenteredLabel()
				{
					var cell = recyclerView.FindChildViewUnder(
						recyclerView.Width / 2f, recyclerView.Height / 2f) as ItemContentView;
					return cell?.View as Label;
				}

				await AssertEventually(
					() => carouselView.Position == 0
						&& Equals(carouselView.CurrentItem, items[0])
						&& Equals(GetCenteredLabel()?.BindingContext, items[0]),
					message: "The carousel should initially display A.");

				bool redirected = false;
				carouselView.CurrentItemChanged += (_, args) =>
				{
					if (!redirected && Equals(args.CurrentItem, items[1]))
					{
						redirected = true;
						carouselView.CurrentItem = items[2];
					}
				};

				// Use the next native adapter position, including the virtual range in loop mode.
				// This exercises renderer synchronization without a MAUI ScrollTo request in flight.
				var initialCell = recyclerView.FindChildViewUnder(
					recyclerView.Width / 2f, recyclerView.Height / 2f);
				Assert.NotNull(initialCell);
				var initialAdapterPosition = recyclerView.GetChildAdapterPosition(initialCell);
				Assert.NotEqual(RecyclerView.NoPosition, initialAdapterPosition);
				recyclerView.SmoothScrollToPosition(initialAdapterPosition + 1);

				var synchronized = await Wait(
					() => redirected
						&& Equals(carouselView.CurrentItem, items[2])
						&& carouselView.Position == 2
						&& recyclerView.ScrollState == RecyclerView.ScrollStateIdle
						&& Equals(GetCenteredLabel()?.BindingContext, items[2])
						&& GetCenteredLabel()?.Text == items[2]);

				var finalLabel = GetCenteredLabel();
				Assert.True(synchronized,
					$"Loop={loop}, Redirected={redirected}, CurrentItem={carouselView.CurrentItem}, " +
					$"Position={carouselView.Position}, ScrollState={recyclerView.ScrollState}, " +
					$"CenteredItem={finalLabel?.BindingContext}, RenderedText={finalLabel?.Text}. " +
					"Expected CurrentItem C, Position 2, and C rendered at the center after scrolling settles.");

				Assert.True(redirected);
				Assert.Equal(items[2], carouselView.CurrentItem);
				Assert.Equal(2, carouselView.Position);
				var centeredLabel = Assert.IsType<Label>(GetCenteredLabel());
				Assert.Equal(items[2], centeredLabel.BindingContext);
				Assert.Equal(items[2], centeredLabel.Text);
			});
		}

		class CarouselItem
		{
			public CarouselItem(int index) => Index = index;

			public int Index { get; }
		}

		[Fact(DisplayName = "Vertical Drag On Horizontal CarouselView Is Not Intercepted")]
		public async Task VerticalDragOnHorizontalCarouselIsNotIntercepted()
		{
			SetupBuilder();

			var data = new ObservableCollection<string> { "Item 1", "Item 2", "Item 3" };

			var template = new DataTemplate(() => new Grid { new Label() });

			var carouselView = new CarouselView
			{
				ItemTemplate = template,
				ItemsSource = data,
				IsSwipeEnabled = true,
			};

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carouselView, async (handler) =>
			{
				var recyclerView = handler.PlatformView;
				await recyclerView.WaitForLayoutOrNonZeroSize();

				// A vertical-dominant drag with a horizontal component large enough that the base
				// RecyclerView would otherwise treat it as a horizontal page swipe. The fix must
				// detect the off-axis gesture and delegate it to nested scrollable content, so
				// OnInterceptTouchEvent returns false. Without the fix, the carousel intercepts it.
				bool intercepted = SimulateDragIntercept(recyclerView, deltaX: 80, deltaY: 400);

				Assert.False(intercepted);
			});
		}

		// Adding items to a looping carousel moves it to another copy of the current item. The snap
		// helper kept the old copy's adapter position, so the next swipe went to an item near that
		// position instead of the next item.
		[Fact(DisplayName = "Swiping Looping CarouselView After Adding Items Moves To The Next Item")]
		public async Task SwipingLoopingCarouselViewAfterAddingItemsMovesToTheNextItem()
		{
			SetupBuilder();

			var items = new ObservableCollection<string>(Enumerable.Range(0, 10).Select(i => $"Item {i}"));
			var carouselView = new CarouselView
			{
				Loop = true,
				ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset,
				HeightRequest = 200,
				WidthRequest = 300,
				ItemsSource = items,
				ItemTemplate = new DataTemplate(() =>
				{
					var label = new Label();
					label.SetBinding(Label.TextProperty, ".");
					return label;
				})
			};

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carouselView, async (handler) =>
			{
				var recyclerView = GetPlatformCarouselView(handler);
				await recyclerView.WaitForLayoutOrNonZeroSize();

				// Wait for the carousel to center the first item and finish its initial scroll requests.
				await AssertEventually(() => GetPlatformPosition(handler) % items.Count == 0, timeout: 5000,
					message: "The carousel didn't center the first item.");
				await Task.Delay(500);

				await SwipeToNextItem(expectedPosition: 1);

				// Without the fix, the first swipe after adding items skipped ahead and the swipe
				// after a second addition scrolled back.
				await AddItemsAndSwipeToNextItem(expectedPosition: 2);
				await AddItemsAndSwipeToNextItem(expectedPosition: 3);

				async Task AddItemsAndSwipeToNextItem(int expectedPosition)
				{
					var position = expectedPosition - 1;
					var start = items.Count;
					for (int i = start; i < start + 10; i++)
					{
						items.Add($"Item {i}");
					}

					// The carousel re-centers the current item among the new item count once it has processed the change.
					await AssertEventually(() => GetPlatformPosition(handler) % items.Count == position, timeout: 5000,
						message: $"The carousel didn't re-center item {position} after the items were added.");
					Assert.Equal(position, carouselView.Position);

					await SwipeToNextItem(expectedPosition);
				}

				async Task SwipeToNextItem(int expectedPosition)
				{
					await SimulateSwipeToNext(recyclerView);
					await AssertEventually(() => recyclerView.ScrollState == RecyclerView.ScrollStateIdle, timeout: 5000);
					Assert.Equal(expectedPosition, carouselView.Position);
					Assert.Equal(items[expectedPosition], carouselView.CurrentItem);

					// The item on screen must be the current item, not a cell bound before the items were added.
					var centeredView = Assert.IsAssignableFrom<ItemContentView>(recyclerView.GetCenteredView());
					Assert.Equal(items[expectedPosition], (centeredView.View as VisualElement)?.BindingContext);
				}
			});
		}

		// Dispatches a quick right-to-left drag across most of the RecyclerView, like a swipe to the next item.
		static async Task SimulateSwipeToNext(RecyclerView recyclerView)
		{
			const int steps = 10;
			float y = recyclerView.Height / 2f;
			float startX = recyclerView.Width * 0.9f;
			float endX = recyclerView.Width * 0.1f;
			long downTime = global::Android.OS.SystemClock.UptimeMillis();

			var down = MotionEvent.Obtain(downTime, downTime, MotionEventActions.Down, startX, y, 0);
			recyclerView.DispatchTouchEvent(down);
			down.Recycle();

			for (int i = 1; i <= steps; i++)
			{
				await Task.Delay(10);
				float x = startX + (endX - startX) * i / steps;
				var move = MotionEvent.Obtain(downTime, global::Android.OS.SystemClock.UptimeMillis(), MotionEventActions.Move, x, y, 0);
				recyclerView.DispatchTouchEvent(move);
				move.Recycle();
			}

			var up = MotionEvent.Obtain(downTime, global::Android.OS.SystemClock.UptimeMillis(), MotionEventActions.Up, endX, y, 0);
			recyclerView.DispatchTouchEvent(up);
			up.Recycle();

			// Let the snap scroll start before waiting for it to settle.
			await Task.Delay(100);
		}

		// Dispatches a synthetic down/move/up gesture to the RecyclerView's touch-interception
		// pipeline and reports whether the move was intercepted by the carousel.
		static bool SimulateDragIntercept(RecyclerView recyclerView, float deltaX, float deltaY)
		{
			const float startX = 200f;
			const float startY = 200f;
			long downTime = global::Android.OS.SystemClock.UptimeMillis();

			var down = MotionEvent.Obtain(downTime, downTime, MotionEventActions.Down, startX, startY, 0);
			recyclerView.OnInterceptTouchEvent(down);
			down.Recycle();

			var move = MotionEvent.Obtain(downTime, downTime + 16, MotionEventActions.Move, startX + deltaX, startY + deltaY, 0);
			bool intercepted = recyclerView.OnInterceptTouchEvent(move);
			move.Recycle();

			var up = MotionEvent.Obtain(downTime, downTime + 32, MotionEventActions.Up, startX + deltaX, startY + deltaY, 0);
			recyclerView.OnInterceptTouchEvent(up);
			up.Recycle();

			return intercepted;
		}

		RecyclerView GetPlatformCarouselView(CarouselViewHandler carouselViewHandler) =>
			carouselViewHandler.PlatformView;

		int GetPlatformPosition(CarouselViewHandler carouselViewHandler)
		{
			var recyclerView = GetPlatformCarouselView(carouselViewHandler);

			var linearLayoutManager = recyclerView.GetLayoutManager() as LinearLayoutManager;

			if (linearLayoutManager is not null)
			{
				return linearLayoutManager.FindFirstCompletelyVisibleItemPosition();
			}

			return -1;
		}

		bool CheckPosition(int positionA, int positionB)
		{

			string s1 = positionA.ToString();
			string s2 = positionB.ToString();

			int n1 = s1.Length;
			int n2 = s2.Length;

			if (n1 < n2)
			{
				return false;
			}

			for (int i = 0; i < n2; i++)
			{
				if (s1[n1 - i - 1] != s2[n2 - i - 1])
				{
					return false;
				}
			}

			return true;
		}

		[Fact(DisplayName = "IndicatorView Provides Correct TalkBack Accessibility Description")]
		public async Task IndicatorViewProvidesCorrectTalkBackAccessibilityDescription()
		{
			SetupBuilder();

			var carouselView = new CarouselView
			{
				ItemsSource = new[] { "Item 1", "Item 2", "Item 3" }
			};

			var indicatorView = new IndicatorView();
			carouselView.IndicatorView = indicatorView;

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carouselView, async (handler) =>
			{
				await handler.PlatformView.WaitForLayoutOrNonZeroSize();

				var indicatorHandler = CreateHandler<IndicatorViewHandler>(indicatorView);
				var mauiPageControl = indicatorHandler.PlatformView as MauiPageControl;

				Assert.NotNull(mauiPageControl);
				Assert.Equal(3, mauiPageControl.ChildCount);

				// Verify the selected indicator (position 0)
				var firstIndicator = mauiPageControl.GetChildAt(0) as ImageView;
				Assert.NotNull(firstIndicator);
				Assert.Equal("Item 1 of 3, selected", firstIndicator.ContentDescription);

				// Verify non-selected indicators
				var secondIndicator = mauiPageControl.GetChildAt(1) as ImageView;
				Assert.NotNull(secondIndicator);
				Assert.Equal("Item 2 of 3", secondIndicator.ContentDescription);

				var thirdIndicator = mauiPageControl.GetChildAt(2) as ImageView;
				Assert.NotNull(thirdIndicator);
				Assert.Equal("Item 3 of 3", thirdIndicator.ContentDescription);

				// Change the selected position and verify descriptions update correctly
				await InvokeOnMainThreadAsync(() => carouselView.Position = 1);
				await handler.PlatformView.WaitForLayoutOrNonZeroSize();

				Assert.Equal("Item 1 of 3", (mauiPageControl.GetChildAt(0) as ImageView)?.ContentDescription);
				Assert.Equal("Item 2 of 3, selected", (mauiPageControl.GetChildAt(1) as ImageView)?.ContentDescription);
				Assert.Equal("Item 3 of 3", (mauiPageControl.GetChildAt(2) as ImageView)?.ContentDescription);
			});
		}
	}
}