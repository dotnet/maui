#nullable disable
using System;
using System.ComponentModel;
using System.Windows.Input;

namespace Microsoft.Maui.Controls.Platform
{
	internal partial class MenuItemCommand : ICommand
	{
		readonly MenuItem _menuItem;
		readonly PropertyChangedEventHandler _elementPropertyChanged;
		readonly WeakNotifyPropertyChangedProxy _elementPropertyChangedProxy;

		public MenuItemCommand(MenuItem item)
		{
			_menuItem = item;
			// The menu item outlives the platform controls rebuilt for it, so the native control owning this
			// command must control its lifetime; a strong subscription would keep every replaced command alive.
			_elementPropertyChanged = OnElementPropertyChanged;
			_elementPropertyChangedProxy = new WeakNotifyPropertyChangedProxy(_menuItem, _elementPropertyChanged);
		}

		~MenuItemCommand() => _elementPropertyChangedProxy?.Unsubscribe();

		public virtual bool CanExecute(object parameter)
		{
			return _menuItem.IsEnabled;
		}

		public event EventHandler CanExecuteChanged;

		public void Execute(object parameter)
		{
			((IMenuItemController)_menuItem).Activate();
		}

		void OnCanExecuteChanged()
		{
			EventHandler changed = CanExecuteChanged;
			if (changed != null)
				changed(this, EventArgs.Empty);
		}

		void OnElementPropertyChanged(object sender, PropertyChangedEventArgs e)
		{
			if (e.PropertyName == VisualElement.IsEnabledProperty.PropertyName)
				OnCanExecuteChanged();
		}
	}
}