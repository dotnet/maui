using System.Threading.Tasks;
using Microsoft.Maui.DeviceTests.Stubs;
using Microsoft.Maui.Graphics;
using Xunit;

namespace Microsoft.Maui.DeviceTests
{
	public partial class BorderHandlerTests
	{
		[Fact]
		public async Task BorderWithNullColorStrokeHasNoNativeStroke()
		{
			var border = new BorderStub
			{
				Shape = new RectangleShapeStub(),
				Stroke = new SolidPaint()
			};

			var handler = await CreateHandlerAsync(border);

			await InvokeOnMainThreadAsync(() =>
			{
				var borderPath = GetNativeBorder(handler).BorderPath;
				Assert.NotNull(borderPath);
				Assert.Null(borderPath.Stroke);

				borderPath.UpdateStroke(new SolidPaint(Colors.Red));
				Assert.NotNull(borderPath.Stroke);
				borderPath.UpdateStroke(new SolidPaint());
				Assert.Null(borderPath.Stroke);
			});
		}

		ContentPanel GetNativeBorder(BorderHandler borderHandler) =>
			borderHandler.PlatformView;
	}
}