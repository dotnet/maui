using System.ComponentModel;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Data;

namespace Microsoft.Maui.Platform;

// Keep the template value in a one-way WinUI binding so ClearValue, SetValue and
// SetBinding can all replace it without the next typed update reinstalling it.
[WinRT.GeneratedBindableCustomProperty]
internal sealed partial class TemplateValueSource : INotifyPropertyChanged
{
	static readonly PropertyChangedEventArgs s_valueChanged = new(nameof(Value));
	static readonly TemplateValueSource s_overridden = new(null);
	object? _value;

	TemplateValueSource(object? value) => _value = value;

	public object? Value => _value;
	public event PropertyChangedEventHandler? PropertyChanged;

	internal static void Update(ref TemplateValueSource? source, FrameworkElement target, DependencyProperty property, object? value)
	{
		if (source is null)
		{
			if (target.GetBindingExpression(property) is not null || target.ReadLocalValue(property) != DependencyProperty.UnsetValue)
			{
				source = s_overridden;
				return;
			}

			source = new(value);
			target.SetBinding(property, new Binding
			{
				Source = source,
				Path = new PropertyPath(nameof(Value)),
				Mode = BindingMode.OneWay
			});
		}
		else if (source != s_overridden && !Equals(source._value, value))
		{
			source._value = value;
			source.PropertyChanged?.Invoke(source, s_valueChanged);
		}
	}

	internal static void Clear(ref TemplateValueSource? source, FrameworkElement target, DependencyProperty property)
	{
		if (source is null || source == s_overridden)
			return;

		if (ReferenceEquals(target.GetBindingExpression(property)?.ParentBinding.Source, source))
		{
			source = null;
			target.ClearValue(property);
		}
		else
		{
			source = s_overridden;
		}
	}
}
