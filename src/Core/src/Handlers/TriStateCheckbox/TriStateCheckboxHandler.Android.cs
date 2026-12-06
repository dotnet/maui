using System;
using Google.Android.Material.CheckBox;

namespace Microsoft.Maui.Handlers
{
	public partial class TriStateCheckboxHandler : ViewHandler<ITriStateCheckbox, MaterialCheckBox>
	{
		protected override MaterialCheckBox CreatePlatformView() =>
			new MauiTriStateCheckBox(MauiMaterialContextThemeWrapper.Create(Context));

		protected override void ConnectHandler(MaterialCheckBox platformView)
		{
			base.ConnectHandler(platformView);
			platformView.CheckedStateChanged += OnCheckedStateChanged;
			if (platformView is MauiTriStateCheckBox triState)
			{
				triState.ToggleRequested += OnToggleRequested;
			}
		}

		protected override void DisconnectHandler(MaterialCheckBox platformView)
		{
			platformView.CheckedStateChanged -= OnCheckedStateChanged;
			if (platformView is MauiTriStateCheckBox triState)
			{
				triState.ToggleRequested -= OnToggleRequested;
			}
			base.DisconnectHandler(platformView);
		}

		public static partial void MapBackground(ITriStateCheckboxHandler handler, ITriStateCheckbox checkbox)
		{
			handler.PlatformView?.UpdateCheckBoxBackground(checkbox);
		}

		public static partial void MapIsChecked(ITriStateCheckboxHandler handler, ITriStateCheckbox checkbox)
		{
			if (handler.PlatformView is not MaterialCheckBox platformView)
			{
				return;
			}
			platformView.CheckedState = GetPlatformCheckedState(checkbox.IsChecked);
		}

		public static partial void MapForeground(ITriStateCheckboxHandler handler, ITriStateCheckbox checkbox)
		{
			handler.PlatformView?.UpdateCheckBoxForeground(checkbox.Foreground);
		}

		static int GetPlatformCheckedState(bool? state) => state switch
		{
			true => MaterialCheckBox.StateChecked,
			false => MaterialCheckBox.StateUnchecked,
			null => MaterialCheckBox.StateIndeterminate,
		};

		void OnCheckedStateChanged(object? sender, EventArgs e)
		{
			var handler = (IElementHandler)this;
			if (sender is not MaterialCheckBox platformView ||
				!ReferenceEquals(platformView, handler.PlatformView) || handler.VirtualView is not ITriStateCheckbox virtualView)
			{
				return;
			}

			bool? state = platformView.CheckedState switch
			{
				MaterialCheckBox.StateChecked => true,
				MaterialCheckBox.StateIndeterminate => null,
				_ => false,
			};
			if (virtualView.IsChecked != state)
			{
				virtualView.IsChecked = state;
			}

			// Coercion can reject mixed state without changing the managed value.
			if (ReferenceEquals(handler.VirtualView, virtualView) && ReferenceEquals(handler.PlatformView, platformView) &&
				platformView.CheckedState != GetPlatformCheckedState(virtualView.IsChecked))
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
	}
}
