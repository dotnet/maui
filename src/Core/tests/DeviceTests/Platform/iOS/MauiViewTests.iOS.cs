using System;
using System.Threading.Tasks;
using CoreGraphics;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform;
using Xunit;

namespace Microsoft.Maui.DeviceTests
{
	[Category(TestCategory.View)]
	public class MauiViewTests : TestBase
	{
		[Theory]
		[InlineData(false, 0)]
		[InlineData(true, 1)]
		public Task SizeThatFitsRequestsLayoutOnRemeasureOnlyAfterInvalidation(bool invalidate, int expectedRequests) =>
			InvokeOnMainThreadAsync(() =>
			{
				var initialConstraints = new CGSize(100, 100);
				var layout = new LayoutStub();
				using var view = new LayoutRequestTrackingView
				{
					Frame = new CGRect(CGPoint.Empty, initialConstraints),
					CrossPlatformLayout = layout
				};
				Assert.Equal(initialConstraints, view.SizeThatFits(initialConstraints));
				view.SetNeedsLayout();
				view.LayoutIfNeeded();
				Assert.True(layout.WasArranged, "The initial layout did not run.");

				if (invalidate)
					((IPlatformMeasureInvalidationController)view).InvalidateMeasure(isPropagating: false);

				var constraints = new CGSize(200, 150);
				var previousMeasures = layout.MeasureCalls;
				var previousRequests = view.LayoutRequests;
				Assert.Equal(constraints, view.SizeThatFits(constraints));
				Assert.Equal(previousMeasures + 1, layout.MeasureCalls);
				Assert.Equal(previousRequests + expectedRequests, view.LayoutRequests);

				GC.KeepAlive(layout); // MauiView holds the layout weakly.
			});

		sealed class LayoutRequestTrackingView : MauiView
		{
			public int LayoutRequests { get; private set; }

			public override void SetNeedsLayout()
			{
				LayoutRequests++;
				base.SetNeedsLayout();
			}
		}

		sealed class LayoutStub : ICrossPlatformLayout
		{
			public int MeasureCalls { get; private set; }
			public bool WasArranged { get; private set; }

			public Size CrossPlatformMeasure(double widthConstraint, double heightConstraint)
			{
				MeasureCalls++;
				return new Size(widthConstraint, heightConstraint);
			}

			public Size CrossPlatformArrange(Rect bounds)
			{
				WasArranged = true;
				return bounds.Size;
			}
		}
	}
}
