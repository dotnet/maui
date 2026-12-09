using System;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using Microsoft.UI.Dispatching;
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
		readonly DispatcherQueue _dispatcher;
		INotifyPropertyChanged? _notifier;

		public HeaderObserver(TextBlock header)
		{
			_header = header;
			_dispatcher = header.DispatcherQueue;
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

		void OnUnloaded(object sender, RoutedEventArgs args)
		{
			if (!_header.IsLoaded)
				Unsubscribe();
		}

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
			var property = args.PropertyName;
			if (!string.IsNullOrEmpty(property) &&
				property is not (nameof(IPicker.Title) or nameof(IPicker.CharacterSpacing) or nameof(IPicker.TitleColor)))
				return;

			if (_dispatcher.HasThreadAccess)
				UpdateCurrentPicker();
			else
				_dispatcher.TryEnqueue(UpdateCurrentPicker);

			void UpdateCurrentPicker()
			{
				if (_header.IsLoaded && ReferenceEquals(sender, _notifier))
					UpdateHeader(property);
			}
		}

		void UpdateHeader(string? property = null)
		{
			// Read through IPicker so custom implementations do not need WinRT binding metadata.
			if (GetPicker(_header) is IPicker picker)
			{
				var all = string.IsNullOrEmpty(property);
				if (all || property == nameof(IPicker.Title))
					TemplatePropertyValues.Set(_header, TextBlock.TextProperty, picker.Title);
				if (all || property == nameof(IPicker.CharacterSpacing))
					TemplatePropertyValues.Set(_header, TextBlock.CharacterSpacingProperty, picker.CharacterSpacing.ToEm());
				if (all || property == nameof(IPicker.TitleColor))
					TemplatePropertyValues.Set(_header, TextBlock.ForegroundProperty, s_colorConverter.Convert(picker.TitleColor, typeof(Brush), "DefaultTextForegroundThemeBrush", string.Empty));
			}
			else
			{
				TemplatePropertyValues.Clear(_header, TextBlock.TextProperty);
				TemplatePropertyValues.Clear(_header, TextBlock.CharacterSpacingProperty);
				TemplatePropertyValues.Clear(_header, TextBlock.ForegroundProperty);
			}
		}
	}
}
