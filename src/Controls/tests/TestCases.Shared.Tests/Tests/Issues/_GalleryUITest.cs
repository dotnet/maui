using NUnit.Framework;
using UITest.Appium;
using UITest.Core;

namespace Microsoft.Maui.TestCases.Tests
{
	public abstract class _GalleryUITest : UITest
	{
		public _GalleryUITest(TestDevice device) : base(device) { }

		protected override string StartupTest => GalleryPageName;

		public override void LaunchAppWithTest()
		{
			const int maxRetries = 3;
			const int delayBetweenRetries = 2000; // 2 seconds

			for (int attempt = 1; attempt <= maxRetries; attempt++)
			{
				try
				{
					App.LaunchApp(GalleryPageName, ResetAfterEachTest);
					return; // Success, exit retry loop
				}
				catch (Exception)
				{
					if (attempt == maxRetries)
					{
						TestContext.WriteLine($"Failed to launch app after {maxRetries} attempts.");
						throw; // Final attempt failed, rethrow the original exception
					}

					// Wait before retrying
					System.Threading.Thread.Sleep(delayBetweenRetries);
				}
			}
		}

		protected override void TryToResetTestState()
		{
			base.TryToResetTestState();
			if (!UseDirectLaunch)
				App.NavigateToGallery(GalleryPageName, GalleryPageReadyElement);
			else if (GalleryPageReadyElement is string readyElement)
				App.WaitForElementTillPageNavigationSettled(readyElement);

			if (GallerySubPageButton is string subPageButton)
			{
				App.WaitForElementTillPageNavigationSettled(subPageButton);
				App.Tap(subPageButton);
			}
		}

		public abstract string GalleryPageName { get; }

		protected virtual string? GalleryPageReadyElement => null;
		protected virtual string? GallerySubPageButton => null;
	}
}