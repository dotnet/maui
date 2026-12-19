using NUnit.Framework;
using OpenQA.Selenium;
using OpenQA.Selenium.Appium;
using OpenQA.Selenium.Appium.Windows;
using OpenQA.Selenium.Remote;
using UITest.Appium;
using UITest.Core;

namespace UITest.NUnit.Tests;

public class WindowsTouchActionsTests
{
	[TestCase("tap", "Wincore", 5)]
	[TestCase("click", "Wincore", 5)]
	[TestCase("tap", "Windows", 0)]
	[TestCase("click", "Windows", 0)]
	public void ClickAndTapWaitForMovingElementsOnlyOnWinCore(string command, string automationName, int minimumRectReads)
	{
		var config = new Config();
		config.SetProperty("TestDevice", TestDevice.Windows);
		config.SetProperty("AutomationName", automationName);
		using var driver = new RecordingWindowsDriver();
		using var app = new RecordingApp(driver, config);
		ICommandExecutionGroup actions = command == "tap" ? new AppiumTouchActions(app) : new AppiumMouseActions(app);

		var result = actions.Execute(command, new Dictionary<string, object>
		{
			["element"] = new AppiumElement(driver, "target")
		});

		Assert.That(result.Result, Is.EqualTo(CommandResponseResult.Success));
		Assert.That(driver.RectReads, Is.GreaterThanOrEqualTo(minimumRectReads));
		Assert.That(driver.Clicks, Is.EqualTo(1));
		if (automationName == "Windows")
			Assert.That(driver.RectReads, Is.Zero);
	}

	[TestCase("Wincore", false, "status", "//*[@AutomationId='status']", 1)]
	[TestCase("Wincore", false, "user's label", "//*[@AutomationId=concat('user', \"'\", 's label')]", 1)]
	[TestCase("Wincore", true, "status", null, 1)]
	[TestCase("Windows", false, "status", null, 0)]
	public void AccessibilityLookupFallsBackOnlyForWinCoreMisses(string automationName, bool nativeHit, string id, string xpath, int expectedCount)
	{
		var config = new Config();
		config.SetProperty("TestDevice", TestDevice.Windows);
		config.SetProperty("AutomationName", automationName);
		using var driver = new RecordingWindowsDriver { NativeHit = nativeHit };
		using var app = new RecordingApp(driver, config);

		var found = AppiumQuery.ByAccessibilityId(id).FindElements(app);

		Assert.That(found, Has.Count.EqualTo(expectedCount));
		Assert.That(driver.Queries.Select(query => query.Using), Is.EqualTo(xpath is null
			? new[] { "accessibility id" }
			: new[] { "accessibility id", "xpath" }));
		if (xpath is not null)
			Assert.That(driver.Queries[1].Value, Is.EqualTo(xpath));
	}

	[Test]
	public void SingleAccessibilityLookupAlsoFallsBackOnWinCore()
	{
		var config = new Config();
		config.SetProperty("TestDevice", TestDevice.Windows);
		config.SetProperty("AutomationName", "Wincore");
		using var driver = new RecordingWindowsDriver();
		using var app = new RecordingApp(driver, config);

		var found = AppiumQuery.ByAccessibilityId("status").FindElement(app);

		Assert.That(found, Is.Not.Null);
		Assert.That(driver.Queries.Select(query => query.Using), Is.EqualTo(new[] { "accessibility id", "xpath" }));
	}

	sealed class RecordingApp(AppiumDriver driver, IConfig config) : AppiumApp(driver, config)
	{
		public override ApplicationState AppState => ApplicationState.Running;
	}

	sealed class RecordingWindowsDriver() : WindowsDriver(new Uri("http://127.0.0.1:1"), new AppiumOptions())
	{
		public int RectReads { get; private set; }
		public int Clicks { get; private set; }
		public bool NativeHit { get; set; }
		public List<(string Using, string Value)> Queries { get; } = new();

		protected override Task<Response> ExecuteAsync(string driverCommandToExecute, Dictionary<string, object> parameters) =>
			Task.FromResult(Execute(driverCommandToExecute, parameters));

		protected override Response Execute(string driverCommandToExecute, Dictionary<string, object> parameters)
		{
			object value = null;
			if (driverCommandToExecute == DriverCommand.NewSession)
				value = new Dictionary<string, object> { ["platformName"] = "Windows" };
			else if (driverCommandToExecute == DriverCommand.GetElementRect)
			{
				RectReads++;
				value = new Dictionary<string, object> { ["x"] = RectReads == 1 ? 200L : 20L, ["y"] = 30L, ["width"] = 40L, ["height"] = 20L };
			}
			else if (driverCommandToExecute == DriverCommand.ClickElement)
				Clicks++;
			else if (driverCommandToExecute == DriverCommand.FindElements)
			{
				var strategy = (string)parameters["using"];
				Queries.Add((strategy, (string)parameters["value"]));
				value = strategy == "xpath" || NativeHit
					? new object[] { new Dictionary<string, object> { ["element-6066-11e4-a52e-4f735466cecf"] = "target" } }
					: Array.Empty<object>();
			}
			else if (driverCommandToExecute != DriverCommand.Quit)
				throw new InvalidOperationException($"Unexpected driver command: {driverCommandToExecute}");

			return new Response("recording", value, WebDriverResult.Success);
		}
	}
}
