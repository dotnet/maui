namespace Microsoft.Maui
{
	/// <summary>
	/// A menu element that can mark the action it performs as destructive, which platforms that
	/// support it (iOS and Mac Catalyst) show with a destructive style.
	/// </summary>
	internal interface IDestructiveMenuElement
	{
		bool IsDestructive { get; }
	}
}
