namespace Microsoft.Maui
{
	internal interface IStackLayoutOrientation
	{
		// Null when the active layout manager does not use this stack's standard arrangement.
		bool? IsHorizontal { get; }
	}
}
