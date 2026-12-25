using OpenQA.Selenium;
using OpenQA.Selenium.Appium;
using OpenQA.Selenium.Appium.Windows;
using UITest.Core;

namespace UITest.Appium
{
	public class AppiumWindowsApp : AppiumApp, IWindowsApp
	{
		public AppiumWindowsApp(Uri remoteAddress, IConfig config)
			: this(new WindowsDriver(remoteAddress, GetOptions(config)), config)
		{
		}

		internal AppiumWindowsApp(WindowsDriver driver, IConfig config)
			: base(driver, config)
		{
			_commandExecutor.AddCommandGroup(new AppiumWindowsAlertActions(this));
			_commandExecutor.AddCommandGroup(new AppiumWindowsContextMenuActions(this));
			_commandExecutor.AddCommandGroup(new AppiumWindowsStepperActions(this));
			_commandExecutor.AddCommandGroup(new AppiumWindowsThemeChangeAction());
			_commandExecutor.AddCommandGroup(new AppiumWindowsVirtualKeyboardActions(this));
			_commandExecutor.AddCommandGroup(new AppiumWindowsSpecificActions(this));
		}

		public override ApplicationState AppState
		{
			get
			{
				try
				{
					_ = _driver.CurrentWindowHandle;
					return ApplicationState.Running;
				}
				catch (NoSuchWindowException)
				{
					return ApplicationState.NotRunning;
				}
				catch (Exception)
				{
					return ApplicationState.Unknown;
				}
			}
		}

#nullable disable
		public override IUIElement FindElement(string id)
		{
			return Query.ByAccessibilityId(id).FirstOrDefault();
		}
#nullable enable

		public override IReadOnlyCollection<IUIElement> FindElements(string id)
		{
			return Query.ByAccessibilityId(id);
		}

		internal static AppiumOptions GetOptions(IConfig config)
		{
			config.SetProperty("PlatformName", "Windows");
			config.SetProperty("AutomationName", "Wincore");
			config.SetProperty("DeviceName", "WindowsPC");

			var options = new AppiumOptions();
			SetGeneralAppiumOptions(config, options);
			// WinCore otherwise teleports timed moves, including drags that need intermediate pointer events.
			options.AddAdditionalAppiumOption("smoothPointerMove", "linear");
			options.AddAdditionalAppiumOption("ms:waitForAppLaunch", 50);
			var args = config.GetProperty<Dictionary<string, string>>("TestConfigurationArgs");
			if (args is { Count: > 0 })
				options.AddAdditionalAppiumOption("appArguments", StartupArguments.ToCommandLine(args));
			return options;
		}
	}
}
