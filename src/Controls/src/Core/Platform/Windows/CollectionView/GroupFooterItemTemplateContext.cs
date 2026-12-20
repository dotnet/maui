#nullable disable
using System;
using Microsoft.UI.Xaml;

namespace Microsoft.Maui.Controls.Platform
{
	[WinRT.GeneratedBindableCustomProperty]
	internal partial class GroupFooterItemTemplateContext : ItemTemplateContext
	{
		// Opt in before the native view is created to enable pointer input and exclude the group footer from selection.
		internal static bool UseLegacyBehavior =>
			!AppContext.TryGetSwitch("Microsoft.Maui.Controls.Windows.EnableLegacyCollectionViewGroupFooterInteraction", out var enabled) || !enabled;

		internal static bool UsesLegacyBehavior(object platformView) =>
			platformView is not (FormsListView { UsesLegacyGroupFooterBehavior: false } or FormsGridView { UsesLegacyGroupFooterBehavior: false });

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