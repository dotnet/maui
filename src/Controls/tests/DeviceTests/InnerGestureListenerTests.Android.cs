using System;
using System.Threading.Tasks;
using Android.Views;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Platform;
using Xunit;

namespace Microsoft.Maui.DeviceTests
{
	[Category(TestCategory.Gesture)]
	public class InnerGestureListenerTests : ControlsHandlerTestBase
	{
		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task LongPressAfterDisposalIsIgnored(bool dispose) => InvokeOnMainThreadAsync(() =>
		{
			var view = new BoxView();
			var longPress = new LongPressGestureRecognizer();
			var longPressed = 0;
			longPress.LongPressed += (_, _) => longPressed++;
			view.GestureRecognizers.Add(longPress);
			view.GestureRecognizers.Add(new DragGestureRecognizer { CanDrag = false });

			using var listener = new InnerGestureListener(
				new TapGestureHandler(() => view, () => Array.Empty<GestureElement>()),
				new PanGestureHandler(() => view),
				new SwipeGestureHandler(() => view),
				new DragAndDropGestureHandler(() => view, () => null),
				new PointerGestureHandler(() => view, () => null),
				new LongPressGestureHandler(() => null, () => view),
				touchSlop: 8);

			if (dispose)
				listener.Dispose();

			var time = global::Android.OS.SystemClock.UptimeMillis();
			using var motion = MotionEvent.Obtain(time, time, MotionEventActions.Down, 0, 0, MetaKeyStates.None);
			((GestureDetector.IOnGestureListener)listener).OnLongPress(motion);

			Assert.Equal(dispose ? 0 : 1, longPressed);
		});
	}
}
