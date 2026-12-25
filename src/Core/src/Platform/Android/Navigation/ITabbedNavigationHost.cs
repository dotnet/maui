namespace Microsoft.Maui.Platform
{
	internal interface ITabbedNavigationHost : ITabbedView
	{
		IView? SelectedTab { get; }
	}
}
