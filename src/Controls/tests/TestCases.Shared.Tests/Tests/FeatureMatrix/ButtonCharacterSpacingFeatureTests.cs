using System;
using NUnit.Framework;
using UITest.Appium;
using UITest.Core;

namespace Microsoft.Maui.TestCases.Tests;

[Category(UITestCategories.Button)]
public class ButtonCharacterSpacingFeatureTests : _GalleryUITest
{
	public override string GalleryPageName => ButtonFeatureTests.ButtonFeatureMatrix;

	public ButtonCharacterSpacingFeatureTests(TestDevice testDevice) : base(testDevice)
	{
	}

	[Test]
	public void VerifyButton_CharacterSpacingAndText()
	{
		App.WaitForElement("Options");
		App.Tap("Options");
		App.WaitForElement("CharacterSpacingEntry");
		App.ClearText("CharacterSpacingEntry");
		App.EnterText("CharacterSpacingEntry", "5");
		App.WaitForElement("TextEntry");
		App.ClearText("TextEntry");
		App.EnterText("TextEntry", "Button CharacterSpacing");
		App.WaitForElement("Apply");
		App.Tap("Apply");
		App.WaitForElementTillPageNavigationSettled("ButtonControl");
		App.WaitForElement("ClickedEventLabel");
		App.Tap("ClickedEventLabel");
		VerifyScreenshot(tolerance: 0.5, retryTimeout: TimeSpan.FromSeconds(2));
	}
}
