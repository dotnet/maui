using System.Diagnostics;
using System.Text;
using Xunit;

namespace Microsoft.Maui.IntegrationTests
{
	public static class ToolRunner
	{
		public static string Run(string tool, string args, out int exitCode,
			string workingDirectory = "",
			int timeoutInSeconds = 600,
			ITestOutputHelper? output = null,
			bool killOnTimeout = true)
		{
			var info = new ProcessStartInfo(tool, args);
			SetWorkingDirectory(info, workingDirectory);

			return Run(info, out exitCode, timeoutInSeconds, output: output, killOnTimeout: killOnTimeout);
		}

		public static string Run(string tool, IEnumerable<string> arguments, out int exitCode,
			string workingDirectory = "",
			int timeoutInSeconds = 600,
			Action<Process>? inputAction = null,
			ITestOutputHelper? output = null,
			bool killOnTimeout = true)
		{
			ArgumentNullException.ThrowIfNull(arguments);

			var info = new ProcessStartInfo(tool);
			foreach (var argument in arguments)
			{
				ArgumentNullException.ThrowIfNull(argument);
				info.ArgumentList.Add(argument);
			}
			SetWorkingDirectory(info, workingDirectory);

			return Run(info, out exitCode, timeoutInSeconds, inputAction, output, killOnTimeout);
		}

		public static string Run(ProcessStartInfo info, out int exitCode,
			int timeoutInSeconds = 600, Action<Process>? inputAction = null, ITestOutputHelper? output = null,
			bool killOnTimeout = true)
		{
			ArgumentNullException.ThrowIfNull(info);
			ArgumentOutOfRangeException.ThrowIfNegative(timeoutInSeconds);

			var timeout = TimeSpan.FromSeconds(timeoutInSeconds);
			var procOutput = new StringBuilder();
			var stdoutClosed = new TaskCompletionSource();
			var stderrClosed = new TaskCompletionSource();
			using (var p = new Process())
			{
				p.StartInfo = info;
				var arguments = p.StartInfo.ArgumentList.Count > 0
					? string.Join(" ", p.StartInfo.ArgumentList)
					: p.StartInfo.Arguments;
				output?.WriteLine($"[ToolRunner] Running: {p.StartInfo.FileName} {arguments}");
				p.StartInfo.CreateNoWindow = true;
				p.StartInfo.UseShellExecute = false;
				if (OperatingSystem.IsWindows() || OperatingSystem.IsLinux())
					p.StartInfo.KillOnParentExit = true;
				p.StartInfo.RedirectStandardOutput = true;
				p.StartInfo.RedirectStandardError = true;
				if (inputAction != null)
				{
					p.StartInfo.RedirectStandardInput = true;
				}
				p.OutputDataReceived += (sender, o) =>
				{
					if (o.Data is null)
						stdoutClosed.TrySetResult();
					else if (o.Data.Length > 0)
					{
						lock (procOutput)
							procOutput.AppendLine(o.Data);
					}
				};
				p.ErrorDataReceived += (sender, e) =>
				{
					if (e.Data is null)
						stderrClosed.TrySetResult();
					else if (e.Data.Length > 0)
					{
						lock (procOutput)
							procOutput.AppendLine(e.Data);
					}
				};

				var started = false;
				try
				{
					p.Start();
					started = true;
					p.BeginOutputReadLine();
					p.BeginErrorReadLine();

					inputAction?.Invoke(p);

					bool exited = WaitForExit(p, timeout);
					if (exited)
					{
						exitCode = p.ExitCode;
						output?.WriteLine($"[ToolRunner] Process '{Path.GetFileName(p.StartInfo.FileName)}' exited with code: {exitCode}");
					}
					else
					{
						exitCode = -1;
						WriteLine($"[ToolRunner] Process '{Path.GetFileName(p.StartInfo.FileName)}' (PID {p.Id}) timed out after {timeoutInSeconds} seconds.", output);
						if (killOnTimeout)
						{
							TerminateAndWait(p);
							exited = true;
						}
					}

					// Descendants may retain redirected pipes after the parent exits.
					if (exited && !Task.WhenAll(stdoutClosed.Task, stderrClosed.Task).Wait(TimeSpan.FromSeconds(10)))
					{
						WriteLine($"[ToolRunner] Output capture for process '{p.StartInfo.FileName}' (PID {p.Id}) did not finish within 10 seconds.", output);
					}

					lock (procOutput)
						return procOutput.ToString();
				}
				catch
				{
					if (started)
					{
						TerminateAndWait(p);
						Task.WhenAll(stdoutClosed.Task, stderrClosed.Task).Wait(TimeSpan.FromSeconds(10));
					}
					throw;
				}
			}
		}

		static void SetWorkingDirectory(ProcessStartInfo info, string workingDirectory)
		{
			if (Directory.Exists(workingDirectory))
				info.WorkingDirectory = workingDirectory;
		}

		static void TerminateAndWait(Process process)
		{
			try
			{
				if (!process.HasExited)
					process.Kill(entireProcessTree: true);
			}
			catch (InvalidOperationException) when (process.HasExited)
			{
				// The process exited between the lifetime check and termination.
			}

			if (!WaitForExit(process, TimeSpan.FromSeconds(10)))
				throw new TimeoutException($"Process '{process.StartInfo.FileName}' (PID {process.Id}) did not exit after termination.");
		}

		static bool WaitForExit(Process process, TimeSpan timeout)
		{
			var maximumWait = TimeSpan.FromMilliseconds(int.MaxValue);
			while (timeout > maximumWait)
			{
				if (process.WaitForExit(int.MaxValue))
					return true;
				timeout -= maximumWait;
			}

			return process.WaitForExit((int)Math.Ceiling(timeout.TotalMilliseconds));
		}

		static void WriteLine(string message, ITestOutputHelper? output)
		{
			if (output is null)
				Console.WriteLine(message);
			else
				output.WriteLine(message);
		}
	}
}
