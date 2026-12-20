#nullable enable
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Data;

namespace Microsoft.Maui.Platform;

internal static partial class TemplatePropertyValues
{
	static readonly ConditionalWeakTable<FrameworkElement, Dictionary<DependencyProperty, PropertyState>> s_values = new();

	// A tracked property without a binding is app-owned.
	readonly struct PropertyState(Binding binding, object? value)
	{
		public Binding? Binding { get; } = binding;
		public object? Value { get; } = value;
	}

	public static void Set(FrameworkElement target, DependencyProperty property, object? value, object? initialValue = null)
	{
		var values = s_values.GetOrCreateValue(target);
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
		if (target is InfoBadge && property == Control.BackgroundProperty)
			Console.WriteLine($"BADGE_ID set: target={RuntimeHelpers.GetHashCode(target)}; values={RuntimeHelpers.GetHashCode(values)}; binding={RuntimeHelpers.GetHashCode(replacement)}; parent={RuntimeHelpers.GetHashCode(target.GetBindingExpression(property)?.ParentBinding!)}; value={value?.GetType().Name}");
	}

	public static void SetText(TextBlock target, string? text) =>
		Set(target, TextBlock.TextProperty, text ?? string.Empty);

	public static void Bind(FrameworkElement target, DependencyProperty property, object source, string path)
	{
		var values = s_values.GetOrCreateValue(target);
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
		var values = s_values.GetOrCreateValue(target);
		var canSet = CanSet(target, property, values, initialValue: null, out var previous);
		var probe = target is InfoBadge && property == Control.BackgroundProperty;
		if (probe)
			Console.WriteLine($"BADGE_ID clear: target={RuntimeHelpers.GetHashCode(target)}; values={RuntimeHelpers.GetHashCode(values)}; has={values.ContainsKey(property)}; stored={(previous.Binding is null ? 0 : RuntimeHelpers.GetHashCode(previous.Binding))}; parent={(target.GetBindingExpression(property)?.ParentBinding is { } pb ? RuntimeHelpers.GetHashCode(pb) : 0)}");
		if (probe)
			Console.WriteLine($"BADGE_CLEAR canSet={canSet}; owned={previous.Binding is not null}; binding={target.GetBindingExpression(property) is not null}; local={target.ReadLocalValue(property)?.GetType().Name}");
		if (!canSet || previous.Binding is null)
			return;

		values.Remove(property);
		target.ClearValue(property);
		if (probe)
			Console.WriteLine($"BADGE_CLEAR after ClearValue: local={target.ReadLocalValue(property)?.GetType().Name}");
	}

	public static bool CanSet(FrameworkElement target, DependencyProperty property) =>
		CanSet(target, property, s_values.GetOrCreateValue(target), initialValue: null, out _);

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
			if (target is InfoBadge && property == Control.BackgroundProperty)
				Console.WriteLine($"BADGE_ID disown: target={RuntimeHelpers.GetHashCode(target)}; had={previous.Binding is not null}; stored={(previous.Binding is null ? 0 : RuntimeHelpers.GetHashCode(previous.Binding))}; parent={(binding is null ? 0 : RuntimeHelpers.GetHashCode(binding))}; local={current?.GetType().Name}\n{Environment.StackTrace}");
			values[property] = default;
			return false;
		}

		return true;
	}

	sealed partial class NullValueConverter : IValueConverter
	{
		internal static readonly NullValueConverter Instance = new();

		public object? Convert(object value, Type targetType, object parameter, string language) => null;

		public object ConvertBack(object value, Type targetType, object parameter, string language) => throw new NotSupportedException();
	}
}
