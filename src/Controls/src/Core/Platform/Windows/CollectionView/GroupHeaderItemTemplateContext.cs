#nullable disable

namespace Microsoft.Maui.Controls.Platform
{
	internal sealed class GroupHeaderItemTemplateContext : ItemTemplateContext
	{
		internal GroupHeaderItemTemplateContext(DataTemplate formsDataTemplate, object item, BindableObject container, IMauiContext mauiContext)
			: base(formsDataTemplate, item, container, mauiContext: mauiContext)
		{
		}
	}
}
