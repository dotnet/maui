#nullable disable
namespace Microsoft.Maui.Controls
{
	public partial class Element
	{
		internal override bool TracksDynamicResources => true;

		internal override bool HasDynamicResourceSetterRegistration(BindableProperty property)
		{
			if (_dynamicResources == null || !_dynamicResources.TryGetValue(property, out var specificities))
				return false;

			for (var i = 0; i < specificities.Count; i++)
			{
				if (specificities.GetSpecificityAt(i) == SetterSpecificity.DynamicResourceSetter)
					return true;
			}

			return false;
		}
	}
}
