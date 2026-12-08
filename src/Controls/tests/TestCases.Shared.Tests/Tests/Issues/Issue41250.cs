#if ANDROID
using System.Diagnostics;
using System.Globalization;
using NUnit.Framework;
using UITest.Appium;
using UITest.Core;

namespace Microsoft.Maui.TestCases.Tests.Issues;

public class Issue41250 : _IssuesUITest
{
	const string AnimatorScale = "animator_duration_scale";

	public Issue41250(TestDevice device) : base(device) { }

	public override string Issue => "Android animations respect live animator duration scale changes";

	[Test]
	[Category(UITestCategories.Animation)]
	public async Task FadesFollowDurationScaleChangesWithoutRestart()
	{
		var capabilities = ((AppiumApp)App).Driver.Capabilities;
		var platformVersion = capabilities.GetCapability("platformVersion") as string;
		if (platformVersion != "7" && platformVersion?.StartsWith("7.", StringComparison.Ordinal) != true)
			Assert.Ignore("This regression only applies to Android 7 (API 24 and 25).");

		App.WaitForElement("Issue41250Fade", timeoutMessage: "The Issue41250 test page did not open.");

		var serial = capabilities.GetCapability("deviceUDID") as string
			?? capabilities.GetCapability("appium:deviceUDID") as string
			?? capabilities.GetCapability("udid") as string
			?? capabilities.GetCapability("appium:udid") as string;
		Assert.That(serial, Is.Not.Null.And.Not.Empty, "The active Android device must be identified before changing its settings.");
		var original = await RunAdbAsync(serial!, "settings", "get", "global", AnimatorScale);
		Assert.That(original == "null" || float.TryParse(original, CultureInfo.InvariantCulture, out _), Is.True,
			"The original animator scale must be readable before changing it.");

		try
		{
			await RunAdbAsync(serial!, "settings", "put", "global", AnimatorScale, "0");
			App.WaitForElement("Issue41250Fade").Click();
			App.WaitForElement("Fade completed immediately");

			await RunAdbAsync(serial!, "settings", "put", "global", AnimatorScale, "1");
			App.WaitForElement("Issue41250Fade").Click();
			App.WaitForElement("Fade completed asynchronously");

			App.WaitForElement("Issue41250LongFade").Click();
			App.WaitForElement("Fade pending");
			await RunAdbAsync(serial!, "settings", "put", "global", AnimatorScale, "0");
			App.WaitForElement("Fade completed asynchronously", timeout: TimeSpan.FromSeconds(10));

			App.WaitForElement("Issue41250Fade").Click();
			App.WaitForElement("Fade completed immediately");
		}
		finally
		{
			if (original == "null")
				await RunAdbAsync(serial!, "settings", "delete", "global", AnimatorScale);
			else
				await RunAdbAsync(serial!, "settings", "put", "global", AnimatorScale, original);
		}
	}

	static async Task<string> RunAdbAsync(string serial, params string[] arguments)
	{
		var startInfo = new ProcessStartInfo("adb")
		{
			UseShellExecute = false,
			RedirectStandardOutput = true,
			RedirectStandardError = true,
			ArgumentList = { "-s", serial, "shell" },
		};
		foreach (var argument in arguments)
			startInfo.ArgumentList.Add(argument);

		using var process = Process.Start(startInfo)!;
		var output = process.StandardOutput.ReadToEndAsync();
		var error = process.StandardError.ReadToEndAsync();
		await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(10));
		Assert.That(process.ExitCode, Is.Zero, await error);
		return (await output).Trim();
	}
}
#endif