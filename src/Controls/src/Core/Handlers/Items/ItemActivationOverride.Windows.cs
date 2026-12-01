using Microsoft.UI.Xaml;
using WBinding = Microsoft.UI.Xaml.Data.Binding;

namespace Microsoft.Maui.Controls.Handlers.Items;

internal struct ItemActivationOverride
{
	WBinding? _overrideBinding;
	bool? _localValue;
	WBinding? _binding;

	public void Update(FrameworkElement view, DependencyProperty property, bool enabled)
	{
		// Once the app replaces our override, leave its replacement alone until the next opt-in.
		if ((_overrideBinding is not null) == enabled)
			return;

		if (enabled)
		{
			_binding = view.GetBindingExpression(property)?.ParentBinding;
			_localValue = view.ReadLocalValue(property) is bool previousValue ? previousValue : null;
			_overrideBinding = new WBinding { Source = true };
			view.SetBinding(property, _overrideBinding);
			return;
		}

		var overrideBinding = _overrideBinding;
		var binding = _binding;
		var localValue = _localValue;
		this = default;

		// If the app replaced our binding, it already owns the setting again.
		if (!ReferenceEquals(view.GetBindingExpression(property)?.ParentBinding, overrideBinding))
			return;

		if (binding is not null)
			view.SetBinding(property, binding);
		else if (localValue is bool value)
			view.SetValue(property, value);
		else
			view.ClearValue(property);
	}
}
