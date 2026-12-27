namespace Microsoft.Maui.Platform
{
	public static class StepperExtensions
	{
		public static void UpdateMinimum(this MauiStepper linearLayout, IStepper stepper)
		{
			UpdateButtons(linearLayout, stepper);
		}

		public static void UpdateMaximum(this MauiStepper linearLayout, IStepper stepper)
		{
			UpdateButtons(linearLayout, stepper);
		}

		public static void UpdateIncrement(this MauiStepper linearLayout, IStepper stepper)
		{
			UpdateButtons(linearLayout, stepper);
		}

		public static void UpdateValue(this MauiStepper linearLayout, IStepper stepper)
		{
			UpdateButtons(linearLayout, stepper);
		}

		public static void UpdateIsEnabled(this MauiStepper linearLayout, IStepper stepper)
		{
			UpdateButtons(linearLayout, stepper);
		}

		internal static void UpdateButtons(this MauiStepper linearLayout, IStepper stepper)
		{
			if (linearLayout is not null)
			{
				PlatformInterop.UpdateStepperButtons(linearLayout,
					stepper.IsEnabled && stepper.Value > stepper.Minimum,
					stepper.IsEnabled && stepper.Value < stepper.Maximum);
			}
		}
	}
}