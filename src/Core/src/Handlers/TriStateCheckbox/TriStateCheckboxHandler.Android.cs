using System;
using Android.Content.Res;
using Android.Graphics;
using Google.Android.Material.CheckBox;
using Microsoft.Maui.Graphics;

namespace Microsoft.Maui.Handlers
{
	public partial class TriStateCheckboxHandler : ViewHandler<ITriStateCheckbox, MauiTriStateCheckBox>
	{
		ColorStateList? _defaultTint;
		PorterDuff.Mode? _defaultTintMode;
		bool _hasManagedTint;

		protected override MauiTriStateCheckBox CreatePlatformView() =>
			new MauiTriStateCheckBox(MauiMaterialContextThemeWrapper.Create(Context));

		protected override void ConnectHandler(MauiTriStateCheckBox platformView)
		{
			base.ConnectHandler(platformView);
			_defaultTint = platformView.ButtonTintList;
			_defaultTintMode = platformView.ButtonTintMode;
			platformView.CheckedStateChanged += OnCheckedStateChanged;
			platformView.ToggleRequested += OnToggleRequested;
		}

		protected override void DisconnectHandler(MauiTriStateCheckBox platformView)
		{
			platformView.CheckedStateChanged -= OnCheckedStateChanged;
			platformView.ToggleRequested -= OnToggleRequested;
			RestoreDefaultTint(platformView);
			_defaultTint = null;
			_defaultTintMode = null;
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
			if (handler.PlatformView is not MauiTriStateCheckBox platformView)
				return;

			var foreground = checkbox.Foreground;
			if (handler is not TriStateCheckboxHandler triStateHandler)
			{
				platformView.UpdateCheckBoxForeground(foreground);
			}
			else if (foreground is SolidPaint solid)
			{
				triStateHandler._hasManagedTint = true;
				platformView.ButtonTintList = ColorStateListExtensions.CreateCheckBox(solid.Color.ToPlatform());
				platformView.ButtonTintMode = PorterDuff.Mode.SrcIn;
			}
			else if (foreground is null)
			{
				triStateHandler.RestoreDefaultTint(platformView);
			}
		}

		void RestoreDefaultTint(MauiTriStateCheckBox platformView)
		{
			if (!_hasManagedTint)
				return;

			platformView.ButtonTintList = _defaultTint;
			platformView.ButtonTintMode = _defaultTintMode;
			_hasManagedTint = false;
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
