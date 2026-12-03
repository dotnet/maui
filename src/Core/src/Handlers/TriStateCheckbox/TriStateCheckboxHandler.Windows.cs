using System;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Microsoft.Maui.Handlers
{
	public partial class TriStateCheckboxHandler : ViewHandler<ITriStateCheckbox, CheckBox>
	{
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
			base.DisconnectHandler(platformView);
		}

		public static partial void MapIsChecked(ITriStateCheckboxHandler handler, ITriStateCheckbox checkbox)
		{
			if (handler.PlatformView is not CheckBox platformView)
			{
				return;
			}
			platformView.IsThreeState = true;
			platformView.IsChecked = checkbox.IsChecked;
		}

		public static partial void MapForeground(ITriStateCheckboxHandler handler, ITriStateCheckbox checkbox)
		{
			handler.PlatformView?.UpdateCheckBoxForeground(checkbox.Foreground, CheckBoxExtensions.TriStateTintColorResourceKeys);
		}

		void OnCheckedStateChanged(object sender, RoutedEventArgs e)
		{
			if (sender is not CheckBox platformView ||
				!ReferenceEquals(platformView, PlatformView) || VirtualView is not { } virtualView)
			{
				return;
			}

			if (virtualView.IsChecked != platformView.IsChecked)
			{
				virtualView.IsChecked = platformView.IsChecked;
			}

			// Coercion can reject mixed state without changing the managed value.
			if (ReferenceEquals(VirtualView, virtualView) && ReferenceEquals(PlatformView, platformView) &&
				platformView.IsChecked != virtualView.IsChecked)
			{
				UpdateValue(nameof(ITriStateCheckbox.IsChecked));
			}
		}

		void OnToggleRequested(object? sender, EventArgs e)
		{
			if (VirtualView is { IsEnabled: true } virtualView)
			{
				virtualView.Toggle();
			}
		}

		internal override bool PreventGestureBubbling => true;
	}
}
