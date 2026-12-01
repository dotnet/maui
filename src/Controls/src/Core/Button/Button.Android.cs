#nullable disable
using System;
using System.Collections.Generic;
using System.Text;
using Microsoft.Maui.Controls.Platform;
using Microsoft.Maui.Controls.PlatformConfiguration.AndroidSpecific;

namespace Microsoft.Maui.Controls
{
	public partial class Button
	{
		public static void MapText(IButtonHandler handler, Button button)
		{
			handler.PlatformView?.UpdateText(button);
			var buttonHandler = handler as ButtonHandler;
			if (button.HasTextAlignment(HorizontalTextAlignmentProperty) || buttonHandler?.OwnsHorizontalTextAlignment == true)
				handler.UpdateValue(nameof(HorizontalTextAlignment));
			if (button.HasTextAlignment(VerticalTextAlignmentProperty) || buttonHandler?.OwnsVerticalTextAlignment == true)
				handler.UpdateValue(nameof(VerticalTextAlignment));
		}

		public static void MapText(ButtonHandler handler, Button button) =>
			MapText((IButtonHandler)handler, button);

		public static void MapLineBreakMode(IButtonHandler handler, Button button)
		{
			handler.PlatformView?.UpdateLineBreakMode(button);
		}

		public static void MapRippleColor(IButtonHandler handler, Button button)
		{
			var color = button?.OnThisPlatform()?.GetRippleColor();
			handler.PlatformView?.UpdateRippleColor(color);
		}
	}
}
