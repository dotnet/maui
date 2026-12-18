using System.Threading.Tasks;
using Microsoft.Maui.DeviceTests.Stubs;
using Microsoft.UI.Xaml.Controls;
using Xunit;

namespace Microsoft.Maui.DeviceTests
{
	public partial class StepperHandlerTests
	{
		[Fact]
		public Task StepperControlIsNotTabStopWhileButtonsRemainTabStops() =>
			InvokeOnMainThreadAsync(async () =>
			{
				var stepper = CreateHandler(new StepperStub { Maximum = 10, Value = 0.5, Interval = 0.1 }).PlatformView;

				await stepper.AttachAndRun(() =>
				{
					var minus = Assert.IsType<Button>(stepper.GetDescendantByName<Button>("Minus"));
					var plus = Assert.IsType<Button>(stepper.GetDescendantByName<Button>("Plus"));

					Assert.False(stepper.IsTabStop);
					Assert.True(minus.IsTabStop);
					Assert.True(plus.IsTabStop);
				}, MauiContext);
			});

		MauiStepper GetNativeStepper(StepperHandler stepperHandler) =>
		stepperHandler.PlatformView;

		double GetPlatformValue(StepperHandler stepperHandler) =>
			GetNativeStepper(stepperHandler).Value;

		double GetNativeMaximum(StepperHandler stepperHandler) =>
			GetNativeStepper(stepperHandler).Maximum;

		double GetNativeMinimum(StepperHandler stepperHandler) =>
			GetNativeStepper(stepperHandler).Minimum;
	}
}