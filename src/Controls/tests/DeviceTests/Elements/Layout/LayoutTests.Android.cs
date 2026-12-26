using System.Threading.Tasks;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform;
using Xunit;
using AView = Android.Views.View;
using MeasureSpecMode = Android.Views.MeasureSpecMode;

namespace Microsoft.Maui.DeviceTests
{
	public partial class LayoutTests
	{
		[Fact]
		public Task GrowingNestedFlexLayoutUpdatesNativeLabelWithoutChangingBounds()
		{
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				handlers.AddHandler<Layout, LayoutHandler>();
				handlers.AddHandler<Label, LabelHandler>();
			}));

			return InvokeOnMainThreadAsync(() =>
			{
				var label = new Label { Text = "A" };
				var nested = new FlexLayout { label };
				FlexLayout.SetGrow(nested, 1);
				var parent = new FlexLayout { nested };
				var root = new Grid { parent };
				var platformRoot = CreateHandler<LayoutHandler>(root).PlatformView;
				var platformNested = nested.ToPlatform(MauiContext);
				var platformLabel = label.ToPlatform(MauiContext);
				int width = (int)platformRoot.Context.ToPixels(240);
				int height = (int)platformRoot.Context.ToPixels(80);

				void LayoutRoot()
				{
					platformRoot.Measure(
						AView.MeasureSpec.MakeMeasureSpec(width, MeasureSpecMode.Exactly),
						AView.MeasureSpec.MakeMeasureSpec(height, MeasureSpecMode.Exactly));
					platformRoot.Layout(0, 0, width, height);
				}

				LayoutRoot();
				var originalBounds = (platformNested.Left, platformNested.Top, platformNested.Right, platformNested.Bottom);
				var originalLabelWidth = platformLabel.Width;
				Assert.InRange(platformNested.Width, width - 1, width + 1);
				Assert.True(originalLabelWidth > 0);

				label.Text = "A much longer label";
				LayoutRoot();

				Assert.Equal(originalBounds, (platformNested.Left, platformNested.Top, platformNested.Right, platformNested.Bottom));
				Assert.True(platformLabel.Width > originalLabelWidth,
					$"Expected the native label to grow from {originalLabelWidth}px, but was {platformLabel.Width}px.");
			});
		}

		void ValidateInputTransparentOnPlatformView(IView view)
		{
			var handler = view.ToHandler(MauiContext);
			if (handler.PlatformView is LayoutViewGroup lvg)
			{
				Assert.Equal(view.InputTransparent, lvg.InputTransparent);
				if (handler.ContainerView is WrapperView wv)
					Assert.False(wv.InputTransparent);

				return;
			}

			if (view.InputTransparent)
			{
				Assert.True(view.ToPlatform(MauiContext) is WrapperView wv && wv.InputTransparent);
			}
			else
			{
				Assert.True(view.ToPlatform(MauiContext) is not WrapperView wv || !wv.InputTransparent);
			}
		}
	}
}
