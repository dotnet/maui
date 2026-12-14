using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Reflection;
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
		[InlineData(false, 0, 0, 0, false)]
		[InlineData(true, 0, 0, 0, false)]
		[InlineData(false, 20, 0, 0, false)]
		[InlineData(true, 20, 0, 0, false)]
		[InlineData(false, 0, 20, -20, false)]
		[InlineData(true, 0, 20, -20, false)]
		[InlineData(false, 0, 20, 20, false)]
		[InlineData(true, 0, 20, 20, false)]
		[InlineData(false, 0, 0, 0, true)]
		[InlineData(true, 0, 0, 0, true)]
		public async Task SourceReplacementAtFirstPageDoesNotSelectReplacementItemInsideSetter(
			bool redirectSelection, int verticalPeek, int leftPeek, int rightPeek, bool loop)
		{
			SetupBuilder();
			var items = new[] { "First", "Second", "Third" };
			var replacement = new[] { "New First", "New Second", "New Third" };
			var carousel = new CarouselView
			{
				Loop = loop,
				PeekAreaInsets = new Thickness(leftPeek, verticalPeek, rightPeek, verticalPeek),
				WidthRequest = 300,
				HeightRequest = 200,
				ItemsSource = items,
				IsScrollAnimated = false,
				ItemTemplate = new DataTemplate(() => new Label())
			};

			await CreateHandlerAndAddToWindow<CarouselViewHandler2>(carousel, async handler =>
			{
				var controller = Assert.IsType<CarouselViewController2>(handler.Controller);
				await AssertEventually(() => controller.InitialPositionSet && carousel.Position == 0 &&
					ReferenceEquals(carousel.CurrentItem, items[0]) && !controller.IsScrollInteractionActive());

				var changes = new List<object>();
				var commandItems = new List<object>();
				carousel.CurrentItemChanged += (_, e) => changes.Add(e.CurrentItem);
				carousel.CurrentItemChangedCommand = new Command(() => commandItems.Add(carousel.CurrentItem));
				carousel.ItemsSource = replacement;
				Assert.Null(carousel.CurrentItem);
				Assert.DoesNotContain(replacement[0], changes);
				Assert.DoesNotContain(replacement[0], commandItems);
				if (redirectSelection)
				{
					carousel.CurrentItem = replacement[2];
					await AssertEventually(() => carousel.Position == 2 && ReferenceEquals(carousel.CurrentItem, replacement[2]));
					Assert.DoesNotContain(replacement[0], changes);
					Assert.DoesNotContain(replacement[0], commandItems);
				}
				else
				{
					await AssertEventually(() => ReferenceEquals(carousel.CurrentItem, replacement[0]));
					Assert.Equal(new object[] { null, replacement[0] }, changes);
					Assert.Equal(new object[] { null, replacement[0] }, commandItems);
				}
			});
		}

		[Theory]
		[InlineData(true, 1, false, 0)]
		[InlineData(true, 1, true, 0)]
		[InlineData(true, 2, false, 0)]
		[InlineData(true, 2, true, 0)]
		[InlineData(true, 1, false, 20)]
		[InlineData(true, 1, true, 20)]
		[InlineData(true, 2, false, 20)]
		[InlineData(true, 2, true, 20)]
		[InlineData(false, 1, false, 20)]
		[InlineData(false, 1, true, 20)]
		[InlineData(false, 2, false, 20)]
		[InlineData(false, 2, true, 20)]
		[InlineData(false, 2, false, 0, false, 1)]
		[InlineData(false, 2, true, 0, false, 1)]
		[InlineData(false, 2, false, 0, true, 1)]
		[InlineData(false, 2, true, 0, true, 1)]
		[InlineData(false, 2, false, 0, true, 1, SnapPointsType.MandatorySingle)]
		[InlineData(false, 2, true, 0, true, 1, SnapPointsType.MandatorySingle)]
		[InlineData(false, 2, false, 0, true, 1, SnapPointsType.MandatorySingle, 10)]
		[InlineData(false, 2, true, 0, true, 1, SnapPointsType.MandatorySingle, 10)]
		[InlineData(false, 2, false, 0, true, 1, SnapPointsType.MandatorySingle, 0, SnapPointsAlignment.Start)]
		[InlineData(false, 2, true, 0, true, 1, SnapPointsType.MandatorySingle, 0, SnapPointsAlignment.Start)]
		[InlineData(false, 2, false, 0, true, 1, SnapPointsType.Mandatory, 10, SnapPointsAlignment.Center)]
		[InlineData(false, 2, true, 0, true, 1, SnapPointsType.Mandatory, 10, SnapPointsAlignment.Center)]
		public async Task ReplacingSourceWithSingletonDefersSelection(bool loop, int initialItemCount, bool assignCurrentItem,
			int horizontalPeek, bool vertical = false, int initialPosition = 0,
			SnapPointsType snapPointsType = SnapPointsType.None, int itemSpacing = 0,
			SnapPointsAlignment snapPointsAlignment = SnapPointsAlignment.Center)
		{
			SetupBuilder();
			var items = initialItemCount == 1 ? new[] { "First" } : new[] { "First", "Second" };
			var replacement = new[] { "Replacement" };
			var carousel = new CarouselView
			{
				Loop = loop,
				Position = initialPosition,
				PeekAreaInsets = new Thickness(horizontalPeek, 0),
				WidthRequest = 300,
				HeightRequest = 200,
				ItemsSource = items,
				IsScrollAnimated = false,
				ItemTemplate = new DataTemplate(() => new Label())
			};
			if (vertical)
			{
				carousel.ItemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Vertical)
				{
					SnapPointsType = snapPointsType,
					SnapPointsAlignment = snapPointsAlignment,
					ItemSpacing = itemSpacing
				};
			}

			await CreateHandlerAndAddToWindow<CarouselViewHandler2>(carousel, async handler =>
			{
				var controller = Assert.IsType<CarouselViewController2>(handler.Controller);
				await AssertEventually(() => controller.InitialPositionSet && carousel.Position == initialPosition &&
					ReferenceEquals(carousel.CurrentItem, items[initialPosition]) && !controller.IsScrollInteractionActive());

				var changes = new List<object>();
				var commandItems = new List<object>();
				carousel.CurrentItemChanged += (_, e) => changes.Add(e.CurrentItem);
				carousel.CurrentItemChangedCommand = new Command(() => commandItems.Add(carousel.CurrentItem));
				carousel.ItemsSource = replacement;
				Assert.Null(carousel.CurrentItem);
				Assert.Equal(new object[] { null }, changes);
				Assert.Equal(new object[] { null }, commandItems);
				if (assignCurrentItem)
				{
					carousel.CurrentItem = replacement[0];
					Assert.Same(replacement[0], carousel.CurrentItem);
					Assert.Equal(new object[] { null, replacement[0] }, changes);
					Assert.Equal(new object[] { null, replacement[0] }, commandItems);
				}

				var collectionView = controller.CollectionView;
				using var firstIndexPath = controller.GetScrollToIndexPath(0);
				await AssertEventually(() =>
				{
					if (carousel.Position != 0 || !ReferenceEquals(carousel.CurrentItem, replacement[0]) ||
						collectionView.CellForItem(firstIndexPath) is not TemplatedCell2 cell || cell.Hidden ||
						cell.PlatformHandler?.VirtualView is not View view || !ReferenceEquals(view.BindingContext, replacement[0]))
					{
						return false;
					}

					var frame = cell.ConvertRectToView(cell.Bounds, collectionView);
					var bounds = collectionView.Bounds;
					return Math.Abs((double)(vertical ? frame.GetMidY() - bounds.GetMidY() : frame.GetMidX() - bounds.GetMidX())) <= 1;
				});
				Assert.Equal(new object[] { null, replacement[0] }, changes);
				Assert.Equal(new object[] { null, replacement[0] }, commandItems);
			});
		}

		[Theory]
		[InlineData(false, SnapPointsType.MandatorySingle, false)]
		[InlineData(true, SnapPointsType.MandatorySingle, false)]
		[InlineData(false, SnapPointsType.MandatorySingle, true)]
		[InlineData(true, SnapPointsType.MandatorySingle, true)]
		[InlineData(false, SnapPointsType.Mandatory, false)]
		[InlineData(true, SnapPointsType.Mandatory, false)]
		[InlineData(false, SnapPointsType.Mandatory, true)]
		[InlineData(true, SnapPointsType.Mandatory, true)]
		public async Task ReplacingSpacedVerticalCenteredDefersFirstItemSelection(
			bool redirect, SnapPointsType snapPointsType, bool isScrollAnimated)
		{
			SetupBuilder();
			var items = new[] { "First", "Second" };
			var replacement = new[] { "New First", "New Second", "New Third" };
			var carousel = new CarouselView
			{
				Loop = false,
				Position = 1,
				WidthRequest = 300,
				HeightRequest = 200,
				ItemsSource = items,
				ItemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Vertical)
				{
					SnapPointsType = snapPointsType,
					SnapPointsAlignment = SnapPointsAlignment.Center,
					ItemSpacing = 10
				},
				IsScrollAnimated = isScrollAnimated,
				ItemTemplate = new DataTemplate(() => new Label())
			};

			await CreateHandlerAndAddToWindow<CarouselViewHandler2>(carousel, async handler =>
			{
				var controller = Assert.IsType<CarouselViewController2>(handler.Controller);
				await AssertEventually(() => controller.InitialPositionSet &&
					carousel.Position == 1 && ReferenceEquals(carousel.CurrentItem, items[1]) &&
					!controller.IsScrollInteractionActive());

				var changes = new List<object>();
				var commandItems = new List<object>();
				carousel.CurrentItemChanged += (_, e) => changes.Add(e.CurrentItem);
				carousel.CurrentItemChangedCommand = new Command(() => commandItems.Add(carousel.CurrentItem));

				carousel.ItemsSource = replacement;
				Assert.Null(carousel.CurrentItem);
				Assert.Equal(0, carousel.Position);
				Assert.Equal(new object[] { null }, changes);
				Assert.Equal(new object[] { null }, commandItems);

				var destination = redirect ? 2 : 0;
				if (redirect)
				{
					carousel.CurrentItem = replacement[destination];
				}

				var collectionView = controller.CollectionView;
				var indexPath = controller.GetScrollToIndexPath(destination);
				await AssertEventually(() =>
				{
					if (carousel.Position != destination || !ReferenceEquals(carousel.CurrentItem, replacement[destination]) ||
						collectionView.CellForItem(indexPath) is not TemplatedCell2 cell || cell.Hidden ||
						cell.PlatformHandler?.VirtualView is not View view || !ReferenceEquals(view.BindingContext, replacement[destination]))
					{
						return false;
					}

					var frame = cell.ConvertRectToView(cell.Bounds, collectionView);
					return Math.Abs((double)(frame.GetMidY() - collectionView.Bounds.GetMidY())) <= 1;
				});
				Assert.Equal(new object[] { null, replacement[destination] }, changes);
				Assert.Equal(new object[] { null, replacement[destination] }, commandItems);
			});
		}

		[Theory]
		[InlineData(false, SnapPointsType.None)]
		[InlineData(true, SnapPointsType.None)]
		[InlineData(false, SnapPointsType.None, SnapPointsAlignment.Center, false, 0, 0, 20)]
		[InlineData(true, SnapPointsType.None, SnapPointsAlignment.Center, false, 0, 0, 20)]
		[InlineData(false, SnapPointsType.MandatorySingle)]
		[InlineData(true, SnapPointsType.MandatorySingle)]
		[InlineData(false, SnapPointsType.Mandatory)]
		[InlineData(true, SnapPointsType.Mandatory)]
		[InlineData(false, SnapPointsType.MandatorySingle, SnapPointsAlignment.Start)]
		[InlineData(true, SnapPointsType.MandatorySingle, SnapPointsAlignment.Start)]
		[InlineData(false, SnapPointsType.MandatorySingle, SnapPointsAlignment.Start, false, 0, 20)]
		[InlineData(true, SnapPointsType.MandatorySingle, SnapPointsAlignment.Start, false, 0, 20)]
		[InlineData(false, SnapPointsType.Mandatory, SnapPointsAlignment.Start)]
		[InlineData(true, SnapPointsType.Mandatory, SnapPointsAlignment.Start)]
		[InlineData(false, SnapPointsType.MandatorySingle, SnapPointsAlignment.Start, true)]
		[InlineData(true, SnapPointsType.MandatorySingle, SnapPointsAlignment.Start, true)]
		[InlineData(false, SnapPointsType.Mandatory, SnapPointsAlignment.Start, true)]
		[InlineData(true, SnapPointsType.Mandatory, SnapPointsAlignment.Start, true)]
		[InlineData(false, SnapPointsType.MandatorySingle, SnapPointsAlignment.Start, false, 10)]
		[InlineData(true, SnapPointsType.MandatorySingle, SnapPointsAlignment.Start, false, 10)]
		[InlineData(false, SnapPointsType.Mandatory, SnapPointsAlignment.Start, false, 10)]
		[InlineData(true, SnapPointsType.Mandatory, SnapPointsAlignment.Start, false, 10)]
		[InlineData(false, SnapPointsType.Mandatory, SnapPointsAlignment.End)]
		[InlineData(true, SnapPointsType.Mandatory, SnapPointsAlignment.End)]
		[InlineData(false, SnapPointsType.MandatorySingle, SnapPointsAlignment.End, false, 10)]
		[InlineData(true, SnapPointsType.MandatorySingle, SnapPointsAlignment.End, false, 10)]
		[InlineData(false, SnapPointsType.MandatorySingle, SnapPointsAlignment.End, true, 10)]
		[InlineData(true, SnapPointsType.MandatorySingle, SnapPointsAlignment.End, true, 10)]
		[InlineData(false, SnapPointsType.Mandatory, SnapPointsAlignment.End, false, 10)]
		[InlineData(true, SnapPointsType.Mandatory, SnapPointsAlignment.End, false, 10)]
		[InlineData(false, SnapPointsType.Mandatory, SnapPointsAlignment.End, true, 10)]
		[InlineData(true, SnapPointsType.Mandatory, SnapPointsAlignment.End, true, 10)]
		public async Task ReplacingVerticalSourceFromNonzeroPositionDefersFirstItemSelection(bool assignCurrentItem,
			SnapPointsType snapPointsType, SnapPointsAlignment snapPointsAlignment = SnapPointsAlignment.Center,
			bool isScrollAnimated = false, int itemSpacing = 0, int horizontalPeek = 0, int verticalPeek = 0)
		{
			SetupBuilder();
			var items = new[] { "First", "Second" };
			var replacement = new[] { "New First", "New Second", "New Third" };
			var carousel = new CarouselView
			{
				Loop = false,
				Position = 1,
				WidthRequest = 300,
				HeightRequest = 200,
				ItemsSource = items,
				PeekAreaInsets = new Thickness(horizontalPeek, verticalPeek),
				ItemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Vertical)
				{
					SnapPointsType = snapPointsType,
					SnapPointsAlignment = snapPointsAlignment,
					ItemSpacing = itemSpacing
				},
				IsScrollAnimated = isScrollAnimated,
				ItemTemplate = new DataTemplate(() => new Label())
			};

			await CreateHandlerAndAddToWindow<CarouselViewHandler2>(carousel, async handler =>
			{
				var controller = Assert.IsType<CarouselViewController2>(handler.Controller);
				await AssertEventually(() => controller.InitialPositionSet &&
					carousel.Position == 1 && ReferenceEquals(carousel.CurrentItem, items[1]) &&
					!controller.IsScrollInteractionActive());
				if (isScrollAnimated || horizontalPeek != 0 || verticalPeek != 0)
				{
					await WaitForQueuedInitialPositionPasses();
				}

				var changes = new List<object>();
				var commandItems = new List<object>();
				carousel.CurrentItemChanged += (_, e) => changes.Add(e.CurrentItem);
				carousel.CurrentItemChangedCommand = new Command(() => commandItems.Add(carousel.CurrentItem));

				carousel.ItemsSource = replacement;
				Assert.Null(carousel.CurrentItem);
				Assert.Equal(new object[] { null }, changes);
				Assert.Equal(new object[] { null }, commandItems);

				var targetPosition = assignCurrentItem ? (verticalPeek == 0 ? 2 : 1) : 0;
				var targetItem = replacement[targetPosition];
				if (assignCurrentItem)
				{
					carousel.CurrentItem = targetItem;
					Assert.Same(targetItem, carousel.CurrentItem);
					Assert.Equal(new object[] { null, targetItem }, changes);
					Assert.Equal(new object[] { null, targetItem }, commandItems);
				}

				var collectionView = controller.CollectionView;
				using var targetIndexPath = controller.GetScrollToIndexPath(targetPosition);
				await AssertEventually(() =>
				{
					if (carousel.Position != targetPosition || !ReferenceEquals(carousel.CurrentItem, targetItem) ||
						controller.IsScrollInteractionActive() ||
						collectionView.CellForItem(targetIndexPath) is not TemplatedCell2 cell || cell.Hidden ||
						cell.PlatformHandler?.VirtualView is not View view || !ReferenceEquals(view.BindingContext, targetItem))
					{
						return false;
					}

					var frame = cell.ConvertRectToView(cell.Bounds, collectionView);
					var centerDelta = (double)(frame.GetMidY() - collectionView.Bounds.GetMidY());
					if (verticalPeek == 0)
					{
						return Math.Abs(centerDelta) <= 1;
					}

					double offset = collectionView.ContentOffset.Y;
					var inset = collectionView.AdjustedContentInset;
					double minimum = -inset.Top;
					double maximum = Math.Max(minimum, (double)(collectionView.ContentSize.Height - collectionView.Bounds.Height + inset.Bottom));
					return Math.Abs(offset - Math.Clamp(offset + centerDelta, minimum, maximum)) <= 1;
				});
				Assert.Equal(new object[] { null, targetItem }, changes);
				Assert.Equal(new object[] { null, targetItem }, commandItems);
			});
		}

		[Fact]
		public Task ReplacementResetPositionRedirectCentersRequestedItem() =>
			AssertReplacementPositionRedirectCentersRequestedItem(fromScrollCompletion: false, target: 3);

		[Fact]
		public Task ReplacementScrollCompletionPositionRedirectCentersRequestedItem() =>
			AssertReplacementPositionRedirectCentersRequestedItem(fromScrollCompletion: true, target: 2);

		[Fact]
		public Task ReplacementNullCurrentItemPositionRedirectCentersRequestedItem() =>
			AssertReplacementPositionRedirectCentersRequestedItem(fromScrollCompletion: false, target: 3, fromNullCurrentItem: true);

		[Theory]
		[InlineData(ScrollToMode.Position)]
		[InlineData(ScrollToMode.Element)]
		public async Task ReplacementResetPositionScrollToSupersedesCurrentItem(ScrollToMode mode)
		{
			if (!OperatingSystem.IsIOSVersionAtLeast(26))
			{
				return;
			}

			EnsureHandlerCreated(builder =>
			{
				builder.ConfigureMauiHandlers(handlers =>
				{
					handlers.AddHandler<CarouselView, ReplayTrackingCarouselViewHandler>();
					handlers.AddHandler<Label, LabelHandler>();
				});
			});
			var items = new[] { "First", "Second", "Third", "Fourth", "Fifth" };
			var replacement = new[] { "New First", "New Second", "New Third", "New Fourth", "New Fifth" };
			var indicator = new IndicatorView();
			var carousel = new CarouselView
			{
				Loop = false,
				Position = 4,
				WidthRequest = 200,
				HeightRequest = 300,
				HorizontalOptions = LayoutOptions.Center,
				VerticalOptions = LayoutOptions.Center,
				ItemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Vertical) { SnapPointsType = SnapPointsType.None },
				IsScrollAnimated = false,
				ItemsSource = items,
				IndicatorView = indicator,
				ItemTemplate = new DataTemplate(() => new Label())
			};

			await CreateHandlerAndAddToWindow<ReplayTrackingCarouselViewHandler>(carousel, async handler =>
			{
				var controller = Assert.IsType<ReplayTrackingCarouselViewController>(handler.Controller);
				await WaitForInitialPosition(controller);
				Assert.Same(items[4], carousel.CurrentItem);
				controller.SelectionScrolls.Clear();
				controller.SelectionScrollStarted = indexPath =>
				{
					if (indexPath.Item == 1)
					{
						controller.SelectionScrollStarted = null;
						// Deliver arrival inside the active Position setter even if UIKit omits it.
						controller.SetPosition(1);
					}
				};
				var positions = new List<int>();
				var currentItems = new List<object>();
				carousel.CurrentItemChanged += (_, args) => currentItems.Add(args.CurrentItem);
				carousel.PositionChanged += (_, args) =>
				{
					positions.Add(args.CurrentPosition);
					if (positions.Count == 1 && args.CurrentPosition == 0)
					{
						carousel.CurrentItem = replacement[1];
						if (mode == ScrollToMode.Position)
						{
							carousel.ScrollTo(3, position: ScrollToPosition.Center, animate: false);
						}
						else
						{
							carousel.ScrollTo(replacement[3], position: ScrollToPosition.Center, animate: false);
						}
					}
				};

				carousel.ItemsSource = replacement;
				Assert.Contains((1, UICollectionViewScrollPosition.CenteredVertically, false), controller.SelectionScrolls);
				// Give any wrongly scheduled Position debounce time to move the viewport back.
				await WaitForQueuedInitialPositionPasses();
				var collectionView = controller.CollectionView;
				using var targetPath = controller.GetScrollToIndexPath(3);
				await AssertEventually(() =>
				{
					if (carousel.Position != 3 || indicator.Position != 3 ||
						!ReferenceEquals(carousel.CurrentItem, replacement[3]) ||
						collectionView.CellForItem(targetPath) is not TemplatedCell2 { Hidden: false } cell ||
						cell.PlatformHandler?.VirtualView is not View view || !ReferenceEquals(view.BindingContext, replacement[3]))
					{
						return false;
					}

					var frame = cell.ConvertRectToView(cell.Bounds, collectionView);
					return Math.Abs((double)(frame.GetMidY() - collectionView.Bounds.GetMidY())) <= 1;
				});
				Assert.Equal(new[] { 0, 3 }, positions);
				Assert.Equal(new object[] { null, replacement[1], replacement[3] }, currentItems);
			});
		}

		[Fact]
		public Task SourceOffsetRepairPositionRedirectCentersReplacementItem() =>
			AssertSourceOffsetRepairRedirectCentersReplacementItem(scrollToMode: null);

		[Fact]
		public Task NonLoopingSourceOffsetRepairPositionRedirectCentersReplacementItem() =>
			AssertSourceOffsetRepairRedirectCentersReplacementItem(scrollToMode: null, loop: false, useNegativePeek: true);

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task SourceOffsetRepairCurrentItemRedirectCentersReplacementItem(bool loop) =>
			AssertSourceOffsetRepairRedirectCentersReplacementItem(scrollToMode: null, useCurrentItem: true, loop: loop);

		[Theory]
		[InlineData(ScrollToMode.Position, true, 3)]
		[InlineData(ScrollToMode.Element, true, 3)]
		[InlineData(ScrollToMode.Position, false, 3)]
		[InlineData(ScrollToMode.Element, false, 3)]
		[InlineData(ScrollToMode.Position, false, 0)]
		[InlineData(ScrollToMode.Element, false, 0)]
		public Task SourceOffsetRepairScrollToRedirectCentersReplacementItem(ScrollToMode scrollToMode, bool loop, int target) =>
			AssertSourceOffsetRepairRedirectCentersReplacementItem(scrollToMode, loop: loop, target: target);

		[Theory]
		[InlineData(ScrollToMode.Position, false, false, true)]
		[InlineData(ScrollToMode.Element, false, false, true)]
		[InlineData(ScrollToMode.Position, true, false, true)]
		[InlineData(ScrollToMode.Position, false, true, false)]
		[InlineData(ScrollToMode.Element, false, true, false)]
		[InlineData(ScrollToMode.Position, true, true, false)]
		[InlineData(ScrollToMode.Position, false, true, true)]
		public Task SourceOffsetRepairScrollToSupersedesCurrentItem(ScrollToMode mode, bool equalItems, bool animate, bool loop) =>
			AssertSourceOffsetRepairRedirectCentersReplacementItem(mode, loop: loop, firstCurrentItem: 1,
				equalItems: equalItems, animate: animate);

		[Theory]
		[InlineData(0, 0, 0, false, false)]
		[InlineData(8, 0, 0, false, false)]
		[InlineData(0, 20, -20, false, false)]
		[InlineData(8, 20, -20, false, false)]
		[InlineData(0, 0, 0, true, false)]
		[InlineData(0, 0, 0, true, true)]
		[InlineData(0, 0, 0, true, false, SnapPointsType.None, SnapPointsAlignment.Center, 1, true)]
		[InlineData(0, 0, 0, true, true, SnapPointsType.None, SnapPointsAlignment.Center, 1, true)]
		[InlineData(0, 20, 20, true, false, SnapPointsType.None, SnapPointsAlignment.Center, 1, true)]
		[InlineData(0, 20, 20, true, true, SnapPointsType.None, SnapPointsAlignment.Center, 1, true)]
		[InlineData(0, 0, 0, true, false, SnapPointsType.None, SnapPointsAlignment.Center, 2)]
		[InlineData(0, 0, 0, true, true, SnapPointsType.None, SnapPointsAlignment.Center, 2)]
		[InlineData(0, 20, -20, true, false, SnapPointsType.None, SnapPointsAlignment.Center, 2)]
		[InlineData(8, 0, 0, true, false, SnapPointsType.None, SnapPointsAlignment.Center, 2)]
		[InlineData(8, 0, 0, true, true, SnapPointsType.None, SnapPointsAlignment.Center, 2)]
		[InlineData(0, 20, 20, true, false)]
		[InlineData(0, 20, 20, true, true)]
		[InlineData(0, 20, 20, true, false, SnapPointsType.None, SnapPointsAlignment.Center, 2)]
		[InlineData(0, 20, 20, true, true, SnapPointsType.None, SnapPointsAlignment.Center, 2)]
		[InlineData(0, 20, 20, false, false)]
		[InlineData(0, 20, 20, false, false, SnapPointsType.Mandatory)]
		[InlineData(0, 20, 20, false, false, SnapPointsType.MandatorySingle)]
		[InlineData(0, 20, 20, false, false, SnapPointsType.Mandatory, SnapPointsAlignment.Start)]
		[InlineData(0, 20, 20, false, false, SnapPointsType.Mandatory, SnapPointsAlignment.End)]
		[InlineData(0, 0, 0, false, false, SnapPointsType.None, SnapPointsAlignment.Center, 1, true)]
		[InlineData(0, 0, 0, false, false, SnapPointsType.None, SnapPointsAlignment.Center, 1, false, EarlyResetRedirect.CurrentItem)]
		[InlineData(0, 0, 0, false, false, SnapPointsType.None, SnapPointsAlignment.Center, 1, false, EarlyResetRedirect.Position)]
		[InlineData(0, 0, 0, false, false, SnapPointsType.None, SnapPointsAlignment.Center, 1, false, EarlyResetRedirect.PositionThenCurrentItem)]
		[InlineData(0, 20, 20, false, false, SnapPointsType.None, SnapPointsAlignment.Center, 1, false, EarlyResetRedirect.ScrollTo)]
		public async Task FullPageVerticalReplacementPreservesOffsetAndSelectionResetOrder(
			int itemSpacing, int topPeek, int bottomPeek, bool loop, bool replaceWithMultipleItems,
			SnapPointsType snapPointsType = SnapPointsType.None, SnapPointsAlignment snapPointsAlignment = SnapPointsAlignment.Center,
			int oldLoopItemCount = 1, bool orientationHint = false, EarlyResetRedirect redirect = EarlyResetRedirect.None)
		{
			SetupCarouselViewHandler2();
			var items = new[] { "First", "Second", "Third", "Fourth", "Fifth" };
			if (loop)
				items = items[..oldLoopItemCount];
			var replacement = loop && !replaceWithMultipleItems
				? new[] { "New First" }
				: new[] { "New First", "New Second", "New Third", "New Fourth", "New Fifth" };
			int initialPosition = loop ? 0 : 2;
			var carousel = new CarouselView
			{
				Loop = loop,
				Position = initialPosition,
				WidthRequest = 200,
				HeightRequest = 300,
				HorizontalOptions = LayoutOptions.Center,
				VerticalOptions = LayoutOptions.Center,
				ItemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Vertical)
				{
					SnapPointsType = snapPointsType,
					SnapPointsAlignment = snapPointsAlignment,
					ItemSpacing = itemSpacing
				},
				PeekAreaInsets = new Thickness(0, topPeek, 0, bottomPeek),
				IsScrollAnimated = false,
				ItemsSource = items,
				ItemTemplate = new DataTemplate(() => new Label())
			};

			await CreateHandlerAndAddToWindow<CarouselViewHandler2>(carousel, async handler =>
			{
				var controller = Assert.IsType<CarouselViewController2>(handler.Controller);
				await WaitForInitialPosition(controller);
				Assert.False(controller.IsScrollInteractionActive());
				Assert.Equal(initialPosition, carousel.Position);
				Assert.Same(items[initialPosition], carousel.CurrentItem);
				Assert.True(controller.CollectionView.ContentOffset.Y > 0);
				var events = new List<string>();
				(object Item, int Position)? selectionAtOffsetReset = null;
				carousel.Scrolled += (_, _) =>
				{
					if (selectionAtOffsetReset is null && controller.CollectionView.ContentOffset.Y == 0)
					{
						events.Add("Scrolled");
						selectionAtOffsetReset = (carousel.CurrentItem, carousel.Position);
						if (ReferenceEquals(carousel.CurrentItem, items[initialPosition]))
						{
							switch (redirect)
							{
								case EarlyResetRedirect.CurrentItem:
									carousel.CurrentItem = replacement[3];
									break;
								case EarlyResetRedirect.Position:
									carousel.Position = 3;
									break;
								case EarlyResetRedirect.PositionThenCurrentItem:
									carousel.Position = 3;
									carousel.CurrentItem = replacement[4];
									break;
								case EarlyResetRedirect.ScrollTo:
									carousel.ScrollTo(0, position: ScrollToPosition.Center, animate: true);
									break;
							}
						}
					}
				};
				carousel.CurrentItemChanged += (_, args) =>
				{
					if (args.CurrentItem is null)
						events.Add("CurrentItem reset");
				};
				carousel.PositionChanged += (_, args) =>
				{
					if (args.CurrentPosition == 0)
						events.Add("Position reset");
				};

				var boundsSize = controller.CollectionView.Bounds.Size;
				if (orientationHint)
				{
					NSNotificationCenter.DefaultCenter.PostNotificationName(
						UIDevice.OrientationDidChangeNotification, UIDevice.CurrentDevice);
					Assert.False(controller.IsRotatingOrResizing());
					Assert.Equal(boundsSize, controller.CollectionView.Bounds.Size);
				}

				carousel.ItemsSource = replacement;
				if (orientationHint)
				{
					Assert.Equal(boundsSize, controller.CollectionView.Bounds.Size);
				}

				if (redirect != EarlyResetRedirect.None)
				{
					Assert.NotEmpty(events);
					Assert.Equal("Scrolled", events[0]);
					if (redirect != EarlyResetRedirect.Position || !OperatingSystem.IsIOSVersionAtLeast(26))
					{
						Assert.DoesNotContain("CurrentItem reset", events);
					}
					if (redirect == EarlyResetRedirect.CurrentItem)
					{
						Assert.Equal(new[] { "Scrolled" }, events);
					}
					var (item, position) = selectionAtOffsetReset.GetValueOrDefault();
					Assert.Same(items[initialPosition], item);
					Assert.Equal(initialPosition, position);
					var collectionView = controller.CollectionView;
					int selectedPosition = redirect switch
					{
						EarlyResetRedirect.ScrollTo => 0,
						EarlyResetRedirect.PositionThenCurrentItem => 4,
						_ => 3
					};
					var target = controller.GetScrollToIndexPath(selectedPosition);
					await AssertEventually(() => carousel.Position == selectedPosition &&
						ReferenceEquals(carousel.CurrentItem, replacement[selectedPosition]) &&
						!controller.HasPendingAnimatedScrollTo &&
						collectionView.CellForItem(target) is { Hidden: false } cell &&
						(redirect == EarlyResetRedirect.ScrollTo
							? Math.Abs((double)collectionView.ContentOffset.Y) <= 1
							: Math.Abs((double)(cell.ConvertRectToView(cell.Bounds, collectionView).GetMidY() -
								collectionView.Bounds.GetMidY())) <= 1));
					carousel.CurrentItem = replacement[1];
					await AssertEventually(() => carousel.Position == 1 && ReferenceEquals(carousel.CurrentItem, replacement[1]));
					return;
				}

				if (replaceWithMultipleItems)
				{
					Assert.NotEmpty(events);
					Assert.Equal("CurrentItem reset", events[0]);
				}
				else
				{
					Assert.Equal(loop ? new[] { "Scrolled", "CurrentItem reset" }
						: new[] { "Scrolled", "CurrentItem reset", "Position reset" }, events);
					var (item, position) = selectionAtOffsetReset.GetValueOrDefault();
					Assert.Same(items[initialPosition], item);
					Assert.Equal(initialPosition, position);
				}
				await AssertEventually(() => carousel.Position == 0 && ReferenceEquals(carousel.CurrentItem, replacement[0]));
				if (loop)
				{
					var collectionView = controller.CollectionView;
					var realPage = controller.GetScrollToIndexPath(0);
					await AssertEventually(() => collectionView.CellForItem(realPage) is { Hidden: false } cell &&
						Math.Abs((double)(cell.ConvertRectToView(cell.Bounds, collectionView).GetMidY() -
							collectionView.Bounds.GetMidY())) <= 1);
				}
			});
		}

		public enum EarlyResetRedirect
		{
			None,
			CurrentItem,
			Position,
			PositionThenCurrentItem,
			ScrollTo
		}

		[Theory]
		[InlineData(false, false, 1)]
		[InlineData(false, true, 1)]
		[InlineData(true, false, 1)]
		[InlineData(true, true, 1)]
		[InlineData(true, false, 2)]
		[InlineData(true, true, 2)]
		[InlineData(false, false, 1, true)]
		public async Task NegativePeekVerticalSourceReplacementResetsOffsetEarlyOnlyForSingleton(
			bool loop, bool replaceWithMultipleItems, int originalCount, bool orientationHint = false)
		{
			SetupCarouselViewHandler2();
			var items = new[] { "First", "Second" }[..originalCount];
			var replacement = replaceWithMultipleItems ? new[] { "New First", "New Second" } : new[] { "New First" };
			var carousel = new CarouselView
			{
				Loop = loop,
				WidthRequest = 200,
				HeightRequest = 300,
				HorizontalOptions = LayoutOptions.Center,
				VerticalOptions = LayoutOptions.Center,
				ItemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Vertical) { SnapPointsType = SnapPointsType.None },
				PeekAreaInsets = new Thickness(0, -20),
				IsScrollAnimated = false,
				ItemsSource = items,
				ItemTemplate = new DataTemplate(() => new Label())
			};

			await CreateHandlerAndAddToWindow<CarouselViewHandler2>(carousel, async handler =>
			{
				var controller = Assert.IsType<CarouselViewController2>(handler.Controller);
				await WaitForInitialPosition(controller);
				var collectionView = controller.CollectionView;
				Assert.False(controller.IsScrollInteractionActive());
				Assert.Equal(0, carousel.Position);
				Assert.Same(items[0], carousel.CurrentItem);
				var centeredOffset = collectionView.ContentOffset.Y;
				Assert.True(centeredOffset > 0);

				(object Item, int Position)? selectionAtOffsetReset = null;
				bool selectionReset = false;
				carousel.Scrolled += (_, _) =>
				{
					if (!selectionReset && selectionAtOffsetReset is null && collectionView.ContentOffset.Y == 0)
						selectionAtOffsetReset = (carousel.CurrentItem, carousel.Position);
				};
				carousel.CurrentItemChanged += (_, args) => selectionReset |= args.CurrentItem is null;

				if (orientationHint)
				{
					NSNotificationCenter.DefaultCenter.PostNotificationName(
						UIDevice.OrientationDidChangeNotification, UIDevice.CurrentDevice);
				}
				carousel.ItemsSource = replacement;

				Assert.True(selectionReset);
				if (replaceWithMultipleItems)
				{
					Assert.Null(selectionAtOffsetReset);
				}
				else
				{
					var (item, position) = selectionAtOffsetReset.GetValueOrDefault();
					Assert.Same(items[0], item);
					Assert.Equal(0, position);
				}
				await AssertEventually(() => carousel.Position == 0 && ReferenceEquals(carousel.CurrentItem, replacement[0]));
				if (loop)
				{
					var realPage = controller.GetScrollToIndexPath(0);
					await AssertEventually(() => collectionView.CellForItem(realPage) is { Hidden: false } cell &&
						cell.Bounds.Height > 0 &&
						Math.Abs((double)(cell.ConvertRectToView(cell.Bounds, collectionView).GetMidY() -
							collectionView.Bounds.GetMidY())) <= 1);
				}
				else
				{
					await AssertEventually(() => Math.Abs((double)(collectionView.ContentOffset.Y - centeredOffset)) <= 1);
				}
			});
		}

		[Fact]
		public async Task ReplacementClearedDuringOffsetResetStillClearsSelection()
		{
			SetupCarouselViewHandler2();
			var items = new[] { "First", "Second", "Third" };
			var replacement = new ObservableCollection<string> { "New First", "New Second", "New Third" };
			var carousel = new CarouselView
			{
				Loop = false,
				Position = 2,
				WidthRequest = 200,
				HeightRequest = 300,
				HorizontalOptions = LayoutOptions.Center,
				VerticalOptions = LayoutOptions.Center,
				ItemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Vertical) { SnapPointsType = SnapPointsType.None },
				IsScrollAnimated = false,
				ItemsSource = items,
				ItemTemplate = new DataTemplate(() => new Label())
			};

			await CreateHandlerAndAddToWindow<CarouselViewHandler2>(carousel, async handler =>
			{
				var controller = Assert.IsType<CarouselViewController2>(handler.Controller);
				await WaitForInitialPosition(controller);
				Assert.Same(items[2], carousel.CurrentItem);
				Assert.True(controller.CollectionView.ContentOffset.Y > 0);

				bool clearedDuringReset = false;
				carousel.Scrolled += (_, _) =>
				{
					if (!clearedDuringReset && controller.CollectionView.ContentOffset.Y == 0 &&
						ReferenceEquals(carousel.CurrentItem, items[2]))
					{
						clearedDuringReset = true;
						replacement.Clear();
					}
				};

				carousel.ItemsSource = replacement;

				Assert.True(clearedDuringReset);
				Assert.Empty(replacement);
				Assert.Null(carousel.CurrentItem);
				Assert.Equal(0, carousel.Position);
			});
		}

#if MACCATALYST
		[Fact]
		public Task SourceOffsetRepairAllowsReentrantScrollToFirstPage() =>
			AssertSourceOffsetRepairRedirectCentersReplacementItem(
				ScrollToMode.Position, loop: false, target: 0, useNegativePeek: true);
#endif

		[Fact]
		public Task PositionSupersedesAnimatedSourceOffsetRepairScrollTo() =>
			AssertSourceOffsetRepairRedirectCentersReplacementItem(ScrollToMode.Position, loop: false,
				animate: true, supersedingPosition: 2);

		[Fact]
		public async Task SettledAnimatedScrollToSupersedesPositionDuringSourceOffsetRepair()
		{
			if (!OperatingSystem.IsIOSVersionAtLeast(26))
			{
				return;
			}

			SetupCarouselViewHandler2();
			var items = new[] { "First", "Second", "Third", "Fourth", "Fifth" };
			var replacement = new[] { "New First", "New Second", "New Third", "New Fourth", "New Fifth" };
			var indicator = new IndicatorView();
			var carousel = new CarouselView
			{
				Loop = false,
				Position = 2,
				WidthRequest = 200,
				HeightRequest = 300,
				HorizontalOptions = LayoutOptions.Center,
				VerticalOptions = LayoutOptions.Center,
				ItemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Vertical) { SnapPointsType = SnapPointsType.None },
				PeekAreaInsets = new Thickness(0, 20, 0, 20),
				ItemsSource = items,
				IndicatorView = indicator,
				ItemTemplate = new DataTemplate(() => new Label())
			};

			await CreateHandlerAndAddToWindow<CarouselViewHandler2>(carousel, async handler =>
			{
				var controller = Assert.IsType<CarouselViewController2>(handler.Controller);
				await WaitForInitialPosition(controller);
				Assert.Same(items[2], carousel.CurrentItem);
				var collectionView = controller.CollectionView;
				Assert.True(collectionView.ContentOffset.Y > 1);
				bool redirected = false;
				carousel.Scrolled += (_, _) =>
				{
					if (!redirected && carousel.CurrentItem is null && carousel.Position == 0 &&
						Math.Abs((double)collectionView.ContentOffset.Y) <= 1)
					{
						redirected = true;
						carousel.Position = 3;
						Assert.Equal(3, carousel.Position);
						carousel.ScrollTo(0, position: ScrollToPosition.Center, animate: true);
					}
				};

				// Keep the positive-peek reset on the late repair path.
				NSNotificationCenter.DefaultCenter.PostNotificationName(
					UIDevice.OrientationDidChangeNotification, UIDevice.CurrentDevice);
				carousel.ItemsSource = replacement;

				Assert.True(redirected);
				Assert.Equal(0, carousel.Position);
				Assert.Equal(0, indicator.Position);
				Assert.Same(replacement[0], carousel.CurrentItem);
				Assert.False(controller.HasPendingAnimatedScrollTo);
			});
		}

		async Task AssertSourceOffsetRepairRedirectCentersReplacementItem(
			ScrollToMode? scrollToMode, bool useCurrentItem = false, bool loop = true, int target = 3,
			bool useNegativePeek = false, int? firstCurrentItem = null, bool equalItems = false, bool animate = false,
			bool clampedLastPage = false, int? supersedingPosition = null)
		{
			if (!useNegativePeek && !loop && !clampedLastPage && supersedingPosition is null &&
				!OperatingSystem.IsIOSVersionAtLeast(26))
			{
				return;
			}

			// A non-looping full-page layout now reports Scrolled before resetting selection.
			// Use paging-axis peek to exercise the late offset repair instead.
			bool negativePeek = useNegativePeek || (!loop && !clampedLastPage);
			bool clampedFirstPage = negativePeek && target == 0;
			bool debouncesPositionRedirect = scrollToMode is null && !useCurrentItem && OperatingSystem.IsIOSVersionAtLeast(26);
			SetupCarouselViewHandler2();
			var items = new[] { "First", "Second", "Third", "Fourth", "Fifth" };
			var replacement = new[] { "New First", "New Second", "New Third", "New Fourth", "New Fifth" };
			if (equalItems && firstCurrentItem is int equalItemIndex)
				replacement[equalItemIndex] = new string(replacement[target].AsSpan());

			var indicator = new IndicatorView();
			var carousel = new CarouselView
			{
				Loop = loop,
				Position = 2,
				WidthRequest = 200,
				HeightRequest = 300,
				HorizontalOptions = LayoutOptions.Center,
				VerticalOptions = LayoutOptions.Center,
				ItemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Vertical)
				{
					SnapPointsType = clampedLastPage ? SnapPointsType.Mandatory : SnapPointsType.None,
					ItemSpacing = !loop && !useNegativePeek && !clampedLastPage ? 8 : 0
				},
				PeekAreaInsets = clampedLastPage ? new Thickness(0, 20) :
					negativePeek ? new Thickness(0, -20) : Thickness.Zero,
				IsScrollAnimated = false,
				ItemsSource = items,
				IndicatorView = indicator,
				ItemTemplate = new DataTemplate(() => new Label())
			};

			await CreateHandlerAndAddToWindow<CarouselViewHandler2>(carousel, async handler =>
			{
				var controller = Assert.IsType<CarouselViewController2>(handler.Controller);
				await WaitForInitialPosition(controller);
				Assert.Same(items[2], carousel.CurrentItem);
				var collectionView = controller.CollectionView;
				var changes = new List<object>();
				carousel.CurrentItemChanged += (_, args) => changes.Add(args.CurrentItem);
				bool redirected = false;
				carousel.Scrolled += (_, _) =>
				{
					if (!redirected && carousel.CurrentItem is null && carousel.Position == 0)
					{
						redirected = true;
						if (firstCurrentItem is int first)
							carousel.CurrentItem = replacement[first];

						if (scrollToMode == ScrollToMode.Position)
						{
							carousel.ScrollTo(target, position: ScrollToPosition.Center, animate: animate);
						}
						else if (scrollToMode == ScrollToMode.Element)
						{
							carousel.ScrollTo(replacement[target], position: ScrollToPosition.Center, animate: animate);
						}
						else if (useCurrentItem)
						{
							carousel.CurrentItem = replacement[target];
						}
						else
						{
							carousel.Position = target;
						}
					}
				};

				if (clampedLastPage)
				{
					// Settled positive-peek layouts reset before selection clears. A pending
					// orientation hint keeps this case on the late repair path without moving the clamp.
					NSNotificationCenter.DefaultCenter.PostNotificationName(
						UIDevice.OrientationDidChangeNotification, UIDevice.CurrentDevice);
				}

				carousel.ItemsSource = replacement;
				Assert.True(redirected, "Native offset repair did not raise Scrolled with the replacement selection still unset.");
				if (supersedingPosition is int next)
				{
					Assert.True(controller.HasPendingAnimatedScrollTo);
					Assert.Null(carousel.CurrentItem);
					carousel.Position = next;
					if (OperatingSystem.IsIOSVersionAtLeast(26))
					{
						// An arrival from the superseded native animation must not undo the pending Position.
						controller.SetPosition(target);
						Assert.Equal(next, carousel.Position);
					}
				}
				int selected = supersedingPosition ?? target;
				if (!animate)
				{
					Assert.Equal(target, carousel.Position);
				}
				if (debouncesPositionRedirect)
				{
					Assert.Null(carousel.CurrentItem);
				}
				else if (!clampedFirstPage && !animate)
				{
					Assert.Same(replacement[target], carousel.CurrentItem);
				}

				using var targetPath = controller.GetScrollToIndexPath(selected);
				await AssertEventually(() =>
				{
					if (carousel.Position != selected || indicator.Position != selected ||
						!ReferenceEquals(carousel.CurrentItem, replacement[selected]) ||
						collectionView.CellForItem(targetPath) is not TemplatedCell2 { Hidden: false } cell ||
						cell.PlatformHandler?.VirtualView is not View view || !ReferenceEquals(view.BindingContext, replacement[selected]))
					{
						return false;
					}

					var frame = cell.ConvertRectToView(cell.Bounds, collectionView);
					if (clampedLastPage)
					{
						var maximumOffset = collectionView.ContentSize.Height - collectionView.Bounds.Height +
							collectionView.AdjustedContentInset.Bottom;
						return !controller.HasPendingAnimatedScrollTo &&
							Math.Abs((double)(collectionView.ContentOffset.Y - maximumOffset)) <= 1 &&
							Math.Abs((double)(frame.GetMidY() - collectionView.Bounds.GetMidY())) > 1;
					}

					double centerDelta = (double)(frame.GetMidY() - collectionView.Bounds.GetMidY());
					if (clampedFirstPage)
					{
						if (useNegativePeek)
						{
							// The separate Mac Catalyst edge regression only requires a visible selection.
							return true;
						}

						double offset = collectionView.ContentOffset.Y;
						double minimumOffset = -collectionView.AdjustedContentInset.Top;
						return Math.Abs(offset - Math.Max(minimumOffset, offset + centerDelta)) <= 1;
					}

					return Math.Abs(centerDelta) <= 1;
				}, message: "The redirect did not bring the requested replacement item into view.");
				if (!debouncesPositionRedirect)
				{
					if (firstCurrentItem is int first)
					{
						if (equalItems)
							Assert.Equal(new object[] { null, replacement[first] }, changes);
						else
							Assert.Equal(new object[] { null, replacement[first], replacement[target] }, changes);
						Assert.Same(replacement[first], changes[1]);
					}
					else
						Assert.Equal(new object[] { null, replacement[selected] }, changes);
				}

				if (scrollToMode is null)
				{
					carousel.Position = 1;
					await AssertEventually(() => carousel.Position == 1 && indicator.Position == 1 &&
						ReferenceEquals(carousel.CurrentItem, replacement[1]));
				}
			});
		}

		[Fact]
		public Task SourceOffsetRepairScrollToCompletesAtClampedLastPage() =>
			AssertSourceOffsetRepairRedirectCentersReplacementItem(ScrollToMode.Position, loop: false, target: 4,
				animate: true, clampedLastPage: true);

		[Theory]
		[InlineData(3, false, false, false, false, false, true, 0)]
		[InlineData(4, true, false, false, false, false, true, 0)]
		[InlineData(4, true, true, false, false, false, true, 0)]
		[InlineData(4, true, false, true, false, false, true, 0)]
		[InlineData(4, true, false, true, true, false, true, 0)]
		[InlineData(4, true, false, true, true, true, true, 0)]
		[InlineData(4, true, true, true, false, false, true, 0)]
		[InlineData(4, true, false, true, false, false, false, 0)]
		[InlineData(4, true, false, false, false, false, false, 0)]
		[InlineData(4, true, false, true, false, false, false, 4)]
		[InlineData(4, true, false, true, false, false, true, 4)]
		[InlineData(3, true, true, true, false, false, true, 0, true)]
		public async Task ReplacementRedirectReachesNativeDestination(
			int target, bool clampedEdge, bool superseded, bool redirectCurrentItem, bool resize,
			bool resizePagingAxis, bool animate, int initialPosition, bool supersedingPositionAtClampedEdge = false)
		{
			if ((!clampedEdge || superseded || resize) && !OperatingSystem.IsIOSVersionAtLeast(26))
			{
				return;
			}

			EnsureHandlerCreated(builder =>
			{
				builder.ConfigureMauiHandlers(handlers =>
				{
					handlers.AddHandler<CarouselView, ReplayTrackingCarouselViewHandler>();
					handlers.AddHandler<Label, LabelHandler>();
				});
			});
			var items = new[] { "First", "Second", "Third", "Fourth", "Fifth" };
			var replacement = new[] { "New First", "New Second", "New Third", "New Fourth", "New Fifth" };
			var indicator = new IndicatorView();
			var carousel = new CarouselView
			{
				Loop = false,
				Position = initialPosition,
				WidthRequest = 300,
				HeightRequest = clampedEdge ? 300 : 200,
				HorizontalOptions = LayoutOptions.Center,
				VerticalOptions = LayoutOptions.Center,
				ItemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Vertical) { SnapPointsType = SnapPointsType.None },
				PeekAreaInsets = clampedEdge ? new Thickness(0, 20, 0, 20) : Thickness.Zero,
				ItemsSource = items,
				IsScrollAnimated = animate,
				IndicatorView = indicator,
				ItemTemplate = new DataTemplate(() => new Label())
			};

			await CreateHandlerAndAddToWindow<ReplayTrackingCarouselViewHandler>(carousel, async handler =>
			{
				var controller = Assert.IsType<ReplayTrackingCarouselViewController>(handler.Controller);
				if (animate)
				{
					await WaitForInitialPosition(controller);
				}

				await AssertEventually(() => controller.InitialPositionSet && ReferenceEquals(carousel.CurrentItem, items[initialPosition]) &&
					!controller.IsScrollInteractionActive());
				controller.UpdateResizeState();
				controller.SelectionScrolls.Clear();

				var positions = new List<int>();
				carousel.PositionChanged += (_, e) => positions.Add(e.CurrentPosition);
				var changes = new List<object>();
				carousel.CurrentItemChanged += (_, e) =>
				{
					changes.Add(e.CurrentItem);
					if (e.CurrentItem is null)
					{
						if (redirectCurrentItem)
							carousel.CurrentItem = replacement[target];
						else
							carousel.Position = target;
					}
				};

				int supersedingTarget = supersedingPositionAtClampedEdge ? replacement.Length - 1 : 2;
				bool completedFirstTarget = false;
				if (superseded)
				{
					if (redirectCurrentItem)
						carousel.PositionChanged += (_, e) => completedFirstTarget |= e.CurrentPosition == target;
					controller.SelectionScrollStarted = _ =>
					{
						controller.SelectionScrollStarted = null;
						if (redirectCurrentItem && !supersedingPositionAtClampedEdge)
							carousel.CurrentItem = replacement[supersedingTarget];
						else
							carousel.Position = supersedingTarget;
					};
				}

				carousel.ItemsSource = replacement;
				int expectedPosition = superseded ? supersedingTarget : target;
				if (redirectCurrentItem)
				{
					Assert.Same(replacement[supersedingPositionAtClampedEdge ? target : expectedPosition], carousel.CurrentItem);
					if (supersedingPositionAtClampedEdge)
						Assert.Equal(expectedPosition, carousel.Position);
				}
				else
				{
					Assert.Equal(target, carousel.Position);
					if (animate || OperatingSystem.IsIOSVersionAtLeast(26))
						Assert.Null(carousel.CurrentItem);
				}
				var collectionView = controller.CollectionView;
				if (resize)
				{
					var bounds = collectionView.Bounds;
					if (resizePagingAxis)
					{
						carousel.HeightRequest = (double)bounds.Height - 40;
						collectionView.Bounds = new CGRect(bounds.X, bounds.Y, bounds.Width, bounds.Height - 40);
					}
					else
					{
						carousel.WidthRequest = (double)bounds.Width - 40;
						collectionView.Bounds = new CGRect(bounds.X, bounds.Y, bounds.Width - 40, bounds.Height);
					}
					controller.ViewWillLayoutSubviews();
					Assert.Equal(target, controller.PositionBeforeBoundsChange);
					collectionView.LayoutIfNeeded();
					controller.ViewDidLayoutSubviews();
				}

				using var indexPath = controller.GetScrollToIndexPath(expectedPosition);
				await AssertEventually(() =>
					carousel.Position == expectedPosition && indicator.Position == expectedPosition &&
					ReferenceEquals(carousel.CurrentItem, replacement[expectedPosition]) &&
					collectionView.CellForItem(indexPath) is TemplatedCell2 { Hidden: false } cell &&
					cell.PlatformHandler?.VirtualView is View view && ReferenceEquals(view.BindingContext, replacement[expectedPosition]) &&
					ReachedDestination(cell));

				if (superseded)
				{
					Assert.Collection(controller.SelectionScrolls,
						scroll => Assert.Equal((target, UICollectionViewScrollPosition.CenteredVertically, true), scroll),
						scroll => Assert.Equal(supersedingTarget, scroll.Item));
					if (redirectCurrentItem)
						Assert.False(completedFirstTarget);
					else
						Assert.DoesNotContain(replacement[target], changes);
					if (supersedingPositionAtClampedEdge)
						Assert.Equal(new object[] { null, replacement[target], replacement[supersedingTarget] }, changes);
				}
				else
				{
					Assert.Equal(resize && !resizePagingAxis ? 2 : 1, controller.SelectionScrolls.Count);
					Assert.All(controller.SelectionScrolls,
						scroll =>
						{
							Assert.Equal((target, UICollectionViewScrollPosition.CenteredVertically), (scroll.Item, scroll.Alignment));
							if (!animate || initialPosition != target)
								Assert.Equal(animate, scroll.Animated);
						});
					if (redirectCurrentItem)
						Assert.Equal(new object[] { null, replacement[target] }, changes);
					if (initialPosition == target)
						Assert.Empty(positions);
				}

				if (clampedEdge)
				{
					carousel.IsScrollAnimated = false;
					carousel.Position = 1;
					await AssertEventually(() => carousel.Position == 1 && indicator.Position == 1 &&
						ReferenceEquals(carousel.CurrentItem, replacement[1]));
				}

				bool ReachedDestination(TemplatedCell2 cell)
				{
					var centerDelta = cell.ConvertRectToView(cell.Bounds, collectionView).GetMidY() -
						collectionView.Bounds.GetMidY();
					return clampedEdge && expectedPosition == replacement.Length - 1
						? centerDelta > 1 && Math.Abs((double)(collectionView.ContentOffset.Y -
							(collectionView.ContentSize.Height - collectionView.Bounds.Height + collectionView.AdjustedContentInset.Bottom))) <= 1
						: Math.Abs((double)centerDelta) <= 1;
				}
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task AnimatedReplacementRedirectToSettledOriginCompletesSelection(bool verticalWithPeek)
		{
			if (!OperatingSystem.IsIOSVersionAtLeast(26))
			{
				return;
			}

			SetupBuilder();
			var items = verticalWithPeek
				? new[] { "First", "Second", "Third", "Fourth", "Fifth" }
				: new[] { "First", "Second" };
			var replacement = verticalWithPeek
				? new[] { "New First", "New Second", "New Third", "New Fourth", "New Fifth" }
				: new[] { "New First", "New Second" };
			var carousel = new CarouselView
			{
				Loop = false,
				WidthRequest = 300,
				HeightRequest = verticalWithPeek ? 300 : 200,
				ItemsSource = items,
				IsScrollAnimated = true,
				ItemTemplate = new DataTemplate(() => new Label())
			};
			if (verticalWithPeek)
			{
				carousel.HorizontalOptions = LayoutOptions.Center;
				carousel.VerticalOptions = LayoutOptions.Center;
				carousel.ItemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Vertical) { SnapPointsType = SnapPointsType.None };
				carousel.PeekAreaInsets = new Thickness(0, 20, 0, 20);
			}

			await CreateHandlerAndAddToWindow<CarouselViewHandler2>(carousel, async handler =>
			{
				var controller = Assert.IsType<CarouselViewController2>(handler.Controller);
				await AssertEventually(() => controller.InitialPositionSet && ReferenceEquals(carousel.CurrentItem, items[0]) &&
					!controller.IsScrollInteractionActive());

				if (verticalWithPeek)
				{
					var collectionView = controller.CollectionView;
					using var indexPath = controller.GetScrollToIndexPath(0);
					await AssertEventually(() =>
						collectionView.CellForItem(indexPath) is { Hidden: false } cell &&
						cell.Bounds.Height > 0 &&
						Math.Abs((double)(collectionView.ContentOffset.Y + collectionView.AdjustedContentInset.Top)) <= 1 &&
						collectionView.Bounds.GetMidY() - cell.ConvertRectToView(cell.Bounds, collectionView).GetMidY() > 1);
				}

				bool redirected = false;
				carousel.CurrentItemChanged += (_, e) =>
				{
					if (e.CurrentItem is null && !redirected)
					{
						redirected = true;
						carousel.Position = 1;
						carousel.Position = 0;
					}
				};

				carousel.ItemsSource = replacement;
				Assert.True(redirected);
				Assert.Null(carousel.CurrentItem);
				await AssertEventually(() => ReferenceEquals(carousel.CurrentItem, replacement[0]));
				Assert.Equal(0, carousel.Position);

				carousel.Position = 1;
				await AssertEventually(() => ReferenceEquals(carousel.CurrentItem, replacement[1]));
				Assert.Equal(1, carousel.Position);
			});
		}

		[Theory]
		[InlineData(true)]
		[InlineData(false)]
		public async Task OrthogonalInteractionCancelsSourceResetPositionRedirect(bool reportPageBeforeDebounce)
		{
			if (!OperatingSystem.IsIOSVersionAtLeast(26))
			{
				return;
			}

			SetupBuilder();
			var items = new[] { "First", "Second", "Third", "Fourth", "Fifth" };
			var replacement = new[] { "New First", "New Second", "New Third", "New Fourth", "New Fifth" };
			var carousel = new CarouselView
			{
				Loop = false,
				Position = 4,
				WidthRequest = 300,
				HeightRequest = 200,
				IsScrollAnimated = false,
				ItemsSource = items,
				ItemTemplate = new DataTemplate(() => new Label())
			};

			await CreateHandlerAndAddToWindow<CarouselViewHandler2>(carousel, async handler =>
			{
				var controller = Assert.IsType<CarouselViewController2>(handler.Controller);
				await AssertEventually(() => controller.InitialPositionSet && ReferenceEquals(carousel.CurrentItem, items[4]));

				bool redirected = false;
				carousel.PositionChanged += (_, e) =>
				{
					if (!redirected && e.CurrentPosition == 0)
					{
						redirected = true;
						carousel.Position = 3;
					}
				};
				var selections = new List<object>();
				carousel.CurrentItemChanged += (_, e) => selections.Add(e.CurrentItem);
				carousel.ItemsSource = replacement;
				Assert.True(redirected);
				Assert.Equal(3, carousel.Position);
				Assert.Null(carousel.CurrentItem);

				var collectionView = controller.CollectionView;
				using var scroller = new InteractingCarouselScrollView();
				collectionView.AddSubview(scroller);
				try
				{
					collectionView.LayoutIfNeeded();
					scroller.InteractionState = "Dragging";
					Assert.False(collectionView.Tracking || collectionView.Dragging || collectionView.Decelerating);
					if (reportPageBeforeDebounce)
					{
						controller.SetPosition(1);
						Assert.Equal(1, carousel.Position);
						Assert.Same(replacement[1], carousel.CurrentItem);
					}
					else
					{
						// Keep the gesture active through the debounce without explicitly reporting a page.
						var debounce = typeof(CarouselViewController2).GetField("_scrollDebounce", BindingFlags.Instance | BindingFlags.NonPublic);
						Assert.NotNull(debounce.GetValue(controller));
						await AssertEventually(() => debounce.GetValue(controller) is null);
					}

					scroller.InteractionState = null;
					controller.SetPosition(1);
					Assert.Equal(1, carousel.Position);
					Assert.Same(replacement[1], carousel.CurrentItem);
					Assert.DoesNotContain(replacement[3], selections);
				}
				finally
				{
					scroller.RemoveFromSuperview();
				}
			});
		}

		async Task AssertReplacementPositionRedirectCentersRequestedItem(bool fromScrollCompletion, int target, bool fromNullCurrentItem = false)
		{
			SetupBuilder();
			var items = new[] { "First", "Second", "Third", "Fourth", "Fifth" };
			var replacement = new[] { "New First", "New Second", "New Third", "New Fourth", "New Fifth" };
			var carousel = new CarouselView
			{
				Loop = false,
				Position = 4,
				WidthRequest = 300,
				HeightRequest = 200,
				ItemsSource = items,
				IsScrollAnimated = false,
				ItemTemplate = new DataTemplate(() => new Label())
			};

			await CreateHandlerAndAddToWindow<CarouselViewHandler2>(carousel, async handler =>
			{
				var controller = Assert.IsType<CarouselViewController2>(handler.Controller);
				await AssertEventually(() => controller.InitialPositionSet && ReferenceEquals(carousel.CurrentItem, items[4]));

				bool redirected = false;
				if (fromNullCurrentItem)
					carousel.CurrentItemChanged += (_, e) =>
					{
						if (e.CurrentItem is null && !redirected)
						{
							redirected = true;
							carousel.Position = target;
						}
					};
				else if (fromScrollCompletion)
					carousel.CurrentItemChanged += (_, e) =>
					{
						if (e.CurrentItem is null && !redirected)
							carousel.ScrollTo(3, position: ScrollToPosition.Center, animate: false);
					};

				carousel.PositionChanged += (_, e) =>
				{
					if (!fromNullCurrentItem && !redirected && e.CurrentPosition == (fromScrollCompletion ? 3 : 0))
					{
						Assert.Null(carousel.CurrentItem);
						redirected = true;
						carousel.Position = target;
					}
				};

				carousel.ItemsSource = replacement;
				Assert.True(redirected);
				Assert.Equal(target, carousel.Position);
				if (OperatingSystem.IsIOSVersionAtLeast(26))
				{
					if (fromNullCurrentItem)
						Assert.Null(carousel.CurrentItem);

					// The native callback may arrive before the application's debounced request.
					controller.SetPosition(1);
					Assert.Equal(target, carousel.Position);
				}

				var collectionView = controller.CollectionView;
				await AssertEventually(() =>
				{
					if (carousel.Position != target || !ReferenceEquals(carousel.CurrentItem, replacement[target]))
						return false;

					var cell = collectionView.VisibleCells.OfType<TemplatedCell2>().FirstOrDefault(candidate =>
						candidate.PlatformHandler?.VirtualView is View view && ReferenceEquals(view.BindingContext, replacement[target]));
					if (cell is null || cell.Hidden || cell.Bounds.Width <= 0)
						return false;

					var frame = cell.ConvertRectToView(cell.Bounds, collectionView);
					var bounds = collectionView.Bounds;
					return Math.Abs((double)(frame.X + frame.Width / 2 - (bounds.X + bounds.Width / 2))) <= 1;
				});
			});
		}

		[Fact]
		public async Task SourceReplacementFromLastPagePreservesAnimatedCurrentItemRedirect()
		{
			EnsureHandlerCreated(builder =>
			{
				builder.ConfigureMauiHandlers(handlers =>
				{
					handlers.AddHandler<CarouselView, ReplayTrackingCarouselViewHandler>();
					handlers.AddHandler<Label, LabelHandler>();
				});
			});
			var items = new[] { "First", "Second", "Third", "Fourth", "Fifth" };
			var replacement = new[] { "New First", "New Second", "New Third", "New Fourth", "New Fifth" };
			var carousel = new CarouselView
			{
				Loop = false,
				Position = 4,
				WidthRequest = 300,
				HeightRequest = 200,
				ItemsSource = items,
				IsScrollAnimated = true,
				ItemTemplate = new DataTemplate(() => new Label())
			};

			await CreateHandlerAndAddToWindow<ReplayTrackingCarouselViewHandler>(carousel, async handler =>
			{
				var controller = Assert.IsType<ReplayTrackingCarouselViewController>(handler.Controller);
				await AssertEventually(() => controller.InitialPositionSet &&
					carousel.Position == 4 && ReferenceEquals(carousel.CurrentItem, items[4]));

				bool redirected = false;
				var intermediatePage = new TaskCompletionSource<(int Before, int After, object CurrentItem)>(
					TaskCreationOptions.RunContinuationsAsynchronously);
				carousel.CurrentItemChanged += (_, e) =>
				{
					if (!redirected && ReferenceEquals(e.CurrentItem, replacement[0]))
					{
						redirected = true;
						// Inject the page when the native animation starts, not on a later UI turn.
						controller.SelectionScrollStarted = indexPath =>
						{
							if (indexPath.Item != 3 || !controller.SelectionScrolls[^1].Animated)
								return;

							controller.SelectionScrollStarted = null;
							var positionBeforeIntermediatePage = carousel.Position;
							controller.SetPosition(1);
							intermediatePage.TrySetResult((positionBeforeIntermediatePage, carousel.Position, carousel.CurrentItem));
						};
						carousel.CurrentItem = replacement[3];
					}
				};

				carousel.ItemsSource = replacement;
				var (before, after, currentItem) = await intermediatePage.Task.WaitAsync(TimeSpan.FromSeconds(5));
				Assert.Equal(0, before);
				Assert.Equal(0, after);
				Assert.Same(replacement[3], currentItem);
				await AssertEventually(() => carousel.Position == 3 && ReferenceEquals(carousel.CurrentItem, replacement[3]));
			});
		}

		[Fact]
		public async Task SourceReplacementFromLastPageHonorsAnimatedRedirectOnNullCurrentItem()
		{
			SetupBuilder();
			var items = new[] { "First", "Second", "Third", "Fourth", "Fifth" };
			var replacement = new[] { "New First", "New Second", "New Third", "New Fourth", "New Fifth" };
			var carousel = new CarouselView
			{
				Loop = false,
				Position = 4,
				WidthRequest = 300,
				HeightRequest = 200,
				ItemsSource = items,
				IsScrollAnimated = true,
				ItemTemplate = new DataTemplate(() => new Label())
			};

			await CreateHandlerAndAddToWindow<CarouselViewHandler2>(carousel, async handler =>
			{
				var controller = Assert.IsType<CarouselViewController2>(handler.Controller);
				await AssertEventually(() => controller.InitialPositionSet &&
					carousel.Position == 4 && ReferenceEquals(carousel.CurrentItem, items[4]));

				bool redirected = false;
				bool selectedFirstReplacementItem = false;
				carousel.CurrentItemChanged += (_, e) =>
				{
					selectedFirstReplacementItem |= ReferenceEquals(e.CurrentItem, replacement[0]);
					if (!redirected && e.CurrentItem is null)
					{
						redirected = true;
						carousel.CurrentItem = replacement[3];
					}
				};

				carousel.ItemsSource = replacement;
				Assert.True(redirected);
				Assert.Same(replacement[3], carousel.CurrentItem);

				var positionBeforeIntermediatePage = carousel.Position;
				if (positionBeforeIntermediatePage != 3)
				{
					// An intermediate native page must not replace the selection while it is in flight.
					controller.SetPosition(1);
					Assert.Equal(positionBeforeIntermediatePage, carousel.Position);
					Assert.Same(replacement[3], carousel.CurrentItem);
				}

				var collectionView = controller.CollectionView;
				bool IsRequestedItemCentered()
				{
					var cell = collectionView.VisibleCells.OfType<TemplatedCell2>().FirstOrDefault(c =>
						c.PlatformHandler?.VirtualView is View view && ReferenceEquals(view.BindingContext, replacement[3]));
					if (cell is null || cell.Hidden || cell.Bounds.Width <= 0)
					{
						return false;
					}

					var frame = cell.ConvertRectToView(cell.Bounds, collectionView);
					var bounds = collectionView.Bounds;
					return Math.Abs((double)(frame.X + frame.Width / 2 - (bounds.X + bounds.Width / 2))) <= 1;
				}

				await AssertEventually(() => carousel.Position == 3 &&
					ReferenceEquals(carousel.CurrentItem, replacement[3]) && IsRequestedItemCentered(),
					message: "The item requested from the null notification was not selected and centered.");
				Assert.False(selectedFirstReplacementItem);
			});
		}

		[Fact]
		public async Task ClearingItemsSourceAllowsReentrantCurrentItemChange()
		{
			SetupBuilder();
			var items = new[] { "First", "Second" };
			var carousel = new CarouselView
			{
				Loop = false,
				WidthRequest = 300,
				HeightRequest = 200,
				ItemsSource = items,
				ItemTemplate = new DataTemplate(() => new Label())
			};

			await CreateHandlerAndAddToWindow<CarouselViewHandler2>(carousel, async handler =>
			{
				var controller = Assert.IsType<CarouselViewController2>(handler.Controller);
				await AssertEventually(() => controller.InitialPositionSet &&
					carousel.Position == 0 && ReferenceEquals(carousel.CurrentItem, items[0]));

				bool restored = false;
				carousel.CurrentItemChanged += (_, e) =>
				{
					if (!restored && e.CurrentItem is null)
					{
						restored = true;
						carousel.CurrentItem = e.PreviousItem;
					}
				};

				carousel.ItemsSource = null;
				Assert.True(restored);
				Assert.Equal(0, carousel.Position);
				Assert.Equal(0, controller.ItemsSource.ItemCount);
			});
		}

		[Theory]
		[InlineData(false, false, true, false, false, 3)]
		[InlineData(true, false, true, false, false, 3)]
		[InlineData(false, true, false, false, false, 3)]
		[InlineData(false, false, false, false, false, 3)]
		[InlineData(false, true, false, true, true, 3)]
		[InlineData(false, false, false, true, true, 3)]
		[InlineData(false, true, true, true, false, 4)]
		[InlineData(false, false, true, true, false, 4)]
		[InlineData(false, false, true, true, true, 4)]
		public async Task SourceReplacementHonorsSelectionRedirect(bool useCurrentItem, bool loop, bool animate,
			bool fromCurrentItemChanged, bool scrollToItem, int target)
		{
			SetupBuilder();
			var items = new[] { "First", "Second", "Third", "Fourth", "Fifth" };
			var replacement = new[] { "New First", "New Second", "New Third", "New Fourth", "New Fifth" };
			var carousel = new CarouselView
			{
				Loop = loop,
				Position = 4,
				WidthRequest = 300,
				HeightRequest = 200,
				ItemsSource = items,
				IsScrollAnimated = true,
				ItemTemplate = new DataTemplate(() => new Label())
			};

			await CreateHandlerAndAddToWindow<CarouselViewHandler2>(carousel, async handler =>
			{
				var controller = Assert.IsType<CarouselViewController2>(handler.Controller);
				var collectionView = controller.CollectionView;
				await AssertEventually(() => controller.InitialPositionSet &&
					carousel.Position == 4 && ReferenceEquals(carousel.CurrentItem, items[4]));

				bool redirected = false;
				bool resetToFirstPage = false;
				carousel.PositionChanged += (_, e) => resetToFirstPage |= e.CurrentPosition == 0;
				void Redirect()
				{
					if (redirected || carousel.CurrentItem is not null)
						return;

					redirected = true;
					if (useCurrentItem)
						carousel.CurrentItem = replacement[target];
					else if (scrollToItem)
						carousel.ScrollTo(replacement[target], position: ScrollToPosition.Center, animate: animate);
					else
						carousel.ScrollTo(target, position: ScrollToPosition.Center, animate: animate);
				}

				if (fromCurrentItemChanged)
					carousel.CurrentItemChanged += (_, _) => Redirect();
				else
					carousel.PositionChanged += (_, e) =>
					{
						if (e.CurrentPosition == 0)
							Redirect();
					};

				carousel.ItemsSource = replacement;
				Assert.True(redirected);
				if (target == 4)
				{
					Assert.False(resetToFirstPage);
				}

				await AssertEventually(() =>
				{
					if (carousel.Position != target || !ReferenceEquals(carousel.CurrentItem, replacement[target]))
						return false;

					var cell = collectionView.VisibleCells.OfType<TemplatedCell2>().FirstOrDefault(candidate =>
						candidate.PlatformHandler?.VirtualView is View view && ReferenceEquals(view.BindingContext, replacement[target]));
					if (cell is null || cell.Hidden || cell.Bounds.Width <= 0)
						return false;

					var frame = cell.ConvertRectToView(cell.Bounds, collectionView);
					var bounds = collectionView.Bounds;
					return Math.Abs((double)(frame.X + frame.Width / 2 - (bounds.X + bounds.Width / 2))) <= 1;
				}, message: "The requested replacement item was not selected and centered.");
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task PublicScrollToSupersedesAnimatedHorizontalSourceReset(bool resizeBeforeScroll)
		{
			EnsureHandlerCreated(builder =>
			{
				builder.ConfigureMauiHandlers(handlers =>
				{
					handlers.AddHandler<CarouselView, ReplayTrackingCarouselViewHandler>();
					handlers.AddHandler<Label, LabelHandler>();
				});
			});
			var items = new[] { "First", "Second", "Third", "Fourth", "Fifth" };
			var replacement = new[] { "New First", "New Second", "New Third", "New Fourth", "New Fifth" };
			var carousel = new CarouselView
			{
				Loop = false,
				Position = 4,
				WidthRequest = 300,
				HeightRequest = 200,
				ItemsSource = items,
				IsScrollAnimated = true,
				ItemTemplate = new DataTemplate(() => new Label())
			};

			await CreateHandlerAndAddToWindow<ReplayTrackingCarouselViewHandler>(carousel, async handler =>
			{
				var controller = Assert.IsType<ReplayTrackingCarouselViewController>(handler.Controller);
				await AssertEventually(() => controller.InitialPositionSet &&
					carousel.Position == 4 && ReferenceEquals(carousel.CurrentItem, items[4]));
				controller.UpdateResizeState();
				controller.SelectionScrolls.Clear();

				carousel.CurrentItemChanged += (_, e) =>
				{
					if (e.CurrentItem is null)
						carousel.CurrentItem = replacement[3];
				};

				carousel.ItemsSource = replacement;
				var selection = (3, UICollectionViewScrollPosition.CenteredHorizontally, true);
				Assert.Contains(selection, controller.SelectionScrolls);
				Assert.NotEqual(3, carousel.Position);
				if (resizeBeforeScroll)
				{
					controller.SelectionScrolls.Clear();
					var collectionView = controller.CollectionView;
					var bounds = collectionView.Bounds;
					carousel.HeightRequest = (double)bounds.Height - 40;
					collectionView.Bounds = new CGRect(bounds.X, bounds.Y, bounds.Width, bounds.Height - 40);
					controller.ViewWillLayoutSubviews();
					Assert.Equal(3, controller.PositionBeforeBoundsChange);
					collectionView.LayoutIfNeeded();
					controller.ViewDidLayoutSubviews();
					Assert.Contains(selection, controller.SelectionScrolls);
					Assert.NotEqual(3, carousel.Position);
				}

				carousel.ScrollTo(1, position: ScrollToPosition.Center, animate: false);

				await AssertPositionAndDisplayedItem(1);

				carousel.Position = 4;
				await AssertPositionAndDisplayedItem(4);

				async Task AssertPositionAndDisplayedItem(int position)
				{
					await AssertEventually(() =>
					{
						if (carousel.Position != position ||
							!ReferenceEquals(carousel.CurrentItem, replacement[position]))
						{
							return false;
						}

						var cell = controller.CollectionView.VisibleCells.OfType<TemplatedCell2>().FirstOrDefault(candidate =>
							candidate.PlatformHandler?.VirtualView is View view &&
							ReferenceEquals(view.BindingContext, replacement[position]));
						if (cell is null || cell.Hidden || cell.Bounds.Width <= 0)
							return false;

						var frame = cell.ConvertRectToView(cell.Bounds, controller.CollectionView);
						var bounds = controller.CollectionView.Bounds;
						return Math.Abs((double)(frame.GetMidX() - bounds.GetMidX())) <= 1;
					});
				}
			});
		}

		[Theory]
		[InlineData(ItemsLayoutOrientation.Horizontal, false)]
		[InlineData(ItemsLayoutOrientation.Vertical, false)]
		[InlineData(ItemsLayoutOrientation.Horizontal, true)]
		[InlineData(ItemsLayoutOrientation.Vertical, true)]
		public async Task CurrentItemAtRetainedPositionSupersedesAnimatedSourceReset(
			ItemsLayoutOrientation orientation, bool useScrollTo)
		{
			EnsureHandlerCreated(builder =>
			{
				builder.ConfigureMauiHandlers(handlers =>
				{
					handlers.AddHandler<CarouselView, ReplayTrackingCarouselViewHandler>();
					handlers.AddHandler<Label, LabelHandler>();
				});
			});
			var items = new[] { "First", "Second", "Third", "Fourth", "Fifth" };
			var replacement = new[] { "New First", "New Second", "New Third", "New Fourth", "New Fifth" };
			bool horizontal = orientation == ItemsLayoutOrientation.Horizontal;
			var carousel = new CarouselView
			{
				Loop = false,
				Position = 4,
				WidthRequest = 300,
				HeightRequest = 200,
				ItemsSource = items,
				IsScrollAnimated = true,
				ItemTemplate = new DataTemplate(() => new Label())
			};
			if (!horizontal)
			{
				carousel.ItemsLayout = new LinearItemsLayout(orientation) { SnapPointsType = SnapPointsType.None };
			}

			var alignment = horizontal
				? UICollectionViewScrollPosition.CenteredHorizontally
				: UICollectionViewScrollPosition.CenteredVertically;

			await CreateHandlerAndAddToWindow<ReplayTrackingCarouselViewHandler>(carousel, async handler =>
			{
				var controller = Assert.IsType<ReplayTrackingCarouselViewController>(handler.Controller);
				await WaitForInitialPosition(controller);
				Assert.Same(items[4], carousel.CurrentItem);
				controller.UpdateResizeState();
				controller.SelectionScrolls.Clear();

				bool redirected = false;
				carousel.CurrentItemChanged += (_, e) =>
				{
					if (!redirected && e.CurrentItem is null)
					{
						redirected = true;
						if (useScrollTo)
						{
							carousel.ScrollTo(3, position: ScrollToPosition.Center, animate: true);
						}
						else
						{
							carousel.CurrentItem = replacement[3];
						}
					}
				};

				carousel.ItemsSource = replacement;
				Assert.Equal(4, carousel.Position);
				if (useScrollTo)
				{
					Assert.True(controller.HasPendingAnimatedScrollTo);
					Assert.Null(carousel.CurrentItem);
				}
				else
				{
					Assert.Contains((3, alignment, true), controller.SelectionScrolls);
					Assert.Same(replacement[3], carousel.CurrentItem);
				}
				controller.SelectionScrolls.Clear();

				carousel.CurrentItem = replacement[4];

				Assert.False(controller.HasPendingAnimatedScrollTo);
				var selection = Assert.Single(controller.SelectionScrolls);
				Assert.Equal(4, selection.Item);
				Assert.Equal(alignment, selection.Alignment);
				if (selection.Animated)
				{
					// The superseded page may still be reported before the new request arrives.
					controller.SetPosition(3);
					Assert.Equal(4, carousel.Position);
					Assert.Same(replacement[4], carousel.CurrentItem);
				}

				await AssertEventually(() =>
				{
					var collectionView = controller.CollectionView;
					var cell = collectionView.VisibleCells.OfType<TemplatedCell2>().FirstOrDefault(candidate =>
						candidate.PlatformHandler?.VirtualView is View view && ReferenceEquals(view.BindingContext, replacement[4]));
					if (carousel.Position != 4 || !ReferenceEquals(carousel.CurrentItem, replacement[4]) ||
						cell is not { Hidden: false } || cell.Bounds.Width <= 0 || cell.Bounds.Height <= 0)
					{
						return false;
					}

					var frame = cell.ConvertRectToView(cell.Bounds, collectionView);
					var bounds = collectionView.Bounds;
					return Math.Abs((double)(horizontal ? frame.GetMidX() - bounds.GetMidX() : frame.GetMidY() - bounds.GetMidY())) <= 1;
				});
			});
		}

		[Theory]
		[InlineData(false, true)]
		[InlineData(true, true)]
		[InlineData(true, false)]
		public async Task OrthogonalInteractionCancelsAnimatedHorizontalScroll(bool usePublicScroll, bool replaceSource)
		{
			EnsureHandlerCreated(builder =>
			{
				builder.ConfigureMauiHandlers(handlers =>
				{
					handlers.AddHandler<CarouselView, ReplayTrackingCarouselViewHandler>();
					handlers.AddHandler<Label, LabelHandler>();
				});
			});
			var items = new[] { "First", "Second", "Third", "Fourth", "Fifth" };
			var replacement = new[] { "New First", "New Second", "New Third", "New Fourth", "New Fifth" };
			var carousel = new CarouselView
			{
				Loop = !replaceSource,
				WidthRequest = 300,
				HeightRequest = 200,
				ItemsSource = items,
				IsScrollAnimated = true,
				ItemTemplate = new DataTemplate(() => new Label())
			};

			await CreateHandlerAndAddToWindow<ReplayTrackingCarouselViewHandler>(carousel, async handler =>
			{
				var controller = Assert.IsType<ReplayTrackingCarouselViewController>(handler.Controller);
				await AssertEventually(() => controller.InitialPositionSet && ReferenceEquals(carousel.CurrentItem, items[0]));
				if (replaceSource)
				{
					carousel.CurrentItemChanged += (_, e) =>
					{
						if (e.CurrentItem is null)
						{
							if (usePublicScroll)
								carousel.ScrollTo(3, position: ScrollToPosition.Center, animate: true);
							else
								carousel.CurrentItem = replacement[3];
						}
					};
					carousel.ItemsSource = replacement;
				}
				else
				{
					carousel.ScrollTo(3, position: ScrollToPosition.Center, animate: true);
				}

				if (usePublicScroll)
					Assert.True(controller.HasPendingAnimatedScrollTo);
				else
					Assert.Contains((3, UICollectionViewScrollPosition.CenteredHorizontally, true), controller.SelectionScrolls);
				if (replaceSource)
					controller.SetPosition(1);
				Assert.Equal(0, carousel.Position);
				if (!usePublicScroll)
					Assert.Same(replacement[3], carousel.CurrentItem);

				var collectionView = controller.CollectionView;
				using var scroller = new InteractingCarouselScrollView();
				collectionView.AddSubview(scroller);
				try
				{
					var visibleItems = Array.Empty<INSCollectionLayoutVisibleItem>();
					var containerSize = collectionView.Bounds.Size;
					var initialOffset = new CGPoint(100, 0);
					controller.SectionScrolled(visibleItems, initialOffset, containerSize);
					scroller.InteractionState = "Dragging";
					Assert.False(collectionView.Tracking || collectionView.Dragging || collectionView.Decelerating);
					controller.SectionScrolled(visibleItems, initialOffset, containerSize);
					if (!usePublicScroll)
					{
						controller.SetPosition(1);
						Assert.Equal(0, carousel.Position);
					}

					// Observe interaction before UIKit reports a settled page.
					controller.SectionScrolled(visibleItems, new CGPoint(120, 0), containerSize);
					if (usePublicScroll)
					{
						Assert.False(controller.HasPendingAnimatedScrollTo);
						controller.SetPosition(0);
						scroller.InteractionState = null;
						var bounds = collectionView.Bounds;
						collectionView.Bounds = new CGRect(bounds.X, bounds.Y, bounds.Width, bounds.Height - 40);
						controller.ViewWillLayoutSubviews();
						Assert.Equal(0, controller.PositionBeforeBoundsChange);
						controller.ViewDidLayoutSubviews();

						Assert.Empty(controller.ReplayedAlignments);
						Assert.Equal(0, carousel.Position);
						Assert.Same((replaceSource ? replacement : items)[0], carousel.CurrentItem);
					}
					else
					{
						scroller.InteractionState = null;
						controller.SetPosition(1);
						Assert.Equal(1, carousel.Position);
						Assert.Same(replacement[1], carousel.CurrentItem);
					}
				}
				finally
				{
					scroller.RemoveFromSuperview();
				}
			});
		}

		[Theory]
		// Non-looping requests use the vertical collection, while looping requests use the horizontal paging axis.
		[InlineData(false, ScrollToPosition.Center, false, 3, UICollectionViewScrollPosition.CenteredVertically)]
		[InlineData(true, ScrollToPosition.Start, false, 3, UICollectionViewScrollPosition.Top)]
		[InlineData(false, ScrollToPosition.Center, true, 1, UICollectionViewScrollPosition.CenteredHorizontally)]
		[InlineData(false, ScrollToPosition.Start, true, 3, UICollectionViewScrollPosition.Left)]
		public async Task HeightOnlyResizePreservesPublicScrollToAnimation(
			bool scrollToItem, ScrollToPosition alignment, bool loop, int target, UICollectionViewScrollPosition expectedAlignment)
		{
			EnsureHandlerCreated(builder =>
			{
				builder.ConfigureMauiHandlers(handlers =>
				{
					handlers.AddHandler<CarouselView, ReplayTrackingCarouselViewHandler>();
					handlers.AddHandler<Label, LabelHandler>();
				});
			});
			var items = new[] { "First", "Second", "Third", "Fourth", "Fifth" };
			var carousel = new CarouselView
			{
				Loop = loop,
				WidthRequest = 300,
				HeightRequest = 200,
				HorizontalOptions = LayoutOptions.Center,
				VerticalOptions = LayoutOptions.Center,
				ItemsSource = items,
				ItemTemplate = new DataTemplate(() => new Label())
			};

			await CreateHandlerAndAddToWindow<ReplayTrackingCarouselViewHandler>(carousel, async handler =>
			{
				var controller = Assert.IsType<ReplayTrackingCarouselViewController>(handler.Controller);
				await AssertEventually(() => controller.InitialPositionSet && ReferenceEquals(carousel.CurrentItem, items[0]));
				await WaitForQueuedInitialPositionPasses();
				controller.UpdateResizeState();
				var collectionView = controller.CollectionView;
				var bounds = collectionView.Bounds;
				int requests = 0;
				carousel.ScrollToRequested += (_, _) => requests++;

				if (scrollToItem)
				{
					carousel.ScrollTo(items[target], position: alignment, animate: true);
				}
				else
				{
					carousel.ScrollTo(target, position: alignment, animate: true);
				}

				Assert.Equal(0, carousel.Position);
				carousel.HeightRequest = (double)bounds.Height - 40;
				collectionView.Bounds = new CGRect(bounds.X, bounds.Y, bounds.Width, bounds.Height - 40);
				controller.ViewWillLayoutSubviews();
				Assert.Equal(target, controller.PositionBeforeBoundsChange);
				collectionView.LayoutIfNeeded();
				controller.ViewDidLayoutSubviews();

				Assert.Equal(expectedAlignment, Assert.Single(controller.ReplayedAlignments));
				Assert.Equal(0, carousel.Position);
				await AssertEventually(() => carousel.Position == target && ReferenceEquals(carousel.CurrentItem, items[target]));
				Assert.Equal(1, requests);
			});
		}

#if MACCATALYST
		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task ReentrantLoopScrollToPreservesOuterSelectionIndexPath(bool replaceSource)
		{
			EnsureHandlerCreated(builder =>
			{
				builder.ConfigureMauiHandlers(handlers =>
				{
					handlers.AddHandler<CarouselView, ReplayTrackingCarouselViewHandler>();
					handlers.AddHandler<Label, LabelHandler>();
				});
			});
			var items = new[] { "First", "Second", "Third", "Fourth" };
			var replacement = new[] { "New First", "New Second", "New Third", "New Fourth" };
			var carousel = new CarouselView
			{
				Loop = true,
				IsScrollAnimated = false,
				WidthRequest = 300,
				HeightRequest = 200,
				ItemsSource = items,
				ItemTemplate = new DataTemplate(() => new Label())
			};

			if (replaceSource)
			{
				carousel.ItemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Vertical) { SnapPointsType = SnapPointsType.None };
			}

			await CreateHandlerAndAddToWindow<ReplayTrackingCarouselViewHandler>(carousel, async handler =>
			{
				var controller = Assert.IsType<ReplayTrackingCarouselViewController>(handler.Controller);
				await AssertEventually(() => controller.InitialPositionSet &&
					ReferenceEquals(carousel.CurrentItem, items[0]) && !controller.IsScrollInteractionActive());
				bool reentered = false;
				int? nativeItemAfterReentry = null;
				carousel.CurrentItemChanged += (_, args) =>
				{
					if (replaceSource && args.CurrentItem is null && ReferenceEquals(carousel.ItemsSource, replacement))
					{
						carousel.ScrollTo(3, position: ScrollToPosition.Center, animate: false);
					}
				};
				controller.SelectionScrollStarted = indexPath =>
				{
					controller.SelectionScrollStarted = null;
					if (replaceSource)
					{
						carousel.ItemsSource = replacement;
					}
					else
					{
						carousel.ScrollTo(2, position: ScrollToPosition.Center, animate: false);
					}
					nativeItemAfterReentry = indexPath.Handle == IntPtr.Zero ? null : (int)indexPath.Item;
					reentered = true;
				};

				carousel.Position = 2;

				await AssertEventually(() => reentered);
				Assert.Equal<int?>(3, nativeItemAfterReentry);
				var expectedPosition = replaceSource ? 3 : 2;
				var expectedItem = replaceSource ? replacement[3] : items[2];
				await AssertEventually(() => carousel.Position == expectedPosition && ReferenceEquals(carousel.CurrentItem, expectedItem));
			});
		}
#endif

		public class ReplayTrackingCarouselViewHandler : CarouselViewHandler2
		{
			protected override CarouselViewController2 CreateController(CarouselView newElement, UICollectionViewLayout layout) =>
				new ReplayTrackingCarouselViewController(newElement, layout);
		}

		class ReplayTrackingCarouselViewController(CarouselView itemsView, UICollectionViewLayout layout)
			: CarouselViewController2(itemsView, layout)
		{
			public List<UICollectionViewScrollPosition> ReplayedAlignments { get; } = new();
			public List<(int Item, UICollectionViewScrollPosition Alignment, bool Animated)> SelectionScrolls { get; } = new();
			public Action<NSIndexPath> SelectionScrollStarted { get; set; }
			public bool SuppressLayoutCompletion { get; set; }

			public override void ViewDidLayoutSubviews()
			{
				if (!SuppressLayoutCompletion)
				{
					base.ViewDidLayoutSubviews();
				}
			}

			internal override void ReplayAnimatedScrollToItem(NSIndexPath indexPath, UICollectionViewScrollPosition alignment)
			{
				ReplayedAlignments.Add(alignment);
				base.ReplayAnimatedScrollToItem(indexPath, alignment);
			}

			internal override void ScrollToSelection(NSIndexPath indexPath, UICollectionViewScrollPosition alignment, bool animated)
			{
				Assert.True(indexPath.Handle != IntPtr.Zero, "The selection index path was disposed before the native scroll.");
				SelectionScrolls.Add(((int)indexPath.Item, alignment, animated));
				base.ScrollToSelection(indexPath, alignment, animated);
				SelectionScrollStarted?.Invoke(indexPath);
			}
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task HeightOnlyResizePreservesLatestSelectionAnimation(bool supersedePositionWithCurrentItem)
		{
			if (!OperatingSystem.IsIOSVersionAtLeast(26))
			{
				return;
			}

			SetupBuilder();
			var items = new[] { "First", "Second", "Third", "Fourth", "Fifth" };
			var carousel = new CarouselView
			{
				Loop = false,
				WidthRequest = 300,
				HeightRequest = 200,
				HorizontalOptions = LayoutOptions.Center,
				VerticalOptions = LayoutOptions.Center,
				ItemsSource = items,
				IsScrollAnimated = true,
				ItemTemplate = new DataTemplate(() => new Label())
			};

			await CreateHandlerAndAddToWindow<CarouselViewHandler2>(carousel, async handler =>
			{
				var controller = Assert.IsType<CarouselViewController2>(handler.Controller);
				await AssertEventually(() => controller.InitialPositionSet && ReferenceEquals(carousel.CurrentItem, items[0]));
				await WaitForQueuedInitialPositionPasses();
				controller.UpdateResizeState();
				var collectionView = controller.CollectionView;
				var bounds = collectionView.Bounds;

				int requestedPosition = supersedePositionWithCurrentItem ? 1 : 3;
				carousel.Position = requestedPosition;
				Assert.Same(items[0], carousel.CurrentItem);
				if (supersedePositionWithCurrentItem)
				{
					carousel.CurrentItem = items[3];
				}

				carousel.HeightRequest = (double)bounds.Height - 40;
				collectionView.Bounds = new CGRect(bounds.X, bounds.Y, bounds.Width, bounds.Height - 40);
				controller.ViewWillLayoutSubviews();
				Assert.Equal(3, controller.PositionBeforeBoundsChange);
				collectionView.LayoutIfNeeded();
				controller.ViewDidLayoutSubviews();

				Assert.Equal(requestedPosition, carousel.Position);
				Assert.Same(items[supersedePositionWithCurrentItem ? 3 : 0], carousel.CurrentItem);
				var target = controller.GetScrollToIndexPath(3);
				await AssertEventually(() => carousel.Position == 3 && ReferenceEquals(carousel.CurrentItem, items[3]) &&
					Array.Exists(collectionView.IndexPathsForVisibleItems, path => path.Equals(target)));
			});
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(false, true)]
		[InlineData(true, false)]
		[InlineData(true, true)]
		public async Task OrientationNotificationWithoutResizeDoesNotDeferSelection(bool loop, bool useCurrentItem)
		{
			SetupBuilder();
			var items = new[] { "First", "Second", "Third", "Fourth", "Fifth" };
			var carousel = new CarouselView
			{
				Loop = loop,
				WidthRequest = 200,
				HeightRequest = 200,
				ItemsSource = items,
				IsScrollAnimated = false,
				ItemTemplate = new DataTemplate(() => new Label())
			};

			await CreateHandlerAndAddToWindow<CarouselViewHandler2>(carousel, async handler =>
			{
				var controller = Assert.IsType<CarouselViewController2>(handler.Controller);
				await AssertEventually(() => controller.InitialPositionSet && ReferenceEquals(carousel.CurrentItem, items[0]));

				var collectionView = controller.CollectionView;
				var size = collectionView.Bounds.Size;
				Foundation.NSNotificationCenter.DefaultCenter.PostNotificationName(
					UIDevice.OrientationDidChangeNotification, UIDevice.CurrentDevice);
				Assert.False(controller.IsRotatingOrResizing());
				Assert.Equal(-1, controller.PositionBeforeBoundsChange);
				if (useCurrentItem)
				{
					carousel.CurrentItem = items[3];
				}
				else
				{
					carousel.Position = 3;
				}

				var target = controller.GetScrollToIndexPath(3);
				await AssertEventually(() => carousel.Position == 3 && ReferenceEquals(carousel.CurrentItem, items[3]) &&
					Array.Exists(collectionView.IndexPathsForVisibleItems, path => path.Equals(target)));
				Assert.Equal(size, collectionView.Bounds.Size);
			});
		}

		[Theory]
		[InlineData(false, false, 0)]
		[InlineData(false, true, 0)]
		[InlineData(true, false, 0)]
		[InlineData(true, true, 0)]
		[InlineData(false, false, 20)]
		[InlineData(false, true, 20)]
		[InlineData(true, false, 20)]
		[InlineData(true, true, 20)]
		public async Task SelectionDuringHeightOnlyResizeStillAnimates(bool loop, bool useCurrentItem, int horizontalPeek)
		{
			SetupBuilder();
			var items = new[] { "First", "Second", "Third", "Fourth", "Fifth" };
			var carousel = new CarouselView
			{
				Loop = loop,
				WidthRequest = 300,
				HeightRequest = 200,
				HorizontalOptions = LayoutOptions.Center,
				VerticalOptions = LayoutOptions.Center,
				PeekAreaInsets = new Thickness(horizontalPeek, 0),
				ItemsSource = items,
				IsScrollAnimated = true,
				ItemTemplate = new DataTemplate(() => new Label())
			};

			await CreateHandlerAndAddToWindow<CarouselViewHandler2>(carousel, async handler =>
			{
				var controller = Assert.IsType<CarouselViewController2>(handler.Controller);
				await AssertEventually(() => controller.InitialPositionSet && ReferenceEquals(carousel.CurrentItem, items[0]));

				var collectionView = controller.CollectionView;
				var bounds = collectionView.Bounds;
				carousel.HeightRequest = (double)bounds.Height - 40;
				collectionView.Bounds = new CGRect(bounds.X, bounds.Y, bounds.Width, bounds.Height - 40);
				controller.ViewWillLayoutSubviews();
				Assert.True(controller.IsRotatingOrResizing());
				if (useCurrentItem)
				{
					carousel.CurrentItem = items[3];
				}
				else
				{
					carousel.Position = 3;
				}

				Assert.Equal(3, controller.PositionBeforeBoundsChange);
				collectionView.LayoutIfNeeded();
				controller.ViewDidLayoutSubviews();

				// The paired selection property updates when the animation reaches the target,
				// not synchronously as part of the unanimated restoration.
				if (useCurrentItem)
				{
					Assert.Equal(0, carousel.Position);
				}
				else
				{
					Assert.Same(items[0], carousel.CurrentItem);
				}

				var target = controller.GetScrollToIndexPath(3);
				await AssertEventually(() => carousel.Position == 3 && ReferenceEquals(carousel.CurrentItem, items[3]) &&
					Array.Exists(collectionView.IndexPathsForVisibleItems, path => path.Equals(target)));
			});
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(false, true)]
		[InlineData(false, true, 8)]
		[InlineData(false, true, 0, 20, -20)]
		[InlineData(false, true, 0, 20, 20)]
		[InlineData(false, false, 0, 0, 0, true)]
		public async Task NonanimatedSelectionTimingDuringWidthOnlyResize(
			bool startAligned, bool loop, int itemSpacing = 0, int topPeek = 0, int bottomPeek = 0,
			bool usePosition = false)
		{
			SetupBuilder();
			var items = new[] { "First", "Second", "Third", "Fourth", "Fifth" };
			int startPosition = startAligned ? 2 : 0;
			var carousel = new CarouselView
			{
				Loop = loop,
				Position = startPosition,
				WidthRequest = 300,
				HeightRequest = 200,
				HorizontalOptions = LayoutOptions.Center,
				VerticalOptions = LayoutOptions.Center,
				ItemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Vertical)
				{
					SnapPointsType = SnapPointsType.None,
					ItemSpacing = itemSpacing
				},
				PeekAreaInsets = startAligned ? new Thickness(0, 20) : new Thickness(0, topPeek, 0, bottomPeek),
				ItemsSource = items,
				IsScrollAnimated = false,
				ItemTemplate = new DataTemplate(() => new Label())
			};

			await CreateHandlerAndAddToWindow<CarouselViewHandler2>(carousel, async handler =>
			{
				var controller = Assert.IsType<CarouselViewController2>(handler.Controller);
				var collectionView = controller.CollectionView;
				await AssertEventually(() => controller.InitialPositionSet && ReferenceEquals(carousel.CurrentItem, items[startPosition]));
				if (startAligned)
				{
					carousel.ScrollTo(startPosition, position: ScrollToPosition.Start, animate: false);
					await AssertEventually(() =>
					{
						using var indexPath = controller.GetScrollToIndexPath(startPosition);
						return collectionView.CellForItem(indexPath) is TemplatedCell2 cell && !cell.Hidden &&
							Math.Abs((double)(cell.ConvertRectToView(cell.Bounds, collectionView).Y - collectionView.Bounds.Y)) <= 1;
					});
				}

				controller.UpdateResizeState();
				var bounds = collectionView.Bounds;
				carousel.WidthRequest = (double)bounds.Width - 40;
				collectionView.Bounds = new CGRect(bounds.X, bounds.Y, bounds.Width - 40, bounds.Height);
				controller.ViewWillLayoutSubviews();
				Assert.True(controller.IsRotatingOrResizing());
				var origin = collectionView.ContentOffset.Y;
				bool notifiedBeforeLayout = false;
				carousel.Scrolled += (_, _) =>
				{
					notifiedBeforeLayout |= (usePosition ? carousel.Position == 3 : ReferenceEquals(carousel.CurrentItem, items[3])) &&
						collectionView.ContentOffset.Y > origin;
				};

				if (usePosition && !OperatingSystem.IsIOSVersionAtLeast(26))
				{
					carousel.Position = items.Length;
					Assert.Equal(startPosition, controller.PositionBeforeBoundsChange);
				}

				if (usePosition)
					carousel.Position = 3;
				else
					carousel.CurrentItem = items[3];

				if (usePosition && OperatingSystem.IsIOSVersionAtLeast(26))
				{
					Assert.Equal(origin, collectionView.ContentOffset.Y);
					Assert.False(notifiedBeforeLayout);
				}
				else
				{
					Assert.True(collectionView.ContentOffset.Y > origin);
					Assert.True(notifiedBeforeLayout);
				}
				collectionView.LayoutIfNeeded();
				controller.ViewDidLayoutSubviews();
				using var target = controller.GetScrollToIndexPath(3);
				await AssertEventually(() => carousel.Position == 3 &&
					ReferenceEquals(carousel.CurrentItem, items[3]) &&
					collectionView.CellForItem(target) is TemplatedCell2 { Hidden: false } cell &&
					Math.Abs((double)(cell.ConvertRectToView(cell.Bounds, collectionView).GetMidY() -
						collectionView.Bounds.GetMidY())) <= 1);
			});
		}

		[Theory]
		[InlineData(0)]
		[InlineData(1)]
		public async Task RotationRequestSurvivesItemsSourceReplacementBeforeLayout(int oldPosition)
		{
			EnsureHandlerCreated(builder =>
			{
				builder.ConfigureMauiHandlers(handlers =>
				{
					handlers.AddHandler<ScrollRequestCarouselView, ScrollRequestCarouselViewHandler>();
					handlers.AddHandler<Label, LabelHandler>();
				});
			});

			var items = oldPosition == 0 ? new[] { "First" } : new[] { "First", "Second" };
			var replacement = new[] { "New First" };
			var size = new CGSize(200, 200);
			var carousel = new ScrollRequestCarouselView
			{
				Loop = false,
				Position = oldPosition,
				PeekAreaInsets = Thickness.Zero,
				WidthRequest = 200,
				HeightRequest = 200,
				HorizontalOptions = LayoutOptions.Center,
				VerticalOptions = LayoutOptions.Center,
				ItemsSource = items,
				ItemTemplate = new DataTemplate(() => new Label())
			};

			await CreateHandlerAndAddToWindow<ScrollRequestCarouselViewHandler>(carousel, async handler =>
			{
				var controller = Assert.IsType<CarouselViewController2>(handler.Controller);
				await AssertEventually(() => controller.InitialPositionSet &&
					controller.CollectionView.Bounds.Size == size && carousel.Position == oldPosition &&
					ReferenceEquals(carousel.CurrentItem, items[oldPosition]));

				carousel.ScrollRequests.Clear();
				handler.ScrollRequests.Clear();
				var requests = new List<ScrollToRequestEventArgs>();
				carousel.ScrollToRequested += (_, args) => requests.Add(args);

				NSNotificationCenter.DefaultCenter.PostNotificationName(UIDevice.OrientationDidChangeNotification, UIDevice.CurrentDevice);
				carousel.ItemsSource = replacement;
				controller.ViewDidLayoutSubviews();
				controller.ViewDidLayoutSubviews();

				await AssertEventually(() => ReferenceEquals(carousel.CurrentItem, replacement[0]));
				Assert.Equal(size, controller.CollectionView.Bounds.Size);
				Assert.Equal(0, carousel.Position);
				var request = Assert.Single(requests);
				Assert.Equal(0, request.Index);
				Assert.Equal(-1, request.GroupIndex);
				Assert.Equal(ScrollToPosition.Center, request.ScrollToPosition);
				Assert.False(request.IsAnimated);
				Assert.Same(request, Assert.Single(carousel.ScrollRequests));
				Assert.Same(request, Assert.Single(handler.ScrollRequests));
			});
		}

		[Theory]
		[InlineData(false, 0)]
		[InlineData(true, 0)]
		[InlineData(false, 3)]
		[InlineData(true, 3)]
		public async Task RotationPreservesSelectionAndScrollRequestCustomization(bool loop, int position)
		{
			EnsureHandlerCreated(builder =>
			{
				builder.ConfigureMauiHandlers(handlers =>
				{
					handlers.AddHandler<ScrollRequestCarouselView, ScrollRequestCarouselViewHandler>();
					handlers.AddHandler<Label, LabelHandler>();
				});
			});

			var items = new[] { "First", "Second", "Third", "Fourth", "Fifth" };
			var indicator = new IndicatorView();
			var carousel = new ScrollRequestCarouselView
			{
				Loop = loop,
				Position = position,
				PeekAreaInsets = Thickness.Zero,
				WidthRequest = 200,
				HeightRequest = 300,
				HorizontalOptions = LayoutOptions.Center,
				VerticalOptions = LayoutOptions.Center,
				ItemsSource = items,
				IndicatorView = indicator,
				IsScrollAnimated = false,
				ItemTemplate = new DataTemplate(() => new Label())
			};

			await CreateHandlerAndAddToWindow<ScrollRequestCarouselViewHandler>(carousel, async handler =>
			{
				var controller = Assert.IsType<CarouselViewController2>(handler.Controller);
				var collectionView = controller.CollectionView;
				int nativeItem = loop ? position + 1 : position;

				bool IsSelectedItemVisible()
				{
					var templatedCell = collectionView.VisibleCells.OfType<TemplatedCell2>().FirstOrDefault(cell =>
						collectionView.IndexPathForCell(cell)?.Item == nativeItem);
					if (templatedCell is null ||
						templatedCell.PlatformHandler?.VirtualView is not View itemView ||
						!ReferenceEquals(itemView.BindingContext, items[position]) ||
						templatedCell.Hidden || templatedCell.Bounds.Width <= 0 || templatedCell.Bounds.Height <= 0)
					{
						return false;
					}

					var frame = templatedCell.ConvertRectToView(templatedCell.Bounds, collectionView);
					var bounds = collectionView.Bounds;
					return frame.X + frame.Width / 2 >= bounds.X &&
						frame.X + frame.Width / 2 <= bounds.X + bounds.Width &&
						frame.Y + frame.Height / 2 >= bounds.Y &&
						frame.Y + frame.Height / 2 <= bounds.Y + bounds.Height;
				}

				await AssertEventually(() => controller.InitialPositionSet &&
					carousel.Position == position &&
					ReferenceEquals(carousel.CurrentItem, items[position]) &&
					indicator.Position == position &&
					IsSelectedItemVisible());

				int positionChanges = 0;
				int currentItemChanges = 0;
				var requests = new List<ScrollToRequestEventArgs>();
				carousel.PositionChanged += (_, _) => positionChanges++;
				carousel.CurrentItemChanged += (_, _) => currentItemChanges++;
				carousel.ScrollToRequested += (_, args) => requests.Add(args);

				async Task RotateTo(CGSize size)
				{
					requests.Clear();
					carousel.ScrollRequests.Clear();
					handler.ScrollRequests.Clear();
					Foundation.NSNotificationCenter.DefaultCenter.PostNotificationName(
						UIDevice.OrientationDidChangeNotification,
						UIDevice.CurrentDevice);
					carousel.WidthRequest = (double)size.Width;
					carousel.HeightRequest = (double)size.Height;
					var bounds = collectionView.Bounds;
					collectionView.Bounds = new CGRect(bounds.X, bounds.Y, size.Width, size.Height);
					controller.ViewWillLayoutSubviews();

					Assert.True(controller.IsRotatingOrResizing());
					Assert.Equal(position, controller.PositionBeforeBoundsChange);
					collectionView.SetNeedsLayout();
					collectionView.LayoutIfNeeded();
					controller.ViewDidLayoutSubviews();

					await AssertEventually(() => collectionView.Bounds.Size == size &&
						!controller.IsRotatingOrResizing() &&
						carousel.Position == position &&
						ReferenceEquals(carousel.CurrentItem, items[position]) &&
						indicator.Position == position &&
						IsSelectedItemVisible(),
						message: "The selection was not preserved across rotation.");

					var request = Assert.Single(requests);
					Assert.Equal(position, request.Index);
					Assert.Equal(ScrollToPosition.Center, request.ScrollToPosition);
					Assert.False(request.IsAnimated);
					Assert.Same(request, Assert.Single(carousel.ScrollRequests));
					Assert.Same(request, Assert.Single(handler.ScrollRequests));
					Assert.Equal(0, positionChanges);
					Assert.Equal(0, currentItemChanges);
				}

				await RotateTo(new CGSize(300, 200));
				await RotateTo(new CGSize(200, 300));
			});
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(false, true)]
		public async Task ScrolledCanRedirectSelectionDuringVerticalBoundsRestoration(bool redirectTwice, bool animate)
		{
			EnsureHandlerCreated(builder =>
			{
				builder.ConfigureMauiHandlers(handlers =>
				{
					handlers.AddHandler<CarouselView, ReplayTrackingCarouselViewHandler>();
					handlers.AddHandler<Label, LabelHandler>();
				});
			});
			var items = new[] { "First", "Second", "Third", "Fourth", "Fifth" };
			var indicator = new IndicatorView();
			var carousel = new CarouselView
			{
				Loop = false,
				Position = 2,
				WidthRequest = 200,
				HeightRequest = 300,
				HorizontalOptions = LayoutOptions.Center,
				VerticalOptions = LayoutOptions.Center,
				ItemsSource = items,
				IndicatorView = indicator,
				ItemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Vertical) { SnapPointsType = SnapPointsType.None },
				IsScrollAnimated = animate,
				ItemTemplate = new DataTemplate(() => new Label())
			};

			await CreateHandlerAndAddToWindow<ReplayTrackingCarouselViewHandler>(carousel, async handler =>
			{
				var controller = Assert.IsType<ReplayTrackingCarouselViewController>(handler.Controller);
				var collectionView = controller.CollectionView;
				await WaitForInitialPosition(controller);
				await AssertEventually(() => controller.InitialPositionSet &&
					carousel.Position == 2 && ReferenceEquals(carousel.CurrentItem, items[2]));
				controller.SelectionScrolls.Clear();

				controller.UpdateResizeState();
				var bounds = collectionView.Bounds;
				var resizedHeight = bounds.Height - 40;
				carousel.HeightRequest = (double)resizedHeight;
				collectionView.Bounds = new CGRect(bounds.X, bounds.Y, bounds.Width, resizedHeight);
				controller.UpdateResizeState();
				Assert.True(controller.IsRotatingOrResizing());
				Assert.Equal(2, controller.PositionBeforeBoundsChange);

				var redirects = 0;
				var previousOffset = collectionView.ContentOffset.Y;
				using var retryIndexPath = controller.GetScrollToIndexPath(4);
				carousel.Scrolled += (_, _) =>
				{
					if (!controller.IsRotatingOrResizing())
					{
						return;
					}

					var offset = collectionView.ContentOffset.Y;
					if (redirects == 0 && offset != previousOffset)
					{
						redirects++;
						previousOffset = offset;
						carousel.CurrentItem = items[4];
					}
					else if (redirectTwice && redirects == 1 && offset > previousOffset && IsAtRetryOffset())
					{
						redirects++;
						carousel.CurrentItem = items[1];
					}
				};

				collectionView.SetNeedsLayout();
				controller.ViewDidLayoutSubviews();

				var finalPosition = redirectTwice ? 1 : 4;
				if (animate)
				{
					Assert.Equal(1, redirects);
					Assert.Equal((finalPosition, UICollectionViewScrollPosition.CenteredVertically, true),
						Assert.Single(controller.SelectionScrolls));
					Assert.Same(items[finalPosition], carousel.CurrentItem);
					Assert.Equal(2, carousel.Position);
				}

				if (redirectTwice)
				{
					Assert.Equal(2, redirects);
					Assert.True(controller.IsRotatingOrResizing(), "The second redirect must wait for another layout pass.");
					Assert.Equal(finalPosition, controller.PositionBeforeBoundsChange);
					Assert.False(IsCentered(finalPosition));
					controller.ViewDidLayoutSubviews();
					collectionView.LayoutIfNeeded();
				}

				await AssertEventually(() => redirects == (redirectTwice ? 2 : 1) &&
					!controller.IsRotatingOrResizing() &&
					carousel.Position == finalPosition && indicator.Position == finalPosition &&
					ReferenceEquals(carousel.CurrentItem, items[finalPosition]) && IsCentered(finalPosition));

				bool IsAtRetryOffset()
				{
					if (collectionView.CollectionViewLayout.LayoutAttributesForItem(retryIndexPath) is not { } attributes)
					{
						return false;
					}

					var inset = collectionView.AdjustedContentInset;
					double minimum = -inset.Top;
					double maximum = Math.Max(minimum, (double)(collectionView.ContentSize.Height - collectionView.Bounds.Height + inset.Bottom));
					double centered = attributes.Frame.GetMidY() - collectionView.Bounds.Height / 2;
					return Math.Abs((double)collectionView.ContentOffset.Y - Math.Clamp(centered, minimum, maximum)) <= 1;
				}

				bool IsCentered(int position)
				{
					using var indexPath = controller.GetScrollToIndexPath(position);
					if (collectionView.CellForItem(indexPath) is not TemplatedCell2 { Hidden: false } cell ||
						cell.PlatformHandler?.VirtualView is not View view ||
						!ReferenceEquals(view.BindingContext, items[position]))
					{
						return false;
					}

					var frame = cell.ConvertRectToView(cell.Bounds, collectionView);
					return Math.Abs((double)(frame.GetMidY() - collectionView.Bounds.GetMidY())) <= 1;
				}
			});
		}

		[Theory]
		[InlineData(false, false, false)]
		[InlineData(true, false, false)]
		[InlineData(false, true, false)]
		[InlineData(true, true, false)]
		[InlineData(false, false, true)]
		[InlineData(true, false, true)]
		[InlineData(false, true, true)]
		[InlineData(true, true, true)]
		public async Task SelectionFromRotationScrollRequestRestoresLatestSelection(bool loop, bool useCurrentItem, bool heightOnly)
		{
			EnsureHandlerCreated(builder =>
			{
				builder.ConfigureMauiHandlers(handlers =>
				{
					handlers.AddHandler<CarouselView, ReplayTrackingCarouselViewHandler>();
					handlers.AddHandler<Label, LabelHandler>();
				});
			});

			var items = new[] { "First", "Second", "Third", "Fourth", "Fifth" };
			var indicator = new IndicatorView();
			var carousel = new CarouselView
			{
				Loop = loop,
				Position = 0,
				WidthRequest = 300,
				HeightRequest = 200,
				HorizontalOptions = LayoutOptions.Center,
				VerticalOptions = LayoutOptions.Center,
				ItemsSource = items,
				IndicatorView = indicator,
				IsScrollAnimated = true,
				ItemTemplate = new DataTemplate(() => new Label())
			};

			await CreateHandlerAndAddToWindow<ReplayTrackingCarouselViewHandler>(carousel, async handler =>
			{
				var controller = Assert.IsType<ReplayTrackingCarouselViewController>(handler.Controller);
				var collectionView = controller.CollectionView;
				await AssertEventually(() => controller.InitialPositionSet &&
					carousel.Position == 0 &&
					ReferenceEquals(carousel.CurrentItem, items[0]));
				await WaitForQueuedInitialPositionPasses();
				controller.SelectionScrolls.Clear();

				bool selectionRequestedInHook = false;
				var requests = new List<ScrollToRequestEventArgs>();
				carousel.ScrollToRequested += (_, args) =>
				{
					requests.Add(args);
					if (selectionRequestedInHook)
					{
						return;
					}

					selectionRequestedInHook = true;
					Assert.Equal(0, args.Index);
					Assert.True(controller.IsRotatingOrResizing());
					if (useCurrentItem)
					{
						carousel.CurrentItem = items[3];
					}
					else
					{
						carousel.Position = 3;
					}

					Assert.Equal(3, controller.PositionBeforeBoundsChange);
				};

				Foundation.NSNotificationCenter.DefaultCenter.PostNotificationName(
					UIDevice.OrientationDidChangeNotification,
					UIDevice.CurrentDevice);
				var bounds = collectionView.Bounds;
				if (heightOnly)
				{
					carousel.HeightRequest = (double)bounds.Height - 40;
					collectionView.Bounds = new CGRect(bounds.X, bounds.Y, bounds.Width, bounds.Height - 40);
				}
				else
				{
					carousel.WidthRequest = 260;
					collectionView.Bounds = new CGRect(bounds.X, bounds.Y, 260, bounds.Height);
				}
				controller.ViewWillLayoutSubviews();
				Assert.True(controller.IsRotatingOrResizing());
				Assert.Equal(0, controller.PositionBeforeBoundsChange);

				collectionView.SetNeedsLayout();
				collectionView.LayoutIfNeeded();
				controller.ViewDidLayoutSubviews();
				Assert.True(selectionRequestedInHook);
				Assert.Contains((loop ? 4 : 3, UICollectionViewScrollPosition.CenteredHorizontally, true), controller.SelectionScrolls);
				Assert.Equal(useCurrentItem ? 0 : 3, carousel.Position);
				Assert.Same(items[useCurrentItem ? 3 : 0], carousel.CurrentItem);

				bool IsRequestedItemCentered()
				{
					var cell = collectionView.VisibleCells.OfType<TemplatedCell2>().FirstOrDefault(c =>
						c.PlatformHandler?.VirtualView is View view && ReferenceEquals(view.BindingContext, items[3]));
					if (cell is null || cell.Hidden || cell.Bounds.Width <= 0)
					{
						return false;
					}

					var frame = cell.ConvertRectToView(cell.Bounds, collectionView);
					var visibleBounds = collectionView.Bounds;
					return Math.Abs((double)(frame.X + frame.Width / 2 -
						(visibleBounds.X + visibleBounds.Width / 2))) <= 1;
				}

				await AssertEventually(() => selectionRequestedInHook &&
					!controller.IsRotatingOrResizing() &&
					controller.PositionBeforeBoundsChange == -1 &&
					carousel.Position == 3 &&
					ReferenceEquals(carousel.CurrentItem, items[3]) &&
					indicator.Position == 3 &&
					IsRequestedItemCentered(),
					message: "A selection made inside the restoration request hook was left deferred.");

				Assert.Single(requests);
			});
		}

		[Theory]
		[InlineData(true, false, false)]
		[InlineData(false, false, false)]
		[InlineData(true, true, false)]
		[InlineData(false, true, false)]
		[InlineData(false, true, true)]
		public async Task LoopChangeFromRotationScrollRequestRecentersCurrentItem(bool initialLoop, bool heightOnly, bool cancelAnimation)
		{
			EnsureHandlerCreated(builder =>
			{
				builder.ConfigureMauiHandlers(handlers =>
				{
					handlers.AddHandler<CarouselView, ReplayTrackingCarouselViewHandler>();
					handlers.AddHandler<Label, LabelHandler>();
				});
			});

			var items = new[] { "First", "Second", "Third", "Fourth", "Fifth" };
			var carousel = new CarouselView
			{
				Loop = initialLoop,
				WidthRequest = 300,
				HeightRequest = 200,
				HorizontalOptions = LayoutOptions.Center,
				VerticalOptions = LayoutOptions.Center,
				ItemsSource = items,
				IsScrollAnimated = cancelAnimation,
				ItemTemplate = new DataTemplate(() => new Label())
			};

			await CreateHandlerAndAddToWindow<ReplayTrackingCarouselViewHandler>(carousel, async handler =>
			{
				var controller = Assert.IsType<ReplayTrackingCarouselViewController>(handler.Controller);
				var collectionView = controller.CollectionView;

				bool IsFirstItemCentered(int nativeIndex)
				{
					using var indexPath = NSIndexPath.FromItemSection(nativeIndex, 0);
					if (collectionView.CellForItem(indexPath) is not TemplatedCell2 cell ||
						cell.Hidden || cell.Bounds.Width <= 0 ||
						cell.PlatformHandler?.VirtualView is not View view ||
						!ReferenceEquals(view.BindingContext, items[0]))
					{
						return false;
					}

					var frame = cell.ConvertRectToView(cell.Bounds, collectionView);
					var visibleBounds = collectionView.Bounds;
					return Math.Abs((double)(frame.X + frame.Width / 2 -
						(visibleBounds.X + visibleBounds.Width / 2))) <= 1;
				}

				await AssertEventually(() => controller.InitialPositionSet &&
					carousel.Position == 0 && ReferenceEquals(carousel.CurrentItem, items[0]) &&
					IsFirstItemCentered(initialLoop ? 1 : 0));

				if (cancelAnimation)
				{
					carousel.ScrollTo(3, position: ScrollToPosition.Center, animate: true);
					Assert.True(controller.HasPendingAnimatedScrollTo);
					Assert.Equal(0, carousel.Position);
				}

				int capturedPosition = cancelAnimation ? 3 : 0;
				int requests = 0;
				carousel.ScrollToRequested += (_, args) =>
				{
					if (++requests == 1)
					{
						Assert.Equal(capturedPosition, args.Index);
						Assert.True(controller.IsRotatingOrResizing());
						carousel.Loop = !initialLoop;
					}
				};

				NSNotificationCenter.DefaultCenter.PostNotificationName(
					UIDevice.OrientationDidChangeNotification, UIDevice.CurrentDevice);
				var bounds = collectionView.Bounds;
				if (heightOnly)
				{
					carousel.HeightRequest = (double)bounds.Height - 40;
					collectionView.Bounds = new CGRect(bounds.X, bounds.Y, bounds.Width, bounds.Height - 40);
				}
				else
				{
					carousel.WidthRequest = (double)bounds.Width - 40;
					collectionView.Bounds = new CGRect(bounds.X, bounds.Y, bounds.Width - 40, bounds.Height);
				}
				controller.ViewWillLayoutSubviews();
				Assert.True(controller.IsRotatingOrResizing());
				Assert.Equal(capturedPosition, controller.PositionBeforeBoundsChange);

				collectionView.SetNeedsLayout();
				collectionView.LayoutIfNeeded();
				controller.ViewDidLayoutSubviews();
				collectionView.CollectionViewLayout.InvalidateLayout();
				collectionView.LayoutIfNeeded();

				await AssertEventually(() => !controller.IsRotatingOrResizing() &&
					carousel.Loop != initialLoop && carousel.Position == 0 &&
					ReferenceEquals(carousel.CurrentItem, items[0]) &&
					IsFirstItemCentered(initialLoop ? 0 : 1),
					message: "The first item was not centered at its new native index after the loop change.");
				Assert.Equal(1, requests);
				Assert.Empty(controller.ReplayedAlignments);
			});
		}

		[Theory]
		[InlineData(false, 0, false, false)]
		[InlineData(false, 3, false, false)]
		[InlineData(true, 0, false, false)]
		[InlineData(true, 3, false, false)]
		[InlineData(false, 0, true, false)]
		[InlineData(true, 3, true, false)]
		[InlineData(false, 0, true, true)]
		public async Task OrientationNotificationRaisesOneScrollRequest(bool loop, int position, bool tracking, bool resize)
		{
			EnsureHandlerCreated(builder =>
			{
				builder.ConfigureMauiHandlers(handlers =>
				{
					handlers.AddHandler<ScrollRequestCarouselView, ScrollRequestCarouselViewHandler>();
					handlers.AddHandler<Label, LabelHandler>();
				});
			});

			var items = new[] { "First", "Second", "Third", "Fourth", "Fifth" };
			var carousel = new ScrollRequestCarouselView
			{
				Loop = loop,
				Position = position,
				WidthRequest = resize ? 300 : 200,
				HeightRequest = 200,
				HorizontalOptions = LayoutOptions.Center,
				VerticalOptions = LayoutOptions.Center,
				ItemsSource = items,
				ItemTemplate = new DataTemplate(() => new Label())
			};

			await CreateHandlerAndAddToWindow<ScrollRequestCarouselViewHandler>(carousel, async handler =>
			{
				var controller = Assert.IsType<CarouselViewController2>(handler.Controller);
				await AssertEventually(() => controller.InitialPositionSet && ReferenceEquals(carousel.CurrentItem, items[position]));
				controller.ViewWillLayoutSubviews();
				controller.ViewDidLayoutSubviews();

				var boundsSize = controller.CollectionView.Bounds.Size;
				var requests = new List<ScrollToRequestEventArgs>();
				int selectionChanges = 0;
				bool deferredDuringRequest = false;
				bool nativeScrollDeferred = false;
				carousel.ScrollRequests.Clear();
				handler.ScrollRequests.Clear();
				carousel.PositionChanged += (_, _) => selectionChanges++;
				carousel.CurrentItemChanged += (_, _) => selectionChanges++;
				carousel.ScrollToRequested += (_, args) =>
				{
					deferredDuringRequest |= controller.IsRotatingOrResizing() || controller.PositionBeforeBoundsChange >= 0;
					nativeScrollDeferred = controller.ShouldDeferBoundsRestorationScroll(args);
					requests.Add(args);
				};

				using var scroller = new InteractingCarouselScrollView();
				if (tracking)
				{
					controller.CollectionView.AddSubview(scroller);
					scroller.InteractionState = "Tracking";
				}
				try
				{
					Assert.Equal(tracking, controller.IsScrollInteractionActive());
					Foundation.NSNotificationCenter.DefaultCenter.PostNotificationName(
						UIDevice.OrientationDidChangeNotification, UIDevice.CurrentDevice);
					if (resize)
					{
						var bounds = controller.CollectionView.Bounds;
						controller.CollectionView.Bounds = new CGRect(bounds.X, bounds.Y, bounds.Width, bounds.Height - 20);
						controller.UpdateResizeState();
						Assert.Equal(boundsSize.Width, controller.CollectionView.Bounds.Width);
						Assert.NotEqual(boundsSize, controller.CollectionView.Bounds.Size);
						// The visible-items invalidation path can cancel restoration before layout completes.
						Assert.False(controller.IsRotatingOrResizing());
					}
					controller.ViewWillLayoutSubviews();
					controller.ViewDidLayoutSubviews();
					Assert.Single(requests);
					Assert.Equal(tracking, nativeScrollDeferred);
				}
				finally
				{
					if (tracking)
					{
						scroller.RemoveFromSuperview();
					}
				}
				controller.ViewWillLayoutSubviews();
				controller.ViewDidLayoutSubviews();

				var request = Assert.Single(requests);
				Assert.Equal(position, request.Index);
				Assert.Equal(-1, request.GroupIndex);
				Assert.Equal(ScrollToPosition.Center, request.ScrollToPosition);
				Assert.False(request.IsAnimated);
				Assert.Same(request, Assert.Single(carousel.ScrollRequests));
				Assert.Same(request, Assert.Single(handler.ScrollRequests));
				if (!resize)
					Assert.Equal(boundsSize, controller.CollectionView.Bounds.Size);
				Assert.Equal(position, carousel.Position);
				Assert.Same(items[position], carousel.CurrentItem);
				Assert.Equal(0, selectionChanges);
				Assert.False(deferredDuringRequest);

				carousel.IsScrollAnimated = false;
				carousel.Position = 2;
				await AssertEventually(() => carousel.Position == 2 && ReferenceEquals(carousel.CurrentItem, items[2]));
			});
		}

		[Theory]
		[InlineData(true, false)]
		[InlineData(true, true)]
		[InlineData(false, false)]
		[InlineData(false, true)]
		public async Task OrientationNotificationRaisesScrollRequestWithoutInterruptingSelection(bool emptySource, bool resize)
		{
			EnsureHandlerCreated(builder =>
			{
				builder.ConfigureMauiHandlers(handlers =>
				{
					handlers.AddHandler<ScrollRequestCarouselView, ScrollRequestCarouselViewHandler>();
					handlers.AddHandler<Label, LabelHandler>();
				});
			});

			var items = new[] { "First", "Second", "Third", "Fourth", "Fifth" };
			var carousel = new ScrollRequestCarouselView
			{
				Loop = false,
				WidthRequest = 200,
				HeightRequest = 200,
				HorizontalOptions = LayoutOptions.Center,
				VerticalOptions = LayoutOptions.Center,
				ItemsSource = items,
				IsScrollAnimated = true,
				ItemTemplate = new DataTemplate(() => new Label())
			};

			await CreateHandlerAndAddToWindow<ScrollRequestCarouselViewHandler>(carousel, async handler =>
			{
				var controller = Assert.IsType<CarouselViewController2>(handler.Controller);
				await AssertEventually(() => controller.InitialPositionSet && ReferenceEquals(carousel.CurrentItem, items[0]));
				controller.UpdateResizeState();

				if (emptySource)
				{
					carousel.ItemsSource = Array.Empty<string>();
					Assert.Null(carousel.CurrentItem);
				}
				else
				{
					carousel.CurrentItem = items[3];
					var pendingPosition = typeof(CarouselViewController2).GetField("_gotoPosition", BindingFlags.Instance | BindingFlags.NonPublic);
					Assert.NotNull(pendingPosition);
					Assert.Equal(3, (int)pendingPosition.GetValue(controller));
				}
				Assert.Equal(0, carousel.Position);

				var requests = new List<ScrollToRequestEventArgs>();
				carousel.ScrollRequests.Clear();
				handler.ScrollRequests.Clear();
				carousel.ScrollToRequested += (_, args) =>
				{
					Assert.True(controller.ShouldDeferBoundsRestorationScroll(args));
					requests.Add(args);
				};

				NSNotificationCenter.DefaultCenter.PostNotificationName(
					UIDevice.OrientationDidChangeNotification, UIDevice.CurrentDevice);
				if (resize)
				{
					var bounds = controller.CollectionView.Bounds;
					carousel.HeightRequest = (double)bounds.Height - 40;
					controller.CollectionView.Bounds = new CGRect(bounds.X, bounds.Y, bounds.Width, bounds.Height - 40);
					controller.UpdateResizeState();
					Assert.True(controller.IsRotatingOrResizing());
					if (!emptySource)
						Assert.Equal(3, controller.PositionBeforeBoundsChange);
				}
				controller.ViewDidLayoutSubviews();
				controller.ViewDidLayoutSubviews();

				var request = Assert.Single(requests);
				Assert.Equal(!emptySource && resize ? 3 : 0, request.Index);
				Assert.Equal(-1, request.GroupIndex);
				Assert.Equal(ScrollToPosition.Center, request.ScrollToPosition);
				Assert.False(request.IsAnimated);
				Assert.Same(request, Assert.Single(carousel.ScrollRequests));
				Assert.Same(request, Assert.Single(handler.ScrollRequests));

				if (!emptySource)
				{
					await AssertEventually(() => carousel.Position == 3 && ReferenceEquals(carousel.CurrentItem, items[3]));
				}
			});
		}

		public class ScrollRequestCarouselView : CarouselView
		{
			public List<ScrollToRequestEventArgs> ScrollRequests { get; } = new();

			protected override void OnScrollToRequested(ScrollToRequestEventArgs e)
			{
				ScrollRequests.Add(e);
				base.OnScrollToRequested(e);
			}
		}

		public class ScrollRequestCarouselViewHandler : CarouselViewHandler2
		{
			public List<ScrollToRequestEventArgs> ScrollRequests { get; } = new();

			protected override void ScrollToRequested(object sender, ScrollToRequestEventArgs args)
			{
				ScrollRequests.Add(args);
				base.ScrollToRequested(sender, args);
			}
		}

		[Theory]
		[InlineData(0, false)]
		[InlineData(0, true)]
		[InlineData(3, false)]
		[InlineData(4, false)]
		[InlineData(3, true)]
		[InlineData(4, true)]
		public async Task BoundsOnlyResizesPreserveIdleSelectionWithoutSelectionEvents(int position, bool loop)
		{
			EnsureHandlerCreated(builder =>
			{
				builder.ConfigureMauiHandlers(handlers =>
				{
					handlers.AddHandler<ScrollRequestCarouselView, ScrollRequestCarouselViewHandler>();
					handlers.AddHandler<Label, LabelHandler>();
				});
			});

			var items = new[] { "First", "Second", "Third", "Fourth", "Fifth" };
			var indicator = new IndicatorView();
			var carousel = new ScrollRequestCarouselView
			{
				Loop = loop,
				Position = position,
				PeekAreaInsets = Thickness.Zero,
				WidthRequest = 300,
				HeightRequest = 200,
				HorizontalOptions = LayoutOptions.Center,
				VerticalOptions = LayoutOptions.Center,
				ItemsSource = items,
				IndicatorView = indicator,
				IsScrollAnimated = false,
				ItemTemplate = new DataTemplate(() => new Label())
			};

			await CreateHandlerAndAddToWindow<ScrollRequestCarouselViewHandler>(carousel, async handler =>
			{
				var controller = Assert.IsType<CarouselViewController2>(handler.Controller);
				var collectionView = controller.CollectionView;
				int nativeItem = loop ? position + 1 : position;

				TemplatedCell2 GetSelectedCell() => collectionView.VisibleCells.OfType<TemplatedCell2>().FirstOrDefault(cell =>
					collectionView.IndexPathForCell(cell)?.Item == nativeItem);

				bool IsSelectedItemVisible()
				{
					var cell = GetSelectedCell();
					if (cell is null || cell.Hidden || cell.Bounds.Width <= 0 || cell.Bounds.Height <= 0)
					{
						return false;
					}

					var frame = cell.ConvertRectToView(cell.Bounds, collectionView);
					var bounds = collectionView.Bounds;
					var centerX = frame.X + frame.Width / 2;
					var centerY = frame.Y + frame.Height / 2;
					return centerX >= bounds.X && centerX <= bounds.X + bounds.Width &&
						centerY >= bounds.Y && centerY <= bounds.Y + bounds.Height;
				}

				await AssertEventually(() => controller.InitialPositionSet &&
					ReferenceEquals(carousel.CurrentItem, items[position]) &&
					IsSelectedItemVisible());
				collectionView.LayoutIfNeeded();
				controller.ViewWillLayoutSubviews();
				controller.ViewDidLayoutSubviews();
				Assert.False(controller.IsRotatingOrResizing());

				int positionChanges = 0;
				int currentItemChanges = 0;
				var requests = new List<ScrollToRequestEventArgs>();
				carousel.PositionChanged += (_, _) => positionChanges++;
				carousel.CurrentItemChanged += (_, _) => currentItemChanges++;
				carousel.ScrollToRequested += (_, args) => requests.Add(args);
				carousel.ScrollRequests.Clear();
				handler.ScrollRequests.Clear();

				var sizes = new[] { new CGSize(300, 240), new CGSize(240, 160), new CGSize(340, 240), new CGSize(300, 200) };
				foreach (var size in sizes)
				{
					Assert.False(controller.IsScrollInteractionActive());
					carousel.WidthRequest = (double)size.Width;
					carousel.HeightRequest = (double)size.Height;
					var bounds = collectionView.Bounds;
					collectionView.Bounds = new CGRect(bounds.X, bounds.Y, size.Width, size.Height);

					// Observe capture before layout finishes, so removing bounds detection cannot silently pass.
					controller.ViewWillLayoutSubviews();
					Assert.True(controller.IsRotatingOrResizing());
					Assert.Equal(position, controller.PositionBeforeBoundsChange);
					collectionView.SetNeedsLayout();
					collectionView.LayoutIfNeeded();
					controller.ViewDidLayoutSubviews();

					await AssertEventually(() => collectionView.Bounds.Size == size &&
						IsSelectedItemVisible() &&
						!controller.IsRotatingOrResizing(),
						message: "The selected item was not visible after the bounds-only resize.");

					Assert.Equal(position, carousel.Position);
					Assert.Same(items[position], carousel.CurrentItem);
					Assert.Equal(position, indicator.Position);
					Assert.Equal(0, positionChanges);
					Assert.Equal(0, currentItemChanges);
					Assert.Empty(requests);
					Assert.Empty(carousel.ScrollRequests);
					Assert.Empty(handler.ScrollRequests);

					var cell = Assert.IsAssignableFrom<TemplatedCell2>(GetSelectedCell());
					var label = Assert.IsType<Label>(cell.PlatformHandler.VirtualView);
					Assert.Same(items[position], label.BindingContext);
					var visibleFrame = cell.ConvertRectToView(cell.Bounds, collectionView);
					var visibleBounds = collectionView.Bounds;
					Assert.InRange((double)(visibleFrame.X + visibleFrame.Width / 2),
						(double)visibleBounds.X, (double)(visibleBounds.X + visibleBounds.Width));
					Assert.InRange((double)(visibleFrame.Y + visibleFrame.Height / 2),
						(double)visibleBounds.Y, (double)(visibleBounds.Y + visibleBounds.Height));
				}
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task WidthOnlyResizePreservesSettledVerticalScrollToStart(bool nullItem)
		{
			SetupBuilder();
			var items = new[] { "First", "Second", nullItem ? null : "Third", "Fourth", "Fifth" };
			var carousel = new CarouselView
			{
				Loop = false,
				Position = 2,
				WidthRequest = 300,
				HeightRequest = 300,
				HorizontalOptions = LayoutOptions.Center,
				VerticalOptions = LayoutOptions.Center,
				ItemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Vertical) { SnapPointsType = SnapPointsType.None },
				PeekAreaInsets = new Thickness(0, 20, 0, 20),
				ItemsSource = items,
				ItemTemplate = new DataTemplate(() => new Label())
			};

			await CreateHandlerAndAddToWindow<CarouselViewHandler2>(carousel, async handler =>
			{
				var controller = Assert.IsType<CarouselViewController2>(handler.Controller);
				var collectionView = controller.CollectionView;
				await AssertEventually(() => controller.InitialPositionSet &&
					carousel.Position == 2 && ReferenceEquals(carousel.CurrentItem, items[2]));

				bool IsSelectedCellTopAligned()
				{
					using var indexPath = controller.GetScrollToIndexPath(2);
					if (collectionView.CellForItem(indexPath) is not TemplatedCell2 cell || cell.Hidden || cell.Bounds.Height <= 0)
						return false;

					var frame = cell.ConvertRectToView(cell.Bounds, collectionView);
					return Math.Abs((double)(frame.Y - collectionView.Bounds.Y)) <= 1;
				}

				carousel.ScrollTo(2, position: ScrollToPosition.Start, animate: false);
				await AssertEventually(IsSelectedCellTopAligned);
				controller.UpdateResizeState();
				var bounds = collectionView.Bounds;
				var resizedWidth = bounds.Width - 40;
				carousel.WidthRequest = (double)resizedWidth;
				collectionView.Bounds = new CGRect(bounds.X, bounds.Y, resizedWidth, bounds.Height);
				controller.UpdateResizeState();
				Assert.True(controller.IsRotatingOrResizing());
				Assert.Equal(2, controller.PositionBeforeBoundsChange);
				collectionView.SetNeedsLayout();
				collectionView.LayoutIfNeeded();
				controller.ViewDidLayoutSubviews();

				await AssertEventually(() => collectionView.Bounds.Width == resizedWidth &&
					collectionView.Bounds.Height == bounds.Height && !controller.IsRotatingOrResizing());
				collectionView.LayoutIfNeeded();
				Assert.True(IsSelectedCellTopAligned(), "A width-only resize changed the vertical Start alignment.");
				Assert.Equal(2, carousel.Position);
				Assert.Same(items[2], carousel.CurrentItem);
			});
		}

		[Theory]
		[InlineData(false, false, false)]
		[InlineData(true, false, false)]
		[InlineData(false, true, false)]
		[InlineData(true, true, false)]
		[InlineData(false, false, true)]
		public async Task ResizeRestoresSelectionWithAnimationOnlyForFreshRequests(bool loop, bool useCurrentItem, bool requestBeforeCapture)
		{
			if (requestBeforeCapture && !OperatingSystem.IsIOSVersionAtLeast(26))
			{
				return;
			}

			EnsureHandlerCreated(builder =>
			{
				builder.ConfigureMauiHandlers(handlers =>
				{
					handlers.AddHandler<CarouselView, ReplayTrackingCarouselViewHandler>();
					handlers.AddHandler<Label, LabelHandler>();
				});
			});

			var items = new[] { "First", "Second", "Third", "Fourth", "Fifth" };
			var indicator = new IndicatorView();
			var carousel = new CarouselView
			{
				Loop = loop,
				Position = 0,
				WidthRequest = 300,
				HeightRequest = 200,
				ItemsSource = items,
				IndicatorView = indicator,
				IsScrollAnimated = true,
				ItemTemplate = new DataTemplate(() => new Label())
			};

			await CreateHandlerAndAddToWindow<ReplayTrackingCarouselViewHandler>(carousel, async handler =>
			{
				var controller = Assert.IsType<ReplayTrackingCarouselViewController>(handler.Controller);
				var collectionView = controller.CollectionView;
				await WaitForInitialPosition(controller);
				await AssertEventually(() => controller.InitialPositionSet &&
					carousel.Position == 0 &&
					ReferenceEquals(carousel.CurrentItem, items[0]));
				controller.SelectionScrolls.Clear();

				var pendingScroll = typeof(CarouselViewController2).GetField("_gotoPosition", BindingFlags.Instance | BindingFlags.NonPublic);
				Assert.NotNull(pendingScroll);

				controller.UpdateResizeState();
				if (requestBeforeCapture)
				{
					controller.SuppressLayoutCompletion = true;
					carousel.Position = 3;
				}

				var bounds = collectionView.Bounds;
				var resizedWidth = bounds.Width - 40;
				carousel.WidthRequest = (double)resizedWidth;
				collectionView.Bounds = new CGRect(bounds.X, bounds.Y, resizedWidth, bounds.Height);
				controller.UpdateResizeState();
				Assert.True(controller.IsRotatingOrResizing());
				Assert.Equal(requestBeforeCapture ? 3 : 0, controller.PositionBeforeBoundsChange);

				if (useCurrentItem)
				{
					carousel.CurrentItem = items[3];
				}
				else if (!requestBeforeCapture)
				{
					carousel.Position = 3;
				}

				Assert.Same(items[useCurrentItem ? 3 : 0], carousel.CurrentItem);
				Assert.Equal(useCurrentItem ? 0 : 3, carousel.Position);
				Assert.True(controller.IsRotatingOrResizing());
				Assert.Equal(3, controller.PositionBeforeBoundsChange);
				Assert.Equal(-1, (int)pendingScroll.GetValue(controller));

				if (requestBeforeCapture)
				{
					var debounce = typeof(CarouselViewController2).GetField("_scrollDebounce", BindingFlags.Instance | BindingFlags.NonPublic);
					Assert.NotNull(debounce);
					Assert.NotNull(debounce.GetValue(controller));
					await AssertEventually(() => debounce.GetValue(controller) is null);
					Assert.True(controller.IsRotatingOrResizing());
					controller.SuppressLayoutCompletion = false;
				}

				collectionView.SetNeedsLayout();
				collectionView.LayoutIfNeeded();
				if (controller.IsRotatingOrResizing())
				{
					controller.ViewDidLayoutSubviews();
				}

				if (!useCurrentItem && OperatingSystem.IsIOSVersionAtLeast(26))
				{
					// Verify the selection also survives the deferred Position mapper.
					await Task.Delay(200);
				}

				int nativeItem = loop ? 4 : 3;
				var animatedScroll = (nativeItem, UICollectionViewScrollPosition.CenteredHorizontally, true);
				if (requestBeforeCapture)
				{
					Assert.DoesNotContain(animatedScroll, controller.SelectionScrolls);
				}
				else
				{
					Assert.Contains(animatedScroll, controller.SelectionScrolls);
				}
				await AssertEventually(() => controller.PositionBeforeBoundsChange == -1 &&
					(int)pendingScroll.GetValue(controller) == -1 &&
					carousel.Position == 3 &&
					ReferenceEquals(carousel.CurrentItem, items[3]) &&
					indicator.Position == 3 &&
					Array.Exists(collectionView.IndexPathsForVisibleItems, path => (int)path.Item == nativeItem),
					message: "The selection requested after resize capture was not restored with matching Position.");
			});
		}

		[Theory]
		[InlineData(false, false, false)]
		[InlineData(false, false, true)]
		[InlineData(false, true, false)]
		[InlineData(false, true, true)]
		[InlineData(true, false, false)]
		[InlineData(true, false, true)]
		[InlineData(true, true, false)]
		[InlineData(true, true, true)]
		public async Task CurrentItemChangedCanRedirectSelectionDuringBoundsRestoration(bool loop, bool rotate, bool redirectCurrentItem)
		{
			SetupBuilder();

			var items = new[] { "First", "Second", "Third", "Fourth", "Fifth" };
			var indicator = new IndicatorView();
			var carousel = new CarouselView
			{
				Loop = loop,
				WidthRequest = 300,
				HeightRequest = 200,
				ItemsSource = items,
				IndicatorView = indicator,
				IsScrollAnimated = false,
				ItemTemplate = new DataTemplate(() => new Label())
			};

			await CreateHandlerAndAddToWindow<CarouselViewHandler2>(carousel, async handler =>
			{
				var controller = Assert.IsType<CarouselViewController2>(handler.Controller);
				var collectionView = controller.CollectionView;
				await AssertEventually(() => controller.InitialPositionSet &&
					carousel.Position == 0 && ReferenceEquals(carousel.CurrentItem, items[0]));

				if (rotate)
				{
					Foundation.NSNotificationCenter.DefaultCenter.PostNotificationName(
						UIDevice.OrientationDidChangeNotification,
						UIDevice.CurrentDevice);
				}

				controller.UpdateResizeState();
				var bounds = collectionView.Bounds;
				var resizedHeight = bounds.Height - 40;
				carousel.HeightRequest = (double)resizedHeight;
				collectionView.Bounds = new CGRect(bounds.X, bounds.Y, bounds.Width, resizedHeight);
				controller.UpdateResizeState();
				Assert.True(controller.IsRotatingOrResizing());
				Assert.Equal(0, controller.PositionBeforeBoundsChange);

				var target = redirectCurrentItem ? 4 : 2;
				var redirected = false;
				var scrollRequests = 0;
				carousel.ScrollToRequested += (_, _) => scrollRequests++;
				carousel.CurrentItemChanged += (_, args) =>
				{
					if (redirected || !ReferenceEquals(args.CurrentItem, items[3]))
						return;

					redirected = true;
					if (redirectCurrentItem)
						carousel.CurrentItem = items[target];
					else
						carousel.Position = target;
				};

				carousel.Position = 3;
				Assert.False(redirected);
				Assert.Same(items[0], carousel.CurrentItem);
				Assert.Equal(3, controller.PositionBeforeBoundsChange);
				collectionView.SetNeedsLayout();
				collectionView.LayoutIfNeeded();
				controller.ViewDidLayoutSubviews();
				collectionView.CollectionViewLayout.InvalidateLayout();
				collectionView.LayoutIfNeeded();

				await AssertEventually(() =>
				{
					var cell = collectionView.VisibleCells.OfType<TemplatedCell2>().FirstOrDefault(candidate =>
						candidate.PlatformHandler?.VirtualView is View view && ReferenceEquals(view.BindingContext, items[target]));
					if (cell is null || cell.Hidden || cell.Bounds.Width <= 0)
						return false;

					var frame = cell.ConvertRectToView(cell.Bounds, collectionView);
					var visibleBounds = collectionView.Bounds;
					return redirected && !controller.IsRotatingOrResizing() &&
						controller.PositionBeforeBoundsChange == -1 &&
						carousel.Position == target && ReferenceEquals(carousel.CurrentItem, items[target]) &&
						indicator.Position == target &&
						Math.Abs((double)(frame.X + frame.Width / 2 -
							(visibleBounds.X + visibleBounds.Width / 2))) <= 1;
				}, message: "The selection requested by CurrentItemChanged was not centered after bounds restoration.");
				Assert.Equal(rotate ? 1 : 0, scrollRequests);
			});
		}

		[Theory]
		[InlineData(true)]
		[InlineData(false)]
		public async Task PositionChangedCanRedirectBoundsRestoration(bool replaceSource)
		{
			SetupBuilder();

			var items = new[] { "First", "Second", "Third", "Fourth", "Fifth" };
			var replacement = new[] { "Replacement" };
			var carousel = new CarouselView
			{
				Loop = false,
				WidthRequest = 300,
				HeightRequest = 200,
				ItemsSource = items,
				IsScrollAnimated = true,
				ItemTemplate = new DataTemplate(() => new Label())
			};

			await CreateHandlerAndAddToWindow<CarouselViewHandler2>(carousel, async handler =>
			{
				var controller = Assert.IsType<CarouselViewController2>(handler.Controller);
				var collectionView = controller.CollectionView;
				await AssertEventually(() => controller.InitialPositionSet &&
					carousel.Position == 0 && ReferenceEquals(carousel.CurrentItem, items[0]));

				var redirected = false;
				carousel.PositionChanged += (_, args) =>
				{
					if (redirected || args.CurrentPosition != 3)
						return;

					redirected = true;
					if (replaceSource)
					{
						carousel.ItemsSource = replacement;
					}
					else
					{
						carousel.Position = 2;
						carousel.CurrentItem = items[2];
					}
				};

				controller.UpdateResizeState();
				carousel.CurrentItem = items[3];
				Assert.Equal(0, carousel.Position);

				var bounds = collectionView.Bounds;
				var resizedWidth = bounds.Width - 40;
				carousel.WidthRequest = (double)resizedWidth;
				collectionView.Bounds = new CGRect(bounds.X, bounds.Y, resizedWidth, bounds.Height);
				controller.UpdateResizeState();
				Assert.Equal(3, controller.PositionBeforeBoundsChange);
				Assert.True(controller.IsRotatingOrResizing());
				Assert.False(redirected);

				collectionView.SetNeedsLayout();
				collectionView.LayoutIfNeeded();
				controller.ViewDidLayoutSubviews();

				var expectedPosition = replaceSource ? 0 : 2;
				var expectedItem = replaceSource ? replacement[0] : items[2];
				Assert.True(redirected);
				Assert.Equal(expectedPosition, carousel.Position);
				if (!replaceSource)
				{
					Assert.Same(expectedItem, carousel.CurrentItem);
				}

				await AssertEventually(() => !controller.IsRotatingOrResizing() &&
					controller.PositionBeforeBoundsChange == -1 &&
					carousel.Position == expectedPosition && ReferenceEquals(carousel.CurrentItem, expectedItem));
			});
		}

		[Theory]
		[InlineData(false, false, false)]
		[InlineData(true, false, false)]
		[InlineData(true, true, false)]
		[InlineData(false, false, true)]
		[InlineData(false, true, true)]
		public async Task PositionChangedCanRedirectResizedSourceReplacementScroll(bool rotate, bool loop, bool fromOffsetRepair)
		{
			if (!OperatingSystem.IsIOSVersionAtLeast(26))
			{
				return;
			}

			SetupBuilder();
			var items = new[] { "First", "Second", "Third", "Fourth", "Fifth" };
			var replacement = new[] { "New First", "New Second", "New Third", "New Fourth", "New Fifth" };
			var initialPosition = fromOffsetRepair ? 2 : 0;
			var carousel = new CarouselView
			{
				Loop = loop,
				Position = initialPosition,
				WidthRequest = 300,
				HeightRequest = 200,
				VerticalOptions = LayoutOptions.Center,
				ItemsSource = items,
				ItemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Vertical)
				{
					SnapPointsType = SnapPointsType.None,
					ItemSpacing = fromOffsetRepair && !loop ? 8 : 0
				},
				PeekAreaInsets = fromOffsetRepair && !loop ? new Thickness(0, -20) : Thickness.Zero,
				IsScrollAnimated = false,
				ItemTemplate = new DataTemplate(() => new Label())
			};

			await CreateHandlerAndAddToWindow<CarouselViewHandler2>(carousel, async handler =>
			{
				var controller = Assert.IsType<CarouselViewController2>(handler.Controller);
				var collectionView = controller.CollectionView;
				await AssertEventually(() => controller.InitialPositionSet &&
					carousel.Position == initialPosition && ReferenceEquals(carousel.CurrentItem, items[initialPosition]) &&
					!controller.IsScrollInteractionActive());
				controller.UpdateResizeState();

				bool requestedScroll = false;
				bool redirected = false;
				void RequestScroll()
				{
					if (!requestedScroll)
					{
						requestedScroll = true;
						carousel.ScrollTo(3, position: ScrollToPosition.Center, animate: true);
					}
				}

				if (fromOffsetRepair)
				{
					carousel.Scrolled += (_, _) =>
					{
						if (carousel.CurrentItem is null && carousel.Position == 0)
						{
							RequestScroll();
						}
					};
				}
				else
				{
					carousel.CurrentItemChanged += (_, args) =>
					{
						if (args.CurrentItem is null)
						{
							RequestScroll();
						}
					};
				}
				carousel.PositionChanged += (_, args) =>
				{
					if (!redirected && args.CurrentPosition == 3)
					{
						redirected = true;
						carousel.Position = 2;
					}
				};

				carousel.ItemsSource = replacement;
				Assert.True(requestedScroll);
				Assert.True(controller.HasPendingAnimatedScrollTo);
				controller.SetPosition(0);
				Assert.Null(carousel.CurrentItem);
				Assert.Equal(0, carousel.Position);

				int rotationRequestIndex = -1;
				carousel.ScrollToRequested += (_, args) => rotationRequestIndex = args.Index;
				if (rotate)
				{
					Foundation.NSNotificationCenter.DefaultCenter.PostNotificationName(
						UIDevice.OrientationDidChangeNotification, UIDevice.CurrentDevice);
				}

				var bounds = collectionView.Bounds;
				var resizedHeight = bounds.Height - 40;
				carousel.HeightRequest = (double)resizedHeight;
				collectionView.Bounds = new CGRect(bounds.X, bounds.Y, bounds.Width, resizedHeight);
				controller.UpdateResizeState();
				Assert.Equal(3, controller.PositionBeforeBoundsChange);

				collectionView.SetNeedsLayout();
				collectionView.LayoutIfNeeded();
				controller.ViewDidLayoutSubviews();
				await AssertEventually(() => redirected);
				Assert.Equal(rotate ? 3 : -1, rotationRequestIndex);
				Assert.Equal(2, carousel.Position);

				var indexPath = controller.GetScrollToIndexPath(2);
				await AssertEventually(() =>
				{
					if (carousel.Position != 2 || !ReferenceEquals(carousel.CurrentItem, replacement[2]) ||
						collectionView.CellForItem(indexPath) is not TemplatedCell2 cell || cell.Hidden ||
						cell.PlatformHandler?.VirtualView is not View view || !ReferenceEquals(view.BindingContext, replacement[2]))
					{
						return false;
					}

					var frame = cell.ConvertRectToView(cell.Bounds, collectionView);
					return Math.Abs((double)(frame.GetMidY() - collectionView.Bounds.GetMidY())) <= 1;
				}, message: "The redirected selection was not completed in the native carousel.");
			});
		}

		[Theory]
		[InlineData(false, false, false, false)]
		[InlineData(true, false, false, false)]
		[InlineData(false, true, false, false)]
		[InlineData(true, true, false, false)]
		[InlineData(false, false, true, false)]
		[InlineData(true, false, true, false)]
		[InlineData(false, true, true, false)]
		[InlineData(true, true, true, false)]
		[InlineData(false, true, true, true)]
		[InlineData(false, false, true, true)]
		public async Task ConfirmedBoundsRestorationCompletesPendingAnimatedSelectionChange(bool loop, bool useCurrentItem, bool heightOnly, bool rotate)
		{
			SetupBuilder();

			var items = new[] { "First", "Second", "Third", "Fourth", "Fifth" };
			var indicator = new IndicatorView();
			var carousel = new CarouselView
			{
				Loop = loop,
				WidthRequest = 300,
				HeightRequest = 200,
				ItemsSource = items,
				IndicatorView = indicator,
				IsScrollAnimated = true,
				ItemTemplate = new DataTemplate(() => new Label())
			};

			await CreateHandlerAndAddToWindow<CarouselViewHandler2>(carousel, async handler =>
			{
				var controller = Assert.IsType<CarouselViewController2>(handler.Controller);
				var collectionView = controller.CollectionView;
				await AssertEventually(() => controller.InitialPositionSet && carousel.CurrentItem is "First");
				await WaitForQueuedInitialPositionPasses();

				var pendingScroll = typeof(CarouselViewController2).GetField("_gotoPosition", BindingFlags.Instance | BindingFlags.NonPublic);
				Assert.NotNull(pendingScroll);

				if (useCurrentItem)
				{
					carousel.CurrentItem = items[3];
				}
				else
				{
					carousel.Position = 3;
				}
				// Observe the actual in-flight scroll, including the deferred Position start on iOS 26.
				await AssertEventually(() => (int)pendingScroll.GetValue(controller) == 3 &&
					carousel.Position == (useCurrentItem ? 0 : 3) &&
					ReferenceEquals(carousel.CurrentItem, items[useCurrentItem ? 3 : 0]),
					interval: 1, message: "The animated selection change did not enter the pending-scroll state.");

				controller.UpdateResizeState();
				int rotationRequestIndex = -1;
				if (rotate)
				{
					carousel.ScrollToRequested += (_, args) => rotationRequestIndex = args.Index;
					Foundation.NSNotificationCenter.DefaultCenter.PostNotificationName(
						UIDevice.OrientationDidChangeNotification, UIDevice.CurrentDevice);
				}

				var bounds = collectionView.Bounds;
				if (heightOnly)
				{
					carousel.HeightRequest = (double)bounds.Height - 40;
					collectionView.Bounds = new CGRect(bounds.X, bounds.Y, bounds.Width, bounds.Height - 40);
				}
				else
				{
					var resizedWidth = bounds.Width - 40;
					carousel.WidthRequest = (double)resizedWidth;
					collectionView.Bounds = new CGRect(bounds.X, bounds.Y, resizedWidth, bounds.Height);
				}
				controller.UpdateResizeState();
				Assert.Equal(3, controller.PositionBeforeBoundsChange);
				Assert.Equal(useCurrentItem ? 0 : 3, carousel.Position);
				Assert.Same(items[useCurrentItem ? 3 : 0], carousel.CurrentItem);
				Assert.Equal(3, (int)pendingScroll.GetValue(controller));

				Assert.True(controller.ShouldIgnorePositionUpdateAfterBoundsChange(2, true));
				Assert.True(controller.ShouldIgnorePositionUpdateAfterBoundsChange(3, false));
				Assert.Equal(3, controller.PositionBeforeBoundsChange);

				// Let UIKit report the restored cell after the resize gate is lifted.
				collectionView.LayoutIfNeeded();
				controller.ViewDidLayoutSubviews();
				if (heightOnly)
				{
					Assert.Equal(useCurrentItem ? 0 : 3, carousel.Position);
					Assert.Same(items[useCurrentItem ? 3 : 0], carousel.CurrentItem);
					Assert.Equal(3, (int)pendingScroll.GetValue(controller));
					Assert.Equal(rotate ? 3 : -1, rotationRequestIndex);
				}
				else
				{
					collectionView.CollectionViewLayout.InvalidateLayout();
					collectionView.LayoutIfNeeded();
				}
				using var restoredIndexPath = controller.GetScrollToIndexPath(3);
				await AssertEventually(() => controller.PositionBeforeBoundsChange == -1 &&
					(int)pendingScroll.GetValue(controller) == -1 &&
					carousel.Position == 3 && ReferenceEquals(carousel.CurrentItem, items[3]) &&
					indicator.Position == 3 &&
					Array.Exists(collectionView.IndexPathsForVisibleItems, path => path.Equals(restoredIndexPath)),
					message: "The layout callback did not complete the interrupted animated selection.");

				carousel.IsScrollAnimated = false;
				carousel.Position = 1;
				using var nextIndexPath = controller.GetScrollToIndexPath(1);
				await AssertEventually(() => carousel.Position == 1 && carousel.CurrentItem is "Second" &&
					collectionView.CellForItem(nextIndexPath) is not null,
					message: "A subsequent Position request was blocked after restoration.");
				Assert.Equal(1, indicator.Position);

				carousel.CurrentItem = items[4];
				using var finalIndexPath = controller.GetScrollToIndexPath(4);
				await AssertEventually(() => carousel.Position == 4 && carousel.CurrentItem is "Fifth" &&
					collectionView.CellForItem(finalIndexPath) is not null,
					message: "A subsequent CurrentItem request was blocked after restoration.");
				Assert.Equal(4, indicator.Position);
			});
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(false, true)]
		public async Task PropertySelectionAfterClampedBoundsRestorationScrollsToRequestedItem(bool useCurrentItem, bool resizeDuringDebounce)
		{
			if (resizeDuringDebounce && !OperatingSystem.IsIOSVersionAtLeast(26))
			{
				return;
			}

			SetupBuilder();

			var items = new[] { "First", "Second", "Third", "Fourth", "Fifth" };
			var indicator = new IndicatorView();
			var carousel = new CarouselView
			{
				Loop = false,
				Position = 4,
				WidthRequest = 200,
				HeightRequest = 240,
				HorizontalOptions = LayoutOptions.Center,
				VerticalOptions = LayoutOptions.Center,
				ItemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Vertical) { SnapPointsType = SnapPointsType.None },
				PeekAreaInsets = new Thickness(0, 20, 0, 20),
				ItemsSource = items,
				IndicatorView = indicator,
				IsScrollAnimated = false,
				ItemTemplate = new DataTemplate(() => new Label())
			};

			await CreateHandlerAndAddToWindow<CarouselViewHandler2>(carousel, async handler =>
			{
				var controller = Assert.IsType<CarouselViewController2>(handler.Controller);
				var collectionView = controller.CollectionView;
				await AssertEventually(() => controller.InitialPositionSet &&
					carousel.Position == 4 &&
					ReferenceEquals(carousel.CurrentItem, items[4]));

				controller.UpdateResizeState();
				carousel.HeightRequest = 300;
				var bounds = collectionView.Bounds;
				collectionView.Bounds = new CGRect(bounds.X, bounds.Y, bounds.Width, 300);
				controller.ViewWillLayoutSubviews();
				Assert.True(controller.IsRotatingOrResizing());
				Assert.Equal(4, controller.PositionBeforeBoundsChange);

				collectionView.SetNeedsLayout();
				collectionView.LayoutIfNeeded();
				controller.ViewDidLayoutSubviews();
				collectionView.CollectionViewLayout.InvalidateLayout();
				collectionView.LayoutIfNeeded();

				await AssertEventually(() => collectionView.Bounds.Height == 300 &&
					!controller.IsRotatingOrResizing() &&
					controller.PositionBeforeBoundsChange == 4 &&
					carousel.Position == 4 &&
					ReferenceEquals(carousel.CurrentItem, items[4]) &&
					indicator.Position == 4 &&
					Math.Abs((double)(collectionView.ContentOffset.Y -
						(collectionView.ContentSize.Height - collectionView.Bounds.Height))) <= 1,
					message: "The last item did not finish restoration at the clamped edge with its saved target remaining.");

				if (useCurrentItem)
				{
					carousel.CurrentItem = items[2];
				}
				else
				{
					carousel.Position = 2;
				}

				if (resizeDuringDebounce)
				{
					carousel.HeightRequest = 260;
					bounds = collectionView.Bounds;
					collectionView.Bounds = new CGRect(bounds.X, bounds.Y, bounds.Width, 260);
					controller.ViewWillLayoutSubviews();
					Assert.Equal(2, controller.PositionBeforeBoundsChange);

					collectionView.SetNeedsLayout();
					collectionView.LayoutIfNeeded();
					controller.ViewDidLayoutSubviews();
					collectionView.CollectionViewLayout.InvalidateLayout();
					collectionView.LayoutIfNeeded();
				}

				bool IsRequestedItemCentered()
				{
					var cell = collectionView.VisibleCells.OfType<TemplatedCell2>().FirstOrDefault(c =>
						c.PlatformHandler?.VirtualView is View view && ReferenceEquals(view.BindingContext, items[2]));
					if (cell is null || cell.Hidden)
					{
						return false;
					}

					var frame = cell.ConvertRectToView(cell.Bounds, collectionView);
					var visibleBounds = collectionView.Bounds;
					return Math.Abs((double)(frame.Y + frame.Height / 2 -
						(visibleBounds.Y + visibleBounds.Height / 2))) <= 1;
				}

				await AssertEventually(() => controller.PositionBeforeBoundsChange == -1 &&
					carousel.Position == 2 &&
					ReferenceEquals(carousel.CurrentItem, items[2]) &&
					indicator.Position == 2 &&
					IsRequestedItemCentered(),
					message: "A property-driven selection was deferred after clamped bounds restoration had finished.");
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task ExplicitScrollToSupersedesPendingBoundsRestoration(bool loop)
		{
			SetupBuilder();

			var items = new[] { "First", "Second", "Third", "Fourth", "Fifth" };
			var indicator = new IndicatorView();
			var carousel = new CarouselView
			{
				Loop = loop,
				Position = 4,
				WidthRequest = 200,
				HeightRequest = 240,
				HorizontalOptions = LayoutOptions.Center,
				VerticalOptions = LayoutOptions.Center,
				ItemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Vertical) { SnapPointsType = SnapPointsType.None },
				PeekAreaInsets = new Thickness(0, 20, 0, 20),
				ItemsSource = items,
				IndicatorView = indicator,
				ItemTemplate = new DataTemplate(() => new Label())
			};

			await CreateHandlerAndAddToWindow<CarouselViewHandler2>(carousel, async handler =>
			{
				var controller = Assert.IsType<CarouselViewController2>(handler.Controller);
				var collectionView = controller.CollectionView;
				await AssertEventually(() => controller.InitialPositionSet && ReferenceEquals(carousel.CurrentItem, items[4]));

				controller.UpdateResizeState();
				var bounds = collectionView.Bounds;
				carousel.HeightRequest = 300;
				collectionView.Bounds = new CGRect(bounds.X, bounds.Y, bounds.Width, 300);
				controller.UpdateResizeState();
				Assert.Equal(4, controller.PositionBeforeBoundsChange);

				carousel.ScrollTo(2, position: ScrollToPosition.Center, animate: false);
				Assert.Equal(-1, controller.PositionBeforeBoundsChange);
				collectionView.LayoutIfNeeded();

				using var targetIndexPath = controller.GetScrollToIndexPath(2);
				await AssertEventually(() => carousel.Position == 2 &&
					ReferenceEquals(carousel.CurrentItem, items[2]) &&
					indicator.Position == 2 &&
					Array.Exists(collectionView.IndexPathsForVisibleItems, path => path.Equals(targetIndexPath)),
					message: "The explicit ScrollTo target did not replace the saved resize position.");
			});
		}

		[Theory]
		[InlineData(ScrollToPosition.MakeVisible, false, false, ItemsLayoutOrientation.Vertical, true)]
		[InlineData(ScrollToPosition.Center, false, false, ItemsLayoutOrientation.Vertical, true)]
		[InlineData(ScrollToPosition.Start, false, false, ItemsLayoutOrientation.Vertical, true)]
		[InlineData(ScrollToPosition.End, false, false, ItemsLayoutOrientation.Vertical, true)]
		[InlineData(ScrollToPosition.Center, true, false, ItemsLayoutOrientation.Vertical, true)]
		[InlineData(ScrollToPosition.Center, true, true, ItemsLayoutOrientation.Vertical, true)]
		[InlineData(ScrollToPosition.Center, true, true, ItemsLayoutOrientation.Horizontal, true)]
		[InlineData(ScrollToPosition.Center, true, true, ItemsLayoutOrientation.Horizontal, true, true)]
		[InlineData(ScrollToPosition.Center, true, false, ItemsLayoutOrientation.Horizontal, true)]
		[InlineData(ScrollToPosition.Center, false, false, ItemsLayoutOrientation.Horizontal, true)]
		[InlineData(ScrollToPosition.MakeVisible, true, false, ItemsLayoutOrientation.Horizontal, true)]
		[InlineData(ScrollToPosition.MakeVisible, true, false, ItemsLayoutOrientation.Horizontal, true, true)]
		[InlineData(ScrollToPosition.Center, true, false, ItemsLayoutOrientation.Horizontal, false)]
		[InlineData(ScrollToPosition.Center, true, false, ItemsLayoutOrientation.Horizontal, false, true)]
		[InlineData(ScrollToPosition.Center, false, false, ItemsLayoutOrientation.Horizontal, true, true)]
		[InlineData(ScrollToPosition.Center, false, false, ItemsLayoutOrientation.Horizontal, false, true)]
		public async Task ScrollToSettledPageSupersedesPendingPosition(
			ScrollToPosition alignment, bool replaceSource, bool scrollDuringReset, ItemsLayoutOrientation orientation, bool animate, bool loop = false)
		{
			if (!OperatingSystem.IsIOSVersionAtLeast(26))
			{
				return;
			}

			SetupCarouselViewHandler2();
			var items = new[] { "First", "Second", "Third", "Fourth", "Fifth" };
			var replacement = new[] { "New First", "New Second", "New Third", "New Fourth", "New Fifth" };
			var indicator = new IndicatorView();
			var carousel = new CarouselView
			{
				Loop = loop,
				WidthRequest = 200,
				HeightRequest = 300,
				HorizontalOptions = LayoutOptions.Center,
				VerticalOptions = LayoutOptions.Center,
				ItemsSource = items,
				IndicatorView = indicator,
				ItemsLayout = new LinearItemsLayout(orientation) { SnapPointsType = SnapPointsType.None },
				PeekAreaInsets = Thickness.Zero,
				ItemTemplate = new DataTemplate(() => new Label())
			};

			await CreateHandlerAndAddToWindow<CarouselViewHandler2>(carousel, async handler =>
			{
				var controller = Assert.IsType<CarouselViewController2>(handler.Controller);
				await WaitForInitialPosition(controller);
				var collectionView = controller.CollectionView;
				Assert.NotNull(collectionView.CellForItem(controller.GetScrollToIndexPath(0)));
				if (orientation == ItemsLayoutOrientation.Horizontal)
				{
					Assert.True(controller.UsesOrthogonalSectionScrolling);
					AssertFirstPageCentered();
				}
				var settledOffset = collectionView.ContentOffset;
				Assert.Same(items[0], carousel.CurrentItem);

				bool redirected = false;
				if (replaceSource)
				{
					carousel.CurrentItemChanged += (_, e) =>
					{
						if (e.CurrentItem is null)
						{
							carousel.Position = 3;
							if (scrollDuringReset)
							{
								Assert.Equal(3, carousel.Position);
								redirected = true;
								carousel.ScrollTo(0, position: alignment, animate: animate);
							}
						}
					};
					carousel.ItemsSource = replacement;
					if (scrollDuringReset)
					{
						Assert.True(redirected);
						Assert.False(controller.HasPendingAnimatedScrollTo);
					}

					collectionView.LayoutIfNeeded();
					var cell = Assert.IsAssignableFrom<TemplatedCell2>(collectionView.CellForItem(controller.GetScrollToIndexPath(0)));
					Assert.Same(replacement[0], Assert.IsAssignableFrom<View>(cell.PlatformHandler?.VirtualView).BindingContext);
					if (!scrollDuringReset)
					{
						Assert.Null(carousel.CurrentItem);
					}
				}
				else
				{
					carousel.Position = 3;
					Assert.Same(items[0], carousel.CurrentItem);
				}

				if (!scrollDuringReset)
				{
					Assert.Equal(3, indicator.Position);
				}

				Assert.Equal(settledOffset, collectionView.ContentOffset);
				var expectedItems = replaceSource ? replacement : items;

				if (!scrollDuringReset)
				{
					if (orientation == ItemsLayoutOrientation.Horizontal)
					{
						Assert.Equal(3, carousel.Position);
						Assert.False(controller.HasPendingAnimatedScrollTo);
						AssertFirstPageCentered();
					}

					if (alignment == ScrollToPosition.MakeVisible)
					{
						carousel.ScrollTo(0);
					}
					else
					{
						carousel.ScrollTo(0, position: alignment, animate: animate);
					}
				}

				Assert.False(controller.HasPendingAnimatedScrollTo);
				Assert.Equal(0, carousel.Position);
				Assert.Equal(0, indicator.Position);
				Assert.Same(expectedItems[0], carousel.CurrentItem);
				Assert.Equal(settledOffset, collectionView.ContentOffset);
				if (orientation == ItemsLayoutOrientation.Horizontal)
				{
					AssertFirstPageCentered();
				}

				if (orientation == ItemsLayoutOrientation.Horizontal && !scrollDuringReset)
				{
					carousel.Position = 2;
					await AssertEventually(() => carousel.Position == 2 && indicator.Position == 2 &&
						ReferenceEquals(carousel.CurrentItem, expectedItems[2]));
					return;
				}

				carousel.ScrollTo(2, position: alignment, animate: true);

				Assert.True(controller.HasPendingAnimatedScrollTo);
				Assert.Same(expectedItems[0], carousel.CurrentItem);
				await AssertEventually(() => !controller.HasPendingAnimatedScrollTo &&
					carousel.Position == 2 && indicator.Position == 2 && ReferenceEquals(carousel.CurrentItem, expectedItems[2]));

				void AssertFirstPageCentered()
				{
					var cell = Assert.IsAssignableFrom<UICollectionViewCell>(collectionView.CellForItem(controller.GetScrollToIndexPath(0)));
					Assert.InRange(Math.Abs((double)(cell.ConvertRectToView(cell.Bounds, collectionView).GetMidX() -
						collectionView.Bounds.GetMidX())), 0, 1);
				}
			});
		}

		[Fact]
		public async Task CurrentItemConfirmsPendingSourceReplacementPosition()
		{
			if (!OperatingSystem.IsIOSVersionAtLeast(26))
			{
				return;
			}

			SetupCarouselViewHandler2();
			var items = new[] { "First", "Second", "Third", "Fourth", "Fifth" };
			var replacement = new[] { "New First", "New Second", "New Third", "New Fourth", "New Fifth" };
			var carousel = new CarouselView
			{
				Loop = false,
				WidthRequest = 200,
				HeightRequest = 300,
				HorizontalOptions = LayoutOptions.Center,
				VerticalOptions = LayoutOptions.Center,
				ItemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Horizontal) { SnapPointsType = SnapPointsType.None },
				IsScrollAnimated = false,
				ItemsSource = items,
				ItemTemplate = new DataTemplate(() => new Label())
			};

			await CreateHandlerAndAddToWindow<CarouselViewHandler2>(carousel, async handler =>
			{
				var controller = Assert.IsType<CarouselViewController2>(handler.Controller);
				await WaitForInitialPosition(controller);
				var collectionView = controller.CollectionView;
				Assert.True(controller.UsesOrthogonalSectionScrolling);
				Assert.True(IsCentered(0));
				Assert.Same(items[0], carousel.CurrentItem);
				carousel.CurrentItemChanged += (_, e) =>
				{
					if (e.CurrentItem is null)
						carousel.Position = 3;
				};

				carousel.ItemsSource = replacement;
				Assert.Null(carousel.CurrentItem);
				Assert.Equal(3, carousel.Position);
				Assert.True(IsCentered(0));
				carousel.CurrentItem = replacement[3];

				await AssertEventually(() => carousel.Position == 3 &&
					ReferenceEquals(carousel.CurrentItem, replacement[3]) && IsCentered(3));

				bool IsCentered(int position) =>
					collectionView.CellForItem(controller.GetScrollToIndexPath(position)) is { Hidden: false } cell &&
					cell.Bounds.Width > 0 &&
					Math.Abs((double)(cell.ConvertRectToView(cell.Bounds, collectionView).GetMidX() -
						collectionView.Bounds.GetMidX())) <= 1;
			});
		}

		[Fact]
		public async Task AnimatedScrollToStartMovesCenteredPageWithVerticalPeek()
		{
			if (!OperatingSystem.IsIOSVersionAtLeast(26))
			{
				return;
			}

			SetupCarouselViewHandler2();
			var items = new[] { "First", "Second", "Third", "Fourth", "Fifth" };
			const int target = 2;
			var carousel = new CarouselView
			{
				Loop = false,
				Position = target,
				WidthRequest = 200,
				HeightRequest = 300,
				HorizontalOptions = LayoutOptions.Center,
				VerticalOptions = LayoutOptions.Center,
				ItemsSource = items,
				ItemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Vertical) { SnapPointsType = SnapPointsType.None },
				PeekAreaInsets = new Thickness(0, 20, 0, 20),
				ItemTemplate = new DataTemplate(() => new Label())
			};

			await CreateHandlerAndAddToWindow<CarouselViewHandler2>(carousel, async handler =>
			{
				var controller = Assert.IsType<CarouselViewController2>(handler.Controller);
				await WaitForInitialPosition(controller);
				var collectionView = controller.CollectionView;
				using var targetPath = controller.GetScrollToIndexPath(target);
				Assert.Same(items[target], carousel.CurrentItem);
				var cell = Assert.IsAssignableFrom<UICollectionViewCell>(collectionView.CellForItem(targetPath));
				var frame = cell.ConvertRectToView(cell.Bounds, collectionView);
				Assert.InRange(Math.Abs((double)(frame.GetMidY() - collectionView.Bounds.GetMidY())), 0, 1);
				var centeredOffset = collectionView.ContentOffset.Y;
				Assert.True(TopDelta(frame) > 1, "The centered page must not already be aligned to Start.");

				carousel.Position = 4;
				Assert.Same(items[target], carousel.CurrentItem);
				Assert.Equal(centeredOffset, collectionView.ContentOffset.Y);
				carousel.ScrollTo(target, position: ScrollToPosition.Start, animate: true);

				Assert.True(controller.HasPendingAnimatedScrollTo);
				Assert.Equal(4, carousel.Position);
				await AssertEventually(() => Math.Abs((double)(collectionView.ContentOffset.Y - centeredOffset)) > 1 &&
					collectionView.CellForItem(targetPath) is { Hidden: false } targetCell &&
					Math.Abs(TopDelta(targetCell.ConvertRectToView(targetCell.Bounds, collectionView))) <= 1,
					message: "The animated scroll did not move the centered item to Start.");

				double TopDelta(CGRect cellFrame) =>
					(double)(cellFrame.GetMinY() - collectionView.Bounds.GetMinY() - collectionView.AdjustedContentInset.Top);
			});
		}

#if MACCATALYST
		[Fact]
		public async Task VerticalBoundsRestorationRearmsNativeScrollRestoreForSelectedItem()
		{
			SetupBuilder();

			var items = new[] { "First", "Second", "Third", "Fourth", "Fifth" };
			var indicator = new IndicatorView();
			var carousel = new CarouselView
			{
				Loop = false,
				Position = 0,
				WidthRequest = 300,
				HeightRequest = 300,
				ItemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Vertical)
				{
					SnapPointsType = SnapPointsType.MandatorySingle,
					SnapPointsAlignment = SnapPointsAlignment.Center
				},
				ItemsSource = items,
				IndicatorView = indicator,
				IsScrollAnimated = false,
				ItemTemplate = new DataTemplate(() => new Label())
			};

			await CreateHandlerAndAddToWindow<CarouselViewHandler2>(carousel, async handler =>
			{
				var controller = Assert.IsType<CarouselViewController2>(handler.Controller);
				var collectionView = Assert.IsAssignableFrom<Microsoft.Maui.Controls.Handlers.Items.MauiCollectionView>(controller.CollectionView);
				var trackingField = typeof(Microsoft.Maui.Controls.Handlers.Items.MauiCollectionView).GetField("_isTrackingScrollRestore", BindingFlags.Instance | BindingFlags.NonPublic);
				var pendingItemField = typeof(Microsoft.Maui.Controls.Handlers.Items.MauiCollectionView).GetField("_pendingScrollRestoreItem", BindingFlags.Instance | BindingFlags.NonPublic);
				Assert.NotNull(trackingField);
				Assert.NotNull(pendingItemField);

				// Store plain item numbers: small NSIndexPath values can share a managed wrapper that
				// MauiCollectionView disposes when it runs a queued restore.
				var firstItem = (int)controller.GetScrollToIndexPath(0).Item;
				var selectedItem = (int)controller.GetScrollToIndexPath(2).Item;
				await AssertEventually(() => controller.InitialPositionSet && carousel.CurrentItem is "First" &&
					(bool)trackingField.GetValue(collectionView) &&
					(int)pendingItemField.GetValue(collectionView) == firstItem,
					message: "The initial position did not arm the native scroll restore for the first item.");

				var delegator = Assert.IsAssignableFrom<CarouselViewDelegator2>(collectionView.Delegate);
				delegator.DraggingStarted(collectionView);
				collectionView.ScrollToItem(Foundation.NSIndexPath.FromItemSection(selectedItem, 0), UICollectionViewScrollPosition.CenteredVertically, false);
				delegator.DraggingEnded(collectionView, false);
				collectionView.LayoutIfNeeded();

				await AssertEventually(() => carousel.Position == 2 && carousel.CurrentItem is "Third" && indicator.Position == 2,
					message: "The simulated swipe did not select the third item.");
				// Mac Catalyst's synchronous mapper may already have rearmed item 2. Establish the stale
				// item-0 target only after selection synchronization so the resize correction is exercised.
				collectionView.SetPendingScrollRestore(0, firstItem, UICollectionViewScrollPosition.CenteredVertically);
				Assert.True((bool)trackingField.GetValue(collectionView));
				Assert.Equal(firstItem, (int)pendingItemField.GetValue(collectionView));

				int positionChanges = 0;
				carousel.PositionChanged += (_, _) => positionChanges++;

				controller.UpdateResizeState();
				carousel.HeightRequest = 260;
				var bounds = collectionView.Bounds;
				collectionView.Bounds = new CGRect(bounds.X, bounds.Y, bounds.Width, 260);
				controller.UpdateResizeState();
				Assert.True(controller.IsRotatingOrResizing());
				Assert.Equal(2, controller.PositionBeforeBoundsChange);

				collectionView.SetNeedsLayout();
				collectionView.LayoutIfNeeded();
				controller.ViewDidLayoutSubviews();

				bool IsSelectedItemVisible()
				{
					// Locate the cell by its bound item: the runtime can hand back an already-disposed
					// wrapper for this NSIndexPath after MauiCollectionView's queued restore disposes it.
					var cell = collectionView.VisibleCells.OfType<TemplatedCell2>().FirstOrDefault(c =>
						c.PlatformHandler?.VirtualView is View view && Equals(view.BindingContext, "Third"));
					if (cell is null || cell.Hidden)
					{
						return false;
					}

					var frame = cell.ConvertRectToView(cell.Bounds, collectionView);
					var visibleBounds = collectionView.Bounds;
					var centerY = frame.Y + frame.Height / 2;
					return Math.Abs((double)(centerY - (visibleBounds.Y + visibleBounds.Height / 2))) <= 1;
				}

				bool IsSettled() => collectionView.Bounds.Height == 260 &&
					!controller.IsRotatingOrResizing() &&
					carousel.Position == 2 &&
					carousel.CurrentItem is "Third" &&
					indicator.Position == 2 &&
					IsSelectedItemVisible();

				await AssertEventually(IsSettled, message: "The selected item was not restored after shrinking the vertical carousel.");

				// Let queued native restore callbacks run; a stale item-0 target would roll the carousel back here.
				await Task.Delay(500);
				collectionView.LayoutIfNeeded();
				await AssertEventually(IsSettled, message: "A queued native restore rolled the vertical carousel back to an older target.");

				Assert.Equal(selectedItem, (int)pendingItemField.GetValue(collectionView));
				Assert.Equal(0, positionChanges);
			});
		}
#endif

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task AttachedItemsSourceReplacementClearsPendingBoundsRestoration(bool loop)
		{
			SetupBuilder();

			var items = new[] { "First", "Second", "Third", "Fourth", "Fifth" };
			var indicator = new IndicatorView();
			var carousel = new CarouselView
			{
				Loop = loop,
				Position = 4,
				WidthRequest = 300,
				HeightRequest = 200,
				ItemsSource = items,
				IndicatorView = indicator,
				IsScrollAnimated = false,
				ItemTemplate = new DataTemplate(() => new Label())
			};

			await CreateHandlerAndAddToWindow<CarouselViewHandler2>(carousel, async handler =>
			{
				var controller = Assert.IsType<CarouselViewController2>(handler.Controller);
				var collectionView = controller.CollectionView;
				await AssertEventually(() => controller.InitialPositionSet && ReferenceEquals(carousel.CurrentItem, items[4]));

				controller.UpdateResizeState();
				var bounds = collectionView.Bounds;
				var resizedWidth = bounds.Width - 40;
				carousel.WidthRequest = (double)resizedWidth;
				collectionView.Bounds = new CGRect(bounds.X, bounds.Y, resizedWidth, bounds.Height);
				controller.UpdateResizeState();
				Assert.True(controller.IsRotatingOrResizing());
				Assert.Equal(4, controller.PositionBeforeBoundsChange);

				// Replace the source while still attached, before layout consumes the saved target.
				var replacement = new ObservableCollection<string> { "New First", "New Second", "New Third" };
				carousel.ItemsSource = replacement;

				Assert.Null(carousel.CurrentItem);
				Assert.Equal(-1, controller.PositionBeforeBoundsChange);
				Assert.False(controller.IsRotatingOrResizing());
				Assert.False(controller.ShouldIgnorePositionUpdateAfterBoundsChange(0, true));

				collectionView.LayoutIfNeeded();
				controller.ViewDidLayoutSubviews();

				var pendingScroll = typeof(CarouselViewController2).GetField("_gotoPosition", BindingFlags.Instance | BindingFlags.NonPublic);
				Assert.NotNull(pendingScroll);

				// The distinct items ensure the leading loop placeholder cannot satisfy the first-item assertion.
				// Match by binding context instead of holding NSIndexPath wrappers, which a queued restore can dispose.
				bool IsItemCentered(string item) => collectionView.VisibleCells.OfType<TemplatedCell2>().Any(cell =>
				{
					if (cell.Hidden || cell.PlatformHandler?.VirtualView is not View view || !Equals(view.BindingContext, item))
					{
						return false;
					}

					var frame = cell.ConvertRectToView(cell.Bounds, collectionView);
					var visibleBounds = collectionView.Bounds;
					var centerX = frame.X + frame.Width / 2;
					return Math.Abs((double)(centerX - (visibleBounds.X + visibleBounds.Width / 2))) <= 1;
				});

				await AssertEventually(() => carousel.Position == 0 &&
					carousel.CurrentItem is "New First" &&
					indicator.Position == 0 &&
					(int)pendingScroll.GetValue(controller) == -1,
					message: "The replacement source's first item was not synchronized after clearing the saved resize target.");
				await AssertEventually(() => IsItemCentered("New First"),
					message: "The replacement source's first item was selected but not centered.");
				Assert.Equal(-1, controller.PositionBeforeBoundsChange);

				carousel.Position = 2;
				await AssertEventually(() => carousel.Position == 2 &&
					carousel.CurrentItem is "New Third" &&
					indicator.Position == 2,
					message: "A subsequent selection was blocked after replacing the source during resize restoration.");
				await AssertEventually(() => IsItemCentered("New Third"),
					message: "The subsequent item was selected but not centered after replacing the source.");
			});
		}

		[Theory]
		[InlineData(false, "Tracking")]
		[InlineData(false, "Dragging")]
		[InlineData(false, "Decelerating")]
		[InlineData(true, "Tracking")]
		[InlineData(true, "Dragging")]
		[InlineData(true, "Decelerating")]
		public async Task ResizeDuringOrthogonalScrollCancelsPositionRestoration(bool loop, string interactionState)
		{
			SetupBuilder();

			var items = new[] { "First", "Second", "Third" };
			var carousel = new CarouselView
			{
				Loop = loop,
				Position = 1,
				WidthRequest = 300,
				HeightRequest = 200,
				ItemsSource = items,
				ItemTemplate = new DataTemplate(() => new Label())
			};

			await CreateHandlerAndAddToWindow<CarouselViewHandler2>(carousel, async handler =>
			{
				var controller = Assert.IsType<CarouselViewController2>(handler.Controller);
				var collectionView = controller.CollectionView;
				await AssertEventually(() => controller.InitialPositionSet && carousel.CurrentItem is "Second");

				using var container = new UIView();
				using var scroller = new InteractingCarouselScrollView();
				container.AddSubview(scroller);
				collectionView.AddSubview(container);

				try
				{
					void BeginResize()
					{
						scroller.InteractionState = null;
						controller.UpdateResizeState();
						var bounds = collectionView.Bounds;
						collectionView.Bounds = new CGRect(bounds.X, bounds.Y, bounds.Width - 10, bounds.Height);
						controller.UpdateResizeState();
						Assert.Equal(1, controller.PositionBeforeBoundsChange);
						Assert.True(controller.IsRotatingOrResizing());
						scroller.InteractionState = interactionState;
						Assert.False(collectionView.Tracking || collectionView.Dragging || collectionView.Decelerating);
					}

					BeginResize();
					Assert.False(controller.IsRotatingOrResizing());
					Assert.Equal(-1, controller.PositionBeforeBoundsChange);

					BeginResize();
					Assert.False(controller.ShouldIgnorePositionUpdateAfterBoundsChange(2, false));
					Assert.Equal(-1, controller.PositionBeforeBoundsChange);

					BeginResize();
					controller.ViewDidLayoutSubviews();
					Assert.Equal(-1, controller.PositionBeforeBoundsChange);

					// Cancellation must survive finger-up/deceleration ending, not just bypass one callback.
					scroller.InteractionState = null;
					Assert.False(controller.ShouldIgnorePositionUpdateAfterBoundsChange(2, false));
					controller.SetPosition(2);
					Assert.Equal(2, carousel.Position);
					Assert.Equal("Third", carousel.CurrentItem);
				}
				finally
				{
					container.RemoveFromSuperview();
				}
			});
		}

		[Fact]
		public async Task ScrollingItemContentDoesNotCancelPositionRestoration()
		{
			SetupBuilder();

			var carousel = new CarouselView
			{
				Loop = false,
				WidthRequest = 300,
				HeightRequest = 200,
				ItemsSource = new[] { "First", "Second" },
				ItemTemplate = new DataTemplate(() => new Label())
			};

			await CreateHandlerAndAddToWindow<CarouselViewHandler2>(carousel, async handler =>
			{
				var controller = Assert.IsType<CarouselViewController2>(handler.Controller);
				var collectionView = controller.CollectionView;
				using var indexPath = Foundation.NSIndexPath.FromItemSection(0, 0);
				await AssertEventually(() => controller.InitialPositionSet && collectionView.CellForItem(indexPath) is not null);
				var cell = collectionView.CellForItem(indexPath);
				using var scroller = new InteractingCarouselScrollView { InteractionState = "Dragging" };
				cell.ContentView.AddSubview(scroller);

				try
				{
					controller.UpdateResizeState();
					var bounds = collectionView.Bounds;
					collectionView.Bounds = new CGRect(bounds.X, bounds.Y, bounds.Width - 10, bounds.Height);
					controller.UpdateResizeState();

					Assert.True(controller.IsRotatingOrResizing());
					Assert.True(controller.ShouldIgnorePositionUpdateAfterBoundsChange(1, false));
					Assert.Equal(0, controller.PositionBeforeBoundsChange);
				}
				finally
				{
					scroller.RemoveFromSuperview();
				}
			});
		}

		sealed class InteractingCarouselScrollView : UIScrollView
		{
			public string InteractionState { get; set; }
			public override bool Tracking => InteractionState == "Tracking";
			public override bool Dragging => InteractionState == "Dragging";
			public override bool Decelerating => InteractionState == "Decelerating";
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

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(true, true)]
		public async Task ReattachPreservesCurrentItemRedirectFromSourceReset(bool fromNullCurrentItem, bool editPositionWhileDetached)
		{
			Assert.SkipWhen(fromNullCurrentItem && !OperatingSystem.IsIOSVersionAtLeast(26),
				"The null callback scenario depends on the iOS 26 Position debounce.");

			SetupBuilder();
			var items = new[] { "First", "Second", "Third", "Fourth", "Fifth" };
			var replacement = new[] { "New First", "New Second", "New Third", "New Fourth", "New Fifth" };
			var carousel = new CarouselView
			{
				Loop = false,
				Position = 4,
				WidthRequest = 300,
				HeightRequest = 200,
				ItemsSource = items,
				IsScrollAnimated = true,
				ItemTemplate = new DataTemplate(() => new Label())
			};

			await CreateHandlerAndAddToWindow<CarouselViewHandler2>(carousel, async handler =>
			{
				var controller = Assert.IsType<CarouselViewController2>(handler.Controller);
				await AssertEventually(() => controller.InitialPositionSet && carousel.Position == 4 &&
					ReferenceEquals(carousel.CurrentItem, items[4]));

				bool redirected = false;
				if (fromNullCurrentItem)
				{
					carousel.CurrentItemChanged += (_, e) =>
					{
						if (!redirected && e.CurrentItem is null)
						{
							redirected = true;
							carousel.Position = 1;
							carousel.CurrentItem = replacement[3];
						}
					};
				}
				else
				{
					carousel.PositionChanged += (_, e) =>
					{
						if (!redirected && e.CurrentPosition == 0 && carousel.CurrentItem is null)
						{
							redirected = true;
							carousel.CurrentItem = replacement[3];
						}
					};
				}

				carousel.ItemsSource = replacement;
				Assert.True(redirected);
				Assert.Equal(fromNullCurrentItem ? 1 : 0, carousel.Position);
				Assert.Same(replacement[3], carousel.CurrentItem);

				var platformView = handler.PlatformView;
				var parent = platformView.Superview;
				Assert.NotNull(parent);
				platformView.RemoveFromSuperview();
				Assert.False(controller.InitialPositionSet);
				var expectedPosition = editPositionWhileDetached ? 2 : 3;
				if (editPositionWhileDetached)
				{
					carousel.Position = expectedPosition;
				}

				parent.AddSubview(platformView);

				await AssertEventually(() => controller.InitialPositionSet &&
					carousel.Position == expectedPosition && ReferenceEquals(carousel.CurrentItem, replacement[expectedPosition]));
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
		[Fact(DisplayName = "Animated ScrollTo Reports Pages The User Scrolls To")]
		public async Task AnimatedScrollToReportsPagesTheUserScrollsTo()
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
				Loop = false,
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

				carouselView.ScrollTo(3);

				controller.UserIsScrolling = true;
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