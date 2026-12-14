#nullable disable
using System;
using System.Text;
using Microsoft.Maui.Controls.Compatibility;
using Microsoft.Maui.Controls.Platform;
using Microsoft.Maui.Handlers;

namespace Microsoft.Maui.Controls
{
	public partial class Button : IButtonTextAlignment
	{
		// IButton does not include the ContentType property, so we map it here to handle Image Positioning
		static readonly OneTimeInitializationAction s_remappedForControls = new(RemapForControlsOnce);
		internal override void RemapForControls()
		{
			base.RemapForControls();
			s_remappedForControls.InvokeOnce();
		}

		static void RemapForControlsOnce()
		{
			ButtonHandler.Mapper.ReplaceMappingForControls<Button, IButtonHandler>(nameof(ContentLayout), MapContentLayout);
#if IOS
			ButtonHandler.Mapper.ReplaceMappingForControls<Button, IButtonHandler>(nameof(Padding), MapPadding);
			ButtonHandler.Mapper.ReplaceMappingForControls<Button, IButtonHandler>(nameof(BorderWidth), MapBorderWidth);
#endif
#if ANDROID
			ButtonHandler.Mapper.ReplaceMappingForControls<Button, IButtonHandler>(PlatformConfiguration.AndroidSpecific.Button.RippleColorProperty.PropertyName, MapRippleColor);
			ButtonHandler.Mapper.AppendToMappingForControls<Button, IButtonHandler>(nameof(Background), MapRippleColor);
#endif
#if WINDOWS
			ButtonHandler.Mapper.ReplaceMappingForControls<Button, IButtonHandler>(nameof(ImageSource), MapImageSource);
#endif
			ButtonHandler.Mapper.ReplaceMappingForControls<Button, IButtonHandler>(nameof(Text), MapText);

			ButtonHandler.Mapper.ReplaceMappingForControls<Button, IButtonHandler>(nameof(TextTransform), MapText);
			ButtonHandler.Mapper.ReplaceMappingForControls<Button, IButtonHandler>(nameof(Button.LineBreakMode), MapLineBreakMode);
			RemapTextAlignment(ButtonHandler.Mapper);
		}

		internal static void RemapTextAlignment(IPropertyMapper<IButton, IButtonHandler> mapper)
		{
			mapper.ModifyMappingForControls<IButton, IButtonHandler>(nameof(HorizontalTextAlignment), (handler, view, previous) =>
			{
				if (view is not Button button)
				{
					// A reused handler can be rebound to a non-Controls IButton; release the alignment it owns.
					ReleaseOwnedTextAlignment(handler, horizontal: true);
					previous?.Invoke(handler, view);
					return;
				}

				if (handler is ButtonHandler buttonHandler)
					MapHorizontalTextAlignment(buttonHandler, button);

				if (handler is not ButtonHandler || !button.HasTextAlignment(HorizontalTextAlignmentProperty))
					previous?.Invoke(handler, button);
			}, keepInheritedMappingLive: true);
			mapper.ModifyMappingForControls<IButton, IButtonHandler>(nameof(VerticalTextAlignment), (handler, view, previous) =>
			{
				if (view is not Button button)
				{
					ReleaseOwnedTextAlignment(handler, horizontal: false);
					previous?.Invoke(handler, view);
					return;
				}

				if (handler is ButtonHandler buttonHandler)
					MapVerticalTextAlignment(buttonHandler, button);

				if (handler is not ButtonHandler || !button.HasTextAlignment(VerticalTextAlignmentProperty))
					previous?.Invoke(handler, button);
			}, keepInheritedMappingLive: true);
		}

		static void ReleaseOwnedTextAlignment(IButtonHandler handler, bool horizontal)
		{
#if ANDROID || IOS || MACCATALYST || WINDOWS
			if (handler is not ButtonHandler buttonHandler)
				return;

#if IOS || MACCATALYST
			if (horizontal && ((IElementHandler)buttonHandler).PlatformView is UIKit.UIButton platformView)
				buttonHandler.RestoreLegacyAlignmentInsets(platformView);
#endif
			if (horizontal && buttonHandler.OwnsHorizontalTextAlignment)
				buttonHandler.UpdateHorizontalTextAlignment(null);
			else if (!horizontal && buttonHandler.OwnsVerticalTextAlignment)
				buttonHandler.UpdateVerticalTextAlignment(null);
#endif
		}

		bool HasTextAlignment(BindableProperty property) =>
			!string.IsNullOrEmpty(Text) && IsSetExplicitly(property);

		bool IButtonTextAlignment.HasHorizontalTextAlignment => HasTextAlignment(HorizontalTextAlignmentProperty);
		bool IButtonTextAlignment.HasVerticalTextAlignment => HasTextAlignment(VerticalTextAlignmentProperty);

#if ANDROID || IOS || MACCATALYST || WINDOWS
		static void UpdateTextAlignmentAfterTextChange(IButtonHandler handler, Button button)
		{
			// Revisit a managed override even when the new text is empty so it can be restored.
			var buttonHandler = handler as ButtonHandler;
			if (button.HasTextAlignment(HorizontalTextAlignmentProperty) || buttonHandler?.OwnsHorizontalTextAlignment == true)
				handler.UpdateValue(nameof(HorizontalTextAlignment));
			if (button.HasTextAlignment(VerticalTextAlignmentProperty) || buttonHandler?.OwnsVerticalTextAlignment == true)
				handler.UpdateValue(nameof(VerticalTextAlignment));
		}
#endif

		/// <summary>Maps the horizontal text alignment without changing the vertical text alignment.</summary>
		/// <param name="handler">The built-in button handler or a subclass.</param>
		/// <param name="button">The button whose horizontal text alignment is being updated.</param>
		public static void MapHorizontalTextAlignment(ButtonHandler handler, Button button)
		{
#if ANDROID || IOS || MACCATALYST || WINDOWS
			handler.UpdateHorizontalTextAlignment(
				button.HasTextAlignment(HorizontalTextAlignmentProperty)
					? button.HorizontalTextAlignment : null);
#endif
		}

		/// <summary>Maps the vertical text alignment without changing the horizontal text alignment.</summary>
		/// <param name="handler">The built-in button handler or a subclass.</param>
		/// <param name="button">The button whose vertical text alignment is being updated.</param>
		public static void MapVerticalTextAlignment(ButtonHandler handler, Button button)
		{
#if ANDROID || IOS || MACCATALYST || WINDOWS
			handler.UpdateVerticalTextAlignment(
				button.HasTextAlignment(VerticalTextAlignmentProperty)
					? button.VerticalTextAlignment : null);
#endif
		}

		/// <summary>
		/// Maps the abstract <see cref="ContentLayout"/> property to the platform implementation.
		/// </summary>
		/// <param name="handler">The handler associated to this control.</param>
		/// <param name="button">The abstract control that is being mapped.</param>
		public static void MapContentLayout(IButtonHandler handler, Button button)
		{
			if (handler.PlatformView is not { } platformView)
				return;

#if IOS || MACCATALYST
			MapConfiguredImageLayout(handler, platformView, button);
#endif
			platformView.UpdateContentLayout(button);
		}

		public static void MapContentLayout(ButtonHandler handler, Button button) =>
			MapContentLayout((IButtonHandler)handler, button);
	}
}
