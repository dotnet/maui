using System.Diagnostics;
using OpenQA.Selenium.Appium.iOS;
using OpenQA.Selenium.Appium.Windows;
using UITest.Core;

namespace UITest.Appium
{
	public class AppiumLifecycleActions : ICommandExecutionGroup
	{
		const string LaunchAppCommand = "launchApp";
		const string BackgroundAppCommand = "backgroundApp";
		const string ForegroundAppCommand = "foregroundApp";
		const string ResetAppCommand = "resetApp";
		const string CloseAppCommand = "closeApp";
		const string ForceCloseAppCommand = "forceCloseApp";
		const string RecoverFromCrashCommand = "recoverFromCrash";
		const string BackCommand = "back";
		const string RefreshCommand = "refresh";

		protected readonly AppiumApp _app;

		readonly List<string> _commands = new()
		{
			LaunchAppCommand,
			ForegroundAppCommand,
			BackgroundAppCommand,
			ResetAppCommand,
			CloseAppCommand,
			ForceCloseAppCommand,
			RecoverFromCrashCommand,
			BackCommand,
			RefreshCommand
		};

		public AppiumLifecycleActions(AppiumApp app)
		{
			_app = app;
		}

		public bool IsCommandSupported(string commandName)
		{
			return _commands.Contains(commandName, StringComparer.OrdinalIgnoreCase);
		}

		public CommandResponse Execute(string commandName, IDictionary<string, object> parameters)
		{
			return commandName switch
			{
				LaunchAppCommand => LaunchApp(parameters),
				ForegroundAppCommand => ForegroundApp(parameters),
				BackgroundAppCommand => BackgroundApp(parameters),
				ResetAppCommand => ResetApp(parameters),
				CloseAppCommand => CloseApp(parameters),
				ForceCloseAppCommand => ForceCloseApp(parameters),
				RecoverFromCrashCommand => RecoverFromCrash(parameters),
				BackCommand => Back(parameters),
				RefreshCommand => Refresh(parameters),
				_ => CommandResponse.FailedEmptyResponse,
			};
		}

		CommandResponse LaunchApp(IDictionary<string, object> parameters)
		{
			if (_app?.Driver is null)
				return CommandResponse.FailedEmptyResponse;

			if (_app.GetTestDevice() == TestDevice.Mac)
			{		
				var args = _app.Config.GetProperty<Dictionary<string, string>>("TestConfigurationArgs") ?? new Dictionary<string, string>();

				if (args.ContainsKey("test") && parameters.ContainsKey("testName") && parameters["testName"] is string testName && !string.IsNullOrEmpty(testName))
				{
					args["test"] = testName;
				}

				_app.Driver.ExecuteScript("macos: launchApp", new Dictionary<string, object>
				{
					{ "bundleId", _app.GetAppId() },
					{ "environment", args},
				});
			}
			else if (_app.Driver is WindowsDriver windowsDriver)
			{
				// Appium driver removed the LaunchApp method in 5.0.0, so we need to use the executeScript method instead
				// Currently the appium-windows-driver reports the following commands as compatible:
				//   startRecordingScreen,stopRecordingScreen,launchApp,closeApp,deleteFile,deleteFolder,
				//   click,scroll,clickAndDrag,hover,keys,setClipboard,getClipboard
				windowsDriver.ExecuteScript("windows: launchApp", [_app.GetAppId()]);
			}
			else if (_app.Driver is IOSDriver iOSDriver)
			{
				var args = _app.Config.GetProperty<Dictionary<string, string>>("TestConfigurationArgs") ?? new Dictionary<string, string>();
				iOSDriver.ExecuteScript("mobile: launchApp", new Dictionary<string, object>
				{
					{ "bundleId", _app.GetAppId() },
					{ "environment", args },
				});
			}
			else if (_app is AppiumAndroidApp androidApp)
			{
				androidApp.ActivateApp();
			}
			else
			{
				_app.Driver.ActivateApp(_app.GetAppId());
			}

			return CommandResponse.SuccessEmptyResponse;
		}

		CommandResponse ForegroundApp(IDictionary<string, object> parameters)
		{
			if (_app?.Driver is null)
				return CommandResponse.FailedEmptyResponse;

			if (_app.Driver is WindowsDriver wd)
			{
				wd.SwitchTo().Window(wd.WindowHandles.First());
			}
			else
			{
				if (_app is AppiumAndroidApp androidApp)
					androidApp.ActivateApp();
				else
					_app.Driver.ActivateApp(_app.GetAppId());

				// Give it time for the animation to settle, otherwise there's a risk
				// of picking wrong elements coordinates and `Tap`s will fail silently.
				Thread.Sleep(100);
			}

			return CommandResponse.SuccessEmptyResponse;
		}

		CommandResponse BackgroundApp(IDictionary<string, object> parameters)
		{
			if (_app?.Driver is null)
				return CommandResponse.FailedEmptyResponse;

			_app.Driver.BackgroundApp();
			if (_app.GetTestDevice() == TestDevice.Android)
				Thread.Sleep(500);

			return CommandResponse.SuccessEmptyResponse;
		}

		CommandResponse ResetApp(IDictionary<string, object> parameters)
		{
			if (_app?.Driver is null)
				return CommandResponse.FailedEmptyResponse;

			CloseApp(parameters);
			LaunchApp(parameters);

			return CommandResponse.SuccessEmptyResponse;
		}

		CommandResponse CloseApp(IDictionary<string, object> parameters)
		{
			try
			{
				if (_app is null || _app.Driver is null)
					return CommandResponse.FailedEmptyResponse;

				if (_app.AppState == ApplicationState.NotRunning)
					return CommandResponse.SuccessEmptyResponse;
			}
			catch (Exception)
			{
				// App might be too locked up to even report state — try force close
				return ForceCloseApp(parameters);
			}

			// Try normal Appium termination with a timeout to prevent hanging when app is unresponsive
			try
			{
				var closeTask = Task.Run(() =>
				{
					if (_app.GetTestDevice() == TestDevice.Mac)
					{
						_app.Driver.ExecuteScript("macos: terminateApp", new Dictionary<string, object>
						{
							{ "bundleId", _app.GetAppId() },
						});
					}
					else if (_app.Driver is WindowsDriver windowsDriver)
					{
						windowsDriver.CloseApp();
					}
					else
					{
						_app.Driver.TerminateApp(_app.GetAppId());
					}
				});

				if (closeTask.Wait(TimeSpan.FromSeconds(15)))
				{
					return CommandResponse.SuccessEmptyResponse;
				}

				// Normal close timed out — app is likely unresponsive, use force close
				Debug.WriteLine(">>>>> CloseApp timed out after 15s, falling back to ForceCloseApp");
			}
			catch (Exception ex)
			{
				// Normal close failed — fall through to force close
				Debug.WriteLine($">>>>> CloseApp threw an exception, falling back to ForceCloseApp: {ex.Message}");
			}

			return ForceCloseApp(parameters);
		}

		/// <summary>
		/// Force-terminates the app using platform-specific OS commands.
		/// This bypasses Appium/WDA which may be stuck waiting for the app to become idle.
		/// Use when the app is unresponsive (e.g., stuck in an infinite layout loop).
		/// </summary>
		CommandResponse ForceCloseApp(IDictionary<string, object> parameters)
		{
			try
			{
				var appId = _app.GetAppId();
				var testDevice = _app.GetTestDevice();
				var udid = testDevice == TestDevice.iOS
					? _app.Config.GetProperty<string>("Udid")
					: null;

				return ForceClose(testDevice, appId, udid, AppiumProcessRunner.Run);
			}
			catch (Exception ex)
			{
				Debug.WriteLine($">>>>> ForceCloseApp failed: {ex.GetType().Name}");
			}

			return CommandResponse.FailedEmptyResponse;
		}

		internal static CommandResponse ForceClose(TestDevice testDevice, string appId, string? udid,
			Func<AppiumProcessCommand, AppiumProcessResult> runProcess)
		{
			AppiumProcessCommand command;
			var timeout = TimeSpan.FromSeconds(10);

			switch (testDevice)
			{
				case TestDevice.iOS when !string.IsNullOrWhiteSpace(udid):
					command = new AppiumProcessCommand(
						"xcrun",
						["simctl", "terminate", udid, appId],
						timeout,
						"xcrun simctl terminate");
					break;
				case TestDevice.iOS:
					Debug.WriteLine(">>>>> ForceCloseApp: iOS UDID not available, cannot force-terminate via simctl");
					return CommandResponse.FailedEmptyResponse;
				case TestDevice.Android:
					command = new AppiumProcessCommand(
						"adb",
						["shell", "am", "force-stop", appId],
						timeout,
						"adb shell am force-stop");
					break;
				case TestDevice.Mac:
					// A hung app will not process the cooperative Apple Event sent by osascript.
					command = new AppiumProcessCommand(
						"pkill",
						["-9", "-f", appId],
						timeout,
						"pkill");
					break;
				case TestDevice.Windows:
					command = new AppiumProcessCommand(
						"taskkill",
						["/F", "/IM", $"{appId}.exe"],
						timeout,
						"taskkill");
					break;
				default:
					Debug.WriteLine($">>>>> ForceCloseApp: unsupported test device {testDevice}");
					return CommandResponse.FailedEmptyResponse;
			}

			Debug.WriteLine($">>>>> ForceCloseApp: {command.Description}");
			var result = runProcess(command);
			if (result.Succeeded)
				return CommandResponse.SuccessEmptyResponse;

			LogProcessFailure(command.Description, result);
			return CommandResponse.FailedEmptyResponse;
		}

		/// <summary>
		/// Attempts to recover from a HostApp crash so a single crash doesn't cascade into
		/// every following fixture failing OneTimeSetUp. On Android a crash can leave the
		/// system showing an "App keeps stopping" / "isn't responding" dialog that blocks the
		/// relaunched activity (so every subsequent "Go To Test button" wait times out).
		/// This dismisses that dialog, force-stops the app, optionally clears its data
		/// ("hard" — breaks a corrupt-state startup crash loop), then relaunches it.
		/// </summary>
		CommandResponse RecoverFromCrash(IDictionary<string, object> parameters)
		{
			if (_app?.Driver is null)
				return CommandResponse.FailedEmptyResponse;

			var hard = parameters.TryGetValue("hard", out var h) && h is bool hb && hb;

			// Only Android exhibits the system "keeps stopping" dialog that blocks relaunch.
			// For other platforms a force-close + relaunch is the best available recovery.
			if (_app.GetTestDevice() != TestDevice.Android)
			{
				ForceCloseApp(parameters);
				try { LaunchApp(parameters); } catch (Exception ex) { Debug.WriteLine($">>>>> RecoverFromCrash relaunch failed: {ex.Message}"); }
				return CommandResponse.SuccessEmptyResponse;
			}

			var appId = _app.GetAppId();
			try
			{
				// 1. Dismiss any Android system crash/ANR dialog so it can't block the
				//    relaunched activity (BACK closes the dialog, HOME clears the surface).
				RunAdb("shell", "input", "keyevent", "KEYCODE_BACK");
				RunAdb("shell", "input", "keyevent", "KEYCODE_HOME");

				// 2. Force-stop the crashed/looping app to clear its pending-crash state.
				RunAdb("shell", "am", "force-stop", appId);

				// 3. On a hard recovery, clear app data to break a corrupt-state startup
				//    crash loop — the app then starts completely fresh on the next launch.
				if (hard)
					RunAdb("shell", "pm", "clear", appId);

				// 4. Relaunch the app's main activity. Prefer Appium; fall back to adb in
				//    case the driver session is wedged from the crash.
				try
				{
					LaunchApp(parameters);
				}
				catch (Exception ex)
				{
					Debug.WriteLine($">>>>> RecoverFromCrash launch failed, falling back to adb: {ex.Message}");
					var args = _app.Config.GetProperty<Dictionary<string, string>>("TestConfigurationArgs");
					if (args is not null && args.TryGetValue("TEST_CONFIGURATION_ARGS", out var configurationArgs) && !string.IsNullOrEmpty(configurationArgs))
					{
						RunAdb("shell", "am", "start", "-W", "-n", $"{appId}/{appId}.MainActivity",
							"--es", "TEST_CONFIGURATION_ARGS", configurationArgs);
					}
					else
					{
						RunAdb("shell", "monkey", "-p", appId, "-c", "android.intent.category.LAUNCHER", "1");
					}
				}

				return CommandResponse.SuccessEmptyResponse;
			}
			catch (Exception ex)
			{
				Debug.WriteLine($">>>>> RecoverFromCrash failed: {ex.Message}");
			}

			return CommandResponse.FailedEmptyResponse;
		}

		/// <summary>
		/// Runs an <c>adb</c> command with a hard timeout so a wedged emulator can't hang the
		/// test run. Best-effort: failures are logged and swallowed.
		/// </summary>
		static void RunAdb(params string[] args)
		{
			try
			{
				var command = new AppiumProcessCommand(
					"adb",
					args,
					TimeSpan.FromSeconds(15),
					"RunAdb");
				var result = AppiumProcessRunner.Run(command);
				if (!result.Succeeded)
					LogProcessFailure(command.Description, result);
			}
			catch (Exception ex)
			{
				Debug.WriteLine($">>>>> RunAdb failed: {ex.GetType().Name}");
			}
		}

		static void LogProcessFailure(string command, AppiumProcessResult result)
		{
			Debug.WriteLine($">>>>> {command} failed: {result.DescribeFailure()}");
		}

		CommandResponse Back(IDictionary<string, object> parameters)
		{
			if (_app?.Driver is null)
				return CommandResponse.FailedEmptyResponse;

			try
			{
				// Navigate backwards in the history, if possible.
				_app.Driver.Navigate().Back();

				return CommandResponse.SuccessEmptyResponse;
			}
			catch
			{
				return CommandResponse.FailedEmptyResponse;
			}
		}

		CommandResponse Refresh(IDictionary<string, object> parameters)
		{
			if (_app?.Driver is null)
				return CommandResponse.FailedEmptyResponse;

			// Refresh the current page.
			_app.Driver.Navigate().Refresh();

			return CommandResponse.SuccessEmptyResponse;
		}
	}
}