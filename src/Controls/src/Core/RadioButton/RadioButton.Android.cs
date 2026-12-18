using AView = Android.Views.View;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Controls.Internals;
using AndroidX.AppCompat.Widget;

namespace Microsoft.Maui.Controls
{
	public partial class RadioButton
	{
		internal bool HasFallbackControlTemplate { get; private set; }

		bool HasResolvedControlTemplate() => HasFallbackControlTemplate || ResolveControlTemplate() is not null;

		internal ControlTemplate? UpdateFallbackControlTemplate(ControlTemplate? template)
		{
			// A templated native host needs a root, even when the bound template becomes null.
			HasFallbackControlTemplate = template is null
				&& TemplateUtilities.DisconnectRemovedViewsEnabled
				&& Handler is IRadioButtonHandler { PlatformView: ContentViewGroup };
			return HasFallbackControlTemplate ? DefaultTemplate : template;
		}

		public static void MapContent(RadioButtonHandler handler, RadioButton radioButton)
			=> MapContent((IRadioButtonHandler)handler, radioButton);

		public static void MapContent(IRadioButtonHandler handler, RadioButton radioButton)
		{
			if (radioButton.HasResolvedControlTemplate())
			{
				if (handler.PlatformView is ContentViewGroup vg && handler.MauiContext != null)
				{
					// Cleanup the old view when reused
					vg.RemoveAllViews();

					if (handler.VirtualView.PresentedContent is IView view)
						vg.AddView(view.ToPlatform(handler.MauiContext));
				}

				return;
			}

			RadioButtonHandler.MapContent(handler, radioButton);
			if ((radioButton.TextTransform is TextTransform.Lowercase or TextTransform.Uppercase) && !string.IsNullOrEmpty(radioButton.Content?.ToString()))
			{
				var platformRadioButton = RadioButtonHandler.GetPlatformRadioButton(handler);
				if (platformRadioButton is not null)
				{
					var transformedText = TextTransformUtilities.GetTransformedText(radioButton.Content.ToString(), radioButton.TextTransform);
					platformRadioButton.Text = transformedText;
				}
			}
		}

		static AView? CreatePlatformView(ViewHandler<IRadioButton, AView> radioButton)
		{
			// If someone is using a completely different type for IRadioButton
			if (radioButton.VirtualView is not RadioButton rb)
				return null;

			if (!rb.HasResolvedControlTemplate())
			{
				return null;
			}

			var viewGroup = new ContentViewGroup(radioButton.Context)
			{
				CrossPlatformLayout = radioButton.VirtualView
			};

			return viewGroup;
		}
	}
}
