using System;
using System.Collections;
using System.Collections.ObjectModel;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Handlers.Items;
using Microsoft.Maui.Controls.Platform;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Platform;
using Xunit;
using static Microsoft.Maui.DeviceTests.AssertHelpers;
using WFrameworkElement = Microsoft.UI.Xaml.FrameworkElement;
using WColor = Windows.UI.Color;
using WPoint = Windows.Foundation.Point;
using WRenderTargetBitmap = Microsoft.UI.Xaml.Media.Imaging.RenderTargetBitmap;
using WScrollViewer = Microsoft.UI.Xaml.Controls.ScrollViewer;
using WSize = Windows.Foundation.Size;
using WSnapPointsAlignment = Microsoft.UI.Xaml.Controls.Primitives.SnapPointsAlignment;
using WSnapPointsType = Microsoft.UI.Xaml.Controls.SnapPointsType;
using WUIElement = Microsoft.UI.Xaml.UIElement;

namespace Microsoft.Maui.DeviceTests
{
	public partial class CarouselViewTests
	{
		[Theory]
		[InlineData(0)]
		[InlineData(1)]
		[InlineData(2)]
		public async Task TemplatedSourcesCrossWinRTBoundary(int sourceKind)
		{
			SetupBuilder();
			var items = new ObservableCollection<string> { "First", "Second" };
			IEnumerable source = sourceKind switch
			{
				0 => items,
				1 => new[] { "First", "Second" },
				_ => items.Where(static _ => true)
			};
			var carousel = new CarouselView
			{
				ItemsSource = source,
				Loop = false,
				WidthRequest = 320,
				HeightRequest = 240,
				ItemTemplate = new DataTemplate(() =>
				{
					var label = new Label();
					label.SetBinding(Label.TextProperty, static (string item) => item);
					return label;
				})
			};

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carousel, async handler =>
			{
				await AssertEventually(() => handler.PlatformView.GetChildren<UI.Xaml.Controls.TextBlock>()
					.Any(block => block.Text == "First"));
				if (sourceKind == 0)
				{
					items[0] = "Replaced";
					await AssertEventually(() => handler.PlatformView.GetChildren<UI.Xaml.Controls.TextBlock>()
						.Any(block => block.Text == "Replaced"));
				}
			});
		}

		[Theory]
		[InlineData(ItemsLayoutOrientation.Horizontal)]
		[InlineData(ItemsLayoutOrientation.Vertical)]
		public async Task LoopingCarouselUsesDefaultSizeForUnrealizedItems(ItemsLayoutOrientation orientation)
		{
			SetupBuilder();
			var carouselView = CreateCarouselView(CreateItems(), SnapPointsType.Mandatory, loop: true, orientation: orientation);
			var horizontal = orientation == ItemsLayoutOrientation.Horizontal;
			var expected = horizontal ? 88 : 32;
			var availableSize = horizontal ? new WSize(double.PositiveInfinity, 100) : new WSize(100, double.PositiveInfinity);

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carouselView, async handler =>
			{
				var list = handler.PlatformView;
				await AssertEventually(() => list.GetChildren<ItemContentControl>().Any(item =>
					item.Content is not null && item.DesiredSize.Width > 0 && item.DesiredSize.Height > 0 &&
					Math.Abs((horizontal ? item.DesiredSize.Width : item.DesiredSize.Height) - expected) > 1));

				var placeholder = new ItemContentControl();
				list.Header = placeholder;
				try
				{
					await AssertEventually(() => placeholder.IsLoaded);
					Assert.Null(placeholder.Content);
					placeholder.InvalidateMeasure();
					placeholder.Measure(availableSize);
					var size = horizontal ? placeholder.DesiredSize.Width : placeholder.DesiredSize.Height;
					Assert.InRange(size, expected - 1, expected + 1);
				}
				finally
				{
					list.Header = null;
				}
			});
		}

		[Theory]
		[InlineData(SnapPointsType.Mandatory)]
		[InlineData(SnapPointsType.MandatorySingle)]
		public async Task NativeScrollUpdatesSelectionWithoutProgrammaticFeedbackAndSettlesCentered(SnapPointsType snapPointsType)
		{
			SetupBuilder();
			var items = CreateItems();
			var carouselView = CreateCarouselView(items, snapPointsType, loop: false);

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carouselView, async handler =>
			{
				var scrollViewer = handler.PlatformView.GetChildren<WScrollViewer>().Single();
				var initialPhysicalPosition = await WaitForInitialPositionAsync(handler, scrollViewer);

				// WinUI can satisfy ChangeView from its own snap points before the handler's
				// terminal correction runs. Disable only the native snap coercion here so this
				// test specifically exercises CarouselViewHandler's ViewChanged settle path.
				carouselView.ItemsLayout.SnapPointsAlignment = SnapPointsAlignment.Start;
				scrollViewer.HorizontalSnapPointsType = WSnapPointsType.None;

				var (targetOffset, itemWidth) = await PrimeNativeScrollAsync(handler, scrollViewer, initialPhysicalPosition);
				Assert.Equal(0, carouselView.Position);

				carouselView.ItemsLayout.SnapPointsAlignment = SnapPointsAlignment.Center;
				scrollViewer.HorizontalSnapPointsType = WSnapPointsType.None;

				int currentItemChanges = 0;
				int positionChanges = 0;
				int scrollToRequests = 0;
				carouselView.CurrentItemChanged += (_, _) => currentItemChanges++;
				carouselView.PositionChanged += (_, _) => positionChanges++;
				carouselView.ScrollToRequested += (_, _) => scrollToRequests++;

				targetOffset += itemWidth * 0.5 + 1;
				await ChangeViewAndWaitForSettleAsync(scrollViewer, targetOffset);

				Assert.True(
					carouselView.Position == 1,
					GetScrollState(handler, scrollViewer, targetOffset, positionChanges, currentItemChanges, scrollToRequests));
				Assert.Same(items[1], carouselView.CurrentItem);
				Assert.Equal(1, positionChanges);
				Assert.Equal(1, currentItemChanges);
				Assert.Equal(0, scrollToRequests);
				Assert.InRange(GetHorizontalCenterError(handler, scrollViewer, initialPhysicalPosition + 1), 0, 1);

				carouselView.ItemsLayout.SnapPointsAlignment = SnapPointsAlignment.Start;
				scrollViewer.HorizontalSnapPointsType = WSnapPointsType.None;
				targetOffset = scrollViewer.HorizontalOffset - itemWidth * 0.75;
				await ChangeViewAndWaitForSettleAsync(scrollViewer, targetOffset);

				carouselView.ItemsLayout.SnapPointsAlignment = SnapPointsAlignment.Center;
				scrollViewer.HorizontalSnapPointsType = WSnapPointsType.None;
				targetOffset -= 1;
				await ChangeViewAndWaitForSettleAsync(scrollViewer, targetOffset);

				Assert.True(
					carouselView.Position == 0,
					GetScrollState(handler, scrollViewer, targetOffset, positionChanges, currentItemChanges, scrollToRequests));
				Assert.Same(items[0], carouselView.CurrentItem);
				Assert.Equal(2, positionChanges);
				Assert.Equal(2, currentItemChanges);
				Assert.Equal(0, scrollToRequests);
				Assert.InRange(GetHorizontalCenterError(handler, scrollViewer, initialPhysicalPosition), 0, 1);
			});
		}

		[Fact]
		public async Task NativeScrollCollectionMutationDoesNotRequestProgrammaticFeedback()
		{
			SetupBuilder();
			var items = new ObservableCollection<object>(CreateItems());
			var carouselView = CreateCarouselView(items, SnapPointsType.MandatorySingle, loop: false);
			carouselView.ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset;
			bool collectionMutated = false;
			carouselView.CurrentItemChanged += (_, args) =>
			{
				if (!collectionMutated && ReferenceEquals(args.CurrentItem, items[1]))
				{
					collectionMutated = true;
					items.Add(new object());
				}
			};

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carouselView, async handler =>
			{
				var scrollViewer = handler.PlatformView.GetChildren<WScrollViewer>().Single();
				await WaitForInitialPositionAsync(handler, scrollViewer);
				int scrollToRequests = 0;
				carouselView.ScrollToRequested += (_, _) => scrollToRequests++;

				handler.SetPositionFromScroll(1);
				await DrainDispatcherQueueAsync(scrollViewer);

				Assert.True(collectionMutated);
				Assert.Equal(1, carouselView.Position);
				Assert.Same(items[1], carouselView.CurrentItem);
				Assert.Equal(0, scrollToRequests);
			});
		}

		[Fact]
		public async Task VerticalNativeScrollUpdatesSelectionWithoutProgrammaticFeedbackAndSettlesCentered()
		{
			SetupBuilder();
			var items = CreateItems();
			var carouselView = CreateCarouselView(
				items,
				SnapPointsType.MandatorySingle,
				loop: false,
				ItemsLayoutOrientation.Vertical);

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carouselView, async handler =>
			{
				var scrollViewer = handler.PlatformView.GetChildren<WScrollViewer>().Single();
				var initialPhysicalPosition = await WaitForInitialPositionAsync(handler, scrollViewer);

				carouselView.ItemsLayout.SnapPointsAlignment = SnapPointsAlignment.Start;
				scrollViewer.VerticalSnapPointsType = WSnapPointsType.None;
				var (targetOffset, itemHeight) = await PrimeNativeScrollAsync(handler, scrollViewer, initialPhysicalPosition);
				carouselView.ItemsLayout.SnapPointsAlignment = SnapPointsAlignment.Center;
				scrollViewer.VerticalSnapPointsType = WSnapPointsType.None;

				int positionChanges = 0;
				int scrollToRequests = 0;
				carouselView.PositionChanged += (_, _) => positionChanges++;
				carouselView.ScrollToRequested += (_, _) => scrollToRequests++;

				targetOffset += itemHeight * 0.5 + 1;
				await ChangeViewAndWaitForSettleAsync(scrollViewer, targetOffset, ItemsLayoutOrientation.Vertical);

				Assert.True(
					carouselView.Position == 1,
					GetScrollState(
						handler,
						scrollViewer,
						targetOffset,
						positionChanges,
						scrollToRequests: scrollToRequests));
				Assert.Same(items[1], carouselView.CurrentItem);
				Assert.Equal(1, positionChanges);
				Assert.Equal(0, scrollToRequests);
				Assert.InRange(
					GetCenterError(handler, scrollViewer, initialPhysicalPosition + 1, ItemsLayoutOrientation.Vertical),
					0,
					1);
			});
		}

		[Fact]
		public async Task DefaultNativeSnapUpdatesSelectionWithoutProgrammaticFeedback()
		{
			SetupBuilder();
			var items = CreateItems();
			var carouselView = CreateCarouselView(items, SnapPointsType.MandatorySingle, loop: false);

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carouselView, async handler =>
			{
				var scrollViewer = handler.PlatformView.GetChildren<WScrollViewer>().Single();
				var initialPhysicalPosition = await WaitForInitialPositionAsync(handler, scrollViewer);

				carouselView.ItemsLayout.SnapPointsAlignment = SnapPointsAlignment.Start;
				scrollViewer.HorizontalSnapPointsType = WSnapPointsType.None;
				var (targetOffset, itemWidth) = await PrimeNativeScrollAsync(handler, scrollViewer, initialPhysicalPosition);
				carouselView.ItemsLayout.SnapPointsAlignment = SnapPointsAlignment.Center;
				scrollViewer.HorizontalSnapPointsAlignment = WSnapPointsAlignment.Center;
				scrollViewer.HorizontalSnapPointsType = WSnapPointsType.MandatorySingle;

				int positionChanges = 0;
				int scrollToRequests = 0;
				carouselView.PositionChanged += (_, _) => positionChanges++;
				carouselView.ScrollToRequested += (_, _) => scrollToRequests++;

				await ChangeViewAndWaitForSettleAsync(
					scrollViewer,
					targetOffset + itemWidth,
					disableAnimation: false);

				Assert.True(
					carouselView.Position == 1,
					GetScrollState(
						handler,
						scrollViewer,
						targetOffset + itemWidth,
						positionChanges,
						scrollToRequests: scrollToRequests));
				Assert.Same(items[1], carouselView.CurrentItem);
				Assert.Equal(1, positionChanges);
				Assert.Equal(0, scrollToRequests);
				Assert.InRange(GetHorizontalCenterError(handler, scrollViewer, initialPhysicalPosition + 1), 0, 1);
				Assert.Equal(WSnapPointsType.MandatorySingle, scrollViewer.HorizontalSnapPointsType);
				Assert.Equal(WSnapPointsAlignment.Center, scrollViewer.HorizontalSnapPointsAlignment);
			});
		}

		[Fact]
		public async Task AnimatedPositionChangeAcrossSeveralItemsSettlesOnTarget()
		{
			SetupBuilder();
			string[] items = ["First Item", "Middle Item", "Last Item"];
			var carouselView = CreateCarouselView(items, SnapPointsType.MandatorySingle, loop: false);

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carouselView, async handler =>
			{
				var scrollViewer = handler.PlatformView.GetChildren<WScrollViewer>().Single();
				await WaitForInitialPositionAsync(handler, scrollViewer);

				// Stopping short depends on timing, so one round isn't enough to catch it.
				for (int i = 0; i < 10; i++)
				{
					foreach (var target in new[] { items.Length - 1, 0 })
					{
						await WaitForSettleAsync(scrollViewer, () => carouselView.Position = target);
						await WaitForCenteredPositionAsync(handler, scrollViewer, target);
						Assert.Equal(target, carouselView.Position);
						Assert.Equal(items[target], carouselView.CurrentItem);
					}
				}
			});
		}

		[Fact]
		public async Task LoopedPhysicalPositionMapsWithoutProgrammaticFeedback()
		{
			SetupBuilder();
			var items = CreateItems();
			var carouselView = CreateCarouselView(items, SnapPointsType.MandatorySingle, loop: true);

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carouselView, async handler =>
			{
				var scrollViewer = handler.PlatformView.GetChildren<WScrollViewer>().Single();
				await WaitForInitialPositionAsync(handler, scrollViewer);
				carouselView.Position = items.Length - 1;
				await WaitForCenteredPositionAsync(handler, scrollViewer, items.Length - 1);
				await DrainDispatcherQueueAsync(scrollViewer);
				Assert.Equal(items.Length - 1, carouselView.Position);

				int positionChanges = 0;
				int scrollToRequests = 0;
				carouselView.PositionChanged += (_, _) => positionChanges++;
				carouselView.ScrollToRequested += (_, _) => scrollToRequests++;

				handler.SetPositionFromScroll(items.Length);

				Assert.Equal(0, carouselView.Position);
				Assert.Same(items[0], carouselView.CurrentItem);
				Assert.Equal(1, positionChanges);
				Assert.Equal(0, scrollToRequests);
			});
		}

		[Theory]
		[InlineData(ItemsLayoutOrientation.Vertical)]
		[InlineData(ItemsLayoutOrientation.Horizontal)]
		public async Task LoopedCarouselWithPeekAreaInsetsShowsTrailingPeekWithoutOverflow(ItemsLayoutOrientation orientation)
		{
			SetupBuilder();
			bool vertical = orientation == ItemsLayoutOrientation.Vertical;
			Color[] itemColors = [Colors.Red, Colors.Blue, Colors.Lime, Colors.Yellow, Colors.Magenta];
			// Horizontal items must be at least WinUI's 88 DIP ListViewItem MinWidth to occupy exactly the snapped area.
			double length = vertical ? 100 : 200;

			// The looping facade's extent exceeds the size WinUI's ScrollViewer clip honors; without an
			// explicit viewport clip, items beyond the trailing peek area render outside the CarouselView.
			var carouselView = new CarouselView
			{
				HeightRequest = vertical ? length : 100,
				WidthRequest = vertical ? 100 : length,
				Loop = true,
				PeekAreaInsets = vertical ? new Thickness(0, 25) : new Thickness(25, 0),
				ItemsLayout = new LinearItemsLayout(orientation)
				{
					SnapPointsAlignment = SnapPointsAlignment.Center,
					SnapPointsType = SnapPointsType.MandatorySingle,
				},
				ItemTemplate = new DataTemplate(() =>
				{
					var grid = new Grid();
					grid.BindingContextChanged += (_, _) => grid.BackgroundColor = grid.BindingContext as Color;
					return grid;
				}),
				ItemsSource = itemColors,
			};

			var container = new Grid
			{
				BackgroundColor = Colors.White,
				HeightRequest = vertical ? length * 3 : 100,
				WidthRequest = vertical ? 100 : length * 3,
			};

			if (vertical)
			{
				container.RowDefinitions.Add(new RowDefinition(length));
				container.RowDefinitions.Add(new RowDefinition(GridLength.Star));
			}
			else
			{
				container.ColumnDefinitions.Add(new ColumnDefinition(length));
				container.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
			}

			container.Add(carouselView);

			await CreateHandlerAndAddToWindow<LayoutHandler>(container, async layoutHandler =>
			{
				// Initial layout already jumps into the middle of the looping extent.
				await AssertInitialItemAndTrailingPeekAsync(layoutHandler.PlatformView, carouselView, itemColors, vertical, length);
			});
		}

		static async Task AssertInitialItemAndTrailingPeekAsync(
			WFrameworkElement container,
			CarouselView carouselView,
			Color[] itemColors,
			bool vertical,
			double length)
		{
			var expectedCentered = itemColors[0].ToWindowsColor();
			var expectedTrailing = itemColors[1].ToWindowsColor();
			byte[] pixels = [];
			int width = 0, height = 0;

			// RenderTargetBitmap is used directly because the shared ToBitmap helper does not complete for this looped carousel.
			await AssertEventually(async () =>
			{
				var renderTarget = new WRenderTargetBitmap();
				await renderTarget.RenderAsync(container);
				pixels = System.Runtime.InteropServices.WindowsRuntime.WindowsRuntimeBufferExtensions.ToArray(
					await renderTarget.GetPixelsAsync());
				width = renderTarget.PixelWidth;
				height = renderTarget.PixelHeight;

				// Wait for initial layout to center the first item and realize its trailing neighbor.
				return width > 0 && height > 0
					&& carouselView.Position == 0
					&& IsClose(ColorAtCarouselOffset(length / 2), expectedCentered)
					&& IsClose(ColorAtCarouselOffset(length - 12.5), expectedTrailing);
			}, timeout: 5000, message: "CarouselView did not settle with item 0 centered and item 1 in the trailing peek area.");

			// Item content must stay inside the CarouselView: the remaining two thirds of the container
			// (allowing a pixel of anti-aliasing at the boundary) must still show the white background.
			int itemPixelsOutsideCarousel = 0;
			for (int y = 0; y < height; y++)
			{
				for (int x = 0; x < width; x++)
				{
					bool outside = vertical ? y >= height / 3 + 2 : x >= width / 3 + 2;
					int i = (y * width + x) * 4;
					if (outside && (pixels[i] < 200 || pixels[i + 1] < 200 || pixels[i + 2] < 200))
						itemPixelsOutsideCarousel++;
				}
			}

			Assert.Equal(0, itemPixelsOutsideCarousel);

			// Samples the middle of the carousel's cross axis at the given main-axis DIP offset; the container is three carousels long.
			WColor ColorAtCarouselOffset(double offset)
			{
				int x = vertical ? width / 2 : (int)(width * offset / (length * 3));
				int y = vertical ? (int)(height * offset / (length * 3)) : height / 2;
				int i = (y * width + x) * 4;
				return WColor.FromArgb(pixels[i + 3], pixels[i + 2], pixels[i + 1], pixels[i]);
			}

			static bool IsClose(WColor actual, WColor expected) =>
				Math.Abs(actual.R - expected.R) <= 30
				&& Math.Abs(actual.G - expected.G) <= 30
				&& Math.Abs(actual.B - expected.B) <= 30;
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task LoopToggleChangesBackwardWrapWithoutReplacingItems(bool changePeekAreaInsets)
		{
			SetupBuilder();
			var items = CreateItems();
			var carouselView = CreateCarouselView(items, SnapPointsType.MandatorySingle, loop: false);
			carouselView.IsScrollAnimated = false;

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carouselView, async handler =>
			{
				var scrollViewer = handler.PlatformView.GetChildren<WScrollViewer>().Single();
				await WaitForInitialPositionAsync(handler, scrollViewer);

				carouselView.Loop = true;
				if (changePeekAreaInsets)
					carouselView.PeekAreaInsets = new Thickness(16, 0);

				await AssertEventually(
					() => GetCenteredPhysicalPosition(handler, scrollViewer, 0) >= items.Length,
					timeout: 3000,
					message: "Enabling Loop did not center the first item in a repeated cycle.");
				var firstItemIndex = GetCenteredPhysicalPosition(handler, scrollViewer, 0);
				var itemWidth = GetItemLength(GetItemContainer(handler, firstItemIndex), ItemsLayoutOrientation.Horizontal);
				await ChangeViewAndWaitForSettleAsync(scrollViewer, scrollViewer.HorizontalOffset - itemWidth);
				await WaitForCenteredPositionAsync(handler, scrollViewer, items.Length - 1);
				Assert.Same(items[^1], carouselView.CurrentItem);

				if (changePeekAreaInsets)
					return;

				await ChangeViewAndWaitForSettleAsync(scrollViewer, scrollViewer.HorizontalOffset + itemWidth);
				await WaitForCenteredPositionAsync(handler, scrollViewer, 0);
				carouselView.Loop = false;
				await AssertEventually(
					() => handler.PlatformView.Items.Count == items.Length
						&& GetCenteredPhysicalPosition(handler, scrollViewer, 0) == 0,
					timeout: 3000,
					message: "Disabling Loop did not restore the first item at the native start boundary.");
				await ChangeViewAndWaitForSettleAsync(scrollViewer, itemWidth);
				await WaitForCenteredPositionAsync(handler, scrollViewer, 1);
				await ChangeViewAndWaitForSettleAsync(scrollViewer, Math.Max(0, scrollViewer.HorizontalOffset - 2 * itemWidth));
				Assert.Equal(0, await WaitForCenteredPositionAsync(handler, scrollViewer, 0));
				Assert.InRange(scrollViewer.HorizontalOffset, 0, 1);
				Assert.Same(items[0], carouselView.CurrentItem);
			});
		}

		[Fact]
		public async Task EnablingLoopCentersSelectedNonFirstItem()
		{
			SetupBuilder();
			var items = CreateItems();
			var carouselView = CreateCarouselView(items, SnapPointsType.MandatorySingle, loop: false);
			carouselView.IsScrollAnimated = false;

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carouselView, async handler =>
			{
				var scrollViewer = handler.PlatformView.GetChildren<WScrollViewer>().Single();
				var initialIndex = await WaitForInitialPositionAsync(handler, scrollViewer);
				var itemWidth = GetItemLength(GetItemContainer(handler, initialIndex), ItemsLayoutOrientation.Horizontal);
				await ChangeViewAndWaitForSettleAsync(scrollViewer, scrollViewer.HorizontalOffset + itemWidth);
				await WaitForCenteredPositionAsync(handler, scrollViewer, 1);
				Assert.Same(items[1], carouselView.CurrentItem);

				carouselView.Loop = true;
				Assert.True(await WaitForCenteredPositionAsync(handler, scrollViewer, 1) >= items.Length);
				Assert.Equal(1, carouselView.Position);
				Assert.Same(items[1], carouselView.CurrentItem);
			});
		}

		[Fact]
		public async Task EnablingLoopThenChangingPositionCentersNewSelectionAndAllowsBackwardWrap()
		{
			SetupBuilder();
			var items = CreateItems();
			var carouselView = CreateCarouselView(items, SnapPointsType.MandatorySingle, loop: false);
			carouselView.IsScrollAnimated = false;

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carouselView, async handler =>
			{
				var scrollViewer = handler.PlatformView.GetChildren<WScrollViewer>().Single();
				await WaitForInitialPositionAsync(handler, scrollViewer);

				carouselView.Loop = true;
				carouselView.ScrollTo(2, animate: false);
				carouselView.Position = 1;

				await AssertEventually(
					() => GetCenteredPhysicalPosition(handler, scrollViewer, 1) >= items.Length,
					timeout: 3000,
					message: "The newer position was not centered in a repeated cycle.");
				Assert.Equal(1, carouselView.Position);
				Assert.Same(items[1], carouselView.CurrentItem);

				var index = GetCenteredPhysicalPosition(handler, scrollViewer, 1);
				var itemWidth = GetItemLength(GetItemContainer(handler, index), ItemsLayoutOrientation.Horizontal);
				await ChangeViewAndWaitForSettleAsync(scrollViewer, scrollViewer.HorizontalOffset - itemWidth);
				await WaitForCenteredPositionAsync(handler, scrollViewer, 0);
				await ChangeViewAndWaitForSettleAsync(scrollViewer, scrollViewer.HorizontalOffset - itemWidth);
				await WaitForCenteredPositionAsync(handler, scrollViewer, items.Length - 1);
				Assert.Same(items[^1], carouselView.CurrentItem);
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task EnablingLoopThenScrollingUsesRequestedItemInRepeatedCycle(bool scrollByItem)
		{
			SetupBuilder();
			var items = CreateItems();
			var carouselView = CreateCarouselView(items, SnapPointsType.None, loop: false);
			carouselView.IsScrollAnimated = false;

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carouselView, async handler =>
			{
				var scrollViewer = handler.PlatformView.GetChildren<WScrollViewer>().Single();
				await WaitForInitialPositionAsync(handler, scrollViewer);

				carouselView.Loop = true;
				if (scrollByItem)
					carouselView.ScrollTo(items[2], animate: false);
				else
					carouselView.ScrollTo(2, animate: false);

				await AssertEventually(
					() => !carouselView.IsScrolling
						&& carouselView.Position == 2
						&& GetCenteredPhysicalPosition(handler, scrollViewer, 2) >= items.Length,
					timeout: 3000,
					message: "The explicit scroll did not reach the requested item in a repeated cycle.");
				Assert.Same(items[2], carouselView.CurrentItem);
			});
		}

		[Fact]
		public async Task EnablingLoopThenPrependingAndSelectingFirstItemSupersedesDeferredScroll()
		{
			SetupBuilder();
			var items = new ObservableCollection<object>(CreateItems());
			var firstItem = new object();
			var carouselView = CreateCarouselView(items, SnapPointsType.MandatorySingle, loop: false);
			carouselView.IsScrollAnimated = false;
			carouselView.ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset;

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carouselView, async handler =>
			{
				var scrollViewer = handler.PlatformView.GetChildren<WScrollViewer>().Single();
				await WaitForInitialPositionAsync(handler, scrollViewer);

				carouselView.Loop = true;
				carouselView.ScrollTo(3, animate: false);
				items.Insert(0, firstItem);
				Assert.Equal(1, carouselView.Position);
				carouselView.Position = 0;

				Assert.True(await WaitForCenteredPositionAsync(handler, scrollViewer, 0) >= items.Count);
				Assert.Same(firstItem, carouselView.CurrentItem);
			});
		}

		[Fact]
		public async Task EnablingLoopThenClearingCurrentItemDuringPrependSupersedesDeferredScroll()
		{
			SetupBuilder();
			var items = new ObservableCollection<object>(CreateItems());
			var carouselView = CreateCarouselView(items, SnapPointsType.MandatorySingle, loop: false);
			carouselView.IsScrollAnimated = false;
			carouselView.ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset;

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carouselView, async handler =>
			{
				var scrollViewer = handler.PlatformView.GetChildren<WScrollViewer>().Single();
				await WaitForInitialPositionAsync(handler, scrollViewer);

				carouselView.Loop = true;
				carouselView.ScrollTo(3, animate: false);

				// The prepend moves Position from 0 to 1; the app clears the selection in response.
				var cleared = false;
				carouselView.PositionChanged += (_, args) =>
				{
					if (!cleared && args.CurrentPosition == 1)
					{
						cleared = true;
						carouselView.CurrentItem = null;
					}
				};
				items.Insert(0, new object());
				Assert.True(cleared);

				await DrainDispatcherQueueAsync(scrollViewer);
				await DrainDispatcherQueueAsync(scrollViewer);
				Assert.Null(carouselView.CurrentItem);
				Assert.NotEqual(3, carouselView.Position);
			});
		}

		[Fact]
		public async Task EnablingLoopThenSelectingFromCurrentItemChangedDuringRemoveSupersedesDeferredScroll()
		{
			SetupBuilder();
			var items = new ObservableCollection<object>(CreateItems());
			var lastItem = items[^1];
			var appSelection = items[2];
			var carouselView = CreateCarouselView(items, SnapPointsType.MandatorySingle, loop: false);
			carouselView.IsScrollAnimated = false;
			carouselView.ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset;

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carouselView, async handler =>
			{
				var scrollViewer = handler.PlatformView.GetChildren<WScrollViewer>().Single();
				await WaitForInitialPositionAsync(handler, scrollViewer);
				carouselView.Position = items.Count - 1;
				await WaitForCenteredPositionAsync(handler, scrollViewer, items.Count - 1);
				Assert.Same(lastItem, carouselView.CurrentItem);

				carouselView.Loop = true;
				carouselView.ScrollTo(1, animate: false);

				// Removing the selected last item moves the selection to the new last item;
				// the app then picks a different item from CurrentItemChanged.
				var selected = false;
				carouselView.CurrentItemChanged += (_, args) =>
				{
					if (!selected && ReferenceEquals(args.PreviousItem, lastItem))
					{
						selected = true;
						carouselView.CurrentItem = appSelection;
					}
				};
				items.Remove(lastItem);
				Assert.True(selected);

				Assert.True(await WaitForCenteredPositionAsync(handler, scrollViewer, 2) >= items.Count);
				Assert.Same(appSelection, carouselView.CurrentItem);
				Assert.Equal(2, carouselView.Position);
			});
		}

		[Fact]
		public async Task EnablingLoopThenScrollingFromPositionChangedHonorsNewerRequest()
		{
			SetupBuilder();
			var items = CreateItems();
			var carouselView = CreateCarouselView(items, SnapPointsType.None, loop: false);
			carouselView.IsScrollAnimated = false;

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carouselView, async handler =>
			{
				var scrollViewer = handler.PlatformView.GetChildren<WScrollViewer>().Single();
				await WaitForInitialPositionAsync(handler, scrollViewer);
				carouselView.PositionChanged += (_, args) =>
				{
					if (args.CurrentPosition == 1)
						carouselView.ScrollTo(2, position: ScrollToPosition.Center, animate: false);
				};

				carouselView.Loop = true;
				carouselView.Position = 1;

				Assert.True(await WaitForCenteredPositionAsync(handler, scrollViewer, 2) >= items.Length);
				Assert.Same(items[2], carouselView.CurrentItem);
			});
		}

		[Fact]
		public async Task EnablingLoopThenClearingCurrentItemSupersedesDeferredScroll()
		{
			SetupBuilder();
			var items = CreateItems();
			var carouselView = CreateCarouselView(items, SnapPointsType.MandatorySingle, loop: false);

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carouselView, async handler =>
			{
				var scrollViewer = handler.PlatformView.GetChildren<WScrollViewer>().Single();
				await WaitForInitialPositionAsync(handler, scrollViewer);
				Assert.Same(items[0], carouselView.CurrentItem);

				carouselView.Loop = true;
				carouselView.ScrollTo(2, animate: true);
				carouselView.CurrentItem = null;

				await DrainDispatcherQueueAsync(scrollViewer);
				Assert.True(await WaitForCenteredPositionAsync(handler, scrollViewer, 0) >= items.Length);
				Assert.Null(carouselView.CurrentItem);
			});
		}

		[Fact]
		public async Task EnablingLoopThenRemovingDeferredScrollTargetStillAllowsBackwardWrap()
		{
			SetupBuilder();
			var items = new ObservableCollection<object>(CreateItems()[..4]);
			var carouselView = CreateCarouselView(items, SnapPointsType.MandatorySingle, loop: false);
			carouselView.IsScrollAnimated = false;
			carouselView.ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset;

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carouselView, async handler =>
			{
				var scrollViewer = handler.PlatformView.GetChildren<WScrollViewer>().Single();
				await WaitForInitialPositionAsync(handler, scrollViewer);

				carouselView.Loop = true;
				carouselView.ScrollTo(items.Count - 1, animate: false);
				items.RemoveAt(items.Count - 1);

				await AssertEventually(
					() => GetCenteredPhysicalPosition(handler, scrollViewer, 0) >= items.Count,
					timeout: 3000,
					message: "The surviving selection was not centered in a repeated cycle.");
				var index = GetCenteredPhysicalPosition(handler, scrollViewer, 0);
				var itemWidth = GetItemLength(GetItemContainer(handler, index), ItemsLayoutOrientation.Horizontal);
				await ChangeViewAndWaitForSettleAsync(scrollViewer, scrollViewer.HorizontalOffset - itemWidth);
				await WaitForCenteredPositionAsync(handler, scrollViewer, items.Count - 1);
				Assert.Same(items[^1], carouselView.CurrentItem);
			});
		}

		[Theory]
		[InlineData(false, 0)]
		[InlineData(true, 0)]
		[InlineData(false, 1)]
		[InlineData(true, 1)]
		public async Task DisablingLoopThenScrollingDoesNotRestoreOldPosition(bool scrollByItem, int startPosition)
		{
			SetupBuilder();
			var items = CreateItems();
			var carouselView = CreateCarouselView(items, SnapPointsType.None, loop: true);
			carouselView.IsScrollAnimated = false;
			carouselView.ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepItemsInView;

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carouselView, async handler =>
			{
				var scrollViewer = handler.PlatformView.GetChildren<WScrollViewer>().Single();
				var initialIndex = await WaitForInitialPositionAsync(handler, scrollViewer);
				if (startPosition != 0)
				{
					var itemWidth = GetItemLength(GetItemContainer(handler, initialIndex), ItemsLayoutOrientation.Horizontal);
					await ChangeViewAndWaitForSettleAsync(scrollViewer, scrollViewer.HorizontalOffset + itemWidth * startPosition);
					await WaitForCenteredPositionAsync(handler, scrollViewer, startPosition);
				}

				Assert.Equal(startPosition, carouselView.Position);

				carouselView.Loop = false;
				if (scrollByItem)
					carouselView.ScrollTo(items[2], animate: false);
				else
					carouselView.ScrollTo(2, animate: false);

				await DrainDispatcherQueueAsync(scrollViewer);
				Assert.Equal(2, await WaitForCenteredPositionAsync(handler, scrollViewer, 2));
				Assert.Same(items[2], carouselView.CurrentItem);
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task DisablingLoopPreservesNonFirstValueTypeItem(bool prependItem)
		{
			SetupBuilder();
			var items = new ObservableCollection<int> { 10, 20, 30, 40 };
			var carouselView = CreateCarouselView(items, SnapPointsType.MandatorySingle, loop: true);
			carouselView.IsScrollAnimated = false;
			carouselView.ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset;

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carouselView, async handler =>
			{
				var scrollViewer = handler.PlatformView.GetChildren<WScrollViewer>().Single();
				var initialIndex = await WaitForInitialPositionAsync(handler, scrollViewer);
				var itemWidth = GetItemLength(GetItemContainer(handler, initialIndex), ItemsLayoutOrientation.Horizontal);
				await ChangeViewAndWaitForSettleAsync(scrollViewer, scrollViewer.HorizontalOffset + itemWidth);
				await WaitForCenteredPositionAsync(handler, scrollViewer, 1);
				Assert.Equal(1, carouselView.Position);
				Assert.Equal(20, Assert.IsType<int>(carouselView.CurrentItem));

				carouselView.Loop = false;
				if (prependItem)
					items.Insert(0, 5);
				else
					Assert.Equal(1, await WaitForCenteredPositionAsync(handler, scrollViewer, 1));

				Assert.Equal(items.Count, handler.PlatformView.Items.Count);
				Assert.Equal(prependItem ? 2 : 1, carouselView.Position);
				Assert.Equal(20, Assert.IsType<int>(carouselView.CurrentItem));
			});
		}

		[Fact]
		public async Task EnablingLoopFromCurrentItemChangedPreservesExplicitClear()
		{
			SetupBuilder();
			var items = new ObservableCollection<int> { 10, 20, 30, 40 };
			var carouselView = CreateCarouselView(items, SnapPointsType.MandatorySingle, loop: false);
			carouselView.IsScrollAnimated = false;

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carouselView, async handler =>
			{
				var scrollViewer = handler.PlatformView.GetChildren<WScrollViewer>().Single();
				var initialIndex = await WaitForInitialPositionAsync(handler, scrollViewer);

				carouselView.CurrentItemChanged += (_, args) =>
				{
					if (!carouselView.Loop && args.CurrentItem is 20)
					{
						carouselView.CurrentItem = null;
						carouselView.Loop = true;
					}
				};

				handler.SetPositionFromScroll(initialIndex + 1);

				Assert.True(carouselView.Loop);
				Assert.Null(carouselView.CurrentItem);
				await DrainDispatcherQueueAsync(scrollViewer);
				Assert.Null(carouselView.CurrentItem);
			});
		}

		[Fact]
		public async Task DisablingLoopAndPrependingFromCurrentItemChangedKeepsSelectedValue()
		{
			SetupBuilder();
			var items = new ObservableCollection<int> { 10, 20, 30, 40 };
			var carouselView = CreateCarouselView(items, SnapPointsType.MandatorySingle, loop: true);
			carouselView.IsScrollAnimated = false;
			carouselView.ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset;

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carouselView, async handler =>
			{
				var scrollViewer = handler.PlatformView.GetChildren<WScrollViewer>().Single();
				var initialIndex = await WaitForInitialPositionAsync(handler, scrollViewer);

				carouselView.CurrentItemChanged += (_, args) =>
				{
					if (carouselView.Loop && args.CurrentItem is 20)
					{
						carouselView.Loop = false;
						items.Insert(0, 5);
					}
				};

				handler.SetPositionFromScroll(initialIndex + 1);

				Assert.False(carouselView.Loop);
				Assert.Equal(2, carouselView.Position);
				Assert.Equal(20, Assert.IsType<int>(carouselView.CurrentItem));
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task EnablingLoopWhileEmptyCentersFirstItemsAndAllowsBackwardWrap(bool replaceItemsSource)
		{
			SetupBuilder();
			var initialItems = CreateItems();
			var items = new ObservableCollection<object>(initialItems);
			var carouselView = CreateCarouselView(items, SnapPointsType.MandatorySingle, loop: false);
			carouselView.IsScrollAnimated = false;

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carouselView, async handler =>
			{
				var scrollViewer = handler.PlatformView.GetChildren<WScrollViewer>().Single();
				await WaitForInitialPositionAsync(handler, scrollViewer);
				items.Clear();

				carouselView.Loop = true;
				await DrainDispatcherQueueAsync(scrollViewer);
				if (replaceItemsSource)
				{
					items = new ObservableCollection<object>(initialItems);
					carouselView.ItemsSource = items;
				}
				else
				{
					foreach (var item in initialItems)
						items.Add(item);
				}

				await AssertEventually(
					() => GetCenteredPhysicalPosition(handler, scrollViewer, 0) >= items.Count,
					timeout: 3000,
					message: "The first items were not centered in a repeated cycle.");
				var index = GetCenteredPhysicalPosition(handler, scrollViewer, 0);
				var itemWidth = GetItemLength(GetItemContainer(handler, index), ItemsLayoutOrientation.Horizontal);
				await ChangeViewAndWaitForSettleAsync(scrollViewer, scrollViewer.HorizontalOffset - itemWidth);
				await WaitForCenteredPositionAsync(handler, scrollViewer, items.Count - 1);
				Assert.Same(items[^1], carouselView.CurrentItem);
			});
		}

		[Fact]
		public async Task EnablingLoopFromCurrentItemChangedAfterRemovingLastItemCentersReplacement()
		{
			SetupBuilder();
			var items = new ObservableCollection<object>(CreateItems());
			var carouselView = CreateCarouselView(items, SnapPointsType.MandatorySingle, loop: false);
			carouselView.IsScrollAnimated = false;
			carouselView.ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset;

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carouselView, async handler =>
			{
				var scrollViewer = handler.PlatformView.GetChildren<WScrollViewer>().Single();
				await WaitForInitialPositionAsync(handler, scrollViewer);
				carouselView.Position = items.Count - 1;
				await WaitForCenteredPositionAsync(handler, scrollViewer, items.Count - 1);
				Assert.Same(items[^1], carouselView.CurrentItem);

				var replacement = items[^2];
				carouselView.CurrentItemChanged += (_, args) =>
				{
					if (ReferenceEquals(args.CurrentItem, replacement))
						carouselView.Loop = true;
				};

				items.RemoveAt(items.Count - 1);

				Assert.True(carouselView.Loop);
				await AssertEventually(
					() => GetCenteredPhysicalPosition(handler, scrollViewer, items.Count - 1) >= items.Count,
					timeout: 3000,
					message: "The replacement selection was not centered in a repeated cycle.");
				Assert.Equal(items.Count - 1, carouselView.Position);
				Assert.Same(replacement, carouselView.CurrentItem);
			});
		}

		[Theory]
		[InlineData(10)]
		[InlineData(20)]
		public async Task EnablingLoopThenChangingPeekAreaInsetsKeepsSelectedValueAfterPrepend(int firstItem)
		{
			SetupBuilder();
			var items = new ObservableCollection<int> { firstItem, 20, 30, 40 };
			var carouselView = CreateCarouselView(items, SnapPointsType.MandatorySingle, loop: false);
			carouselView.IsScrollAnimated = false;
			carouselView.ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset;

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carouselView, async handler =>
			{
				var scrollViewer = handler.PlatformView.GetChildren<WScrollViewer>().Single();
				await WaitForInitialPositionAsync(handler, scrollViewer);
				carouselView.Position = 1;
				await WaitForCenteredPositionAsync(handler, scrollViewer, 1);
				Assert.Equal(1, carouselView.Position);
				Assert.Equal(20, Assert.IsType<int>(carouselView.CurrentItem));

				carouselView.Loop = true;
				carouselView.PeekAreaInsets = new Thickness(16, 0);
				items.Insert(0, 5);

				Assert.Equal(2, carouselView.Position);
				Assert.Equal(20, Assert.IsType<int>(carouselView.CurrentItem));
				await AssertEventually(
					() => GetCenteredPhysicalPosition(handler, scrollViewer, 2) >= items.Count,
					timeout: 3000,
					message: "The retained item was not centered in a repeated cycle.");
				Assert.Equal(2, carouselView.Position);
				Assert.Equal(20, Assert.IsType<int>(carouselView.CurrentItem));
			});
		}

		[Fact]
		public async Task EnablingLoopDuringRemovalThenPrependingKeepsSelectedValue()
		{
			SetupBuilder();
			var items = new ObservableCollection<int> { 10, 20, 30, 40 };
			var carouselView = CreateCarouselView(items, SnapPointsType.MandatorySingle, loop: false);
			carouselView.IsScrollAnimated = false;
			carouselView.ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset;

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carouselView, async handler =>
			{
				var scrollViewer = handler.PlatformView.GetChildren<WScrollViewer>().Single();
				await WaitForInitialPositionAsync(handler, scrollViewer);
				carouselView.Position = 3;
				await WaitForCenteredPositionAsync(handler, scrollViewer, 3);
				Assert.Equal(40, Assert.IsType<int>(carouselView.CurrentItem));

				carouselView.CurrentItemChanged += (_, args) =>
				{
					if (args.CurrentItem is 30)
						carouselView.Loop = true;
				};

				items.RemoveAt(3);
				Assert.True(carouselView.Loop);
				Assert.Equal(2, carouselView.Position);
				Assert.Equal(30, Assert.IsType<int>(carouselView.CurrentItem));
				items.Insert(0, 5);

				Assert.Equal(3, carouselView.Position);
				Assert.Equal(30, Assert.IsType<int>(carouselView.CurrentItem));
			});
		}

		[Fact]
		public async Task DisablingLoopWhileEmptyRestoresTemplateForNewItems()
		{
			SetupBuilder();
			var items = new ObservableCollection<string> { "Before clear" };
			var carouselView = CreateCarouselView(items, SnapPointsType.MandatorySingle, loop: true);
			carouselView.ItemTemplate = new DataTemplate(() =>
			{
				var label = new Label();
				label.SetBinding(Label.TextProperty, static (string item) => item);
				return label;
			});

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carouselView, async handler =>
			{
				var scrollViewer = handler.PlatformView.GetChildren<WScrollViewer>().Single();
				await WaitForInitialPositionAsync(handler, scrollViewer);
				items.Clear();
				await AssertEventually(() => handler.PlatformView.ItemTemplate is null);

				carouselView.Loop = false;
				items.Add("After clear");
				await AssertEventually(() => handler.PlatformView.GetChildren<UI.Xaml.Controls.TextBlock>()
					.Any(block => block.Text == "After clear"));
			});
		}

		[Fact]
		public async Task FirstCurrentItemChangedCanDisableLoop()
		{
			SetupBuilder();
			var items = CreateItems();
			var carouselView = CreateCarouselView(items, SnapPointsType.MandatorySingle, loop: true);
			carouselView.CurrentItemChanged += (_, _) => carouselView.Loop = false;

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carouselView, async handler =>
			{
				var scrollViewer = handler.PlatformView.GetChildren<WScrollViewer>().Single();
				await WaitForInitialPositionAsync(handler, scrollViewer);
				Assert.False(carouselView.Loop);
				Assert.Equal(items.Length, handler.PlatformView.Items.Count);
				Assert.Same(items[0], carouselView.CurrentItem);
			});
		}

		[Fact]
		public async Task LoopViewportClipFollowsLoopingSourceAndPreservesReplacementClip()
		{
			SetupBuilder();
			var carouselView = CreateCarouselView(CreateItems(), SnapPointsType.MandatorySingle, loop: false);

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carouselView, async handler =>
			{
				var scrollViewer = handler.PlatformView.GetChildren<WScrollViewer>().Single();
				await WaitForInitialPositionAsync(handler, scrollViewer);
				var visual = Microsoft.UI.Xaml.Hosting.ElementCompositionPreview.GetElementVisual(scrollViewer);

				// Non-looping carousels keep their original, unclipped ScrollViewer.
				Assert.Null(visual.Clip);

				carouselView.Loop = true;
				Assert.IsType<Microsoft.UI.Composition.InsetClip>(visual.Clip);

				carouselView.Loop = false;
				Assert.Null(visual.Clip);

				carouselView.Loop = true;
				var replacementClip = visual.Compositor.CreateInsetClip();
				visual.Clip = replacementClip;

				carouselView.Loop = false;
				Assert.Same(replacementClip, visual.Clip);

				visual.Clip = null;
				carouselView.Loop = true;
				Assert.IsType<Microsoft.UI.Composition.InsetClip>(visual.Clip);

				((IElementHandler)handler).DisconnectHandler();
				Assert.Null(visual.Clip);
			});
		}

		[Fact]
		public async Task LoopedCollectionCenterTargetSurvivesLaterNativeEvents()
		{
			SetupBuilder();
			var carouselView = CreateCarouselView(CreateItems(), SnapPointsType.MandatorySingle, loop: true);
			carouselView.ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset;

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carouselView, async handler =>
			{
				var scrollViewer = handler.PlatformView.GetChildren<WScrollViewer>().Single();
				var initialPhysicalPosition = await WaitForInitialPositionAsync(handler, scrollViewer);
				var collectionPosition = carouselView.Position;

				SetPrivateField(handler, "_isCollectionChanged", true);
				carouselView.SendScrolled(new ItemsViewScrolledEventArgs
				{
					CenterItemIndex = initialPhysicalPosition,
				});

				Assert.True(GetPrivateField<bool>(handler, "_isCollectionChangeScrollPending"));
				Assert.Equal(collectionPosition, GetPrivateField<int>(handler, "_centerItemIndexFromScroll"));

				carouselView.SendScrolled(new ItemsViewScrolledEventArgs
				{
					CenterItemIndex = initialPhysicalPosition + 1,
				});

				Assert.Equal(collectionPosition, GetPrivateField<int>(handler, "_centerItemIndexFromScroll"));
			});
		}

		[Fact]
		public async Task LoopedNativeScrollUpdatesSelectionAndSettlesCentered()
		{
			SetupBuilder();
			var items = CreateItems();
			var carouselView = CreateCarouselView(items, SnapPointsType.MandatorySingle, loop: true);

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carouselView, async handler =>
			{
				var scrollViewer = handler.PlatformView.GetChildren<WScrollViewer>().Single();
				var initialPhysicalPosition = await WaitForInitialPositionAsync(handler, scrollViewer);

				carouselView.ItemsLayout.SnapPointsAlignment = SnapPointsAlignment.Start;
				scrollViewer.HorizontalSnapPointsType = WSnapPointsType.None;
				var (targetOffset, itemWidth) = await PrimeNativeScrollAsync(handler, scrollViewer, initialPhysicalPosition);
				carouselView.ItemsLayout.SnapPointsAlignment = SnapPointsAlignment.Center;
				scrollViewer.HorizontalSnapPointsType = WSnapPointsType.None;

				int scrollToRequests = 0;
				carouselView.ScrollToRequested += (_, _) => scrollToRequests++;

				targetOffset += itemWidth * 0.5 + 1;
				await ChangeViewAndWaitForSettleAsync(scrollViewer, targetOffset);

				var expectedPosition = (initialPhysicalPosition + 1) % items.Length;
				Assert.Equal(expectedPosition, carouselView.Position);
				Assert.Same(items[expectedPosition], carouselView.CurrentItem);
				Assert.Equal(0, scrollToRequests);

				// Position is updated before the handler issues its recenter ChangeView, whose
				// ViewChanged can arrive after the settle window has already completed.
				await AssertEventually(
					() =>
					{
						handler.PlatformView.UpdateLayout();
						return GetHorizontalCenterError(handler, scrollViewer, initialPhysicalPosition + 1) <= 1;
					},
					timeout: 3000,
					message: "Looped CarouselView did not settle centered after the native scroll.");
				Assert.Equal(expectedPosition, carouselView.Position);
				Assert.Equal(0, scrollToRequests);
			});
		}

		[Fact]
		public async Task RepeatedScrollViewerDiscoveryDoesNotDuplicateViewChanging()
		{
			SetupBuilder();
			var carouselView = CreateCarouselView(CreateItems(), SnapPointsType.MandatorySingle, loop: false);

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carouselView, async handler =>
			{
				var scrollViewer = handler.PlatformView.GetChildren<WScrollViewer>().Single();
				var initialPhysicalPosition = await WaitForInitialPositionAsync(handler, scrollViewer);

				carouselView.ItemsLayout.SnapPointsAlignment = SnapPointsAlignment.Start;
				scrollViewer.HorizontalSnapPointsType = WSnapPointsType.None;
				InvokePrivateMethod(handler, "OnScrollViewerFound", scrollViewer);

				int nativeViewChangingEvents = 0;
				scrollViewer.ViewChanging += (_, _) => nativeViewChangingEvents++;
				var initialCenterRequestVersion = GetPrivateField<int>(handler, "_centerRequestVersion");
				var itemWidth = GetItemLength(
					GetItemContainer(handler, initialPhysicalPosition),
					ItemsLayoutOrientation.Horizontal);

				await ChangeViewAndWaitForSettleAsync(
					scrollViewer,
					scrollViewer.HorizontalOffset + itemWidth * 0.25);

				Assert.True(nativeViewChangingEvents > 0);
				Assert.Equal(
					nativeViewChangingEvents,
					GetPrivateField<int>(handler, "_centerRequestVersion") - initialCenterRequestVersion);
			});
		}

		[Fact]
		public async Task NewNativeScrollOverridesPendingRecentering()
		{
			SetupBuilder();
			var items = CreateItems();
			var carouselView = CreateCarouselView(items, SnapPointsType.MandatorySingle, loop: false);

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carouselView, async handler =>
			{
				var scrollViewer = handler.PlatformView.GetChildren<WScrollViewer>().Single();
				var initialPhysicalPosition = await WaitForInitialPositionAsync(handler, scrollViewer);

				carouselView.ItemsLayout.SnapPointsAlignment = SnapPointsAlignment.Start;
				scrollViewer.HorizontalSnapPointsType = WSnapPointsType.None;
				var (targetOffset, itemWidth) = await PrimeNativeScrollAsync(handler, scrollViewer, initialPhysicalPosition);
				carouselView.ItemsLayout.SnapPointsAlignment = SnapPointsAlignment.Center;
				scrollViewer.HorizontalSnapPointsType = WSnapPointsType.None;

				bool injectedNewestScroll = false;
				int scrollToRequests = 0;
				carouselView.ScrollToRequested += (_, _) => scrollToRequests++;

				void InjectNewestScroll(object sender, Microsoft.UI.Xaml.Controls.ScrollViewerViewChangedEventArgs args)
				{
					if (args.IsIntermediate || injectedNewestScroll)
						return;

					injectedNewestScroll = true;
					scrollViewer.HorizontalSnapPointsType = WSnapPointsType.None;
					Assert.True(scrollViewer.ChangeView(0, null, null, true));
				}

				scrollViewer.ViewChanged += InjectNewestScroll;
				try
				{
					await ChangeViewAndWaitForSettleAsync(scrollViewer, targetOffset + itemWidth * 0.5 + 1);
				}
				finally
				{
					scrollViewer.ViewChanged -= InjectNewestScroll;
				}

				Assert.True(injectedNewestScroll);
				Assert.Equal(0, carouselView.Position);
				Assert.Same(items[0], carouselView.CurrentItem);
				Assert.Equal(0, scrollToRequests);
				Assert.InRange(GetHorizontalCenterError(handler, scrollViewer, initialPhysicalPosition), 0, 1);
			});
		}

		[Fact]
		public async Task NewNativeScrollRecoversFromUnacknowledgedRecentering()
		{
			SetupBuilder();
			var items = CreateItems();
			var carouselView = CreateCarouselView(items, SnapPointsType.MandatorySingle, loop: false);

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carouselView, async handler =>
			{
				var scrollViewer = handler.PlatformView.GetChildren<WScrollViewer>().Single();
				var initialPhysicalPosition = await WaitForInitialPositionAsync(handler, scrollViewer);

				carouselView.ItemsLayout.SnapPointsAlignment = SnapPointsAlignment.Start;
				scrollViewer.HorizontalSnapPointsType = WSnapPointsType.None;
				var (_, itemWidth) = await PrimeNativeScrollAsync(handler, scrollViewer, initialPhysicalPosition);
				SetPrivateField(handler, "_isRecentering", true);
				SetPrivateField(handler, "_recenteringHorizontalOffset", scrollViewer.ScrollableWidth);
				SetPrivateField(handler, "_recenteringVerticalOffset", 0d);
				SetPrivateField(handler, "_recenteringAttemptCount", 1);

				await ChangeViewAndWaitForSettleAsync(scrollViewer, itemWidth);

				Assert.False(GetPrivateField<bool>(handler, "_isRecentering"));
				Assert.Equal(1, GetPrivateField<int>(handler, "_recenteringAttemptCount"));
				Assert.False(carouselView.IsDragging);
				Assert.False(carouselView.IsScrolling);
			});
		}

		[Fact]
		public async Task NewNativeScrollOverridesAcknowledgedRecenteringAndReportsDrag()
		{
			SetupBuilder();
			var carouselView = CreateCarouselView(CreateItems(), SnapPointsType.MandatorySingle, loop: false);

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carouselView, async handler =>
			{
				var scrollViewer = handler.PlatformView.GetChildren<WScrollViewer>().Single();
				var initialPhysicalPosition = await WaitForInitialPositionAsync(handler, scrollViewer);

				carouselView.ItemsLayout.SnapPointsAlignment = SnapPointsAlignment.Start;
				scrollViewer.HorizontalSnapPointsType = WSnapPointsType.None;
				var (targetOffset, itemWidth) = await PrimeNativeScrollAsync(handler, scrollViewer, initialPhysicalPosition);
				carouselView.ItemsLayout.SnapPointsAlignment = SnapPointsAlignment.Center;
				scrollViewer.HorizontalSnapPointsType = WSnapPointsType.None;

				bool injectedNewestScroll = false;
				bool observedDragging = false;
				carouselView.PropertyChanged += (_, args) =>
				{
					if (injectedNewestScroll
						&& args.PropertyName == nameof(CarouselView.IsDragging)
						&& carouselView.IsDragging)
					{
						observedDragging = true;
					}
				};

				void InjectNewestScroll(object sender, Microsoft.UI.Xaml.Controls.ScrollViewerViewChangingEventArgs args)
				{
					if (injectedNewestScroll || !GetPrivateField<bool>(handler, "_isRecentering"))
						return;

					injectedNewestScroll = true;
					Assert.True(scrollViewer.ChangeView(0, null, null, true));
				}

				scrollViewer.ViewChanging += InjectNewestScroll;
				try
				{
					await ChangeViewAndWaitForSettleAsync(scrollViewer, targetOffset + itemWidth * 0.5 + 1);
				}
				finally
				{
					scrollViewer.ViewChanging -= InjectNewestScroll;
				}

				Assert.True(injectedNewestScroll);
				Assert.True(observedDragging);
				Assert.False(GetPrivateField<bool>(handler, "_isRecentering"));
				Assert.False(carouselView.IsDragging);
				Assert.False(carouselView.IsScrolling);
			});
		}

		[Fact]
		public async Task NativeScrollWithNoSnapPointsIsNotForciblyCentered()
		{
			SetupBuilder();
			var items = CreateItems();
			var carouselView = CreateCarouselView(items, SnapPointsType.None, loop: false);

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carouselView, async handler =>
			{
				var scrollViewer = handler.PlatformView.GetChildren<WScrollViewer>().Single();
				var initialPhysicalPosition = await WaitForInitialPositionAsync(handler, scrollViewer);

				int scrollToRequests = 0;
				carouselView.ScrollToRequested += (_, _) => scrollToRequests++;

				var (targetOffset, itemWidth) = await PrimeNativeScrollAsync(handler, scrollViewer, initialPhysicalPosition);
				targetOffset += itemWidth * 0.5 + 1;

				await ChangeViewAndWaitForSettleAsync(scrollViewer, targetOffset);

				Assert.True(
					carouselView.Position == 1,
					GetScrollState(handler, scrollViewer, targetOffset, scrollToRequests: scrollToRequests));
				Assert.Same(items[1], carouselView.CurrentItem);
				Assert.InRange(Math.Abs(scrollViewer.HorizontalOffset - targetOffset), 0, 1);
				Assert.True(
					GetHorizontalCenterError(handler, scrollViewer, initialPhysicalPosition + 1) > 10,
					"SnapPointsType.None should preserve the native off-center offset.");
				Assert.Equal(0, scrollToRequests);
			});
		}

		[Fact]
		public async Task CollectionChangeWithKeepScrollOffsetPreservesCurrentItem()
		{
			SetupBuilder();
			var originalItem = new object();
			var items = new ObservableCollection<object> { originalItem, new object(), new object() };
			var carouselView = CreateCarouselView(items, SnapPointsType.MandatorySingle, loop: false);
			carouselView.ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset;

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carouselView, async handler =>
			{
				var scrollViewer = handler.PlatformView.GetChildren<WScrollViewer>().Single();
				await WaitForInitialPositionAsync(handler, scrollViewer);

				var positionChanged = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
				var layoutUpdated = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
				int positionChanges = 0;
				int scrollToRequests = 0;
				carouselView.PositionChanged += (_, _) =>
				{
					positionChanges++;
					if (carouselView.Position == 1)
						positionChanged.TrySetResult(true);
				};
				carouselView.ScrollToRequested += (_, _) => scrollToRequests++;

				void OnLayoutUpdated(object sender, object args) => layoutUpdated.TrySetResult(true);

				scrollViewer.LayoutUpdated += OnLayoutUpdated;
				try
				{
					items.Insert(0, new object());
					await Task.WhenAll(positionChanged.Task, layoutUpdated.Task).WaitAsync(TimeSpan.FromSeconds(3));
					await DrainDispatcherQueueAsync(scrollViewer);
				}
				finally
				{
					scrollViewer.LayoutUpdated -= OnLayoutUpdated;
				}

				Assert.Equal(1, carouselView.Position);
				Assert.Same(originalItem, carouselView.CurrentItem);
				Assert.Equal(1, positionChanges);
				Assert.Equal(0, scrollToRequests);
			});
		}

		[Fact]
		public async Task CollectionChangeTerminalScrollRecentersCapturedItem()
		{
			SetupBuilder();
			var items = CreateItems();
			var carouselView = CreateCarouselView(items, SnapPointsType.MandatorySingle, loop: false);

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carouselView, async handler =>
			{
				var scrollViewer = handler.PlatformView.GetChildren<WScrollViewer>().Single();
				var initialPhysicalPosition = await WaitForInitialPositionAsync(handler, scrollViewer);

				carouselView.ItemsLayout.SnapPointsAlignment = SnapPointsAlignment.Start;
				scrollViewer.HorizontalSnapPointsType = WSnapPointsType.None;
				var (targetOffset, itemWidth) = await PrimeNativeScrollAsync(handler, scrollViewer, initialPhysicalPosition);
				carouselView.ItemsLayout.SnapPointsAlignment = SnapPointsAlignment.Center;
				scrollViewer.HorizontalSnapPointsType = WSnapPointsType.None;
				SetPrivateField(handler, "_isCollectionChangeScrollPending", true);

				await ChangeViewAndWaitForSettleAsync(scrollViewer, targetOffset + itemWidth * 0.5 + 1);

				Assert.Equal(1, carouselView.Position);
				Assert.Same(items[1], carouselView.CurrentItem);
				Assert.False(GetPrivateField<bool>(handler, "_isCollectionChangeScrollPending"));
				Assert.InRange(GetHorizontalCenterError(handler, scrollViewer, initialPhysicalPosition + 1), 0, 1);
			});
		}

		[Fact]
		public async Task CollectionChangeDuringProgrammaticScrollPreservesReconciliation()
		{
			SetupBuilder();
			var items = new ObservableCollection<object>(CreateItems());
			var carouselView = CreateCarouselView(items, SnapPointsType.MandatorySingle, loop: false);
			carouselView.ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset;

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carouselView, async handler =>
			{
				var scrollViewer = handler.PlatformView.GetChildren<WScrollViewer>().Single();
				await WaitForInitialPositionAsync(handler, scrollViewer);

				SetPrivateField(handler, "_isCollectionChanged", true);
				SetPrivateField(handler, "_gotoPosition", 1);
				carouselView.SendScrolled(new ItemsViewScrolledEventArgs { CenterItemIndex = 1 });

				Assert.False(GetPrivateField<bool>(handler, "_isCollectionChanged"));
				Assert.True(GetPrivateField<bool>(handler, "_isCollectionChangeScrollPending"));
				Assert.Equal(0, GetPrivateField<int>(handler, "_centerItemIndexFromScroll"));

				SetPrivateField(handler, "_gotoPosition", -1);
			});
		}

		[Fact]
		public async Task CollectionChangeWithoutNativeScrollDoesNotSuppressNextScroll()
		{
			SetupBuilder();
			var items = new ObservableCollection<object>(CreateItems());
			var carouselView = CreateCarouselView(items, SnapPointsType.MandatorySingle, loop: false);
			carouselView.ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset;

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carouselView, async handler =>
			{
				var scrollViewer = handler.PlatformView.GetChildren<WScrollViewer>().Single();
				var initialPhysicalPosition = await WaitForInitialPositionAsync(handler, scrollViewer);

				items.Add(new object());
				await DrainDispatcherQueueAsync(scrollViewer);
				Assert.True(GetPrivateField<bool>(handler, "_isCollectionChanged"));
				SetPrivateField(handler, "_isPointerPressed", true);

				scrollViewer.HorizontalSnapPointsType = WSnapPointsType.None;
				var itemWidth = GetItemLength(
					GetItemContainer(handler, initialPhysicalPosition),
					ItemsLayoutOrientation.Horizontal);
				var targetOffset = scrollViewer.HorizontalOffset + itemWidth * 0.5 + 1;
				await ChangeViewAndWaitForSettleAsync(scrollViewer, targetOffset);

				Assert.Equal(1, carouselView.Position);
				Assert.Same(items[1], carouselView.CurrentItem);
				Assert.InRange(GetHorizontalCenterError(handler, scrollViewer, initialPhysicalPosition + 1), 0, 1);
			});
		}

		[Fact]
		public async Task RemovingCurrentItemDoesNotSuppressNextScroll()
		{
			SetupBuilder();
			var items = new ObservableCollection<object>(CreateItems());
			var carouselView = CreateCarouselView(items, SnapPointsType.MandatorySingle, loop: false);
			carouselView.ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset;

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carouselView, async handler =>
			{
				var scrollViewer = handler.PlatformView.GetChildren<WScrollViewer>().Single();
				var initialPhysicalPosition = await WaitForInitialPositionAsync(handler, scrollViewer);
				int scrollToRequests = 0;
				carouselView.ScrollToRequested += (_, _) => scrollToRequests++;

				items.RemoveAt(0);
				await DrainDispatcherQueueAsync(scrollViewer);

				Assert.Equal(0, carouselView.Position);
				Assert.Same(items[0], carouselView.CurrentItem);

				SetPrivateField(handler, "_isPointerPressed", true);
				scrollViewer.HorizontalSnapPointsType = WSnapPointsType.None;
				var itemWidth = GetItemLength(
					GetItemContainer(handler, initialPhysicalPosition),
					ItemsLayoutOrientation.Horizontal);
				var targetOffset = scrollViewer.HorizontalOffset + itemWidth * 0.5 + 1;
				await ChangeViewAndWaitForSettleAsync(scrollViewer, targetOffset);

				Assert.Equal(1, carouselView.Position);
				Assert.Same(items[1], carouselView.CurrentItem);
				Assert.InRange(GetHorizontalCenterError(handler, scrollViewer, initialPhysicalPosition + 1), 0, 1);
				Assert.Equal(0, scrollToRequests);
			});
		}

		[Fact]
		public async Task PointerInputWithoutNativeScrollDoesNotLeaveDraggingState()
		{
			SetupBuilder();
			var carouselView = CreateCarouselView(CreateItems(), SnapPointsType.MandatorySingle, loop: false);

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carouselView, handler =>
			{
				var scrollViewer = handler.PlatformView.GetChildren<WScrollViewer>().Single();

				InvokePrivateMethod(handler, "OnScrollViewerPointerPressed", scrollViewer, null);
				Assert.True(GetPrivateField<bool>(handler, "_isPointerPressed"));
				Assert.False(carouselView.IsDragging);

				InvokePrivateMethod(handler, "OnScrollViewerPointerReleased", scrollViewer, null);
				Assert.False(GetPrivateField<bool>(handler, "_isPointerPressed"));

				InvokePrivateMethod(handler, "OnScrollViewerPointerWheelChanged", scrollViewer, null);
				Assert.False(carouselView.IsDragging);

				return Task.CompletedTask;
			});
		}

		[Fact]
		public async Task WheelInputImmediatelySupersedesPendingCollectionState()
		{
			SetupBuilder();
			var carouselView = CreateCarouselView(CreateItems(), SnapPointsType.MandatorySingle, loop: false);

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carouselView, async handler =>
			{
				var scrollViewer = handler.PlatformView.GetChildren<WScrollViewer>().Single();
				await WaitForInitialPositionAsync(handler, scrollViewer);
				var pendingItem = new object();
				SetPrivateField(handler, "_collectionCurrentItemOverride", pendingItem);
				SetPrivateField(handler, "_isCollectionChanged", true);
				SetPrivateField(handler, "_isCollectionChangeScrollPending", true);
				SetPrivateField(handler, "_centerItemIndexFromScroll", 1);

				InvokePrivateMethod(handler, "OnScrollViewerPointerWheelChanged", scrollViewer, null);

				Assert.Null(GetPrivateField<object>(handler, "_collectionCurrentItemOverride"));
				Assert.False(GetPrivateField<bool>(handler, "_isCollectionChanged"));
				Assert.False(GetPrivateField<bool>(handler, "_isCollectionChangeScrollPending"));
				Assert.Equal(-1, GetPrivateField<int>(handler, "_centerItemIndexFromScroll"));
				Assert.False(carouselView.IsDragging);
			});
		}

		[Fact]
		public async Task SupersededCollectionChangeDoesNotLeaveStaleCurrentItemOverride()
		{
			SetupBuilder();
			var firstItem = new object();
			var secondItem = new object();
			var thirdItem = new object();
			var items = new ObservableCollection<object> { firstItem, secondItem, thirdItem };
			var carouselView = CreateCarouselView(items, SnapPointsType.MandatorySingle, loop: false);
			carouselView.ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset;
			CarouselViewHandler carouselViewHandler = null;
			bool collectionChangeSuperseded = false;
			carouselView.CurrentItemChanged += (_, args) =>
			{
				if (!collectionChangeSuperseded && ReferenceEquals(args.CurrentItem, secondItem))
				{
					collectionChangeSuperseded = true;
					var collectionChangeVersion = GetPrivateField<int>(carouselViewHandler, "_collectionChangeVersion");
					SetPrivateField(carouselViewHandler, "_collectionChangeVersion", collectionChangeVersion + 1);
					carouselView.CurrentItem = thirdItem;
				}
			};

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carouselView, async handler =>
			{
				carouselViewHandler = handler;
				var scrollViewer = handler.PlatformView.GetChildren<WScrollViewer>().Single();
				await WaitForInitialPositionAsync(handler, scrollViewer);

				items.RemoveAt(0);
				await DrainDispatcherQueueAsync(scrollViewer);

				Assert.True(collectionChangeSuperseded);
				Assert.Equal(1, carouselView.Position);
				Assert.Same(thirdItem, carouselView.CurrentItem);
				Assert.Null(GetPrivateField<object>(handler, "_collectionCurrentItemOverride"));

				handler.SetPositionFromScroll(0);

				Assert.Equal(0, carouselView.Position);
				Assert.Same(secondItem, carouselView.CurrentItem);
			});
		}

		[Fact]
		public async Task CollectionChangePreservesSynchronousCurrentItemOverride()
		{
			SetupBuilder();
			var firstItem = new object();
			var replacementItem = new object();
			var overrideItem = new object();
			var items = new ObservableCollection<object> { firstItem, replacementItem, overrideItem };
			var carouselView = CreateCarouselView(items, SnapPointsType.MandatorySingle, loop: false);
			carouselView.ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset;

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carouselView, async handler =>
			{
				var scrollViewer = handler.PlatformView.GetChildren<WScrollViewer>().Single();
				await WaitForInitialPositionAsync(handler, scrollViewer);
				int scrollToRequests = 0;
				ScrollToRequestEventArgs scrollToRequest = null;
				carouselView.ScrollToRequested += (_, args) =>
				{
					scrollToRequests++;
					scrollToRequest = args;
				};

				carouselView.CurrentItemChanged += (_, args) =>
				{
					if (ReferenceEquals(args.CurrentItem, replacementItem))
						carouselView.CurrentItem = overrideItem;
				};

				items.RemoveAt(0);
				Assert.Equal(1, carouselView.Position);
				Assert.Same(overrideItem, carouselView.CurrentItem);
				await WaitForCenteredPositionAsync(handler, scrollViewer, logicalPosition: 1);

				Assert.Equal(1, carouselView.Position);
				Assert.Same(overrideItem, carouselView.CurrentItem);
				await AssertEventually(
					() => scrollToRequests == 1,
					timeout: 2000,
					message: "The deferred current-item override did not request its final centered scroll.");
				Assert.Equal(1, scrollToRequests);
				Assert.Equal(ScrollToMode.Position, scrollToRequest.Mode);
				Assert.Equal(1, scrollToRequest.Index);
				Assert.Equal(ScrollToPosition.Center, scrollToRequest.ScrollToPosition);
				Assert.False(scrollToRequest.IsAnimated);
			});
		}

		[Fact]
		public async Task CollectionChangePreservesCurrentItemOverrideFromPositionChanged()
		{
			SetupBuilder();
			var firstItem = new object();
			var secondItem = new object();
			var overrideItem = new object();
			var items = new ObservableCollection<object> { firstItem, secondItem, overrideItem };
			var carouselView = CreateCarouselView(items, SnapPointsType.MandatorySingle, loop: false);
			carouselView.ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset;

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carouselView, async handler =>
			{
				var scrollViewer = handler.PlatformView.GetChildren<WScrollViewer>().Single();
				await WaitForInitialPositionAsync(handler, scrollViewer);
				int overrideScrollToRequests = 0;
				ScrollToRequestEventArgs scrollToRequest = null;
				carouselView.ScrollToRequested += (_, args) =>
				{
					if (args.Mode == ScrollToMode.Position && args.Index == 3)
					{
						overrideScrollToRequests++;
						scrollToRequest = args;
					}
				};

				carouselView.PositionChanged += (_, args) =>
				{
					if (args.CurrentPosition == 1)
						carouselView.CurrentItem = overrideItem;
				};

				items.Insert(0, new object());
				await WaitForCenteredPositionAsync(handler, scrollViewer, logicalPosition: 3);

				Assert.Equal(3, carouselView.Position);
				Assert.Same(overrideItem, carouselView.CurrentItem);
				await AssertEventually(
					() => overrideScrollToRequests == 1,
					timeout: 2000,
					message: "The deferred current-item override did not request its final centered scroll.");
				Assert.Equal(1, overrideScrollToRequests);
				Assert.Equal(ScrollToMode.Position, scrollToRequest.Mode);
				Assert.Equal(3, scrollToRequest.Index);
				Assert.Equal(ScrollToPosition.Center, scrollToRequest.ScrollToPosition);
				Assert.False(scrollToRequest.IsAnimated);
			});
		}

		[Fact]
		public async Task CollectionOverrideScrollLandingBetweenItemsKeepsOverride()
		{
			SetupBuilder();
			var items = new ObservableCollection<object>(CreateItems());
			var carouselView = CreateCarouselView(items, SnapPointsType.MandatorySingle, loop: false);

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carouselView, async handler =>
			{
				var scrollViewer = handler.PlatformView.GetChildren<WScrollViewer>().Single();
				var initialPhysicalPosition = await WaitForInitialPositionAsync(handler, scrollViewer);
				var itemWidth = GetItemLength(
					GetItemContainer(handler, initialPhysicalPosition),
					ItemsLayoutOrientation.Horizontal);

				// Leave the override item partly visible and off center, as after a collection change.
				carouselView.ItemsLayout.SnapPointsAlignment = SnapPointsAlignment.Start;
				scrollViewer.HorizontalSnapPointsType = WSnapPointsType.None;
				await ChangeViewAndWaitForSettleAsync(scrollViewer, itemWidth * 2.6);
				carouselView.ItemsLayout.SnapPointsAlignment = SnapPointsAlignment.Center;
				scrollViewer.HorizontalSnapPointsType = WSnapPointsType.None;

				SetPrivateField(handler, "_isPositionUpdateFromCollection", true);
				try
				{
					carouselView.Position = 3;
				}
				finally
				{
					SetPrivateField(handler, "_isPositionUpdateFromCollection", false);
				}

				SetPrivateField(handler, "_isInternalPositionUpdate", true);
				try
				{
					carouselView.CurrentItem = items[3];
				}
				finally
				{
					SetPrivateField(handler, "_isInternalPositionUpdate", false);
				}

				// Stale native geometry makes the centered scroll land between items 1 and 2.
				int overrideScrollToRequests = 0;
				carouselView.ScrollToRequested += (_, args) =>
				{
					if (args.Mode == ScrollToMode.Position && args.Index == 3)
					{
						overrideScrollToRequests++;
						Assert.True(scrollViewer.ChangeView(itemWidth * 1.44, null, null, true));
					}
				};

				SetPrivateField(handler, "_collectionCurrentItemOverride", items[3]);
				InvokePrivateMethod(
					handler,
					"QueueCollectionCurrentItemOverrideScroll",
					items[3],
					3,
					GetPrivateField<int>(handler, "_collectionChangeVersion"));

				await AssertEventually(
					() => overrideScrollToRequests == 1,
					timeout: 2000,
					message: "The current-item override did not request its centered scroll.");
				await WaitForCenteredPositionAsync(handler, scrollViewer, logicalPosition: 3);
				await AssertEventually(
					() => GetPrivateField<object>(handler, "_collectionCurrentItemOverride") is null,
					timeout: 2000,
					message: "The current-item override was not released after its item was centered.");

				Assert.Equal(3, carouselView.Position);
				Assert.Same(items[3], carouselView.CurrentItem);
				Assert.Equal(1, overrideScrollToRequests);
			});
		}

		[Fact]
		public async Task CollectionChangePreservesPositionOverrideFromCurrentItemChanged()
		{
			SetupBuilder();
			var firstItem = new object();
			var secondItem = new object();
			var overrideItem = new object();
			var items = new ObservableCollection<object> { firstItem, secondItem, overrideItem };
			var carouselView = CreateCarouselView(items, SnapPointsType.MandatorySingle, loop: false);
			carouselView.ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset;

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carouselView, async handler =>
			{
				var scrollViewer = handler.PlatformView.GetChildren<WScrollViewer>().Single();
				await WaitForInitialPositionAsync(handler, scrollViewer);

				carouselView.CurrentItemChanged += (_, args) =>
				{
					if (ReferenceEquals(args.CurrentItem, secondItem))
						carouselView.Position = 1;
				};

				items.RemoveAt(0);
				await WaitForCenteredPositionAsync(handler, scrollViewer, logicalPosition: 1);

				Assert.Equal(1, carouselView.Position);
				Assert.Same(overrideItem, carouselView.CurrentItem);
			});
		}

		[Fact]
		public async Task CollectionChangePreservesPositionOverrideFromPositionChanged()
		{
			SetupBuilder();
			var firstItem = new object();
			var secondItem = new object();
			var thirdItem = new object();
			var items = new ObservableCollection<object> { firstItem, secondItem, thirdItem };
			var carouselView = CreateCarouselView(items, SnapPointsType.MandatorySingle, loop: false);
			carouselView.ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset;

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carouselView, async handler =>
			{
				var scrollViewer = handler.PlatformView.GetChildren<WScrollViewer>().Single();
				await WaitForInitialPositionAsync(handler, scrollViewer);

				carouselView.PositionChanged += (_, args) =>
				{
					if (args.CurrentPosition == 1)
						carouselView.Position = 2;
				};

				items.Insert(0, new object());
				await WaitForCenteredPositionAsync(handler, scrollViewer, logicalPosition: 2);

				Assert.Equal(2, carouselView.Position);
				Assert.Same(secondItem, carouselView.CurrentItem);
			});
		}

		[Fact]
		public async Task CompletedCollectionOverrideDoesNotSuppressLaterCurrentItemUpdate()
		{
			SetupBuilder();
			var firstItem = new object();
			var replacementItem = new object();
			var overrideItem = new object();
			var items = new ObservableCollection<object> { firstItem, replacementItem, overrideItem };
			var carouselView = CreateCarouselView(items, SnapPointsType.MandatorySingle, loop: false);
			carouselView.ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset;

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carouselView, async handler =>
			{
				var scrollViewer = handler.PlatformView.GetChildren<WScrollViewer>().Single();
				await WaitForInitialPositionAsync(handler, scrollViewer);
				int overrideScrollToRequests = 0;
				carouselView.ScrollToRequested += (_, args) =>
				{
					if (args.Mode == ScrollToMode.Position && args.Index == 1)
						overrideScrollToRequests++;
				};

				bool overrideApplied = false;
				carouselView.CurrentItemChanged += (_, args) =>
				{
					if (!overrideApplied && ReferenceEquals(args.CurrentItem, replacementItem))
					{
						overrideApplied = true;
						carouselView.CurrentItem = overrideItem;
					}
				};

				items.RemoveAt(0);
				await WaitForCenteredPositionAsync(handler, scrollViewer, logicalPosition: 1);
				await AssertEventually(
					() => overrideScrollToRequests == 1,
					timeout: 2000,
					message: "The completed current-item override did not request its final centered scroll.");
				Assert.Equal(1, overrideScrollToRequests);

				handler.SetPositionFromScroll(0);
				Assert.Same(replacementItem, carouselView.CurrentItem);

				carouselView.CurrentItem = overrideItem;

				Assert.Equal(2, overrideScrollToRequests);
			});
		}

		[Fact]
		public async Task CollectionChangeDefersNewCurrentItemOverrideUntilNativeViewUpdates()
		{
			SetupBuilder();
			var firstItem = new object();
			var secondItem = new object();
			var overrideItem = new object();
			var items = new ObservableCollection<object> { firstItem, secondItem };
			var carouselView = CreateCarouselView(items, SnapPointsType.MandatorySingle, loop: false);
			carouselView.ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepItemsInView;

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carouselView, async handler =>
			{
				var scrollViewer = handler.PlatformView.GetChildren<WScrollViewer>().Single();
				await WaitForInitialPositionAsync(handler, scrollViewer);
				carouselView.Position = 1;
				await WaitForCenteredPositionAsync(handler, scrollViewer, logicalPosition: 1);
				await DrainDispatcherQueueAsync(scrollViewer);
				Assert.Same(secondItem, carouselView.CurrentItem);

				int overrideScrollToRequests = 0;
				ScrollToRequestEventArgs scrollToRequest = null;
				carouselView.ScrollToRequested += (_, args) =>
				{
					if (args.Mode == ScrollToMode.Position && args.Index == 2)
					{
						overrideScrollToRequests++;
						scrollToRequest = args;
					}
				};

				carouselView.CurrentItemChanged += (_, args) =>
				{
					if (ReferenceEquals(args.CurrentItem, firstItem))
					{
						carouselView.CurrentItem = overrideItem;
					}
				};

				items.Add(overrideItem);
				Assert.Equal(0, overrideScrollToRequests);
				handler.SetPositionFromScroll(1);
				Assert.Equal(2, carouselView.Position);
				Assert.Same(overrideItem, carouselView.CurrentItem);
				await WaitForCenteredPositionAsync(handler, scrollViewer, logicalPosition: 2);

				Assert.Equal(2, carouselView.Position);
				Assert.Same(overrideItem, carouselView.CurrentItem);
				await AssertEventually(
					() => overrideScrollToRequests == 1,
					timeout: 2000,
					message: "The realized current-item override did not request its final centered scroll.");
				Assert.Equal(1, overrideScrollToRequests);
				Assert.Equal(ScrollToMode.Position, scrollToRequest.Mode);
				Assert.Equal(2, scrollToRequest.Index);
				Assert.Equal(ScrollToPosition.Center, scrollToRequest.ScrollToPosition);
				Assert.False(scrollToRequest.IsAnimated);
			});
		}

		[Fact]
		public async Task LoopedVisibleCollectionOverrideDoesNotEnterRealizationRetry()
		{
			SetupBuilder();
			var items = new ObservableCollection<object>(CreateItems());
			var carouselView = CreateCarouselView(items, SnapPointsType.MandatorySingle, loop: true);

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carouselView, async handler =>
			{
				var scrollViewer = handler.PlatformView.GetChildren<WScrollViewer>().Single();
				await WaitForInitialPositionAsync(handler, scrollViewer);
				var loopableCollectionView = GetPrivateField<object>(handler, "_loopableCollectionView");
				await WaitForSettleAsync(scrollViewer, () =>
				{
					SetPrivateProperty(loopableCollectionView, "CenterMode", true);
					try
					{
						handler.PlatformView.ScrollIntoView(handler.PlatformView.Items[2]);
					}
					finally
					{
						SetPrivateProperty(loopableCollectionView, "CenterMode", false);
					}
				});

				bool IsOverrideVisibleInHighRange()
				{
					handler.PlatformView.UpdateLayout();
					if (handler.PlatformView.ItemsPanelRoot is not Microsoft.UI.Xaml.Controls.ItemsStackPanel itemsPanel)
					{
						return false;
					}

					for (int index = itemsPanel.FirstVisibleIndex; index <= itemsPanel.LastVisibleIndex; index++)
					{
						if (index > 1000 && index % items.Count == 2)
						{
							return true;
						}
					}

					return false;
				}

				await AssertEventually(
				 IsOverrideVisibleInHighRange,
				 timeout: 3000,
				 message: "The looped collection did not move to its high physical range.");

				SetPrivateField(handler, "_isPositionUpdateFromCollection", true);
				try
				{
					carouselView.Position = 2;
				}
				finally
				{
					SetPrivateField(handler, "_isPositionUpdateFromCollection", false);
				}

				SetPrivateField(handler, "_isInternalPositionUpdate", true);
				try
				{
					carouselView.CurrentItem = items[2];
				}
				finally
				{
					SetPrivateField(handler, "_isInternalPositionUpdate", false);
				}

				int overrideScrollToRequests = 0;
				bool exposedCenterMode = false;
				carouselView.ScrollToRequested += (_, args) =>
				{
					if (args.Mode == ScrollToMode.Position && args.Index == 2)
					{
						overrideScrollToRequests++;
						exposedCenterMode |= GetPrivateProperty<bool>(loopableCollectionView, "CenterMode");
					}
				};

				SetPrivateField(handler, "_collectionCurrentItemOverride", items[2]);
				InvokePrivateMethod(
					handler,
					"QueueCollectionCurrentItemOverrideScroll",
					items[2],
					2,
					GetPrivateField<int>(handler, "_collectionChangeVersion"));
				await DrainDispatcherQueueAsync(scrollViewer);

				Assert.Null(GetPrivateField<object>(handler, "_collectionCurrentItemOverride"));
				Assert.Equal(0, GetPrivateField<int>(handler, "_collectionCurrentItemOverrideRetryCount"));
				Assert.Equal(1, overrideScrollToRequests);
				Assert.False(exposedCenterMode);
				await AssertEventually(
				 IsOverrideVisibleInHighRange,
				 timeout: 3000,
				 message: "The centered override left the looped collection's high physical range.");
			});
		}

		[Fact]
		public async Task UnrealizedCollectionOverrideStopsWaitingAfterBoundedRetries()
		{
			SetupBuilder();
			var items = CreateItems();
			var carouselView = CreateCarouselView(items, SnapPointsType.MandatorySingle, loop: false);

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carouselView, async handler =>
			{
				var scrollViewer = handler.PlatformView.GetChildren<WScrollViewer>().Single();
				await WaitForInitialPositionAsync(handler, scrollViewer);
				var pendingItem = new object();
				carouselView.CurrentItem = pendingItem;
				SetPrivateField(handler, "_collectionCurrentItemOverride", pendingItem);

				InvokePrivateMethod(
					handler,
					"QueueCollectionCurrentItemOverrideScroll",
					pendingItem,
					carouselView.Position,
					GetPrivateField<int>(handler, "_collectionChangeVersion"));

				await AssertEventually(
					() => GetPrivateField<object>(handler, "_collectionCurrentItemOverride") is null,
					timeout: 2000,
					message: "The unrealized current-item override remained subscribed after bounded retries.");

				Assert.Null(GetPrivateField<object>(handler, "_collectionCurrentItemOverride"));
				Assert.Null(GetPrivateField<object>(handler, "_collectionCurrentItemOverrideItems"));
			});
		}

		[Fact]
		public async Task NativeItemsChangeDoesNotResetCollectionOverrideRetryBudget()
		{
			SetupBuilder();
			var carouselView = CreateCarouselView(CreateItems(), SnapPointsType.MandatorySingle, loop: false);

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carouselView, async handler =>
			{
				var scrollViewer = handler.PlatformView.GetChildren<WScrollViewer>().Single();
				await WaitForInitialPositionAsync(handler, scrollViewer);
				var pendingItem = new object();
				carouselView.CurrentItem = pendingItem;
				SetPrivateField(handler, "_collectionCurrentItemOverride", pendingItem);

				InvokePrivateMethod(
					handler,
					"QueueCollectionCurrentItemOverrideScroll",
					pendingItem,
					carouselView.Position,
					GetPrivateField<int>(handler, "_collectionChangeVersion"));
				SetPrivateField(handler, "_collectionCurrentItemOverrideRetryCount", 7);

				InvokePrivateMethod(
					handler,
					"OnCollectionCurrentItemOverrideItemsChanged",
					GetPrivateField<object>(handler, "_collectionCurrentItemOverrideItems"),
					null);

				Assert.Equal(7, GetPrivateField<int>(handler, "_collectionCurrentItemOverrideRetryCount"));
				InvokePrivateMethod(handler, "ClearCollectionCurrentItemOverride");
			});
		}

		[Fact]
		public async Task CollectionOverrideRetriesReuseDispatcherTimer()
		{
			SetupBuilder();
			var carouselView = CreateCarouselView(CreateItems(), SnapPointsType.MandatorySingle, loop: false);

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carouselView, async handler =>
			{
				var scrollViewer = handler.PlatformView.GetChildren<WScrollViewer>().Single();
				await WaitForInitialPositionAsync(handler, scrollViewer);

				InvokePrivateMethod(handler, "ScheduleCollectionCurrentItemOverrideRetry");
				var firstTimer = GetPrivateField<object>(handler, "_collectionCurrentItemOverrideRetryTimer");
				InvokePrivateMethod(handler, "ScheduleCollectionCurrentItemOverrideRetry");
				var secondTimer = GetPrivateField<object>(handler, "_collectionCurrentItemOverrideRetryTimer");

				Assert.Same(firstTimer, secondTimer);
				InvokePrivateMethod(handler, "ClearCollectionCurrentItemOverride");
			});
		}

		[Fact]
		public async Task ReplacingCurrentItemDoesNotRequestNativeScroll()
		{
			SetupBuilder();
			var items = new ObservableCollection<object>(CreateItems());
			var carouselView = CreateCarouselView(items, SnapPointsType.MandatorySingle, loop: false);
			carouselView.ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset;

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carouselView, async handler =>
			{
				var scrollViewer = handler.PlatformView.GetChildren<WScrollViewer>().Single();
				await WaitForInitialPositionAsync(handler, scrollViewer);
				int scrollToRequests = 0;
				carouselView.ScrollToRequested += (_, _) => scrollToRequests++;

				var replacementItem = new object();
				items[0] = replacementItem;
				await DrainDispatcherQueueAsync(scrollViewer);

				Assert.Equal(0, carouselView.Position);
				Assert.Same(replacementItem, carouselView.CurrentItem);
				Assert.Equal(0, scrollToRequests);
			});
		}

		[Fact]
		public async Task CollectionChangePreservesDuplicateCurrentItemPosition()
		{
			SetupBuilder();
			var sharedItem = new object();
			var items = new ObservableCollection<object> { sharedItem, sharedItem, new object() };
			var carouselView = CreateCarouselView(items, SnapPointsType.MandatorySingle, loop: false);
			carouselView.ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset;

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carouselView, async handler =>
			{
				var scrollViewer = handler.PlatformView.GetChildren<WScrollViewer>().Single();
				var initialPhysicalPosition = await WaitForInitialPositionAsync(handler, scrollViewer);

				scrollViewer.HorizontalSnapPointsType = WSnapPointsType.None;
				var itemWidth = GetItemLength(
					GetItemContainer(handler, initialPhysicalPosition),
					ItemsLayoutOrientation.Horizontal);
				var targetOffset = scrollViewer.HorizontalOffset + itemWidth * 0.5 + 1;
				await ChangeViewAndWaitForSettleAsync(scrollViewer, targetOffset);

				Assert.Equal(1, carouselView.Position);
				Assert.Same(sharedItem, carouselView.CurrentItem);

				items.RemoveAt(2);
				// Recentering is queued only after the native ViewChanged that follows the removal,
				// so a single dispatcher drain can observe the pre-recenter offset.
				var centeredPhysicalPosition = await WaitForCenteredPositionAsync(handler, scrollViewer, logicalPosition: 1);

				Assert.Equal(1, carouselView.Position);
				Assert.Same(sharedItem, carouselView.CurrentItem);
				Assert.Equal(initialPhysicalPosition + 1, centeredPhysicalPosition);
				Assert.InRange(GetHorizontalCenterError(handler, scrollViewer, initialPhysicalPosition + 1), 0, 1);
			});
		}

		[Fact]
		public async Task CollectionResetWithStalePositionDoesNotCrash()
		{
			SetupBuilder();
			var items = new ResettableObservableCollection<object>(CreateItems());
			var carouselView = CreateCarouselView(items, SnapPointsType.MandatorySingle, loop: false);
			carouselView.ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset;

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carouselView, async handler =>
			{
				var scrollViewer = handler.PlatformView.GetChildren<WScrollViewer>().Single();
				await WaitForInitialPositionAsync(handler, scrollViewer);

				carouselView.Position = 4;
				Assert.Equal(4, carouselView.Position);

				items.Reset(new object(), new object());
				await DrainDispatcherQueueAsync(scrollViewer);

				Assert.NotNull(handler.PlatformView);
			});
		}

		[Fact]
		public async Task NativeScrollWithNullItemsLayoutUpdatesSelectionWithoutCrash()
		{
			SetupBuilder();
			var items = CreateItems();
			var carouselView = CreateCarouselView(items, SnapPointsType.MandatorySingle, loop: false);

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carouselView, async handler =>
			{
				var scrollViewer = handler.PlatformView.GetChildren<WScrollViewer>().Single();
				await WaitForInitialPositionAsync(handler, scrollViewer);

				carouselView.ItemsLayout = null;
				carouselView.SendScrolled(new ItemsViewScrolledEventArgs
				{
					CenterItemIndex = 1,
					HorizontalDelta = 100,
				});

				Assert.Equal(1, carouselView.Position);
				Assert.Same(items[1], carouselView.CurrentItem);
			});
		}

		[Fact]
		public async Task TerminalCenterIndexUpdatesSelectionWhenGeometryIsUnavailable()
		{
			SetupBuilder();
			var items = CreateItems();
			var carouselView = CreateCarouselView(items, SnapPointsType.MandatorySingle, loop: false);

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carouselView, async handler =>
			{
				var scrollViewer = handler.PlatformView.GetChildren<WScrollViewer>().Single();
				await WaitForInitialPositionAsync(handler, scrollViewer);

				int scrollToRequests = 0;
				carouselView.ScrollToRequested += (_, _) => scrollToRequests++;

				SetPrivateField<WScrollViewer>(handler, "_scrollViewer", null);
				try
				{
					handler.CenterCarouselItem(1);
				}
				finally
				{
					SetPrivateField(handler, "_scrollViewer", scrollViewer);
				}

				Assert.Equal(1, carouselView.Position);
				Assert.Same(items[1], carouselView.CurrentItem);
				Assert.Equal(0, scrollToRequests);
			});
		}

		[Fact]
		public void ForwardTieBreakDoesNotCompoundAcrossCandidates()
		{
			var distances = new[] { 0d, 0.9d, 1.8d, 2.7d };
			var closestDistance = double.MaxValue;
			int selectedIndex = -1;

			for (int index = 0; index < distances.Length; index++)
			{
				if (CarouselViewHandler.TrySelectCandidate(distances[index], ref closestDistance, true))
					selectedIndex = index;
			}

			Assert.Equal(1, selectedIndex);
			Assert.Equal(0, closestDistance);
		}

		[Fact]
		public async Task ConflictingNativeSnapCoercionDoesNotRepeatRecentering()
		{
			SetupBuilder();
			var items = CreateItems();
			var carouselView = CreateCarouselView(items, SnapPointsType.MandatorySingle, loop: true);

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carouselView, async handler =>
			{
				var scrollViewer = handler.PlatformView.GetChildren<WScrollViewer>().Single();
				var initialPhysicalPosition = await WaitForInitialPositionAsync(handler, scrollViewer);

				carouselView.ItemsLayout.SnapPointsAlignment = SnapPointsAlignment.Start;
				scrollViewer.HorizontalSnapPointsType = WSnapPointsType.None;
				var (targetOffset, itemWidth) = await PrimeNativeScrollAsync(handler, scrollViewer, initialPhysicalPosition);
				carouselView.ItemsLayout.SnapPointsAlignment = SnapPointsAlignment.Center;
				scrollViewer.HorizontalSnapPointsType = WSnapPointsType.None;
				var conflictingOffset = targetOffset + itemWidth * 0.5 + 1;

				int terminalEvents = 0;
				int coercions = 0;
				int lastCoercedAttempt = 0;
				bool observedRecenteringDrag = false;
				void CountTerminalEvents(object sender, Microsoft.UI.Xaml.Controls.ScrollViewerViewChangedEventArgs args)
				{
					if (!args.IsIntermediate)
						terminalEvents++;
				}

				void ObserveRecenteringDrag(object sender, System.ComponentModel.PropertyChangedEventArgs args)
				{
					if (args.PropertyName == nameof(CarouselView.IsDragging)
						&& GetPrivateField<bool>(handler, "_isRecentering")
						&& carouselView.IsDragging)
					{
						observedRecenteringDrag = true;
					}
				}

				void CoerceRecentering(object sender, Microsoft.UI.Xaml.Controls.ScrollViewerViewChangingEventArgs args)
				{
					var attempt = GetPrivateField<int>(handler, "_recenteringAttemptCount");
					if (!GetPrivateField<bool>(handler, "_isRecentering")
						|| attempt <= lastCoercedAttempt)
					{
						return;
					}

					lastCoercedAttempt = attempt;
					var coercedOffset = conflictingOffset + (attempt == 1 ? -20 : 20);
					coercions++;
					Assert.False(carouselView.IsDragging);
					Assert.False(carouselView.IsScrolling);
					Assert.True(scrollViewer.ChangeView(coercedOffset, null, null, true));
				}

				scrollViewer.ViewChanged += CountTerminalEvents;
				scrollViewer.ViewChanging += CoerceRecentering;
				carouselView.PropertyChanged += ObserveRecenteringDrag;
				try
				{
					await ChangeViewAndWaitForSettleAsync(
						scrollViewer,
						conflictingOffset);
				}
				finally
				{
					scrollViewer.ViewChanged -= CountTerminalEvents;
					scrollViewer.ViewChanging -= CoerceRecentering;
					carouselView.PropertyChanged -= ObserveRecenteringDrag;
				}

				var recenteringAttemptCount = GetPrivateField<int>(handler, "_recenteringAttemptCount");
				Assert.True(
					recenteringAttemptCount == 2,
					$"Expected two bounded recenter attempts. Attempts={recenteringAttemptCount}, " +
					$"TerminalEvents={terminalEvents}, HorizontalOffset={scrollViewer.HorizontalOffset}, " +
					$"TargetOffset={targetOffset}, ItemWidth={itemWidth}, " +
					$"CenterError={GetHorizontalCenterError(handler, scrollViewer, initialPhysicalPosition)}.");
				Assert.Equal(2, coercions);
				Assert.False(observedRecenteringDrag);
				Assert.InRange(terminalEvents, 3, 6);
			});
		}

		[Fact]
		public async Task DisconnectFromPositionChangedDuringCenteringDoesNotCrash()
		{
			SetupBuilder();
			var items = CreateItems();
			var carouselView = CreateCarouselView(items, SnapPointsType.MandatorySingle, loop: false);

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carouselView, async handler =>
			{
				var scrollViewer = handler.PlatformView.GetChildren<WScrollViewer>().Single();
				var initialPhysicalPosition = await WaitForInitialPositionAsync(handler, scrollViewer);

				carouselView.ItemsLayout.SnapPointsAlignment = SnapPointsAlignment.Start;
				scrollViewer.HorizontalSnapPointsType = WSnapPointsType.None;
				var (targetOffset, itemWidth) = await PrimeNativeScrollAsync(handler, scrollViewer, initialPhysicalPosition);
				await ChangeViewAndWaitForSettleAsync(scrollViewer, targetOffset + itemWidth * 0.5 + 1);
				Assert.Equal(1, carouselView.Position);
				await ChangeViewAndWaitForSettleAsync(
					scrollViewer,
					GetCenteredOffset(
						handler,
						scrollViewer,
						initialPhysicalPosition + 1,
						ItemsLayoutOrientation.Horizontal));

				SetPrivateField(handler, "_isInternalPositionUpdate", true);
				try
				{
					carouselView.Position = 0;
				}
				finally
				{
					SetPrivateField(handler, "_isInternalPositionUpdate", false);
				}

				carouselView.ItemsLayout.SnapPointsAlignment = SnapPointsAlignment.Center;
				bool disconnected = false;
				carouselView.PositionChanged += (_, args) =>
				{
					if (args.CurrentPosition != 1)
						return;

					disconnected = true;
					((IElementHandler)handler).DisconnectHandler();
				};

				handler.CenterCarouselItem(initialPhysicalPosition + 1);

				Assert.True(disconnected);
				Assert.Null(((IElementHandler)handler).VirtualView);
			});
		}

		[Fact]
		public async Task DisconnectFromCurrentItemChangedDuringNativeScrollDoesNotCrash()
		{
			SetupBuilder();
			var items = CreateItems();
			var carouselView = CreateCarouselView(items, SnapPointsType.MandatorySingle, loop: false);

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carouselView, async handler =>
			{
				var scrollViewer = handler.PlatformView.GetChildren<WScrollViewer>().Single();
				await WaitForInitialPositionAsync(handler, scrollViewer);
				bool disconnected = false;
				carouselView.CurrentItemChanged += (_, args) =>
				{
					if (!ReferenceEquals(args.CurrentItem, items[1]))
						return;

					disconnected = true;
					((IElementHandler)handler).DisconnectHandler();
				};

				handler.SetPositionFromScroll(1);

				Assert.True(disconnected);
				Assert.Null(((IElementHandler)handler).VirtualView);
			});
		}

		[Fact]
		public async Task NestedNativeScrollRestoresOuterPositionAttribution()
		{
			SetupBuilder();
			var carouselView = CreateCarouselView(CreateItems(), SnapPointsType.MandatorySingle, loop: false);

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carouselView, async handler =>
			{
				var scrollViewer = handler.PlatformView.GetChildren<WScrollViewer>().Single();
				await WaitForInitialPositionAsync(handler, scrollViewer);
				SetPrivateField(handler, "_positionUpdateFromScroll", 1);

				handler.SetPositionFromScroll(2);

				Assert.Equal(1, GetPrivateField<int>(handler, "_positionUpdateFromScroll"));
				Assert.Equal(2, carouselView.Position);
			});
		}

		[Fact]
		public async Task DisconnectClearsTransientScrollState()
		{
			SetupBuilder();
			var carouselView = CreateCarouselView(CreateItems(), SnapPointsType.MandatorySingle, loop: false);

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carouselView, handler =>
			{
				SetPrivateField(handler, "_positionUpdateFromScroll", 1);
				SetPrivateField(handler, "_isPositionUpdateFromCollection", true);
				SetPrivateField(handler, "_hasCurrentItemUpdateFromScroll", true);
				SetPrivateField(handler, "_currentItemUpdateFromScroll", new object());
				SetPrivateField(handler, "_hasCurrentItemUpdateFromCollection", true);
				SetPrivateField(handler, "_currentItemUpdateFromCollection", new object());
				SetPrivateField(handler, "_collectionCurrentItemOverride", new object());
				SetPrivateField(handler, "_collectionItemsSource", new ArrayList());
				SetPrivateField(handler, "_isRecentering", true);
				SetPrivateField(handler, "_recenteringHorizontalOffset", 10d);
				SetPrivateField(handler, "_recenteringVerticalOffset", 20d);
				SetPrivateField(handler, "_failedRecenteringOffset", (WPoint?)new WPoint(1, 2));
				SetPrivateField(handler, "_failedRecenteringTarget", (WPoint?)new WPoint(3, 4));
				SetPrivateField(handler, "_recenteringAttemptCount", 2);
				SetPrivateField(handler, "_isScrollingForward", true);
				SetPrivateField(handler, "_centerItemIndexFromScroll", 1);
				SetPrivateField(handler, "_centerRequestVersion", 1);
				SetPrivateField(handler, "_gotoPosition", 1);
				SetPrivateField(handler, "_isCollectionChanged", true);
				SetPrivateField(handler, "_isCollectionChangeScrollPending", true);
				SetPrivateField(handler, "_collectionChangeVersion", 1);
				SetPrivateField(handler, "_isPointerPressed", true);
				SetPrivateField(handler, "_isCarouselViewReady", true);
				SetPrivateField(handler, "_currentSize", new WSize(100, 100));
				SetPrivateProperty(handler, "InitialPositionSet", true);
				var loopableCollectionView = GetPrivateField<object>(handler, "_loopableCollectionView");
				InvokePrivateMethod(handler, "ScheduleCollectionCurrentItemOverrideRetry");
				var collectionOverrideRetryTimer =
					GetPrivateField<object>(handler, "_collectionCurrentItemOverrideRetryTimer");
				Assert.NotNull(loopableCollectionView);
				Assert.NotNull(collectionOverrideRetryTimer);

				((IElementHandler)handler).DisconnectHandler();

				Assert.Equal(-1, GetPrivateField<int>(handler, "_positionUpdateFromScroll"));
				Assert.False(GetPrivateField<bool>(handler, "_isPositionUpdateFromCollection"));
				Assert.False(GetPrivateField<bool>(handler, "_hasCurrentItemUpdateFromScroll"));
				Assert.Null(GetPrivateField<object>(handler, "_currentItemUpdateFromScroll"));
				Assert.False(GetPrivateField<bool>(handler, "_hasCurrentItemUpdateFromCollection"));
				Assert.Null(GetPrivateField<object>(handler, "_currentItemUpdateFromCollection"));
				Assert.Null(GetPrivateField<object>(handler, "_collectionCurrentItemOverride"));
				Assert.Null(GetPrivateField<IList>(handler, "_collectionItemsSource"));
				Assert.False(GetPrivateField<bool>(handler, "_isRecentering"));
				Assert.Equal(0, GetPrivateField<double>(handler, "_recenteringHorizontalOffset"));
				Assert.Equal(0, GetPrivateField<double>(handler, "_recenteringVerticalOffset"));
				Assert.Null(GetPrivateField<WPoint?>(handler, "_failedRecenteringOffset"));
				Assert.Null(GetPrivateField<WPoint?>(handler, "_failedRecenteringTarget"));
				Assert.Equal(0, GetPrivateField<int>(handler, "_recenteringAttemptCount"));
				Assert.False(GetPrivateField<bool>(handler, "_isScrollingForward"));
				Assert.Equal(-1, GetPrivateField<int>(handler, "_centerItemIndexFromScroll"));
				Assert.Equal(2, GetPrivateField<int>(handler, "_centerRequestVersion"));
				Assert.Equal(-1, GetPrivateField<int>(handler, "_gotoPosition"));
				Assert.False(GetPrivateField<bool>(handler, "_isCollectionChanged"));
				Assert.False(GetPrivateField<bool>(handler, "_isCollectionChangeScrollPending"));
				Assert.Equal(2, GetPrivateField<int>(handler, "_collectionChangeVersion"));
				Assert.False(GetPrivateField<bool>(handler, "_isPointerPressed"));
				Assert.False(GetPrivateField<bool>(handler, "_isCarouselViewReady"));
				Assert.Equal(default, GetPrivateField<WSize>(handler, "_currentSize"));
				Assert.False(GetPrivateProperty<bool>(handler, "InitialPositionSet"));
				Assert.Null(GetPrivateField<object>(handler, "_loopableCollectionView"));
				Assert.Null(GetPrivateField<object>(handler, "_collectionCurrentItemOverrideRetryTimer"));

				return Task.CompletedTask;
			});
		}

		static object[] CreateItems() =>
			[new object(), new object(), new object(), new object(), new object()];

		sealed class ResettableObservableCollection<T> : ObservableCollection<T>
		{
			public ResettableObservableCollection(IEnumerable items)
			{
				foreach (T item in items)
					Items.Add(item);
			}

			public void Reset(params T[] items)
			{
				Items.Clear();
				foreach (var item in items)
					Items.Add(item);

				OnCollectionChanged(new System.Collections.Specialized.NotifyCollectionChangedEventArgs(
					System.Collections.Specialized.NotifyCollectionChangedAction.Reset));
			}
		}

		static CarouselView CreateCarouselView(
			IEnumerable items,
			SnapPointsType snapPointsType,
			bool loop,
			ItemsLayoutOrientation orientation = ItemsLayoutOrientation.Horizontal)
		{
			return new CarouselView
			{
				HeightRequest = 200,
				IsScrollAnimated = true,
				ItemTemplate = new DataTemplate(() => new Grid { new Label() }),
				ItemsLayout = new LinearItemsLayout(orientation)
				{
					SnapPointsAlignment = SnapPointsAlignment.Center,
					SnapPointsType = snapPointsType,
				},
				Loop = loop,
				ItemsSource = items,
				WidthRequest = 400,
			};
		}

		static async Task<int> WaitForInitialPositionAsync(CarouselViewHandler handler, WScrollViewer scrollViewer)
		{
			var orientation = handler.VirtualView.ItemsLayout.Orientation;
			bool nativeViewReady = await Wait(
				() =>
				{
					handler.PlatformView.UpdateLayout();
					return GetViewportLength(scrollViewer, orientation) > 0
						&& handler.PlatformView.Items.Count > 0
						&& handler.PlatformView.ItemsPanelRoot is Microsoft.UI.Xaml.Controls.ItemsStackPanel itemsPanel
						&& itemsPanel.FirstVisibleIndex >= 0
						&& handler.PlatformView.ContainerFromIndex(itemsPanel.FirstVisibleIndex) is WFrameworkElement container
						&& GetItemLength(container, orientation) > 0;
				},
				timeout: 10000);

			Assert.True(nativeViewReady, "CarouselView did not realize its initial native item.");
			return await WaitForCenteredPositionAsync(handler, scrollViewer, logicalPosition: 0);
		}

		static async Task<int> WaitForCenteredPositionAsync(
			CarouselViewHandler handler,
			WScrollViewer scrollViewer,
			int logicalPosition)
		{
			var orientation = handler.VirtualView.ItemsLayout.Orientation;
			bool isReady = await Wait(
				() =>
				{
					handler.PlatformView.UpdateLayout();
					return GetViewportLength(scrollViewer, orientation) > 0
						&& GetCenteredPhysicalPosition(handler, scrollViewer, logicalPosition) >= 0;
				},
				timeout: 3000);

			var physicalPosition = GetCenteredPhysicalPosition(handler, scrollViewer, logicalPosition);
			Assert.True(
				isReady,
				$"CarouselView did not finish its layout and centering. " +
				$"ViewportLength={GetViewportLength(scrollViewer, orientation)}, " +
				$"ScrollableLength={GetScrollableLength(scrollViewer, orientation)}, " +
				$"Offset={GetOffset(scrollViewer, orientation)}, " +
				$"Position={handler.VirtualView.Position}, PhysicalPosition={physicalPosition}, " +
				$"NativeState={GetNativeLayoutState(handler, scrollViewer, orientation)}.");

			return physicalPosition;
		}

		static string GetNativeLayoutState(
			CarouselViewHandler handler,
			WScrollViewer scrollViewer,
			ItemsLayoutOrientation orientation)
		{
			var itemsPanel = handler.PlatformView.ItemsPanelRoot as Microsoft.UI.Xaml.Controls.ItemsStackPanel;
			var containers = Enumerable.Range(0, handler.PlatformView.Items.Count)
				.Select(index =>
				{
					if (handler.PlatformView.ContainerFromIndex(index) is not WFrameworkElement container)
						return $"{index}:unrealized";

					return $"{index}:length={GetItemLength(container, orientation)},center={GetCenteredOffset(handler, scrollViewer, index, orientation)}";
				});

			return $"Items={handler.PlatformView.Items.Count},Source={handler.VirtualView.ItemsSource.Cast<object>().Count()}," +
				$"Visible={itemsPanel?.FirstVisibleIndex}-{itemsPanel?.LastVisibleIndex}," +
				$"Containers=[{string.Join(";", containers)}]";
		}

		static Task ChangeViewAndWaitForSettleAsync(
			WScrollViewer scrollViewer,
			double offset,
			ItemsLayoutOrientation orientation = ItemsLayoutOrientation.Horizontal,
			bool disableAnimation = true)
		{
			return WaitForSettleAsync(
				scrollViewer,
				() => Assert.True(
					ChangeView(scrollViewer, offset, orientation, disableAnimation),
					"Native ScrollViewer rejected the requested offset."));
		}

		static async Task WaitForSettleAsync(WScrollViewer scrollViewer, Action action)
		{
			var settled = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
			int terminalViewChangedVersion = 0;
			int viewChangingVersion = 0;

			void OnViewChanging(object sender, Microsoft.UI.Xaml.Controls.ScrollViewerViewChangingEventArgs args) =>
				viewChangingVersion++;

			void OnViewChanged(object sender, Microsoft.UI.Xaml.Controls.ScrollViewerViewChangedEventArgs args)
			{
				if (args.IsIntermediate)
					return;

				int observedVersion = ++terminalViewChangedVersion;
				_ = CompleteAfterQuietPeriodAsync(observedVersion, viewChangingVersion);
			}

			async Task CompleteAfterQuietPeriodAsync(int observedVersion, int observedViewChangingVersion)
			{
				await Task.Delay(100);
				await DrainDispatcherQueueAsync(scrollViewer);

				// The handler recenters from a low-priority callback that can run at the end of the quiet
				// period. Its ChangeView raises ViewChanging synchronously, so a newer ViewChanging means a
				// scroll is still in flight; its terminal ViewChanged restarts the quiet period.
				if (observedVersion == terminalViewChangedVersion
					&& observedViewChangingVersion == viewChangingVersion)
				{
					settled.TrySetResult(true);
				}
			}

			scrollViewer.ViewChanging += OnViewChanging;
			scrollViewer.ViewChanged += OnViewChanged;
			try
			{
				action();
				await settled.Task.WaitAsync(TimeSpan.FromSeconds(3));
			}
			finally
			{
				scrollViewer.ViewChanging -= OnViewChanging;
				scrollViewer.ViewChanged -= OnViewChanged;
			}
		}

		static async Task<(double Offset, double ItemWidth)> PrimeNativeScrollAsync(
			CarouselViewHandler handler,
			WScrollViewer scrollViewer,
			int initialPhysicalPosition)
		{
			var orientation = handler.VirtualView.ItemsLayout.Orientation;
			var itemLength = GetItemLength(GetItemContainer(handler, initialPhysicalPosition), orientation);
			var targetOffset = GetOffset(scrollViewer, orientation) + itemLength * 0.25;
			Assert.True(
				ChangeView(scrollViewer, targetOffset, orientation),
				"Native ScrollViewer rejected the initial wheel-equivalent offset.");

			await AssertEventually(
				() =>
				{
					handler.PlatformView.UpdateLayout();
					return Math.Abs(GetOffset(scrollViewer, orientation) - targetOffset) <= 1
						&& handler.PlatformView.ItemsPanelRoot is Microsoft.UI.Xaml.Controls.ItemsStackPanel itemsPanel
						&& itemsPanel.FirstVisibleIndex <= initialPhysicalPosition
						&& itemsPanel.LastVisibleIndex >= initialPhysicalPosition + 1;
				},
				timeout: 3000,
				message: "CarouselView did not realize the adjacent item after the native scroll.");

			return (targetOffset, itemLength);
		}

		static int GetCenteredPhysicalPosition(
			CarouselViewHandler handler,
			WScrollViewer scrollViewer,
			int logicalPosition)
		{
			if (handler.PlatformView.ItemsPanelRoot is not Microsoft.UI.Xaml.Controls.ItemsStackPanel itemsPanel)
				return -1;

			var itemCount = handler.VirtualView.ItemsSource.Cast<object>().Count();
			var orientation = handler.VirtualView.ItemsLayout.Orientation;
			for (int index = itemsPanel.FirstVisibleIndex; index <= itemsPanel.LastVisibleIndex; index++)
			{
				if (index >= 0
					&& itemCount > 0
					&& index % itemCount == logicalPosition
					&& handler.PlatformView.ContainerFromIndex(index) is WFrameworkElement container
					&& GetItemLength(container, orientation) > 0
					&& GetCenterError(handler, scrollViewer, index, orientation) <= 1)
				{
					return index;
				}
			}

			return -1;
		}

		static WFrameworkElement GetItemContainer(CarouselViewHandler handler, int index) =>
			Assert.IsType<Microsoft.UI.Xaml.Controls.ListViewItem>(handler.PlatformView.ContainerFromIndex(index));

		static double GetItemLength(WFrameworkElement container, ItemsLayoutOrientation orientation) =>
			orientation == ItemsLayoutOrientation.Horizontal ? container.ActualWidth : container.ActualHeight;

		static double GetViewportLength(WScrollViewer scrollViewer, ItemsLayoutOrientation orientation) =>
			orientation == ItemsLayoutOrientation.Horizontal ? scrollViewer.ViewportWidth : scrollViewer.ViewportHeight;

		static double GetScrollableLength(WScrollViewer scrollViewer, ItemsLayoutOrientation orientation) =>
			orientation == ItemsLayoutOrientation.Horizontal ? scrollViewer.ScrollableWidth : scrollViewer.ScrollableHeight;

		static double GetOffset(WScrollViewer scrollViewer, ItemsLayoutOrientation orientation) =>
			orientation == ItemsLayoutOrientation.Horizontal ? scrollViewer.HorizontalOffset : scrollViewer.VerticalOffset;

		static bool ChangeView(
			WScrollViewer scrollViewer,
			double offset,
			ItemsLayoutOrientation orientation,
			bool disableAnimation = true) =>
			scrollViewer.ChangeView(
				orientation == ItemsLayoutOrientation.Horizontal ? offset : null,
				orientation == ItemsLayoutOrientation.Vertical ? offset : null,
				null,
				disableAnimation);

		static double GetCenteredOffset(
			CarouselViewHandler handler,
			WScrollViewer scrollViewer,
			int index,
			ItemsLayoutOrientation orientation)
		{
			var container = GetItemContainer(handler, index);
			var position = container.TransformToVisual((WUIElement)scrollViewer.Content).TransformPoint(new WPoint());
			return orientation == ItemsLayoutOrientation.Horizontal
				? position.X - ((scrollViewer.ViewportWidth - container.ActualWidth) / 2)
				: position.Y - ((scrollViewer.ViewportHeight - container.ActualHeight) / 2);
		}

		static double GetHorizontalCenterError(CarouselViewHandler handler, WScrollViewer scrollViewer, int index) =>
			GetCenterError(handler, scrollViewer, index, ItemsLayoutOrientation.Horizontal);

		static double GetCenterError(
			CarouselViewHandler handler,
			WScrollViewer scrollViewer,
			int index,
			ItemsLayoutOrientation orientation) =>
			Math.Abs(GetOffset(scrollViewer, orientation) - GetCenteredOffset(handler, scrollViewer, index, orientation));

		static T GetPrivateField<T>(CarouselViewHandler handler, string fieldName)
		{
			var field = typeof(CarouselViewHandler).GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic);
			Assert.NotNull(field);
			return (T)field.GetValue(handler);
		}

		static void SetPrivateField<T>(CarouselViewHandler handler, string fieldName, T value)
		{
			var field = typeof(CarouselViewHandler).GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic);
			Assert.NotNull(field);
			field.SetValue(handler, value);
		}

		static void SetPrivateProperty(object instance, string propertyName, object value)
		{
			var property = instance.GetType().GetProperty(
				propertyName,
				BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
			Assert.NotNull(property);
			property.SetValue(instance, value);
		}

		static T GetPrivateProperty<T>(object instance, string propertyName)
		{
			var property = instance.GetType().GetProperty(
				propertyName,
				BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
			Assert.NotNull(property);
			return (T)property.GetValue(instance);
		}

		static void InvokePrivateMethod(CarouselViewHandler handler, string methodName, params object[] arguments)
		{
			var method = typeof(CarouselViewHandler).GetMethod(methodName, BindingFlags.Instance | BindingFlags.NonPublic);
			Assert.NotNull(method);
			method.Invoke(handler, arguments);
		}

		static async Task DrainDispatcherQueueAsync(WUIElement element)
		{
			var drained = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
			Assert.True(element.DispatcherQueue.TryEnqueue(
				Microsoft.UI.Dispatching.DispatcherQueuePriority.Low,
				() => drained.TrySetResult(true)));
			await drained.Task.WaitAsync(TimeSpan.FromSeconds(3));
		}

		static string GetScrollState(
			CarouselViewHandler handler,
			WScrollViewer scrollViewer,
			double targetOffset,
			int positionChanges = 0,
			int currentItemChanges = 0,
			int scrollToRequests = 0)
		{
			var itemsPanel = Assert.IsType<Microsoft.UI.Xaml.Controls.ItemsStackPanel>(handler.PlatformView.ItemsPanelRoot);
			return $"Native scroll did not reach the expected state. Position={handler.VirtualView.Position}, " +
				$"HorizontalOffset={scrollViewer.HorizontalOffset}, VerticalOffset={scrollViewer.VerticalOffset}, " +
				$"TargetOffset={targetOffset}, " +
				$"FirstVisibleIndex={itemsPanel.FirstVisibleIndex}, LastVisibleIndex={itemsPanel.LastVisibleIndex}, " +
				$"PositionChanges={positionChanges}, CurrentItemChanges={currentItemChanges}, " +
				$"ScrollToRequests={scrollToRequests}.";
		}


		[Theory]
		[InlineData(ItemsLayoutOrientation.Horizontal, false, false, false)]
		[InlineData(ItemsLayoutOrientation.Horizontal, false, false, true)]
		[InlineData(ItemsLayoutOrientation.Horizontal, false, true, false)]
		[InlineData(ItemsLayoutOrientation.Horizontal, true, false, false)]
		[InlineData(ItemsLayoutOrientation.Vertical, false, false, false)]
		public async Task BoundPositionScrollsWithoutReverting(
			ItemsLayoutOrientation orientation, bool isScrollAnimated, bool isSwipeEnabled, bool hasPeekArea)
		{
			SetupBuilder();
			var items = CreateItems();
			var carouselView = CreateCarouselView(items, SnapPointsType.MandatorySingle, loop: false, orientation);
			carouselView.IsScrollAnimated = isScrollAnimated;
			carouselView.IsSwipeEnabled = isSwipeEnabled;
			if (hasPeekArea)
				carouselView.PeekAreaInsets = new Thickness(40, 0);
			var source = new PositionBindingSource();
			carouselView.SetBinding(CarouselView.PositionProperty, new Binding(nameof(PositionBindingSource.Position), source: source));

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carouselView, async handler =>
			{
				var scrollViewer = handler.PlatformView.GetChildren<WScrollViewer>().Single();
				await WaitForInitialPositionAsync(handler, scrollViewer);

				foreach (var target in new[] { 1, 2, 0 })
				{
					source.Position = target;
					await WaitForCenteredPositionAsync(handler, scrollViewer, target);
					await Task.Delay(200);
					await DrainDispatcherQueueAsync(scrollViewer);

					Assert.Equal(target, source.Position);
					Assert.Equal(target, carouselView.Position);
					Assert.Same(items[target], carouselView.CurrentItem);
				}
			});
		}

		sealed class PositionBindingSource : BindableObject
		{
			int _position;

			public int Position
			{
				get => _position;
				set
				{
					if (_position == value)
						return;

					_position = value;
					OnPropertyChanged();
				}
			}
		}
	}
}
