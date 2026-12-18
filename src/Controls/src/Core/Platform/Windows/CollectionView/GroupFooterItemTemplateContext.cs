#nullable disable
namespace Microsoft.Maui.Controls.Platform
{
	[WinRT.GeneratedBindableCustomProperty]
	internal partial class GroupFooterItemTemplateContext : ItemTemplateContext
	{
		public GroupFooterItemTemplateContext(DataTemplate formsDataTemplate, object item,
			BindableObject container, double? height = null, double? width = null, Thickness? itemSpacing = null, IMauiContext mauiContext = null)
			: base(formsDataTemplate, item, container, height, width, itemSpacing, mauiContext, isHeaderOrFooter: true)
		{
		}
	}
}