using System.Threading.Tasks;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Platform;
using UIKit;
using Xunit;
using static Microsoft.Maui.DeviceTests.AssertHelpers;

namespace Microsoft.Maui.DeviceTests
{
	public partial class RefreshViewTests
	{
		[Theory(DisplayName = "Changing Content to another scroll view keeps pull-to-refresh working")]
		[InlineData(false)]
		[InlineData(true)]
		public async Task ChangingContentToAnotherScrollViewMovesRefreshControl(bool withIndicator)
		{
			SetupIndicatorBuilder();

			await InvokeOnMainThreadAsync(async () =>
			{
				var refreshView = CreateRefreshView(withIndicator);
				refreshView.RefreshColor = Colors.Red;
				var layout = new Grid { refreshView };

				await AttachAndRun<LayoutHandler>(layout, async _ =>
				{
					var platformView = (MauiRefreshView)refreshView.Handler.PlatformView;
					var firstScrollView = (UIScrollView)refreshView.Content.Handler.PlatformView;
					await AssertEventually(() => platformView.RefreshControl.Superview == firstScrollView);
					var firstControl = platformView.RefreshControl;
					var expectedTint = firstControl.TintColor;

					var secondContent = new ScrollView { Content = new VerticalStackLayout { new Label { Text = "Second" } } };
					refreshView.Content = secondContent;
					var secondScrollView = (UIScrollView)secondContent.Handler.PlatformView;
					await AssertEventually(() => platformView.RefreshControl.Superview == secondScrollView, message: "The refresh control was not attached to the new scroll view");

					var secondControl = platformView.RefreshControl;
					Assert.NotSame(firstControl, secondControl);
					Assert.Null(firstControl.Superview);
					Assert.NotSame(firstControl, firstScrollView.RefreshControl);
					Assert.Same(secondControl, secondScrollView.RefreshControl);
					Assert.Equal(expectedTint, secondControl.TintColor);
					Assert.True(secondControl.Enabled);

					if (withIndicator)
						Assert.Same(secondControl, platformView.IndicatorHost?.Superview);

					firstControl.SendActionForControlEvents(UIControlEvent.ValueChanged);
					Assert.False(refreshView.IsRefreshing);

					secondControl.SendActionForControlEvents(UIControlEvent.ValueChanged);
					Assert.True(refreshView.IsRefreshing);

					refreshView.IsRefreshing = false;
				});
			});
		}

		[Fact(DisplayName = "Changing Content while refresh is disabled attaches to the new scroll view on re-enable")]
		public async Task ChangingContentWhileDisabledAttachesToNewScrollView()
		{
			SetupIndicatorBuilder();

			await InvokeOnMainThreadAsync(async () =>
			{
				var refreshView = CreateRefreshView(false);
				var layout = new Grid { refreshView };

				await AttachAndRun<LayoutHandler>(layout, async _ =>
				{
					var platformView = (MauiRefreshView)refreshView.Handler.PlatformView;
					var firstScrollView = (UIScrollView)refreshView.Content.Handler.PlatformView;
					await AssertEventually(() => platformView.RefreshControl.Superview == firstScrollView);

					refreshView.IsRefreshEnabled = false;
					Assert.Null(platformView.RefreshControl.Superview);
					Assert.Null(firstScrollView.RefreshControl);

					var secondContent = new ScrollView { Content = new VerticalStackLayout { new Label { Text = "Second" } } };
					refreshView.Content = secondContent;
					var secondScrollView = (UIScrollView)secondContent.Handler.PlatformView;

					refreshView.IsRefreshEnabled = true;
					await AssertEventually(() => platformView.RefreshControl.Superview == secondScrollView, message: "The refresh control was not attached to the new scroll view");
					Assert.Same(platformView.RefreshControl, secondScrollView.RefreshControl);
					Assert.Null(firstScrollView.RefreshControl);

					platformView.RefreshControl.SendActionForControlEvents(UIControlEvent.ValueChanged);
					Assert.True(refreshView.IsRefreshing);
					refreshView.IsRefreshing = false;
				});
			});
		}

		[Fact(DisplayName = "Changing Content while refresh is disabled keeps refresh controls RefreshView does not own")]
		public async Task ChangingContentWhileDisabledKeepsForeignRefreshControl()
		{
			SetupIndicatorBuilder();

			await InvokeOnMainThreadAsync(async () =>
			{
				var refreshView = CreateRefreshView(false);
				var layout = new Grid { refreshView };

				await AttachAndRun<LayoutHandler>(layout, async _ =>
				{
					var platformView = (MauiRefreshView)refreshView.Handler.PlatformView;
					var firstScrollView = (UIScrollView)refreshView.Content.Handler.PlatformView;
					await AssertEventually(() => platformView.RefreshControl.Superview == firstScrollView);

					refreshView.IsRefreshEnabled = false;

					var secondContent = new ScrollView { Content = new VerticalStackLayout { new Label { Text = "Second" } } };
					refreshView.Content = secondContent;
					var secondScrollView = (UIScrollView)secondContent.Handler.PlatformView;
					var foreignControl = new UIRefreshControl();
					secondScrollView.RefreshControl = foreignControl;

					refreshView.Content = new ScrollView { Content = new VerticalStackLayout { new Label { Text = "Third" } } };

					Assert.Same(foreignControl, secondScrollView.RefreshControl);
				});
			});
		}
	}
}
