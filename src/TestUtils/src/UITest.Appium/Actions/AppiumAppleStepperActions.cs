using OpenQA.Selenium.Appium;
using UITest.Core;

namespace UITest.Appium;

class AppiumAppleStepperActions : ICommandExecutionGroup
{
	const string IncreaseCommand = "increaseStepper";
	const string DecreaseCommand = "decreaseStepper";

	readonly List<string> _commands = new()
	{
		IncreaseCommand,
		DecreaseCommand
	};

	readonly AppiumApp _appiumApp;

	public AppiumAppleStepperActions(AppiumApp appiumApp)
	{
		_appiumApp = appiumApp;
	}

	public bool IsCommandSupported(string commandName)
	{
		return _commands.Contains(commandName, StringComparer.OrdinalIgnoreCase);
	}

	public CommandResponse Execute(string commandName, IDictionary<string, object> parameters)
	{
		return commandName switch
		{
			IncreaseCommand => Increase(parameters),
			DecreaseCommand => Decrease(parameters),
			_ => CommandResponse.FailedEmptyResponse,
		};
	}

	CommandResponse Increase(IDictionary<string, object> parameters)
	{
		string? elementId = parameters["elementId"].ToString();

		if (elementId is null)
			return CommandResponse.FailedEmptyResponse;

		var element = _appiumApp.FindElement(elementId);
		var stepper = GetAppiumElement(element);

		if (stepper is null)
			return CommandResponse.FailedEmptyResponse;

		// Prefer UIKit's action identifiers before relying on accessibility child order.
		var increment = FindActionButton(stepper, elementId, "Increment");
		if (increment is not null)
		{
			increment.Tap();
			return CommandResponse.SuccessEmptyResponse;
		}

		var buttons = AppiumQuery.ByClass("XCUIElementTypeButton").FindElements(stepper, _appiumApp);

		if (buttons is not null && buttons.Count > 1)
		{
			var increaseButton = buttons.LastOrDefault();
			increaseButton?.Tap();
		}

		return CommandResponse.SuccessEmptyResponse;
	}

	CommandResponse Decrease(IDictionary<string, object> parameters)
	{
		string? elementId = parameters["elementId"].ToString();

		if (elementId is null)
			return CommandResponse.FailedEmptyResponse;

		var element = _appiumApp.FindElement(elementId);
		var stepper = GetAppiumElement(element);

		if (stepper is null)
			return CommandResponse.FailedEmptyResponse;

		var decrement = FindActionButton(stepper, elementId, "Decrement");
		if (decrement is not null)
		{
			decrement.Tap();
			return CommandResponse.SuccessEmptyResponse;
		}

		var buttons = AppiumQuery.ByClass("XCUIElementTypeButton").FindElements(stepper, _appiumApp);

		if (buttons is not null && buttons.Count > 1)
		{
			var decreaseButton = buttons.FirstOrDefault();
			decreaseButton?.Tap();
		}

		return CommandResponse.SuccessEmptyResponse;
	}

	IUIElement? FindActionButton(AppiumElement stepper, string elementId, string action)
	{
		var button = AppiumQuery.ByAccessibilityId($"{elementId}-{action}").FindElements(stepper, _appiumApp).FirstOrDefault();
		return button ?? AppiumQuery.ByAccessibilityId(action).FindElements(stepper, _appiumApp).FirstOrDefault();
	}

	static AppiumElement? GetAppiumElement(object element) =>
		element switch
		{
			AppiumElement appiumElement => appiumElement,
			AppiumDriverElement driverElement => driverElement.AppiumElement,
			_ => null
		};
}