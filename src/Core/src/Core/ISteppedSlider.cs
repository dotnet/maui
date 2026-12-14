namespace Microsoft.Maui
{
	internal interface ISteppedSlider : ISlider
	{
		double? StepSize { get; }
		bool ConsumeStepSizeReset();
		void SetStepValue(double value, SliderSteps steps = default);
	}
}
