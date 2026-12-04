using System;
using System.Globalization;
using System.Linq;
using NUnit.Framework;
using UITest.Appium;
using UITest.Core;

namespace Microsoft.Maui.TestCases.Tests.Issues;

public class Issue41032 : _IssuesUITest
{
	public Issue41032(TestDevice device) : base(device)
	{
	}

	public override string Issue => "Long press GetPosition uses the same coordinate system as tap";

	[Test]
	[Category(UITestCategories.Gestures)]
	public void LongPressGetPositionMatchesTap()
	{
		App.WaitForElement("GestureTarget");
		App.Tap("GestureTarget");
		var tapText = App.FindElement("TapPositions").GetText()
			?? throw new AssertionException("Tap position results were not available.");
		var tapPositions = ParsePositions(tapText);

#if MACCATALYST
		App.LongPress("GestureTarget");
#else
		App.TouchAndHold("GestureTarget");
#endif

		var longPressText = App.FindElement("LongPressPositions").GetText()
			?? throw new AssertionException("Long press position results were not available.");
		var longPressPositions = ParsePositions(longPressText);
		Assert.That(longPressPositions.Length, Is.EqualTo(tapPositions.Length));

		for (int i = 0; i < tapPositions.Length; i++)
		{
			Assert.That(longPressPositions[i].X, Is.EqualTo(tapPositions[i].X).Within(3));
			Assert.That(longPressPositions[i].Y, Is.EqualTo(tapPositions[i].Y).Within(3));
		}
	}

	[Test]
	[Category(UITestCategories.Gestures)]
	public void SavedLongPressPositionSurvivesSecondTouchAndTargetMovement()
	{
		if (Device != TestDevice.Android && Device != TestDevice.Windows)
		{
			Assert.Ignore("Deferred long-press position checks target Android and Windows behavior.");
		}

		App.WaitForElement("GestureTarget");
		App.TouchAndHold("GestureTarget");
		var initialText = App.FindElement("LongPressPositions").GetText()
			?? throw new AssertionException("Long press position results were not available.");
		var initialPositions = ParsePositions(initialText);

		var targetRect = App.FindElement("GestureTarget").GetRect();
		App.TapCoordinates(
			targetRect.X + targetRect.Width * 0.25f,
			targetRect.Y + targetRect.Height * 0.25f);

		var tapText = App.FindElement("TapPositions").GetText()
			?? throw new AssertionException("Follow-up tap position results were not available.");
		var tapPositions = ParsePositions(tapText);
		Assert.That(Math.Abs(tapPositions[1].X - initialPositions[1].X), Is.GreaterThan(5),
			"The follow-up tap must use a different local position on the same target.");

		App.Tap("ReadSavedLongPressPositions");
		var afterSecondTouchText = App.FindElement("DeferredLongPressPositions").GetText()
			?? throw new AssertionException("Deferred long press position results were not available.");
		var afterSecondTouchPositions = ParsePositions(afterSecondTouchText);
		AssertPositionsEqual(initialPositions, afterSecondTouchPositions);

		if (Device == TestDevice.Windows)
		{
			App.Tap("MoveGestureTarget");
			App.Tap("ReadSavedLongPressPositions");

			var afterMovementText = App.FindElement("DeferredLongPressPositions").GetText()
				?? throw new AssertionException("Deferred long press position results were not available after moving the target.");
			var afterMovementPositions = ParsePositions(afterMovementText);
			AssertPositionsEqual(initialPositions, afterMovementPositions);
		}
	}

	static void AssertPositionsEqual((double X, double Y)[] expected, (double X, double Y)[] actual)
	{
		Assert.That(actual.Length, Is.EqualTo(expected.Length));
		for (int i = 0; i < expected.Length; i++)
		{
			Assert.That(actual[i].X, Is.EqualTo(expected[i].X).Within(3));
			Assert.That(actual[i].Y, Is.EqualTo(expected[i].Y).Within(3));
		}
	}

	static (double X, double Y)[] ParsePositions(string value) =>
		value.Split('|')
			.Select(point => point.Split(','))
			.Select(coordinates => (
				double.Parse(coordinates[0], CultureInfo.InvariantCulture),
				double.Parse(coordinates[1], CultureInfo.InvariantCulture)))
			.ToArray();
}
