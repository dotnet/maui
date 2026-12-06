using System;
using Android.Content.Res;
using Android.Graphics;
using Android.Graphics.Drawables;
using Google.Android.Material.CheckBox;
using Microsoft.Maui.Graphics;

namespace Microsoft.Maui.Handlers
{
	public partial class TriStateCheckboxHandler : ViewHandler<ITriStateCheckbox, MauiTriStateCheckBox>
	{
		ColorStateList? _defaultTint;
		PorterDuff.Mode? _defaultTintMode;
		ColorStateList? _appliedTint;
		Drawable? _defaultBackground;
		Drawable? _appliedBackground;
		bool _hasManagedBackground;

		protected override MauiTriStateCheckBox CreatePlatformView() =>
			new MauiTriStateCheckBox(MauiMaterialContextThemeWrapper.Create(Context));

		protected override void ConnectHandler(MauiTriStateCheckBox platformView)
		{
			base.ConnectHandler(platformView);
			platformView.CheckedStateChanged += OnCheckedStateChanged;
			platformView.ToggleRequested += OnToggleRequested;
		}

		protected override void DisconnectHandler(MauiTriStateCheckBox platformView)
		{
			platformView.CheckedStateChanged -= OnCheckedStateChanged;
			platformView.ToggleRequested -= OnToggleRequested;
			RestoreDefaultTint(platformView);
			RestoreDefaultBackground(platformView);
			base.DisconnectHandler(platformView);
		}

		public static partial void MapBackground(ITriStateCheckboxHandler handler, ITriStateCheckbox checkbox)
		{
			if (handler.PlatformView is not { } platformView)
				return;

			var paint = checkbox.Background;
			if (handler is TriStateCheckboxHandler triStateHandler)
			{
				if (paint.IsNullOrEmpty())
					triStateHandler.RestoreDefaultBackground(platformView);
				else
					triStateHandler.ApplyManagedBackground(platformView, paint);
			}
			else if (!paint.IsNullOrEmpty())
			{
				platformView.UpdateCheckBoxBackground(checkbox);
			}
		}

		void ApplyManagedBackground(MauiTriStateCheckBox platformView, Graphics.Paint? paint)
		{
			// Assign a separate drawable so a native ColorDrawable isn't mutated by SetBackgroundColor.
			var transparent = paint.IsTransparent();
			var background = transparent ? null : paint is SolidPaint { Color: { } color }
				? new ColorDrawable(color.ToPlatform())
				: paint.ToDrawable(platformView.Context);
			if (!transparent && background is null)
				return;

			var previous = _appliedBackground;
			var current = platformView.Background;
			if (!_hasManagedBackground || !Equals(current, previous))
				_defaultBackground = current;

			platformView.Background = background;
			_appliedBackground = background;
			_hasManagedBackground = true;
			previous?.Dispose();
		}

		void RestoreDefaultBackground(MauiTriStateCheckBox platformView)
		{
			if (!_hasManagedBackground)
				return;

			var background = _appliedBackground;
			if (Equals(platformView.Background, background))
				platformView.Background = _defaultBackground;

			_hasManagedBackground = false;
			_appliedBackground = null;
			_defaultBackground = null;
			background?.Dispose();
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
				triStateHandler.ApplyManagedTint(platformView, solid.Color);
			}
			else if (foreground is null)
			{
				triStateHandler.RestoreDefaultTint(platformView);
			}
		}

		void ApplyManagedTint(MauiTriStateCheckBox platformView, Graphics.Color color)
		{
			var tint = platformView.ButtonTintList;
			var mode = platformView.ButtonTintMode;
			if (_appliedTint is null || !Equals(tint, _appliedTint))
				_defaultTint = tint;
			if (_appliedTint is null || !Equals(mode, PorterDuff.Mode.SrcIn))
				_defaultTintMode = mode;

			_appliedTint = ColorStateListExtensions.CreateCheckBox(color.ToPlatform());
			platformView.ButtonTintList = _appliedTint;
			platformView.ButtonTintMode = PorterDuff.Mode.SrcIn;
		}

		void RestoreDefaultTint(MauiTriStateCheckBox platformView)
		{
			if (_appliedTint is null)
				return;

			if (Equals(platformView.ButtonTintList, _appliedTint))
				platformView.ButtonTintList = _defaultTint;
			if (Equals(platformView.ButtonTintMode, PorterDuff.Mode.SrcIn))
				platformView.ButtonTintMode = _defaultTintMode;
			_appliedTint = null;
			_defaultTint = null;
			_defaultTintMode = null;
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
