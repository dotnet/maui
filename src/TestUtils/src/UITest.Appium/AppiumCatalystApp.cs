using OpenQA.Selenium;
using OpenQA.Selenium.Appium;
using OpenQA.Selenium.Appium.Enums;
using OpenQA.Selenium.Appium.Mac;
using UITest.Core;

namespace UITest.Appium
{
	public class AppiumCatalystApp : AppiumApp, ICatalystApp
	{
		public AppiumCatalystApp(Uri remoteAddress, IConfig config)
			: base(new MacDriver(remoteAddress, GetOptions(config)), config)
		{
			_commandExecutor.AddCommandGroup(new AppiumAppleContextMenuActions(this));
			_commandExecutor.AddCommandGroup(new AppiumAppleStepperActions(this));
			_commandExecutor.AddCommandGroup(new AppiumCatalystMouseActions(this));
			_commandExecutor.AddCommandGroup(new AppiumCatalystTouchActions(this));
			_commandExecutor.AddCommandGroup(new AppiumCatalystAlertActions(this));
			_commandExecutor.AddCommandGroup(new AppiumCatalystSpecificActions(this));
			_commandExecutor.AddCommandGroup(new AppiumCatalystSwipeActions(this));
			_commandExecutor.AddCommandGroup(new AppiumCatalystThemeChangeAction());
			_commandExecutor.AddCommandGroup(new AppiumCatalystVirtualKeyboardActions(this));
			_commandExecutor.AddCommandGroup(new AppiumCatalystScrollActions(this));

			try
			{
				DismissWindowRecoveryDialog();
			}
			catch (WebDriverException)
			{
				_driver.Dispose();
				throw;
			}
		}

		internal void DismissWindowRecoveryDialog()
		{
			if (!string.Equals(Environment.GetEnvironmentVariable("TF_BUILD"), "true", StringComparison.OrdinalIgnoreCase))
				return;

			const string dialog = "//XCUIElementTypeDialog[XCUIElementTypeStaticText[contains(@value,'unexpectedly quit while reopening windows')]]";
			IReadOnlyList<IWebElement> buttons;
			try
			{
				// AppKit identifies the "Don't Reopen" button as action-button--999.
				buttons = _driver.FindElements(By.XPath($"{dialog}/XCUIElementTypeButton[@identifier='action-button--999']"));
			}
			catch (InvalidElementStateException) when (AppState == ApplicationState.NotRunning)
			{
				Console.WriteLine("Catalyst startup: HostApp exited before the window recovery dialog check.");
				return;
			}

			if (buttons.Count == 0)
				return;
			if (buttons.Count != 1)
				throw new WebDriverException("Multiple HostApp window recovery buttons matched; none was clicked.");

			buttons[0].Click();
			var wait = new OpenQA.Selenium.Support.UI.WebDriverWait(_driver, TimeSpan.FromSeconds(5));
			wait.Until(driver => driver.FindElements(By.XPath(dialog)).Count == 0);
			Console.WriteLine("Catalyst startup: dismissed the HostApp window recovery dialog.");
		}

		public override ApplicationState AppState
		{
			get
			{
				try
				{
					var appId = Config.GetProperty<string>("AppId") ?? throw new InvalidOperationException($"{nameof(AppState)} could not get the appid property");
					var state = _driver?.ExecuteScript("macos: queryAppState", new Dictionary<string, object>
					{
						{ "bundleId", appId },
					});

					// https://developer.apple.com/documentation/xctest/xcuiapplicationstate?language=objc
					return Convert.ToInt32(state) switch
					{
						1 => ApplicationState.NotRunning,
						2 or
						3 or
						4 => ApplicationState.Running,
						_ => ApplicationState.Unknown,
					};
				}
				catch
				{
					return ApplicationState.Unknown;
				}
			}
		}

		private static AppiumOptions GetOptions(IConfig config)
		{
			config.SetProperty("PlatformName", "mac");
			config.SetProperty("AutomationName", "mac2");

			var options = new AppiumOptions();
			SetGeneralAppiumOptions(config, options);

			var appPath = config.GetProperty<string>("AppPath");
			var appId = config.GetProperty<string>("AppId");

			// Always set bundleId for app lifecycle management (queryAppState, etc.)
			if (!string.IsNullOrWhiteSpace(appId))
			{
				options.AddAdditionalAppiumOption(IOSMobileCapabilityType.BundleId, appId);
			}

			// Also set app path if available — mac2 driver needs this to
			// launch unregistered apps that aren't in LaunchServices
			if (!string.IsNullOrEmpty(appPath))
			{
				options.App = appPath;
			}

			var args = config.GetProperty<Dictionary<string, string>>("TestConfigurationArgs");
			if(args is not null && args.Count > 0)
			{
				options.AddAdditionalAppiumOption("environment", args);
			}
			
			options.AddAdditionalAppiumOption("showServerLogs", true);
			return options;
		}
	}
}
