using NUnit.Framework;
using UITest.Appium;
using UITest.Core;

namespace UITest.NUnit.Tests;

public class InteractionLaunchTests
{
	[Test]
	public void TapWaitsForDirectLaunchElementBeforeClicking()
	{
		var command = new RecordingCommand();
		using var app = new DelayedElementApp(command, directLaunch: true, missedIdQueries: 1);

		app.Tap("DirectLaunchButton");

		Assert.That(command.Commands, Is.EqualTo(new[] { "click" }));
		Assert.That(app.IdQueries, Is.GreaterThan(1));
	}

	[Test]
	public void TapDoesNotRetryMissingElementForGalleryLaunch()
	{
		var command = new RecordingCommand();
		using var app = new DelayedElementApp(command, directLaunch: false, missedIdQueries: 1);

		Assert.That(() => app.Tap("GalleryButton"), Throws.Exception);

		Assert.That(app.IdQueries, Is.EqualTo(1));
		Assert.That(command.Commands, Is.Empty);
	}

	sealed class RecordingCommand : ICommandExecution
	{
		public List<string> Commands { get; } = new();

		public CommandResponse Execute(string commandName, IDictionary<string, object> parameters)
		{
			Commands.Add(commandName);
			return CommandResponse.SuccessEmptyResponse;
		}
	}

	sealed class DelayedElementApp : IApp
	{
		readonly ICommandExecution _command;
		readonly IConfig _config;
		readonly RecordingElement _element;
		readonly int _missedIdQueries;

		public DelayedElementApp(ICommandExecution command, bool directLaunch, int missedIdQueries)
		{
			_command = command;
			_missedIdQueries = missedIdQueries;
			_config = new Config();
			_config.SetProperty("DirectLaunch", directLaunch);
			_element = new(command);
		}

		public int IdQueries { get; private set; }
		public ICommandExecution CommandExecutor => _command;
		public IConfig Config => _config;
		public ApplicationState AppState => ApplicationState.Running;
		public IUIElementQueryable Query => throw new NotSupportedException();
		public string ElementTree => throw new NotSupportedException();

		public IUIElement FindElement(string id) => ++IdQueries > _missedIdQueries ? _element : null;
		public IUIElement FindElement(IQuery query) => throw new NotSupportedException();
		public IUIElement FindElementByText(string text) => null;
		public IReadOnlyCollection<IUIElement> FindElements(string id) => throw new NotSupportedException();
		public IReadOnlyCollection<IUIElement> FindElements(IQuery query) => throw new NotSupportedException();
		public IReadOnlyCollection<IUIElement> FindElementsByText(string text) => throw new NotSupportedException();
		public void Dispose() { }
	}

	sealed class RecordingElement(ICommandExecution command) : IUIElement
	{
		public ICommandExecution Command => command;
		public IUIElementQueryable Query => throw new NotSupportedException();
		public IReadOnlyCollection<IUIElement> ById(string id) => throw new NotSupportedException();
		public IReadOnlyCollection<IUIElement> ByName(string name) => throw new NotSupportedException();
		public IReadOnlyCollection<IUIElement> ByClass(string className) => throw new NotSupportedException();
		public IReadOnlyCollection<IUIElement> ByAccessibilityId(string name) => throw new NotSupportedException();
		public IReadOnlyCollection<IUIElement> ByQuery(string query) => throw new NotSupportedException();
	}
}
