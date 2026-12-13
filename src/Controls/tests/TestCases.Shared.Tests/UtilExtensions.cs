using System.Diagnostics;
using System.Drawing;
using NUnit.Framework;
using NUnit.Framework.Interfaces;
using NUnit.Framework.Internal;
using OpenQA.Selenium;
using UITest.Appium;
using UITest.Appium.NUnit;
using UITest.Core;

namespace Microsoft.Maui.TestCases.Tests
{
	public static class UtilExtensions
	{
		const string goToTestButtonId = "GoToTestButton";

		/// <summary>
		/// Retries transient NUnit assertions without retaining failed observations in the test result.
		/// </summary>
		public static void RetryAssert(
			this IApp app,
			Action assertToRetry,
			TimeSpan? timeout = null,
			TimeSpan? retryFrequency = null)
		{
			var deadline = timeout ?? TimeSpan.FromSeconds(15);
			var interval = retryFrequency ?? TimeSpan.FromMilliseconds(500);
			var stopwatch = Stopwatch.StartNew();

			while (true)
			{
				try
				{
					// NUnit records caught assertion failures in the enclosing test result.
					var enclosingResult = TestExecutionContext.CurrentContext.CurrentResult;
					using var context = new TestExecutionContext.IsolatedContext();
					try
					{
						assertToRetry();
						var result = TestExecutionContext.CurrentContext.CurrentResult;
						if (result.AssertionResults.Any(assertion => assertion.Status == AssertionStatus.Failed))
							throw new MultipleAssertException(result);
						return;
					}
					finally
					{
						foreach (var assertion in TestExecutionContext.CurrentContext.CurrentResult.AssertionResults)
						{
							if (assertion.Status == AssertionStatus.Warning)
								enclosingResult.RecordAssertion(assertion);
						}
					}
				}
				catch (Exception exception) when (
					(exception is AssertionException or MultipleAssertException or StaleElementReferenceException or NoSuchElementException)
					&& stopwatch.Elapsed < deadline)
				{
					var remaining = deadline - stopwatch.Elapsed;
					if (remaining > TimeSpan.Zero)
						Thread.Sleep(interval < remaining ? interval : remaining);
				}
			}
		}

		public static IQuery GetCollapsibleShellSearchQuery(this IApp app, string placeholder)
		{
			// Android's collapsed menu item uses SearchHandler.Placeholder as its title.
			// iOS exposes the native search field, as in GetShellSearchHandler.
			return app.GetTestDevice() == TestDevice.Android
				? AppiumQuery.ByAccessibilityId(placeholder)
				: AppiumQuery.ByXPath("//XCUIElementTypeSearchField");
		}

		/// <summary>
		/// Ignores the current test only when running in the Android Shell Renderer configuration.
		/// </summary>
		public static void IgnoreOnAndroidShellRenderer(this UITestContextBase testBase, string reason)
		{
			if (testBase.Device == TestDevice.Android && string.Equals(
				Environment.GetEnvironmentVariable("TEST_CONFIGURATION_ARGS"),
				"ShellRenderer", StringComparison.OrdinalIgnoreCase))
			{
				Assert.Ignore(reason);
			}
		}

		/// <summary>
		/// Ignores the current test only when running in the Android Shell Handler configuration.
		/// </summary>
		public static void IgnoreOnAndroidShellHandler(this UITestContextBase testBase, string reason)
		{
			if (testBase.Device == TestDevice.Android && !string.Equals(
				Environment.GetEnvironmentVariable("TEST_CONFIGURATION_ARGS"),
				"ShellRenderer", StringComparison.OrdinalIgnoreCase))
			{
				Assert.Ignore(reason);
			}
		}

		/// <summary>
		/// Ignores the current test only when running in the Windows CollectionView1 configuration.
		/// </summary>
		public static void IgnoreOnWindowsCV1(this UITestContextBase testBase, string reason)
		{
			if (testBase.Device == TestDevice.Windows &&
				Environment.GetEnvironmentVariable("TEST_CONFIGURATION_ARGS")?.Contains(
					"UseWindowsCV1:true", StringComparison.OrdinalIgnoreCase) == true)
			{
				Assert.Ignore(reason);
			}
		}

		/// <summary>
		/// Ignores the current test only when running in the Windows CollectionView2 configuration.
		/// </summary>
		public static void IgnoreOnWindowsCV2(this UITestContextBase testBase, string reason)
		{
			if (testBase.Device == TestDevice.Windows &&
				Environment.GetEnvironmentVariable("TEST_CONFIGURATION_ARGS")?.Contains(
					"UseWindowsCV1:true", StringComparison.OrdinalIgnoreCase) != true)
			{
				Assert.Ignore(reason);
			}
		}

		public static void Back(this UITestContextBase testBase)
		{
			if (testBase.Device == TestDevice.Android)
			{
				var query = testBase.App.Query.ByAccessibilityId("Navigate up").First();
				query.Click();
			}
			else if (testBase.Device == TestDevice.iOS || testBase.Device == TestDevice.Mac)
			{
				// Get the first NavigationBar we can find and the first button in it (the back button), index starts at 1
				var queryBy = testBase.App.Query.ByClass("XCUIElementTypeNavigationBar").First().ByClass("XCUIElementTypeButton").First();
				queryBy.Click();
			}
			else
			{
				testBase.App.FindElement("NavigationViewBackButton").Click();
			}
		}

		public static void NavigateToGallery(this IApp app, string page, string? pageReadyElement = null)
		{
			if (!app.Config.GetProperty<bool>("DirectLaunch"))
			{
				app.WaitForGoToTestButtonWithRecovery();
				NavigateTo(app, page, pageReadyElement);
			}
		}

		// Waits for the gallery's "Go To Test button" and, if it never appears (the usual
		// symptom of a HostApp crash — on Android a "keeps stopping"/ANR dialog blocks the
		// relaunched app), tries to break the crash loop and retry instead of letting a
		// single crash cascade into every following fixture failing OneTimeSetUp.
		public static void WaitForGoToTestButtonWithRecovery(this IApp app, string? timeoutMessage = null)
		{
			var message = timeoutMessage ?? "Timed out waiting for Go To Test button to appear";
			try
			{
				app.WaitForElement(goToTestButtonId, message, TimeSpan.FromMinutes(2));
				return;
			}
			catch (TimeoutException)
			{
				// Recovery is only meaningful on Android, where the system crash dialog
				// blocks relaunch. Elsewhere, surface the original failure unchanged.
				if (app.GetTestDevice() != TestDevice.Android)
					throw;
			}

			// Tiered recovery: first a soft reset (dismiss dialog + force-stop + relaunch),
			// then a hard reset (also clears app data) if the soft reset didn't bring the
			// gallery back. Use a short retry timeout — a recovered app shows the gallery
			// within seconds, so we don't want to pay another full 2-minute wait per tier.
			var retryTimeout = TimeSpan.FromSeconds(45);
			foreach (var hard in new[] { false, true })
			{
				try
				{
					app.CommandExecutor.Execute("recoverFromCrash", new Dictionary<string, object> { ["hard"] = hard });
				}
				catch
				{
					// best effort — fall through to the retry wait
				}

				try
				{
					app.WaitForElement(goToTestButtonId, message, retryTimeout);
					return;
				}
				catch (TimeoutException)
				{
					// escalate to the next (harder) tier
				}
			}

			// Could not recover (e.g. a deterministic startup crash or a broken emulator) —
			// surface the failure so it isn't silently swallowed.
			throw new TimeoutException($"{message} (the app did not recover after crash-recovery attempts)");
		}

		public static void NavigateTo(this IApp app, string text, string? pageReadyElement = null)
		{
			app.WaitForElement("SearchBar");
			app.ClearText("SearchBar");
			if (!string.IsNullOrWhiteSpace(text))
			{
				app.EnterText("SearchBar", text);
			}
			app.Tap(goToTestButtonId);

			if (pageReadyElement is null)
				app.WaitForNoElement(goToTestButtonId, "Timed out waiting for Go To Test button to disappear", TimeSpan.FromMinutes(1));
			else
				app.WaitForElement(pageReadyElement, $"Timed out waiting for {pageReadyElement} after navigating to {text}", TimeSpan.FromMinutes(1));
		}

		public static int CenterX(this Rectangle rect)
		{
			return rect.X + rect.Width / 2;
		}

		public static int CenterY(this Rectangle rect)
		{
			return rect.Y + rect.Height / 2;
		}

		/// <summary>
		/// Taps at the center of an element using touch coordinates.
		/// Use this instead of App.Tap() for elements with TapGestureRecognizer,
		/// because App.Tap() uses element.Click() which triggers Android's accessibility
		/// click (performClick). MAUI uses GestureDetector for tap recognition through
		/// touch events, not OnClickListener, so element.Click() doesn't fire TapGestureRecognizer.
		/// </summary>
		public static void TapElement(this IApp app, string automationId)
		{
			// The element can be re-rendered between the query and the geometry read (for example
			// filtered SearchHandler results), so re-query on a stale reference before tapping.
			var rect = app.WaitForElementAndGetRect(automationId);
			app.TapCoordinates(rect.CenterX(), rect.CenterY());
		}

		public static void AssertMemoryTest(this IApp app)
		{
			try
			{
				app.WaitForElement("Success", timeout: TimeSpan.FromSeconds(10));
			}
			catch
			{
				var failure = app.FindElement("Failed")?.GetText();
				if (failure is not null)
				{
					Assert.Fail(failure);
				}

				throw;
			}
		}

		public static void TapFirstSearchResult(this IApp app, UITestContextBase context, IUIElement searchHandler, string searchResultIdentifier = "SearchResultName")
		{
			if (context.Device == TestDevice.Android)
			{
				// Android does not support selecting elements in SearchHandler results
				var y = searchHandler.GetRect().Y + searchHandler.GetRect().Height;
				app.TapCoordinates(searchHandler.GetRect().X + 10, y + 10);
			}
			else if (app is AppiumCatalystApp || app is AppiumIOSApp)
			{
				// Native clicks wait for idle and can lose the filtered result before dispatching the click.
				// The results list can also be re-rendered between the query and the tap, leaving a stale
				// element reference; read a fresh rect (retrying on stale) and tap its coordinates instead.
				var rect = app.WaitForElementAndGetRect(searchResultIdentifier);
				app.TapCoordinates(rect.CenterX(), rect.CenterY());
			}
			else
			{
				var searchResults = app.FindElements(searchResultIdentifier);
				searchResults.First().Tap();
			}
		}

		public static void TapShellBackArrowWithImageOverride(this IApp app, string imageAutomationId)
		{
			if (app is AppiumCatalystApp)
			{
				// Tahoe exposes the image-overridden button without its identifier and as disabled.
				// Use pointer input on the navigation button rather than bypassing its command.
				var rect = app.WaitForElement(AppiumQuery.ByXPath("//XCUIElementTypeNavigationBar/XCUIElementTypeButton[1]")).GetRect();
				app.TapCoordinates(rect.CenterX(), rect.CenterY());
			}
			else if (app is AppiumIOSApp iosApp && HelperExtensions.IsIOS26OrHigher(iosApp))
			{
				app.Back();
			}
			else
			{
				app.TapBackArrow(imageAutomationId);
			}
		}
	}
}