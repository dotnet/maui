using System.Threading.Tasks;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform;
using Microsoft.Maui.Resources;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Markup;
using Xunit;
using WButton = Microsoft.UI.Xaml.Controls.Button;

namespace Microsoft.Maui.DeviceTests
{
	[Category("Stepper")]
	public class StepperAccessibilityTests : ControlsHandlerTestBase
	{
		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task ButtonsExposeDescriptiveNamesAndPreserveCustomNames(bool customTemplate)
		{
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers => handlers.AddHandler<Stepper, StepperHandler>()));
			await CreateHandlerAndAddToWindow<StepperHandler>(new Stepper { Value = 2, Maximum = 10 }, handler =>
			{
				var native = handler.PlatformView;
				if (customTemplate)
				{
					native.Template = (Microsoft.UI.Xaml.Controls.ControlTemplate)XamlReader.Load("""
						<ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
						  <StackPanel Orientation="Horizontal">
						    <Button x:Name="Minus" Content="-" AutomationProperties.Name="Decrease rating" />
						    <Button x:Name="Plus" Content="+" AutomationProperties.Name="Increase rating" />
						  </StackPanel>
						</ControlTemplate>
						""");
				}
				native.ApplyTemplate();
				var plus = native.GetDescendantByName<WButton>("Plus");
				var minus = native.GetDescendantByName<WButton>("Minus");
				Assert.NotNull(plus);
				Assert.NotNull(minus);
				Assert.Equal(customTemplate ? "Increase rating" : AccessibilityResources.StepperIncreaseValue,
					FrameworkElementAutomationPeer.CreatePeerForElement(plus).GetName());
				Assert.Equal(customTemplate ? "Decrease rating" : AccessibilityResources.StepperDecreaseValue,
					FrameworkElementAutomationPeer.CreatePeerForElement(minus).GetName());
			});
		}
	}
}
