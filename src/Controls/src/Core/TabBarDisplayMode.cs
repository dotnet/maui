namespace Microsoft.Maui.Controls
{
	/// <summary>Specifies the presentation of a primary tab navigation surface.</summary>
	/// <remarks>
	/// Set <see cref="TabbedPage.TabBarDisplayMode"/> on a TabbedPage, or use
	/// <see cref="Shell.SetTabBarDisplayMode"/> on a Shell or its ShellItem.
	/// Default retains the existing platform presentation. Automatic uses side navigation
	/// at 600 device-independent pixels on Android and 840 on Windows, and the system's
	/// adaptive tab/sidebar presentation on iOS and Mac Catalyst 18 or later.
	/// Older Apple versions retain the legacy tab bar. This setting does not change
	/// Shell's flyout or its secondary tabs.
	/// </remarks>
	public enum TabBarDisplayMode
	{
		/// <summary>Preserves the platform's existing .NET MAUI tab presentation.</summary>
		Default = 0,
		/// <summary>Adapts between a tab bar and side navigation using the available window width.</summary>
		Automatic = 1,
		/// <summary>Displays a tab bar.</summary>
		TabBar = 2,
		/// <summary>Requests side navigation where supported by the platform and window size.</summary>
		Sidebar = 3
	}
}
