using System.Diagnostics;

namespace UITest.Appium
{
	[Flags]
	internal enum AppiumProcessFailure
	{
		None = 0,
		StartFailed = 1 << 0,
		TimedOut = 1 << 1,
		KillFailed = 1 << 2,
		TerminationTimedOut = 1 << 3,
		DrainTimedOut = 1 << 4,
		DrainFailed = 1 << 5,
		NonZeroExit = 1 << 6,
		Unexpected = 1 << 7,
	}

	internal readonly record struct AppiumProcessResult(
		AppiumProcessFailure Failure,
		int? ExitCode = null,
		string? ExceptionType = null)
	{
		internal bool Succeeded => Failure == AppiumProcessFailure.None && ExitCode == 0;

		internal string DescribeFailure()
		{
			var failures = new List<string>();
			if (Failure.HasFlag(AppiumProcessFailure.StartFailed))
				failures.Add("could not start");
			if (Failure.HasFlag(AppiumProcessFailure.TimedOut))
				failures.Add("timed out");
			if (Failure.HasFlag(AppiumProcessFailure.KillFailed))
				failures.Add("could not kill the process tree");
			if (Failure.HasFlag(AppiumProcessFailure.TerminationTimedOut))
				failures.Add("did not terminate");
			if (Failure.HasFlag(AppiumProcessFailure.DrainTimedOut))
				failures.Add("output drain timed out");
			if (Failure.HasFlag(AppiumProcessFailure.DrainFailed))
				failures.Add("output drain failed");
			if (Failure.HasFlag(AppiumProcessFailure.NonZeroExit))
				failures.Add($"exited with code {ExitCode}");
			if (Failure.HasFlag(AppiumProcessFailure.Unexpected))
				failures.Add("unexpected process failure");
			if (ExceptionType is not null)
				failures.Add(ExceptionType);

			return failures.Count == 0 ? "unknown failure" : string.Join("; ", failures);
		}
	}

	internal sealed class AppiumProcessCommand
	{
		internal AppiumProcessCommand(
			string fileName,
			string[] arguments,
			TimeSpan timeout,
			string description,
			TimeSpan? terminationTimeout = null,
			TimeSpan? drainTimeout = null)
		{
			ArgumentException.ThrowIfNullOrWhiteSpace(fileName);
			ArgumentNullException.ThrowIfNull(arguments);
			ArgumentException.ThrowIfNullOrWhiteSpace(description);
			ValidateTimeout(timeout, nameof(timeout));

			FileName = fileName;
			Arguments = [.. arguments];
			Timeout = timeout;
			Description = description;
			TerminationTimeout = terminationTimeout ?? TimeSpan.FromSeconds(10);
			DrainTimeout = drainTimeout ?? TimeSpan.FromSeconds(10);
			ValidateTimeout(TerminationTimeout, nameof(terminationTimeout));
			ValidateTimeout(DrainTimeout, nameof(drainTimeout));
		}

		internal string FileName { get; }
		internal string[] Arguments { get; }
		internal TimeSpan Timeout { get; }
		internal string Description { get; }
		internal TimeSpan TerminationTimeout { get; }
		internal TimeSpan DrainTimeout { get; }

		static void ValidateTimeout(TimeSpan timeout, string parameterName)
		{
			if (timeout <= TimeSpan.Zero || timeout.TotalMilliseconds > int.MaxValue)
				throw new ArgumentOutOfRangeException(parameterName);
		}
	}

	internal static class AppiumProcessRunner
	{
		internal static ProcessStartInfo CreateStartInfo(AppiumProcessCommand command)
		{
			var startInfo = new ProcessStartInfo(command.FileName)
			{
				CreateNoWindow = true,
				RedirectStandardOutput = true,
				RedirectStandardError = true,
				UseShellExecute = false,
			};
			foreach (var argument in command.Arguments)
				startInfo.ArgumentList.Add(argument);

			if (OperatingSystem.IsWindows() || OperatingSystem.IsLinux())
				startInfo.KillOnParentExit = true;

			return startInfo;
		}

		internal static AppiumProcessResult Run(AppiumProcessCommand command)
		{
			ArgumentNullException.ThrowIfNull(command);
			Process? process;
			try
			{
				process = Process.Start(CreateStartInfo(command));
			}
			catch (Exception ex)
			{
				return new AppiumProcessResult(
					AppiumProcessFailure.StartFailed,
					ExceptionType: ex.GetType().Name);
			}

			if (process is null)
				return new AppiumProcessResult(AppiumProcessFailure.StartFailed);

			using (process)
			{
				using var drainCancellation = new CancellationTokenSource();
				Task? drains = null;
				try
				{
					var stdout = process.StandardOutput.BaseStream.CopyToAsync(Stream.Null, drainCancellation.Token);
					var stderr = process.StandardError.BaseStream.CopyToAsync(Stream.Null, drainCancellation.Token);
					drains = Task.WhenAll(stdout, stderr);
					var failure = AppiumProcessFailure.None;
					string? exceptionType = null;
					var exited = process.WaitForExit(GetMilliseconds(command.Timeout));

					if (!exited)
					{
						failure |= AppiumProcessFailure.TimedOut;
						KillProcessTree(process, command.TerminationTimeout, ref failure, ref exceptionType);
						exited = process.WaitForExit(0);
					}

					int? exitCode = exited ? process.ExitCode : null;
					if (!failure.HasFlag(AppiumProcessFailure.TimedOut) && exitCode != 0)
						failure |= AppiumProcessFailure.NonZeroExit;

					try
					{
						if (!drains.Wait(command.DrainTimeout))
						{
							failure |= AppiumProcessFailure.DrainTimedOut;
							CancelDrain(drains, drainCancellation);
						}
					}
					catch (AggregateException ex)
					{
						failure |= AppiumProcessFailure.DrainFailed;
						exceptionType ??= ex.Flatten().InnerExceptions.FirstOrDefault()?.GetType().Name;
					}

					return new AppiumProcessResult(failure, exitCode, exceptionType);
				}
				catch (Exception ex)
				{
					CancelDrain(drains, drainCancellation);
					var failure = AppiumProcessFailure.Unexpected;
					string? exceptionType = ex.GetType().Name;
					KillProcessTree(process, command.TerminationTimeout, ref failure, ref exceptionType);
					return new AppiumProcessResult(failure, null, exceptionType);
				}
			}
		}

		static int GetMilliseconds(TimeSpan timeout)
		{
			return checked((int)Math.Ceiling(timeout.TotalMilliseconds));
		}

		static void CancelDrain(Task? drains, CancellationTokenSource cancellation)
		{
			cancellation.Cancel();
			if (drains is not null)
			{
				_ = drains.ContinueWith(
					static task => _ = task.Exception,
					CancellationToken.None,
					TaskContinuationOptions.ExecuteSynchronously | TaskContinuationOptions.OnlyOnFaulted,
					TaskScheduler.Default);
			}
		}

		static void KillProcessTree(Process process, TimeSpan terminationTimeout,
			ref AppiumProcessFailure failure, ref string? exceptionType)
		{
			try
			{
				process.Kill(entireProcessTree: true);
			}
			catch (InvalidOperationException ex)
			{
				if (!HasExited(process))
				{
					failure |= AppiumProcessFailure.KillFailed;
					exceptionType ??= ex.GetType().Name;
				}
			}
			catch (Exception ex)
			{
				failure |= AppiumProcessFailure.KillFailed;
				exceptionType ??= ex.GetType().Name;
			}

			try
			{
				if (!process.WaitForExit(GetMilliseconds(terminationTimeout)))
					failure |= AppiumProcessFailure.TerminationTimedOut;
			}
			catch (Exception ex)
			{
				failure |= AppiumProcessFailure.TerminationTimedOut;
				exceptionType ??= ex.GetType().Name;
			}
		}

		static bool HasExited(Process process)
		{
			try
			{
				return process.HasExited;
			}
			catch (InvalidOperationException)
			{
				return false;
			}
		}
	}
}
