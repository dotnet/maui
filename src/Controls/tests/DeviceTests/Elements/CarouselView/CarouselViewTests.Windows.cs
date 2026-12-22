using System;
using System.Collections;
using System.Collections.Generic;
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
using WItemsControl = Microsoft.UI.Xaml.Controls.ItemsControl;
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

		[Theory]
		[InlineData(ItemsLayoutOrientation.Horizontal)]
		[InlineData(ItemsLayoutOrientation.Vertical)]
		public async Task LoopedPhysicalPositionMapsWithoutProgrammaticFeedback(ItemsLayoutOrientation orientation)
		{
			SetupBuilder();
			var items = CreateItems();
			var carouselView = CreateCarouselView(items, SnapPointsType.MandatorySingle, loop: true, orientation);

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carouselView, async handler =>
			{
				var scrollViewer = handler.PlatformView.GetChildren<WScrollViewer>().Single();
				await WaitForInitialPositionAsync(handler, scrollViewer);
				Assert.True(await Wait(() => !GetPrivateField<bool>(handler, "_initialVerticalLoopScrollPending")));
				await DrainDispatcherQueueAsync(scrollViewer);
				handler.SetPositionFromScroll(items.Length - 1);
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

				// Loop is not mapped on Windows; it takes effect when the items source is rebuilt.
				SetLoop(true);
				Assert.IsType<Microsoft.UI.Composition.InsetClip>(visual.Clip);

				SetLoop(false);
				Assert.Null(visual.Clip);

				SetLoop(true);
				var replacementClip = visual.Compositor.CreateInsetClip();
				visual.Clip = replacementClip;

				SetLoop(false);
				Assert.Same(replacementClip, visual.Clip);

				visual.Clip = null;
				SetLoop(true);
				Assert.IsType<Microsoft.UI.Composition.InsetClip>(visual.Clip);

				((IElementHandler)handler).DisconnectHandler();
				Assert.Null(visual.Clip);
			});

			void SetLoop(bool loop)
			{
				carouselView.Loop = loop;
				carouselView.ItemsSource = CreateItems();
			}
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
				Assert.InRange(GetHorizontalCenterError(handler, scrollViewer, initialPhysicalPosition + 1), 0, 1);
			});
		}

		[Fact]
		public async Task ClearingLayoutDuringInitialVerticalLoopSelectionCancelsStartup()
		{
			SetupBuilder();
			var items = CreateItems();
			var carouselView = CreateCarouselView(items, SnapPointsType.MandatorySingle, loop: true, ItemsLayoutOrientation.Vertical);
			carouselView.CurrentItemChanged += (_, args) =>
			{
				if (ReferenceEquals(args.CurrentItem, items[0]))
					carouselView.ItemsLayout = null;
			};

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carouselView, async handler =>
			{
				Assert.True(await Wait(() => handler.InitialPositionSet
					&& !GetPrivateField<bool>(handler, "_initialVerticalLoopScrollPending")));
				Assert.Null(carouselView.ItemsLayout);
				Assert.Equal(0, carouselView.Position);
				Assert.Same(items[0], carouselView.CurrentItem);
			});
		}

		[Theory]
		[InlineData(0, false, null)]
		[InlineData(20, false, null)]
		[InlineData(100, true, null)]
		[InlineData(0, false, ScrollToMode.Element)]
		[InlineData(0, false, ScrollToMode.Position)]
		[InlineData(20, false, ScrollToMode.Position)]
		public async Task LoopedCarouselCanScrollBackwardsFromInitialItem(double peek, bool smallViewport, ScrollToMode? invalidRequest)
		{
			SetupBuilder();
			const ItemsLayoutOrientation orientation = ItemsLayoutOrientation.Vertical;
			var items = CreateItems();
			var snapPointsType = smallViewport ? SnapPointsType.MandatorySingle : SnapPointsType.None;
			var carouselView = CreateCarouselView(items, snapPointsType, loop: true, orientation);
			carouselView.PeekAreaInsets = new Thickness(0, peek);
			if (smallViewport)
			{
				carouselView.HeightRequest = carouselView.WidthRequest = 100;
				carouselView.ItemTemplate = new DataTemplate(() => new Label
				{
					Text = "Item", FontSize = 24,
					HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center
				});
			}

			bool requestedInvalidTarget = false;
			if (invalidRequest.HasValue)
			{
				carouselView.HandlerChanged += (_, _) =>
				{
					if (carouselView.Handler is not CarouselViewHandler handler)
						return;

					Assert.False(handler.InitialPositionSet);
					var list = handler.PlatformView;
					list.LayoutUpdated += ScrollToInvalidTarget;

					void ScrollToInvalidTarget(object sender, object args)
					{
						if (!handler.InitialPositionSet
							|| !GetPrivateField<bool>(handler, "_initialVerticalLoopScrollPending")
							|| GetPrivateField<int>(handler, "_initialVerticalLoopIndex") != -1)
							return;

						list.LayoutUpdated -= ScrollToInvalidTarget;
						requestedInvalidTarget = true;
						if (invalidRequest == ScrollToMode.Position)
							carouselView.ScrollTo(items.Length, position: ScrollToPosition.Start, animate: false);
						else
							carouselView.ScrollTo(new object(), position: ScrollToPosition.Start, animate: false);
						Assert.True(GetPrivateField<bool>(handler, "_initialVerticalLoopScrollPending"));
					}
				};
			}

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carouselView, async handler =>
			{
				var scrollViewer = handler.PlatformView.GetChildren<WScrollViewer>().Single();
				var initialPhysicalPosition = -1;
				var loopReady = await Wait(() =>
				{
					handler.PlatformView.UpdateLayout();
					initialPhysicalPosition = GetCenteredPhysicalPosition(handler, scrollViewer, logicalPosition: 0);
					return initialPhysicalPosition > 0
						&& !GetPrivateField<bool>(handler, "_initialVerticalLoopScrollPending");
				}, timeout: 10000);
				var loopSource = GetPrivateField<object>(handler, "_loopableCollectionView");
				Assert.True(loopReady, $"The initial item must have preceding loop items. " +
					$"NativeCount={handler.PlatformView.Items.Count}, " +
					$"Loop={GetPrivateProperty<bool>(loopSource, "IsLoopingEnabled")}, " +
					$"SourceCount={GetPrivateProperty<int>(loopSource, "Count")}, " +
					$"Offset={GetOffset(scrollViewer, orientation)}, PhysicalPosition={initialPhysicalPosition}, " +
					$"Initialized={GetPrivateProperty<bool>(handler, "InitialPositionSet")}.");
				if (invalidRequest.HasValue)
					Assert.True(requestedInvalidTarget, "The request must run before startup chooses its native target.");

				var itemLength = GetItemLength(GetItemContainer(handler, initialPhysicalPosition), orientation);
				var initialOffset = GetOffset(scrollViewer, orientation);
				Assert.True(initialOffset >= itemLength, "The initial offset must allow a backwards swipe.");

				if (smallViewport)
				{
					Assert.Equal(WSnapPointsType.MandatorySingle, scrollViewer.VerticalSnapPointsType);
					Assert.Equal(WSnapPointsAlignment.Center, scrollViewer.VerticalSnapPointsAlignment);
				}

				// ChangeView supplies an exact offset, not a snap gesture.
				var nativeSnapPointsType = scrollViewer.VerticalSnapPointsType;
				scrollViewer.VerticalSnapPointsType = WSnapPointsType.None;
				try
				{
					await ChangeViewAndWaitForSettleAsync(scrollViewer, initialOffset - itemLength, orientation);
					Assert.Equal(initialPhysicalPosition - 1,
						await WaitForCenteredPositionAsync(handler, scrollViewer, items.Length - 1, items[^1]));
					Assert.Same(items[^1], carouselView.CurrentItem);
				}
				finally
				{
					scrollViewer.VerticalSnapPointsType = nativeSnapPointsType;
				}
			});
		}

		[Theory]
		[InlineData(SnapPointsType.None, false, 0, false)]
		[InlineData(SnapPointsType.None, false, 20, false)]
		[InlineData(SnapPointsType.None, true, 0, false)]
		[InlineData(SnapPointsType.None, true, 20, false)]
		[InlineData(SnapPointsType.Mandatory, true, 0, false)]
		[InlineData(SnapPointsType.MandatorySingle, true, 0, false)]
		[InlineData(SnapPointsType.Mandatory, false, 0, false)]
		[InlineData(SnapPointsType.MandatorySingle, false, 0, false)]
		[InlineData(SnapPointsType.None, false, 0, true)]
		public async Task LoopedVerticalCarouselUpdatesPositionBeforeOnScrolledAtStartup(SnapPointsType snapPointsType, bool animate, double peek, bool overrideAnimation)
		{
			SetupBuilder();
			var items = CreateItems();
			var carouselView = new StartupScrollObserverCarousel(items.Length, overrideAnimation)
			{
				HeightRequest = 200,
				WidthRequest = 400,
				PeekAreaInsets = new Thickness(0, peek),
				ItemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Vertical)
				{
					SnapPointsType = snapPointsType,
					SnapPointsAlignment = SnapPointsAlignment.Start,
				},
				ItemTemplate = new DataTemplate(() => new Grid { new Label() }),
				ItemsSource = items,
				Loop = true,
				CurrentItem = items[1],
			};
			if (!animate && !overrideAnimation)
				carouselView.IsScrollAnimated = false;

			Assert.Equal(animate || overrideAnimation, carouselView.IsScrollAnimated);
			int scrollRequests = 0;
			carouselView.ScrollToRequested += (_, _) => scrollRequests++;
			bool? positionChangedDuringInitialization = null;
			int selectionNotifications = 0;
			carouselView.PositionChanged += (_, args) =>
			{
				if (args.CurrentPosition == 1 && carouselView.Handler is CarouselViewHandler handler)
				{
					selectionNotifications++;
					positionChangedDuringInitialization ??= !handler.InitialPositionSet
						&& GetPrivateField<int>(handler, "_initialVerticalLoopIndex") == -1;
				}
			};
			int? positionAtScrolled = null;
			carouselView.Scrolled += (_, args) =>
			{
				if (carouselView.IsInitialTargetScroll(args))
					positionAtScrolled ??= carouselView.Position;
			};
			Assert.Equal(0, carouselView.Position);

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carouselView, async handler =>
			{
				var scrollViewer = handler.PlatformView.GetChildren<WScrollViewer>().Single();
				var position = await WaitForCenteredPositionAsync(handler, scrollViewer, logicalPosition: 1);
				Assert.True(position >= items.Length);
				var itemHeight = GetItemContainer(handler, position).ActualHeight;
				if (peek > 0)
					Assert.True(scrollViewer.ViewportHeight - itemHeight > 2);
				else
					Assert.InRange(itemHeight, scrollViewer.ViewportHeight - 1, scrollViewer.ViewportHeight + 1);
				Assert.True(await Wait(() =>
				{
					handler.PlatformView.UpdateLayout();
					return carouselView.PositionAtInitialScroll.HasValue
						&& !GetPrivateField<bool>(handler, "_initialVerticalLoopScrollPending");
				}));
				Assert.Equal(animate, positionChangedDuringInitialization);
				Assert.Equal(2, scrollRequests);
				Assert.Equal(1, selectionNotifications);
				Assert.Equal(1, carouselView.PositionAtInitialScroll);
				if (animate)
					Assert.Equal(1, positionAtScrolled);
				else if (overrideAnimation || snapPointsType != SnapPointsType.None)
					Assert.Equal(0, positionAtScrolled);
			});
		}

		[Theory]
		[InlineData(false, false, 1)]
		[InlineData(true, false, 1)]
		[InlineData(false, true, 1)]
		[InlineData(true, true, 1)]
		[InlineData(false, true, 3)]
		public async Task AnimatedVerticalLoopStartupPublishesPositionInHandlerSubscriptionOrder(bool disableLoop, bool replaceSource, int expectedPosition)
		{
			SetupBuilder();
			var items = CreateItems();
			var selectedItems = replaceSource ? CreateItems() : items;
			var carouselView = CreateCarouselView(items, SnapPointsType.MandatorySingle, loop: true, ItemsLayoutOrientation.Vertical);
			carouselView.ItemsSource = null;
			carouselView.CurrentItem = items[1];
			var notifications = new List<string>();
			carouselView.ScrollToRequested += (_, args) =>
			{
				notifications.Add($"early request {args.Index} at {carouselView.Position}");
				if (args.Index != 1)
					return;

				if (replaceSource)
				{
					carouselView.ItemsSource = selectedItems;
					if (expectedPosition != 1)
						carouselView.CurrentItem = selectedItems[expectedPosition];
				}
				if (disableLoop)
					carouselView.Loop = false;
			};
			carouselView.PositionChanged += (_, args) => notifications.Add($"position {args.CurrentPosition}");
			carouselView.HandlerChanged += (_, _) =>
			{
				if (carouselView.Handler is CarouselViewHandler)
				{
					carouselView.ItemsSource = items;
					carouselView.ScrollToRequested += (_, args) => notifications.Add($"late request {args.Index} at {carouselView.Position}");
				}
			};

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carouselView, async handler =>
			{
				var scrollViewer = handler.PlatformView.GetChildren<WScrollViewer>().Single();
				var physicalPosition = await WaitForCenteredPositionAsync(handler, scrollViewer, expectedPosition);
				Assert.True(await Wait(() => !GetPrivateField<bool>(handler, "_initialVerticalLoopScrollPending")));
				Assert.True(disableLoop ? physicalPosition == expectedPosition : physicalPosition >= items.Length);
				string[] expectedNotifications = expectedPosition == 1
					? ["early request 1 at 0", "position 1", "late request 1 at 1"]
					: ["early request 1 at 0", $"early request {expectedPosition} at 0", $"position {expectedPosition}",
						$"late request {expectedPosition} at {expectedPosition}", $"late request 1 at {expectedPosition}"];
				Assert.Equal(expectedNotifications, notifications);
				Assert.Equal(expectedPosition, carouselView.Position);
				Assert.Same(selectedItems[expectedPosition], carouselView.CurrentItem);
			});
		}

		[Theory]
		[InlineData(false, false, null)]
		[InlineData(true, false, null)]
		[InlineData(false, true, null)]
		[InlineData(false, false, ScrollToMode.Position)]
		[InlineData(false, false, ScrollToMode.Element)]
		public async Task NonAnimatedCenteredVerticalLoopPublishesStartupPositionAfterNativeViewChanged(
			bool disableLoopOnNativeViewChanged,
			bool disableLoopOnPositionChanged,
			ScrollToMode? invalidRequest)
		{
			SetupBuilder();
			var items = CreateItems();
			var carouselView = CreateCarouselView(null, SnapPointsType.MandatorySingle, loop: true, ItemsLayoutOrientation.Vertical);
			carouselView.IsScrollAnimated = false;
			carouselView.CurrentItem = items[1];
			var notifications = new List<string>();
			carouselView.PositionChanged += (_, args) =>
			{
				notifications.Add($"position {args.CurrentPosition}");
				if (disableLoopOnPositionChanged && args.CurrentPosition == 1)
					carouselView.Loop = false;
			};
			carouselView.HandlerChanged += (_, _) =>
			{
				if (carouselView.Handler is not CarouselViewHandler handler)
					return;

				var list = handler.PlatformView;
				list.Loaded += OnLoaded;
				carouselView.ItemsSource = items;

				void OnLoaded(object sender, Microsoft.UI.Xaml.RoutedEventArgs args)
				{
					list.Loaded -= OnLoaded;
					var scrollViewer = list.GetChildren<WScrollViewer>().Single();
					scrollViewer.ViewChanged += OnViewChanged;

					void OnViewChanged(object nativeSender, Microsoft.UI.Xaml.Controls.ScrollViewerViewChangedEventArgs nativeArgs)
					{
						if (nativeArgs.IsIntermediate || GetCenteredPhysicalPosition(handler, scrollViewer, 1) < items.Length)
							return;

						scrollViewer.ViewChanged -= OnViewChanged;
						notifications.Add($"native {carouselView.Position}");
						if (disableLoopOnNativeViewChanged)
						{
							carouselView.VerticalScrollBarVisibility = ScrollBarVisibility.Never;
							carouselView.Loop = false;
						}
						else if (invalidRequest == ScrollToMode.Position)
							carouselView.ScrollTo(items.Length, position: ScrollToPosition.Start, animate: false);
						else if (invalidRequest == ScrollToMode.Element)
							carouselView.ScrollTo(new object(), position: ScrollToPosition.Start, animate: false);
					}
				}
			};

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carouselView, async handler =>
			{
				var scrollViewer = handler.PlatformView.GetChildren<WScrollViewer>().Single();
				if (disableLoopOnNativeViewChanged || disableLoopOnPositionChanged)
				{
					Assert.True(await Wait(() => !carouselView.Loop && !GetPrivateField<bool>(handler, "_initialVerticalLoopScrollPending")));
					Assert.Equal("native 0", notifications[0]);
					Assert.Equal(items.Length, handler.PlatformView.Items.Count);
					Assert.Equal(1, await WaitForCenteredPositionAsync(handler, scrollViewer, 1, items[1]));
					if (disableLoopOnNativeViewChanged)
						Assert.Equal(Microsoft.UI.Xaml.Controls.ScrollBarVisibility.Hidden, scrollViewer.VerticalScrollBarVisibility);

					await WaitForSettleAsync(scrollViewer, () => handler.PlatformView.ScrollIntoView(
						handler.PlatformView.Items[2], Microsoft.UI.Xaml.Controls.ScrollIntoViewAlignment.Leading));
					Assert.Equal(2, carouselView.Position);
					Assert.Same(items[2], carouselView.CurrentItem);
					return;
				}

				var position = await WaitForCenteredPositionAsync(handler, scrollViewer, 1, items[1]);
				Assert.True(position >= items.Length);
				Assert.False(GetPrivateField<bool>(handler, "_initialVerticalLoopScrollPending"));
				Assert.InRange(GetItemContainer(handler, position).ActualHeight, scrollViewer.ViewportHeight - 1, scrollViewer.ViewportHeight + 1);
				Assert.Equal(["native 0", "position 1"], notifications);
			});
		}

		[Theory]
		[InlineData(2, false, 0)]
		[InlineData(4, false, 0)]
		[InlineData(3, true, 0)]
		[InlineData(2, false, 20)]
		public async Task VerticalLoopStartupScrollRequestUsesFiniteSourceWhenPositionChangedDisablesLoop(int requestedPosition, bool byItem, double peek)
		{
			SetupBuilder();
			var items = CreateItems();
			var carouselView = CreateCarouselView(items, peek == 0 ? SnapPointsType.MandatorySingle : SnapPointsType.None, loop: true, ItemsLayoutOrientation.Vertical);
			carouselView.PeekAreaInsets = new Thickness(0, peek);
			carouselView.IsScrollAnimated = false;
			carouselView.CurrentItem = items[1];
			var startupItemCount = 0;
			carouselView.PositionChanged += (_, args) =>
			{
				if (args.CurrentPosition == 1 && carouselView.Loop)
				{
					carouselView.Loop = false;
					if (byItem)
						carouselView.ScrollTo(items[requestedPosition], position: ScrollToPosition.Start, animate: false);
					else
						carouselView.ScrollTo(requestedPosition, position: ScrollToPosition.Start, animate: false);
					startupItemCount = ((CarouselViewHandler)carouselView.Handler).PlatformView.Items.Count;
				}
			};

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carouselView, async handler =>
			{
				var scrollViewer = handler.PlatformView.GetChildren<WScrollViewer>().Single();
				Assert.True(await Wait(() => !carouselView.Loop && handler.PlatformView.Items.Count == items.Length));
				Assert.True(startupItemCount > items.Length, "The startup callback must return before detaching WinUI's repeating source.");
				if (peek == 0)
				{
					Assert.Equal(requestedPosition, await WaitForCenteredPositionAsync(
						handler, scrollViewer, requestedPosition, items[requestedPosition]));
				}
				else
				{
					Assert.True(await Wait(() => carouselView.Position == requestedPosition
						&& ReferenceEquals(carouselView.CurrentItem, items[requestedPosition])
						&& handler.PlatformView.ContainerFromIndex(requestedPosition) is WFrameworkElement container
						&& scrollViewer.Content is WUIElement content
						&& scrollViewer.ViewportHeight - container.ActualHeight > 2
						&& Math.Abs(container.TransformToVisual(content).TransformPoint(new WPoint()).Y - scrollViewer.VerticalOffset) <= 1),
						"The finite source must align the requested item to the start, not the center.");
				}
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task VerticalLoopStartupScrollsToSelectedItemWhenRequestDisablesLoop(bool animate)
		{
			SetupBuilder();
			var items = CreateItems();
			var carouselView = CreateCarouselView(items, SnapPointsType.MandatorySingle, loop: true, ItemsLayoutOrientation.Vertical);
			carouselView.IsScrollAnimated = animate;
			carouselView.CurrentItem = items[1];
			var requests = 0;
			carouselView.ScrollToRequested += (_, _) =>
			{
				requests++;
				carouselView.Loop = false;
			};

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carouselView, async handler =>
			{
				var scrollViewer = handler.PlatformView.GetChildren<WScrollViewer>().Single();
				Assert.Equal(1, await WaitForCenteredPositionAsync(handler, scrollViewer, 1, items[1]));
				Assert.Equal(1, requests);
				Assert.False(carouselView.Loop);
				Assert.Equal(items.Length, handler.PlatformView.Items.Count);
				Assert.Equal(1, carouselView.Position);
				Assert.Same(items[1], carouselView.CurrentItem);
			});
		}

		[Fact]
		public async Task VerticalLoopStartupKeepsPositionOverrideWhenPositionChangedDisablesLoop()
		{
			SetupBuilder();
			var items = CreateItems();
			var carouselView = CreateCarouselView(items, SnapPointsType.MandatorySingle, loop: true, ItemsLayoutOrientation.Vertical);
			carouselView.IsScrollAnimated = false;
			carouselView.CurrentItem = items[1];
			carouselView.PositionChanged += (_, args) =>
			{
				if (args.CurrentPosition == 1 && carouselView.Loop)
				{
					carouselView.Loop = false;
					carouselView.Position = 2;
				}
			};

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carouselView, async handler =>
			{
				var scrollViewer = handler.PlatformView.GetChildren<WScrollViewer>().Single();
				Assert.Equal(2, await WaitForCenteredPositionAsync(handler, scrollViewer, 2, items[2]));
				Assert.False(carouselView.Loop);
				Assert.Equal(items.Length, handler.PlatformView.Items.Count);
			});
		}

		[Theory]
		[InlineData(false, 1, false)]
		[InlineData(true, 3, false)]
		[InlineData(false, 1, true)]
		public async Task VerticalLoopStartupPreservesSelectionWhenRequestReplacesSource(bool overrideSelection, int expectedPosition, bool disableLoop)
		{
			SetupBuilder();
			var items = CreateItems();
			var replacement = CreateItems();
			Assert.NotSame(items[1], replacement[1]);
			var carouselView = CreateCarouselView(items, SnapPointsType.MandatorySingle, loop: true, ItemsLayoutOrientation.Vertical);
			carouselView.IsScrollAnimated = false;
			carouselView.CurrentItem = items[1];
			var sourceReplaced = false;
			carouselView.ScrollToRequested += (_, args) =>
			{
				if (sourceReplaced || args.Mode != ScrollToMode.Position || args.Index != 1
					|| args.ScrollToPosition != ScrollToPosition.Center || args.IsAnimated)
					return;

				Assert.Equal(0, carouselView.Position);
				sourceReplaced = true;
				carouselView.ItemsSource = replacement;
				if (disableLoop)
					carouselView.Loop = false;
				if (overrideSelection)
					carouselView.CurrentItem = replacement[3];
			};

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carouselView, async handler =>
			{
				var scrollViewer = handler.PlatformView.GetChildren<WScrollViewer>().Single();
				var position = await WaitForCenteredPositionAsync(handler, scrollViewer, expectedPosition, replacement[expectedPosition]);
				Assert.True(await Wait(() => !GetPrivateField<bool>(handler, "_initialVerticalLoopScrollPending")));
				Assert.True(sourceReplaced);
				Assert.True(disableLoop ? position == expectedPosition : position >= replacement.Length);
				Assert.Equal(expectedPosition, carouselView.Position);
				Assert.Same(replacement[expectedPosition], carouselView.CurrentItem);
			});
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(true, true)]
		public async Task VerticalLoopStartupPreservesCenteredRedirectWhenRequestReplacesSource(bool animate, bool overrideSelection)
		{
			SetupBuilder();
			var items = CreateItems();
			var replacement = CreateItems();
			var expectedPosition = overrideSelection ? 3 : 2;
			var carouselView = CreateCarouselView(animate ? null : items, SnapPointsType.MandatorySingle, loop: true, ItemsLayoutOrientation.Vertical);
			carouselView.IsScrollAnimated = animate;
			carouselView.CurrentItem = items[1];
			var sourceReplaced = false;

			if (animate)
			{
				// Register after the handler so it publishes the initial animated position first.
				carouselView.HandlerChanged += (_, _) =>
				{
					if (carouselView.Handler is CarouselViewHandler)
					{
						carouselView.ScrollToRequested += RedirectStartupScroll;
						carouselView.ItemsSource = items;
					}
				};
			}
			else
			{
				carouselView.ScrollToRequested += RedirectStartupScroll;
			}

			void RedirectStartupScroll(object sender, ScrollToRequestEventArgs args)
			{
				if (sourceReplaced || args.Mode != ScrollToMode.Position || args.Index != 1
					|| args.ScrollToPosition != ScrollToPosition.Center || args.IsAnimated != animate)
					return;

				Assert.Equal(animate ? 1 : 0, carouselView.Position);
				sourceReplaced = true;
				carouselView.ScrollTo(2, position: ScrollToPosition.Center, animate: false);
				carouselView.ItemsSource = replacement;
				if (overrideSelection)
					carouselView.CurrentItem = replacement[expectedPosition];
			}

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carouselView, async handler =>
			{
				var scrollViewer = handler.PlatformView.GetChildren<WScrollViewer>().Single();
				var position = await WaitForCenteredPositionAsync(handler, scrollViewer, expectedPosition, replacement[expectedPosition]);
				Assert.True(await Wait(() => !GetPrivateField<bool>(handler, "_initialVerticalLoopScrollPending")));
				Assert.True(sourceReplaced);
				Assert.True(position >= replacement.Length);
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task VerticalLoopStartupClampsPositionWhenRequestReplacesSourceWithFewerItems(bool disableLoop)
		{
			SetupBuilder();
			var items = CreateItems();
			var replacement = new[] { new object(), new object() };
			var carouselView = CreateCarouselView(items, SnapPointsType.MandatorySingle, loop: true, ItemsLayoutOrientation.Vertical);
			carouselView.IsScrollAnimated = false;
			carouselView.Position = items.Length - 1;
			Assert.Null(carouselView.CurrentItem);
			bool sourceReplaced = false;
			carouselView.ScrollToRequested += (_, args) =>
			{
				if (sourceReplaced || args.Mode != ScrollToMode.Position || args.Index != items.Length - 1)
					return;

				sourceReplaced = true;
				carouselView.ItemsSource = replacement;
				if (disableLoop)
					carouselView.Loop = false;
			};

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carouselView, async handler =>
			{
				Assert.True(sourceReplaced);
				var scrollViewer = handler.PlatformView.GetChildren<WScrollViewer>().Single();
				var position = await WaitForCenteredPositionAsync(handler, scrollViewer, 1, replacement[1]);
				Assert.True(disableLoop ? position == 1 : position >= replacement.Length);
				Assert.True(await Wait(() => !GetPrivateField<bool>(handler, "_initialVerticalLoopScrollPending")));
			});
		}

		sealed class StartupScrollObserverCarousel(int itemCount, bool overrideAnimation) : CarouselView
		{
			public override bool AnimateCurrentItemChanges => !overrideAnimation && base.AnimateCurrentItemChanges;

			public int? PositionAtInitialScroll { get; private set; }

			protected override void OnScrolled(ItemsViewScrolledEventArgs args)
			{
				base.OnScrolled(args);
				if (IsInitialTargetScroll(args))
					PositionAtInitialScroll ??= Position;
			}

			public bool IsInitialTargetScroll(ItemsViewScrolledEventArgs args) =>
				args.VerticalOffset > 0 && args.CenterItemIndex == 1
					&& Handler is CarouselViewHandler handler
					&& handler.PlatformView.ItemsPanelRoot is Microsoft.UI.Xaml.Controls.ItemsStackPanel panel
					&& panel.FirstVisibleIndex >= itemCount;
		}

		[Theory]
		[InlineData(0, false)]
		[InlineData(1, true)]
		[InlineData(1, false)]
		public async Task LoopedVerticalCarouselCentersInitialSelectionWithoutSnapPoints(int initialPosition, bool selectByItem)
		{
			SetupBuilder();
			var items = CreateItems();
			var carouselView = CreateCarouselView(items, SnapPointsType.None, loop: true, ItemsLayoutOrientation.Vertical);
			carouselView.PeekAreaInsets = new Thickness(0, 20);
			carouselView.IsScrollAnimated = false;
			var scrollRequests = new List<ScrollToRequestEventArgs>();
			carouselView.ScrollToRequested += (_, args) => scrollRequests.Add(args);
			bool positionChanged = false;
			bool selectionWasVisible = false;
			if (selectByItem)
			{
				carouselView.CurrentItem = items[initialPosition];
				carouselView.PositionChanged += (_, args) =>
				{
					if (positionChanged || args.CurrentPosition != initialPosition)
						return;

					positionChanged = true;
					if (carouselView.Handler is not CarouselViewHandler handler
						|| handler.PlatformView.GetChildren<WScrollViewer>().SingleOrDefault()?.VerticalOffset is not > 0
						|| handler.PlatformView.ItemsPanelRoot is not Microsoft.UI.Xaml.Controls.ItemsStackPanel panel)
						return;

					for (int index = panel.FirstVisibleIndex; index <= panel.LastVisibleIndex; index++)
					{
						if (index >= items.Length && index % items.Length == initialPosition
							&& handler.PlatformView.ContainerFromIndex(index) is WFrameworkElement { ActualHeight: > 0 })
						{
							selectionWasVisible = true;
							break;
						}
					}
				};
			}
			else
			{
				if (initialPosition != 0)
					carouselView.Position = initialPosition;
				Assert.Null(carouselView.CurrentItem);
			}

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carouselView, async handler =>
			{
				var scrollViewer = handler.PlatformView.GetChildren<WScrollViewer>().Single();
				var position = await WaitForCenteredPositionAsync(handler, scrollViewer, initialPosition);
				Assert.True(position >= items.Length);
				Assert.True(scrollViewer.ViewportHeight - GetItemContainer(handler, position).ActualHeight > 2);
				Assert.Equal(initialPosition, carouselView.Position);
				Assert.Same(items[initialPosition], carouselView.CurrentItem);
				Assert.Equal(selectByItem ? 2 : 1, scrollRequests.Count);
				Assert.All(scrollRequests, request =>
				{
					Assert.Equal(ScrollToMode.Position, request.Mode);
					Assert.Equal(initialPosition, request.Index);
					Assert.Equal(ScrollToPosition.Center, request.ScrollToPosition);
					Assert.False(request.IsAnimated);
				});
				if (selectByItem)
					Assert.True(selectionWasVisible, "PositionChanged must follow native scrolling to the selected item.");
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task HandlerChangedObserverCanRedirectVerticalLoopStartup(bool animate)
		{
			SetupBuilder();
			var items = CreateItems();
			var carouselView = CreateCarouselView(items, SnapPointsType.MandatorySingle, loop: true, ItemsLayoutOrientation.Vertical);
			if (!animate)
				carouselView.IsScrollAnimated = false;
			carouselView.CurrentItem = items[1];
			var requests = new List<int>();
			var allRequests = new List<int>();
			bool? initialRequestAnimated = null;
			carouselView.ScrollToRequested += (_, args) => allRequests.Add(args.Index);
			carouselView.HandlerChanged += (_, _) =>
			{
				if (carouselView.Handler is CarouselViewHandler)
					carouselView.ScrollToRequested += OnScrollToRequested;
			};

			void OnScrollToRequested(object sender, ScrollToRequestEventArgs args)
			{
				requests.Add(args.Index);
				if (args.Index == 1)
				{
					initialRequestAnimated = args.IsAnimated;
					carouselView.ScrollTo(2, position: ScrollToPosition.Center, animate: false);
				}
			}

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carouselView, async handler =>
			{
				var viewer = handler.PlatformView.GetChildren<WScrollViewer>().Single();
				Assert.True(await WaitForCenteredPositionAsync(handler, viewer, 2, items[2]) >= items.Length);
				Assert.Equal<bool?>(animate, initialRequestAnimated);
				Assert.Equal([1, 2], requests);
				Assert.Equal([1, 1, 2], allRequests);
			});
		}

		[Theory]
		[InlineData(false, false, false, false)]
		[InlineData(true, false, false, false)]
		[InlineData(false, true, false, false)]
		[InlineData(false, true, true, false)]
		[InlineData(false, false, true, true)]
		public async Task NonCenteredAttachmentScrollUsesSizedVerticalLoopSource(
			bool byItem, bool animate, bool issueLaterRequest, bool onlyInHandlerChanged)
		{
			SetupBuilder();
			var items = CreateItems();
			var carouselView = CreateCarouselView(items, SnapPointsType.None, loop: true, ItemsLayoutOrientation.Vertical);
			carouselView.PeekAreaInsets = new Thickness(0, 20);
			carouselView.IsScrollAnimated = animate;
			carouselView.CurrentItem = items[1];
			var expectedPosition = issueLaterRequest ? 4 : 3;
			var redirected = false;
			carouselView.ScrollToRequested += (_, _) =>
			{
				if (redirected || onlyInHandlerChanged)
					return;

				redirected = true;
				if (animate)
					Assert.False(Assert.IsType<CarouselViewHandler>(carouselView.Handler).PlatformView.IsLoaded);
				if (byItem)
					carouselView.ScrollTo(items[3], position: ScrollToPosition.Start, animate: animate);
				else
				{
					carouselView.ScrollTo(3, position: ScrollToPosition.Start, animate: animate);
					if (animate)
						Assert.Equal(3, carouselView.Position);
				}
			};

			if (issueLaterRequest)
			{
				carouselView.HandlerChanged += (_, _) =>
				{
					if (carouselView.Handler is CarouselViewHandler)
					{
						Assert.Equal(!onlyInHandlerChanged, redirected);
						redirected = true;
						carouselView.ScrollTo(expectedPosition, position: ScrollToPosition.Start, animate: animate);
						if (animate)
							Assert.Equal(expectedPosition, carouselView.Position);
					}
				};
			}

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carouselView, async handler =>
			{
				Assert.True(redirected);
				var viewer = handler.PlatformView.GetChildren<WScrollViewer>().Single();
				Assert.True(await Wait(() =>
				{
					handler.PlatformView.UpdateLayout();
					if (carouselView.Position != expectedPosition || !ReferenceEquals(carouselView.CurrentItem, items[expectedPosition])
						|| handler.PlatformView.ItemsPanelRoot is not Microsoft.UI.Xaml.Controls.ItemsStackPanel panel
						|| viewer.Content is not WUIElement content)
						return false;

					for (int index = panel.FirstVisibleIndex; index <= panel.LastVisibleIndex; index++)
					{
						if (index >= items.Length && index % items.Length == expectedPosition
							&& handler.PlatformView.ContainerFromIndex(index) is WFrameworkElement container
							&& viewer.ViewportHeight - container.ActualHeight > 2
							&& Math.Abs(container.TransformToVisual(content).TransformPoint(new WPoint()).Y - viewer.VerticalOffset) <= 1)
							return true;
					}

					return false;
				}), "The requested middle-copy item did not align to the start of the viewport.");
			});
		}

		[Theory]
		[InlineData(SnapPointsType.Mandatory, WSnapPointsType.Mandatory)]
		[InlineData(SnapPointsType.MandatorySingle, WSnapPointsType.MandatorySingle)]
		public async Task VerticalLoopStartupCentersRedirectAndRestoresSnapPoints(SnapPointsType snapPointsType, WSnapPointsType nativeSnapPointsType)
		{
			SetupBuilder();
			var items = CreateItems();
			var carousel = CreateCarouselView(items, snapPointsType, loop: true, ItemsLayoutOrientation.Vertical);
			carousel.PeekAreaInsets = new Thickness(0, 20);
			carousel.IsScrollAnimated = false;
			carousel.CurrentItem = items[1];
			carousel.PositionChanged += (_, args) =>
			{
				if (args.CurrentPosition == 1)
					carousel.Position = 3;
			};

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carousel, async handler =>
			{
				var viewer = handler.PlatformView.GetChildren<WScrollViewer>().Single();
				var index = await WaitForCenteredPositionAsync(handler, viewer, 3, items[3]);
				Assert.True(index >= items.Length);
				await DrainDispatcherQueueAsync(viewer);
				Assert.Equal(nativeSnapPointsType, viewer.VerticalSnapPointsType);
			});
		}

		[Fact]
		public async Task DisconnectFromScrollToRequestedDuringVerticalLoopStartupDoesNotCrash()
		{
			SetupBuilder();
			var items = CreateItems();
			var carouselView = CreateCarouselView(items, SnapPointsType.MandatorySingle, loop: true, ItemsLayoutOrientation.Vertical);
			carouselView.IsScrollAnimated = false;
			carouselView.Position = 1;
			var layout = new Grid { Children = { carouselView } };
			CarouselViewHandler disconnectedHandler = null;
			carouselView.ScrollToRequested += (_, args) =>
			{
				if (args.Index != 1 || carouselView.Handler is not CarouselViewHandler handler)
					return;

				disconnectedHandler = handler;
				((IElementHandler)handler).DisconnectHandler();
			};

			await CreateHandlerAndAddToWindow<LayoutHandler>(layout, async _ =>
			{
				Assert.True(await Wait(() => disconnectedHandler is not null));
				Assert.Null(((IElementHandler)disconnectedHandler).VirtualView);
				Assert.False(disconnectedHandler.InitialPositionSet);
				Assert.False(GetPrivateField<bool>(disconnectedHandler, "_isCarouselViewReady"));
			});
		}

		[Fact]
		public async Task DisconnectWithPendingFiniteVerticalLoopStartupScrollCompletesCleanup()
		{
			SetupBuilder();
			var items = CreateItems();
			var carouselView = CreateCarouselView(items, SnapPointsType.MandatorySingle, loop: true, ItemsLayoutOrientation.Vertical);
			carouselView.IsScrollAnimated = false;
			carouselView.Position = 1;
			var layout = new Grid { Children = { carouselView } };
			var disconnected = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			Action stopObservingSource = null;
			carouselView.ScrollToRequested += (_, args) =>
			{
				if (args.Index != 1 || !carouselView.Loop || carouselView.Handler is not CarouselViewHandler handler)
					return;

				var list = handler.PlatformView;
				var itemsSourceProperty = WItemsControl.ItemsSourceProperty;
				var sourceChangedToken = list.RegisterPropertyChangedCallback(itemsSourceProperty, (_, _) =>
				{
					if (list.ItemsSource is null || !GetPrivateField<bool>(handler, "_replacingStartupLoopSource"))
						return;

					stopObservingSource();
					stopObservingSource = null;
					// Let source replacement queue the request, then disconnect before low-priority scrolling.
					if (!list.DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Normal, () =>
					{
						try
						{
							var request = GetPrivateField<ScrollToRequestEventArgs>(handler, "_nonLoopStartupScrollRequest");
							Assert.NotNull(request);
							Assert.Equal(2, request.Index);
							Assert.Equal(ScrollToPosition.Start, request.ScrollToPosition);

							IElementHandler elementHandler = handler;
							elementHandler.DisconnectHandler();

							Assert.Null(elementHandler.VirtualView);
							Assert.Null(list.ItemsSource);
							Assert.Null(GetPrivateField<ScrollToRequestEventArgs>(handler, "_nonLoopStartupScrollRequest"));
							disconnected.TrySetResult();
						}
						catch (Exception exception)
						{
							disconnected.TrySetException(exception);
						}
					}))
						disconnected.TrySetException(new InvalidOperationException("Could not queue the disconnect."));
				});
				stopObservingSource = () => list.UnregisterPropertyChangedCallback(itemsSourceProperty, sourceChangedToken);
				carouselView.Loop = false;
				carouselView.ScrollTo(2, position: ScrollToPosition.Start, animate: false);
			};

			await CreateHandlerAndAddToWindow<LayoutHandler>(layout, async _ =>
			{
				try
				{
					await disconnected.Task.WaitAsync(TimeSpan.FromSeconds(3));
				}
				finally
				{
					stopObservingSource?.Invoke();
				}
			});
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(false, true)]
		[InlineData(true, true)]
		public async Task LoopedVerticalCarouselHonorsSelectionFromInitialScrollRequest(bool redirectByScrollTo, bool selectByItem)
		{
			SetupBuilder();
			var items = CreateItems();
			var snapPointsType = selectByItem ? SnapPointsType.None : SnapPointsType.MandatorySingle;
			var carouselView = CreateCarouselView(items, snapPointsType, loop: true, ItemsLayoutOrientation.Vertical);
			carouselView.IsScrollAnimated = false;
			if (selectByItem)
				carouselView.CurrentItem = items[1];
			else
				carouselView.Position = 1;
			bool redirected = false;
			int requestCount = 0;
			carouselView.ScrollToRequested += (_, args) =>
			{
				requestCount++;
				if (redirected || args.Index != 1)
					return;

				redirected = true;
				if (redirectByScrollTo)
					carouselView.ScrollTo(2, position: ScrollToPosition.Center, animate: false);
				else
				{
					var countBeforePositionChange = requestCount;
					carouselView.Position = 2;
					Assert.Equal(countBeforePositionChange, requestCount);
				}
			};

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carouselView, async handler =>
			{
				var scrollViewer = handler.PlatformView.GetChildren<WScrollViewer>().Single();
				var position = await WaitForCenteredPositionAsync(handler, scrollViewer, logicalPosition: 2, selectedItem: items[2]);
				Assert.True(redirected);
				Assert.True(position >= items.Length);
				Assert.Equal(2, carouselView.Position);
				Assert.Same(items[2], carouselView.CurrentItem);
			});
		}

		[Theory]
		[InlineData(true, 3)]
		[InlineData(false, 0)]
		public async Task VerticalLoopStartupCenteredRedirectDistinguishesIndexFromItem(bool scrollByIndex, int expectedPosition)
		{
			SetupBuilder();
			var shared = new object();
			var items = new[] { shared, new object(), new object(), shared };
			var carouselView = CreateCarouselView(items, SnapPointsType.None, loop: true, ItemsLayoutOrientation.Vertical);
			carouselView.IsScrollAnimated = false;
			carouselView.CurrentItem = items[1];
			bool redirected = false;
			carouselView.ScrollToRequested += (_, args) =>
			{
				if (redirected || args.Mode != ScrollToMode.Position || args.Index != 1)
					return;

				redirected = true;
				if (scrollByIndex)
					carouselView.ScrollTo(3, position: ScrollToPosition.Center, animate: false);
				else
					carouselView.ScrollTo(shared, position: ScrollToPosition.Center, animate: false);
			};

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carouselView, async handler =>
			{
				var scrollViewer = handler.PlatformView.GetChildren<WScrollViewer>().Single();
				var position = await WaitForCenteredPositionAsync(handler, scrollViewer, expectedPosition, shared);
				Assert.True(redirected);
				Assert.True(position >= items.Length);
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task ChangingCurrentItemInsideInitialScrollRequestPublishesNestedRequest(bool animate)
		{
			SetupBuilder();
			var items = CreateItems();
			var carouselView = CreateCarouselView(items, SnapPointsType.None, loop: true, ItemsLayoutOrientation.Vertical);
			carouselView.IsScrollAnimated = animate;
			carouselView.CurrentItem = items[1];
			var notifications = new List<string>();
			var redirected = false;
			carouselView.ScrollToRequested += (_, args) =>
			{
				Assert.Equal(ScrollToMode.Position, args.Mode);
				Assert.Equal(ScrollToPosition.Center, args.ScrollToPosition);
				Assert.Equal(animate, args.IsAnimated);
				notifications.Add($"first request {args.Index} at {carouselView.Position}");
				if (!redirected && args.Index == 1)
				{
					redirected = true;
					carouselView.CurrentItem = items[2];
					notifications.Add($"setter returned at {carouselView.Position}");
				}
			};
			carouselView.ScrollToRequested += (_, args) =>
				notifications.Add($"second request {args.Index} at {carouselView.Position}");
			carouselView.PositionChanged += (_, args) => notifications.Add($"position {args.CurrentPosition}");

			var checkedBeforeLayout = false;
			carouselView.HandlerChanged += (_, _) =>
			{
				if (carouselView.Handler is CarouselViewHandler handler)
				{
					string[] expected = animate
						? ["first request 1 at 0", "first request 2 at 0", "second request 2 at 0",
							"position 2", "setter returned at 2", "second request 1 at 2"]
						: ["first request 1 at 0", "first request 2 at 0", "second request 2 at 0",
							"setter returned at 0", "second request 1 at 0"];
					Assert.Equal(expected, notifications);
					Assert.False(handler.InitialPositionSet);
					Assert.DoesNotContain(handler.PlatformView.GetChildren<WScrollViewer>(), viewer => viewer.VerticalOffset > 0);
					checkedBeforeLayout = true;
				}
			};

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carouselView, async handler =>
			{
				Assert.True(checkedBeforeLayout);
				var scrollViewer = handler.PlatformView.GetChildren<WScrollViewer>().Single();
				Assert.True(await WaitForCenteredPositionAsync(handler, scrollViewer, 2, items[2]) >= items.Length);
			});
		}

		[Fact]
		public async Task UnanimatedVerticalLoopHonorsScrollToAfterEmptyLayout()
		{
			SetupBuilder();
			var items = CreateItems();
			var carouselView = CreateCarouselView(null, SnapPointsType.MandatorySingle, loop: true, ItemsLayoutOrientation.Vertical);
			carouselView.IsScrollAnimated = false;

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carouselView, async handler =>
			{
				Assert.True(await Wait(() => GetPrivateField<bool>(handler, "_isCarouselViewReady")));
				Assert.Null(carouselView.CurrentItem);
				carouselView.ItemsSource = items;
				carouselView.ScrollTo(2, position: ScrollToPosition.Start, animate: false);

				var viewer = handler.PlatformView.GetChildren<WScrollViewer>().Single();
				Assert.True(await WaitForCenteredPositionAsync(handler, viewer, 2, items[2]) >= items.Length);
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task AnimatedVerticalLoopStartupHonorsCenteredRedirectBeforeHandler(bool sourceAvailableAtAttachment)
		{
			SetupBuilder();
			var items = CreateItems();
			var carouselView = CreateCarouselView(sourceAvailableAtAttachment ? items : null,
				SnapPointsType.MandatorySingle, loop: true, ItemsLayoutOrientation.Vertical);
			carouselView.IsScrollAnimated = true;
			carouselView.CurrentItem = items[1];
			int? positionAtRequest = null;
			carouselView.ScrollToRequested += (_, args) =>
			{
				if (positionAtRequest.HasValue || args.Mode != ScrollToMode.Position || args.Index != 1
					|| args.ScrollToPosition != ScrollToPosition.Center || !args.IsAnimated)
					return;

				positionAtRequest = carouselView.Position;
				carouselView.ScrollTo(2, position: ScrollToPosition.Center, animate: false);
			};
			carouselView.HandlerChanged += (_, _) =>
			{
				if (!sourceAvailableAtAttachment && carouselView.Handler is CarouselViewHandler)
					carouselView.ItemsSource = items;
			};

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carouselView, async handler =>
			{
				var scrollViewer = handler.PlatformView.GetChildren<WScrollViewer>().Single();
				await WaitForCenteredPositionAsync(handler, scrollViewer, logicalPosition: 2, selectedItem: items[2]);
				Assert.True(await Wait(() => !GetPrivateField<bool>(handler, "_initialVerticalLoopScrollPending")));
				Assert.Equal(0, positionAtRequest);
				Assert.True(GetCenteredPhysicalPosition(handler, scrollViewer, logicalPosition: 2) >= items.Length);
				Assert.Equal(2, carouselView.Position);
				Assert.Same(items[2], carouselView.CurrentItem);
			});
		}

		[Theory]
		[InlineData(null)]
		[InlineData(false)]
		[InlineData(true)]
		public async Task AnimatedVerticalLoopPublishesScrollToPositionAfterEmptyLayout(bool? redirectInCallback)
		{
			SetupBuilder();
			var items = CreateItems();
			var carouselView = CreateCarouselView(null, SnapPointsType.MandatorySingle, loop: true, ItemsLayoutOrientation.Vertical);
			var positionChanges = new List<int>();
			carouselView.PositionChanged += (_, args) =>
			{
				positionChanges.Add(args.CurrentPosition);
				if (redirectInCallback == true && args.CurrentPosition == 2)
					carouselView.Position = 3;
			};

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carouselView, async handler =>
			{
				Assert.True(await Wait(() => GetPrivateField<bool>(handler, "_isCarouselViewReady")));
				Assert.Null(carouselView.CurrentItem);
				carouselView.ItemsSource = items;
				carouselView.ScrollTo(2, position: ScrollToPosition.Center, animate: true);

				if (redirectInCallback == false)
					carouselView.Position = 3;

				var expectedPosition = redirectInCallback.HasValue ? 3 : 2;
				int[] expectedChanges = redirectInCallback.HasValue ? [2, 3] : [2];
				Assert.Equal(expectedPosition, carouselView.Position);
				Assert.Equal(expectedChanges, positionChanges);
				var viewer = handler.PlatformView.GetChildren<WScrollViewer>().Single();
				await WaitForCenteredPositionAsync(handler, viewer, expectedPosition, items[expectedPosition]);
				Assert.Equal(expectedChanges, positionChanges);
			});
		}

		[Theory]
		[InlineData(0, false, false)]
		[InlineData(1, true, false)]
		[InlineData(1, false, false)]
		[InlineData(1, true, true)]
		public async Task MappingCurrentItemPublishesRequestBeforePositionWithoutScrollingBeforeLayout(int selectedIndex, bool animate, bool redirect)
		{
			SetupBuilder();
			var items = CreateItems();
			var carouselView = CreateCarouselView(items, SnapPointsType.None, loop: true, ItemsLayoutOrientation.Vertical);
			carouselView.IsScrollAnimated = animate;
			carouselView.CurrentItem = items[selectedIndex];
			var notifications = new List<string>();
			carouselView.ScrollToRequested += (_, args) =>
			{
				Assert.Equal(selectedIndex, args.Index);
				Assert.Equal(ScrollToPosition.Center, args.ScrollToPosition);
				Assert.Equal(animate, args.IsAnimated);
				notifications.Add($"request at {carouselView.Position}");
			};
			carouselView.PositionChanged += (_, args) =>
			{
				notifications.Add($"position {args.CurrentPosition}");
				if (redirect && args.CurrentPosition == selectedIndex)
					carouselView.Position = 2;
			};

			await InvokeOnMainThreadAsync(() =>
			{
				var handler = CreateHandler<CarouselViewHandler>(carouselView);
				try
				{
					Assert.False(handler.InitialPositionSet);
					string[] expectedNotifications = redirect ? ["request at 0", "position 1", "position 2"]
						: animate && selectedIndex != 0 ? ["request at 0", $"position {selectedIndex}"] : ["request at 0"];
					Assert.Equal(expectedNotifications, notifications);
					Assert.DoesNotContain(handler.PlatformView.GetChildren<WScrollViewer>(), viewer => viewer.VerticalOffset > 0);
					Assert.Equal(redirect ? 2 : animate ? selectedIndex : 0, carouselView.Position);
					Assert.Same(items[redirect ? 2 : selectedIndex], carouselView.CurrentItem);
				}
				finally
				{
					((IElementHandler)handler).DisconnectHandler();
				}
			});
		}

		[Fact]
		public async Task RestoringCurrentItemAfterClearBeforeLayoutPublishesNewScrollRequest()
		{
			SetupBuilder();
			var items = CreateItems();
			var carouselView = CreateCarouselView(items, SnapPointsType.None, loop: true, ItemsLayoutOrientation.Vertical);
			carouselView.IsScrollAnimated = false;
			carouselView.CurrentItem = items[1];
			var requests = new List<int>();
			carouselView.HandlerChanged += (_, _) =>
			{
				if (carouselView.Handler is not CarouselViewHandler handler)
					return;

				carouselView.ScrollToRequested += (_, args) => requests.Add(args.Index);
				Assert.False(handler.InitialPositionSet);
				carouselView.CurrentItem = null;
				Assert.Empty(requests);
				carouselView.CurrentItem = items[1];
				Assert.Equal(1, Assert.Single(requests));
				handler.UpdateValue(nameof(CarouselView.CurrentItem));
				Assert.Single(requests);
			};

			await InvokeOnMainThreadAsync(() =>
			{
				var handler = CreateHandler<CarouselViewHandler>(carouselView);
				try
				{
					Assert.Single(requests);
				}
				finally
				{
					((IElementHandler)handler).DisconnectHandler();
				}
			});
		}

		[Fact]
		public async Task ReplacingSelectedItemAtSameIndexBeforeLayoutPublishesOneNewScrollRequest()
		{
			SetupBuilder();
			var items = CreateItems();
			var replacements = CreateItems();
			const int selectedIndex = 1;
			var carouselView = CreateCarouselView(items, SnapPointsType.None, loop: true, ItemsLayoutOrientation.Vertical);
			carouselView.CurrentItem = items[selectedIndex];
			var requests = new List<(int Index, object Item)>();
			carouselView.ScrollToRequested += (_, args) => requests.Add((args.Index, carouselView.CurrentItem));

			await InvokeOnMainThreadAsync(() =>
			{
				var handler = CreateHandler<CarouselViewHandler>(carouselView);
				try
				{
					Assert.Equal((selectedIndex, items[selectedIndex]), Assert.Single(requests));
					Assert.False(handler.InitialPositionSet);

					carouselView.ItemsSource = replacements;
					carouselView.CurrentItem = replacements[selectedIndex];
					Assert.Equal([(selectedIndex, items[selectedIndex]), (selectedIndex, replacements[selectedIndex])], requests);

					handler.UpdateValue(nameof(CarouselView.CurrentItem));
					Assert.Equal(2, requests.Count);
					Assert.False(handler.InitialPositionSet);
				}
				finally
				{
					((IElementHandler)handler).DisconnectHandler();
				}
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task ChangingCurrentItemAgainBeforeLayoutPublishesSelectionAndRetargetsVerticalLoop(bool redirectFirstRequest)
		{
			SetupBuilder();
			var items = CreateItems();
			var carouselView = CreateCarouselView(items, SnapPointsType.None, loop: true, ItemsLayoutOrientation.Vertical);
			carouselView.CurrentItem = items[1];
			var notifications = new List<string>();
			carouselView.ScrollToRequested += (_, args) =>
			{
				notifications.Add($"request {args.Index} at {carouselView.Position}");
				if (redirectFirstRequest && args.Index == 1)
					carouselView.ScrollTo(3, position: ScrollToPosition.Center, animate: false);
			};
			carouselView.PositionChanged += (_, args) => notifications.Add($"position {args.CurrentPosition}");
			string[] expectedNotifications = redirectFirstRequest
				? ["request 1 at 0", "request 3 at 0", "request 2 at 0", "position 2"]
				: ["request 1 at 0", "position 1", "request 2 at 1", "position 2"];

			carouselView.HandlerChanged += (_, _) =>
			{
				if (carouselView.Handler is not CarouselViewHandler handler)
					return;

				Assert.False(handler.PlatformView.IsLoaded);
				Assert.Equal(redirectFirstRequest ? 0 : 1, carouselView.Position);
				carouselView.CurrentItem = items[2];
				Assert.Equal(2, carouselView.Position);
				handler.UpdateValue(nameof(CarouselView.CurrentItem));
				Assert.DoesNotContain(handler.PlatformView.GetChildren<WScrollViewer>(), viewer => viewer.VerticalOffset > 0);
				Assert.Equal(expectedNotifications, notifications);
			};

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carouselView, async handler =>
			{
				var scrollViewer = handler.PlatformView.GetChildren<WScrollViewer>().Single();
				var physicalPosition = await WaitForCenteredPositionAsync(handler, scrollViewer, 2, items[2]);
				Assert.True(await Wait(() => !GetPrivateField<bool>(handler, "_initialVerticalLoopScrollPending")));
				Assert.True(physicalPosition >= items.Length);
				Assert.Equal([.. expectedNotifications, "request 2 at 2"], notifications);
			});
		}

		[Fact]
		public async Task HorizontalLoopScrollToStartAlignsPartiallyVisibleItemWhenSwipeDisabled()
		{
			SetupBuilder();
			var carouselView = CreateCarouselView(CreateItems(), SnapPointsType.None, loop: true);

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carouselView, async handler =>
			{
				var scrollViewer = handler.PlatformView.GetChildren<WScrollViewer>().Single();
				var initialPosition = await WaitForInitialPositionAsync(handler, scrollViewer);
				var itemWidth = GetItemContainer(handler, initialPosition).ActualWidth;
				await ChangeViewAndWaitForSettleAsync(scrollViewer, itemWidth * 1.25);

				carouselView.IsSwipeEnabled = false;
				Assert.True(await Wait(() => scrollViewer.HorizontalScrollMode == Microsoft.UI.Xaml.Controls.ScrollMode.Disabled));
				var target = GetItemContainer(handler, 1);
				var leadingEdge = target.TransformToVisual(scrollViewer).TransformPoint(new WPoint()).X;
				Assert.InRange(leadingEdge, -itemWidth + 1, -1);

				carouselView.ScrollTo(1, position: ScrollToPosition.Start, animate: false);

				Assert.True(await Wait(() => handler.PlatformView.ContainerFromIndex(1) is WFrameworkElement container
					&& Math.Abs(container.TransformToVisual(scrollViewer).TransformPoint(new WPoint()).X) <= 1));
			});
		}

		[Theory]
		[InlineData(true)]
		[InlineData(false)]
		public async Task VerticalLoopHonorsCurrentItemAfterItemsArriveFollowingFirstLayout(bool selectBeforeSource)
		{
			SetupBuilder();
			var items = CreateItems();
			var carouselView = CreateCarouselView(null, SnapPointsType.None, loop: true, ItemsLayoutOrientation.Vertical);

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carouselView, async handler =>
			{
				Assert.True(await Wait(() =>
				{
					handler.PlatformView.UpdateLayout();
					return GetPrivateField<bool>(handler, "_isCarouselViewReady");
				}));
				Assert.False(handler.InitialPositionSet);

				if (selectBeforeSource)
					carouselView.CurrentItem = items[3];

				carouselView.ItemsSource = items;
				if (!selectBeforeSource)
					carouselView.CurrentItem = items[3];

				Assert.Equal(3, carouselView.Position);
				Assert.True(handler.InitialPositionSet);

				var scrollViewer = handler.PlatformView.GetChildren<WScrollViewer>().Single();
				var physicalPosition = await WaitForCenteredPositionAsync(handler, scrollViewer, 3, items[3]);
				Assert.True(physicalPosition >= items.Length);
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task VerticalLoopStartsWithDefaultSelectionAfterItemsArriveFollowingFirstLayout(bool populateExistingSource)
		{
			SetupBuilder();
			var items = CreateItems();
			const ItemsLayoutOrientation orientation = ItemsLayoutOrientation.Vertical;
			var carouselView = CreateCarouselView(null, SnapPointsType.None, loop: true, orientation);

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carouselView, async handler =>
			{
				Assert.True(await Wait(() =>
				{
					handler.PlatformView.UpdateLayout();
					return GetPrivateField<bool>(handler, "_isCarouselViewReady");
				}));
				Assert.False(handler.InitialPositionSet);
				Assert.Null(carouselView.CurrentItem);

				if (populateExistingSource)
				{
					var source = new ObservableCollection<object>();
					carouselView.ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset;
					carouselView.ItemsSource = source;
					await DrainDispatcherQueueAsync(handler.PlatformView);
					Assert.False(handler.InitialPositionSet);
					foreach (var item in items)
						source.Add(item);
				}
				else
					carouselView.ItemsSource = items;

				var scrollViewer = handler.PlatformView.GetChildren<WScrollViewer>().Single();
				Assert.True(await Wait(() => handler.InitialPositionSet
					&& !GetPrivateField<bool>(handler, "_initialVerticalLoopScrollPending")));
				await DrainDispatcherQueueAsync(scrollViewer);
				var physicalPosition = await WaitForCenteredPositionAsync(handler, scrollViewer, 0, items[0]);
				Assert.True(physicalPosition >= items.Length);

				var itemHeight = GetItemContainer(handler, physicalPosition).ActualHeight;
				var centeredOffset = GetCenteredOffset(handler, scrollViewer, physicalPosition, orientation);
				await ChangeViewAndWaitForSettleAsync(scrollViewer, centeredOffset - itemHeight, orientation);
				Assert.Equal(physicalPosition - 1, await WaitForCenteredPositionAsync(handler, scrollViewer, items.Length - 1, items[^1]));
				Assert.Equal(items.Length - 1, carouselView.Position);
				Assert.Same(items[^1], carouselView.CurrentItem);
			});
		}

		[Theory]
		[InlineData(120, false, true)]
		[InlineData(-120, false, true)]
		[InlineData(-120, true, true)]
		[InlineData(-120, false, false)]
		public async Task LoopedVerticalCarouselStillStartsAfterWheelBeforeTheInitialJump(int delta, bool isHorizontal, bool isSwipeEnabled)
		{
			SetupBuilder();
			var items = CreateItems();
			var carouselView = CreateCarouselView(items, SnapPointsType.None, loop: true, ItemsLayoutOrientation.Vertical);
			carouselView.IsSwipeEnabled = isSwipeEnabled;
			(double Offset, bool ScrollDisabled, double ScrollableHeight, bool StartupPending)? wheelResult = null;
			Microsoft.UI.Xaml.Controls.ListViewBase list = null;
			carouselView.HandlerChanged += (_, _) =>
			{
				if (list is not null)
					list.LayoutUpdated -= SimulateBoundaryWheel;

				list = null;
				if (carouselView.Handler is not CarouselViewHandler handler)
					return;

				list = handler.PlatformView;
				list.LayoutUpdated += SimulateBoundaryWheel;
			};

			void SimulateBoundaryWheel(object sender, object args)
			{
				if (carouselView.Handler is not CarouselViewHandler handler || !handler.InitialPositionSet
					|| !GetPrivateField<bool>(handler, "_initialVerticalLoopScrollPending")
					|| GetPrivateField<int>(handler, "_initialVerticalLoopIndex") != -1
					|| GetPrivateField<Microsoft.UI.Xaml.Input.PointerEventHandler>(handler, "_scrollViewerPointerWheelChanged") is null
					|| list is null || GetPrivateField<WScrollViewer>(handler, "_scrollViewer") is not { } scrollViewer)
					return;

				list.LayoutUpdated -= SimulateBoundaryWheel;
				var offset = scrollViewer.VerticalOffset;
				var scrollDisabled = scrollViewer.VerticalScrollMode == Microsoft.UI.Xaml.Controls.ScrollMode.Disabled;
				var scrollableHeight = scrollViewer.ScrollableHeight;
				InvokeWheelListener(handler, delta, isHorizontal);
				wheelResult = (offset, scrollDisabled, scrollableHeight, GetPrivateField<bool>(handler, "_initialVerticalLoopScrollPending"));
			}

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carouselView, async handler =>
			{
				var scrollViewer = handler.PlatformView.GetChildren<WScrollViewer>().Single();
				var physicalPosition = await WaitForInitialPositionAsync(handler, scrollViewer);
				Assert.True(wheelResult.HasValue, "The wheel must run before startup chooses its native target.");
				var (offset, scrollDisabled, scrollableHeight, startupPending) = wheelResult.Value;
				Assert.Equal(0d, offset);
				Assert.Equal(!isSwipeEnabled, scrollDisabled);
				if (delta < 0)
					Assert.True(scrollableHeight > 0, "The offset must have room to move forward if vertical wheel input is accepted.");
				Assert.True(startupPending);
				Assert.True(physicalPosition >= items.Length);
				Assert.Same(items[0], carouselView.CurrentItem);

				Assert.True(await Wait(() => !GetPrivateField<bool>(handler, "_initialVerticalLoopScrollPending")));
				if (!isSwipeEnabled)
				{
					carouselView.IsSwipeEnabled = true;
					Assert.True(await Wait(() => scrollViewer.VerticalScrollMode != Microsoft.UI.Xaml.Controls.ScrollMode.Disabled));
				}
				await DrainDispatcherQueueAsync(scrollViewer);
				physicalPosition = await WaitForCenteredPositionAsync(handler, scrollViewer, 0, items[0]);
				var itemHeight = GetItemContainer(handler, physicalPosition).ActualHeight;
				var initialOffset = GetCenteredOffset(handler, scrollViewer, physicalPosition, ItemsLayoutOrientation.Vertical);
				Assert.True(initialOffset >= itemHeight, "The initial offset must allow backward scrolling.");
				await ChangeViewAndWaitForSettleAsync(scrollViewer, initialOffset - itemHeight, ItemsLayoutOrientation.Vertical);
				Assert.Equal(physicalPosition - 1, await WaitForCenteredPositionAsync(handler, scrollViewer, items.Length - 1, items[^1]));
				Assert.Equal(items.Length - 1, carouselView.Position);
				Assert.Same(items[^1], carouselView.CurrentItem);
			});
		}

		[Theory]
		[InlineData(true, true)]
		[InlineData(false, false)]
		public async Task LoopedVerticalCarouselStillCentersAfterNoOpWheelDuringStartup(bool isHorizontal, bool isSwipeEnabled)
		{
			SetupBuilder();
			var items = CreateItems();
			var carouselView = CreateCarouselView(items, SnapPointsType.None, loop: true, ItemsLayoutOrientation.Vertical);
			carouselView.PeekAreaInsets = new Thickness(0, 20);
			carouselView.IsSwipeEnabled = isSwipeEnabled;
			(int Index, bool ScrollDisabled, bool StartupPending)? wheelResult = null;
			// The base ViewChanged listener raises Scrolled before the carousel settles startup.
			carouselView.Scrolled += (_, _) =>
			{
				if (wheelResult.HasValue || carouselView.Handler is not CarouselViewHandler handler
					|| !GetPrivateField<bool>(handler, "_initialVerticalLoopScrollPending")
					|| GetPrivateField<bool>(handler, "_initialVerticalLoopScrollSettled")
					|| handler.PlatformView.GetChildren<WScrollViewer>().FirstOrDefault() is not { } scrollViewer)
					return;

				var index = GetPrivateField<int>(handler, "_initialVerticalLoopIndex");
				var offset = scrollViewer.VerticalOffset;
				if (index < items.Length || offset <= 0 || offset >= scrollViewer.ScrollableHeight)
					return;

				var scrollDisabled = scrollViewer.VerticalScrollMode == Microsoft.UI.Xaml.Controls.ScrollMode.Disabled;
				InvokeWheelListener(handler, -120, isHorizontal);
				wheelResult = (index, scrollDisabled, GetPrivateField<bool>(handler, "_initialVerticalLoopScrollPending"));
			};

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carouselView, async handler =>
			{
				var scrollViewer = handler.PlatformView.GetChildren<WScrollViewer>().Single();
				Assert.True(await Wait(() =>
				{
					handler.PlatformView.UpdateLayout();
					return wheelResult.HasValue;
				}, timeout: 3000), "Wheel input must reach an issued, unsettled loop target with room to scroll.");
				var (index, scrollDisabled, startupPending) = wheelResult.Value;
				Assert.Equal(!isSwipeEnabled, scrollDisabled);
				Assert.True(startupPending, "No-op wheel input must leave startup pending.");
				Assert.True(await Wait(() => !GetPrivateField<bool>(handler, "_initialVerticalLoopScrollPending")));

				var centeredIndex = await WaitForCenteredPositionAsync(handler, scrollViewer, logicalPosition: 0, selectedItem: items[0]);
				Assert.Equal(index, centeredIndex);
				Assert.True(scrollViewer.ViewportHeight - GetItemContainer(handler, centeredIndex).ActualHeight > 2);
			});
		}

		[Theory]
		[InlineData(false, 2, 2)]
		[InlineData(true, 2, 2)]
		[InlineData(false, 0.25, 0)]
		public async Task LoopedVerticalCarouselTracksUserScrollThatSupersedesIssuedStartup(bool wheelInput, double itemsToScroll, int expectedPosition)
		{
			SetupBuilder();
			var items = CreateItems();
			var carouselView = CreateCarouselView(items, SnapPointsType.None, loop: true, ItemsLayoutOrientation.Vertical);

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carouselView, async handler =>
			{
				var scrollViewer = handler.PlatformView.GetChildren<WScrollViewer>().Single();
				var initialIndex = await WaitForInitialPositionAsync(handler, scrollViewer);
				Assert.True(await Wait(() => !GetPrivateField<bool>(handler, "_initialVerticalLoopScrollPending")));
				Assert.True(initialIndex >= items.Length);

				// Keep an issued startup target pending while native scrolling moves away from it.
				SetPrivateField(handler, "_initialVerticalLoopIndex", initialIndex);
				SetPrivateField(handler, "_initialVerticalLoopScrollPending", true);
				if (wheelInput)
				{
					InvokeWheelListener(handler, -120);
					Assert.False(GetPrivateField<bool>(handler, "_initialVerticalLoopScrollPending"));
				}
				else
					InvokePrivateMethod(handler, "OnScrollViewerPointerPressed", scrollViewer, null);
				try
				{
					var targetOffset = scrollViewer.VerticalOffset + itemsToScroll * GetItemContainer(handler, initialIndex).ActualHeight;
					await ChangeViewAndWaitForSettleAsync(scrollViewer, targetOffset, ItemsLayoutOrientation.Vertical, disableAnimation: false);
				}
				finally
				{
					if (!wheelInput)
						InvokePrivateMethod(handler, "OnScrollViewerPointerReleased", scrollViewer, null);
				}

				Assert.False(GetPrivateField<bool>(handler, "_initialVerticalLoopScrollPending"));
				if (itemsToScroll >= 1)
					Assert.Equal(initialIndex + (int)itemsToScroll, await WaitForCenteredPositionAsync(handler, scrollViewer, expectedPosition, items[expectedPosition]));
				Assert.Equal(expectedPosition, carouselView.Position);
				Assert.Same(items[expectedPosition], carouselView.CurrentItem);
			});
		}

		[Fact]
		public async Task LoopedVerticalCarouselTracksNativeScrollAfterStartupViewChanged()
		{
			SetupBuilder();
			var items = CreateItems();
			var carouselView = CreateCarouselView(items, SnapPointsType.Mandatory, loop: true, ItemsLayoutOrientation.Vertical);
			carouselView.IsScrollAnimated = false;
			var issuedReplacement = false;
			carouselView.HandlerChanged += (_, _) =>
			{
				if (carouselView.Handler is not CarouselViewHandler handler)
					return;

				var list = handler.PlatformView;
				list.Loaded += OnLoaded;

				void OnLoaded(object sender, Microsoft.UI.Xaml.RoutedEventArgs args)
				{
					list.Loaded -= OnLoaded;
					var viewer = list.GetChildren<WScrollViewer>().Single();
					viewer.ViewChanged += OnViewChanged;

					void OnViewChanged(object nativeSender, Microsoft.UI.Xaml.Controls.ScrollViewerViewChangedEventArgs nativeArgs)
					{
						if (nativeArgs.IsIntermediate || !GetPrivateField<bool>(handler, "_initialVerticalLoopScrollPending")
							|| GetCenteredPhysicalPosition(handler, viewer, 0) < items.Length)
							return;

						viewer.ViewChanged -= OnViewChanged;
						issuedReplacement = viewer.ChangeView(null, viewer.VerticalOffset + 2 * viewer.ViewportHeight, null, true);
					}
				}
			};

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carouselView, async handler =>
			{
				var viewer = handler.PlatformView.GetChildren<WScrollViewer>().Single();
				await WaitForCenteredPositionAsync(handler, viewer, 2, items[2]);
				Assert.True(issuedReplacement);
				Assert.False(GetPrivateField<bool>(handler, "_initialVerticalLoopScrollPending"));
			});
		}

		[Fact]
		public async Task LoopedVerticalCarouselCentersStartupWhilePointerIsHeldStill()
		{
			SetupBuilder();
			var items = CreateItems();
			var carouselView = CreateCarouselView(items, SnapPointsType.None, loop: true, ItemsLayoutOrientation.Vertical);
			carouselView.PeekAreaInsets = new Thickness(0, 20);
			var pressedBeforeJump = false;
			carouselView.ScrollToRequested += (_, _) =>
			{
				if (carouselView.Handler is not CarouselViewHandler handler)
					return;

				pressedBeforeJump = GetPrivateField<int>(handler, "_initialVerticalLoopIndex") < 0;
				InvokePrivateMethod(handler, "OnScrollViewerPointerPressed", null, null);
			};

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carouselView, async handler =>
			{
				var viewer = handler.PlatformView.GetChildren<WScrollViewer>().Single();
				try
				{
					var index = await WaitForCenteredPositionAsync(handler, viewer, 0, items[0]);
					Assert.True(pressedBeforeJump);
					Assert.True(GetPrivateField<bool>(handler, "_isPointerPressed"));
					Assert.True(index >= items.Length);
					Assert.True(viewer.ViewportHeight - GetItemContainer(handler, index).ActualHeight > 2);
				}
				finally
				{
					InvokePrivateMethod(handler, "OnScrollViewerPointerReleased", viewer, null);
				}
			});
		}

		static void InvokeWheelListener(CarouselViewHandler handler, int delta, bool isHorizontal = false)
		{
			// WinUI supplies the routed event args; substitute only the values read from them.
			var previous = handler.ScrollViewerWheelInputProvider;
			handler.ScrollViewerWheelInputProvider = (_, _) => (delta, isHorizontal);
			try
			{
				var listener = GetPrivateField<Microsoft.UI.Xaml.Input.PointerEventHandler>(handler, "_scrollViewerPointerWheelChanged");
				// Exercise the subscription without relying on the sender object's identity.
				listener(new object(), null);
			}
			finally
			{
				handler.ScrollViewerWheelInputProvider = previous;
			}
		}

		[Fact]
		public async Task LoopedVerticalCarouselRetargetsStartupScrollAfterItemsAreAdded()
		{
			SetupBuilder();
			var items = new ObservableCollection<object>(CreateItems());
			var initialItem = items[0];
			var carouselView = CreateCarouselView(items, SnapPointsType.MandatorySingle, loop: true, ItemsLayoutOrientation.Vertical);
			carouselView.ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset;
			bool appended = false;
			bool positionChanged = false;
			carouselView.PositionChanged += (_, _) => positionChanged = true;
			carouselView.Scrolled += (_, args) =>
			{
				if (appended || args.VerticalOffset <= 0)
					return;

				appended = true;
				items.Add(new object());
			};

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carouselView, async handler =>
			{
				var scrollViewer = handler.PlatformView.GetChildren<WScrollViewer>().Single();
				Assert.True(await Wait(() => appended));
				var position = await WaitForCenteredPositionAsync(handler, scrollViewer, logicalPosition: 0);
				Assert.True(position >= items.Count);
				Assert.Equal(0, carouselView.Position);
				Assert.Same(initialItem, carouselView.CurrentItem);
				Assert.False(positionChanged);

				Assert.True(await Wait(() => !GetPrivateField<bool>(handler, "_initialVerticalLoopScrollPending")));
				carouselView.ScrollTo(3, position: ScrollToPosition.Start, animate: false);
				position = await WaitForCenteredPositionAsync(handler, scrollViewer, logicalPosition: 3);
				Assert.True(position >= items.Count);
				Assert.True(await Wait(() => carouselView.Position == 3 && ReferenceEquals(carouselView.CurrentItem, items[3])));
			});
		}

		[Fact]
		public async Task LoopedVerticalCarouselRetargetsStartupAfterPositionChangedAddsAnItem()
		{
			SetupBuilder();
			var items = new ObservableCollection<object>(CreateItems());
			var initialItem = items[1];
			var carouselView = CreateCarouselView(items, SnapPointsType.MandatorySingle, loop: true, ItemsLayoutOrientation.Vertical);
			carouselView.ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset;
			carouselView.IsScrollAnimated = false;
			carouselView.CurrentItem = initialItem;
			bool appended = false;
			carouselView.PositionChanged += (_, args) =>
			{
				if (!appended && args.CurrentPosition == 1)
				{
					appended = true;
					items.Add(new object());
				}
			};

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carouselView, async handler =>
			{
				var scrollViewer = handler.PlatformView.GetChildren<WScrollViewer>().Single();
				Assert.True(await Wait(() => appended && !GetPrivateField<bool>(handler, "_initialVerticalLoopScrollPending")));
				var position = await WaitForCenteredPositionAsync(handler, scrollViewer, logicalPosition: 1);
				Assert.True(position >= items.Count);
				Assert.Equal(1, carouselView.Position);
				Assert.Same(initialItem, carouselView.CurrentItem);
			});
		}

		[Fact]
		public async Task LoopedVerticalCarouselRetargetsPendingStartupScroll()
		{
			SetupBuilder();
			var items = CreateItems();
			var carouselView = CreateCarouselView(items, SnapPointsType.MandatorySingle, loop: true, ItemsLayoutOrientation.Vertical);
			carouselView.CurrentItem = items[1];
			bool redirected = false;
			carouselView.Scrolled += (_, args) =>
			{
				if (redirected || args.VerticalOffset <= 0)
					return;

				redirected = true;
				carouselView.Position = 2;
			};

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carouselView, async handler =>
			{
				var scrollViewer = handler.PlatformView.GetChildren<WScrollViewer>().Single();
				var position = await WaitForCenteredPositionAsync(handler, scrollViewer, logicalPosition: 2);
				Assert.True(position >= items.Length);
				Assert.True(redirected);
				Assert.Equal(2, carouselView.Position);
				Assert.Same(items[2], carouselView.CurrentItem);
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task CurrentItemChangedFromStartupScrolledPublishesScrollRequest(bool redirect)
		{
			SetupBuilder();
			var items = CreateItems();
			var carouselView = CreateCarouselView(items, SnapPointsType.MandatorySingle, loop: true, ItemsLayoutOrientation.Vertical);
			carouselView.IsScrollAnimated = false;
			carouselView.CurrentItem = items[1];
			ScrollToRequestEventArgs selectionRequest = null;
			bool pendingAfterRequest = false;
			double offsetBeforeRequest = 0, offsetAfterRequest = 0;
			var changedSelection = false;
			var expectedPosition = redirect ? 3 : 2;
			carouselView.ScrollToRequested += (_, args) =>
			{
				if (changedSelection && args.Index == 2)
				{
					selectionRequest = args;
					if (redirect)
						carouselView.ScrollTo(3, position: ScrollToPosition.Center, animate: false);
				}
			};
			carouselView.Scrolled += (_, args) =>
			{
				if (changedSelection || args.VerticalOffset <= 0
					|| carouselView.Handler is not CarouselViewHandler { InitialPositionSet: true } handler
					|| !GetPrivateField<bool>(handler, "_initialVerticalLoopScrollPending"))
					return;

				changedSelection = true;
				var viewer = handler.PlatformView.GetChildren<WScrollViewer>().Single();
				offsetBeforeRequest = viewer.VerticalOffset;
				carouselView.CurrentItem = items[2];
				offsetAfterRequest = viewer.VerticalOffset;
				pendingAfterRequest = GetPrivateField<bool>(handler, "_initialVerticalLoopScrollPending");
			};

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carouselView, async handler =>
			{
				var viewer = handler.PlatformView.GetChildren<WScrollViewer>().Single();
				Assert.True(await WaitForCenteredPositionAsync(handler, viewer, expectedPosition, items[expectedPosition]) >= items.Length);
				Assert.NotNull(selectionRequest);
				Assert.Equal(ScrollToPosition.Center, selectionRequest.ScrollToPosition);
				Assert.False(selectionRequest.IsAnimated);
				Assert.True(pendingAfterRequest);
				Assert.Equal(offsetBeforeRequest, offsetAfterRequest);
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task LoopedVerticalCarouselHonorsScrollToDuringStartup(bool scrollToEqualItem)
		{
			SetupBuilder();
			var items = CreateItems();
			string equalItem = null;
			if (scrollToEqualItem)
			{
				const string target = "Target item";
				items[3] = target;
				equalItem = new string(target.ToCharArray());
				Assert.NotSame(target, equalItem);
			}
			var carouselView = CreateCarouselView(items, SnapPointsType.MandatorySingle, loop: true, ItemsLayoutOrientation.Vertical);
			bool redirected = false;
			carouselView.Scrolled += (_, args) =>
			{
				if (redirected || args.VerticalOffset <= 0
					|| carouselView.Handler is not CarouselViewHandler handler
					|| !GetPrivateField<bool>(handler, "_initialVerticalLoopScrollPending"))
					return;

				redirected = true;
				if (scrollToEqualItem)
					carouselView.ScrollTo(equalItem, position: ScrollToPosition.Start, animate: false);
				else
					carouselView.ScrollTo(3, position: ScrollToPosition.Start, animate: false);
			};

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carouselView, async handler =>
			{
				var scrollViewer = handler.PlatformView.GetChildren<WScrollViewer>().Single();
				Assert.True(await Wait(() => redirected && carouselView.Position == 3));
				var position = await WaitForCenteredPositionAsync(handler, scrollViewer, logicalPosition: 3);
				Assert.True(position >= items.Length);
				Assert.Equal(3, carouselView.Position);
				Assert.Same(items[3], carouselView.CurrentItem);
			});
		}

		[Theory]
		[InlineData(false, null)]
		[InlineData(true, null)]
		[InlineData(false, 3)]
		[InlineData(true, 3)]
		[InlineData(true, 0)]
		public async Task LoopedVerticalCarouselReconcilesStartupSelectionAfterSourceChanges(bool replaceImmediately, int? redirectPosition)
		{
			SetupBuilder();
			var items = CreateItems();
			var replacement = replaceImmediately || redirectPosition.HasValue ? CreateItems() : items;
			var carouselView = CreateCarouselView(items, SnapPointsType.MandatorySingle, loop: true, ItemsLayoutOrientation.Vertical);
			carouselView.CurrentItem = items[1];
			carouselView.IsScrollAnimated = false;
			bool sourceChanged = false;
			if (redirectPosition is int targetPosition)
			{
				carouselView.CurrentItemChanged += (_, args) =>
				{
					if (ReferenceEquals(args.CurrentItem, replacement[1]))
						carouselView.CurrentItem = replacement[targetPosition];
				};
			}

			carouselView.PositionChanged += (_, args) =>
			{
				if (!sourceChanged && args.CurrentPosition == 1)
				{
					sourceChanged = true;
					carouselView.ItemsSource = replaceImmediately ? replacement : null;
				}
			};

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carouselView, async handler =>
			{
				Assert.True(await Wait(() => sourceChanged));
				if (!replaceImmediately)
				{
					Assert.Null(carouselView.ItemsSource);
					await DrainDispatcherQueueAsync(handler.PlatformView);
					carouselView.ItemsSource = replacement;
				}
				var scrollViewer = handler.PlatformView.GetChildren<WScrollViewer>().Single();
				Assert.True(await Wait(() => !GetPrivateField<bool>(handler, "_initialVerticalLoopScrollPending")));
				var selectedPosition = redirectPosition ?? 1;
				var position = await WaitForCenteredPositionAsync(handler, scrollViewer, selectedPosition, replacement[selectedPosition]);
				Assert.True(position >= replacement.Length);
				Assert.Equal(selectedPosition, carouselView.Position);
				Assert.Same(replacement[selectedPosition], carouselView.CurrentItem);

				carouselView.CurrentItem = replacement[2];
				position = await WaitForCenteredPositionAsync(handler, scrollViewer, logicalPosition: 2, selectedItem: replacement[2]);
				Assert.True(position >= replacement.Length);
				Assert.Equal(2, carouselView.Position);
				Assert.Same(replacement[2], carouselView.CurrentItem);
			});
		}

		[Theory]
		[InlineData(true, false, SnapPointsType.MandatorySingle)]
		[InlineData(false, false, SnapPointsType.MandatorySingle)]
		[InlineData(true, true, SnapPointsType.None)]
		[InlineData(false, true, SnapPointsType.None)]
		[InlineData(true, true, SnapPointsType.MandatorySingle)]
		public async Task LoopedVerticalCarouselHonorsPositionChangedOverrideDuringStartup(bool redirectByItem, bool animate, SnapPointsType snapPointsType)
		{
			SetupBuilder();
			var items = CreateItems();
			var carouselView = CreateCarouselView(items, snapPointsType, loop: true, ItemsLayoutOrientation.Vertical);
			carouselView.IsScrollAnimated = animate;
			carouselView.CurrentItem = items[1];
			var requests = new List<int>();
			if (redirectByItem && animate)
			{
				carouselView.HandlerChanged += (_, _) =>
				{
					if (carouselView.Handler is CarouselViewHandler)
						carouselView.ScrollToRequested += (_, args) => requests.Add(args.Index);
				};
			}
			bool redirected = false;
			carouselView.PositionChanged += (_, args) =>
			{
				if (redirected || args.CurrentPosition != 1)
					return;

				redirected = true;
				if (redirectByItem)
					carouselView.CurrentItem = items[2];
				else
					carouselView.Position = 2;
			};

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carouselView, async handler =>
			{
				var scrollViewer = handler.PlatformView.GetChildren<WScrollViewer>().Single();
				var position = await WaitForCenteredPositionAsync(handler, scrollViewer, logicalPosition: 2);
				Assert.True(position >= items.Length);
				Assert.True(redirected);
				if (redirectByItem && animate)
					Assert.Equal(2, Assert.Single(requests));
				Assert.True(await Wait(() => carouselView.Position == 2 && ReferenceEquals(carouselView.CurrentItem, items[2])));
				Assert.Equal(2, carouselView.Position);
				Assert.Same(items[2], carouselView.CurrentItem);
			});
		}

		[Theory]
		[InlineData(SnapPointsType.MandatorySingle, false)]
		[InlineData(SnapPointsType.MandatorySingle, true)]
		[InlineData(SnapPointsType.None, false)]
		[InlineData(SnapPointsType.None, true)]
		public async Task DisconnectFromPositionChangedDuringVerticalLoopStartupDoesNotCrash(SnapPointsType snapPointsType, bool animated)
		{
			SetupBuilder();
			var items = CreateItems();
			var carouselView = CreateCarouselView(items, snapPointsType, loop: true, ItemsLayoutOrientation.Vertical);
			carouselView.IsScrollAnimated = animated;
			carouselView.CurrentItem = items[1];
			Assert.Equal(0, carouselView.Position);
			var layout = new Grid { Children = { carouselView } };
			var disconnected = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			carouselView.PositionChanged += (_, args) =>
			{
				if (args.CurrentPosition != 1 || carouselView.Handler is not CarouselViewHandler handler)
					return;

				var list = handler.PlatformView;
				try
				{
					IElementHandler elementHandler = handler;
					elementHandler.DisconnectHandler();
					// ToHandler can reattach the same handler after the attachment-time callback returns.
					Assert.Null(elementHandler.VirtualView);
					Assert.False(handler.InitialPositionSet);
					Assert.False(GetPrivateField<bool>(handler, "_isCarouselViewReady"));
					Assert.Null(list.ItemsSource);
					disconnected.TrySetResult();
				}
				catch (Exception exception)
				{
					disconnected.TrySetException(exception);
				}
			};
			await CreateHandlerAndAddToWindow<LayoutHandler>(layout, _ =>
				disconnected.Task.WaitAsync(TimeSpan.FromSeconds(3)));
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task LoopedVerticalCarouselHonorsCurrentItemChangedOverrideDuringStartup(bool animate)
		{
			SetupBuilder();
			var items = CreateItems();
			var carouselView = CreateCarouselView(items, SnapPointsType.MandatorySingle, loop: true, ItemsLayoutOrientation.Vertical);
			carouselView.IsScrollAnimated = animate;
			var requests = new List<(int Index, object CurrentItem)>();
			carouselView.ScrollToRequested += (_, args) =>
			{
				Assert.Equal(animate, args.IsAnimated);
				requests.Add((args.Index, carouselView.CurrentItem));
			};
			bool redirected = false;
			carouselView.CurrentItemChanged += (_, args) =>
			{
				if (!redirected && ReferenceEquals(args.CurrentItem, items[0]))
				{
					redirected = true;
					carouselView.CurrentItem = items[2];
				}
			};

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carouselView, async handler =>
			{
				var scrollViewer = handler.PlatformView.GetChildren<WScrollViewer>().Single();
				var position = await WaitForCenteredPositionAsync(handler, scrollViewer, 2, items[2]);
				Assert.True(position >= items.Length);
				Assert.True(redirected);
				if (animate)
					Assert.Equal([(2, items[2])], requests);
				else
					Assert.Equal([(0, items[0]), (2, items[2])], requests);
				Assert.Equal(2, carouselView.Position);
				Assert.Same(items[2], carouselView.CurrentItem);
			});
		}

		[Theory]
		[InlineData(0)]
		[InlineData(1)]
		[InlineData(5)]
		public async Task LoopedIndexLookupHandlesEmptyAndUnknownItems(int count)
		{
			await InvokeOnMainThreadAsync(() =>
			{
				var items = Enumerable.Range(0, count).Select(_ => new object()).ToArray();
				var source = new Microsoft.UI.Xaml.Data.CollectionViewSource { Source = items };
				var loop = new LoopableCollectionView(source.View) { IsLoopingEnabled = true, CenterMode = true };
				try
				{
					Assert.Equal(-1, loop.IndexOf(new object()));
					for (int index = 0; index < items.Length; index++)
					{
						var physicalIndex = loop.IndexOf(items[index]);
						Assert.True(physicalIndex > count);
						Assert.Equal(index, physicalIndex % count);
						Assert.Same(items[index], loop[physicalIndex]);
					}
				}
				finally
				{
					loop.CleanUp();
				}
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
		public async Task ReplacedScrollViewerIgnoresObsoleteViewChangedCallback()
		{
			SetupBuilder();
			var carouselView = CreateCarouselView(CreateItems(), SnapPointsType.MandatorySingle, loop: false);
			carouselView.RemainingItemsThreshold = 100;

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carouselView, async handler =>
			{
				var scrollViewer = handler.PlatformView.GetChildren<WScrollViewer>().Single();
				await WaitForInitialPositionAsync(handler, scrollViewer);
				var callbackField = typeof(ItemsViewHandler<CarouselView>).GetField(
					"_scrollViewerViewChanged",
					BindingFlags.Instance | BindingFlags.NonPublic);
				Assert.NotNull(callbackField);
				var obsoleteCallback = Assert.IsType<EventHandler<Microsoft.UI.Xaml.Controls.ScrollViewerViewChangedEventArgs>>(
					callbackField.GetValue(handler));
				var replacementViewer = new WScrollViewer();
				InvokePrivateMethod(handler, "OnScrollViewerFound", replacementViewer);
				var currentCallback = Assert.IsType<EventHandler<Microsoft.UI.Xaml.Controls.ScrollViewerViewChangedEventArgs>>(
					callbackField.GetValue(handler));
				Assert.NotSame(obsoleteCallback, currentCallback);

				int scrolled = 0;
				int thresholdReached = 0;
				carouselView.Scrolled += (_, _) => scrolled++;
				carouselView.RemainingItemsThresholdReached += (_, _) => thresholdReached++;

				obsoleteCallback(scrollViewer, null);
				Assert.Equal(0, scrolled);
				Assert.Equal(0, thresholdReached);

				currentCallback(replacementViewer, null);
				Assert.Equal(1, scrolled);
				Assert.Equal(1, thresholdReached);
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
		public async Task ClearingItemsSourceFromScrolledSkipsRemainingItemsThreshold()
		{
			SetupBuilder();
			var carouselView = CreateCarouselView(CreateItems(), SnapPointsType.MandatorySingle, loop: false);

			await CreateHandlerAndAddToWindow<CarouselViewHandler>(carouselView, async handler =>
			{
				var scrollViewer = handler.PlatformView.GetChildren<WScrollViewer>().Single();
				await WaitForInitialPositionAsync(handler, scrollViewer);
				Assert.NotNull(handler.PlatformView.ItemsSource);
				carouselView.RemainingItemsThreshold = 0;
				int thresholdNotifications = 0;
				carouselView.RemainingItemsThresholdReached += (_, _) => thresholdNotifications++;
				bool clearedSource = false;
				carouselView.Scrolled += (_, _) =>
				{
					clearedSource = true;
					carouselView.ItemsSource = null;
				};

				handler.HandleScroll(scrollViewer);

				Assert.True(clearedSource);
				Assert.Null(carouselView.ItemsSource);
				Assert.Null(handler.PlatformView.ItemsSource);
				Assert.Same(carouselView, ((IElementHandler)handler).VirtualView);
				Assert.Equal(0, thresholdNotifications);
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
				SetPrivateField(handler, "_hasInternalCurrentItemUpdate", true);
				SetPrivateField(handler, "_internalCurrentItemUpdate", new object());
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
				Assert.False(GetPrivateField<bool>(handler, "_hasInternalCurrentItemUpdate"));
				Assert.Null(GetPrivateField<object>(handler, "_internalCurrentItemUpdate"));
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
			int logicalPosition,
			object selectedItem = null)
		{
			var orientation = handler.VirtualView.ItemsLayout.Orientation;
			bool isReady = await Wait(
				() =>
				{
					handler.PlatformView.UpdateLayout();
					return GetViewportLength(scrollViewer, orientation) > 0
						&& GetCenteredPhysicalPosition(handler, scrollViewer, logicalPosition) >= 0
						&& (selectedItem is null || (handler.VirtualView.Position == logicalPosition
							&& ReferenceEquals(handler.VirtualView.CurrentItem, selectedItem)));
				},
				timeout: 3000);

			var physicalPosition = GetCenteredPhysicalPosition(handler, scrollViewer, logicalPosition);
			if (isReady)
				return physicalPosition;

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
			var first = Math.Max(0, itemsPanel?.FirstVisibleIndex ?? 0);
			var last = Math.Min(handler.PlatformView.Items.Count - 1, itemsPanel?.LastVisibleIndex ?? -1);
			var containers = Enumerable.Range(first, Math.Max(0, Math.Min(16, last - first + 1)))
				.Select(index =>
				{
					if (handler.PlatformView.ContainerFromIndex(index) is not WFrameworkElement container)
						return $"{index}:unrealized";

					return $"{index}:length={GetItemLength(container, orientation)},center={GetCenteredOffset(handler, scrollViewer, index, orientation)}";
				});

			return $"Items={handler.PlatformView.Items.Count},Source={handler.VirtualView.ItemsSource?.Cast<object>().Count() ?? 0}," +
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

	}
}
