using System;
using System.Threading.Tasks;
using CoreGraphics;
using Microsoft.Maui.DeviceTests.Stubs;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using ObjCRuntime;
using UIKit;
using Xunit;

namespace Microsoft.Maui.DeviceTests
{
	public partial class StepperHandlerTests
	{
		UIStepper GetNativeStepper(StepperHandler stepperHandler) =>
			stepperHandler.PlatformView;

		double GetPlatformValue(StepperHandler stepperHandler) =>
			GetNativeStepper(stepperHandler).Value;

		double GetNativeMaximum(StepperHandler stepperHandler) =>
			GetNativeStepper(stepperHandler).MaximumValue;

		double GetNativeMinimum(StepperHandler stepperHandler) =>
			GetNativeStepper(stepperHandler).MinimumValue;

#if IOS && !MACCATALYST
		[Fact]
		public async Task DesiredSizeUsesOwningWindowBoundsForLandscapeCompensation()
		{
			if (!OperatingSystem.IsIOSVersionAtLeast(26))
				return;

			var stepper = new StepperStub();
			var handler = await CreateHandlerAsync(stepper);

			await InvokeOnMainThreadAsync(() =>
			{
#pragma warning disable CA1422 // A scene-less window is intentional to test the detached-scene fallback.
				using var window = new UIWindow(new CoreGraphics.CGRect(0, 0, 844, 390));
#pragma warning restore CA1422
				window.AddSubview(handler.PlatformView);

				var landscapeSize = handler.GetDesiredSize(double.PositiveInfinity, double.PositiveInfinity);

				window.Bounds = new CoreGraphics.CGRect(0, 0, 390, 844);
				var portraitSize = handler.GetDesiredSize(double.PositiveInfinity, double.PositiveInfinity);

				Assert.Equal(36, landscapeSize.Width - portraitSize.Width);
				Assert.Equal(landscapeSize.Height, portraitSize.Height);
			});
		}
#endif

#if MACCATALYST
		[Fact(DisplayName = "Mac Idiom Stepper Measures And Arranges To Its Drawn Control")]
		public async Task MacIdiomStepperMeasuresAndArrangesToDrawnControl()
		{
			// Only meaningful when the app runs with the Mac idiom (UIDeviceFamily 6).
			if (UIDevice.CurrentDevice.UserInterfaceIdiom != UIUserInterfaceIdiom.Mac)
				return;

			var stepper = new StepperStub
			{
				Width = Primitives.Dimension.Unset,
				Height = Primitives.Dimension.Unset,
			};

			await AttachAndRun(stepper, (handler) =>
			{
				var platformView = (UIStepper)handler.PlatformView;
				var reportedSize = platformView.SizeThatFits(CGSize.Empty);
				var visualElement = Assert.Single(platformView.Subviews);
				var hostedView = Assert.Single(visualElement.Subviews);
				var drawnSize = hostedView.SizeThatFits(visualElement.Bounds.Size);

				var desiredSize = handler.GetDesiredSize(double.PositiveInfinity, double.PositiveInfinity);

				Assert.True(drawnSize.Width < reportedSize.Width || drawnSize.Height < reportedSize.Height,
					$"Expected the drawn control ({drawnSize}) to be smaller than UIKit's reported size ({reportedSize}).");
				Assert.Equal((double)drawnSize.Width, desiredSize.Width, 1);
				Assert.Equal((double)drawnSize.Height, desiredSize.Height, 1);

				var arranged = new Rect(10, 20, desiredSize.Width, desiredSize.Height);
				handler.PlatformArrange(arranged);

				var visualCenter = platformView.Superview.ConvertPointFromView(
					new CGPoint(visualElement.Frame.GetMidX(), visualElement.Frame.GetMidY()), platformView);

				Assert.Equal(arranged.Center.X, (double)visualCenter.X, 1);
				Assert.Equal(arranged.Center.Y, (double)visualCenter.Y, 1);
			});
		}
#endif
	}
}