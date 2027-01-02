using System.Diagnostics;
using System.Drawing;
using OpenQA.Selenium;
using OpenQA.Selenium.Appium;
using OpenQA.Selenium.Appium.Interactions;
using OpenQA.Selenium.Interactions;
using UITest.Core;

namespace UITest.Appium
{
	public class AppiumTouchActions : ICommandExecutionGroup
	{
		const string TapCommand = "tap";
		const string TapCoordinatesCommand = "tapCoordinates";
		const string DoubleTapCommand = "doubleTap";
		const string DoubleTapCoordinatesCommand = "doubleTapCoordinates";
		const string TouchAndHoldCommand = "touchAndHold";
		const string TouchAndHoldCoordinatesCommand = "touchAndHoldCoordinates";
		const string DragAndDropCommand = "dragAndDrop";
		const string ScrollToCommand = "scrollTo";
		const string DragCoordinatesCommand = "dragCoordinates";
		const string PressDownCommand = "pressDown";

		readonly AppiumApp _appiumApp;

		readonly List<string> _commands = new()
		{
			TapCommand,
			TapCoordinatesCommand,
			DoubleTapCommand,
			DoubleTapCoordinatesCommand,
			TouchAndHoldCommand,
			TouchAndHoldCoordinatesCommand,
			DragAndDropCommand,
			ScrollToCommand,
			DragCoordinatesCommand,
			PressDownCommand
		};

		public AppiumTouchActions(AppiumApp appiumApp)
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
				TapCommand => Tap(parameters),
				TapCoordinatesCommand => TapCoordinates(parameters),
				DoubleTapCommand => DoubleTap(parameters),
				DoubleTapCoordinatesCommand => DoubleTapCoordinates(parameters),
				TouchAndHoldCommand => TouchAndHold(parameters),
				TouchAndHoldCoordinatesCommand => TouchAndHoldCoordinates(parameters),
				DragAndDropCommand => DragAndDrop(parameters),
				ScrollToCommand => ScrollTo(parameters),
				DragCoordinatesCommand => DragCoordinates(parameters),

				PressDownCommand => PressDown(parameters),
				_ => CommandResponse.FailedEmptyResponse,
			};
		}

		CommandResponse Tap(IDictionary<string, object> parameters)
		{
			if (parameters.TryGetValue("element", out var val))
			{
				AppiumElement? element = GetAppiumElement(parameters["element"]);
				if (element == null)
				{
					return CommandResponse.FailedEmptyResponse;
				}

				if (parameters.TryGetValue("button", out var button) && button != null)
				{
					var buttonName = button.ToString();
					if (!string.IsNullOrEmpty(buttonName) &&
						buttonName.Equals("right", StringComparison.OrdinalIgnoreCase))
					{
						return RightClick(element);
					}
				}
				return TapElement(element);
			}
			else if (parameters.TryGetValue("x", out var x) &&
					 parameters.TryGetValue("y", out var y))
			{
				return TapCoordinates(Convert.ToSingle(x), Convert.ToSingle(y));
			}

			return CommandResponse.FailedEmptyResponse;
		}

		CommandResponse TapElement(AppiumElement element)
		{
			if (_appiumApp.UsesWinCore)
				return TapWinCoreElement(_appiumApp, element);

			WaitForStablePosition(_appiumApp, element);

			try
			{
				element.Click();
				return CommandResponse.SuccessEmptyResponse;
			}
			catch (InvalidOperationException)
			{
				return ProcessException();
			}
			catch (WebDriverException)
			{
				return ProcessException();
			}

			CommandResponse ProcessException()
			{
				if (_appiumApp.GetTestDevice() == TestDevice.iOS)
					return TapIOSCenter(_appiumApp, element);

				// Some elements aren't "clickable" from an automation perspective (e.g., Frame renders as a Border
				// with content in it; if the content is just a TextBlock, we'll end up here)

				// All is not lost; we can figure out the location of the element in in the application window and Tap in that spot
				PointF p = AppiumMouseActions.ElementToClickablePoint(element);
				return TapCoordinates(p.X, p.Y);
			}
		}

		internal static CommandResponse TapWinCoreElement(AppiumApp app, AppiumElement element)
		{
			WaitForStablePosition(app, element);
			// WinCore's element click focuses an ancestor first, causing extra focus transitions.
			var (pointer, button) = CreateSinglePointer(app);
			var sequence = new ActionSequence(pointer, 0);
			sequence.AddAction(pointer.CreatePointerMove(element, 0, 0, TimeSpan.FromMilliseconds(5)));
			sequence.AddAction(pointer.CreatePointerDown(button));
			// WinUI publishes focus changes asynchronously, before the release invokes a button.
			sequence.AddAction(pointer.CreatePause(TimeSpan.FromMilliseconds(50)));
			sequence.AddAction(pointer.CreatePointerUp(button));
			app.Driver.PerformActions([sequence]);
			return CommandResponse.SuccessEmptyResponse;
		}

		internal static void WaitForStablePosition(AppiumApp app, AppiumElement element)
		{
			if (!app.UsesWinCore)
				return;

			// WinCore sends physical clicks, so targets moving during navigation can be missed.
			var timeout = Stopwatch.StartNew();
			var stable = Stopwatch.StartNew();
			var position = element.Location;
			while (timeout.Elapsed < TimeSpan.FromSeconds(5))
			{
				Thread.Sleep(100);
				var current = element.Location;
				if (current != position)
				{
					position = current;
					stable.Restart();
				}
				else if (stable.Elapsed >= TimeSpan.FromMilliseconds(300))
				{
					return;
				}
			}

			throw new TimeoutException("The Windows element did not stop moving before the tap.");
		}

		internal static (OpenQA.Selenium.Appium.Interactions.PointerInputDevice Device, PointerButton Button) CreateSinglePointer(AppiumApp app) =>
			app.UsesWinCore
				? (new(PointerKind.Mouse), PointerButton.LeftMouse)
				: (new(PointerKind.Touch), PointerButton.TouchContact);

		internal static CommandResponse TapIOSCenter(AppiumApp app, AppiumElement element)
		{
			var size = element.Size;
			app.Driver.ExecuteScript("mobile: tap", new Dictionary<string, object>
			{
				["elementId"] = element.Id,
				["x"] = size.Width / 2,
				["y"] = size.Height / 2,
			});
			return CommandResponse.SuccessEmptyResponse;
		}

		CommandResponse TapCoordinates(float x, float y, bool screenRelative = false)
		{
			var origin = GetViewportOrigin(screenRelative);
			var (touchDevice, button) = CreateSinglePointer(_appiumApp);
			var sequence = new ActionSequence(touchDevice, 0);
			sequence.AddAction(touchDevice.CreatePointerMove(CoordinateOrigin.Viewport, (int)x - origin.X, (int)y - origin.Y, TimeSpan.FromMilliseconds(5)));
			sequence.AddAction(touchDevice.CreatePointerDown(button));
			sequence.AddAction(touchDevice.CreatePointerUp(button));
			_appiumApp.Driver.PerformActions(new List<ActionSequence> { sequence });

			return CommandResponse.SuccessEmptyResponse;
		}

		CommandResponse PressDown(IDictionary<string, object> parameters)
		{
			var element = GetAppiumElement(parameters["element"]);

			if (element == null)
			{
				return CommandResponse.FailedEmptyResponse;
			}

			var (touchDevice, button) = CreateSinglePointer(_appiumApp);

			var sequence = new ActionSequence(touchDevice, 0);
			sequence.AddAction(touchDevice.CreatePointerMove(element, 0, 0, TimeSpan.FromMilliseconds(5)));
			sequence.AddAction(touchDevice.CreatePointerDown(button));
			sequence.AddAction(touchDevice.CreatePause(TimeSpan.FromMilliseconds(250)));
			_appiumApp.Driver.PerformActions(new List<ActionSequence> { sequence });

			return CommandResponse.SuccessEmptyResponse;
		}

		CommandResponse RightClick(AppiumElement element)
		{
			// "ActionSequence" and "Actions" is not supported for right click on Windows
			if (_appiumApp.GetTestDevice() == TestDevice.Windows)
			{
				// WinAppDriver reports the element relative to the app window, but x/y
				// without an elementId in windows: click are virtual-screen coordinates.
				var windowOrigin = _appiumApp.Driver.Manage().Window.Position;
				var location = element.Location;
				var size = element.Size;
				_appiumApp.Driver.ExecuteScript("windows: click", new Dictionary<string, object>
				{
					{ "x", windowOrigin.X + location.X + size.Width / 2 },
					{ "y", windowOrigin.Y + location.Y + size.Height / 2 },
					{ "button", "right" },
				});
			}
			else if (_appiumApp.GetTestDevice() == TestDevice.Mac)
			{
				_appiumApp.Driver.ExecuteScript("macos: rightClick", new Dictionary<string, object>
				{
					{ "elementId", element.Id }
				});
			}

			return CommandResponse.SuccessEmptyResponse;
		}

		CommandResponse DoubleTap(IDictionary<string, object> parameters)
		{
			var element = GetAppiumElement(parameters["element"]);

			if (element == null)
			{
				return CommandResponse.FailedEmptyResponse;
			}

			WaitForStablePosition(_appiumApp, element);

			var (touchDevice, button) = CreateSinglePointer(_appiumApp);
			var sequence = new ActionSequence(touchDevice, 0);
			sequence.AddAction(touchDevice.CreatePointerMove(element, 0, 0, TimeSpan.FromMilliseconds(5)));

			sequence.AddAction(touchDevice.CreatePointerDown(button));
			sequence.AddAction(touchDevice.CreatePointerUp(button));
			sequence.AddAction(touchDevice.CreatePause(TimeSpan.FromMilliseconds(250)));
			sequence.AddAction(touchDevice.CreatePointerDown(button));
			sequence.AddAction(touchDevice.CreatePointerUp(button));
			_appiumApp.Driver.PerformActions(new List<ActionSequence> { sequence });

			return CommandResponse.SuccessEmptyResponse;
		}

		CommandResponse DoubleTapCoordinates(float x, float y)
		{
			var (touchDevice, button) = CreateSinglePointer(_appiumApp);
			var sequence = new ActionSequence(touchDevice, 0);
			sequence.AddAction(touchDevice.CreatePointerMove(CoordinateOrigin.Viewport, (int)x, (int)y, TimeSpan.FromMilliseconds(5)));

			sequence.AddAction(touchDevice.CreatePointerDown(button));
			sequence.AddAction(touchDevice.CreatePointerUp(button));
			sequence.AddAction(touchDevice.CreatePause(TimeSpan.FromMilliseconds(250)));
			sequence.AddAction(touchDevice.CreatePointerDown(button));
			sequence.AddAction(touchDevice.CreatePointerUp(button));
			_appiumApp.Driver.PerformActions(new List<ActionSequence> { sequence });

			return CommandResponse.SuccessEmptyResponse;
		}

		CommandResponse TouchAndHold(IDictionary<string, object> parameters)
		{
			var element = GetAppiumElement(parameters["element"]);

			if (element == null)
			{
				return CommandResponse.FailedEmptyResponse;
			}

			if (_appiumApp.UsesWinCore)
			{
				WaitForStablePosition(_appiumApp, element);
				var center = ElementToClickablePoint(element);
				return TouchAndHoldCoordinates(center.X, center.Y);
			}

			var (touchDevice, button) = CreateSinglePointer(_appiumApp);
			var longPress = new ActionSequence(touchDevice, 0);

			longPress.AddAction(touchDevice.CreatePointerMove(element, 0, 0, TimeSpan.FromMilliseconds(0)));
			longPress.AddAction(touchDevice.CreatePointerDown(button));
			longPress.AddAction(touchDevice.CreatePointerMove(element, 0, 0, TimeSpan.FromMilliseconds(2000)));
			longPress.AddAction(touchDevice.CreatePointerUp(button));
			_appiumApp.Driver.PerformActions(new List<ActionSequence> { longPress });

			return CommandResponse.SuccessEmptyResponse;
		}

		CommandResponse TouchAndHoldCoordinates(IDictionary<string, object> parameters)
		{
			if (parameters.TryGetValue("x", out var x) &&
				parameters.TryGetValue("y", out var y))
			{
				return TouchAndHoldCoordinates(Convert.ToSingle(x), Convert.ToSingle(y));
			}

			return CommandResponse.FailedEmptyResponse;
		}

		CommandResponse TouchAndHoldCoordinates(float x, float y)
		{
			if (_appiumApp.UsesWinCore)
			{
				WindowsTouchInput.TouchAndHold(_appiumApp.Driver, x, y);
				return CommandResponse.SuccessEmptyResponse;
			}

			var (touchDevice, button) = CreateSinglePointer(_appiumApp);
			var touchAndHoldCoordinates = new ActionSequence(touchDevice, 0);

			touchAndHoldCoordinates.AddAction(touchDevice.CreatePointerMove(CoordinateOrigin.Viewport, (int)x, (int)y, TimeSpan.FromMilliseconds(0)));
			touchAndHoldCoordinates.AddAction(touchDevice.CreatePointerDown(button));
			touchAndHoldCoordinates.AddAction(touchDevice.CreatePointerMove(CoordinateOrigin.Viewport, (int)x, (int)y, TimeSpan.FromMilliseconds(2000)));
			touchAndHoldCoordinates.AddAction(touchDevice.CreatePointerUp(button));
			_appiumApp.Driver.PerformActions(new List<ActionSequence> { touchAndHoldCoordinates });

			return CommandResponse.SuccessEmptyResponse;
		}

		CommandResponse DragAndDrop(IDictionary<string, object> actionParams)
		{
			AppiumElement? sourceAppiumElement = GetAppiumElement(actionParams["sourceElement"]);
			AppiumElement? destinationAppiumElement = GetAppiumElement(actionParams["destinationElement"]);

			if (sourceAppiumElement != null && destinationAppiumElement != null)
			{
				if (_appiumApp.UsesWinCore)
				{
					WaitForStablePosition(_appiumApp, sourceAppiumElement);
					WaitForStablePosition(_appiumApp, destinationAppiumElement);
				}

				var (touchDevice, button) = CreateSinglePointer(_appiumApp);
				var sequence = new ActionSequence(touchDevice, 0);
				sequence.AddAction(touchDevice.CreatePointerMove(sourceAppiumElement, 0, 0, TimeSpan.FromMilliseconds(5)));
				sequence.AddAction(touchDevice.CreatePointerDown(button));
				sequence.AddAction(touchDevice.CreatePause(TimeSpan.FromSeconds(1))); // Have to pause so the device doesn't think we are scrolling
				sequence.AddAction(touchDevice.CreatePointerMove(destinationAppiumElement, 0, 0, TimeSpan.FromSeconds(1)));
				sequence.AddAction(touchDevice.CreatePause(TimeSpan.FromMilliseconds(250))); // Let the target process drag-over before releasing
				sequence.AddAction(touchDevice.CreatePointerUp(button));
				_appiumApp.Driver.PerformActions(new List<ActionSequence> { sequence });

				return CommandResponse.SuccessEmptyResponse;
			}
			return CommandResponse.FailedEmptyResponse;
		}

		CommandResponse ScrollTo(IDictionary<string, object> parameters)
		{
			// This method will keep scrolling in the specified direction until it finds an element 
			// which matches the query, or until it times out.

			bool down = !parameters.TryGetValue("down", out object? val) || (bool)val;
			string toElementId = (string)parameters["elementId"];

			// First we need to determine the area within which we'll make our scroll gestures
			var window = _appiumApp?.Driver.Manage().Window
				?? throw new InvalidOperationException("Element to scroll within not specified, and no Window available. Cannot scroll.");
			Size scrollAreaSize = window.Size;

			var x = scrollAreaSize.Width / 2;
			var windowHeight = scrollAreaSize.Height;
			var topEdgeOfScrollAction = windowHeight * 0.1;
			var bottomEdgeOfScrollAction = windowHeight * 0.5;
			var startY = down ? bottomEdgeOfScrollAction : topEdgeOfScrollAction;
			var endY = down ? topEdgeOfScrollAction : bottomEdgeOfScrollAction;

			var timeout = TimeSpan.FromSeconds(15);
			DateTime start = DateTime.Now;

			while (true)
			{
				try
				{
					IUIElement found = _appiumApp.FindElement(toElementId);

					if (found != null && (!_appiumApp.UsesWinCore || found.IsDisplayed()))
					{
						// Success!
						return CommandResponse.SuccessEmptyResponse;
					}
				}
				catch (TimeoutException)
				{
					// Haven't found it yet, keep scrolling
				}

				long elapsed = DateTime.Now.Subtract(start).Ticks;
				if (elapsed >= timeout.Ticks)
				{
					Debug.WriteLine($">>>>> {elapsed} ticks elapsed, timeout value is {timeout.Ticks}");
					throw new TimeoutException($"Timed out scrolling to {toElementId}");
				}

				if (_appiumApp.UsesWinCore)
				{
					var origin = new WheelInputDevice.ScrollOrigin { Viewport = true, XOffset = x, YOffset = (int)startY };
					AppiumScrollActions.ScrollWinCoreWheel(_appiumApp.Driver, origin, 0, (int)(startY - endY));
					continue;
				}

				OpenQA.Selenium.Appium.Interactions.PointerInputDevice touchDevice = new(PointerKind.Touch);
				var scrollSequence = new ActionSequence(touchDevice, 0);
				scrollSequence.AddAction(touchDevice.CreatePointerMove(CoordinateOrigin.Viewport, x, (int)startY, TimeSpan.Zero));
				scrollSequence.AddAction(touchDevice.CreatePointerDown(PointerButton.TouchContact));
				scrollSequence.AddAction(touchDevice.CreatePointerMove(CoordinateOrigin.Viewport, x, (int)endY, TimeSpan.FromMilliseconds(500)));
				scrollSequence.AddAction(touchDevice.CreatePointerUp(PointerButton.TouchContact));
				_appiumApp.Driver.PerformActions([scrollSequence]);
			}
		}

		CommandResponse TapCoordinates(IDictionary<string, object> parameters)
		{
			if (parameters.TryGetValue("x", out var x) &&
				parameters.TryGetValue("y", out var y))
			{
				bool screenRelative = parameters.TryGetValue("screenRelative", out var value) && (bool)value;
				return TapCoordinates(Convert.ToSingle(x), Convert.ToSingle(y), screenRelative);
			}

			return CommandResponse.FailedEmptyResponse;
		}

		CommandResponse DoubleTapCoordinates(IDictionary<string, object> parameters)
		{
			if (parameters.TryGetValue("x", out var x) &&
				parameters.TryGetValue("y", out var y))
			{
				return DoubleTapCoordinates(Convert.ToSingle(x), Convert.ToSingle(y));
			}

			return CommandResponse.FailedEmptyResponse;
		}

		CommandResponse DragCoordinates(IDictionary<string, object> parameters)
		{
			parameters.TryGetValue("fromX", out var fromX);
			parameters.TryGetValue("fromY", out var fromY);

			parameters.TryGetValue("toX", out var toX);
			parameters.TryGetValue("toY", out var toY);

			if (fromX is not null && fromY is not null && toX is not null && toY is not null)
			{
				bool viewportRelative = parameters.TryGetValue("viewportRelative", out var value) && (bool)value;
				DragCoordinates(
					Convert.ToDouble(fromX),
					Convert.ToDouble(fromY),
					Convert.ToDouble(toX),
					Convert.ToDouble(toY),
					viewportRelative);

				return CommandResponse.SuccessEmptyResponse;
			}

			return CommandResponse.FailedEmptyResponse;
		}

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

		static PointF ElementToClickablePoint(AppiumElement element)
		{
			var location = element.Location;
			var size = element.Size;
			return new PointF(location.X + size.Width / 2f, location.Y + size.Height / 2f);
		}

		// Only explicitly screen-relative input needs the WinCore window origin.
		Point GetViewportOrigin(bool screenRelative) =>
			screenRelative && _appiumApp.UsesWinCore ? _appiumApp.Driver.Manage().Window.Position : Point.Empty;

		void DragCoordinates(double fromX, double fromY, double toX, double toY, bool viewportRelative)
		{
			var origin = GetViewportOrigin(screenRelative: !viewportRelative);
			var (touchDevice, button) = CreateSinglePointer(_appiumApp);
			var dragSequence = new ActionSequence(touchDevice, 0);
			dragSequence.AddAction(touchDevice.CreatePointerMove(CoordinateOrigin.Viewport, (int)fromX - origin.X, (int)fromY - origin.Y, TimeSpan.Zero));
			dragSequence.AddAction(touchDevice.CreatePointerDown(button));
			dragSequence.AddAction(touchDevice.CreatePointerMove(CoordinateOrigin.Viewport, (int)toX - origin.X, (int)toY - origin.Y, TimeSpan.FromMilliseconds(250)));
			dragSequence.AddAction(touchDevice.CreatePointerUp(button));
			_appiumApp.Driver.PerformActions([dragSequence]);
		}
	}
}