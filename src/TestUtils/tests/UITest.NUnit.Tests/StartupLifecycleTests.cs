using System.Diagnostics;
using NUnit.Framework;
using OpenQA.Selenium;
using OpenQA.Selenium.Appium;
using OpenQA.Selenium.Appium.Android;
using OpenQA.Selenium.Appium.iOS;
using OpenQA.Selenium.Appium.Windows;
using OpenQA.Selenium.Remote;
using UITest.Appium;
using UITest.Core;

namespace UITest.NUnit.Tests;

public class StartupLifecycleTests
{
	[TestCase(true, true)]
	[TestCase(false, true)]
	[TestCase(false, false)]
	public void AndroidResetRestartsTheActivityWithoutSeparateTermination(bool directLaunch, bool hasConfigurationArgs)
	{
		var config = CreateConfig();
		config.SetProperty("TestDevice", TestDevice.Android);
		config.SetProperty("DirectLaunch", directLaunch);
		config.SetProperty("Udid", "not-a-device");
		if (!directLaunch)
			config.GetProperty<Dictionary<string, string>>("TestConfigurationArgs").Remove("test");
		if (!hasConfigurationArgs)
			config.SetProperty("TestConfigurationArgs", new Dictionary<string, string>());
		using var driver = new RecordingAndroidDriver();
		using var app = new RecordingApp(driver, config);
		var lifecycle = new AppiumLifecycleActions(app);

		var result = lifecycle.Execute("resetApp", new Dictionary<string, object>());

		Assert.That(result.Result, Is.EqualTo(CommandResponseResult.Success));
		Assert.That(driver.TerminationCalls, Is.Zero);
		Assert.That(driver.StartArguments["stop"], Is.True);
		Assert.That(driver.StartArguments["wait"], Is.True);
		Assert.That(driver.StartArguments["component"], Is.EqualTo("com.microsoft.maui.uitests/com.microsoft.maui.uitests.MainActivity"));
		var extras = driver.StartArguments["extras"];
		Assert.That(extras, Is.EqualTo(directLaunch
			? new[] { new[] { "s", "test", "'First issue'" }, new[] { "s", "TEST_CONFIGURATION_ARGS", "'ShellRenderer'" } }
			: hasConfigurationArgs
				? new[] { new[] { "s", "TEST_CONFIGURATION_ARGS", "'ShellRenderer'" } }
				: Array.Empty<string[]>()));
	}

	[Test]
	public void AndroidResetDoesNotHideActivityStartFailure()
	{
		var config = CreateConfig();
		config.SetProperty("TestDevice", TestDevice.Android);
		config.SetProperty("Udid", "not-a-device");
		using var driver = new RecordingAndroidDriver { FailStart = true };
		using var app = new RecordingApp(driver, config);
		var lifecycle = new AppiumLifecycleActions(app);

		Assert.Throws<WebDriverException>(() => lifecycle.Execute("resetApp", new Dictionary<string, object>()));
	}

	[TestCase(TestDevice.iOS)]
	[TestCase(TestDevice.Mac)]
	public void AppleFixtureSwitchAndResetLaunchTheCurrentTargetAfterTermination(TestDevice device)
	{
		var config = CreateConfig();
		config.SetProperty("TestDevice", device);
		using var driver = new RecordingIOSDriver();
		using var app = new RecordingApp(driver, config);
		driver.OnTerminate = () => app.State = ApplicationState.NotRunning;
		driver.OnLaunch = () => app.State = ApplicationState.Running;
		var lifecycle = new AppiumLifecycleActions(app);
		lifecycle.Execute("launchApp", new Dictionary<string, object> { ["testName"] = "Second issue" });
		lifecycle.Execute("resetApp", new Dictionary<string, object>());
		var prefix = device == TestDevice.Mac ? "macos" : "mobile";
		Assert.That(driver.Calls, Is.EqualTo(new[] { $"{prefix}: terminateApp", $"{prefix}: launchApp",
			$"{prefix}: terminateApp", $"{prefix}: launchApp" }));
		Assert.That(driver.LaunchedTargets, Is.EqualTo(new[] { "Second issue", "Second issue" }));
		Assert.That(driver.LaunchedConfigurations, Is.EqualTo(new[] { "ShellRenderer", "ShellRenderer" }));
	}

	[TestCase(true, 0)]
	[TestCase(false, 1)]
	public void MacTerminationMustReachNotRunningBeforeSuccessfulRelaunch(bool appStops, int fallbackCalls)
	{
		var config = CreateConfig();
		config.SetProperty("TestDevice", TestDevice.Mac);
		using var driver = new RecordingIOSDriver();
		using var app = new RecordingApp(driver, config);
		ApplicationState? stateAtLaunch = null;
		driver.OnLaunch = () =>
		{
			stateAtLaunch = app.State;
			app.State = ApplicationState.Running;
		};
		if (appStops)
			driver.OnTerminate = () => app.State = ApplicationState.NotRunning;
		var actualFallbackCalls = 0;
		var lifecycle = new AppiumLifecycleActions(app, _ =>
		{
			actualFallbackCalls++;
			app.State = ApplicationState.NotRunning;
			return CommandResponse.SuccessEmptyResponse;
		});

		lifecycle.Execute("launchApp", new Dictionary<string, object>());

		Assert.That(actualFallbackCalls, Is.EqualTo(fallbackCalls));
		Assert.That(driver.LaunchedTargets, Is.EqualTo(new[] { "First issue" }));
		Assert.That(stateAtLaunch, Is.EqualTo(ApplicationState.NotRunning));
	}

	[TestCase("launchApp")]
	[TestCase("resetApp")]
	public void MacForceCloseSuccessCannotRelaunchWhileTheAppIsStillRunning(string command)
	{
		var config = CreateConfig();
		config.SetProperty("TestDevice", TestDevice.Mac);
		using var driver = new RecordingIOSDriver();
		using var app = new RecordingApp(driver, config);
		var fallbackCalls = 0;
		var lifecycle = new AppiumLifecycleActions(app, _ =>
		{
			fallbackCalls++;
			return CommandResponse.SuccessEmptyResponse;
		});

		Assert.Throws<InvalidOperationException>(() => lifecycle.Execute(command, new Dictionary<string, object>()));
		Assert.That(driver.Calls, Is.EqualTo(new[] { "macos: terminateApp" }));
		Assert.That(fallbackCalls, Is.EqualTo(1));
		Assert.That(app.State, Is.EqualTo(ApplicationState.Running));
		Assert.That(driver.LaunchedTargets, Is.Empty);
	}

	[TestCase(TestDevice.iOS)]
	[TestCase(TestDevice.Mac)]
	public void DisabledDirectLaunchDoesNotAddTargetsDuringLaunchResetOrFixtureSwitch(TestDevice device)
	{
		var config = CreateConfig();
		config.SetProperty("TestDevice", device);
		config.SetProperty("DirectLaunch", false);
		config.SetProperty("TestConfigurationArgs", new Dictionary<string, string>
		{
			["TEST_CONFIGURATION_ARGS"] = "ShellRenderer"
		});
		using var driver = new RecordingIOSDriver();
		using var app = new RecordingApp(driver, config);
		var lifecycle = new AppiumLifecycleActions(app);

		lifecycle.Execute("launchApp", new Dictionary<string, object> { ["testName"] = "First issue" });
		lifecycle.Execute("resetApp", new Dictionary<string, object>());
		lifecycle.Execute("launchApp", new Dictionary<string, object> { ["testName"] = "Second issue" });

		Assert.That(config.GetProperty<Dictionary<string, string>>("TestConfigurationArgs"), Does.Not.ContainKey("test"));
		Assert.That(driver.LaunchedTargets, Is.EqualTo(new string[] { null, null, null }));
		Assert.That(driver.LaunchedConfigurations, Is.EqualTo(new[] { "ShellRenderer", "ShellRenderer", "ShellRenderer" }));
	}

	[TestCase("launchApp")]
	[TestCase("resetApp")]
	public void FailedTerminationCannotLaunchWithStaleStartupState(string command)
	{
		var config = CreateConfig();
		// An invalid simulator ID makes the real OS fallback fail without controlling a device.
		config.SetProperty("Udid", "not-a-simulator");
		using var driver = new RecordingIOSDriver { TerminationException = new WebDriverException("Termination failed") };
		using var app = new RecordingApp(driver, config);
		var lifecycle = new AppiumLifecycleActions(app);
		Assert.Throws<InvalidOperationException>(() => lifecycle.Execute(command,
			new Dictionary<string, object> { ["testName"] = "Second issue" }));
		Assert.That(driver.LaunchedTargets, Is.Empty);
	}

	[TestCase("launchApp")]
	[TestCase("resetApp")]
	public void FailedIOSRelaunchWithoutUdidPreservesFixtureRecoveryDiagnostic(string command)
	{
		const string sessionLoss = "The session is either terminated or not started";
		var config = CreateConfig();
		config.SetProperty("DeviceName", "iPhone");
		config.SetProperty("PlatformVersion", "18.5");
		var sessionError = new WebDriverException(sessionLoss);
		using var driver = new RecordingIOSDriver { TerminationException = sessionError };
		using var app = new RecordingApp(driver, config) { State = ApplicationState.Unknown };

		var error = Assert.Throws<InvalidOperationException>(() =>
		{
			if (command == "launchApp")
				app.LaunchApp("Second issue");
			else
				app.ResetApp();
		});

		// UITest.FixtureSetup checks the full exception text before recreating the driver.
		Assert.That(error.ToString(), Does.Contain(sessionLoss));
		Assert.That(error.InnerException, Is.SameAs(sessionError));
		Assert.That(driver.Calls, Is.EqualTo(new[] { "mobile: terminateApp" }));
		Assert.That(driver.LaunchedTargets, Is.Empty);
	}

	[Test]
	public void WindowsResetUsesArgumentlessExtensionCommands()
	{
		var config = CreateConfig();
		config.SetProperty("TestDevice", TestDevice.Windows);
		config.SetProperty("DirectLaunch", false);
		using var driver = new RecordingWindowsDriver();
		using var app = new RecordingApp(driver, config);
		var lifecycle = new AppiumLifecycleActions(app);

		var result = lifecycle.Execute("resetApp", new Dictionary<string, object>());

		Assert.That(result.Result, Is.EqualTo(CommandResponseResult.Success));
		Assert.That(driver.Calls.Select(call => call.Script), Is.EqualTo(new[] { "windows: closeApp", "windows: launchApp" }));
		Assert.That(driver.Calls.Select(call => call.Arguments), Has.All.Empty);
	}

	[Test]
	public void WinCoreSessionInterpolatesTimedPointerMoves()
	{
		var config = CreateConfig();

		var capabilities = AppiumWindowsApp.GetOptions(config).ToCapabilities();

		Assert.That(capabilities.GetCapability("appium:smoothPointerMove"), Is.EqualTo("linear"));
	}

	[TestCase(@"C:\MAUI test output\Controls.TestCases.HostApp.exe", "Controls.TestCases.HostApp.exe")]
	[TestCase(@"C:\MAUI test output\Custom Host.EXE", "Custom Host.EXE")]
	[TestCase("Microsoft.Maui.Controls", "com.microsoft.maui.uitests.exe")]
	[TestCase(null, "com.microsoft.maui.uitests.exe")]
	public void WindowsCloseAfterSessionLossUsesTheConfiguredExecutable(string appPath, string imageName)
	{
		var config = CreateConfig();
		config.SetProperty("TestDevice", TestDevice.Windows);
		if (appPath is not null)
			config.SetProperty("AppPath", appPath);
		using var driver = new DisconnectedWindowsDriver();
		using var app = new RecordingApp(driver, config) { State = ApplicationState.Unknown };
		ProcessStartInfo termination = null;
		var lifecycle = new AppiumLifecycleActions(app, startInfo =>
		{
			termination = startInfo;
			return CommandResponse.SuccessEmptyResponse;
		}, _ => throw new InvalidOperationException("Successful termination must not be rechecked."));

		Assert.That(lifecycle.Execute("closeApp", new Dictionary<string, object>()).Result,
			Is.EqualTo(CommandResponseResult.Success));
		Assert.That(termination, Is.Not.Null);
		Assert.That(termination.FileName, Is.EqualTo("taskkill"));
		Assert.That(termination.ArgumentList, Is.EqualTo(new[] { "/F", "/IM", imageName }));
	}

	[TestCase(true, CommandResponseResult.Success)]
	[TestCase(false, CommandResponseResult.Failed)]
	[TestCase(null, CommandResponseResult.Failed)]
	public void WindowsCloseAfterSessionLossAndFailedTaskkillRequiresConfirmedProcessAbsence(
		bool? imageAbsent, CommandResponseResult expected)
	{
		var config = CreateConfig();
		config.SetProperty("TestDevice", TestDevice.Windows);
		config.SetProperty("AppPath", @"C:\MAUI test output\Custom Host.EXE");
		using var driver = new DisconnectedWindowsDriver();
		using var app = new RecordingApp(driver, config) { State = ApplicationState.Unknown };
		string checkedImageName = null;
		var lifecycle = new AppiumLifecycleActions(app, _ => CommandResponse.FailedEmptyResponse, imageName =>
		{
			checkedImageName = imageName;
			return imageAbsent ?? throw new InvalidOperationException("Process enumeration failed.");
		});

		Assert.That(lifecycle.Execute("closeApp", new Dictionary<string, object>()).Result, Is.EqualTo(expected));
		Assert.That(checkedImageName, Is.EqualTo("Custom Host.EXE"));
	}

	[TestCase("launchApp", false)]
	[TestCase("resetApp", false)]
	[TestCase("launchApp", true)]
	[TestCase("resetApp", true)]
	public void FalseTerminationResultOnlyAllowsLaunchWhenTheAppHasStopped(string command, bool appStopped)
	{
		var config = CreateConfig();
		config.SetProperty("Udid", "recording-simulator");
		using var driver = new RecordingIOSDriver { TerminateResult = false };
		using var app = new RecordingApp(driver, config);
		if (appStopped)
			driver.OnTerminate = () => app.State = ApplicationState.NotRunning;
		var fallbackCalls = 0;
		var lifecycle = new AppiumLifecycleActions(app, _ =>
		{
			fallbackCalls++;
			return CommandResponse.FailedEmptyResponse;
		});
		var parameters = new Dictionary<string, object>();

		if (appStopped)
		{
			Assert.That(lifecycle.Execute(command, parameters).Result, Is.EqualTo(CommandResponseResult.Success));
			Assert.That(driver.LaunchedTargets, Is.EqualTo(new[] { "First issue" }));
			Assert.That(fallbackCalls, Is.Zero);
		}
		else
		{
			Assert.Throws<InvalidOperationException>(() => lifecycle.Execute(command, parameters));
			Assert.That(driver.LaunchedTargets, Is.Empty);
			Assert.That(fallbackCalls, Is.EqualTo(1));
		}
		Assert.That(driver.Calls.Count(call => call == "mobile: terminateApp"), Is.EqualTo(1));
	}

	static Config CreateConfig()
	{
		var config = new Config();
		config.SetProperty("TestDevice", TestDevice.iOS);
		config.SetProperty("AppId", "com.microsoft.maui.uitests");
		config.SetProperty("DirectLaunch", true);
		config.SetTestConfigurationArg("test", "First issue");
		config.SetTestConfigurationArg("TEST_CONFIGURATION_ARGS", "ShellRenderer");
		return config;
	}

	sealed class RecordingApp(AppiumDriver driver, IConfig config) : AppiumApp(driver, config)
	{
		public ApplicationState State { get; set; } = ApplicationState.Running;
		public override ApplicationState AppState => State;
	}

	sealed class RecordingWindowsDriver() : WindowsDriver(new Uri("http://127.0.0.1:1"), new AppiumOptions())
	{
		public List<(string Script, object[] Arguments)> Calls { get; } = new();

		protected override Response Execute(string driverCommandToExecute, Dictionary<string, object> parameters)
		{
			if (driverCommandToExecute == DriverCommand.NewSession)
				return new Response("recording", new Dictionary<string, object> { ["platformName"] = "Windows" }, WebDriverResult.Success);

			if (parameters is not null && parameters.TryGetValue("script", out var script))
				Calls.Add(((string)script, (object[])parameters["args"]));

			return new Response("recording", null, WebDriverResult.Success);
		}
	}

	sealed class DisconnectedWindowsDriver() : WindowsDriver(new Uri("http://127.0.0.1:1"), new AppiumOptions())
	{
		protected override Response Execute(string driverCommandToExecute, Dictionary<string, object> parameters)
		{
			if (driverCommandToExecute == DriverCommand.NewSession)
				return new Response("recording", new Dictionary<string, object> { ["platformName"] = "Windows" }, WebDriverResult.Success);
			if (driverCommandToExecute == DriverCommand.Quit)
				return new Response("recording", null, WebDriverResult.Success);
			throw new WebDriverException("The Windows driver session is invalid.");
		}
	}

	sealed class RecordingAndroidDriver() : AndroidDriver(new Uri("http://127.0.0.1:1"), new AppiumOptions())
	{
		public Dictionary<string, object> StartArguments { get; private set; }
		public int TerminationCalls { get; private set; }
		public bool FailStart { get; set; }

		protected override Response Execute(string driverCommandToExecute, Dictionary<string, object> parameters)
		{
			if (driverCommandToExecute == DriverCommand.NewSession)
				return new Response("recording", new Dictionary<string, object> { ["platformName"] = "Android" }, WebDriverResult.Success);

			if (driverCommandToExecute == "terminateApp")
			{
				TerminationCalls++;
				throw new WebDriverException("Separate termination is unavailable");
			}

			if (parameters is not null && parameters.TryGetValue("script", out var script) &&
				(string)script == "mobile: startActivity")
			{
				if (FailStart)
					throw new WebDriverException("Activity start failed");
				StartArguments = (Dictionary<string, object>)((object[])parameters["args"])[0];
			}
			return new Response("recording", null, WebDriverResult.Success);
		}
	}

	sealed class RecordingIOSDriver() : IOSDriver(new Uri("http://127.0.0.1:1"), new AppiumOptions())
	{
		public List<string> Calls { get; } = new();
		public List<string> LaunchedTargets { get; } = new();
		public List<string> LaunchedConfigurations { get; } = new();
		public Exception TerminationException { get; set; }
		public bool TerminateResult { get; set; } = true;
		public Action OnTerminate { get; set; }
		public Action OnLaunch { get; set; }

		protected override Response Execute(string driverCommandToExecute, Dictionary<string, object> parameters)
		{
			if (driverCommandToExecute == DriverCommand.NewSession)
				return new Response("recording", new Dictionary<string, object> { ["platformName"] = "iOS" }, WebDriverResult.Success);

			if (driverCommandToExecute == "terminateApp")
			{
				Calls.Add("mobile: terminateApp");
				if (TerminationException is not null)
					throw TerminationException;
				OnTerminate?.Invoke();
				return new Response("recording", TerminateResult, WebDriverResult.Success);
			}

			if (parameters is not null && parameters.TryGetValue("script", out var script))
			{
				Calls.Add((string)script);
				if ((string)script == "mobile: terminateApp")
				{
					if (TerminationException is not null)
						throw TerminationException;
					OnTerminate?.Invoke();
					return new Response("recording", true, WebDriverResult.Success);
				}
				if ((string)script == "macos: terminateApp")
				{
					if (TerminationException is not null)
						throw TerminationException;
					OnTerminate?.Invoke();
					return new Response("recording", true, WebDriverResult.Success);
				}
				if ((string)script is "mobile: launchApp" or "macos: launchApp")
				{
					var args = (object[])parameters["args"];
					var launch = (Dictionary<string, object>)args[0];
					var env = (Dictionary<string, object>)launch["environment"];
					env.TryGetValue("test", out var target);
					LaunchedTargets.Add((string)target);
					LaunchedConfigurations.Add((string)env["TEST_CONFIGURATION_ARGS"]);
					OnLaunch?.Invoke();
				}
			}
			return new Response("recording", null, WebDriverResult.Success);
		}
	}
}
