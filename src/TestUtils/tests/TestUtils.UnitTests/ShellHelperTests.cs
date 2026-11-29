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
		var startInfo = ProcessProgram.CreateStartInfo(
			typeof(ShellHelperTests).Assembly.Location, "flood", byteCount.ToString(), pidFile);
		var command = ProcessProgram.CreateShellCommand(startInfo);
		var task = captureOutput
			? Task.Run((Func<string?>)(() => ShellHelper.ExecuteShellCommandWithOutput(command)))
			: Task.Run((Func<string?>)(() =>
			{
				ShellHelper.ExecuteShellCommand(command);
				return null;
			}));
		var completed = await Task.WhenAny(task, Task.Delay(TimeSpan.FromSeconds(5))) == task;
		if (!completed)
		{
			if (File.Exists(pidFile) && int.TryParse(await File.ReadAllTextAsync(pidFile), out var processId))
				TerminateProcess(processId);
			await Task.WhenAny(task, Task.Delay(TimeSpan.FromSeconds(5)));
		}

		try
		{
			Assert.True(completed, "ShellHelper did not drain stdout and stderr concurrently.");
			var output = await task;
			if (captureOutput)
			{
				Assert.Equal(byteCount, output!.Length);
				Assert.All(output, character => Assert.Equal('O', character));
			}
			else
			{
				Assert.Null(output);
			}
		}
		finally
		{
			File.Delete(pidFile);
		}
	}

	static void TerminateProcess(int processId)
	{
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
