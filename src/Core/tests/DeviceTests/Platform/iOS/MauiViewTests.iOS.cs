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
		[InlineData(false, false, 0)]
		// InvalidateMeasure already requests a layout pass, so the remeasure must not add another one.
		[InlineData(true, false, 0)]
		// A layout pass after the invalidation arranged children without a valid measure; only then
		// must the remeasure request another pass, because an unchanged frame won't trigger one.
		[InlineData(true, true, 1)]
		public Task SizeThatFitsRequestsLayoutOnRemeasureOnlyAfterArrangeWithoutMeasure(bool invalidate, bool layoutBeforeRemeasure, int expectedRequests) =>
			InvokeOnMainThreadAsync(() =>
			{
				var initialConstraints = new CGSize(100, 100);
				var parentLayout = new LayoutStub();
				using var parent = new LayoutRequestTrackingView
				{
					Frame = new CGRect(CGPoint.Empty, initialConstraints),
					CrossPlatformLayout = parentLayout
				};
				var layout = new LayoutStub();
				using var view = new LayoutRequestTrackingView
				{
					Frame = new CGRect(CGPoint.Empty, initialConstraints),
					CrossPlatformLayout = layout
				};
				parent.AddSubview(view);

				Assert.Equal(initialConstraints, view.SizeThatFits(initialConstraints));
				view.SetNeedsLayout();
				view.LayoutIfNeeded();
				Assert.True(layout.WasArranged, "The initial layout did not run.");

				if (invalidate)
				{
					var requestsBeforeInvalidation = view.LayoutRequests;
					((IPlatformMeasureInvalidationController)view).InvalidateMeasure(isPropagating: false);
					Assert.Equal(requestsBeforeInvalidation + 1, view.LayoutRequests);
				}

				if (layoutBeforeRemeasure)
				{
					var arrangesBefore = layout.ArrangeCalls;
					view.LayoutIfNeeded();
					Assert.Equal(arrangesBefore + 1, layout.ArrangeCalls);
				}

				var constraints = new CGSize(200, 150);
				var previousMeasures = layout.MeasureCalls;
				var previousRequests = view.LayoutRequests;
				Assert.Equal(constraints, view.SizeThatFits(constraints));
				Assert.Equal(previousMeasures + 1, layout.MeasureCalls);
				Assert.Equal(previousRequests + expectedRequests, view.LayoutRequests);

				GC.KeepAlive(layout); // MauiView holds the layout weakly.
				GC.KeepAlive(parentLayout);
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
			public int ArrangeCalls { get; private set; }
			public bool WasArranged => ArrangeCalls > 0;

			public Size CrossPlatformMeasure(double widthConstraint, double heightConstraint)
			{
				MeasureCalls++;
				return new Size(widthConstraint, heightConstraint);
			}

			public Size CrossPlatformArrange(Rect bounds)
			{
				ArrangeCalls++;
				return bounds.Size;
			}
		}
	}
}
