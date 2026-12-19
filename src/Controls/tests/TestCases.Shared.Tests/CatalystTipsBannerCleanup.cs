#if MACUITEST
using System.Diagnostics;
using NUnit.Framework;

namespace Microsoft.Maui.TestCases.Tests
{
	/// <summary>
	/// Removes a Notification Center banner (such as the screenshot Tips alert) before a Catalyst snapshot.
	/// </summary>
	/// <remarks>
	/// Runs only when CI setup could not stop Notification Center and set MAUI_DISMISS_CATALYST_TIPS_ALERT.
	/// It never uses Appium: Mac2 sessions share one WebDriverAgent, so a second session can break the HostApp session.
	/// Notification Center owns no on-screen windows unless it is presenting a banner, so any visible window
	/// it owns is treated as a banner and removed by terminating the process; launchd relaunches it.
	/// </remarks>
	static class CatalystTipsBannerCleanup
	{
		const string ProcessName = "NotificationCenter";
		const int MaxTerminations = 3;
		static readonly TimeSpan ProbeTimeout = TimeSpan.FromSeconds(2);
		static readonly TimeSpan VerifyTimeout = TimeSpan.FromSeconds(3);

		// Same probe as eng/scripts/disable-notification-center.sh. Window bounds and owner PIDs
		// do not require Screen Recording permission.
		const string WindowProbe = @"ObjC.import(""CoreGraphics"");
function run(argv) {
  var pids = argv.map(function (p) { return parseInt(p, 10); });
  var list = ObjC.deepUnwrap(ObjC.castRefToObject($.CGWindowListCopyWindowInfo($.kCGWindowListOptionOnScreenOnly, 0))) || [];
  return String(list.filter(function (w) {
    var b = w.kCGWindowBounds || {};
    return pids.indexOf(w.kCGWindowOwnerPID) >= 0 && (b.Width || 0) > 1 && (b.Height || 0) > 1;
  }).length);
}";

		static readonly object s_lock = new();
		static bool s_stopped;
		static bool s_reportedActive;
		static int s_terminations;

		public static bool Enabled =>
			Environment.GetEnvironmentVariable("MAUI_DISMISS_CATALYST_TIPS_ALERT") == "true";

		public static void DismissVisibleBanner(string testName)
		{
			if (!Enabled)
				return;

			lock (s_lock)
			{
				if (s_stopped)
					return;

				var timer = Stopwatch.StartNew();
				var pids = GetNotificationCenterPids();
				if (pids is null)
				{
					Stop("could not list Notification Center processes; cleanup disabled for this run.");
					return;
				}

				if (pids.Length == 0)
					return;

				var windows = CountVisibleWindows(pids, out var error);
				if (windows is null)
				{
					// Do not fall back to Appium or Accessibility.
					Stop($"CoreGraphics window probe unavailable ({error}); cleanup disabled for this run.");
					return;
				}

				if (!s_reportedActive)
				{
					s_reportedActive = true;
					Log($"window probe active (Notification Center PIDs {string.Join(",", pids)}, {windows} visible windows, {timer.ElapsedMilliseconds} ms).");
				}

				if (windows == 0)
					return;

				if (s_terminations >= MaxTerminations)
				{
					Stop($"{windows} Notification Center window(s) visible before '{testName}' but the limit of {MaxTerminations} terminations was reached; cleanup disabled for this run.");
					return;
				}

				s_terminations++;
				foreach (var pid in pids)
					RunTool("/bin/kill", pid, out _);

				var verify = Stopwatch.StartNew();
				int? remaining = null;
				while (verify.Elapsed < VerifyTimeout)
				{
					Thread.Sleep(200);
					var current = GetNotificationCenterPids();
					if (current is null)
						break;
					remaining = current.Length == 0 ? 0 : CountVisibleWindows(current, out _);
					if (remaining == 0)
						break;
				}

				var outcome = remaining == 0
					? "verified no Notification Center windows remain"
					: $"NOT verified ({(remaining is null ? "probe failed" : $"{remaining} window(s) still visible")} after {VerifyTimeout.TotalSeconds:0} s)";
				Log($"{windows} Notification Center window(s) visible before '{testName}'; terminated PIDs {string.Join(",", pids)}; {outcome} " +
					$"(termination {s_terminations}/{MaxTerminations}, {timer.ElapsedMilliseconds} ms).");
			}
		}

		// VALIDATION ONLY (throwaway commit): posts a real Notification Center banner.
		public static void InjectBannerForValidation()
		{
			if (!Enabled)
			{
				Log("validation injection skipped: cleanup not enabled by runner setup.");
				return;
			}

			var exit = RunTool("/usr/bin/osascript",
				new[] { "-e", "display notification \"Validation banner for Issue22719\" with title \"Learn how to take a screenshot\"" },
				out _, out var error);
			Thread.Sleep(1500);
			var pids = GetNotificationCenterPids() ?? Array.Empty<string>();
			var windows = pids.Length == 0 ? 0 : CountVisibleWindows(pids, out _);
			Log($"validation injection: display notification exit {exit?.ToString() ?? "timeout"} {error.Trim()}; Notification Center PIDs {string.Join(",", pids)}; visible windows after 1.5 s: {windows?.ToString() ?? "probe failed"}.");
		}

		static void Stop(string message)
		{
			s_stopped = true;
			Log(message);
		}

		static string[]? GetNotificationCenterPids()
		{
			// pgrep exits 1 when nothing matches.
			if (RunTool("/usr/bin/pgrep", $"-x {ProcessName}", out var output) is not (0 or 1))
				return null;

			return output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
				.Where(p => p.All(char.IsDigit))
				.ToArray();
		}

		static int? CountVisibleWindows(string[] pids, out string error)
		{
			var arguments = new List<string> { "-l", "JavaScript", "-e", WindowProbe };
			arguments.AddRange(pids);
			var exitCode = RunTool("/usr/bin/osascript", arguments, out var output, out error);
			if (exitCode == 0 && int.TryParse(output.Trim(), out var count))
				return count;

			error = exitCode is null ? $"timed out after {ProbeTimeout.TotalSeconds:0} s" : $"exit {exitCode}: {error.Trim()}";
			return null;
		}

		static int? RunTool(string fileName, string arguments, out string output) =>
			RunTool(fileName, arguments.Split(' ', StringSplitOptions.RemoveEmptyEntries), out output, out _);

		static int? RunTool(string fileName, IEnumerable<string> arguments, out string output, out string error)
		{
			output = error = string.Empty;
			var startInfo = new ProcessStartInfo(fileName)
			{
				RedirectStandardOutput = true,
				RedirectStandardError = true,
				UseShellExecute = false,
			};
			foreach (var argument in arguments)
				startInfo.ArgumentList.Add(argument);

			try
			{
				using var process = Process.Start(startInfo);
				if (process is null)
					return null;

				var stdout = process.StandardOutput.ReadToEndAsync();
				var stderr = process.StandardError.ReadToEndAsync();
				if (!process.WaitForExit(ProbeTimeout))
				{
					process.Kill(entireProcessTree: true);
					return null;
				}

				output = stdout.GetAwaiter().GetResult();
				error = stderr.GetAwaiter().GetResult();
				return process.ExitCode;
			}
			catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
			{
				error = ex.Message;
				return null;
			}
		}

		static void Log(string message)
		{
			message = $"Catalyst Tips cleanup: {message}";
			TestContext.Progress.WriteLine(message);
			// MTP can capture test output without writing it to the job log; eng/devices/catalyst.cake echoes this file.
			if (Environment.GetEnvironmentVariable("MAUI_CATALYST_TIPS_CLEANUP_LOG") is { Length: > 0 } logPath)
			{
				try
				{
					File.AppendAllText(logPath, $"{DateTime.UtcNow:O} {message}{Environment.NewLine}");
				}
				catch (IOException)
				{
				}
			}
		}
	}
}
#endif
