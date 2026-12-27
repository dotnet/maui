using System;
using System.Threading.Tasks;
using CoreGraphics;
using Microsoft.Maui.DeviceTests.Stubs;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Platform;
using Xunit;

namespace Microsoft.Maui.DeviceTests
{
	[CollectionDefinition(Name, DisableParallelization = true)]
	public sealed class ImageButtonGradientRadiusSwitchCollection
	{
		public const string Name = "ImageButtonGradientRadiusSwitch";
	}

	[Category(TestCategory.ImageButton)]
	[Collection(ImageButtonGradientRadiusSwitchCollection.Name)]
	public class ImageButtonGradientRadiusTests : CoreHandlerTestBase<ImageButtonHandler, ImageButtonStub>
	{
		[Theory]
		[InlineData(false, 3)]
		[InlineData(true, 10)]
		public async Task ConditionalGradientRadiusCanStayAtItsBackgroundMappedValue(bool keepMappedRadius, int expectedRadius)
		{
			const string switchName = MauiImageButton.KeepMappedGradientRadiusSwitch;
			AppContext.TryGetSwitch(switchName, out var previousValue);
			AppContext.SetSwitch(switchName, keepMappedRadius);
			try
			{
				var fixGradientRadius = true;
				var mapper = new PropertyMapper<IImageButton, IImageButtonHandler>(ImageButtonHandler.Mapper);
				mapper.AppendToMapping(nameof(IView.Background), (handler, _) =>
				{
					var gradient = Assert.Single(handler.PlatformView.Layer.Sublayers!, layer => layer.Name == "MauiBackgroundLayer");
					if (fixGradientRadius && gradient.CornerRadius != 10)
						gradient.CornerRadius = 10;
				});
				var imageButton = new ImageButtonStub
				{
					CornerRadius = 10,
					Background = new LinearGradientPaintStub(Colors.Red, Colors.Blue),
					PropertyMapperOverrides = mapper
				};

				await GetValueAsync(imageButton, handler =>
				{
					var button = handler.PlatformView;
					button.Bounds = new CGRect(0, 0, 50, 50);
					var gradient = Assert.Single(button.Layer.Sublayers!, layer => layer.Name == "MauiBackgroundLayer");
					Assert.False(gradient.MasksToBounds);
					Assert.Equal(10, (double)gradient.CornerRadius, 4);

					imageButton.CornerRadius = 3;
					handler.UpdateValue(nameof(IButtonStroke.CornerRadius));
					Assert.Equal(3, (double)button.Layer.CornerRadius, 4);
					Assert.Equal(expectedRadius, (double)gradient.CornerRadius, 4);

					button.Bounds = new CGRect(0, 0, 12, 12);
					Assert.Equal(keepMappedRadius ? 6 : 3, (double)gradient.CornerRadius, 4);

					fixGradientRadius = false;
					handler.UpdateValue(nameof(IView.Background));
					var refreshedGradient = Assert.Single(button.Layer.Sublayers!, layer => layer.Name == "MauiBackgroundLayer");
					Assert.NotSame(gradient, refreshedGradient);
					Assert.Equal(3, (double)refreshedGradient.CornerRadius, 4);
					return true;
				});
			}
			finally
			{
				AppContext.SetSwitch(switchName, previousValue);
			}
		}
	}
}
