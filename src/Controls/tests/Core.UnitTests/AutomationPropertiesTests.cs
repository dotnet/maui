using System;
using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests
{
	public class AutomationPropertiesTests : BaseTestFixture
	{
		[Theory]
		[InlineData("GetName")]
		[InlineData("SetName")]
		[InlineData("GetHelpText")]
		[InlineData("SetHelpText")]
		[InlineData("GetLabeledBy")]
		[InlineData("SetLabeledBy")]
		public void LegacyAccessorsWarnWithoutErrorDuringDeprecation(string methodName)
		{
			var method = typeof(AutomationProperties).GetMethod(methodName);
			Assert.NotNull(method);
			var obsolete = Assert.Single(method.GetCustomAttributes(typeof(ObsoleteAttribute), inherit: false));
			Assert.False(Assert.IsType<ObsoleteAttribute>(obsolete).IsError);
		}

		[Fact]
		[Obsolete("Exercises retained AutomationProperties members for binary compatibility.")]
		public void LegacyAccessorsAndPropertyFieldsShareTheNativeValue()
		{
			var element = new Label();
			var source = new Label { Text = "Account" };

			element.SetBinding(AutomationProperties.NameProperty, new Binding(nameof(Label.Text), source: source));
			Assert.Equal("Account", AutomationProperties.GetName(element));
			Assert.Equal("Account", element.GetValue(AutomationProperties.LegacyNameProperty));

			element.SetValue(AutomationProperties.HelpTextProperty, "Legacy hint");
			Assert.Equal("Legacy hint", AutomationProperties.GetHelpText(element));
			AutomationProperties.SetHelpText(element, "Updated hint");
			Assert.Equal("Updated hint", element.GetValue(AutomationProperties.HelpTextProperty));
			element.ClearValue(AutomationProperties.HelpTextProperty);
			Assert.Null(AutomationProperties.GetHelpText(element));

			AutomationProperties.SetLabeledBy(element, source);
			Assert.Same(source, element.GetValue(AutomationProperties.LabeledByProperty));
			element.ClearValue(AutomationProperties.LabeledByProperty);
			Assert.Null(AutomationProperties.GetLabeledBy(element));

			var boundElement = new Label();
			var container = new ContentView { Content = source };
			boundElement.SetBinding(AutomationProperties.HelpTextProperty, new Binding(nameof(Label.Text), source: source));
			boundElement.SetBinding(AutomationProperties.LabeledByProperty, new Binding(nameof(ContentView.Content), source: container));
			Assert.Equal("Account", AutomationProperties.GetHelpText(boundElement));
			Assert.Equal("Account", boundElement.GetValue(AutomationProperties.LegacyHelpTextProperty));
			Assert.Same(source, AutomationProperties.GetLabeledBy(boundElement));
			Assert.Same(source, boundElement.GetValue(AutomationProperties.LegacyLabeledByProperty));
		}
	}
}
