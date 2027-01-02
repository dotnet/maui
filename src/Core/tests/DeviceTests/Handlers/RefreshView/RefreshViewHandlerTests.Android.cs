using System.Threading.Tasks;
using Android.Views;
using Android.Widget;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Platform;
using Xunit;
using AView = Android.Views.View;

namespace Microsoft.Maui.DeviceTests
{
	public partial class RefreshViewHandlerTests
	{
		[Fact]
		public Task BringingSpinnerToFrontOnlyRequestsLayoutWhenOrderChanges() =>
			InvokeOnMainThreadAsync(() =>
			{
				var context = MauiProgramDefaults.DefaultContext;
				using var content = new AView(context);
				using var refreshView = new MauiSwipeRefreshLayout(context);
				var spinner = Assert.IsAssignableFrom<ImageView>(refreshView.GetChildAt(0));
				refreshView.AddView(content);
				Assert.Same(content, refreshView.GetChildAt(refreshView.ChildCount - 1));

				const int size = 200;
				var spec = AView.MeasureSpec.MakeMeasureSpec(size, MeasureSpecMode.Exactly);
				refreshView.Measure(spec, spec);
				refreshView.Layout(0, 0, size, size);
				Assert.False(refreshView.IsLayoutRequested);

				spinner.BringToFront();
				Assert.Same(spinner, refreshView.GetChildAt(refreshView.ChildCount - 1));
				Assert.True(refreshView.IsLayoutRequested);

				refreshView.Measure(spec, spec);
				refreshView.Layout(0, 0, size, size);
				Assert.False(refreshView.IsLayoutRequested);

				for (int i = 0; i < 3; i++)
				{
					spinner.BringToFront();
					Assert.False(refreshView.IsLayoutRequested);
				}
			});

		MauiSwipeRefreshLayout GetNativeRefreshView(RefreshViewHandler RefreshViewHandler) =>
			(MauiSwipeRefreshLayout)RefreshViewHandler.PlatformView;

		bool GetPlatformIsRefreshing(RefreshViewHandler RefreshViewHandler) =>
			GetNativeRefreshView(RefreshViewHandler).Refreshing;
	}
}