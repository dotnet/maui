namespace Microsoft.Maui
{
	internal interface IStackLayoutOrientation
	{
		// Null when this stack does not own a built-in layout manager.
		bool? IsHorizontal { get; }

		// Checked only for a known orientation after arrangement.
		bool UsesStandardSlots { get; }
	}
}
