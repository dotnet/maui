#nullable disable
using System;
using Microsoft.Maui.Controls.Compatibility;
using Microsoft.Maui.Handlers;


namespace Microsoft.Maui.Controls
{
	public partial class Element
	{
		static Element() => RemapIfNeeded();

		internal static void RemapIfNeeded()
		{
			RemappingHelper.RemapIfNeeded(typeof(Element), RemapForControls);
		}

		internal static void RemapForControls()
		{
			PropertyMapper.RegisterFrameworkMappings(ViewHandler.ViewMapper, static mapper =>
			{
				mapper.ReplaceMapping<Maui.IElement, IElementHandler>(AutomationProperties.IsInAccessibleTreeProperty.PropertyName, MapAutomationPropertiesIsInAccessibleTree);
				mapper.ReplaceMapping<Maui.IElement, IElementHandler>(AutomationProperties.ExcludedWithChildrenProperty.PropertyName, MapAutomationPropertiesExcludedWithChildren);
			});
		}
	}
}
