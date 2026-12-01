using NUnit.Framework;
using UITest.Appium;
using UITest.Core;

namespace Microsoft.Maui.TestCases.Tests.Issues;

public class Issue27338 : _IssuesUITest
{
	public Issue27338(TestDevice device) : base(device)
	{
	}

	public override string Issue => "[Windows] PopModalAsync in Appearing can leave the modal visible";

	[Test]
	[Category(UITestCategories.Navigation)]
	public void PopModalFromAppearingShouldCompleteNavigation()
	{
		App.WaitForElement("StartPopOnAppearing");
		App.Tap("StartPopOnAppearing");

		var successLabel = App.WaitForElement("SuccessLabel");
		Assert.That(successLabel.GetText(), Is.EqualTo("If this is visible, the PopOnAppearing test has passed."));
	}
}
