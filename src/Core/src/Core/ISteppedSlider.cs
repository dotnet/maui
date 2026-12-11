namespace Microsoft.Maui
{
	internal interface ISteppedSlider : ISlider
	{
		double? StepSize { get; }
		void SetStepValue(double value, SliderSteps steps = default);
	}
}
