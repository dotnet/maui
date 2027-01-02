using System;
using System.Threading.Tasks;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.StyleSheets;
using Microsoft.Maui.Controls.Handlers;
using Microsoft.Maui.Graphics;
using Xunit;

namespace Microsoft.Maui.DeviceTests
{
	[Category(TestCategory.StyleSheet)]
	public class StyleSheetTests : ControlsHandlerTestBase
	{
		const string EnhancedCssSwitch = "Microsoft.Maui.RuntimeFeature.IsEnhancedCssEnabled";

		static BoxView CreateStyledBoxView(string css)
		{
			var boxView = new BoxView { HeightRequest = 100, WidthRequest = 100 };
			boxView.Resources.Add(StyleSheet.FromString(css));
			return boxView;
		}

		[Fact(DisplayName = "CSS background-color reaches the platform view")]
		public async Task CssBackgroundColorReachesThePlatformView()
		{
			var boxView = CreateStyledBoxView("boxview { background-color: #FF0000; }");

			Assert.Equal(Colors.Red, boxView.BackgroundColor);
			await ValidateHasColor(boxView, Colors.Red, typeof(BoxViewHandler));
		}

		[Fact(DisplayName = "Enhanced CSS variables and :disabled reach the platform view")]
		public async Task EnhancedCssVariablesAndStatesReachThePlatformView()
		{
			AppContext.TryGetSwitch(EnhancedCssSwitch, out var wasEnabled);
			AppContext.SetSwitch(EnhancedCssSwitch, true);
			try
			{
				var boxView = CreateStyledBoxView(
					":root { --accent: #0000FF; } " +
					"boxview { background-color: var(--accent); } " +
					"boxview:disabled { background-color: #00FF00; }");

				Assert.Equal(Colors.Blue, boxView.BackgroundColor);
				await ValidateHasColor(boxView, Colors.Blue, typeof(BoxViewHandler));

				await ValidateHasColor(boxView, Colors.Lime, typeof(BoxViewHandler), () => boxView.IsEnabled = false);
				Assert.Equal(Colors.Lime, boxView.BackgroundColor);
			}
			finally
			{
				AppContext.SetSwitch(EnhancedCssSwitch, wasEnabled);
			}
		}
	}
}
