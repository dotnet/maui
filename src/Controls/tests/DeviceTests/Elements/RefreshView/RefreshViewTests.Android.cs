using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Android.Content;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Hosting;
using Xunit;
using AView = Android.Views.View;
using MeasureSpecMode = Android.Views.MeasureSpecMode;

namespace Microsoft.Maui.DeviceTests
{
	public partial class RefreshViewTests
	{
		[Fact(DisplayName = "Content with a Margin is measured and laid out at one width")]
		public async Task ContentWithMarginIsMeasuredAndLaidOutAtOneWidth()
		{
			EnsureHandlerCreated(builder =>
			{
				builder.ConfigureMauiHandlers(handlers =>
				{
					handlers.AddHandler<RefreshView, RefreshViewHandler>();
					handlers.AddHandler<WidthRecorder, WidthRecorderHandler>();
				});
			});

			var content = new WidthRecorder { Margin = new Thickness(20, 0) };
			var refreshView = new RefreshView { Content = content, WidthRequest = 300, HeightRequest = 300 };

			await AttachAndRun(refreshView, (handler) =>
			{
				var platformRefreshView = (AView)handler.PlatformView;
				var platformContent = (WidthRecordingView)content.Handler.PlatformView;

				// Run one measure and layout pass of the RefreshView at its current size.
				platformContent.Widths.Clear();
				platformContent.ForceLayout();
				platformRefreshView.ForceLayout();
				platformRefreshView.Measure(
					AView.MeasureSpec.MakeMeasureSpec(platformRefreshView.Width, MeasureSpecMode.Exactly),
					AView.MeasureSpec.MakeMeasureSpec(platformRefreshView.Height, MeasureSpecMode.Exactly));
				platformRefreshView.Layout(platformRefreshView.Left, platformRefreshView.Top, platformRefreshView.Right, platformRefreshView.Bottom);

				Assert.Equal(new[] { platformContent.Width }, platformContent.Widths.Distinct());
			});
		}

		class WidthRecorder : View
		{
		}

		class WidthRecorderHandler : ViewHandler<WidthRecorder, WidthRecordingView>
		{
			public WidthRecorderHandler() : base(ViewMapper)
			{
			}

			protected override WidthRecordingView CreatePlatformView() => new(Context);
		}

		// Records every width the content's platform view is measured and laid out at.
		class WidthRecordingView : AView
		{
			public WidthRecordingView(Context context) : base(context)
			{
			}

			public List<int> Widths { get; } = new();

			protected override void OnMeasure(int widthMeasureSpec, int heightMeasureSpec)
			{
				Widths.Add(MeasureSpec.GetSize(widthMeasureSpec));
				base.OnMeasure(widthMeasureSpec, heightMeasureSpec);
			}

			protected override void OnLayout(bool changed, int left, int top, int right, int bottom)
			{
				Widths.Add(right - left);
				base.OnLayout(changed, left, top, right, bottom);
			}
		}
	}
}
