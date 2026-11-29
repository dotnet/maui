using System.Diagnostics;

namespace UITest.Appium
{
	public static class ShellHelper
	{
		public static void ExecuteShellCommand(string command)
		{
			var shell = GetShell();
			RunAndDiscard(shell, GetShellArguments(shell, command));
		}

		public static string ExecuteShellCommandWithOutput(string command)
		{
			var shell = GetShell();
			var output = RunAndCapture(shell, GetShellArguments(shell, command));
			return string.IsNullOrWhiteSpace(output.StandardOutput) ? output.StandardError : output.StandardOutput;
		}

		public static void ExecuteCommand(string fileName, params string[] arguments)
		{
			RunAndDiscard(fileName, arguments);
		}

		public static string ExecuteCommandWithOutput(string fileName, params string[] arguments)
		{
			var output = RunAndCapture(fileName, arguments);
			return string.IsNullOrWhiteSpace(output.StandardOutput) ? output.StandardError : output.StandardOutput;
		}

		static void RunAndDiscard(string fileName, IEnumerable<string> arguments)
		{
			var stdoutClosed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			var stderrClosed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			using var process = new Process { StartInfo = CreateStartInfo(fileName, arguments) };
			process.OutputDataReceived += (_, e) =>
			{
				if (e.Data is null)
					stdoutClosed.TrySetResult();
			};
			process.ErrorDataReceived += (_, e) =>
			{
				if (e.Data is null)
					stderrClosed.TrySetResult();
			};
			process.Start();
			process.BeginOutputReadLine();
			process.BeginErrorReadLine();
			process.WaitForExit();

			if (!Task.WhenAll(stdoutClosed.Task, stderrClosed.Task).Wait(TimeSpan.FromSeconds(10)))
			{
				process.CancelOutputRead();
				process.CancelErrorRead();
			}
		}

		static ProcessTextOutput RunAndCapture(string fileName, IEnumerable<string> arguments)
		{
			return Process.RunAndCaptureTextAsync(CreateStartInfo(fileName, arguments)).GetAwaiter().GetResult();
		}

		static ProcessStartInfo CreateStartInfo(string fileName, IEnumerable<string> arguments)
		{
			var processInfo = new ProcessStartInfo(fileName)
			{
				CreateNoWindow = true,
				RedirectStandardOutput = true,
				RedirectStandardError = true,
				UseShellExecute = false,
			};
			foreach (var argument in arguments)
				processInfo.ArgumentList.Add(argument);

			if (OperatingSystem.IsWindows() || OperatingSystem.IsLinux())
				processInfo.KillOnParentExit = true;

			return processInfo;
		}

		internal static string GetShell()
		{
			if (OperatingSystem.IsWindows())
				return "cmd.exe";
			else
				return "/bin/bash";
		}

		internal static string[] GetShellArguments(string shell, string command)
		{
			if (shell == "cmd.exe")
				return ["/C", command];
			else
				return ["-c", command];
		}
	}
}