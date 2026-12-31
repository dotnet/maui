using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Maui.DeviceTests.Stubs;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Xunit;
using LayoutPanel = Microsoft.Maui.Platform.LayoutPanel;

namespace Microsoft.Maui.DeviceTests.Handlers.Layout
{
	public partial class LayoutHandlerTests
	{
		[Fact(DisplayName = "InputTransparent layout keeps its background after creation and Clear")]
		public async Task InputTransparentLayoutKeepsBackgroundLayer()
		{
			var child = new SliderStub();
			var layout = new LayoutStub
			{
				InputTransparent = true,
				Background = new SolidPaint(Colors.Red)
			};
			layout.Add(child);

			var handler = await CreateHandlerAsync(layout);

			await InvokeOnMainThreadAsync(() =>
			{
				var panel = handler.PlatformView;

				Assert.Null(panel.Background);
				Assert.Equal(2, panel.Children.Count);
				Assert.Same(child.Handler.PlatformView, panel.Children[0]);
				AssertRedBackgroundLayer(panel.Children[1]);

				handler.Clear();

				Assert.Single(panel.Children);
				AssertRedBackgroundLayer(panel.Children[0]);
			});

			static void AssertRedBackgroundLayer(UIElement element)
			{
				var layer = Assert.IsType<Canvas>(element);
				Assert.False(layer.IsHitTestVisible);
				var brush = Assert.IsType<SolidColorBrush>(layer.Background);
				Assert.Equal(Colors.Red.ToWindowsColor(), brush.Color);
			}
		}

		string GetNativeText(UIElement view)
		{
			return (view as TextBlock).Text;
		}

		double GetNativeChildCount(LayoutHandler layoutHandler)
		{
			return layoutHandler.PlatformView.Children.Count;
		}

		double GetNativeChildCount(object platformView)
		{
			return (platformView as LayoutPanel).Children.Count;
		}

		IReadOnlyList<UIElement> GetNativeChildren(LayoutHandler layoutHandler)
		{
			var views = new List<UIElement>();

			for (int i = 0; i < layoutHandler.PlatformView.Children.Count; i++)
			{
				views.Add(layoutHandler.PlatformView.Children[i]);
			}

			return views;
		}

		async Task AssertZIndexOrder(IReadOnlyList<UIElement> children)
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
