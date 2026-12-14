using System.Diagnostics;
using UITest.Appium;
using Xunit;
using ProcessProgram = Microsoft.Maui.ProcessTestHelper.Program;

namespace Microsoft.Maui.TestUtils.UnitTests;

public class ShellHelperTests
{
	[Fact]
	public void CommandRoundTripsStructuredArguments()
	{
		string[] arguments =
		[
			"plain",
			"with spaces",
			"with \"quotes\"",
			"trailing\\",
			"",
			"semi;colon",
			"$literal",
		];
		var startInfo = ProcessProgram.CreateStartInfo(
			typeof(ShellHelperTests).Assembly.Location, ["arguments", .. arguments]);

		var output = ShellHelper.ExecuteCommandWithOutput(startInfo.FileName, [.. startInfo.ArgumentList]);

		Assert.Equal(arguments, System.Text.Json.JsonSerializer.Deserialize<string[]>(output));
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task ShellCommandDrainsConcurrentHighVolumeOutput(bool captureOutput)
	{
		const int byteCount = 1024 * 1024;
		var pidFile = Path.Combine(Path.GetTempPath(), $"maui-shell-helper-{Guid.NewGuid():N}.pid");
		var completionFile = Path.Combine(Path.GetTempPath(), $"maui-shell-helper-{Guid.NewGuid():N}.completed");
		var startInfo = ProcessProgram.CreateStartInfo(
			typeof(ShellHelperTests).Assembly.Location, "flood", byteCount.ToString(), pidFile, completionFile);
		var command = ProcessProgram.CreateShellCommand(startInfo);
		string? output = null;
		var task = captureOutput
			? Task.Run(() => output = ShellHelper.ExecuteShellCommandWithOutput(command))
			: Task.Run(() => ShellHelper.ExecuteShellCommand(command));
		var completed = await Task.WhenAny(task, Task.Delay(TimeSpan.FromSeconds(10))) == task;
		if (!completed)
		{
			if (File.Exists(pidFile) && int.TryParse(await File.ReadAllTextAsync(pidFile), out var processId))
				TerminateProcess(processId);
			await Task.WhenAny(task, Task.Delay(TimeSpan.FromSeconds(10)));
		}

		try
		{
			Assert.True(completed, "ShellHelper did not drain stdout and stderr concurrently.");
			await task;
			Assert.Equal("completed", await File.ReadAllTextAsync(completionFile));
			if (captureOutput)
			{
				Assert.Equal(byteCount, output!.Length);
				Assert.All(output, character => Assert.Equal('O', character));
			}
		}
		finally
		{
			File.Delete(pidFile);
			File.Delete(completionFile);
		}
	}

	[Fact]
	public async Task DiscardReturnsAfterInheritedPipeTimeout()
	{
		var pidFile = Path.Combine(Path.GetTempPath(), $"maui-shell-helper-{Guid.NewGuid():N}.pid");
		var startInfo = ProcessProgram.CreateStartInfo(
			typeof(ShellHelperTests).Assembly.Location, "inherit", pidFile);
		var command = ProcessProgram.CreateShellCommand(startInfo);
		var childId = 0;
		try
		{
			var watch = Stopwatch.StartNew();
			var task = Task.Run(() => ShellHelper.ExecuteShellCommand(command));
			Assert.Same(task, await Task.WhenAny(task, Task.Delay(TimeSpan.FromSeconds(20))));
			watch.Stop();

			Assert.True(int.TryParse(await File.ReadAllTextAsync(pidFile), out childId));
			Assert.False(HasExited(childId), "The child must still retain the redirected pipes.");
			Assert.InRange(watch.Elapsed, TimeSpan.FromSeconds(9), TimeSpan.FromSeconds(20));
		}
		finally
		{
			TerminateProcess(childId);
			File.Delete(pidFile);
		}
	}

	[Fact]
	public void WindowsShellPreservesCommandText()
	{
		Assert.SkipUnless(OperatingSystem.IsWindows(), "Windows shell quoting requires cmd.exe.");

		var output = ShellHelper.ExecuteShellCommandWithOutput("echo \"hello world\"");

		Assert.Equal("\"hello world\"", output.Trim());
	}

	static bool HasExited(int processId)
	{
		try
		{
			using var process = System.Diagnostics.Process.GetProcessById(processId);
			return process.HasExited;
		}
		catch (ArgumentException)
		{
			return true;
		}
	}

	static void TerminateProcess(int processId)
	{
		if (processId == 0 || HasExited(processId))
			return;

		try
		{
			using var process = System.Diagnostics.Process.GetProcessById(processId);
			process.Kill(entireProcessTree: true);
			process.WaitForExit(5000);
		}
		catch (ArgumentException)
		{
		}
	}
}
