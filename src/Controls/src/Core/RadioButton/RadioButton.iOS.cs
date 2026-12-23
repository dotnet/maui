#nullable disable
namespace Microsoft.Maui.Controls
{
	public partial class RadioButton
	{
		public static void MapContent(RadioButtonHandler handler, RadioButton radioButton)
			=> MapContent((IRadioButtonHandler)handler, radioButton);

		public static void MapContent(IRadioButtonHandler handler, RadioButton radioButton)
		{
			if (!radioButton.HasResolvedControlTemplate())
			{
				if (!TemplateUtilities.DisconnectRemovedViewsEnabled)
					radioButton.ControlTemplate = DefaultTemplate;
				else if (radioButton.UpdateFallbackControlTemplate(null) is { } template)
					TemplateUtilities.ApplyControlTemplate(radioButton, template, null, null);
			}

			RadioButtonHandler.MapContent(handler, radioButton);
		}
	}
}