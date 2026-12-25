using OpenQA.Selenium;
using OpenQA.Selenium.Appium;
using UITest.Core;
using static System.Net.Mime.MediaTypeNames;

namespace UITest.Appium
{
	public class AppiumTextActions : ICommandExecutionGroup
	{
		const string SendKeysCommand = "sendKeys";
		const string ClearCommand = "clear";
		const string GetTextCommand = "getText";

		readonly AppiumApp? _app;

		public AppiumTextActions()
		{
		}

		internal AppiumTextActions(AppiumApp app) => _app = app;

		readonly List<string> _commands = new()
		{
			SendKeysCommand,
			ClearCommand,
			GetTextCommand,
		};

		public bool IsCommandSupported(string commandName)
		{
			return _commands.Contains(commandName, StringComparer.OrdinalIgnoreCase);
		}

		public CommandResponse Execute(string commandName, IDictionary<string, object> parameters)
		{
			return commandName switch
			{
				SendKeysCommand => SendKeys(parameters),
				ClearCommand => Clear(parameters),
				GetTextCommand => GetText(parameters),
				_ => CommandResponse.FailedEmptyResponse,
			};
		}

		CommandResponse GetText(IDictionary<string, object> parameters)
		{
			var element = GetAppiumElement(parameters["element"]);
			return element != null
				? new CommandResponse(element.Text, CommandResponseResult.Success)
				: CommandResponse.FailedEmptyResponse;
		}

		CommandResponse SendKeys(IDictionary<string, object> parameters)
		{
			var text = (string)parameters["text"];
			var element = GetAppiumElement(parameters["element"]);
			if (element is null)
				return CommandResponse.FailedEmptyResponse;

			// WinCore focuses the target before sending keys. The AutoSuggestBox wraps the focusable editor.
			if (_app?.UsesWinCore == true && element.GetAttribute("ClassName") == "AutoSuggestBox")
			{
				var editors = FindInnerEditors(element);
				if (editors.Count != 1)
					throw new InvalidOperationException($"Expected one TextBox in the Windows AutoSuggestBox, found {editors.Count}.");

				element = editors[0];
			}

			element.SendKeys(text);
			return CommandResponse.SuccessEmptyResponse;
		}

		CommandResponse Clear(IDictionary<string, object> parameters)
		{
			var element = GetAppiumElement(parameters["element"]);
			if (element is null)
				return CommandResponse.FailedEmptyResponse;

			try
			{
				element.Clear();
			}
			catch (UnknownErrorException ex) when (_app?.UsesWinCore == true &&
				ex.Message.StartsWith("PatternNotSupported: Element does not support ValuePattern.", StringComparison.Ordinal))
			{
				// Composite controls such as AutoSuggestBox expose ValuePattern on the inner editor.
				var editors = FindInnerEditors(element);
				if (editors.Count != 1)
					throw;

				editors[0].Clear();
			}

			return CommandResponse.SuccessEmptyResponse;
		}

		static IReadOnlyList<AppiumElement> FindInnerEditors(AppiumElement element) =>
			element.FindElements(MobileBy.XPath(".//*[@ClassName='TextBox']"));

		static AppiumElement? GetAppiumElement(object element)
		{
			if (element is AppiumElement appiumElement)
			{
				return appiumElement;
			}
			else if (element is AppiumDriverElement driverElement)
			{
				return driverElement.AppiumElement;
			}

			return null;
		}
	}
}