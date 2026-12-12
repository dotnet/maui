using System.Text.Json;
using NUnit.Framework;
using UITest.Appium;
using UITest.Appium.NUnit;
using UITest.Core;

namespace UITest.NUnit.Tests;

[NonParallelizable]
public class StartupLaunchTests
{
	[TestCase("Issue with spaces", "'Issue with spaces'")]
	[TestCase("Issue's \"quoted\" $target & more", "'Issue'\\''s \"quoted\" $target & more'")]
	public void AndroidExtrasRemainOneLiteralRemoteShellArgument(string value, string expected)
	{
		Assert.That(StartupArguments.QuoteAndroidShell(value), Is.EqualTo(expected));
	}

	[Test]
	public void WindowsArgumentsRoundTripTargetsAndConfigurationWithoutShellQuoting()
	{
		const string prefix = "--uitest-configuration=";
		var arguments = new Dictionary<string, string>
		{
			["test"] = "Issue \"quoted\" & spaced \\ \u00e9",
			["TEST_CONFIGURATION_ARGS"] = "ShellRenderer",
			["MAUI_LOG_FILE"] = @"C:\Test Logs\app.log"
		};
		var commandLine = StartupArguments.ToCommandLine(arguments);
		Assert.That(commandLine, Does.StartWith(prefix));
		Assert.That(commandLine, Does.Not.Contain(" ").And.Not.Contain("\"").And.Not.Contain("&"));
		var decoded = JsonSerializer.Deserialize<Dictionary<string, string>>(
			Uri.UnescapeDataString(commandLine[prefix.Length..]));
		Assert.That(decoded, Is.EquivalentTo(arguments));
	}

	[TestCase(TestDevice.Android)]
	[TestCase(TestDevice.iOS)]
	[TestCase(TestDevice.Mac)]
	public void ReusedSessionReceivesCurrentTargetAndResetsKeepIt(TestDevice device)
	{
		using var server = new RecordingServer();
		var first = new Fixture(device, "First issue");
		first.ResetSession(server);
		var app = first.App;

		var next = new Fixture(device, "Button Gallery");
		next.InitialSetup(server);
		Assert.That(next.App, Is.SameAs(app));
		Assert.That(Target(next.App), Is.EqualTo("Button Gallery"));
		Assert.That(Arguments(next.App)["TEST_CONFIGURATION_ARGS"], Is.EqualTo("ShellRenderer"));
		Assert.That(next.LaunchPending, Is.EqualTo(device != TestDevice.Mac));

		next.Reset();
		Assert.That(next.App, Is.Not.SameAs(app));
		Assert.That(Target(next.App), Is.EqualTo("Button Gallery"));
		Assert.That(next.LaunchPending, Is.False);
	}

	[TestCase(TestDevice.Android)]
	[TestCase(TestDevice.iOS)]
	[TestCase(TestDevice.Mac)]
	[TestCase(TestDevice.Windows)]
	public void TargetlessFixtureCannotInheritPreviousStartupTarget(TestDevice device)
	{
		using var server = new RecordingServer();
		new Fixture(device, "First issue").ResetSession(server);
		var next = new Fixture(device, null);
		next.InitialSetup(server);
		Assert.That(Arguments(next.App), Does.Not.ContainKey("test"));
		Assert.That(Arguments(next.App)["TEST_CONFIGURATION_ARGS"], Is.EqualTo("ShellRenderer"));
		Assert.That(next.App.Config.GetProperty<bool>("DirectLaunch"), Is.False);

		next.PrepareForSetup();
		Assert.That(next.LaunchPending, Is.False, "A transition from direct launch must finish even for a targetless fixture.");
	}

	[TestCase(TestDevice.iOS)]
	[TestCase(TestDevice.Mac)]
	public void FailedCloseWhenLeavingDirectLaunchPreservesTheTargetForRetry(TestDevice device)
	{
		using var server = new RecordingServer();
		new Fixture(device, "First issue").ResetSession(server);
		var next = new Fixture(device, null) { FailClose = true };
		var app = next.App;

		Assert.Throws<InvalidOperationException>(() => next.InitialSetup(server));
		Assert.That(next.App, Is.SameAs(app));
		Assert.That(Target(app), Is.EqualTo("First issue"));
		Assert.That(app.Config.GetProperty<bool>("DirectLaunch"), Is.True);

		next.FailClose = false;
		next.InitialSetup(server);

		Assert.That(next.CloseCalls, Is.EqualTo(2));
		Assert.That(next.App, Is.SameAs(app));
		Assert.That(Arguments(app), Does.Not.ContainKey("test"));
		Assert.That(Arguments(app)["TEST_CONFIGURATION_ARGS"], Is.EqualTo("ShellRenderer"));
		Assert.That(app.Config.GetProperty<bool>("DirectLaunch"), Is.False);
	}

	[Test]
	public void ReenteringDirectGallerySetupResetsOnlyIfTheLaunchWasAlreadyUsed()
	{
		using var server = new RecordingServer();
		var fixture = new Fixture(TestDevice.Android, "Shell Feature Matrix");
		fixture.ResetSession(server);
		var initialApp = fixture.App;

		fixture.OpenGallerySubpage();
		Assert.That(fixture.App, Is.SameAs(initialApp), "Initial setup must use the fresh launch.");

		fixture.OpenGallerySubpage();
		Assert.That(fixture.App, Is.Not.SameAs(initialApp), "Repeated setup must relaunch before opening the subpage.");

		fixture.Reset();
		var resetApp = fixture.App;
		fixture.OpenGallerySubpage();
		Assert.That(fixture.App, Is.SameAs(resetApp), "Setup must not relaunch if teardown already reset the app.");
	}

	[Test]
	public void WindowsRecreatesSessionForEachTargetAndForResets()
	{
		using var server = new RecordingServer();
		var first = new Fixture(TestDevice.Windows, "First issue");
		first.ResetSession(server);
		var app = first.App;
		var next = new Fixture(TestDevice.Windows, "Button Gallery");
		next.InitialSetup(server);
		Assert.That(next.App, Is.Not.SameAs(app));
		Assert.That(next.CloseCalls, Is.EqualTo(1));
		Assert.That(Target(next.App), Is.EqualTo("Button Gallery"));
		Assert.That(next.LaunchPending, Is.False);
		app = next.App;
		next.Reset();
		Assert.That(next.App, Is.Not.SameAs(app));
		Assert.That(Target(next.App), Is.EqualTo("Button Gallery"));
		Assert.That(next.CloseCalls, Is.EqualTo(2));
	}

	[Test]
	public void WindowsFailedCloseCannotRecreateOrLaunchAStaleSession()
	{
		using var server = new RecordingServer();
		var first = new Fixture(TestDevice.Windows, "First issue");
		first.ResetSession(server);
		var app = first.App;
		var next = new Fixture(TestDevice.Windows, "Second issue") { FailClose = true };
		Assert.Throws<InvalidOperationException>(() => next.InitialSetup(server));
		Assert.That(next.App, Is.SameAs(app));
		Assert.That(Target(next.App), Is.EqualTo("First issue"));
		next.FailClose = false;
		next.InitialSetup(server);
		Assert.That(next.App, Is.Not.SameAs(app));
		Assert.That(Target(next.App), Is.EqualTo("Second issue"));
	}

	[Test]
	public void FailedSessionCreationCanBeRetriedWithoutReusingDisposedContext()
	{
		using var server = new RecordingServer();
		var fixture = new Fixture(TestDevice.Windows, "First issue");
		fixture.ResetSession(server);
		server.FailNextCreation = true;
		Assert.Throws<InvalidOperationException>(() => fixture.Reset());
		Assert.That(UITestContextBase.UITestContext, Is.Null);
		fixture.Reset();
		Assert.That(Target(fixture.App), Is.EqualTo("First issue"));
	}

	static Dictionary<string, string> Arguments(IApp app) =>
		app.Config.GetProperty<Dictionary<string, string>>("TestConfigurationArgs");

	static string Target(IApp app) => Arguments(app)["test"];

	sealed class Fixture(TestDevice device, string target) : UITestContextBase(device)
	{
		public bool LaunchPending => FixtureLaunchPending;
		public int CloseCalls { get; private set; }
		public bool FailClose { get; set; }

		public void OpenGallerySubpage()
		{
			PrepareForSetup();
			((RecordingApp)App).OpenGallerySubpage();
		}

		public void PrepareForSetup() => PrepareFixtureLaunch(target is not null);

		public void ResetSession(IServerContext server)
		{
			InitialSetup(server);
			Reset();
		}

		public override IConfig GetTestConfig()
		{
			var config = new Config();
			config.SetProperty("DirectLaunch", target is not null);
			config.SetTestConfigurationArg("TEST_CONFIGURATION_ARGS", "ShellRenderer");
			if (target is not null)
				config.SetTestConfigurationArg("test", target);
			return config;
		}

		public override void Close()
		{
			CloseCalls++;
			if (FailClose)
				throw new InvalidOperationException("Termination failed");
		}
		public override void LaunchAppWithTest() { }
	}

	sealed class RecordingServer : IServerContext
	{
		readonly List<IUIClientContext> _contexts = new();
		public bool FailNextCreation { get; set; }

		public IUIClientContext CreateUIClientContext(IConfig config)
		{
			if (FailNextCreation)
			{
				FailNextCreation = false;
				throw new InvalidOperationException("Session creation failed");
			}
			var context = new AppiumUIClientContext(new RecordingApp(config), config);
			_contexts.Add(context);
			return context;
		}

		public void Dispose()
		{
			foreach (var context in _contexts)
				context.Dispose();
		}
	}

	sealed class RecordingApp(IConfig config) : IApp
	{
		bool _onGallerySubpage;

		public void OpenGallerySubpage()
		{
			if (_onGallerySubpage)
				throw new TimeoutException("The gallery entry button is only on the startup page.");
			_onGallerySubpage = true;
		}

		public IConfig Config => config;
		public void Dispose() { }
		public IUIElementQueryable Query => throw new NotSupportedException();
		public ApplicationState AppState => ApplicationState.Running;
		public string ElementTree => throw new NotSupportedException();
		public ICommandExecution CommandExecutor => throw new NotSupportedException();
		public IUIElement FindElement(string id) => throw new NotSupportedException();
		public IUIElement FindElement(IQuery query) => throw new NotSupportedException();
		public IUIElement FindElementByText(string text) => throw new NotSupportedException();
		public IReadOnlyCollection<IUIElement> FindElements(string id) => throw new NotSupportedException();
		public IReadOnlyCollection<IUIElement> FindElements(IQuery query) => throw new NotSupportedException();
		public IReadOnlyCollection<IUIElement> FindElementsByText(string text) => throw new NotSupportedException();
	}
}
