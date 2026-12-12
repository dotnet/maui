#if ANDROID || IOS // Device orientation is not supported on Windows or MacCatalyst.
using NUnit.Framework;
using OpenQA.Selenium;
using UITest.Appium;
using UITest.Core;

namespace Microsoft.Maui.TestCases.Tests.Issues;

public class Issue26910 : _IssuesUITest
{
	public Issue26910(TestDevice device) : base(device)
	{
	}

	public override string Issue => "Button WordWrap leaves extra blank space in CollectionView after rotation";

	[Test]
	[ShardedTestCategory(UITestCategories.CollectionView, shard: 1)]
	public void WordWrappedButtonsResizeAfterRotation()
	{
		const string buttonId = "Issue26910Button1";
		try
		{
			App.SetOrientationPortrait();
			var portrait = App.WaitForElementAndGetRect(buttonId);

			// The Android device test separately checks exact text and item heights.
			for (int rotation = 0; rotation < 2; rotation++)
			{
				App.SetOrientationLandscape();
				App.WaitForElement(MatchingButtonInLandscape, "The wrapped button should get wider and shorter in landscape.");

				App.SetOrientationPortrait();
				App.WaitForElement(MatchingButtonInPortrait, "The wrapped button should return to its portrait size.");
			}

			IUIElement? MatchingButtonInLandscape() => FindResizedButton(landscape: true);
			IUIElement? MatchingButtonInPortrait() => FindResizedButton(landscape: false);

			IUIElement? FindResizedButton(bool landscape)
			{
				try
				{
					if (App.FindElement(buttonId) is not { } button)
						return null;

					var bounds = button.GetRect();
					bool matches = landscape
						? bounds.Width > portrait.Width && bounds.Height < portrait.Height
						: Math.Abs(bounds.Width - portrait.Width) <= 1 && Math.Abs(bounds.Height - portrait.Height) <= 1;
					return matches ? button : null;
				}
				catch (StaleElementReferenceException)
				{
					// Rotation can recycle the item between lookup and reading its bounds.
					return null;
				}
			}
		}
		finally
		{
			App.SetOrientationPortrait();
		}
	}
}
#endif
