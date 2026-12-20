#nullable enable
using System;
using System.Collections.Generic;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Data;

namespace Microsoft.Maui.Platform;

internal static partial class TemplatePropertyValues
{
	// WinUI can release and recreate the managed wrapper of a template part, so a table keyed by
	// the wrapper loses ownership. Keep the state on the native element instead.
	static readonly DependencyProperty StateProperty = DependencyProperty.RegisterAttached(
		"TemplatePropertyState", typeof(object), typeof(TemplatePropertyValues), new PropertyMetadata(null));

	// A tracked property without a binding is app-owned.
	readonly struct PropertyState(Binding binding, object? value)
	{
		public Binding? Binding { get; } = binding;
		public object? Value { get; } = value;
	}

	public static void Set(FrameworkElement target, DependencyProperty property, object? value, object? initialValue = null)
	{
		var values = GetValues(target);
		if (!CanSet(target, property, values, initialValue, out var previous))
			return;

		if (previous.Binding is not null && Equals(previous.Value, value))
			return;

		// A local assignment replaces the binding even when the effective value does not change.
		var replacement = new Binding
		{
			// A null Source means DataContext, so supply an explicit source and convert it to null.
			Source = value ?? string.Empty,
			Converter = value is null ? NullValueConverter.Instance : null,
			Mode = BindingMode.OneWay,
		};
		values[property] = new PropertyState(replacement, value);
		target.SetBinding(property, replacement);
	}

	public static void SetText(TextBlock target, string? text) =>
		Set(target, TextBlock.TextProperty, text ?? string.Empty);

	public static void Bind(FrameworkElement target, DependencyProperty property, object source, string path)
	{
		var values = GetValues(target);
		if (!CanSet(target, property, values, initialValue: null, out var previous))
			return;

		if (previous.Binding is not null && ReferenceEquals(previous.Value, source))
			return;

		var binding = new Binding { Source = source, Path = new PropertyPath(path), Mode = BindingMode.OneWay };
		if (previous.Binding is not null)
			target.ClearValue(property);
		values[property] = new PropertyState(binding, source);
		target.SetBinding(property, binding);
	}

	public static void Clear(FrameworkElement target, DependencyProperty property)
	{
		var values = GetValues(target);
		if (!CanSet(target, property, values, initialValue: null, out var previous) || previous.Binding is null)
			return;

		values.Remove(property);
		target.ClearValue(property);
	}

	public static bool CanSet(FrameworkElement target, DependencyProperty property) =>
		CanSet(target, property, GetValues(target), initialValue: null, out _);

	static bool CanSet(FrameworkElement target, DependencyProperty property, Dictionary<DependencyProperty, PropertyState> values,
		object? initialValue, out PropertyState previous)
	{
		if (values.TryGetValue(property, out previous) && previous.Binding is null)
			return false;

		var binding = target.GetBindingExpression(property)?.ParentBinding;
		var current = binding is null ? target.ReadLocalValue(property) : null;
		var ownsLocalValue = previous.Binding is { } ownedBinding
			? ReferenceEquals(binding, ownedBinding)
			: binding is null && (ReferenceEquals(current, DependencyProperty.UnsetValue) ||
				(initialValue is not null && Equals(current, initialValue)));
		// Only local values replace the old template binding; styles and visual states don't.
		if (!ownsLocalValue)
		{
			values[property] = default;
			return false;
		}

		return true;
	}

	static Dictionary<DependencyProperty, PropertyState> GetValues(FrameworkElement target)
	{
		if (target.GetValue(StateProperty) is not State state)
		{
			state = new State();
			target.SetValue(StateProperty, state);
		}

		return state.Values;
	}

	sealed partial class State
	{
		public Dictionary<DependencyProperty, PropertyState> Values { get; } = new();
	}

	sealed partial class NullValueConverter : IValueConverter
	{
		internal static readonly NullValueConverter Instance = new();

		public object? Convert(object value, Type targetType, object parameter, string language) => null;

		public object ConvertBack(object value, Type targetType, object parameter, string language) => throw new NotSupportedException();
	}
}
