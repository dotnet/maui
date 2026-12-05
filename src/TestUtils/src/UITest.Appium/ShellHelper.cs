using System.Diagnostics;

namespace UITest.Appium
{
	public static class ShellHelper
	{
		static readonly TimeSpan OutputDrainTimeout = TimeSpan.FromSeconds(10);

		public static void ExecuteShellCommand(string command)
		{
			RunAndDiscard(CreateShellStartInfo(command));
		}

		public static string ExecuteShellCommandWithOutput(string command)
		{
			var output = RunAndCapture(CreateShellStartInfo(command));
			return string.IsNullOrWhiteSpace(output.StandardOutput) ? output.StandardError : output.StandardOutput;
		}

		public static void ExecuteCommand(string fileName, params string[] arguments)
		{
			RunAndDiscard(CreateStartInfo(fileName, arguments));
		}

		public static string ExecuteCommandWithOutput(string fileName, params string[] arguments)
		{
			var output = RunAndCapture(CreateStartInfo(fileName, arguments));
			return string.IsNullOrWhiteSpace(output.StandardOutput) ? output.StandardError : output.StandardOutput;
		}

		static void RunAndDiscard(ProcessStartInfo startInfo)
		{
			using var process = new Process { StartInfo = startInfo };
			using var drainCancellation = new CancellationTokenSource();
			process.Start();
			var stdout = process.StandardOutput.BaseStream.CopyToAsync(Stream.Null, drainCancellation.Token);
			var stderr = process.StandardError.BaseStream.CopyToAsync(Stream.Null, drainCancellation.Token);

			process.WaitForExit(int.MaxValue);
			var drains = Task.WhenAll(stdout, stderr);
			try
			{
				drains.WaitAsync(OutputDrainTimeout).GetAwaiter().GetResult();
			}
			catch (TimeoutException)
			{
				drainCancellation.Cancel();
				_ = drains.ContinueWith(static task => _ = task.Exception, CancellationToken.None,
					TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
					TaskScheduler.Default);
			}
		}

		static ProcessTextOutput RunAndCapture(ProcessStartInfo startInfo)
		{
			return Process.RunAndCaptureTextAsync(startInfo).GetAwaiter().GetResult();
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

		static ProcessStartInfo CreateShellStartInfo(string command)
		{
			var shell = GetShell();
			var processInfo = CreateStartInfo(shell, Array.Empty<string>());
			if (shell == "cmd.exe")
				processInfo.Arguments = $"/C {command}";
			else
			{
				processInfo.ArgumentList.Add("-c");
				processInfo.ArgumentList.Add(command);
			}

			return processInfo;
		}

		internal static string GetShell()
		{
			if (OperatingSystem.IsWindows())
				return "cmd.exe";
			else
				return "/bin/bash";
		}
	}
}