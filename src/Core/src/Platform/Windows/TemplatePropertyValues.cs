#nullable enable
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Data;

namespace Microsoft.Maui.Platform;

internal static class TemplatePropertyValues
{
	static readonly ConditionalWeakTable<FrameworkElement, Dictionary<DependencyProperty, object?>> s_values = new();
	static readonly object s_appOwned = new();

	public static void Set(FrameworkElement target, DependencyProperty property, object? value, object? initialValue = null) =>
		Apply(target, property, value, clear: false, initialValue: initialValue);

	public static void SetText(TextBlock target, string? text)
	{
		var property = TextBlock.TextProperty;
		var values = s_values.GetOrCreateValue(target);
		if (!CanSet(target, property, values, initialValue: null, out _, out _))
			return;

		var value = text ?? string.Empty;
		if (values.TryGetValue(property, out var previous) && previous is Binding binding && Equals(binding.Source, value))
			return;

		// A local assignment replaces the binding even if it writes the same text.
		var replacement = new Binding { Source = value, Mode = BindingMode.OneWay };
		values[property] = replacement;
		target.SetBinding(property, replacement);
	}

	public static void Clear(FrameworkElement target, DependencyProperty property) =>
		Apply(target, property, DependencyProperty.UnsetValue, clear: true, initialValue: null);

	public static bool CanSet(FrameworkElement target, DependencyProperty property) =>
		CanSet(target, property, s_values.GetOrCreateValue(target), initialValue: null, out _, out _);

	static void Apply(FrameworkElement target, DependencyProperty property, object? value, bool clear, object? initialValue)
	{
		var values = s_values.GetOrCreateValue(target);
		if (!CanSet(target, property, values, initialValue, out var current, out var hasPrevious))
			return;

		if (clear && property == TextBlock.TextProperty && hasPrevious && values[property] is Binding)
		{
			values[property] = DependencyProperty.UnsetValue;
			target.ClearValue(property);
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

	static bool CanSet(FrameworkElement target, DependencyProperty property, Dictionary<DependencyProperty, object?> values,
		object? initialValue, out object? current, out bool hasPrevious)
	{
		hasPrevious = values.TryGetValue(property, out var previous);
		if (hasPrevious && ReferenceEquals(previous, s_appOwned))
		{
			current = null;
			return false;
		}

		current = target.ReadLocalValue(property);
		var expression = target.GetBindingExpression(property);
		var ownsLocalValue = property == TextBlock.TextProperty && previous is Binding ownedBinding
			? ReferenceEquals(expression?.ParentBinding, ownedBinding)
			: expression is null && (hasPrevious ? Equals(current, previous) :
				ReferenceEquals(current, DependencyProperty.UnsetValue) || (initialValue is not null && Equals(current, initialValue)));
		// Only local values replace the old template binding; styles and visual states don't.
		if (!ownsLocalValue)
		{
			values[property] = s_appOwned;
			return false;
		}

		return true;
	}
}
