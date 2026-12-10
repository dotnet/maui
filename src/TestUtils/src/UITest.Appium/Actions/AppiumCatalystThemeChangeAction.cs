using System.Diagnostics;
using UITest.Core;

namespace UITest.Appium
{
	public class AppiumCatalystThemeChangeAction : ICommandExecutionGroup
	{
		const string SetLightTheme = "setLightTheme";
		const string SetDarkTheme = "setDarkTheme";

		static readonly TimeSpan AppearanceChangeTimeout = TimeSpan.FromSeconds(30);

		// Telling "System Events" to change the appearance sends an Apple Event, which needs the
		// Automation (TCC) permission. On CI agents where it was never granted, macOS shows a
		// "wants access to control System Events" prompt that stays on screen and covers the app
		// in every later screenshot. Calling SkyLight, the private framework that System Settings
		// and System Events use, from JavaScript for Automation sends no Apple Event.
		const string SetAppearanceScript = """
			function run(argv) {
				const requested = argv[0];
				if (requested !== 'dark' && requested !== 'light')
					throw new Error('Expected "dark" or "light" but got "' + requested + '".');
				if (!$.NSBundle.bundleWithPath('/System/Library/PrivateFrameworks/SkyLight.framework').load)
					throw new Error('Unable to load SkyLight.framework.');
				ObjC.bindFunction('SLSSetAppearanceThemeLegacy', ['void', ['bool']]);
				ObjC.bindFunction('SLSGetAppearanceThemeLegacy', ['bool', []]);
				$.SLSSetAppearanceThemeLegacy(requested === 'dark');
				const actual = $.SLSGetAppearanceThemeLegacy() ? 'dark' : 'light';
				if (actual !== requested)
					throw new Error('The system appearance is ' + actual + ' after requesting ' + requested + '.');
				return actual;
			}
			""";

		readonly List<string> _commands = new()
		{
			SetLightTheme,
			SetDarkTheme
		};

		public CommandResponse Execute(string commandName, IDictionary<string, object> parameters)
		{
			if (commandName == SetLightTheme)
			{
				SetAppearance("light");
				return CommandResponse.SuccessEmptyResponse;
			}
			else if (commandName == SetDarkTheme)
			{
				SetAppearance("dark");
				return CommandResponse.SuccessEmptyResponse;
			}

			return CommandResponse.FailedEmptyResponse;
		}

		public bool IsCommandSupported(string commandName)
		{
			return _commands.Contains(commandName, StringComparer.OrdinalIgnoreCase);
		}

		/// <summary>
		/// Sets the macOS system appearance and throws if it could not be applied, so a test fails
		/// with the reason instead of comparing a screenshot taken with the wrong appearance.
		/// </summary>
		internal static void SetAppearance(string appearance)
		{
			var startInfo = new ProcessStartInfo("/usr/bin/osascript")
			{
				RedirectStandardOutput = true,
				RedirectStandardError = true,
				UseShellExecute = false,
				CreateNoWindow = true,
			};
			startInfo.ArgumentList.Add("-l");
			startInfo.ArgumentList.Add("JavaScript");
			startInfo.ArgumentList.Add("-e");
			startInfo.ArgumentList.Add(SetAppearanceScript);
			startInfo.ArgumentList.Add(appearance);

			using var process = Process.Start(startInfo)
				?? throw new InvalidOperationException("Failed to start osascript to change the macOS appearance.");
			var stdout = process.StandardOutput.ReadToEndAsync();
			var stderr = process.StandardError.ReadToEndAsync();

			if (!process.WaitForExit(AppearanceChangeTimeout))
			{
				process.Kill(entireProcessTree: true);
				throw new TimeoutException(
					$"Changing the macOS appearance to {appearance} did not finish within {AppearanceChangeTimeout.TotalSeconds} seconds.");
			}

			process.WaitForExit();
			var error = stderr.GetAwaiter().GetResult().Trim();
			var output = stdout.GetAwaiter().GetResult().Trim();
			if (process.ExitCode != 0)
			{
				throw new InvalidOperationException(
					$"Failed to change the macOS appearance to {appearance} (osascript exit code {process.ExitCode}): {error}");
			}

			if (output != appearance)
			{
				throw new InvalidOperationException(
					$"Changing the macOS appearance to {appearance} reported '{output}'. {error}".Trim());
			}
		}
	}
}
