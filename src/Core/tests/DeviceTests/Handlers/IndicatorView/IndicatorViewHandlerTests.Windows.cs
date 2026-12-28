using System.Linq;
using System.Threading.Tasks;
using Microsoft.Maui.DeviceTests.Stubs;
using Microsoft.Maui.Graphics;
using Microsoft.UI.Xaml.Media;
using Xunit;
using WShape = Microsoft.UI.Xaml.Shapes.Shape;

namespace Microsoft.Maui.DeviceTests
{
	public partial class IndicatorViewHandlerTests
	{
		[Fact]
		public async Task PositionBeyondMaximumVisibleSelectsLastVisibleIndicator()
		{
			var indicatorView = new IndicatorViewStub
			{
				Count = 5,
				MaximumVisible = 3,
				Position = 4,
				IndicatorColor = new SolidPaint(Colors.Red),
				SelectedIndicatorColor = new SolidPaint(Colors.Blue)
			};

			var colors = await GetValueAsync(indicatorView, handler =>
				handler.PlatformView.Items
					.Cast<WShape>()
					.Select(shape => Assert.IsType<SolidColorBrush>(shape.Fill).Color)
					.ToArray());

			Assert.Equal(
				new[] { Colors.Red.ToWindowsColor(), Colors.Red.ToWindowsColor(), Colors.Blue.ToWindowsColor() },
				colors);
		}

		[Fact]
		public async Task PositionAndColorChangesUpdateIndicatorFills()
		{
			var indicatorView = new IndicatorViewStub
			{
				Count = 4,
				Position = 0,
				IndicatorColor = new SolidPaint(Colors.Red),
				SelectedIndicatorColor = new SolidPaint(Colors.Blue)
			};

			var colors = await InvokeOnMainThreadAsync(() =>
			{
				var handler = CreateHandler(indicatorView);

				global::Windows.UI.Color[] GetColors() =>
					handler.PlatformView.Items
						.Cast<WShape>()
						.Select(shape => Assert.IsType<SolidColorBrush>(shape.Fill).Color)
						.ToArray();

				indicatorView.Position = 2;
				handler.UpdateValue(nameof(IIndicatorView.Position));
				var afterPosition = GetColors();

				indicatorView.IndicatorColor = new SolidPaint(Colors.Green);
				handler.UpdateValue(nameof(IIndicatorView.IndicatorColor));
				indicatorView.Position = 3;
				handler.UpdateValue(nameof(IIndicatorView.Position));
				var afterColorAndPosition = GetColors();

				return (afterPosition, afterColorAndPosition);
			});

			var red = Colors.Red.ToWindowsColor();
			var green = Colors.Green.ToWindowsColor();
			var blue = Colors.Blue.ToWindowsColor();
			Assert.Equal(new[] { red, red, blue, red }, colors.afterPosition);
			Assert.Equal(new[] { green, green, green, blue }, colors.afterColorAndPosition);
		}
	}
}