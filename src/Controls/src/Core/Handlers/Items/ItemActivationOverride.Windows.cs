using System;
using Microsoft.UI.Xaml;
using WBinding = Microsoft.UI.Xaml.Data.Binding;

namespace Microsoft.Maui.Controls.Handlers.Items;

internal partial struct ItemActivationOverride
{
	WeakReference<ActivationConverter>? _override;

	/// <summary>Whether <see cref="Update{T}"/> last installed the override.</summary>
	public readonly bool IsEnabled => _override is not null;

	public void Update(FrameworkElement view, DependencyProperty property, bool enabled) =>
		Update(view, property, enabled, true);

	public void Update<T>(FrameworkElement view, DependencyProperty property, bool enabled, T value) where T : struct
	{
		// Once the app replaces our override, leave its replacement alone until the next opt-in.
		if (IsEnabled == enabled)
			return;

		if (enabled)
		{
			// Only the installed binding owns the saved setting, even if an app replacement
			// does not change the property's effective value.
			var converter = new ActivationConverter(view.GetBindingExpression(property)?.ParentBinding,
				view.ReadLocalValue(property) is T previousValue ? previousValue : null);
			_override = new(converter);
			view.SetBinding(property, new WBinding { Source = value, Converter = converter });
			return;
		}

		var activeOverride = _override;
		_override = null;

		// If the app replaced our binding, it already owns the setting again.
		if (activeOverride is null || !activeOverride.TryGetTarget(out var saved) ||
			!ReferenceEquals(view.GetBindingExpression(property)?.ParentBinding.Converter, saved))
			return;

		if (saved.Binding is { } binding)
			view.SetBinding(property, binding);
		else if (saved.LocalValue is T localValue)
			view.SetValue(property, localValue);
		else
			view.ClearValue(property);
	}

	sealed partial class ActivationConverter(WBinding? binding, object? localValue) : Microsoft.UI.Xaml.Data.IValueConverter
	{
		public WBinding? Binding { get; } = binding;
		public object? LocalValue { get; } = localValue;

		public object Convert(object value, Type targetType, object parameter, string language) => value;
		public object ConvertBack(object value, Type targetType, object parameter, string language) => value;
	}
}
