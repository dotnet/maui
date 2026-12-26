using System;
using System.Threading.Tasks;
using CoreGraphics;
using Microsoft.Maui.Controls;
using Microsoft.Maui.DeviceTests.Stubs;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using ObjCRuntime;
using UIKit;
using Xunit;

namespace Microsoft.Maui.DeviceTests
{
	public partial class ImageButtonHandlerTests
	{
		[Fact(DisplayName = "Stroke Color Initializes Correctly")]
		public async Task StrokeColorInitializesCorrectly()
		{
			var xplatStrokeColor = Colors.CadetBlue;

			var imageButton = new ImageButtonStub
			{
				Height = 50,
				Width = 100,
				StrokeThickness = 2,
				StrokeColor = xplatStrokeColor
			};

			var expectedValue = xplatStrokeColor.ToPlatform();

			var values = await GetValueAsync(imageButton, (handler) =>
			{
				return new
				{
					ViewValue = imageButton.StrokeColor,
					PlatformViewValue = GetNativeStrokeColor(handler)
				};
			});

			Assert.Equal(xplatStrokeColor, values.ViewValue);
			Assert.Equal(expectedValue, values.PlatformViewValue);
		}

		//src/Compatibility/Core/tests/iOS/ImageButtonTests.cs
		[Fact]
		[Trait("Category", "ImageButton")]
		public async Task CreatedWithCorrectButtonType()
		{
			var imageButton = new ImageButton();
			var handler = await CreateHandlerAsync(imageButton);

			var buttonType = await InvokeOnMainThreadAsync(() =>
			{
				var uiButton = GetPlatformImageButton(handler);
				return uiButton.ButtonType;
			});

			Assert.NotEqual(UIButtonType.Custom, buttonType);
		}
		UIButton GetPlatformImageButton(ImageButtonHandler imageButtonHandler) =>
			imageButtonHandler.PlatformView;

		[Theory]
		[InlineData(FlowDirection.LeftToRight, FlowDirection.RightToLeft)]
		[InlineData(FlowDirection.RightToLeft, FlowDirection.LeftToRight)]
		public async Task ImageFrameKeepsPhysicalPaddingWhenFlowDirectionChanges(FlowDirection initialDirection, FlowDirection updatedDirection)
		{
			var imageButton = new ImageButton
			{
				Padding = new Thickness(20, 0, 4, 0),
				FlowDirection = initialDirection
			};
			var handler = await CreateHandlerAsync(imageButton);

			await InvokeOnMainThreadAsync(() =>
			{
				var platformButton = GetPlatformImageButton(handler);
				using var renderer = new UIGraphicsImageRenderer(new CGSize(12, 12));
				using var image = renderer.CreateImage(context => context.CGContext.FillRect(new CGRect(0, 0, 12, 12)));
				platformButton.SetImage(image, UIControlState.Normal);
				platformButton.Frame = new CGRect(0, 0, 100, 50);

				AssertFrame(initialDirection);
				imageButton.FlowDirection = updatedDirection;
				AssertFrame(updatedDirection);

				void AssertFrame(FlowDirection direction)
				{
					platformButton.SetNeedsLayout();
					platformButton.LayoutIfNeeded();
					Assert.Equal(direction == FlowDirection.RightToLeft
						? UIUserInterfaceLayoutDirection.RightToLeft
						: UIUserInterfaceLayoutDirection.LeftToRight, platformButton.EffectiveUserInterfaceLayoutDirection);
					Assert.Equal(new CGRect(20, 0, 76, 50), platformButton.ImageView.Frame);
				}
			});
		}

		UIColor GetNativeStrokeColor(ImageButtonHandler imageButtonHandler)
		{
			var platformButton = GetPlatformImageButton(imageButtonHandler);

			if (platformButton.Layer != null)
				return new UIColor(platformButton.Layer.BorderColor);

			return UIColor.Clear;
		}

		Task PerformClick(IImageButton button)
		{
			return InvokeOnMainThreadAsync(() =>
			{
				GetPlatformImageButton(CreateHandler(button)).SendActionForControlEvents(UIControlEvent.TouchUpInside);
			});
		}

		UIEdgeInsets GetNativePadding(ImageButtonHandler imageButtonHandler)
		{
			var insets = GetPlatformImageButton(imageButtonHandler).Configuration.ContentInsets;
			return new UIEdgeInsets(insets.Top, insets.Leading, insets.Bottom, insets.Trailing);
		}

		bool ImageSourceLoaded(ImageButtonHandler imageButtonHandler) =>
			imageButtonHandler.PlatformView.ImageView.Image != null;

		public partial class ImageButtonImageHandlerTests
		{
			protected override bool UsesAnimatedImages => false;
		}
	}
}