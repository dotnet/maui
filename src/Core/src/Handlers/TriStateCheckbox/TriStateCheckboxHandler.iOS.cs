using System;
using Microsoft.Maui.Graphics;

namespace Microsoft.Maui.Handlers
{
	public partial class TriStateCheckboxHandler : ViewHandler<ITriStateCheckbox, MauiCheckBox>
	{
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
			platformView.SetManagedCheckBoxTint(null);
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

			var foreground = checkbox.Foreground;
			if (foreground is SolidPaint solid)
				platformView.SetManagedCheckBoxTint(solid.Color);
			else if (foreground is null)
				platformView.SetManagedCheckBoxTint(null);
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
