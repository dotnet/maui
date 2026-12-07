using System;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Microsoft.Maui.Platform;

internal sealed partial class MauiComboBoxHeader : DependencyObject
{
	public static readonly DependencyProperty PickerProperty =
		DependencyProperty.RegisterAttached("Picker", typeof(object), typeof(MauiComboBoxHeader), new PropertyMetadata(null, OnPickerChanged));

	static readonly ConditionalWeakTable<TextBlock, HeaderObserver> s_observers = new();

	public static IPicker? GetPicker(DependencyObject target) => target.GetValue(PickerProperty) as IPicker;

	public static void SetPicker(DependencyObject target, IPicker? value) => target.SetValue(PickerProperty, value);

	static void OnPickerChanged(DependencyObject target, DependencyPropertyChangedEventArgs args) =>
		s_observers.GetValue((TextBlock)target, static header => new HeaderObserver(header)).UpdatePicker();

	sealed class HeaderObserver
	{
		static readonly ColorConverter s_colorConverter = new();
		readonly TextBlock _header;
		INotifyPropertyChanged? _notifier;

		public HeaderObserver(TextBlock header)
		{
			_header = header;
			header.Loaded += OnLoaded;
			header.Unloaded += OnUnloaded;
		}

		public void UpdatePicker()
		{
			Unsubscribe();
			if (_header.IsLoaded)
				Subscribe();
			UpdateHeader();
		}

		void OnLoaded(object sender, RoutedEventArgs args)
		{
			Subscribe();
			UpdateHeader();
		}

		void OnUnloaded(object sender, RoutedEventArgs args) => Unsubscribe();

		void Subscribe()
		{
			if (_notifier is null && GetPicker(_header) is INotifyPropertyChanged notifier)
			{
				_notifier = notifier;
				_notifier.PropertyChanged += OnPickerPropertyChanged;
			}
		}

		void Unsubscribe()
		{
			if (_notifier is not null)
			{
				_notifier.PropertyChanged -= OnPickerPropertyChanged;
				_notifier = null;
			}
		}

		void OnPickerPropertyChanged(object? sender, PropertyChangedEventArgs args)
		{
			if (string.IsNullOrEmpty(args.PropertyName) ||
				args.PropertyName is nameof(IPicker.Title) or nameof(IPicker.CharacterSpacing) or nameof(IPicker.TitleColor))
			{
				UpdateHeader();
			}
		}

		void UpdateHeader()
		{
			// Read through IPicker so custom implementations do not need WinRT binding metadata.
			if (GetPicker(_header) is IPicker picker)
			{
				_header.Text = picker.Title;
				_header.CharacterSpacing = picker.CharacterSpacing.ToEm();
				_header.Foreground = (Brush)s_colorConverter.Convert(picker.TitleColor, typeof(Brush), "DefaultTextForegroundThemeBrush", string.Empty);
			}
			else
			{
				_header.ClearValue(TextBlock.TextProperty);
				_header.ClearValue(TextBlock.CharacterSpacingProperty);
				_header.ClearValue(TextBlock.ForegroundProperty);
			}
		}
	}
}
