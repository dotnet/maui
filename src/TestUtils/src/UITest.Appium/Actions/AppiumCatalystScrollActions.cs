using OpenQA.Selenium.Appium;
using OpenQA.Selenium.Interactions;
using UITest.Core;

namespace UITest.Appium
{
	public class AppiumCatalystScrollActions : AppiumScrollActions
	{
		public AppiumCatalystScrollActions(AppiumApp appiumApp) : base(appiumApp) { }
		protected override void PerformActions(AppiumDriver driver, int startX, int startY, int endX, int endY, ScrollStrategy strategy, int swipeSpeed, string? elementId = "")
		{
			if (strategy == ScrollStrategy.Gesture)
			{
				var pointer = new PointerInputDevice(PointerKind.Mouse);
				var drag = new ActionSequence(pointer, 0);
				drag.AddAction(pointer.CreatePointerMove(CoordinateOrigin.Viewport, startX, startY, TimeSpan.FromMilliseconds(10)));
				drag.AddAction(pointer.CreatePointerDown(MouseButton.Left));
				drag.AddAction(pointer.CreatePointerMove(CoordinateOrigin.Viewport, endX, endY, TimeSpan.FromMilliseconds(swipeSpeed)));
				drag.AddAction(pointer.CreatePointerUp(MouseButton.Left));
				driver.PerformActions([drag]);
				return;
			}

			driver.ExecuteScript("macos: scroll", new Dictionary<string, object>
			{
				{"elementId", elementId!},
				{"deltaY" , endY - startY},
				{"deltaX" , endX - startX},
			});
			return;
		}
	}
}
