using System;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Data;

namespace Microsoft.Maui.Handlers
{
	public partial class TriStateCheckboxHandler : ViewHandler<ITriStateCheckbox, CheckBox>
	{
		object? _originalThreeState;
		bool _setThreeState;

		protected override CheckBox CreatePlatformView()
		{
			var checkBox = new MauiTriStateCheckBox();
			CheckBoxHandler.AdjustCheckBoxForNoText(checkBox);
			return checkBox;
		}

		protected override void ConnectHandler(CheckBox platformView)
		{
			base.ConnectHandler(platformView);
			platformView.Checked += OnCheckedStateChanged;
			platformView.Unchecked += OnCheckedStateChanged;
			platformView.Indeterminate += OnCheckedStateChanged;
			if (platformView is MauiTriStateCheckBox triState)
			{
				triState.ToggleRequested += OnToggleRequested;
			}
		}

		protected override void DisconnectHandler(CheckBox platformView)
		{
			platformView.Checked -= OnCheckedStateChanged;
			platformView.Unchecked -= OnCheckedStateChanged;
			platformView.Indeterminate -= OnCheckedStateChanged;
			if (platformView is MauiTriStateCheckBox triState)
			{
				triState.ToggleRequested -= OnToggleRequested;
			}
			var property = CheckBox.IsThreeStateProperty;
			if (_setThreeState && platformView.GetBindingExpression(property) is null &&
				platformView.ReadLocalValue(property) is true)
			{
				if (_originalThreeState is Binding binding)
					platformView.SetBinding(property, binding);
				else if (_originalThreeState is null || _originalThreeState == DependencyProperty.UnsetValue)
					platformView.ClearValue(property);
				else
					platformView.SetValue(property, _originalThreeState);
			}
			_setThreeState = false;
			_originalThreeState = null;
			platformView.UpdateTriStateCheckBoxForeground(null);
			base.DisconnectHandler(platformView);
		}

		public static partial void MapIsChecked(ITriStateCheckboxHandler handler, ITriStateCheckbox checkbox)
		{
			if (((IElementHandler)handler).PlatformView is not CheckBox platformView)
			{
				return;
			}
			if (!platformView.IsThreeState)
			{
				if (handler is TriStateCheckboxHandler triStateHandler)
				{
					var property = CheckBox.IsThreeStateProperty;
					triStateHandler._originalThreeState = platformView.GetBindingExpression(property)?.ParentBinding
						?? platformView.ReadLocalValue(property);
					triStateHandler._setThreeState = true;
				}
				platformView.IsThreeState = true;
			}
			platformView.IsChecked = checkbox.IsChecked;
		}

		public static partial void MapForeground(ITriStateCheckboxHandler handler, ITriStateCheckbox checkbox)
		{
			if (((IElementHandler)handler).PlatformView is CheckBox platformView)
				platformView.UpdateTriStateCheckBoxForeground(checkbox.Foreground);
		}

		void OnCheckedStateChanged(object sender, RoutedEventArgs e)
		{
			var handler = (IElementHandler)this;
			if (sender is not CheckBox platformView ||
				!ReferenceEquals(platformView, handler.PlatformView) || handler.VirtualView is not ITriStateCheckbox virtualView)
			{
				return;
			}

			if (virtualView.IsChecked != platformView.IsChecked)
			{
				virtualView.IsChecked = platformView.IsChecked;
			}

			// Coercion can reject mixed state without changing the managed value.
			if (ReferenceEquals(handler.VirtualView, virtualView) && ReferenceEquals(handler.PlatformView, platformView) &&
				platformView.IsChecked != virtualView.IsChecked)
			{
				UpdateValue(nameof(ITriStateCheckbox.IsChecked));
			}
		}

		void OnToggleRequested(object? sender, EventArgs e)
		{
			var handler = (IElementHandler)this;
			if (ReferenceEquals(sender, handler.PlatformView) &&
				handler.VirtualView is ITriStateCheckbox { IsEnabled: true } virtualView)
			{
				virtualView.Toggle();
			}
		}

		internal override bool PreventGestureBubbling => true;
	}
}
