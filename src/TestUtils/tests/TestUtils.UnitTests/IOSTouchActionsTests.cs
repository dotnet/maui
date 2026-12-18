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
	[InlineData("tap", TestDevice.iOS, true)]
	[InlineData("tap", TestDevice.iOS, false)]
	[InlineData("tap", TestDevice.Android, true)]
	[InlineData("click", TestDevice.iOS, true)]
	[InlineData("click", TestDevice.iOS, false)]
	[InlineData("click", TestDevice.Android, true)]
	public void FailedNativeClickOrTapUsesElementRelativeFallbackOnIOS(string command, TestDevice device, bool directLaunch)
	{
		using var driver = new RecordingDriver { ClickFails = true, RejectClickablePoint = device == TestDevice.iOS };
		var config = new Config();
		config.SetProperty("TestDevice", device);
		config.SetProperty("DirectLaunch", directLaunch);
		var app = new TestApp(driver, config);
		ICommandExecutionGroup actions = command == "tap" ? new AppiumTouchActions(app) : new AppiumMouseActions(app);

		var response = actions.Execute(command,
			new Dictionary<string, object> { ["element"] = new AppiumElement(driver, "target") });

		Assert.Equal(CommandResponseResult.Success, response.Result);
		if (device != TestDevice.iOS)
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

	[Theory]
	[InlineData("tap")]
	[InlineData("click")]
	public void SuccessfulNativeClickOrTapDoesNotFallback(string command)
	{
		using var driver = new RecordingDriver();
		var config = new Config();
		config.SetProperty("TestDevice", TestDevice.iOS);
		config.SetProperty("DirectLaunch", true);
		var app = new TestApp(driver, config);
		ICommandExecutionGroup actions = command == "tap" ? new AppiumTouchActions(app) : new AppiumMouseActions(app);

		var response = actions.Execute(command,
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
		public bool RejectClickablePoint { get; init; }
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
					if (RejectClickablePoint && RequestedAttribute == "ClickablePoint")
						throw new WebDriverException("The attribute 'ClickablePoint' is unknown.");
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
