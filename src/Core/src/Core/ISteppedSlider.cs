namespace Microsoft.Maui
{
	internal interface ISteppedSlider : ISlider
	{
		double? StepWidth { get; }
		void SetStepValue(double value);
	}
}
