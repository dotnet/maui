#nullable enable
using System;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Data;
using Microsoft.UI.Xaml.Media;
using WGridLength = Microsoft.UI.Xaml.GridLength;
using WGridUnitType = Microsoft.UI.Xaml.GridUnitType;
using WThickness = Microsoft.UI.Xaml.Thickness;
using WVisibility = Microsoft.UI.Xaml.Visibility;

namespace Microsoft.Maui.Platform
{
	internal sealed partial class MauiPicker : ComboBox
	{
		static readonly DependencyProperty[] s_selectionPlacementProperties =
			[Grid.RowProperty, Grid.ColumnProperty, Grid.RowSpanProperty, Grid.ColumnSpanProperty, Canvas.ZIndexProperty];
		static readonly DependencyProperty[] s_canvasPlacementProperties =
			[Canvas.LeftProperty, Canvas.TopProperty, Canvas.ZIndexProperty];
		static readonly DependencyProperty[] s_wrapGridPlacementProperties =
			[VariableSizedWrapGrid.RowSpanProperty, VariableSizedWrapGrid.ColumnSpanProperty, Canvas.ZIndexProperty];
		// Canvas.ZIndex applies to children of all Panels.
		static readonly DependencyProperty[] s_panelPlacementProperties = [Canvas.ZIndexProperty];

		Panel? _selectionParent;
		Grid? _selectionHost;
		Border? _selectionSlot;
		ContentPresenter? _selectionPresenter;
		DependencyProperty[]? _selectionPlacementProperties;
		long[]? _selectionPlacementTokens;
		Border? _popupBorder;
		Border? _popupSlot;
		FrameworkElement? _popupContent;
		bool _clearButtonsEnabled;
		bool _showClearButtons;
		Style? _appliedImplicitComboBoxStyle;

		internal MauiPicker()
		{
			Loaded += OnLoaded;
			RegisterPropertyChangedCallback(StyleProperty, OnStyleChanged);
		}

		internal Button? ClearButton { get; private set; }
		internal Button? PopupClearButton { get; private set; }
		internal Action? ClearSelectionRequested { get; set; }

		internal void UpdateClearButtons(IPicker picker)
		{
			_clearButtonsEnabled = picker is IPickerClearButton { IsClearButtonVisible: true };
			_showClearButtons = picker.ShouldShowClearButton();

			if (!_clearButtonsEnabled)
			{
				RemoveClearButtons();
				return;
			}

			// Handler mappings can run before WinUI has resolved the control's theme template.
			if (!IsLoaded)
				return;

			ApplyTemplate();
			AddClearButtons();
			UpdateClearButtonVisibility();
		}

		void OnLoaded(object sender, RoutedEventArgs e)
		{
			ApplyScopedComboBoxStyle();

			if (!_clearButtonsEnabled)
				return;

			ApplyTemplate();
			AddClearButtons();
			UpdateClearButtonVisibility();
		}

		void OnStyleChanged(DependencyObject sender, DependencyProperty property)
		{
			var localStyle = ReadLocalValue(StyleProperty);
			// Once displaced, a saved wrapper can be assigned back as an explicit style.
			if (!ReferenceEquals(localStyle, _appliedImplicitComboBoxStyle))
				_appliedImplicitComboBoxStyle = null;

			if (!IsLoaded || localStyle != DependencyProperty.UnsetValue)
				return;

			// Let WinUI finish removing the explicit style before applying the fallback.
			DispatcherQueue.TryEnqueue(RestoreScopedComboBoxStyle);
		}

		void RestoreScopedComboBoxStyle()
		{
			if (IsLoaded && ReadLocalValue(StyleProperty) == DependencyProperty.UnsetValue)
				ApplyScopedComboBoxStyle();
		}

		void ApplyScopedComboBoxStyle()
		{
			// Defer the ComboBox fallback until Loaded so even an explicit assignment of the
			// application Style instance takes precedence on the first attachment.
			var localStyle = ReadLocalValue(StyleProperty);
			var isAppliedImplicitStyle = _appliedImplicitComboBoxStyle is not null &&
				ReferenceEquals(localStyle, _appliedImplicitComboBoxStyle);
			if (GetBindingExpression(StyleProperty) is not null ||
				(localStyle != DependencyProperty.UnsetValue && !isAppliedImplicitStyle))
			{
				_appliedImplicitComboBoxStyle = null;
				return;
			}

			DependencyObject? current = this;
			while (current is not null)
			{
				if (current is FrameworkElement element &&
					element.Resources.TryGetValue(typeof(ComboBox), out var comboBoxStyle) &&
					comboBoxStyle is Style style)
				{
					ApplyImplicitComboBoxStyle(style);
					return;
				}

				current = VisualTreeHelper.GetParent(current);
			}

			if (Application.Current?.Resources is { } resources &&
				resources.TryGetValue(typeof(ComboBox), out var applicationStyle) &&
				applicationStyle is Style fallback)
			{
				ApplyImplicitComboBoxStyle(fallback);
			}
			else if (isAppliedImplicitStyle)
			{
				_appliedImplicitComboBoxStyle = null;
				ClearValue(StyleProperty);
			}
		}

		void ApplyImplicitComboBoxStyle(Style style)
		{
			// Apply a framework-owned wrapper rather than the resource instance itself: an app that
			// later assigns that same resource Style explicitly is then still recognized as explicit.
			if (!ReferenceEquals(_appliedImplicitComboBoxStyle?.BasedOn, style))
				_appliedImplicitComboBoxStyle = new Style(typeof(ComboBox)) { BasedOn = style };

			if (!ReferenceEquals(ReadLocalValue(StyleProperty), _appliedImplicitComboBoxStyle))
				Style = _appliedImplicitComboBoxStyle;
		}

		internal void DisconnectClearButtons()
		{
			ClearSelectionRequested = null;
			_clearButtonsEnabled = false;
			RemoveClearButtons();
		}

		protected override void OnApplyTemplate()
		{
			RemoveClearButtons();
			base.OnApplyTemplate();

			if (_clearButtonsEnabled && IsLoaded)
			{
				AddClearButtons();
				UpdateClearButtonVisibility();
			}
		}

		void AddClearButtons()
		{
			if (ClearButton is not null)
				return;

			if (GetTemplateChild("ContentPresenter") is not ContentPresenter presenter)
			{
				throw new NotSupportedException(
					"Picker.IsClearButtonVisible requires a ComboBox template with a ContentPresenter named 'ContentPresenter'.");
			}

			if (presenter.Parent is not Panel parent)
			{
				throw new NotSupportedException(
					"Picker.IsClearButtonVisible requires the ComboBox template's ContentPresenter to be a child of a Panel.");
			}

			// RelativePanel constraints can reference the presenter itself from sibling elements.
			if (parent is RelativePanel)
			{
				throw new NotSupportedException(
					"Picker.IsClearButtonVisible does not support a ComboBox template with the ContentPresenter directly inside a RelativePanel.");
			}

			if (GetTemplateChild("PopupBorder") is not Border popupBorder)
			{
				throw new NotSupportedException(
					"Picker.IsClearButtonVisible requires a ComboBox template with a Border named 'PopupBorder'.");
			}

			if (popupBorder.Child is not FrameworkElement popupContent)
			{
				throw new NotSupportedException(
					"Picker.IsClearButtonVisible requires the ComboBox template's PopupBorder to have a FrameworkElement child.");
			}

			var clearButton = CreateClearButton("MauiPickerClearButton");
			clearButton.SetBinding(ForegroundProperty, new Binding { Source = this, Path = new PropertyPath(nameof(Foreground)) });
			var transparent = new SolidColorBrush(Microsoft.UI.Colors.Transparent);
			clearButton.Background = transparent;
			clearButton.BorderThickness = new WThickness(0);
			clearButton.Resources["ButtonBackground"] = transparent;
			clearButton.Resources["ButtonBackgroundPointerOver"] = transparent;
			clearButton.Resources["ButtonBackgroundPressed"] = transparent;
			clearButton.Resources["ButtonBackgroundDisabled"] = transparent;
			clearButton.Content = new FontIcon
			{
				FontFamily = new FontFamily("Segoe MDL2 Assets"),
				Glyph = "\uE10A",
				FontSize = 12
			};
			var popupButtonTemplate = (DataTemplate)Application.Current.Resources["PickerPopupClearButtonTemplate"];
			var popupClearButton = CreateClearButton("MauiPickerPopupClearButton", (Button)popupButtonTemplate.LoadContent());
			var selectionHost = new Grid();
			selectionHost.ColumnDefinitions.Add(new ColumnDefinition { Width = new WGridLength(1, WGridUnitType.Star) });
			selectionHost.ColumnDefinitions.Add(new ColumnDefinition { Width = WGridLength.Auto });

			var children = GetChildren(parent);
			var index = children.IndexOf(presenter);
			children.RemoveAt(index);
			// Place our wrapper in the new grid without writing to the template part's attached properties.
			var selectionSlot = new Border { Child = presenter };
			var selectionChildren = GetChildren(selectionHost);
			selectionChildren.Add(selectionSlot);
			Grid.SetColumn(clearButton, 1);
			selectionChildren.Add(clearButton);
			var placementProperties = parent switch
			{
				Grid => s_selectionPlacementProperties,
				Canvas => s_canvasPlacementProperties,
				VariableSizedWrapGrid => s_wrapGridPlacementProperties,
				_ => s_panelPlacementProperties
			};
			_selectionHost = selectionHost;
			_selectionPlacementProperties = placementProperties;
			_selectionPlacementTokens = new long[placementProperties.Length];
			DependencyPropertyChangedCallback updatePlacement = UpdateSelectionPlacement;
			for (int i = 0; i < placementProperties.Length; i++)
			{
				var property = placementProperties[i];
				_selectionPlacementTokens[i] = presenter.RegisterPropertyChangedCallback(property, updatePlacement);
				UpdateSelectionPlacement(presenter, property);
			}
			children.Insert(index, selectionHost);

			var popupHost = new Grid();
			popupHost.RowDefinitions.Add(new RowDefinition { Height = WGridLength.Auto });
			popupHost.RowDefinitions.Add(new RowDefinition { Height = new WGridLength(1, WGridUnitType.Star) });
			popupBorder.Child = null;
			var popupSlot = new Border { Child = popupContent };
			Grid.SetRow(popupSlot, 1);
			popupClearButton.HorizontalAlignment = HorizontalAlignment.Stretch;
			popupClearButton.Content = AutomationProperties.GetName(popupClearButton);
			var popupChildren = GetChildren(popupHost);
			popupChildren.Add(popupClearButton);
			popupChildren.Add(popupSlot);
			popupBorder.Child = popupHost;

			_selectionParent = parent;
			_selectionSlot = selectionSlot;
			_selectionPresenter = presenter;
			_popupBorder = popupBorder;
			_popupSlot = popupSlot;
			_popupContent = popupContent;
			ClearButton = clearButton;
			PopupClearButton = popupClearButton;
		}

		void UpdateSelectionPlacement(DependencyObject sender, DependencyProperty property) =>
			_selectionHost?.SetValue(property, sender.GetValue(property));

		Button CreateClearButton(string name, Button? button = null)
		{
			button ??= new Button();
			button.Name = name;
			button.Content = new SymbolIcon(Symbol.Cancel);
			button.MinWidth = 32;
			button.MinHeight = 32;
			button.Padding = new WThickness(4);
			button.VerticalAlignment = VerticalAlignment.Center;
			AutomationProperties.SetAutomationId(button, name);
			AutomationProperties.SetName(button, (string)Application.Current.Resources["PickerClearSelectionAutomationName"]);
			button.SetBinding(IsEnabledProperty, new Binding { Source = this, Path = new PropertyPath(nameof(IsEnabled)) });
			button.Click += OnClearButtonClicked;
			return button;
		}

		void UpdateClearButtonVisibility()
		{
			var visibility = _showClearButtons ? WVisibility.Visible : WVisibility.Collapsed;
			if (ClearButton is not null)
				ClearButton.Visibility = visibility;
			if (PopupClearButton is not null)
				PopupClearButton.Visibility = visibility;
		}

		void OnClearButtonClicked(object sender, RoutedEventArgs e)
		{
			if (!IsEnabled || !_showClearButtons)
				return;

			// Move focus before hiding the button, without closing or reopening the popup.
			Focus(FocusState.Programmatic);
			ClearSelectionRequested?.Invoke();
		}

		void RemoveClearButtons()
		{
			ReleaseButton(ClearButton);
			ReleaseButton(PopupClearButton);

			if (_selectionParent is not null && _selectionHost is not null && _selectionSlot is not null && _selectionPresenter is not null)
			{
				if (_selectionPlacementProperties is not null && _selectionPlacementTokens is not null)
				{
					for (int i = 0; i < _selectionPlacementProperties.Length; i++)
						_selectionPresenter.UnregisterPropertyChangedCallback(_selectionPlacementProperties[i], _selectionPlacementTokens[i]);
				}

				var children = GetChildren(_selectionParent);
				var index = children.IndexOf(_selectionHost);
				_selectionSlot.Child = null;
				children.RemoveAt(index);
				children.Insert(index, _selectionPresenter);
			}

			if (_popupBorder is not null && _popupSlot is not null && _popupContent is not null)
			{
				_popupSlot.Child = null;
				_popupBorder.Child = _popupContent;
			}

			ClearButton = null;
			PopupClearButton = null;
			_selectionParent = null;
			_selectionHost = null;
			_selectionSlot = null;
			_selectionPresenter = null;
			_selectionPlacementProperties = null;
			_selectionPlacementTokens = null;
			_popupBorder = null;
			_popupSlot = null;
			_popupContent = null;
		}

		void ReleaseButton(Button? button)
		{
			if (button is null)
				return;

			button.Click -= OnClearButtonClicked;
			button.ClearValue(IsEnabledProperty);
			button.ClearValue(ForegroundProperty);
		}

		static UIElementCollection GetChildren(Panel panel)
		{
			// Native template panels cannot be replaced with MauiPanel; access only during template setup/cleanup.
#pragma warning disable RS0030
			return panel.Children;
#pragma warning restore RS0030
		}
	}
}
