#nullable disable
using System;
using System.Collections.Generic;
using System.Text;
using Microsoft.Maui.Controls.Compatibility;
using Microsoft.Maui.Controls.Platform;
using Microsoft.Maui.Handlers;

namespace Microsoft.Maui.Controls
{
	public partial class Button
	{
		// IButton does not include the ContentType property, so we map it here to handle Image Positioning

		internal new static void RemapForControls() =>
			PropertyMapper.RegisterFrameworkMappings(ButtonHandler.Mapper, RemapPropertiesForControls);

		static void RemapPropertiesForControls(IPropertyMapper<IButton, IButtonHandler> mapper)
		{
			mapper.ReplaceMapping<Button, IButtonHandler>(nameof(ContentLayout), MapContentLayout);
#if IOS
			mapper.ReplaceMapping<Button, IButtonHandler>(nameof(Padding), MapPadding);
			mapper.ReplaceMapping<Button, IButtonHandler>(nameof(BorderWidth), MapBorderWidth);
#endif
#if ANDROID
			mapper.ReplaceMapping<Button, IButtonHandler>(PlatformConfiguration.AndroidSpecific.Button.RippleColorProperty.PropertyName, MapRippleColor);
			mapper.AppendToMapping<Button, IButtonHandler>(nameof(Background), MapRippleColor);
#endif
#if WINDOWS
			mapper.ReplaceMapping<Button, IButtonHandler>(nameof(ImageSource), MapImageSource);
#endif
			mapper.ReplaceMapping<Button, IButtonHandler>(nameof(Text), MapText);

			mapper.ReplaceMapping<Button, IButtonHandler>(nameof(TextTransform), MapText);
			mapper.ReplaceMapping<Button, IButtonHandler>(nameof(Button.LineBreakMode), MapLineBreakMode);
		}

		/// <summary>
		/// Maps the abstract <see cref="ContentLayout"/> property to the platform implementation.
		/// </summary>
		/// <param name="handler">The handler associated to this control.</param>
		/// <param name="button">The abstract control that is being mapped.</param>
		public static void MapContentLayout(IButtonHandler handler, Button button)
		{
			handler.PlatformView.UpdateContentLayout(button);
		}

		public static void MapContentLayout(ButtonHandler handler, Button button) =>
			MapContentLayout((IButtonHandler)handler, button);
	}
}
