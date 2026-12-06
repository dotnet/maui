using System;
using Microsoft.Maui.Graphics;

namespace Microsoft.Maui.Handlers
{
	public partial class TriStateCheckboxHandler : ViewHandler<ITriStateCheckbox, MauiCheckBox>
	{
		Color? _defaultTint;
		bool _hasManagedTint;

		protected virtual float MinimumSize => 44f;

		protected override MauiCheckBox CreatePlatformView()
		{
			return new MauiCheckBox
			{
				MinimumViewSize = MinimumSize,
			};
		}

		protected override void ConnectHandler(MauiCheckBox platformView)
		{
			base.ConnectHandler(platformView);
			platformView.UsesManagedToggle = true;
			platformView.ToggleRequested += OnToggleRequested;
		}

		protected override void DisconnectHandler(MauiCheckBox platformView)
		{
			platformView.ToggleRequested -= OnToggleRequested;
			platformView.UsesManagedToggle = false;
			platformView.IsIndeterminate = false;
			RestoreDefaultTint(platformView);
			base.DisconnectHandler(platformView);
		}

		public static partial void MapIsChecked(ITriStateCheckboxHandler handler, ITriStateCheckbox checkbox)
		{
			if (handler.PlatformView is not MauiCheckBox platformView)
			{
				return;
			}
			platformView.IsChecked = checkbox.IsChecked == true;
			platformView.IsIndeterminate = checkbox.IsChecked is null;
		}

		public static partial void MapForeground(ITriStateCheckboxHandler handler, ITriStateCheckbox checkbox)
		{
			if (handler.PlatformView is not MauiCheckBox platformView)
				return;

			if (handler is not TriStateCheckboxHandler triStateHandler)
			{
				platformView.UpdateCheckBoxForeground(checkbox.Foreground);
			}
			else if (checkbox.Foreground is SolidPaint solid)
			{
				if (!triStateHandler._hasManagedTint)
					triStateHandler._defaultTint = platformView.CheckBoxTintColor;
				triStateHandler._hasManagedTint = true;
				platformView.CheckBoxTintColor = solid.Color;
			}
			else if (checkbox.Foreground is null)
			{
				triStateHandler.RestoreDefaultTint(platformView);
			}
		}

		void RestoreDefaultTint(MauiCheckBox platformView)
		{
			if (!_hasManagedTint)
				return;

			platformView.CheckBoxTintColor = _defaultTint;
			_defaultTint = null;
			_hasManagedTint = false;
		}

		public override Size GetDesiredSize(double widthConstraint, double heightConstraint) =>
			CheckBoxHandler.ApplyMinimumSize(base.GetDesiredSize(widthConstraint, heightConstraint), widthConstraint, heightConstraint, MinimumSize);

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
