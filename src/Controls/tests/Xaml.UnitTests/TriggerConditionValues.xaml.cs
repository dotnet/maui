using Microsoft.Maui.Graphics;
using Xunit;

namespace Microsoft.Maui.Controls.Xaml.UnitTests;

public partial class TriggerConditionValues : ContentPage
{
	public TriggerConditionValues() => InitializeComponent();

	[Collection("Xaml Inflation")]
	public class Tests
	{
		// The source generator converts Trigger and PropertyCondition values at build time, so PropertyCondition compares
		// them as they are. With runtime inflation a FontSize condition throws: FontSizeConverter needs a service provider.
		[Theory]
		[InlineData(XamlInflator.SourceGen)]
		internal void CompiledConditionValuesMatchTheirProperty(XamlInflator inflator)
		{
			var page = new TriggerConditionValues(inflator);

			var fontSizeCondition = (Trigger)page.fontSizeLabel.Triggers[0];
			Assert.Equal(40d, fontSizeCondition.Value);
			page.fontSizeLabel.FontSize = 40;
			Assert.Equal("on", page.fontSizeLabel.Text);

			Assert.Equal(Colors.Red, ((Trigger)page.colorLabel.Triggers[0]).Value);
			page.colorLabel.TextColor = Colors.Red;
			Assert.Equal("on", page.colorLabel.Text);

			page.multiLabel.FlowDirection = FlowDirection.RightToLeft;
			Assert.Equal("off", page.multiLabel.Text);
			page.multiLabel.Margin = new Thickness(1, 2);
			Assert.Equal("on", page.multiLabel.Text);
		}
	}
}
