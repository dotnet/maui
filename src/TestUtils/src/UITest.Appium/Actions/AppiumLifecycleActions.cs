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
		readonly Func<ProcessStartInfo, CommandResponse> _runTermination;
		readonly Func<string, bool> _isWindowsImageAbsent;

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
			: this(app, RunTermination)
		{
		}

		internal AppiumLifecycleActions(AppiumApp app, Func<ProcessStartInfo, CommandResponse> runTermination,
			Func<string, bool>? isWindowsImageAbsent = null)
		{
			_app = app;
			_runTermination = runTermination;
			_isWindowsImageAbsent = isWindowsImageAbsent ?? IsWindowsImageAbsent;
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

		CommandResponse LaunchApp(IDictionary<string, object> parameters, bool alreadyStopped = false)
		{
			if (_app?.Driver is null)
				return CommandResponse.FailedEmptyResponse;

			var directLaunch = _app.Config.GetProperty<bool>("DirectLaunch");
			var args = _app.Config.GetProperty<Dictionary<string, string>>("TestConfigurationArgs") ?? new Dictionary<string, string>();
			if (directLaunch &&
				parameters.TryGetValue("testName", out var target) && target is string testName)
			{
				if (_app.GetTestDevice() == TestDevice.Windows &&
					(!args.TryGetValue("test", out var previousTarget) || previousTarget != testName))
					throw new InvalidOperationException("Changing a Windows startup target requires a new driver session.");

				args["test"] = testName;
				_app.Config.SetProperty("TestConfigurationArgs", args);
			}

			if (directLaunch && (_app.GetTestDevice() is TestDevice.iOS or TestDevice.Mac) &&
				!alreadyStopped)
				RequireSuccessfulClose(parameters);

			if (_app.GetTestDevice() == TestDevice.Mac)
			{
				_app.Driver.ExecuteScript("macos: launchApp", new Dictionary<string, object>
				{
					{ "bundleId", _app.GetAppId() },
					{ "environment", args},
				});
				if (_app is AppiumCatalystApp catalystApp)
					catalystApp.DismissWindowRecoveryDialog();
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
				iOSDriver.ExecuteScript("mobile: launchApp", new Dictionary<string, object>
				{
					{ "bundleId", _app.GetAppId() },
					{ "environment", args },
				});
			}
			else if (_app.GetTestDevice() == TestDevice.Android)
			{
				AppiumAndroidApp.ActivateApp(_app, forceRestart: directLaunch);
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
				if (_app.GetTestDevice() == TestDevice.Android)
					AppiumAndroidApp.ActivateApp(_app);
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

			if (_app.GetTestDevice() == TestDevice.Android)
			{
				// am start -S stops the old process and starts with the current intent extras.
				AppiumAndroidApp.ActivateApp(_app, forceRestart: true);
				return CommandResponse.SuccessEmptyResponse;
			}

			if (_app.Config.GetProperty<bool>("DirectLaunch"))
				RequireSuccessfulClose(parameters);
			else
				CloseApp(parameters);
			LaunchApp(parameters, alreadyStopped: true);

			return CommandResponse.SuccessEmptyResponse;
		}

		void RequireSuccessfulClose(IDictionary<string, object> parameters)
		{
			if (CloseApp(parameters, out var closeError).Result != CommandResponseResult.Success)
				throw new InvalidOperationException("App termination failed; refusing to relaunch with stale startup state.", closeError);
		}

		CommandResponse CloseApp(IDictionary<string, object> parameters) => CloseApp(parameters, out _);

		CommandResponse CloseApp(IDictionary<string, object> parameters, out Exception? closeError)
		{
			closeError = null;
			try
			{
				if (_app is null || _app.Driver is null)
					return CommandResponse.FailedEmptyResponse;

				if (_app.AppState == ApplicationState.NotRunning)
					return CommandResponse.SuccessEmptyResponse;
			}
			catch (Exception ex)
			{
				closeError = ex;
				// App might be too locked up to even report state — try force close
				return ForceCloseAppAndWaitForMac(parameters);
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
						if (_app.Config.GetProperty<bool>("DirectLaunch") && !WaitForNotRunning())
							throw new InvalidOperationException("macOS termination did not reach NotRunning.");
					}
					else if (_app.Driver is WindowsDriver windowsDriver)
					{
						windowsDriver.CloseApp();
					}
					else
					{
						if (!_app.Driver.TerminateApp(_app.GetAppId()) && _app.AppState != ApplicationState.NotRunning)
							throw new InvalidOperationException("Appium could not terminate the app.");
					}
				});

				if (closeTask.Wait(TimeSpan.FromSeconds(15)))
					return CommandResponse.SuccessEmptyResponse;

				// Normal close timed out — app is likely unresponsive, use force close
				Debug.WriteLine(">>>>> CloseApp timed out after 15s, falling back to ForceCloseApp");
			}
			catch (Exception ex)
			{
				// Normal close failed — fall through to force close
				closeError = ex.GetBaseException();
				Debug.WriteLine($">>>>> CloseApp threw an exception, falling back to ForceCloseApp: {ex.Message}");
			}

			return ForceCloseAppAndWaitForMac(parameters);
		}

		CommandResponse ForceCloseAppAndWaitForMac(IDictionary<string, object> parameters)
		{
			if (_app.GetTestDevice() != TestDevice.Mac || !_app.Config.GetProperty<bool>("DirectLaunch"))
				return ForceCloseApp(parameters);

			try
			{
				var closeTask = Task.Run(() =>
				{
					var result = ForceCloseApp(parameters);
					if (result.Result != CommandResponseResult.Success)
						return result;

					return WaitForNotRunning()
						? CommandResponse.SuccessEmptyResponse
						: CommandResponse.FailedEmptyResponse;
				});

				return closeTask.Wait(TimeSpan.FromSeconds(15))
					? closeTask.Result
					: CommandResponse.FailedEmptyResponse;
			}
			catch (Exception ex)
			{
				Debug.WriteLine($">>>>> Mac force close verification failed: {ex.Message}");
				return CommandResponse.FailedEmptyResponse;
			}
		}

		bool WaitForNotRunning()
		{
			var timeout = Stopwatch.StartNew();
			while (timeout.Elapsed < TimeSpan.FromSeconds(5))
			{
				if (_app.AppState == ApplicationState.NotRunning)
					return true;

				Thread.Sleep(100);
			}

			return _app.AppState == ApplicationState.NotRunning;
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

				if (testDevice == TestDevice.iOS)
				{
					var udid = _app.Config.GetProperty<string>("Udid");
					if (!string.IsNullOrEmpty(udid))
					{
						Debug.WriteLine($">>>>> ForceCloseApp: xcrun simctl terminate {udid} {appId}");
						return _runTermination(new ProcessStartInfo
						{
							FileName = "xcrun",
							ArgumentList = { "simctl", "terminate", udid, appId },
							RedirectStandardOutput = true,
							RedirectStandardError = true,
							UseShellExecute = false,
						});
					}
					else
					{
						Debug.WriteLine(">>>>> ForceCloseApp: iOS UDID not available, cannot force-terminate via simctl");
					}
				}
				else if (testDevice == TestDevice.Android)
				{
					Debug.WriteLine($">>>>> ForceCloseApp: adb shell am force-stop {appId}");
					var startInfo = CreateAdbStartInfo();
					foreach (var argument in new[] { "shell", "am", "force-stop", appId })
						startInfo.ArgumentList.Add(argument);
					return _runTermination(startInfo);
				}
				else if (testDevice == TestDevice.Mac)
				{
					// Use pkill -9 instead of osascript "tell app to quit" because a hung app
					// won't process the cooperative Apple Event from osascript.
					Debug.WriteLine($">>>>> ForceCloseApp: macOS force-kill for {appId}");
					return _runTermination(new ProcessStartInfo
					{
						FileName = "pkill",
						ArgumentList = { "-9", "-f", appId },
						RedirectStandardOutput = true,
						RedirectStandardError = true,
						UseShellExecute = false,
					});
				}
				else if (testDevice == TestDevice.Windows)
				{
					var appPath = _app.Config.GetProperty<string>("AppPath");
					var imageName = appPath?.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) == true
						? Path.GetFileName(appPath.Replace('\\', '/'))
						: $"{appId}.exe";
					Debug.WriteLine($">>>>> ForceCloseApp: Windows taskkill for {imageName}");
					var result = _runTermination(new ProcessStartInfo
					{
						FileName = "taskkill",
						ArgumentList = { "/F", "/IM", imageName },
						RedirectStandardOutput = true,
						RedirectStandardError = true,
						UseShellExecute = false,
					});
					// taskkill also fails when the process has already exited.
					return result.Result != CommandResponseResult.Success && _isWindowsImageAbsent(imageName)
						? CommandResponse.SuccessEmptyResponse
						: result;
				}
			}
			catch (Exception ex)
			{
				Debug.WriteLine($">>>>> ForceCloseApp failed: {ex.Message}");
			}

			return CommandResponse.FailedEmptyResponse;
		}

		static bool IsWindowsImageAbsent(string imageName)
		{
			if (!OperatingSystem.IsWindows())
				return false;

			var processes = Process.GetProcessesByName(Path.GetFileNameWithoutExtension(imageName));
			foreach (var process in processes)
				process.Dispose();

			return processes.Length == 0;
		}

		static CommandResponse RunTermination(ProcessStartInfo startInfo)
		{
			using var process = Process.Start(startInfo);
			if (process is null)
				return CommandResponse.FailedEmptyResponse;

			process.OutputDataReceived += static (_, _) => { };
			process.ErrorDataReceived += static (_, _) => { };
			process.BeginOutputReadLine();
			process.BeginErrorReadLine();
			if (!process.WaitForExit(10000))
			{
				try
				{ process.Kill(); }
				catch { }
				Debug.WriteLine($"Termination command timed out: {startInfo.FileName}");
				return CommandResponse.FailedEmptyResponse;
			}

			if (process.ExitCode != 0)
				Debug.WriteLine($"Termination command failed: {startInfo.FileName}, exit code {process.ExitCode}");
			return process.ExitCode == 0 ? CommandResponse.SuccessEmptyResponse : CommandResponse.FailedEmptyResponse;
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
				try
				{ LaunchApp(parameters); }
				catch (Exception ex) { Debug.WriteLine($">>>>> RecoverFromCrash relaunch failed: {ex.Message}"); }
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
					var arguments = new List<string> { "shell", "am", "start", "-W", "-S", "-n", $"{appId}/{appId}.MainActivity" };
					var configuration = _app.Config.GetProperty<Dictionary<string, string>>("TestConfigurationArgs");
					if (configuration is not null)
					{
						foreach (var argument in configuration.Where(pair => pair.Key is "test" or "TEST_CONFIGURATION_ARGS"))
							arguments.AddRange(new[] { "--es", argument.Key, StartupArguments.QuoteAndroidShell(argument.Value) });
					}
					RunAdb(arguments.ToArray());
				}

				return CommandResponse.SuccessEmptyResponse;
			}
			catch (Exception ex)
			{
				Debug.WriteLine($">>>>> RecoverFromCrash failed: {ex.Message}");
			}

			return CommandResponse.FailedEmptyResponse;
		}

		ProcessStartInfo CreateAdbStartInfo()
		{
			var startInfo = new ProcessStartInfo
			{
				FileName = "adb",
				RedirectStandardOutput = true,
				RedirectStandardError = true,
				UseShellExecute = false,
			};
			var udid = _app.Config.GetProperty<string>("Udid");
			if (!string.IsNullOrEmpty(udid))
			{
				startInfo.ArgumentList.Add("-s");
				startInfo.ArgumentList.Add(udid);
			}
			return startInfo;
		}

		/// <summary>
		/// Runs an <c>adb</c> command with a hard timeout so a wedged emulator can't hang the
		/// test run. Best-effort: failures are logged and swallowed.
		/// </summary>
		void RunAdb(params string[] args)
		{
			try
			{
				var psi = CreateAdbStartInfo();
				foreach (var a in args)
					psi.ArgumentList.Add(a);

				using var process = Process.Start(psi);
				if (process is not null)
				{
					// Drain stdout/stderr so a chatty command (e.g. `adb shell monkey`) can't fill
					// the pipe buffer and deadlock WaitForExit. The output is unused, so discard it.
					process.OutputDataReceived += static (_, _) => { };
					process.ErrorDataReceived += static (_, _) => { };
					process.BeginOutputReadLine();
					process.BeginErrorReadLine();
					if (!process.WaitForExit(15000))
					{
						Debug.WriteLine($">>>>> RunAdb timed out: adb {string.Join(' ', args)}");
						try
						{ process.Kill(); }
						catch { /* best effort */ }
					}
				}
			}
			catch (Exception ex)
			{
				Debug.WriteLine($">>>>> RunAdb failed (adb {string.Join(' ', args)}): {ex.Message}");
			}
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