using System.Threading.Tasks;
using Android.Content;
using Android.Views;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Handlers;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform;
using Xunit;
using AView = Android.Views.View;

namespace Microsoft.Maui.DeviceTests
{
	[Category(TestCategory.Gesture)]
	public class GestureListenerTests : ControlsHandlerTestBase
	{
		[Fact]
		public async Task PointerOnlyViewHandlesHoverBeforeTouchAndClearsListenerOnRemoval()
		{
			RegisterListenerTrackingHandler();

			var entered = 0;
			var pointer = new PointerGestureRecognizer();
			pointer.PointerEntered += (_, _) => entered++;
			var view = new BoxView { GestureRecognizers = { pointer } };

			await CreateHandlerAndAddToWindow<GestureListenerBoxViewHandler>(view, async handler =>
			{
				var platformView = Assert.IsType<GestureListenerShapeView>(handler.PlatformView);
				await platformView.WaitForLayoutOrNonZeroSize();

				var time = global::Android.OS.SystemClock.UptimeMillis();
				using var hover = MotionEvent.Obtain(time, time, MotionEventActions.HoverEnter, 0, 0, MetaKeyStates.None);
				hover.SetSource(InputSourceType.Mouse);
				platformView.DispatchGenericMotionEvent(hover);

				Assert.Equal(1, entered);
				Assert.NotNull(platformView.HoverListener);

				view.GestureRecognizers.Remove(pointer);
				Assert.Null(platformView.HoverListener);
			});
		}

		[Fact]
		public async Task DropOnlyViewClearsListenerOnLastRecognizerRemoval()
		{
			RegisterListenerTrackingHandler();

			var drop = new DropGestureRecognizer();
			var view = new BoxView { GestureRecognizers = { drop } };

			await CreateHandlerAndAddToWindow<GestureListenerBoxViewHandler>(view, handler =>
			{
				var platformView = Assert.IsType<GestureListenerShapeView>(handler.PlatformView);
				Assert.NotNull(platformView.DragListener);

				view.GestureRecognizers.Remove(drop);
				Assert.Null(platformView.DragListener);
			});
		}

		void RegisterListenerTrackingHandler() =>
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
				handlers.AddHandler<BoxView, GestureListenerBoxViewHandler>()));

		sealed class GestureListenerBoxViewHandler : BoxViewHandler
		{
			protected override MauiShapeView CreatePlatformView() => new GestureListenerShapeView(Context);
		}

		sealed class GestureListenerShapeView(Context context) : MauiShapeView(context)
		{
			public AView.IOnHoverListener HoverListener { get; private set; }
			public AView.IOnDragListener DragListener { get; private set; }

			public override void SetOnHoverListener(AView.IOnHoverListener listener)
			{
				base.SetOnHoverListener(listener);
				HoverListener = listener;
			}

			public override void SetOnDragListener(AView.IOnDragListener listener)
			{
				base.SetOnDragListener(listener);
				DragListener = listener;
			}
		}
	}
}
