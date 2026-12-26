using System;
using System.Threading.Tasks;
using Android.OS;
using Android.Views;
using AndroidX.Core.Widget;
using Microsoft.Maui.DeviceTests.Stubs;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Hosting;
using Xunit;

namespace Microsoft.Maui.DeviceTests
{
	public partial class SwipeViewHandlerTests
	{
		[Fact]
		public Task RepeatedTouchInterceptionDoesNotAllocateHitRects()
		{
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
				handlers.AddHandler<LayoutStub, LayoutHandler>()));

			return InvokeOnMainThreadAsync(() =>
			{
				var content = new LayoutStub();
				var swipeView = new SwipeViewStub
				{
					Content = content,
					PresentedContent = content,
					TopItems = new SwipeItemsStub { new SwipeItemStub() }
				};

				var native = CreateHandler(swipeView).PlatformView;
				native.Layout(0, 0, 100, 100);
				var group = Assert.IsAssignableFrom<ViewGroup>(content.Handler.PlatformView);
				group.Layout(0, 0, 100, 100);
				using var scroller = new NestedScrollView(native.Context);
				using var child = new View(native.Context);
				scroller.AddView(child);
				group.AddView(scroller);
				scroller.Layout(0, 0, 100, 100);
				child.Layout(0, 0, 100, 200);
				scroller.ScrollTo(0, 20);
				Assert.Equal(20, scroller.ScrollY);

				long time = SystemClock.UptimeMillis();
				using var down = MotionEvent.Obtain(time, time, MotionEventActions.Down, 20, 30, 0);
				using var move = MotionEvent.Obtain(time, time + 16, MotionEventActions.Move, 20, 50, 0);
				native.DispatchTouchEvent(down);
				for (int i = 0; i < 8; i++)
					Assert.False(native.OnInterceptTouchEvent(move));

				long before = GC.GetAllocatedBytesForCurrentThread();
				bool intercepted = false;
				for (int i = 0; i < 100; i++)
					intercepted |= native.OnInterceptTouchEvent(move);
				long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

				Assert.False(intercepted);
				Assert.Equal(0, allocated);
			});
		}

		[Fact(DisplayName = "RequestOpen Works Correctly")]
		public void RequestOpenWorksCorrectly()
		{
			var content = new LayoutStub
			{
				Height = 60,
				Background = new SolidPaintStub(Colors.White)
			};

			var swipeItem = new SwipeItemStub
			{
				Background = new SolidPaintStub(Colors.Red),
			};

			var swipeItems = new SwipeItemsStub
			{
				swipeItem
			};

			var swipeView = new SwipeViewStub()
			{
				LeftItems = swipeItems,
				Content = content
			};

			swipeView.RequestOpen(new SwipeViewOpenRequest(OpenSwipeItem.LeftItems, false));

			Assert.True(swipeView.IsOpen);
		}
	}
}