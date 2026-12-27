namespace Microsoft.Maui.Controls;

static class InputTransparentContainerElement
{
	/// <summary>Bindable property for <see cref="IInputTransparentContainerElement.CascadeInputTransparent"/>.</summary>
	[BindableProperty<bool>]
	public static readonly BindableProperty CascadeInputTransparentProperty =
		BindableProperty<bool>.CreateCompatible("CascadeInputTransparent", typeof(IInputTransparentContainerElement), true,
			propertyChanged: OnCascadeInputTransparentPropertyChanged);

	static void OnCascadeInputTransparentPropertyChanged(BindableObject bindable, bool oldValue, bool newValue)
	{
		// We only need to update if the cascade changes anything, namely when InputTransparent=true.
		// When InputTransparent=false, then the cascade property has no effect.
		if (bindable is IInputTransparentContainerElement layout &&
			layout.InputTransparent &&
			layout is IPropertyPropagationController ppc)
		{
			ppc.PropagatePropertyChanged(VisualElement.InputTransparentProperty.PropertyName);
		}
	}
}