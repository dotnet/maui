using System.Drawing;
using OpenQA.Selenium.Appium;
using OpenQA.Selenium.Appium.Interactions;
using OpenQA.Selenium.Interactions;
using UITest.Core;

namespace UITest.Appium
{
	public class AppiumSwipeActions : ICommandExecutionGroup
	{
		const string SwipeLeftToRightCommand = "swipeLeftToRight";
		const string SwipeRightToLeftCommand = "swipeRightToLeft";

		protected readonly AppiumApp _app;
		readonly Action<AppiumDriver, Point, Point, TimeSpan> _injectTouch;

		readonly List<string> _commands = new()
		{
			SwipeLeftToRightCommand,
			SwipeRightToLeftCommand
		};

		public AppiumSwipeActions(AppiumApp app)
			: this(app, WindowsTouchInput.Swipe)
		{
		}

		internal AppiumSwipeActions(AppiumApp app, Action<AppiumDriver, Point, Point, TimeSpan> injectTouch)
		{
			_app = app;
			_injectTouch = injectTouch;
		}

		public bool IsCommandSupported(string commandName)
		{
			return _commands.Contains(commandName, StringComparer.OrdinalIgnoreCase);
		}

		public CommandResponse Execute(string commandName, IDictionary<string, object> parameters)
		{
			return commandName switch
			{
				SwipeLeftToRightCommand => SwipeLeftToRight(parameters),
				SwipeRightToLeftCommand => SwipeRightToLeft(parameters),
				_ => CommandResponse.FailedEmptyResponse,
			};
		}

		CommandResponse SwipeLeftToRight(IDictionary<string, object> parameters)
		{
			parameters.TryGetValue("element", out var value);
			var element = GetAppiumElement(value);

			double swipePercentage = (double)parameters["swipePercentage"];
			int swipeSpeed = (int)parameters["swipeSpeed"];
			bool withInertia = (bool)parameters["withInertia"];

			SwipeToRight(_app.Driver, element, swipePercentage, swipeSpeed, withInertia);

			return CommandResponse.SuccessEmptyResponse;
		}

		CommandResponse SwipeRightToLeft(IDictionary<string, object> parameters)
		{
			parameters.TryGetValue("element", out var value);
			var element = GetAppiumElement(value);

			double swipePercentage = (double)parameters["swipePercentage"];
			int swipeSpeed = (int)parameters["swipeSpeed"];
			bool withInertia = (bool)parameters["withInertia"];

			SwipeToLeft(_app.Driver, element, swipePercentage, swipeSpeed, withInertia);

			return CommandResponse.SuccessEmptyResponse;
		}

		static AppiumElement? GetAppiumElement(object? element)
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

		virtual protected void SwipeToRight(AppiumDriver driver, AppiumElement? element, double swipePercentage, int swipeSpeed, bool withInertia = true)
			=> PerformSwipe(driver, element, 0.05, swipePercentage, swipeSpeed);

		virtual protected void SwipeToLeft(AppiumDriver driver, AppiumElement? element, double swipePercentage, int swipeSpeed, bool withInertia = true)
			=> PerformSwipe(driver, element, swipePercentage, 0.05, swipeSpeed);

		void PerformSwipe(AppiumDriver driver, AppiumElement? element, double startFraction, double endFraction, int swipeSpeed)
		{
			if (_app.UsesWinCore && element is not null)
				AppiumTouchActions.WaitForStablePosition(_app, element);

			var size = element is not null ? element.Size : driver.Manage().Window.Size;
			var position = element is not null ? element.Location : Point.Empty;
			int startX = (int)(position.X + size.Width * startFraction);
			int endX = (int)(position.X + size.Width * endFraction);
			int y = position.Y + size.Height / 2;
			var duration = TimeSpan.FromMilliseconds(swipeSpeed);

			if (_app.UsesWinCore)
			{
				_injectTouch(driver, new Point(startX, y), new Point(endX, y), duration);
				return;
			}

			var (touchDevice, button) = AppiumTouchActions.CreateSinglePointer(_app);
			var swipeSequence = new ActionSequence(touchDevice, 0);
			swipeSequence.AddAction(touchDevice.CreatePointerMove(CoordinateOrigin.Viewport, startX, y, TimeSpan.Zero));
			swipeSequence.AddAction(touchDevice.CreatePointerDown(button));
			swipeSequence.AddAction(touchDevice.CreatePointerMove(CoordinateOrigin.Viewport, endX, y, duration));
			swipeSequence.AddAction(touchDevice.CreatePointerUp(button));
			driver.PerformActions([swipeSequence]);
		}
	}
}