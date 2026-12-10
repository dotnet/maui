using System.Diagnostics;
using UITest.Appium;
using UITest.Core;
using Xunit;

namespace Microsoft.Maui.TestUtils.UnitTests;

public class AppiumRetryIntervalTests
{
	static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

	[Theory]
	[InlineData(1000)]
	[InlineData(1500)]
	public void RetryAssertWaitsBetweenAttempts(int intervalMilliseconds)
	{
		var interval = TimeSpan.FromMilliseconds(intervalMilliseconds);
		var attempts = new RetryAttempts();
		using var app = new TestApp();

		app.RetryAssert(() =>
		{
			if (!attempts.Record())
				throw new InvalidOperationException("Retry the first attempt.");
		}, timeout: Timeout, retryFrequency: interval);

		attempts.AssertSpacing(interval);
	}

	[Theory]
	[InlineData(1000)]
	[InlineData(1500)]
	public void WaitForElementWaitsBetweenQueries(int intervalMilliseconds)
	{
		var interval = TimeSpan.FromMilliseconds(intervalMilliseconds);
		var attempts = new RetryAttempts();
		var element = new TestElement();
		using var app = new TestApp();

		var result = app.WaitForElement(() => attempts.Record() ? element : null,
			timeout: Timeout, retryFrequency: interval);

		Assert.Same(element, result);
		attempts.AssertSpacing(interval);
	}

	[Theory]
	[InlineData(1000)]
	[InlineData(1500)]
	public void WaitForKeyboardToShowWaitsBetweenChecks(int intervalMilliseconds)
	{
		var interval = TimeSpan.FromMilliseconds(intervalMilliseconds);
		var attempts = new RetryAttempts();
		using var app = new TestApp(attempts.Record);

		Assert.True(app.WaitForKeyboardToShow(timeout: Timeout, retryFrequency: interval));
		attempts.AssertSpacing(interval);
	}

	sealed class RetryAttempts
	{
		readonly List<long> _timestamps = new();

		public bool Record()
		{
			_timestamps.Add(Stopwatch.GetTimestamp());
			return _timestamps.Count > 1;
		}

		public void AssertSpacing(TimeSpan interval)
		{
			Assert.Equal(2, _timestamps.Count);
			var elapsed = Stopwatch.GetElapsedTime(_timestamps[0], _timestamps[1]);
			// Allow for timer granularity without accepting a truncated interval.
			var minimumSpacing = interval - TimeSpan.FromMilliseconds(50);
			Assert.True(elapsed >= minimumSpacing,
				$"Expected retry spacing of at least {minimumSpacing} for interval {interval}; observed {elapsed}.");
		}
	}

	sealed class TestApp(Func<bool>? isKeyboardShown = null) : IApp, ICommandExecution
	{
		public ICommandExecution CommandExecutor => this;

		public CommandResponse Execute(string commandName, IDictionary<string, object> parameters) =>
			commandName == "isKeyboardShown" && isKeyboardShown is not null
				? new CommandResponse(isKeyboardShown(), CommandResponseResult.Success)
				: throw new NotSupportedException(commandName);

		public void Dispose() { }
		public IConfig Config => throw new NotSupportedException();
		public IUIElementQueryable Query => throw new NotSupportedException();
		public ApplicationState AppState => throw new NotSupportedException();
		public string ElementTree => throw new NotSupportedException();
		public IUIElement FindElement(string id) => throw new NotSupportedException();
		public IUIElement FindElementByText(string text) => throw new NotSupportedException();
		public IUIElement FindElement(IQuery query) => throw new NotSupportedException();
		public IReadOnlyCollection<IUIElement> FindElements(string id) => throw new NotSupportedException();
		public IReadOnlyCollection<IUIElement> FindElementsByText(string text) => throw new NotSupportedException();
		public IReadOnlyCollection<IUIElement> FindElements(IQuery query) => throw new NotSupportedException();
	}

	sealed class TestElement : IUIElement
	{
		public ICommandExecution Command => throw new NotSupportedException();
		public IReadOnlyCollection<IUIElement> ById(string id) => throw new NotSupportedException();
		public IReadOnlyCollection<IUIElement> ByName(string name) => throw new NotSupportedException();
		public IReadOnlyCollection<IUIElement> ByClass(string className) => throw new NotSupportedException();
		public IReadOnlyCollection<IUIElement> ByAccessibilityId(string name) => throw new NotSupportedException();
		public IReadOnlyCollection<IUIElement> ByQuery(string query) => throw new NotSupportedException();
	}
}
