using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Android.Widget;
using Microsoft.Maui.DeviceTests.Stubs;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using Xunit;
using AView = Android.Views.View;

namespace Microsoft.Maui.DeviceTests.Handlers.Layout
{
	public partial class LayoutHandlerTests
	{
		[Fact]
		public async Task NativeMeasureWithoutCrossPlatformLayoutHonorsAtMostSpec()
		{
			await InvokeOnMainThreadAsync(() =>
			{
				using var layout = new LayoutViewGroup(MauiContext.Context);
				layout.SetMinimumWidth(30);
				layout.SetMinimumHeight(40);
				layout.Measure(
					AView.MeasureSpec.MakeMeasureSpec(200, global::Android.Views.MeasureSpecMode.AtMost),
					AView.MeasureSpec.MakeMeasureSpec(300, global::Android.Views.MeasureSpecMode.AtMost));

				Assert.Equal(200, layout.MeasuredWidth);
				Assert.Equal(300, layout.MeasuredHeight);
			});
		}

		[Fact]
		public async Task NativeLayoutWithoutCrossPlatformLayoutDoesNotApplyClipping()
		{
			await InvokeOnMainThreadAsync(() =>
			{
				using var layout = new LayoutViewGroup(MauiContext.Context) { ClipsToBounds = true };
				layout.Layout(0, 0, 200, 300);

				Assert.Null(layout.ClipBounds);
			});
		}

		double GetNativeChildCount(IElementHandler layoutHandler)
		{
			return GetNativeChildCount(layoutHandler.PlatformView as LayoutViewGroup);
		}

		double GetNativeChildCount(object platformView)
		{
			return (platformView as LayoutViewGroup).ChildCount;
		}

		IReadOnlyList<AView> GetNativeChildren(LayoutHandler layoutHandler)
		{
			var views = new List<AView>();

			for (int i = 0; i < layoutHandler.PlatformView.ChildCount; i++)
			{
				views.Add(layoutHandler.PlatformView.GetChildAt(i));
			}

			return views;
		}

		LayoutViewGroup GetNativeLayout(LayoutHandler layoutHandler)
		{
			return layoutHandler.PlatformView;
		}

		string GetNativeText(AView view)
		{
			return (view as TextView).Text;
		}

		async Task AssertZIndexOrder(IReadOnlyList<AView> children)
		{
			// Lots of ways we could compare the two lists, but dumping them both to comma-separated strings
			// makes it easy to give the test useful output

			string expected = await InvokeOnMainThreadAsync(() =>
			{
				return children.OrderBy(platformView => GetNativeText(platformView))
					.Aggregate("", (str, platformView) => str + (str.Length > 0 ? ", " : "") + GetNativeText(platformView));
			});

			string actual = await InvokeOnMainThreadAsync(() =>
			{
				return children.Aggregate("", (str, platformView) => str + (str.Length > 0 ? ", " : "") + GetNativeText(platformView));
			});

			Assert.Equal(expected, actual);
		}
	}
}
