using System;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using Microsoft.Maui.Graphics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Data;

namespace Microsoft.Maui.Platform
{
	[WinRT.GeneratedBindableCustomProperty]
	internal sealed partial class PickerHeader : INotifyPropertyChanged
	{
		readonly IPicker _picker;

		public PickerHeader(IPicker picker)
		{
			_picker = picker;
			if (picker is INotifyPropertyChanged notifyingPicker)
				notifyingPicker.PropertyChanged += OnPickerPropertyChanged;
		}

		public string Title => _picker.Title;
		public double CharacterSpacing => _picker.CharacterSpacing;
		public Color TitleColor => _picker.TitleColor;

		public event PropertyChangedEventHandler? PropertyChanged;

		void OnPickerPropertyChanged(object? sender, PropertyChangedEventArgs e) =>
			PropertyChanged?.Invoke(this, e);
	}

	internal sealed partial class PickerHeaderConverter : IValueConverter
	{
		static readonly ConditionalWeakTable<IPicker, PickerHeader> s_headers = new();

		public object Convert(object value, Type targetType, object parameter, string language)
		{
			if (value is null || value == DependencyProperty.UnsetValue)
				return DependencyProperty.UnsetValue;

			return value is IPicker picker
				? s_headers.GetValue(picker, static key => new PickerHeader(key))
				: value;
		}

		public object ConvertBack(object value, Type targetType, object parameter, string language) =>
			throw new NotSupportedException();
	}
}
