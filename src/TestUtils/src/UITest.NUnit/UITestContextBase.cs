using System.Diagnostics;
using NUnit.Framework;
using UITest.Core;

namespace UITest.Appium.NUnit
{
	public abstract class UITestContextBase
	{
		static IUIClientContext? _uiTestContext;
		IServerContext? _context;
		bool _fixtureLaunchConsumed;
		protected TestDevice _testDevice;
		protected bool FixtureLaunchPending { get; set; }

		public UITestContextBase(TestDevice testDevice)
		{
			_testDevice = testDevice;
		}

		public static IUIClientContext? UITestContext { get { return _uiTestContext; } }

		public TestDevice Device
		{
			get
			{
				return UITestContext == null
					? throw new InvalidOperationException($"Call {nameof(InitialSetup)} before accessing the {nameof(Device)} property.")
					: UITestContext.Config.GetProperty<TestDevice>("TestDevice");
			}
		}

		public IApp App
		{
			get
			{
				return UITestContext == null
					? throw new InvalidOperationException($"Call {nameof(InitialSetup)} before accessing the {nameof(App)} property.")
					: UITestContext.App;
			}
		}

		public IApp RunningApp => App;

		public abstract IConfig GetTestConfig();

		public abstract void Close();

		public abstract void LaunchAppWithTest();

		protected void PrepareFixtureLaunch(bool directLaunch)
		{
			if (FixtureLaunchPending || (directLaunch && _fixtureLaunchConsumed))
				Reset();

			// Setup may navigate off the startup page, so the launch can only be used once.
			_fixtureLaunchConsumed = true;
		}

		protected void MarkFixtureLaunchReady()
		{
			FixtureLaunchPending = false;
			_fixtureLaunchConsumed = false;
		}

		public void InitialSetup(IServerContext context)
		{
			_context = context ?? throw new ArgumentNullException(nameof(context));

			var reuseMacApp = UITestContext != null && _testDevice is TestDevice.Mac;
			InitialSetup(context, false);

			if (reuseMacApp)
			{
				LaunchAppWithTest();
				MarkFixtureLaunchReady();
			}
		}

		public virtual void Reset()
		{
			if (_context == null)
			{
				throw new InvalidOperationException($"Cannot {nameof(Reset)} if {nameof(InitialSetup)} has not been called.");
			}

			InitialSetup(_context, true);
		}

		private void InitialSetup(IServerContext context, bool reset)
		{
			var testConfig = GetTestConfig();
			testConfig.SetProperty("TestDevice", _testDevice);
			var directLaunch = testConfig.GetProperty<bool>("DirectLaunch");
			var previousDirectLaunch = _uiTestContext?.Config.GetProperty<bool>("DirectLaunch") == true;

			// Check to see if we have a context already from a previous test and re-use it as creating the driver is expensive
			// WinAppDriver launch arguments are fixed for the lifetime of a session.
			if (reset || _uiTestContext == null ||
				(_testDevice == TestDevice.Windows && (directLaunch || previousDirectLaunch)))
			{
				if (_uiTestContext is not null && _testDevice == TestDevice.Windows && (directLaunch || previousDirectLaunch))
					Close();
				_uiTestContext?.Dispose();
				_uiTestContext = null;
				var timer = Stopwatch.StartNew();
				try
				{
					_uiTestContext = context.CreateUIClientContext(testConfig);
				}
				finally
				{
					TestContext.Progress.WriteLine($"UITest session: device={_testDevice}, directLaunch={directLaunch}, elapsedMs={timer.ElapsedMilliseconds}, created={_uiTestContext is not null}");
				}
				MarkFixtureLaunchReady();
			}
			else
			{
				if (previousDirectLaunch && !directLaunch && (_testDevice is TestDevice.iOS or TestDevice.Mac))
					Close();

				// Replace, rather than merge, so a targetless fixture cannot inherit an old target.
				_uiTestContext.Config.SetProperty("TestConfigurationArgs",
					testConfig.GetProperty<Dictionary<string, string>>("TestConfigurationArgs"));
				_uiTestContext.Config.SetProperty("DirectLaunch", directLaunch);
				FixtureLaunchPending = directLaunch || previousDirectLaunch;
			}

			if (_uiTestContext == null)
			{
				throw new InvalidOperationException("Failed to get the driver.");
			}
		}
	}
}