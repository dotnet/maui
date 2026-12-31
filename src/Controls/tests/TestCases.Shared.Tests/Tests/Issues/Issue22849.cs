#if WINDOWS
using System.Globalization;
using NUnit.Framework;
using OpenQA.Selenium;
using UITest.Appium;
using UITest.Core;

namespace Microsoft.Maui.TestCases.Tests.Issues;

public class Issue22849 : _IssuesUITest
{
	public Issue22849(TestDevice device) : base(device) { }

	public override string Issue => "CollectionView group footer button executes its command";

	[Test]
	[ShardedTestCategory(UITestCategories.CollectionView, shard: 5)]
	public void ClickingGroupFooterButtonExecutesCommand()
	{
		this.IgnoreOnWindowsCV2("Regression test for the legacy Windows CollectionView handler.");

		const string statusId = "GroupFooterCommandStatus";
		Assert.That(App.WaitForElement(statusId).GetText(), Is.EqualTo("Not executed"));

		App.WaitForElement("GroupFooterButton");
		var driver = ((AppiumApp)App).Driver;
		var element = driver.FindElement(OpenQA.Selenium.Appium.MobileBy.AccessibilityId("GroupFooterButton"));
		// Use the UI Automation hit point, not the bounding-box center or the button's Invoke pattern.
		float x = 0, y = 0;
		Assert.That(() =>
		{
			// Read the raw response: Selenium's string attribute API discards WinCore's structured point.
			var response = driver.CommandExecutor.Execute(new Command(driver.SessionId, DriverCommand.GetElementAttribute,
				new Dictionary<string, object> { ["id"] = element.Id, ["name"] = "ClickablePoint" }));
			return response.Value is Dictionary<string, object> coordinates &&
				coordinates.TryGetValue("x", out var pointX) && coordinates.TryGetValue("y", out var pointY) &&
				float.TryParse(Convert.ToString(pointX, CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture, out x) && float.IsFinite(x) &&
				float.TryParse(Convert.ToString(pointY, CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture, out y) && float.IsFinite(y);
		}, Is.True.After(5000, 100), "Windows did not report a clickable point for the group footer button.");

		App.ClickCoordinates(x, y);

		Assert.That(App.WaitForTextEqualToElement(statusId, "Command executed"), Is.True,
			() => $"Click at ({x}, {y}) did not execute the command. Status: '{App.WaitForElement(statusId).GetText()}'.");
	}
}
#endif
