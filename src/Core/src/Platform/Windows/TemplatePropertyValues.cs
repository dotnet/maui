#nullable enable
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Microsoft.UI.Xaml;

namespace Microsoft.Maui.Platform;

internal static class TemplatePropertyValues
{
	static readonly ConditionalWeakTable<FrameworkElement, Dictionary<DependencyProperty, object?>> s_values = new();
	static readonly object s_appOwned = new();

	public static void Set(FrameworkElement target, DependencyProperty property, object? value, object? initialValue = null) =>
		Apply(target, property, value, clear: false, initialValue: initialValue);

	public static void Clear(FrameworkElement target, DependencyProperty property) =>
		Apply(target, property, DependencyProperty.UnsetValue, clear: true, initialValue: null);

	static void Apply(FrameworkElement target, DependencyProperty property, object? value, bool clear, object? initialValue)
	{
		var values = s_values.GetOrCreateValue(target);
		var hasPrevious = values.TryGetValue(property, out var previous);
		if (hasPrevious && ReferenceEquals(previous, s_appOwned))
			return;

		var current = target.ReadLocalValue(property);
		var ownsLocalValue = hasPrevious ? Equals(current, previous) :
			ReferenceEquals(current, DependencyProperty.UnsetValue) || (initialValue is not null && Equals(current, initialValue));
		// Only local values replace the old template binding; styles and visual states don't.
		if (target.GetBindingExpression(property) is not null || !ownsLocalValue)
		{
			values[property] = s_appOwned;
			return;
		}

		if (Equals(current, value))
		{
			if (!hasPrevious)
				values[property] = current;
			return;
		}

		if (clear)
			target.ClearValue(property);
		else
			target.SetValue(property, value);
		values[property] = target.ReadLocalValue(property);
	}
}
