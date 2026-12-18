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

		public static bool ScreenshotTipsCleanupEnabled =>
			Environment.GetEnvironmentVariable("MAUI_DISMISS_CATALYST_TIPS_ALERT") == "true";

		/// <summary>
		/// Dismisses the macOS screenshot Tips alert from a separate Mac2 session.
		/// Mac2 sessions share one WebDriverAgent, so call this only while no HostApp session is active.
		/// </summary>
		internal static void DismissScreenshotTipsAlert(Uri remoteAddress, string reason)
		{
			const string title = "Learn how to take a screenshot";
			const string tip = $"//*[contains(@label,'{title}') or contains(@value,'{title}')]";
			const string alert = $"{tip}/ancestor-or-self::*[@identifier='AXNotificationCenterAlert' or self::XCUIElementTypeWindow][1]";
			const string close = $"{alert}//*[self::XCUIElementTypeButton or self::XCUIElementTypeMenuButton]"
				+ "[@label='Close' or @label='Close Notification' or @label='Dismiss' or @label='Clear' or @label='Clear Notification'"
				+ " or @identifier='AXCloseButton' or @identifier='close' or @identifier='close-button' or @identifier='xmark']";
			var notificationCenter = new Dictionary<string, object> { ["bundleId"] = "com.apple.notificationcenterui" };

			// skipAppKill keeps Notification Center running when this session quits.
			var options = new AppiumOptions { PlatformName = "mac", AutomationName = "mac2" };
			options.AddAdditionalAppiumOption("skipAppKill", true);
			options.AddAdditionalAppiumOption("showServerLogs", true);

			var timer = System.Diagnostics.Stopwatch.StartNew();
			string outcome;
			try
			{
				// Bound every WebDriver call so a stuck Notification Center cannot stall the run.
				using var driver = new MacDriver(remoteAddress, options, TimeSpan.FromSeconds(10));
				outcome = DismissScreenshotTipsAlert(driver);
			}
			catch (WebDriverException ex)
			{
				outcome = $"check failed: {ex.Message.Split('\n')[0]}";
			}

			LogTipsCleanup($"{outcome} ({reason}; {timer.ElapsedMilliseconds} ms)");

			string DismissScreenshotTipsAlert(MacDriver driver)
			{
				if (Convert.ToInt32(driver.ExecuteScript("macos: queryAppState", notificationCenter)) is not (2 or 3 or 4))
					return "Notification Center is not running.";

				driver.ExecuteScript("macos: activateApp", notificationCenter);
				var tipLabel = driver.FindElements(By.XPath(tip)).LastOrDefault();
				if (tipLabel is null)
					return "screenshot tip not found.";

				var gesture = new Dictionary<string, object> { ["elementId"] = tipLabel.Id };
				driver.ExecuteScript("macos: hover", gesture);
				var wait = new OpenQA.Selenium.Support.UI.WebDriverWait(driver, TimeSpan.FromSeconds(2))
				{
					PollingInterval = TimeSpan.FromMilliseconds(200),
				};
				string action;
				try
				{
					// Hover reveals the close control, which may be missing from the first accessibility snapshot.
					wait.Until(d =>
					{
						var buttons = d.FindElements(By.XPath(close));
						return buttons.Count == 1 ? buttons[0] : null;
					}).Click();
					action = "clicked its close control";
				}
				catch (WebDriverTimeoutException)
				{
					if (driver.FindElements(By.XPath(tip)).LastOrDefault() is { } visibleTip)
					{
						gesture["elementId"] = visibleTip.Id;
						gesture["direction"] = "right";
						driver.ExecuteScript("macos: swipe", gesture);
					}
					action = "swiped it";
				}

				try
				{
					wait.Until(d => d.FindElements(By.XPath(tip)).Count == 0);
					return $"screenshot tip found; {action}; dismissal verified in Notification Center.";
				}
				catch (WebDriverTimeoutException)
				{
					return $"screenshot tip found; {action}; it was still visible after 2 s.";
				}
			}
		}

		static void LogTipsCleanup(string message)
		{
			message = $"Catalyst Tips cleanup: {message}";
			Console.WriteLine(message);
			// MTP can capture test stdout without writing it to the job log; the Cake script echoes this file.
			if (Environment.GetEnvironmentVariable("MAUI_CATALYST_TIPS_CLEANUP_LOG") is { Length: > 0 } logPath)
			{
				try
				{
					File.AppendAllText(logPath, $"{DateTime.UtcNow:O} {message}{Environment.NewLine}");
				}
				catch (IOException)
				{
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
