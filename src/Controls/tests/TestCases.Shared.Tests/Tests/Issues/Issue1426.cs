using System.Drawing;
using NUnit.Framework;
using UITest.Appium;
using UITest.Core;

namespace Microsoft.Maui.TestCases.Tests.Issues;

public class Issue1426 : _IssuesUITest
{
	public Issue1426(TestDevice testDevice) : base(testDevice)
	{
	}

	public override string Issue => "SetHasNavigationBar screen height wrong";

	[Test]
	[Category(UITestCategories.LifeCycle)]
	public void Issue1426Test()
	{
		var beforeRect = GetSettledImageRect();
		App.WaitForElement("NextButtonID");
		App.Tap("NextButtonID");
		App.WaitForElement("PopButtonId");
		App.Tap("PopButtonId");
		var afterRect = GetSettledImageRect();
		Assert.That(afterRect.X, Is.EqualTo(beforeRect.X));
		Assert.That(afterRect.Y, Is.EqualTo(beforeRect.Y));
	}

	// The image can be found before its final layout. It is settled once it is centered under
	// the button, which fills the same grid column.
	Rectangle GetSettledImageRect()
	{
		var buttonCenter = App.WaitForElementAndGetRect("NextButtonID").CenterX();
		Rectangle imageRect = default;

		Assert.That(() =>
		{
			imageRect = App.WaitForElementAndGetRect("CoffeeImageId");
			return imageRect.CenterX();
		}, Is.EqualTo(buttonCenter).Within(2).After(10000, 250));

		return imageRect;
	}
}