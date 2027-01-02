using System.Diagnostics;
using System.Reflection;
#if MACUITEST
using System.Runtime.InteropServices;
#endif
using System.Text.RegularExpressions;
using ImageMagick;
using ImageMagick.Drawing;
using NUnit.Framework;
using NUnit.Framework.Constraints;
using UITest.Appium;
using UITest.Appium.NUnit;
using UITest.Core;
using VisualTestUtils;
using VisualTestUtils.MagickNet;

namespace Microsoft.Maui.TestCases.Tests
{
#if ANDROID
	[TestFixture(TestDevice.Android)]
#elif IOSUITEST
	[TestFixture(TestDevice.iOS)]
#elif MACUITEST
	[TestFixture(TestDevice.Mac)]
#elif WINTEST
		[TestFixture(TestDevice.Windows)]
#endif
	public abstract class UITest : UITestBase
	{
		string _defaultiOSVersion = "18.5";

		protected const int SetupMaxRetries = 1;
		protected const int InstrumentationCrashMaxRetries = 1;

		/// <summary>
		/// Detects if an exception indicates an Android UiAutomator2 instrumentation crash
		/// or other infrastructure failure that requires session recreation.
		/// </summary>
		private static bool IsInstrumentationCrash(Exception e)
		{
			var message = e.ToString(); // Includes InnerException
			return
				message.Contains("instrumentation process is not running", StringComparison.OrdinalIgnoreCase) ||
				message.Contains("socket hang up", StringComparison.OrdinalIgnoreCase) ||
				message.Contains("Can't find service: package", StringComparison.OrdinalIgnoreCase) ||
				message.Contains("Could not proxy command to remote server", StringComparison.OrdinalIgnoreCase) ||
				message.Contains("ECONNRESET", StringComparison.OrdinalIgnoreCase) ||
				message.Contains("ECONNREFUSED", StringComparison.OrdinalIgnoreCase) ||
				message.Contains("Connection refused", StringComparison.OrdinalIgnoreCase) ||
				message.Contains("InvalidSessionIdException", StringComparison.OrdinalIgnoreCase) ||
				message.Contains("NoSuchDriverException", StringComparison.OrdinalIgnoreCase) ||
				message.Contains("session is either terminated or not started", StringComparison.OrdinalIgnoreCase) ||
				message.Contains("UiAutomator2 server", StringComparison.OrdinalIgnoreCase) ||
				message.Contains("device offline", StringComparison.OrdinalIgnoreCase);
		}
		readonly VisualRegressionTester _visualRegressionTester;
		readonly IImageEditorFactory _imageEditorFactory;
		readonly VisualTestContext _visualTestContext;

		protected virtual string? StartupTest => null;

		protected bool UseDirectLaunch
		{
			get
			{
				if (StartupTest is null)
					return false;

				var setting = Environment.GetEnvironmentVariable($"MAUI_UITEST_DIRECT_LAUNCH_{_testDevice.ToString().ToUpperInvariant()}")
					?? Environment.GetEnvironmentVariable("MAUI_UITEST_DIRECT_LAUNCH");
				return setting is null
					? _testDevice is TestDevice.Android or TestDevice.iOS or TestDevice.Mac
					: bool.TryParse(setting, out var enabled) && enabled;
			}
		}

		protected UITest(TestDevice testDevice) : base(testDevice)
		{
			_visualRegressionTester = CreateVisualRegressionTester(new MagickNetVisualComparer());
			_imageEditorFactory = new MagickNetImageEditorFactory();
			_visualTestContext = new VisualTestContext();
		}

		static VisualRegressionTester CreateVisualRegressionTester(IVisualComparer comparer)
		{
			string? ciArtifactsDirectory = Environment.GetEnvironmentVariable("BUILD_ARTIFACTSTAGINGDIRECTORY");
			if (ciArtifactsDirectory != null)
				ciArtifactsDirectory = Path.Combine(ciArtifactsDirectory, "Controls.TestCases.Shared.Tests");

			string projectRootDirectory = AppDomain.CurrentDomain.BaseDirectory;

			return new VisualRegressionTester(testRootDirectory: projectRootDirectory,
				visualComparer: comparer,
				visualDiffGenerator: new MagickNetVisualDiffGenerator(),
				ciArtifactsDirectory: ciArtifactsDirectory);
		}

		public override IConfig GetTestConfig()
		{
			var frameworkVersion = "net10.0";
#if DEBUG
			var configuration = "Debug";
#else
			var configuration = "Release";
#endif

			IConfig config = new Config();
			config.SetProperty("AppId", "com.microsoft.maui.uitests");
			config.SetProperty("DirectLaunch", UseDirectLaunch);
			if (UseDirectLaunch)
				config.SetTestConfigurationArg("test", StartupTest!);

			switch (_testDevice)
			{
				case TestDevice.Android:
					config.SetProperty("DeviceName", Environment.GetEnvironmentVariable("DEVICE_SKIN") ?? "");
					config.SetProperty("PlatformVersion", Environment.GetEnvironmentVariable("PLATFORM_VERSION") ?? "");
					config.SetProperty("Udid", Environment.GetEnvironmentVariable("DEVICE_UDID") ?? "");
					config.SetProperty("Headless", bool.Parse(Environment.GetEnvironmentVariable("HEADLESS") ?? "false"));
					break;
				case TestDevice.iOS:
					string udid = Environment.GetEnvironmentVariable("DEVICE_UDID") ?? "";
					if (!string.IsNullOrEmpty(udid))
					{
						config.SetProperty("Udid", udid);
					}
					else
					{
						config.SetProperty("DeviceName", Environment.GetEnvironmentVariable("DEVICE_NAME") ?? "iPhone Xs");
						config.SetProperty("PlatformVersion", Environment.GetEnvironmentVariable("PLATFORM_VERSION") ?? _defaultiOSVersion);
					}

					config.SetProperty("Headless", bool.Parse(Environment.GetEnvironmentVariable("HEADLESS") ?? "false"));
					break;
				case TestDevice.Mac:
					var macAppPath = Environment.GetEnvironmentVariable("MAC_APP_PATH") ?? "";
					if (!string.IsNullOrEmpty(macAppPath))
					{
						config.SetProperty("AppPath", macAppPath);
					}
					break;
				case TestDevice.Windows:
					var appProjectFolder = Path.Combine(Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location)!, "..\\..\\..\\Controls.TestCases.HostApp");
					var windowsExe = "Controls.TestCases.HostApp.exe";
					var windowsExePath = Path.Combine(appProjectFolder, $"{configuration}\\{frameworkVersion}-windows10.0.20348.0\\win-x64\\{windowsExe}");
					var windowsExePath19041 = Path.Combine(appProjectFolder, $"{configuration}\\{frameworkVersion}-windows10.0.19041.0\\win-x64\\{windowsExe}");

					if (!File.Exists(windowsExePath) && File.Exists(windowsExePath19041))
					{
						windowsExePath = windowsExePath19041;
					}

					var appPath = string.IsNullOrEmpty(Environment.GetEnvironmentVariable("WINDOWS_APP_PATH"))
					   ? windowsExePath
					   : Environment.GetEnvironmentVariable("WINDOWS_APP_PATH");
					config.SetProperty("AppPath", appPath);
					break;
			}

			// This currently doesn't work
			if (!String.IsNullOrEmpty(TestContext.CurrentContext.Test.ClassName))
			{
				config.SetTestConfigurationArg("StartingTestClass", TestContext.CurrentContext.Test.ClassName);
			}

			var commandLineArgs = Environment.GetEnvironmentVariable("TEST_CONFIGURATION_ARGS") ?? "";
			if (!String.IsNullOrEmpty(commandLineArgs))
			{
				config.SetTestConfigurationArg("TEST_CONFIGURATION_ARGS", commandLineArgs);
			}

			// Pass log file path to app if set - app will write ILogger output to this file
			var logFilePath = Environment.GetEnvironmentVariable("MAUI_LOG_FILE") ?? "";
			if (!String.IsNullOrEmpty(logFilePath))
			{
				config.SetTestConfigurationArg("MAUI_LOG_FILE", logFilePath);
			}

			return config;
		}

		public override void Reset()
		{
			if (_testDevice == TestDevice.Windows && UseDirectLaunch)
				base.Reset();
			else
				App.ResetApp();

			MarkFixtureLaunchReady();
		}

		public override void Close()
		{
			App.CloseApp();
		}

		public override void LaunchAppWithTest()
		{
			App.LaunchApp();
		}

		/// <summary>
		/// Verifies the screenshots and returns an exception in case of failure.
		/// </summary>
		/// <remarks>
		/// This is especially useful when capturing multiple screenshots in a single UI test.
		/// </remarks>
		/// <example>
		/// <code>
		/// Exception? exception = null;
		/// VerifyScreenshotOrSetException(ref exception, "MyScreenshotName");
		/// VerifyScreenshotOrSetException(ref exception, "MyOtherScreenshotName");
		/// if (exception is not null) throw exception;
		/// </code>
		/// </example>
		public void VerifyScreenshotOrSetException(
			ref Exception? exception,
			string? name = null,
			TimeSpan? retryDelay = null,
			TimeSpan? retryTimeout = null,
			int cropLeft = 0,
			int cropRight = 0,
			int cropTop = 0,
			int cropBottom = 0,
			double tolerance = 0.0
#if MACUITEST || WINTEST
			, bool includeTitleBar = false
#endif
			)
		{
			try
			{
				VerifyScreenshot(name, retryDelay, retryTimeout, cropLeft, cropRight, cropTop, cropBottom, tolerance
#if MACUITEST || WINTEST
				, includeTitleBar
#endif
				);
			}
			catch (Exception ex)
			{
				exception ??= ex;
			}
		}

		/// <summary>
		/// Verifies a screenshot by comparing it against a baseline image and throws an exception if verification fails.
		/// </summary>
		/// <param name="name">Optional name for the screenshot. If not provided, a default name will be used.</param>
		/// <param name="retryDelay">Optional delay between retry attempts when verification fails. Default is 500ms.</param>
		/// <param name="retryTimeout">Optional total time to keep retrying before giving up. If not specified, only one retry is attempted.
		/// Use this for animations with variable completion times (e.g., retryTimeout: TimeSpan.FromSeconds(2)).</param>
		/// <param name="cropLeft">Number of pixels to crop from the left of the screenshot.</param>
		/// <param name="cropRight">Number of pixels to crop from the right of the screenshot.</param>
		/// <param name="cropTop">Number of pixels to crop from the top of the screenshot.</param>
		/// <param name="cropBottom">Number of pixels to crop from the bottom of the screenshot.</param>
		/// <param name="tolerance">Tolerance level for image comparison as a percentage from 0 to 100.</param>
#if MACUITEST || WINTEST
		/// <param name="includeTitleBar">Whether to include the title bar in the screenshot comparison.</param>
#endif
		/// <remarks>
		/// This method immediately throws an exception if the screenshot verification fails.
		/// For batch verification of multiple screenshots, consider using <see cref="VerifyScreenshotOrSetException"/> instead.
		/// </remarks>
		/// <example>
		/// <code>
		/// // Exact match (no tolerance)
		/// VerifyScreenshot("LoginScreen");
		/// 
		/// // Allow 2% difference for dynamic content
		/// VerifyScreenshot("DashboardWithTimestamp", tolerance: 2.0);
		/// 
		/// // Allow 5% difference for animations or slight rendering variations
		/// VerifyScreenshot("ButtonHoverState", tolerance: 5.0);
		/// 
		/// // Keep retrying for up to 2 seconds (useful for animations)
		/// VerifyScreenshot("AnimatedElement", retryTimeout: TimeSpan.FromSeconds(2));
		/// 
		/// // Combined with cropping and tolerance
		/// VerifyScreenshot("HeaderSection", cropTop: 50, cropBottom: 100, tolerance: 3.0);
		/// </code>
		/// </example>
		public void VerifyScreenshot(
			string? name = null,
			TimeSpan? retryDelay = null,
			TimeSpan? retryTimeout = null,
			int cropLeft = 0,
			int cropRight = 0,
			int cropTop = 0,
			int cropBottom = 0,
			double tolerance = 0.0 // Add tolerance parameter (0.05 = 5%)
#if MACUITEST || WINTEST
			, bool includeTitleBar = false
#endif
		)
		{
			retryDelay ??= TimeSpan.FromMilliseconds(500);

			// If retryTimeout is specified, keep retrying until timeout expires
			// Otherwise, just retry once (backward compatible behavior)
			if (retryTimeout.HasValue)
			{
				var stopwatch = System.Diagnostics.Stopwatch.StartNew();
				Exception? lastException = null;

				while (stopwatch.Elapsed < retryTimeout.Value)
				{
					try
					{
						Verify(name);
						return; // Success
					}
					catch (Exception ex)
					{
						lastException = ex;
						if (stopwatch.Elapsed + retryDelay.Value < retryTimeout.Value)
						{
							Thread.Sleep(retryDelay.Value);
						}
					}
				}

				// Final attempt after timeout
				try
				{
					Verify(name);
				}
				catch
				{
					throw lastException ?? new InvalidOperationException("Screenshot verification failed");
				}
			}
			else
			{
				// Original behavior: retry once
				try
				{
					Verify(name);
				}
				catch
				{
					Thread.Sleep(retryDelay.Value);
					Verify(name);
				}
			}

			void Verify(string? name)
			{
				string deviceName = GetTestConfig().GetProperty<string>("DeviceName") ?? string.Empty;


				// Remove the XHarness suffix if present
				deviceName = deviceName.Replace(" - created by XHarness", "", StringComparison.Ordinal);

				/*
				Determine the environmentName, used as the directory name for visual testing snaphots. Here are the rules/conventions:
				- Names are lower case, no spaces.
				- By default, the name matches the platform (android, ios, windows, or mac).
				- Each platform has a default device (or set of devices) - if the snapshot matches the default no suffix is needed (e.g. just ios).
				- If tests are run on secondary devices that produce different snapshots, the device name is used as suffix (e.g. ios-iphonex).
				- If tests are run on secondary devices with multiple OS versions that produce different snapshots, both device name and os version are
				used as a suffix (e.g. ios-iphonex-16_4). We don't have any cases of this today but may eventually. The device name comes first here,
				before os version, because most visual testing differences come from different sceen size (a device thing), not OS version differences,
				but both can happen.
				*/
				string environmentName = "";
				switch (_testDevice)
				{
					case TestDevice.Android:
						environmentName = "android";
						var deviceApiLevel = (long?)((AppiumApp)App).Driver.Capabilities.GetCapability("deviceApiLevel")
							?? throw new InvalidOperationException("deviceApiLevel capability is missing or null.");
						var deviceScreenSize = (string?)((AppiumApp)App).Driver.Capabilities.GetCapability("deviceScreenSize")
							?? throw new InvalidOperationException("deviceScreenSize capability is missing or null.");
						var deviceScreenDensity = (long?)((AppiumApp)App).Driver.Capabilities.GetCapability("deviceScreenDensity")
							?? throw new InvalidOperationException("deviceScreenDensity capability is missing or null.");

						if (deviceApiLevel == 36)
						{
							environmentName = "android-notch-36";
						}

						if (!((deviceApiLevel == 30 && (deviceScreenSize.Equals("1080x1920", StringComparison.OrdinalIgnoreCase) || deviceScreenSize.Equals("1920x1080", StringComparison.OrdinalIgnoreCase)) && deviceScreenDensity == 420) ||
								(deviceApiLevel == 36 && (deviceScreenSize.Equals("1440x2960", StringComparison.OrdinalIgnoreCase) || deviceScreenSize.Equals("2960x1440", StringComparison.OrdinalIgnoreCase)) && deviceScreenDensity == 560)))
						{
							Assert.Fail($"Android visual tests should be run on an API30 emulator image with 1080x1920 420dpi screen or API36 emulator image with 1440x2960 560dpi screen, but the current device is API {deviceApiLevel} with a {deviceScreenSize} {deviceScreenDensity}dpi screen. Follow the steps on the MAUI UI testing wiki to launch the Android emulator with the right image.");
						}
						break;

					case TestDevice.iOS:
						var platformVersion = (string?)((AppiumApp)App).Driver.Capabilities.GetCapability("platformVersion")
							?? throw new InvalidOperationException("platformVersion capability is missing or null.");
						var udid = (string?)((AppiumApp)App).Driver.Capabilities.GetCapability("udid");
						var device = (string?)((AppiumApp)App).Driver.Capabilities.GetCapability("deviceName")
							?? ((udid is not null) ? String.Empty : throw new InvalidOperationException("deviceName capability is missing or null."));

						environmentName = "ios";

						// Check for iOS 26+ (handles 26.0, 26.1, 26.2, etc.)
						// Also check device name which may contain "iOS 26.x" for simulator naming
						if (platformVersion.StartsWith("26.", StringComparison.Ordinal) || platformVersion.StartsWith("26", StringComparison.Ordinal))
						{
							environmentName = "ios-26";
						}
						else if (device.Contains(" Xs", StringComparison.OrdinalIgnoreCase) && platformVersion == _defaultiOSVersion)
						{
							environmentName = "ios";
						}
						else if (deviceName == "iPhone Xs (iOS 17.2)" || (device.Contains(" Xs", StringComparison.OrdinalIgnoreCase) && platformVersion == "17.2"))
						{
							environmentName = "ios";
						}
						else if (deviceName == "iPhone X (iOS 16.4)" || (device.Contains(" X", StringComparison.OrdinalIgnoreCase) && platformVersion == "16.4"))
						{
							environmentName = "ios-iphonex";
						}
						else
						{
							//Assert.Fail($"iOS visual tests should be run on iPhone Xs (iOS {_defaultiOSVersion}) or iPhone X (iOS 16.4) simulator images, but the current device is '{deviceName}' '{platformVersion}'. Follow the steps on the MAUI UI testing wiki.");
						}
						break;

					case TestDevice.Windows:
						environmentName = "windows";

						// Check if the Windows CV1 handler is selected via TEST_CONFIGURATION_ARGS.
						// This uses a separate snapshot directory for visual regression testing
						var testConfigurationArgs = Environment.GetEnvironmentVariable("TEST_CONFIGURATION_ARGS") ?? "";
						if (testConfigurationArgs.Contains("UseWindowsCV1:true", StringComparison.OrdinalIgnoreCase))
						{
							environmentName = "windows-cv1";
						}
						break;

					case TestDevice.Mac:
						environmentName = "mac";
						break;

					default:
						throw new NotImplementedException($"Unknown device type {_testDevice}");
				}

				name ??= TestContext.CurrentContext.Test.MethodName ?? TestContext.CurrentContext.Test.Name;

				// Currently Android is the OS with the ripple animations, but Windows may also have some animations
				// that need to finish before taking a screenshot.
				if (_testDevice == TestDevice.Android)
				{
					Thread.Sleep(350);
				}

#if MACUITEST
				byte[] screenshotPngBytes = TakeScreenshot() ?? throw new InvalidOperationException("Failed to get screenshot");
#else
				byte[] screenshotPngBytes = App.Screenshot() ?? throw new InvalidOperationException("Failed to get screenshot");
#endif

				var actualImage = new ImageSnapshot(screenshotPngBytes, ImageSnapshotFormat.PNG);
				IImageEditor? androidImageEditor = null;

				int androidStatusBarHeight = 0;
				int androidNavigationBarHeight = 0;
				int androidNavigationBarLeft = 0;
				int androidNavigationBarRight = 0;
				if (_testDevice == TestDevice.Android && (cropTop <= 0 || cropBottom <= 0 || cropLeft <= 0 || cropRight <= 0))
				{
					var systemBars = App.GetSystemBars();
					if (cropTop <= 0)
					{
						androidStatusBarHeight = GetSystemBarValue("statusBar", "height");
					}

					if (cropBottom <= 0 || cropLeft <= 0 || cropRight <= 0)
					{
						if (!systemBars.TryGetValue("navigationBar", out var barObject) ||
							barObject is not IDictionary<string, object> navigationBar ||
							!navigationBar.TryGetValue("visible", out var visibleObject) ||
							visibleObject is not bool visible)
						{
							throw new InvalidOperationException("Unable to read Android navigationBar visibility from GetSystemBars().");
						}

						androidNavigationBarHeight = GetAndroidGestureNavigationCrop(environmentName, visible);
						if (visible)
						{
							androidImageEditor = _imageEditorFactory.CreateImageEditor(actualImage);
							(int width, int height) = androidImageEditor.GetSize();

							int x = GetSystemBarValue("navigationBar", "x");
							int y = GetSystemBarValue("navigationBar", "y");
							int barWidth = GetSystemBarValue("navigationBar", "width");
							int barHeight = GetSystemBarValue("navigationBar", "height");
							if (x > width - barWidth || y > height - barHeight)
							{
								throw new InvalidOperationException($"GetSystemBars() returned Android navigationBar bounds outside the {width}x{height} screenshot.");
							}

							if (barWidth > 0 && barHeight > 0)
							{
								// Crop the bar's thickness at its reported edge, not its full landscape height.
								if (barWidth >= barHeight && y + barHeight == height)
								{
									androidNavigationBarHeight = barHeight;
								}
								else if (barHeight > barWidth && x == 0)
								{
									androidNavigationBarLeft = barWidth;
								}
								else if (barHeight > barWidth && x + barWidth == width)
								{
									androidNavigationBarRight = barWidth;
								}
								else
								{
									throw new InvalidOperationException("GetSystemBars() returned Android navigationBar bounds that do not occupy the bottom, left, or right screenshot edge.");
								}
							}
						}
					}

					int GetSystemBarValue(string barName, string key)
					{
						if (!systemBars.TryGetValue(barName, out var barObject) ||
							barObject is not IDictionary<string, object> bar ||
							!bar.TryGetValue(key, out var value) ||
							value is null)
						{
							throw new InvalidOperationException($"Unable to read Android {barName}.{key} from GetSystemBars(). Screenshot cropping requires this value.");
						}

						int result = Convert.ToInt32(value);
						if (result < 0)
						{
							throw new InvalidOperationException($"GetSystemBars() returned an invalid Android {barName}.{key}: {result}.");
						}

						return result;
					}
				}

				// For Android and iOS, crop off the OS status bar at the top since it's not part of the
				// app itself and contains the time, which always changes. For WinUI, crop off the title
				// bar at the top as it varies slightly based on OS theme and is also not part of the app.
				int cropFromTop = _testDevice switch
				{
					TestDevice.Android => androidStatusBarHeight,
					TestDevice.iOS => environmentName == "ios-iphonex" ? 90 : 110,
					TestDevice.Windows => 32,
					TestDevice.Mac => 29,
					_ => 0,
				};

#if MACUITEST || WINTEST
				if (includeTitleBar)
				{
					cropFromTop = 0;
				}
#endif

				// For Android, crop the navigation bar here only when it occupies the bottom.
				// For iOS, crop the home indicator at the bottom.
				int cropFromBottom = _testDevice switch
				{
					TestDevice.Android => androidNavigationBarHeight,
					TestDevice.iOS => 40,
					_ => 0,
				};

				int cropFromLeft = androidNavigationBarLeft;
				int cropFromRight = androidNavigationBarRight;

				cropFromLeft = cropLeft > 0 ? cropLeft : cropFromLeft;
				cropFromRight = cropRight > 0 ? cropRight : cropFromRight;
				cropFromTop = cropTop > 0 ? cropTop : cropFromTop;
				cropFromBottom = cropBottom > 0 ? cropBottom : cropFromBottom;

				if (cropFromLeft > 0 || cropFromRight > 0 || cropFromTop > 0 || cropFromBottom > 0)
				{
					IImageEditor imageEditor = androidImageEditor ?? _imageEditorFactory.CreateImageEditor(actualImage);
					(int width, int height) = imageEditor.GetSize();

					if (_testDevice == TestDevice.Android &&
						(cropFromLeft >= width - cropFromRight || cropFromTop >= height - cropFromBottom))
					{
						throw new InvalidOperationException($"Screenshot crops must leave a positive image size within the {width}x{height} screenshot.");
					}

					imageEditor.Crop(cropFromLeft, cropFromTop, width - cropFromLeft - cropFromRight, height - cropFromTop - cropFromBottom);

					actualImage = imageEditor.GetUpdatedImage();
				}

				var tester = _visualRegressionTester;
#if WINTEST
				if (App is AppiumWindowsApp)
				{
					// WinCore captures the OS frame. Exclude its one-pixel outline on edges
					// that weren't already cropped, without trimming application content.
					tester = CreateVisualRegressionTester(new MagickNetVisualComparer(
						insetLeft: cropFromLeft == 0 ? 1u : 0,
						insetTop: cropFromTop == 0 ? 1u : 0,
						insetRight: cropFromRight == 0 ? 1u : 0,
						insetBottom: cropFromBottom == 0 ? 1u : 0));
				}
#endif

				// Apply tolerance if specified
				if (tolerance > 0)
				{
					VerifyWithTolerance(tester, name!, actualImage, environmentName, tolerance);
				}
				else
				{
					try
					{
						tester.VerifyMatchesSnapshot(name!, actualImage, environmentName: environmentName, testContext: _visualTestContext);
					}
					catch (VisualTestFailedException ex) when (_testDevice == TestDevice.iOS && environmentName == "ios-26" && ex.Message.Contains("size differs", StringComparison.Ordinal))
					{
						throw new InvalidOperationException(
							$"{ex.Message}\n\n" +
							"iOS 26 visual tests require an iPhone 11 Pro simulator for correct screen resolution.\n" +
							"To create the simulator, run:\n" +
							"  xcrun simctl create \"iPhone 11 Pro\" com.apple.CoreSimulator.SimDeviceType.iPhone-11-Pro com.apple.CoreSimulator.SimRuntime.iOS-26-0\n\n" +
							"Then run the tests targeting the new simulator.",
							ex);
					}
				}
			}
		}

		internal static int GetAndroidGestureNavigationCrop(string environmentName, bool navigationBarVisible)
		{
			// Appium reports gesture navigation as hidden with zero bounds on the API 36 test emulator.
			return !navigationBarVisible && environmentName == "android-notch-36" ? 52 : 0;
		}

		void VerifyWithTolerance(VisualRegressionTester tester, string name, ImageSnapshot actualImage, string environmentName, double tolerance)
		{
			if (tolerance > 15)
			{
				throw new ArgumentException($"Tolerance {tolerance}% exceeds the acceptable limit. Please review whether this requires a different test or if it is a bug.");
			}

			try
			{
				tester.VerifyMatchesSnapshot(name, actualImage, environmentName: environmentName, testContext: _visualTestContext);
			}
			catch (Exception ex) when (IsVisualDifferenceException(ex))
			{
				var difference = ExtractDifferencePercentage(ex);
				if (difference <= tolerance)
				{
					// Log warning but pass test
					TestContext.WriteLine($"Visual difference {difference}% within tolerance {tolerance}% for '{name}' on {environmentName}");
					return;
				}
				throw; // Re-throw if exceeds tolerance
			}
		}

		bool IsVisualDifferenceException(Exception ex)
		{
			// Check if this is a visual regression failure
			return ex.GetType().Name.Contains("Assert", StringComparison.Ordinal) ||
				   ex.Message.Contains("Snapshot different", StringComparison.Ordinal) ||
				   ex.Message.Contains("baseline", StringComparison.Ordinal) ||
				   ex.Message.Contains("different", StringComparison.Ordinal);
		}

		double ExtractDifferencePercentage(Exception ex)
		{
			var message = ex.Message;

			// Extract percentage from pattern: "X.XX% difference" or "X,XX% difference"
			var match = Regex.Match(message, @"(\d+[.,]\d+)%\s*difference", RegexOptions.IgnoreCase);
			if (match.Success)
			{
				var percentageString = match.Groups[1].Value.Replace(',', '.');
				if (double.TryParse(percentageString, System.Globalization.NumberStyles.Float,
					System.Globalization.CultureInfo.InvariantCulture, out var percentage))
				{
					return percentage;
				}
			}

			// If can't extract specific percentage, throw an exception to indicate failure
			throw new InvalidOperationException("Unable to extract difference percentage from exception message.");
		}

		protected void VerifyInternetConnectivity()
		{
			try
			{
				App.WaitForElement("NoInternetAccessLabel", timeout: TimeSpan.FromSeconds(30));
				Assert.Inconclusive("This device doesn't have internet access");
			}
			catch (TimeoutException)
			{
				// Continue with the test
			}
		}

		protected virtual void TryToResetTestState()
		{
			if (!UseDirectLaunch)
				Reset();
		}

		protected override void FixtureSetup()
		{
			var timer = Stopwatch.StartNew();
			int retries = 0;
			int instrumentationCrashRetries = 0;
			while (true)
			{
				try
				{
					base.FixtureSetup();
					PrepareFixtureLaunch(UseDirectLaunch);
#if ANDROID || MACCATALYST
					App.ToggleSystemAnimations(false);
#endif
					TryToResetTestState();

					TestContext.Progress.WriteLine($"UITest fixture: device={Device}, directLaunch={UseDirectLaunch}, target={StartupTest}, elapsedMs={timer.ElapsedMilliseconds}, retries={retries}, sessionRetries={instrumentationCrashRetries}");
					break;
				}
				catch (Exception e)
				{
					TestContext.Error.WriteLine($">>>>> {DateTime.Now} The FixtureSetup threw an exception. Attempt {retries}/{SetupMaxRetries}.{Environment.NewLine}Exception details: {e}");

					// Check for instrumentation/infrastructure crash that requires session recreation
					if (IsInstrumentationCrash(e) && instrumentationCrashRetries++ < InstrumentationCrashMaxRetries)
					{
						TestContext.Error.WriteLine($">>>>> {DateTime.Now} Detected instrumentation crash, attempting session recreation (attempt {instrumentationCrashRetries}/{InstrumentationCrashMaxRetries})...");
						try
						{
							// Call base.Reset() which disposes and recreates the driver
							// (NOT this.Reset() which just does App.ResetApp())
							base.Reset();
							TestContext.Error.WriteLine($">>>>> {DateTime.Now} Session recreation successful, retrying FixtureSetup...");
							continue; // Retry the whole FixtureSetup with fresh session
						}
						catch (Exception resetEx)
						{
							TestContext.Error.WriteLine($">>>>> {DateTime.Now} Session recreation failed: {resetEx.Message}");
							// Fall through to standard retry logic
						}
					}

					if (retries++ < SetupMaxRetries)
					{
						if (!UseDirectLaunch)
							App.Back();
#if ANDROID || MACCATALYST
						App.ToggleSystemAnimations(true);
#endif
						Reset();
					}
					else
					{
						throw;
					}
				}
			}
		}

		public override void TestSetup()
		{
			base.TestSetup();
			var device = App.GetTestDevice();
			if (device == TestDevice.Android || device == TestDevice.iOS)
			{
				try
				{
					App.SetOrientationPortrait();
				}
				catch (Exception e)
				{
					// Check for instrumentation crash that requires session recreation
					if (IsInstrumentationCrash(e))
					{
						TestContext.Error.WriteLine($">>>>> {DateTime.Now} Detected instrumentation crash in TestSetup, attempting session recreation...");
						try
						{
							base.Reset(); // Recreate the driver session
							TestContext.Error.WriteLine($">>>>> {DateTime.Now} Session recreation successful in TestSetup, restoring fixture state...");
							// The new session attaches to the app wherever the crashed test left it,
							// so relaunch the app and redo the fixture's navigation before continuing.
							FixtureSetup();
							App.SetOrientationPortrait();
							return;
						}
						catch (Exception resetEx)
						{
							TestContext.Error.WriteLine($">>>>> {DateTime.Now} Session recreation failed in TestSetup: {resetEx.Message}");
							throw;
						}
					}

					// The app might not be ready - original retry logic
					Thread.Sleep(1000);
					App.SetOrientationPortrait();
				}
			}
		}

#if MACUITEST
		const string CoreGraphicsLibrary = "/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics";

		[StructLayout(LayoutKind.Sequential)]
		struct NativePoint
		{
			public double X;
			public double Y;
		}

		[StructLayout(LayoutKind.Sequential)]
		struct NativeSize
		{
			public double Width;
			public double Height;
		}

		[StructLayout(LayoutKind.Sequential)]
		struct NativeRectangle
		{
			public NativePoint Origin;
			public NativeSize Size;
		}

		[DllImport(CoreGraphicsLibrary)]
		static safe extern uint CGMainDisplayID();

		[DllImport(CoreGraphicsLibrary)]
		static safe extern NativeRectangle CGDisplayBounds(uint display);

		protected byte[] TakeScreenshot()
		{
			// Since the Appium screenshot on Mac (unlike Windows) is of the entire screen, not just the app,
			// we are going to crop the screenshot to the app window bounds, including rounded corners.
			var windowBounds = App.FindElement(AppiumQuery.ByXPath("//XCUIElementTypeWindow")).GetRect();

			var x = windowBounds.X;
			var y = windowBounds.Y;
			var width = windowBounds.Width;
			var height = windowBounds.Height;
			var logicalWidth = width;
			var logicalHeight = height;

			CatalystTipsBannerCleanup.DismissVisibleBanner(TestContext.CurrentContext.Test.Name);

			// Take the screenshot
			var bytes = App.Screenshot();

			if (logicalWidth <= 0 || logicalHeight <= 0)
				return bytes;

			byte[] ReturnUncroppedScreenshot(string reason)
			{
				TestContext.Error.WriteLine($"Unable to crop the Mac screenshot; preserving the full screenshot instead. {reason}");
				return bytes;
			}

			using var image = new MagickImage(bytes);
			NativeRectangle displayBounds;
			try
			{
				displayBounds = CGDisplayBounds(CGMainDisplayID());
			}
			catch (DllNotFoundException ex)
			{
				return ReturnUncroppedScreenshot($"CoreGraphics could not be loaded: {ex.Message}");
			}
			catch (EntryPointNotFoundException ex)
			{
				return ReturnUncroppedScreenshot($"A required CoreGraphics entry point was unavailable: {ex.Message}");
			}
			catch (BadImageFormatException ex)
			{
				return ReturnUncroppedScreenshot($"CoreGraphics could not be loaded for this architecture: {ex.Message}");
			}

			if (displayBounds.Size.Width <= 0 || displayBounds.Size.Height <= 0)
				return ReturnUncroppedScreenshot($"Invalid main display bounds: {displayBounds.Size.Width}x{displayBounds.Size.Height}.");

			// CGDisplayBounds and Mac2 element bounds use the display coordinate space,
			// while the PNG uses its backing pixels. Deriving the scale from the actual
			// image also handles non-Retina and downsampled screenshots correctly.
			double scaleX = image.Width / displayBounds.Size.Width;
			double scaleY = image.Height / displayBounds.Size.Height;

			if (!double.IsFinite(scaleX) || !double.IsFinite(scaleY) || scaleX <= 0 || scaleY <= 0)
				return ReturnUncroppedScreenshot($"Invalid screenshot scale: {scaleX}x{scaleY}.");

			int pixelX = (int)Math.Round((x - displayBounds.Origin.X) * scaleX);
			int pixelY = (int)Math.Round((y - displayBounds.Origin.Y) * scaleY);
			int pixelRight = (int)Math.Round((x + logicalWidth - displayBounds.Origin.X) * scaleX);
			int pixelBottom = (int)Math.Round((y + logicalHeight - displayBounds.Origin.Y) * scaleY);
			int pixelWidth = pixelRight - pixelX;
			int pixelHeight = pixelBottom - pixelY;

			if (pixelX < 0 || pixelY < 0 || pixelWidth <= 0 || pixelHeight <= 0 ||
				pixelRight > image.Width || pixelBottom > image.Height)
			{
				return ReturnUncroppedScreenshot(
					$"Mac app window pixels ({pixelX},{pixelY},{pixelWidth},{pixelHeight}) " +
					$"are outside screenshot bounds {image.Width}x{image.Height}.");
			}

			return CropMacScreenshot(image, new MagickGeometry(pixelX, pixelY, (uint)pixelWidth, (uint)pixelHeight), logicalWidth, logicalHeight);
		}

		internal static byte[] CropMacScreenshot(MagickImage image, MagickGeometry bounds, int logicalWidth, int logicalHeight)
		{
			int pixelWidth = (int)bounds.Width;
			int pixelHeight = (int)bounds.Height;
			const int borderInset = 2;
			const int cornerRadius = 24;
			using var surface = new MagickImage(image);
			surface.Crop(bounds);
			surface.ResetPage();
			using var unmaskedSurface = new MagickImage(surface);
			ApplyContentMask(surface, (double)pixelWidth / logicalWidth, (double)pixelHeight / logicalHeight);

			// Keep committed snapshots density-independent and preserve the existing
			// logical crop values (for example, the 29-point title-bar crop).
			if (pixelWidth != logicalWidth || pixelHeight != logicalHeight)
			{
				var logicalSize = new MagickGeometry((uint)logicalWidth, (uint)logicalHeight)
				{
					IgnoreAspectRatio = true,
				};
				surface.Resize(logicalSize);
				unmaskedSurface.Resize(logicalSize);
				ApplyContentMask(surface, 1, 1);
			}

			// Copy only the bottom corner patches so resampling cannot change nearby straight edges.
			int cornerWidth = Math.Min(cornerRadius + borderInset, logicalWidth);
			int cornerHeight = Math.Min(cornerRadius + borderInset, logicalHeight);
			foreach (int cornerX in new[] { 0, logicalWidth - cornerWidth })
			{
				using var corner = new MagickImage(surface);
				corner.Crop(new MagickGeometry(cornerX, logicalHeight - cornerHeight, (uint)cornerWidth, (uint)cornerHeight));
				corner.ResetPage();
				unmaskedSurface.Composite(corner, cornerX, logicalHeight - cornerHeight, CompositeOperator.Copy);
			}

			return unmaskedSurface.ToByteArray(MagickFormat.Png);

			static void ApplyContentMask(MagickImage surface, double scaleX, double scaleY)
			{
				double insetX = borderInset * scaleX;
				double insetY = borderInset * scaleY;
				using var mask = new MagickImage(MagickColors.Black, surface.Width, surface.Height);
				new Drawables()
					.FillColor(MagickColors.White)
					.StrokeWidth(0)
					.RoundRectangle(insetX, insetY, surface.Width - insetX - 1, surface.Height - insetY - 1, cornerRadius * scaleX, cornerRadius * scaleY)
					.Draw(mask);
				mask.Threshold(new Percentage(99));
				surface.Composite(mask, CompositeOperator.CopyAlpha);
				surface.BackgroundColor = MagickColors.Transparent;
				surface.Alpha(AlphaOption.Background);
			}
		}
#endif
	}
}