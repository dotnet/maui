using System.Diagnostics;
using System.Reflection;
using UITest.Appium;
using UITest.Core;
using Xunit;

namespace Microsoft.Maui.TestUtils.UnitTests;

public class AppiumLifecycleProcessTests
{
	[Fact]
	public void CleanZeroExitIsSuccess()
	{
		var result = AppiumProcessRunner.Run(FixtureCommand("success", TimeSpan.FromSeconds(10)));

		Assert.True(result.Succeeded, result.DescribeFailure());
		Assert.Equal(AppiumProcessFailure.None, result.Failure);
		Assert.Equal(0, result.ExitCode);
		Assert.Equal(
			CommandResponseResult.Success,
			AppiumLifecycleActions.ForceClose(TestDevice.Android, "com.example.success", null, _ => result).Result);
	}

	[Fact]
	public void HeavyOutputOnBothStreamsIsDiscardedWithoutDeadlock()
	{
		var result = AppiumProcessRunner.Run(FixtureCommand("heavy-output", TimeSpan.FromSeconds(15)));

		Assert.True(result.Succeeded, result.DescribeFailure());
		Assert.Equal(0, result.ExitCode);
	}

	[Fact]
	public void NonZeroExitIsAFailure()
	{
		var result = AppiumProcessRunner.Run(FixtureCommand("nonzero", TimeSpan.FromSeconds(10)));

		Assert.False(result.Succeeded);
		Assert.True(result.Failure.HasFlag(AppiumProcessFailure.NonZeroExit));
		Assert.Equal(23, result.ExitCode);
	}

	[Fact]
	public void IncompleteDrainIsAFailure()
	{
		var pidFile = NewTemporaryPath();
		int? childPid = null;
		try
		{
			var command = FixtureCommand(
				"orphan",
				TimeSpan.FromSeconds(10),
				TimeSpan.FromSeconds(10),
				TimeSpan.FromSeconds(1),
				pidFile);
			var result = AppiumProcessRunner.Run(command);
			childPid = ReadPid(pidFile);

			Assert.False(result.Succeeded);
			Assert.True(result.Failure.HasFlag(AppiumProcessFailure.DrainTimedOut), result.DescribeFailure());
			Assert.Equal(0, result.ExitCode);
			Assert.Equal(
				CommandResponseResult.Failed,
				AppiumLifecycleActions.ForceClose(TestDevice.Android, "com.example.incomplete-drain", null, _ => result).Result);
		}
		finally
		{
			if (childPid is int pid)
				StopProcess(pid);
			File.Delete(pidFile);
		}
	}

	[Theory]
	[InlineData(TestDevice.iOS)]
	[InlineData(TestDevice.Android)]
	public void InvalidSimulatorOrAdbCommandFailsClosed(TestDevice testDevice)
	{
		AppiumProcessCommand? actualCommand = null;
		AppiumProcessResult? processResult = null;
		var response = AppiumLifecycleActions.ForceClose(
			testDevice,
			"com.example.invalid app",
			"invalid simulator id",
			command =>
			{
				actualCommand = command;
				processResult = AppiumProcessRunner.Run(FixtureCommand("nonzero", TimeSpan.FromSeconds(10)));
				return processResult.Value;
			});

		Assert.Equal(CommandResponseResult.Failed, response.Result);
		Assert.NotNull(actualCommand);
		Assert.True(processResult!.Value.Failure.HasFlag(AppiumProcessFailure.NonZeroExit));
		Assert.Equal(testDevice == TestDevice.iOS ? "xcrun" : "adb", actualCommand.FileName);
	}

	[Fact]
	public void TimeoutFailsClosedAndRemovesTheWholeProcessTree()
	{
		var pidFile = NewTemporaryPath();
		int? childPid = null;
		AppiumProcessResult? processResult = null;
		try
		{
			var response = AppiumLifecycleActions.ForceClose(
				TestDevice.Android,
				"com.example.timeout",
				null,
				command =>
				{
					Assert.Equal("adb", command.FileName);
					processResult = AppiumProcessRunner.Run(FixtureCommand(
						"timeout",
						TimeSpan.FromSeconds(2),
						TimeSpan.FromSeconds(10),
						TimeSpan.FromSeconds(10),
						pidFile));
					return processResult.Value;
				});
			childPid = ReadPid(pidFile);

			Assert.Equal(CommandResponseResult.Failed, response.Result);
			Assert.True(processResult!.Value.Failure.HasFlag(AppiumProcessFailure.TimedOut));
			Assert.False(processResult.Value.Failure.HasFlag(AppiumProcessFailure.TerminationTimedOut));
			AssertProcessStops(childPid.Value, TimeSpan.FromSeconds(10));
		}
		finally
		{
			if (childPid is int pid)
				StopProcess(pid);
			File.Delete(pidFile);
		}
	}

	[Theory]
	[InlineData(TestDevice.iOS, "xcrun")]
	[InlineData(TestDevice.Android, "adb")]
	[InlineData(TestDevice.Mac, "pkill")]
	[InlineData(TestDevice.Windows, "taskkill")]
	public void ForceCloseTransportsEveryArgumentExactly(TestDevice testDevice, string expectedFileName)
	{
		const string appId = "com.example.app id;not-a-shell-command";
		const string udid = "simulator id with spaces";
		AppiumProcessCommand? actualCommand = null;

		var response = AppiumLifecycleActions.ForceClose(testDevice, appId, udid, command =>
		{
			actualCommand = command;
			return new AppiumProcessResult(AppiumProcessFailure.None, 0);
		});

		Assert.Equal(CommandResponseResult.Success, response.Result);
		Assert.NotNull(actualCommand);
		Assert.Equal(expectedFileName, actualCommand.FileName);
		Assert.Equal(ExpectedArguments(testDevice, appId, udid), actualCommand.Arguments);
	}

	[Fact]
	public void ProcessStartInfoUsesArgumentListAndSupportedParentExitCleanup()
	{
		string[] arguments = ["first", "two words", "\"quoted\"", "shell;is-data"];
		var command = new AppiumProcessCommand(
			Environment.ProcessPath!,
			arguments,
			TimeSpan.FromSeconds(10),
			"argument transport");

		var startInfo = AppiumProcessRunner.CreateStartInfo(command);

		Assert.Equal(arguments, startInfo.ArgumentList);
		Assert.Empty(startInfo.Arguments);
		if (OperatingSystem.IsWindows() || OperatingSystem.IsLinux())
			Assert.True(startInfo.KillOnParentExit);
	}

	static string[] ExpectedArguments(TestDevice testDevice, string appId, string udid)
	{
		return testDevice switch
		{
			TestDevice.iOS => ["simctl", "terminate", udid, appId],
			TestDevice.Android => ["shell", "am", "force-stop", appId],
			TestDevice.Mac => ["-9", "-f", appId],
			TestDevice.Windows => ["/F", "/IM", $"{appId}.exe"],
			_ => throw new ArgumentOutOfRangeException(nameof(testDevice)),
		};
	}

	static AppiumProcessCommand FixtureCommand(
		string mode,
		TimeSpan timeout,
		TimeSpan? terminationTimeout = null,
		TimeSpan? drainTimeout = null,
		params string[] arguments)
	{
		var fixtureArguments = new List<string>
		{
			Assembly.GetExecutingAssembly().Location,
			AppiumLifecycleProcessFixture.Argument,
			mode,
		};
		fixtureArguments.AddRange(arguments);

		return new AppiumProcessCommand(
			Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? "dotnet",
			fixtureArguments.ToArray(),
			timeout,
			$"Appium lifecycle fixture ({mode})",
			terminationTimeout,
			drainTimeout);
	}

	static string NewTemporaryPath()
	{
		return Path.Combine(Path.GetTempPath(), $"maui-appium-process-{Guid.NewGuid():N}.pid");
	}

	static int ReadPid(string pidFile)
	{
		Assert.True(File.Exists(pidFile), $"Fixture did not record a process id in {pidFile}");
		return int.Parse(File.ReadAllText(pidFile));
	}

	static void AssertProcessStops(int processId, TimeSpan timeout)
	{
		var stopwatch = Stopwatch.StartNew();
		while (stopwatch.Elapsed < timeout)
		{
			try
			{
				using var process = Process.GetProcessById(processId);
				if (process.HasExited)
					return;
			}
			catch (ArgumentException)
			{
				return;
			}
			Thread.Sleep(50);
		}

		Assert.Fail($"Descendant process {processId} was still running after {timeout}.");
	}

	static void StopProcess(int processId)
	{
		try
		{
			using var process = Process.GetProcessById(processId);
			if (!process.HasExited)
			{
				process.Kill(entireProcessTree: true);
				process.WaitForExit(10_000);
			}
		}
		catch (ArgumentException)
		{
		}
		catch (InvalidOperationException)
		{
		}
	}
}
