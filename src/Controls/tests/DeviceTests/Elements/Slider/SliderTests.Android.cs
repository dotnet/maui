using System.Threading.Tasks;
using Android.OS;
using Android.Views;
using Android.Widget;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Platform;
using Xunit;
using AView = Android.Views.View;
using Slider = Microsoft.Maui.Controls.Slider;

namespace Microsoft.Maui.DeviceTests
{
	public partial class SliderTests
	{
		[Theory]
		[InlineData(4096d)]
		[InlineData(4096.0001d)]
		public Task MaterialSliderKeepsRequestedValueWhenTouchingCollapsedRange(double collapsedMaximum) =>
			InvokeOnMainThreadAsync(() =>
			{
				var slider = new Slider(4096, 5000, 4500);
				var context = MauiMaterialContextThemeWrapper.Create(MauiContext.Context, true);
				var handler = CreateHandler<SliderHandler2>(slider, new MauiContext(MauiContext.Services, context));
				var native = handler.PlatformView;
				using var parent = new FrameLayout(context);
				parent.AddView(native);
				try
				{
					slider.Maximum = collapsedMaximum;
					Assert.Equal(collapsedMaximum, slider.Value);
					Assert.Equal(4096f, native.Value);
					Assert.True(native.ValueTo > native.ValueFrom);

					const int width = 400;
					native.LayoutDirection = LayoutDirection.Ltr;
					native.Measure(
						AView.MeasureSpec.MakeMeasureSpec(width, MeasureSpecMode.Exactly),
						AView.MeasureSpec.MakeMeasureSpec(0, MeasureSpecMode.Unspecified));
					native.Layout(0, 0, width, native.MeasuredHeight);

					TapUpperEnd();
					Assert.Equal(native.ValueTo, native.Value);

					slider.Maximum = 5000;
					Assert.Equal(4500d, slider.Value);
					Assert.Equal(4500f, native.Value);

					TapUpperEnd();
					Assert.Equal(5000d, slider.Value);

					void TapUpperEnd()
					{
						var downTime = SystemClock.UptimeMillis();
						var y = native.Height / 2f;
						using var down = MotionEvent.Obtain(downTime, downTime, MotionEventActions.Down, width - 1, y, 0);
						using var up = MotionEvent.Obtain(downTime, downTime + 16, MotionEventActions.Up, width - 1, y, 0);
						Assert.True(native.DispatchTouchEvent(down));
						Assert.True(native.DispatchTouchEvent(up));
					}
				}
				finally
				{
					parent.RemoveView(native);
					((IElementHandler)handler).DisconnectHandler();
				}
			});
	}
}
