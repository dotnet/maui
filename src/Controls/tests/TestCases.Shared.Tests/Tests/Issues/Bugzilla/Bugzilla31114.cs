#if TEST_FAILS_ON_CATALYST && TEST_FAILS_ON_IOS && TEST_FAILS_ON_ANDROID
// Disabled on Catalyst.
// On IOS the cells are disapper randomly https://github.com/dotnet/maui/issues/25656, 
// On Android scroll positions not reseted on Android Issue: https://github.com/dotnet/maui/issues/26661.
using NUnit.Framework;
using UITest.Appium;
using UITest.Core;

namespace Microsoft.Maui.TestCases.Tests.Issues;

public class Bugzilla31114 : _IssuesUITest
{
	public Bugzilla31114(TestDevice testDevice) : base(testDevice)
	{
	}

	public override string Issue => "iOS ContextAction leaves blank line after swiping in ListView";

	[Test]
	[Category(UITestCategories.ContextActions)]
	public void Bugzilla31114Test()
	{
		const string listId = "TaskList";
		App.WaitForElement(listId);
		for (int i = 0; i < 5; i++)
		{
			App.ScrollDown(listId, swipePercentage: 0.5);
		}
		App.Tap("btnLoad");
		ScrollUntilVisible("PIPE #1009");
		App.WaitForElement("PIPE #1007");
		App.WaitForElement("PIPE #1008");
		ScrollUntilVisible("PIPE #1013");
		App.WaitForElement("PIPE #1010");
		App.WaitForElement("PIPE #1011");
		App.WaitForElement("PIPE #1012");

		void ScrollUntilVisible(string rowName)
		{
			const double smallScroll = 0.15;
			var listBounds = App.WaitForElement(listId).GetRect();
			bool scrollSent = false;
			App.WaitForElement(() =>
			{
				if (scrollSent)
				{
					var row = App.FindElementByText(rowName);
					if (row is not null && listBounds.IntersectsWith(row.GetRect()))
						return row;
				}

				App.ScrollDown(listId, swipePercentage: smallScroll);
				scrollSent = true;
				return null;
			}, $"{rowName} did not scroll into the task list viewport.");
		}
	}
}
#endif