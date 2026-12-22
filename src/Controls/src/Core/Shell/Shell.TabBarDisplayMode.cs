namespace Microsoft.Maui.Controls
{
	public partial class Shell
	{
		/// <summary>Bindable property for the primary tab presentation on a Shell or ShellItem.</summary>
		[BindableProperty<TabBarDisplayMode?>]
		public static readonly BindableProperty TabBarDisplayModeProperty =
			BindableProperty<TabBarDisplayMode?>.CreateCompatible("TabBarDisplayMode", typeof(Shell),
				null, validateValue: static (_, value) => value is null || TabbedPage.IsValidTabBarDisplayMode(value.Value),
				propertyChanged: OnTabBarDisplayModeChanged);

		/// <summary>Gets the requested primary tab presentation, or null to inherit the Shell's mode.</summary>
		public static TabBarDisplayMode? GetTabBarDisplayMode(BindableObject obj) =>
			obj.GetValue((BindableProperty<TabBarDisplayMode?>)TabBarDisplayModeProperty);

		/// <summary>Sets the requested primary tab presentation on a Shell or ShellItem.</summary>
		/// <remarks>
		/// A value set on a ShellItem overrides the value on its Shell, including an explicit Default.
		/// Set null or call <see cref="BindableObject.ClearValue(BindableProperty)"/> to inherit the Shell's mode again.
		/// This affects primary tabs only, not the Shell flyout or secondary section tabs.
		/// </remarks>
		public static void SetTabBarDisplayMode(BindableObject obj, TabBarDisplayMode? value) =>
			obj.SetValue((BindableProperty<TabBarDisplayMode?>)TabBarDisplayModeProperty, value);

		internal static TabBarDisplayMode GetEffectiveTabBarDisplayMode(ShellItem item) =>
			GetTabBarDisplayMode(item) ??
			(item.Parent is Shell shell ? GetTabBarDisplayMode(shell) : null) ??
			TabBarDisplayMode.Default;

		static void OnTabBarDisplayModeChanged(BindableObject bindable, TabBarDisplayMode? oldValue, TabBarDisplayMode? newValue)
		{
			if (bindable is Shell shell)
			{
				var items = new ShellItem[shell.Items.Count];
				shell.Items.CopyTo(items, 0);

				foreach (var item in items)
				{
					if (ReferenceEquals(item.Parent, shell) && shell.Items.Contains(item))
						item.Handler?.UpdateValue(TabBarDisplayModeProperty.PropertyName);
				}
			}
			// A ShellItem's own property notification updates its handler. Compatibility
			// renderers observe the Shell and ShellItem directly.
		}
	}
}
