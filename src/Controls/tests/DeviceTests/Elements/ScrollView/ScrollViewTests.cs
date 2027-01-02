using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Text;
using System.Threading.Channels;
using System.Threading.Tasks;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform;
using Xunit;

namespace Microsoft.Maui.DeviceTests
{
	[Category(TestCategory.ScrollView)]
	public partial class ScrollViewTests : ControlsHandlerTestBase
	{
		[Theory]
		[InlineData(ScrollOrientation.Vertical)]
		[InlineData(ScrollOrientation.Both)]
		public async Task TestContentSizeChangedHorizontal(ScrollOrientation orientation)
		{
			var handler = await SetUpScrollView(orientation);
			var scroll = handler.VirtualView as ScrollView;
			var changed = WatchContentSizeChanged(scroll);

			await AttachAndRun(scroll, async (handler) =>
			{
				var expectedSize = new Size(100, 100);
				await AssertContentSize(() => scroll.ContentSize, expectedSize);

				scroll.Content.WidthRequest = 200;
				await AssertContentSizeChanged(changed);

				expectedSize = new Size(200, 100);
				await AssertContentSize(() => scroll.ContentSize, expectedSize);
			});
		}

		[Theory]
		[InlineData(ScrollOrientation.Vertical)]
		[InlineData(ScrollOrientation.Both)]
		public async Task TestContentSizeChangedVertical(ScrollOrientation orientation)
		{
			var handler = await SetUpScrollView(orientation);
			var scroll = handler.VirtualView as ScrollView;
			var changed = WatchContentSizeChanged(scroll);

			await AttachAndRun(scroll, async (handler) =>
			{
				var expectedSize = new Size(100, 100);
				await AssertContentSize(() => scroll.ContentSize, expectedSize);

				scroll.Content.HeightRequest = 200;
				await AssertContentSizeChanged(changed);

				expectedSize = new Size(100, 200);
				await AssertContentSize(() => scroll.ContentSize, expectedSize);
			});
		}

		[Fact]
		public async Task TestContentHorizontalOptionsChanged()
		{
			var label = new Label
			{
				BackgroundColor = Colors.LightBlue,
				HorizontalOptions = LayoutOptions.Start,
				Text = "Hello",
				WidthRequest = 50,
			};

			var scrollView = new ScrollView
			{
				BackgroundColor = Colors.DarkBlue,
				Content = label,
				WidthRequest = 300,
				HeightRequest = 200,
			};

			SetupBuilder();

			await AttachAndRun(scrollView, async (handler) =>
			{
				// Without this delay, the UI didn't render and the bug didn't repro
				await Task.Delay(100);

				await WaitAssert(() => CloseEnough(scrollView.Content.Frame.Left, 0.0));
				scrollView.Content.HorizontalOptions = LayoutOptions.End;
				await WaitAssert(() => CloseEnough(scrollView.Content.Frame.Right, 300.0));
			});
		}

		[Theory]
		[InlineData(ScrollOrientation.Vertical, 100, 300, 0, 100)]
		[InlineData(ScrollOrientation.Horizontal, 0, 100, 100, 300)]
		[InlineData(ScrollOrientation.Both, 100, 300, 100, 300)]
		public async Task TestScrollContentMargin(ScrollOrientation orientation, int verticalMargin,
			int expectedHeight, int horizontalMargin, int expectedWidth)
		{
			var handler = await SetUpScrollView(orientation, verticalMargin: verticalMargin, horizontalMargin: horizontalMargin);
			var scroll = handler.VirtualView as ScrollView;


			await AttachAndRun(scroll, async (handler) =>
			{
				var expectedSize = new Size(expectedWidth, expectedHeight);
				await AssertContentSize(() => scroll.ContentSize, expectedSize);
			});
		}

		// NOTE: this test is slightly different than MemoryTests.HandlerDoesNotLeak
		// It calls CreateHandlerAndAddToWindow(), a valid test case.
		[Fact(DisplayName = "ScrollView Does Not Leak")]
		public async Task DoesNotLeak()
		{
			SetupBuilder();

			WeakReference viewReference = null;
			WeakReference handlerReference = null;
			WeakReference platformReference = null;

			var view = new Microsoft.Maui.Controls.ScrollView();
			var page = new ContentPage { Content = view };
			await CreateHandlerAndAddToWindow(page, () =>
			{
				viewReference = new(view);
				handlerReference = new(view.Handler);
				platformReference = new(view.Handler.PlatformView);
				page.Content = null;
			});

			// The async state machine keeps all hoisted locals alive across await points.
			// Null out view/page so the GC can collect them before WaitForGC checks the WeakReferences.
			view = null;
			page = null;

			await AssertionExtensions.WaitForGC(viewReference, handlerReference, platformReference);
		}

#if !WINDOWS
		[Fact]
		public async Task RecreatedHandlerUpdatesOffsetsWithoutRaisingScrolled()
		{
			var scrollView = new ScrollView
			{
				Content = new Label { HeightRequest = 1000 },
				HeightRequest = 200
			};
			var layout = new Grid { Children = { scrollView } };
			var scrolledCount = 0;
			void OnScrolled(object sender, ScrolledEventArgs e) => scrolledCount++;
			scrollView.Scrolled += OnScrolled;

			SetupBuilder();

			await CreateHandlerAndAddToWindow(layout, async () =>
			{
				await scrollView.ScrollToAsync(0, 300, false);
				await WaitAssert(() => scrollView.ScrollY > 0, timeout: 5000);

				var oldPlatformView = scrollView.Handler.PlatformView;
				scrolledCount = 0;

				layout.Children.Remove(scrollView);
				scrollView.DisconnectHandlers();
				layout.Children.Add(scrollView);

				await WaitForScrollViewOffsetsAsync(scrollView, oldPlatformView);

				Assert.Equal(0, scrolledCount);
			});
		}

#if !WINDOWS
		[Fact]
		public async Task RecreatedHandlerUpdatesBothOffsetsWithoutRaisingScrolled()
		{
			var scrollView = new ScrollView
			{
				Orientation = ScrollOrientation.Both,
				Content = new Label { WidthRequest = 1500, HeightRequest = 1500 },
				WidthRequest = 200,
				HeightRequest = 200
			};
			var layout = new Grid { Children = { scrollView } };
			var scrolledCount = 0;
			void OnScrolled(object sender, ScrolledEventArgs e) => scrolledCount++;
			scrollView.Scrolled += OnScrolled;

			SetupBuilder();

			await CreateHandlerAndAddToWindow(layout, async () =>
			{
				await scrollView.ScrollToAsync(300, 300, animated: false);
				await WaitForScrollViewOffsetsAsync(scrollView, requireBothOffsets: true);

				var oldPlatformView = scrollView.Handler.PlatformView;
				scrolledCount = 0;

				layout.Children.Remove(scrollView);
				scrollView.DisconnectHandlers();
				layout.Children.Add(scrollView);

				await WaitForScrollViewOffsetsAsync(scrollView, oldPlatformView, requireBothOffsets: false);

				Assert.Equal(0, scrolledCount);
			});
		}
#endif

		async Task WaitForScrollViewOffsetsAsync(
			ScrollView scrollView,
			object oldPlatformView = null,
			bool requireBothOffsets = false)
		{
			var deadline = DateTime.UtcNow.AddSeconds(5);
			while (DateTime.UtcNow < deadline)
			{
				var synchronized = await InvokeOnMainThreadAsync(() =>
					scrollView.Handler?.PlatformView is { } platformView &&
					(oldPlatformView is null || !ReferenceEquals(oldPlatformView, platformView)) &&
					HasNativeLayout(scrollView) &&
					Math.Abs(scrollView.ScrollY - GetNativeVerticalOffset(scrollView)) < 1 &&
					Math.Abs(scrollView.ScrollX - GetNativeHorizontalOffset(scrollView)) < 1 &&
					(!requireBothOffsets ||
						(scrollView.ScrollX > 0 &&
						scrollView.ScrollY > 0 &&
						GetNativeHorizontalOffset(scrollView) > 0 &&
						GetNativeVerticalOffset(scrollView) > 0)));

				if (synchronized)
				{
					return;
				}

				await Task.Delay(100);
			}

			Assert.Fail("The ScrollView did not lay out with matching virtual and native offsets.");
		}

#if ANDROID
		static bool HasNativeLayout(ScrollView scrollView) =>
			scrollView.Handler?.PlatformView is MauiScrollView platformView &&
			platformView.Width > 0 &&
			platformView.Height > 0;

		static double GetNativeHorizontalOffset(ScrollView scrollView) =>
			scrollView.Handler?.PlatformView is MauiScrollView { Context: { } context } platformView
				? context.FromPixels(platformView.HorizontalScrollOffset)
				: double.NaN;

		static double GetNativeVerticalOffset(ScrollView scrollView) =>
			scrollView.Handler?.PlatformView is MauiScrollView { Context: { } context } platformView
				? context.FromPixels(platformView.ScrollY)
				: double.NaN;
#elif IOS || MACCATALYST
		static bool HasNativeLayout(ScrollView scrollView) =>
			scrollView.Handler?.PlatformView is MauiScrollView platformView &&
			platformView.Bounds.Width > 0 &&
			platformView.Bounds.Height > 0;

		static double GetNativeHorizontalOffset(ScrollView scrollView) =>
			scrollView.Handler?.PlatformView is MauiScrollView platformView
				? platformView.ContentOffset.X + platformView.AdjustedContentInset.Left
				: double.NaN;

		static double GetNativeVerticalOffset(ScrollView scrollView) =>
			scrollView.Handler?.PlatformView is MauiScrollView platformView
				? platformView.ContentOffset.Y + platformView.AdjustedContentInset.Top
				: double.NaN;
#endif
#endif

		[Fact(DisplayName = "ScrollView inside layouts do not grow")]
		public async Task DoesNotGrow()
		{
			var screenWidthConstraint = 600;
			var screenHeightConstraint = 600;

			var label = new Label() { Text = "Text inside a ScrollView" };
			var scrollView = new ScrollView() { MaximumHeightRequest = 500, Content = label };
			var parentLayout = new VerticalStackLayout { scrollView };
			parentLayout.BackgroundColor = Colors.Blue;

			SetupBuilder();

			await CreateHandlerAndAddToWindow(parentLayout, () =>
			{
				var size = (parentLayout as IView).Measure(screenWidthConstraint, screenHeightConstraint);
				var rect = new Rect(0, 0, size.Width, size.Height);
				(parentLayout as IView).Arrange(rect); // Manual layout to prevent device test flakiness on Windows
			});

			Assert.True(parentLayout.Height > 0, "Parent layout should have non-zero height!");
			Assert.True(parentLayout.Height < 500, "ScrollView should not make parent layout grow!");
		}

		[Fact(DisplayName = "ScrollView's viewport fills available space if set to fill"
#if MACCATALYST || IOS
			, Skip = "See: https://github.com/dotnet/maui/issues/17700. If the issue is solved, re-enable the tests"
#endif
		)]
		public async Task ShouldGrow()
		{
			var screenWidthConstraint = 600;
			var screenHeightConstraint = 600;

			var label = new Label() { Text = "Text inside a ScrollView" };
			var childLayout = new VerticalStackLayout { SafeAreaEdges = SafeAreaEdges.None, Children = { label } };
			var scrollView = new ScrollView() { SafeAreaEdges = SafeAreaEdges.None, VerticalOptions = LayoutOptions.Fill, Content = childLayout };
			var parentLayout = new Grid { SafeAreaEdges = SafeAreaEdges.None, Children = { scrollView } };

			var expectedHeight = 100;
			parentLayout.HeightRequest = expectedHeight;

			SetupBuilder();

			await CreateHandlerAndAddToWindow(parentLayout, () =>
			{
				var size = (parentLayout as IView).Measure(screenWidthConstraint, screenHeightConstraint);
				var rect = new Rect(0, 0, size.Width, size.Height);
				(parentLayout as IView).Arrange(rect); // Manual layout to prevent device test flakiness on Windows
			});

			// Android is usually off by one or two px. Hence the tolerance
			Assert.Equal(scrollView.Height, childLayout.Height, 2.0);
			Assert.Equal(parentLayout.Height, scrollView.Height, 2.0);
			Assert.Equal(expectedHeight, parentLayout.Height, 2.0);
		}

#if ANDROID
		[Theory]
		[InlineData(80, 140, false, false, true)]
		[InlineData(340, 300, true, false, true)]
		[InlineData(80, 80, false, false, false)]
		[InlineData(80, 300, false, true, true)]
		[InlineData(80, 300, false, true, false)]
		public async Task BottomAlignedGridSizesScrollViewport(
			int contentHeight, int expectedPopupHeight, bool canScroll, bool reserveMinimumHeight, bool includeHeaderAndFooter)
		{
			const int availableWidth = 200;
			const int availableHeight = 300;
			const int headerFooterHeight = 30;

			var header = new Label { Text = "Header", HeightRequest = headerFooterHeight };
			var footer = new Label { Text = "Footer", HeightRequest = headerFooterHeight };
			var scrollView = new ScrollView
			{
				SafeAreaEdges = SafeAreaEdges.None,
				Content = new Label { Text = "Scroll content", HeightRequest = contentHeight }
			};
			var popup = new Grid
			{
				SafeAreaEdges = SafeAreaEdges.None,
				VerticalOptions = LayoutOptions.End,
				Children = { scrollView }
			};
			if (reserveMinimumHeight)
				popup.MinimumHeightRequest = availableHeight;

			if (includeHeaderAndFooter)
			{
				popup.RowDefinitions = new RowDefinitionCollection { new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto) };
				Grid.SetRow(scrollView, 1);
				Grid.SetRow(footer, 2);
				popup.Add(header);
				popup.Add(footer);
			}

			var parent = new Grid { SafeAreaEdges = SafeAreaEdges.None, Children = { popup } };
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				CreateHandler<LayoutHandler>(parent);
				((IView)parent).Measure(availableWidth, availableHeight);
				((IView)parent).Arrange(new Rect(0, 0, availableWidth, availableHeight));

				Assert.Equal(expectedPopupHeight, popup.Height, 2.0);
				Assert.Equal(availableHeight - expectedPopupHeight, popup.Y, 2.0);
				var inset = includeHeaderAndFooter ? headerFooterHeight : 0;
				Assert.Equal(inset, scrollView.Y, 2.0);
				Assert.Equal(expectedPopupHeight - 2 * inset, scrollView.Height, 2.0);
				if (includeHeaderAndFooter)
					Assert.Equal(expectedPopupHeight - headerFooterHeight, footer.Y, 2.0);

				var platformView = ((ScrollViewHandler)scrollView.Handler).PlatformView;
				Assert.Equal(canScroll, platformView.CanScrollVertically(1));
			});
		}

		[Fact]
		public async Task BottomAlignedGridFillsScrollContentWhenArrangedViewportExceedsDesiredHeight()
		{
			const int availableWidth = 200;
			const int popupHeight = 300;
			const int headerFooterHeight = 30;
			const int contentHeight = 80;
			const int viewportHeight = popupHeight - 2 * headerFooterHeight;

			var content = new VerticalStackLayout
			{
				SafeAreaEdges = SafeAreaEdges.None,
				VerticalOptions = LayoutOptions.Fill,
				Children = { new Label { Text = "Scroll content", HeightRequest = contentHeight } }
			};
			var scrollView = new ScrollView { SafeAreaEdges = SafeAreaEdges.None, Content = content };
			var footer = new Label { Text = "Footer", HeightRequest = headerFooterHeight };
			var popup = new Grid
			{
				SafeAreaEdges = SafeAreaEdges.None,
				VerticalOptions = LayoutOptions.End,
				HeightRequest = popupHeight,
				RowDefinitions = { new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto) },
				Children = { new Label { Text = "Header", HeightRequest = headerFooterHeight }, scrollView, footer }
			};
			Grid.SetRow(scrollView, 1);
			Grid.SetRow(footer, 2);
			var parent = new Grid { SafeAreaEdges = SafeAreaEdges.None, Children = { popup } };
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				CreateHandler<LayoutHandler>(parent);
				((IView)parent).Measure(availableWidth, popupHeight);
				Assert.Equal(contentHeight, ((IView)scrollView).DesiredSize.Height, 2.0);

				((IView)parent).Arrange(new Rect(0, 0, availableWidth, popupHeight));

				Assert.Equal(viewportHeight, scrollView.Height, 2.0);
				Assert.Equal(viewportHeight, content.Height, 2.0);
			});
		}

		[Theory]
		[InlineData(ScrollOrientation.Horizontal)]
		[InlineData(ScrollOrientation.Both)]
		public async Task HorizontallyCenteredStackPreservesFillWidthForHorizontalScrollView(
			ScrollOrientation orientation)
		{
			const int availableWidth = 300;
			const int contentWidth = 80;
			const int availableHeight = 300;

			var scrollView = new ScrollView
			{
				SafeAreaEdges = SafeAreaEdges.None,
				Orientation = orientation,
				HorizontalOptions = LayoutOptions.Fill,
				Content = new Label { Text = "Scroll content", WidthRequest = contentWidth }
			};
			var centeredStack = new VerticalStackLayout
			{
				SafeAreaEdges = SafeAreaEdges.None,
				HorizontalOptions = LayoutOptions.Center,
				Children = { scrollView }
			};
			var parent = new Grid
			{
				SafeAreaEdges = SafeAreaEdges.None,
				Children = { centeredStack }
			};
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				CreateHandler<LayoutHandler>(parent);
				((IView)parent).Measure(availableWidth, availableHeight);
				((IView)parent).Arrange(new Rect(0, 0, availableWidth, availableHeight));

				Assert.Equal(availableWidth, centeredStack.Width, 2.0);
				Assert.Equal(availableWidth, scrollView.Width, 2.0);
				Assert.Equal(0, centeredStack.X, 2.0);
				Assert.Equal(0, scrollView.X, 2.0);
			});
		}
#endif

		void SetupBuilder()
		{
			EnsureHandlerCreated(builder =>
			{
				builder.ConfigureMauiHandlers(handlers =>
				{
					handlers.AddHandler<Label, LabelHandler>();
					handlers.AddHandler<IScrollView, ScrollViewHandler>();
					handlers.AddHandler<Grid, LayoutHandler>();
					handlers.AddHandler<VerticalStackLayout, LayoutHandler>();
				});
			});
		}

		static async Task AssertContentSizeChanged(Task<bool> changed)
		{
			await WaitAssert(() => changed.IsCompleted && changed.Result, timeout: 5000, message: "PropertyChanged event with PropertyName 'ContentSize' did not fire").ConfigureAwait(false);
		}

		static async Task AssertContentSize(Func<Size> actual, Size expected)
		{
			await WaitAssert(() => CloseEnough(actual(), expected), timeout: 5000, message: $"ContentSize was {actual()}, expected {expected}");
		}

		static bool CloseEnough(double a, double b, double tolerance = 0.2)
		{
			return System.Math.Abs(a - b) <= tolerance;
		}

		static bool CloseEnough(Size a, Size b, double tolerance = 0.2)
		{
			return CloseEnough(a.Width, b.Width, tolerance) && CloseEnough(a.Height, b.Height, tolerance);
		}

		static Task<bool> WatchContentSizeChanged(ScrollView scrollView)
		{
			var tcs = new TaskCompletionSource<bool>();

			void handler(object sender, PropertyChangedEventArgs args)
			{
				if (args.PropertyName == "ContentSize")
				{
					scrollView.PropertyChanged -= handler;
					tcs.SetResult(true);
				}
			}

			scrollView.PropertyChanged += handler;
			return tcs.Task;
		}

		async Task<ScrollViewHandler> SetUpScrollView(ScrollOrientation orientation, int horizontalMargin = 0, int verticalMargin = 0)
		{
			var view = new Label
			{
				WidthRequest = 100,
				HeightRequest = 100,
				Text = "Hello",
				BackgroundColor = Colors.LightBlue,
				Margin = new Thickness(horizontalMargin, verticalMargin)
			};

			var scroll = new ScrollView
			{
				Orientation = orientation,
				Content = view
			};

			var labelHandler = await CreateHandlerAsync<LabelHandler>(view);
			return await CreateHandlerAsync<ScrollViewHandler>(scroll);
		}

		static async Task WaitAssert(Func<bool> predicate, int interval = 100, int timeout = 1000, string message = "")
		{
			System.Diagnostics.Stopwatch watch = new System.Diagnostics.Stopwatch();
			watch.Start();

			bool success = predicate();

			while (!success && watch.ElapsedMilliseconds < timeout)
			{
				await Task.Delay(interval).ConfigureAwait(false);
				success = predicate();
			}

			if (!success)
			{
				Assert.Fail(message);
			}
		}
	}
}
