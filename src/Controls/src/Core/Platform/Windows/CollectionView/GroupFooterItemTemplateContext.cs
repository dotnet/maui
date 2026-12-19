#nullable disable
using System;
using Microsoft.UI.Xaml;

namespace Microsoft.Maui.Controls.Platform
{
	[WinRT.GeneratedBindableCustomProperty]
	internal partial class GroupFooterItemTemplateContext : ItemTemplateContext
	{
		// Set before the native view is created to disable pointer hit testing and restore programmatic footer selection.
		internal static bool UseLegacyBehavior =>
			AppContext.TryGetSwitch("Microsoft.Maui.Controls.Windows.DisableLegacyCollectionViewGroupFooterHitTesting", out var disabled) && disabled;

		internal static bool UsesLegacyBehavior(object platformView) =>
			platformView is FormsListView { UsesLegacyGroupFooterBehavior: true } or FormsGridView { UsesLegacyGroupFooterBehavior: true };

		public GroupFooterItemTemplateContext(DataTemplate formsDataTemplate, object item,
			BindableObject container, double? height = null, double? width = null, Thickness? itemSpacing = null, IMauiContext mauiContext = null)
			: base(formsDataTemplate, item, container, height, width, itemSpacing, mauiContext)
		{
		}

		internal static void UpdateContainerHitTesting(DependencyObject element, object item, bool prepare)
		{
			if (item is not GroupFooterItemTemplateContext || element is not UIElement container)
				return;

			if (prepare)
				container.IsHitTestVisible = false;
			else
				container.ClearValue(UIElement.IsHitTestVisibleProperty);
		}
	}
}