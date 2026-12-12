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

	public override string Issue => "Android animations complete at the configured startup scale";

	protected override void TryToResetTestState() { }

	[Test]
	[Category(UITestCategories.Animation)]
	public async Task FadesCompleteAtScaleZeroAndAnimateAfterRestoringScale()
	{
		var driver = ((AppiumApp)App).Driver;
		var capabilities = driver.Capabilities;
		var serial = capabilities.GetCapability("deviceUDID") as string
			?? capabilities.GetCapability("appium:deviceUDID") as string
			?? capabilities.GetCapability("udid") as string
			?? capabilities.GetCapability("appium:udid") as string;
		Assert.That(serial, Is.Not.Null.And.Not.Empty, "The active Android device must be identified before changing its settings.");
		var apiLevel = await RunAdbAsync(serial!, "getprop", "ro.build.version.sdk");
		Assert.That(int.TryParse(apiLevel, out var sdk), Is.True, $"Could not read the Android API level: '{apiLevel}'.");
		if (sdk is not (24 or 25 or 30))
			Assert.Ignore($"This regression test runs on Android APIs 24, 25, and 30. The active device is API {sdk}.");

		var original = await RunAdbAsync(serial!, "settings", "get", "global", AnimatorScale);
		Assert.That(original == "null" || float.TryParse(original, CultureInfo.InvariantCulture, out _), Is.True,
			"The original animator scale must be readable before changing it.");

		try
		{
			await RelaunchAtScaleAsync("0");
			App.WaitForElement("Issue41250LongFade").Click();
			App.WaitForElement("Fade finished promptly", timeoutMessage: "The startup fade did not finish promptly at scale 0.");

			if (sdk is 24 or 25)
				await RunAdbAsync(serial!, "settings", "put", "global", AnimatorScale, "1");
			else
				await RelaunchAtScaleAsync("1");

			App.WaitForElement("Issue41250Fade").Click();
			App.WaitForElement("Fade played normally", timeoutMessage: "A new fade did not animate normally after restoring scale 1.");
		}
		finally
		{
			if (original == "null")
				await RunAdbAsync(serial!, "settings", "delete", "global", AnimatorScale);
			else
				await RunAdbAsync(serial!, "settings", "put", "global", AnimatorScale, original);
		}

		async Task RelaunchAtScaleAsync(string scale)
		{
			var appId = App.GetAppId();
			driver.TerminateApp(appId);
			await RunAdbAsync(serial!, "settings", "put", "global", AnimatorScale, scale);
			driver.ActivateApp(appId);
			base.TryToResetTestState();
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