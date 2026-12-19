#nullable disable
using System;
using Microsoft.UI.Xaml;

namespace Microsoft.Maui.Controls.Platform
{
	[WinRT.GeneratedBindableCustomProperty]
	internal partial class GroupFooterItemTemplateContext : ItemTemplateContext
	{
		// WinUI can raise SelectionChanged before the handler rejects the footer selection.
		internal static bool DisableHitTesting =>
			AppContext.TryGetSwitch("Microsoft.Maui.Controls.Windows.DisableLegacyCollectionViewGroupFooterHitTesting", out var disabled) && disabled;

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