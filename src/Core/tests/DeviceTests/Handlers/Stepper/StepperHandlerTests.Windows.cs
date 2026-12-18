using System.Threading.Tasks;
using Microsoft.Maui.DeviceTests.Stubs;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Xunit;
using static Microsoft.Maui.DeviceTests.AssertHelpers;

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

		[Fact]
		public Task StepperTracksFocusWithinItsButtons() =>
			InvokeOnMainThreadAsync(async () =>
			{
				var stepper = new StepperStub { Maximum = 10, Value = 0.5, Interval = 0.1 };
				var nativeStepper = CreateHandler(stepper).PlatformView;
				var slider = new Slider();
				var panel = new StackPanel { Width = 300, Children = { slider, nativeStepper } };

				await panel.AttachAndRun(async () =>
				{
					var minus = Assert.IsType<Button>(nativeStepper.GetDescendantByName<Button>("Minus"));
					var plus = Assert.IsType<Button>(nativeStepper.GetDescendantByName<Button>("Plus"));

					Assert.True(slider.Focus(FocusState.Programmatic));
					await AssertEventually(() => !stepper.IsFocused);

					Assert.True(stepper.Focus());
					Assert.Same(minus, FocusManager.GetFocusedElement(panel.XamlRoot));
					await AssertEventually(() => stepper.IsFocused);

					var plusFocused = plus.WaitForFocused();
					Assert.True(plus.Focus(FocusState.Programmatic));
					await plusFocused;
					Assert.True(stepper.IsFocused);

					Assert.True(slider.Focus(FocusState.Programmatic));
					await AssertEventually(() => !stepper.IsFocused);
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