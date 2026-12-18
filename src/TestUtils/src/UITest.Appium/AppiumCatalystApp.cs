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

		const string NotificationCenterBundleId = "com.apple.notificationcenterui";
		public static bool ScreenshotTipsCleanupEnabled =>
			Environment.GetEnvironmentVariable("MAUI_DISMISS_CATALYST_TIPS_ALERT") == "true";

		internal static void DismissScreenshotTipsAlert(Uri remoteAddress)
		{
			// A separate startup session keeps Notification Center out of the HostApp's lifecycle.
			var options = new AppiumOptions { PlatformName = "mac", AutomationName = "mac2" };
			options.AddAdditionalAppiumOption("skipAppKill", true);
			options.AddAdditionalAppiumOption("showServerLogs", true);

			LogTipsCleanup("checking Notification Center at session startup.");
			try
			{
				using var driver = new MacDriver(remoteAddress, options);
				TryDismissScreenshotTipsAlert(driver);
			}
			catch (WebDriverException ex)
			{
				LogTipsCleanup($"startup check failed: {ex.Message}");
			}
		}

		public bool TryDismissScreenshotTipsAlert(string snapshotName)
		{
			var appId = Config.GetProperty<string>("AppId")
				?? throw new InvalidOperationException("The Catalyst HostApp bundle ID is required for Tips cleanup.");

			LogTipsCleanup($"checking Notification Center after a mismatch for '{snapshotName}'.");
			// Mac2 supports only one active WDA session. Restore its app target even if cleanup fails.
			return TryDismissScreenshotTipsAlert(_driver, appId);
		}

		static bool TryDismissScreenshotTipsAlert(AppiumDriver driver, string? restoreAppId = null)
		{
			const string title = "Learn how to take a screenshot";
			const string tip = $"//*[contains(@label,'{title}') or contains(@value,'{title}')]";
			const string alert = $"{tip}/ancestor-or-self::*[@identifier='AXNotificationCenterAlert' or self::XCUIElementTypeWindow][1]";
			const string close = $"{alert}//*[self::XCUIElementTypeButton or self::XCUIElementTypeMenuButton]"
				+ "[@label='Close' or @label='Close Notification' or @label='Dismiss' or @label='Clear' or @label='Clear Notification'"
				+ " or @identifier='AXCloseButton' or @identifier='close' or @identifier='close-button' or @identifier='xmark']";
			var notificationCenter = new Dictionary<string, object> { ["bundleId"] = NotificationCenterBundleId };
			bool restoreApp = false;

			try
			{
				if (Convert.ToInt32(driver.ExecuteScript("macos: queryAppState", notificationCenter)) is not (2 or 3 or 4))
				{
					LogTipsCleanup("Notification Center is not running.");
					return false;
				}

				restoreApp = true;
				driver.ExecuteScript("macos: activateApp", notificationCenter);
				var tipLabel = driver.FindElements(By.XPath(tip)).LastOrDefault();
				if (tipLabel is null)
				{
					LogTipsCleanup("screenshot tip not found.");
					return false;
				}

				var gesture = new Dictionary<string, object> { ["elementId"] = tipLabel.Id };
				driver.ExecuteScript("macos: hover", gesture);
				var wait = new OpenQA.Selenium.Support.UI.WebDriverWait(driver, TimeSpan.FromSeconds(2))
				{
					PollingInterval = TimeSpan.FromMilliseconds(200),
				};
				try
				{
					// The close control is revealed by hover and is not always in the first accessibility snapshot.
					var button = wait.Until(d =>
					{
						var buttons = d.FindElements(By.XPath(close));
						return buttons.Count == 1 ? buttons[0] : null;
					});
					button.Click();
					LogTipsCleanup("clicked the screenshot tip's close control.");
				}
				catch (WebDriverTimeoutException)
				{
					LogTipsCleanup("no unique close control appeared; swiping the screenshot tip.");
					if (driver.FindElements(By.XPath(tip)).LastOrDefault() is { } visibleTip)
					{
						gesture["elementId"] = visibleTip.Id;
						gesture["direction"] = "right";
						driver.ExecuteScript("macos: swipe", gesture);
					}
				}

				wait.Until(d => d.FindElements(By.XPath(tip)).Count == 0);
				LogTipsCleanup("screenshot tip dismissed (verified in Notification Center).");
				return true;
			}
			catch (WebDriverTimeoutException)
			{
				LogTipsCleanup("timed out waiting for the screenshot tip to disappear.");
				return false;
			}
			catch (WebDriverException ex)
			{
				LogTipsCleanup($"check failed: {ex.Message}");
				return false;
			}
			finally
			{
				if (restoreApp && restoreAppId is not null)
				{
					driver.ExecuteScript("macos: activateApp", new Dictionary<string, object> { ["bundleId"] = restoreAppId });
				}
			}
		}

		static void LogTipsCleanup(string message)
		{
			message = $"Catalyst Tips cleanup: {message}";
			Console.WriteLine(message);
			if (Environment.GetEnvironmentVariable("MAUI_CATALYST_TIPS_CLEANUP_LOG") is { Length: > 0 } logPath)
			{
				File.AppendAllText(logPath, $"{DateTime.UtcNow:O} {message}{Environment.NewLine}");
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
