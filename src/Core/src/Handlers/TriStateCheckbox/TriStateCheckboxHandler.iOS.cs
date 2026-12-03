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
				UsesManagedToggle = true,
			};
		}

		protected override void ConnectHandler(MauiCheckBox platformView)
		{
			base.ConnectHandler(platformView);
			platformView.ToggleRequested += OnToggleRequested;
		}

		protected override void DisconnectHandler(MauiCheckBox platformView)
		{
			base.DisconnectHandler(platformView);
			platformView.ToggleRequested -= OnToggleRequested;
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
			handler.PlatformView?.UpdateCheckBoxForeground(checkbox.Foreground);
		}

		public override Size GetDesiredSize(double widthConstraint, double heightConstraint) =>
			CheckBoxHandler.ApplyMinimumSize(base.GetDesiredSize(widthConstraint, heightConstraint), widthConstraint, heightConstraint, MinimumSize);

		void OnToggleRequested(object? sender, EventArgs e)
		{
			if (VirtualView is { IsEnabled: true } virtualView)
			{
				virtualView.Toggle();
			}
		}
	}
}
