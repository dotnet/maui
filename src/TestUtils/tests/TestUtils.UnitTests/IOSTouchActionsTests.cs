using OpenQA.Selenium;
using OpenQA.Selenium.Appium;
using OpenQA.Selenium.Appium.iOS;
using UITest.Appium;
using UITest.Core;
using Xunit;

namespace Microsoft.Maui.TestUtils.UnitTests;

public class IOSTouchActionsTests
{
	[Theory]
	[InlineData(TestDevice.iOS, true)]
	[InlineData(TestDevice.iOS, false)]
	[InlineData(TestDevice.Android, true)]
	public void FailedNativeTapUsesElementRelativeFallbackOnlyForDirectLaunchIOS(TestDevice device, bool directLaunch)
	{
		using var driver = new RecordingDriver { ClickFails = true };
		var config = new Config();
		config.SetProperty("TestDevice", device);
		config.SetProperty("DirectLaunch", directLaunch);
		var actions = new AppiumTouchActions(new TestApp(driver, config));

		var response = actions.Execute("tap",
			new Dictionary<string, object> { ["element"] = new AppiumElement(driver, "target") });

		Assert.Equal(CommandResponseResult.Success, response.Result);
		if (device != TestDevice.iOS || !directLaunch)
		{
			Assert.Null(driver.Script);
			Assert.Equal("ClickablePoint", driver.RequestedAttribute);
			Assert.True(driver.PerformedActions);
			return;
		}

		Assert.Null(driver.RequestedAttribute);
		Assert.False(driver.PerformedActions);
		Assert.NotNull(driver.Script);
		Assert.Equal("mobile: tap", driver.Script["script"]);
		var arguments = Assert.IsAssignableFrom<IEnumerable<object>>(driver.Script["args"]);
		var tap = Assert.IsAssignableFrom<IDictionary<string, object>>(Assert.Single(arguments));
		Assert.Equal("target", tap["elementId"]);
		Assert.Equal(20, tap["x"]);
		Assert.Equal(10, tap["y"]);
	}

	[Fact]
	public void SuccessfulNativeTapDoesNotFallback()
	{
		using var driver = new RecordingDriver();
		var config = new Config();
		config.SetProperty("TestDevice", TestDevice.iOS);
		config.SetProperty("DirectLaunch", true);
		var actions = new AppiumTouchActions(new TestApp(driver, config));

		var response = actions.Execute("tap",
			new Dictionary<string, object> { ["element"] = new AppiumElement(driver, "target") });

		Assert.Equal(CommandResponseResult.Success, response.Result);
		Assert.Null(driver.Script);
		Assert.Null(driver.RequestedAttribute);
		Assert.False(driver.PerformedActions);
	}

	sealed class TestApp(IOSDriver driver, IConfig config) : AppiumApp(driver, config)
	{
		public override ApplicationState AppState => ApplicationState.Running;
	}

	sealed class RecordingDriver() : IOSDriver(new Uri("http://127.0.0.1:1"), new AppiumOptions())
	{
		public bool ClickFails { get; init; }
		public Dictionary<string, object>? Script { get; private set; }
		public string? RequestedAttribute { get; private set; }
		public bool PerformedActions { get; private set; }

		protected override Task<Response> ExecuteAsync(string driverCommandToExecute, Dictionary<string, object> parameters) =>
			Task.FromResult(Execute(driverCommandToExecute, parameters));

		protected override Response Execute(string driverCommandToExecute, Dictionary<string, object> parameters)
		{
			object? value = null;
			switch (driverCommandToExecute)
			{
				case var _ when driverCommandToExecute == DriverCommand.NewSession:
					value = new Dictionary<string, object> { ["platformName"] = "iOS" };
					break;
				case var _ when driverCommandToExecute == DriverCommand.ClickElement:
					if (ClickFails)
						throw new WebDriverException("Native click could not hit the target.");
					break;
				case var _ when driverCommandToExecute == DriverCommand.GetElementRect:
					value = new Dictionary<string, object> { ["x"] = 100L, ["y"] = 80L, ["width"] = 40L, ["height"] = 20L };
					break;
				case var _ when driverCommandToExecute == DriverCommand.GetElementAttribute:
					RequestedAttribute = (string)parameters["name"];
					value = "120,90";
					break;
				case var _ when driverCommandToExecute == DriverCommand.Actions:
					PerformedActions = true;
					break;
				case var _ when driverCommandToExecute == DriverCommand.ExecuteScript:
					Script = parameters;
					break;
				case var _ when driverCommandToExecute == DriverCommand.Quit:
					break;
				default:
					throw new InvalidOperationException($"Unexpected driver command: {driverCommandToExecute}");
			}
			return new Response("test-session", value, WebDriverResult.Success);
		}
	}
}
