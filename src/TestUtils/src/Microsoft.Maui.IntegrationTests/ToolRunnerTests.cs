using System.Diagnostics;
using System.Text.Json;

namespace Microsoft.Maui.IntegrationTests;

[CollectionDefinition(nameof(ConsoleOutputCollection), DisableParallelization = true)]
public class ConsoleOutputCollection
{
}

[Collection(nameof(ConsoleOutputCollection))]
[Trait("Category", "Build")]
public class ToolRunnerTests
{
	readonly ITestOutputHelper _output;

	public ToolRunnerTests(ITestOutputHelper output) => _output = output;

	[Fact]
	public void CapturesOutputAndExitCode()
	{
		var info = CreateShell("echo stdout; echo stderr >&2; exit 7", "echo stdout & echo stderr >&2 & exit /b 7");
		var output = ToolRunner.Run(info, out var exitCode, output: _output);

		Assert.Equal(7, exitCode);
		Assert.Contains("stdout", output, StringComparison.Ordinal);
		Assert.Contains("stderr", output, StringComparison.Ordinal);
	}

	[Fact]
	public void PreservesRawArgumentsOverload()
	{
		var tool = OperatingSystem.IsWindows() ? "cmd.exe" : "/bin/sh";
		var arguments = OperatingSystem.IsWindows()
			? "/c \"echo raw & exit /b 6\""
			: "-c \"echo raw; exit 6\"";
		var output = ToolRunner.Run(tool, arguments, out var exitCode, output: _output);

		Assert.Equal(6, exitCode);
		Assert.Contains("raw", output, StringComparison.Ordinal);
	}

	[Fact]
	public void StructuredArgumentsRoundTripExactly()
	{
		string[] expected =
		[
			"plain",
			"with spaces",
			"\"quoted\"",
			"",
			@"C:\directory\with\backslashes\\",
			"line one\nline two",
			"semicolon;and;more",
			"$HOME and $(echo not-expanded)",
		];

		var output = ToolRunner.Run(GetDotnetHost(), CreateFixtureArguments(ToolRunnerTestFixture.ArgumentsMode, expected),
			out var exitCode, timeoutInSeconds: 30, output: _output);

		Assert.Equal(0, exitCode);
		Assert.Equal(expected, JsonSerializer.Deserialize<string[]>(output.TrimEnd()));
	}

	[Fact]
	public void StructuredArgumentsPreserveWorkingDirectory()
	{
		var directory = Directory.CreateDirectory(
			Path.Combine(AppContext.BaseDirectory, $"maui-toolrunner-{Guid.NewGuid():N}"));
		try
		{
			var output = ToolRunner.Run(GetDotnetHost(),
				CreateFixtureArguments(ToolRunnerTestFixture.WorkingDirectoryMode),
				out var exitCode, workingDirectory: directory.FullName, timeoutInSeconds: 30, output: _output);

			Assert.Equal(0, exitCode);
			Assert.Equal(directory.FullName, output.TrimEnd());
		}
		finally
		{
			directory.Delete(recursive: true);
		}
	}

	[Fact]
	public void StructuredArgumentsPreserveInputAction()
	{
		const string expected = "input with spaces, \"quotes\", and\nnewlines";
		var output = ToolRunner.Run(GetDotnetHost(), CreateFixtureArguments(ToolRunnerTestFixture.InputMode),
			out var exitCode, timeoutInSeconds: 30,
			inputAction: process =>
			{
				process.StandardInput.Write(expected);
				process.StandardInput.Close();
			},
			output: _output);

		Assert.Equal(0, exitCode);
		Assert.Equal(expected, JsonSerializer.Deserialize<string>(output.TrimEnd()));
	}

	[Fact]
	public void CapturesConcurrentLargeOutputStreams()
	{
		var output = ToolRunner.Run(GetDotnetHost(), CreateFixtureArguments(ToolRunnerTestFixture.StreamsMode),
			out var exitCode, timeoutInSeconds: 30, output: _output);

		Assert.Equal(0, exitCode);
		Assert.Equal(ToolRunnerTestFixture.StreamSize, output.Count(character => character == 'o'));
		Assert.Equal(ToolRunnerTestFixture.StreamSize, output.Count(character => character == 'e'));
		Assert.Equal(
			(ToolRunnerTestFixture.StreamSize * 2) + (Environment.NewLine.Length * 2),
			output.Length);
	}

	[Fact]
	public void EnablesKillOnParentExitOnSupportedPlatforms()
	{
		var output = ToolRunner.Run(GetDotnetHost(), CreateFixtureArguments(ToolRunnerTestFixture.ArgumentsMode),
			out var exitCode, timeoutInSeconds: int.MaxValue,
			inputAction: process =>
			{
				if (OperatingSystem.IsWindows() || OperatingSystem.IsLinux())
					Assert.True(process.StartInfo.KillOnParentExit);
			},
			output: _output);

		Assert.Equal(0, exitCode);
		Assert.Equal("[]", output.TrimEnd());
	}

	[Fact]
	public void RejectsNegativeTimeout()
	{
		var inputActionInvoked = false;
		var exception = Assert.Throws<ArgumentOutOfRangeException>(() =>
			ToolRunner.Run(GetDotnetHost(), CreateFixtureArguments(ToolRunnerTestFixture.ArgumentsMode),
				out _, timeoutInSeconds: -1,
				inputAction: _ => inputActionInvoked = true,
				output: _output));

		Assert.Equal("timeoutInSeconds", exception.ParamName);
		Assert.False(inputActionInvoked);
	}

	[Fact]
	public void TerminatesProcessWhenExecutionThrows()
	{
		int processId = 0;
		try
		{
			var exception = Assert.Throws<InvalidOperationException>(() =>
				ToolRunner.Run(GetDotnetHost(), CreateFixtureArguments(ToolRunnerTestFixture.SleepMode),
					out _, timeoutInSeconds: 60,
					inputAction: process =>
					{
						processId = process.Id;
						throw new InvalidOperationException("Test input action failure.");
					},
					output: _output));

			Assert.Equal("Test input action failure.", exception.Message);
			Assert.True(HasExited(processId), "The process survived an exception from inputAction.");
		}
		finally
		{
			TerminateProcess(processId);
		}
	}

	[Theory]
	[InlineData(null)]
	[InlineData(true)]
	[InlineData(false)]
	public void TimeoutHonorsProcessLifetime(bool? killOnTimeout)
	{
		var info = CreateShell("sleep 60", "ping -n 60 127.0.0.1 > nul");
		int processId = 0;
		try
		{
			int exitCode;
			if (killOnTimeout is bool kill)
				ToolRunner.Run(info, out exitCode, timeoutInSeconds: 1,
					inputAction: process => processId = process.Id, output: _output, killOnTimeout: kill);
			else
				ToolRunner.Run(info, out exitCode, timeoutInSeconds: 1,
					inputAction: process => processId = process.Id, output: _output);

			Assert.Equal(-1, exitCode);
			Assert.Equal(killOnTimeout ?? true, HasExited(processId));
		}
		finally
		{
			TerminateProcess(processId);
		}
	}

	[Fact]
	public void TimeoutTerminatesChildProcesses()
	{
		var info = CreateShell("sleep 60 & child=$!; echo $child; wait \"$child\"", "");
		if (OperatingSystem.IsWindows())
		{
			info = new ProcessStartInfo("powershell.exe");
			info.ArgumentList.Add("-NoProfile");
			info.ArgumentList.Add("-NonInteractive");
			info.ArgumentList.Add("-Command");
			info.ArgumentList.Add("$child = Start-Process -FilePath $env:ComSpec -ArgumentList '/c ping -n 60 127.0.0.1 > nul' -NoNewWindow -PassThru; [Console]::WriteLine($child.Id); $child.WaitForExit()");
		}

		int parentId = 0;
		int childId = 0;
		try
		{
			var output = ToolRunner.Run(info, out var exitCode, timeoutInSeconds: 5,
				inputAction: process => parentId = process.Id, output: _output);

			Assert.True(int.TryParse(output.Trim(), out childId), $"Child process ID was not captured: {output}");
			Assert.Equal(-1, exitCode);
			Assert.True(HasExited(parentId), "Parent process survived the timeout.");
			Assert.True(SpinWait.SpinUntil(() => HasExited(childId), TimeSpan.FromSeconds(10)),
				"Child process survived the timeout.");
		}
		finally
		{
			TerminateProcess(parentId);
			TerminateProcess(childId);
		}
	}

	[Fact]
	public void TimeoutReportsDiagnosticsWithoutOutputHelper()
	{
		using var console = new ConsoleCapture();
		var info = CreateShell("sleep 60", "ping -n 60 127.0.0.1 > nul");
		int processId = 0;
		try
		{
			ToolRunner.Run(info, out var exitCode, timeoutInSeconds: 1,
				inputAction: process => processId = process.Id);

			Assert.Equal(-1, exitCode);
			Assert.Contains($"(PID {processId}) timed out after 1 seconds.", console.Text, StringComparison.Ordinal);
		}
		finally
		{
			TerminateProcess(processId);
		}
	}

	[Fact]
	public void BoundsOutputDrainWhenChildRetainsPipes()
	{
		using var console = new ConsoleCapture();
		var info = CreateShell("sleep 60 & echo $!; exit 0", "");
		if (OperatingSystem.IsWindows())
		{
			info = new ProcessStartInfo("powershell.exe");
			info.ArgumentList.Add("-NoProfile");
			info.ArgumentList.Add("-NonInteractive");
			info.ArgumentList.Add("-Command");
			info.ArgumentList.Add("$child = Start-Process -FilePath $env:ComSpec -ArgumentList '/c ping -n 60 127.0.0.1 > nul' -NoNewWindow -PassThru; [Console]::WriteLine($child.Id)");
		}

		int parentId = 0;
		int childId = 0;
		try
		{
			var watch = Stopwatch.StartNew();
			var output = ToolRunner.Run(info, out var exitCode, timeoutInSeconds: 10,
				inputAction: process => parentId = process.Id);
			watch.Stop();

			Assert.True(int.TryParse(output.Trim(), out childId), $"Child process ID was not captured: {output}");
			Assert.Equal(0, exitCode);
			Assert.True(HasExited(parentId), "The parent must exit normally before output draining.");
			Assert.False(HasExited(childId), "The child must still retain the redirected pipes.");
			Assert.InRange(watch.Elapsed, TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(30));
			Assert.Contains($"(PID {parentId}) did not finish within 10 seconds.", console.Text, StringComparison.Ordinal);
		}
		finally
		{
			TerminateProcess(parentId);
			TerminateProcess(childId);
		}
	}

	static void TerminateProcess(int processId)
	{
		if (processId != 0 && !HasExited(processId))
		{
			using var process = Process.GetProcessById(processId);
			process.Kill(entireProcessTree: true);
			Assert.True(process.WaitForExit(10000), "Test process did not terminate.");
		}
	}

	static ProcessStartInfo CreateShell(string unixCommand, string windowsCommand)
	{
		var info = new ProcessStartInfo(OperatingSystem.IsWindows() ? "cmd.exe" : "/bin/sh");
		info.ArgumentList.Add(OperatingSystem.IsWindows() ? "/c" : "-c");
		info.ArgumentList.Add(OperatingSystem.IsWindows() ? windowsCommand : unixCommand);
		return info;
	}

	static string GetDotnetHost() =>
		Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? "dotnet";

	static string[] CreateFixtureArguments(string mode, params string[] arguments)
	{
		var assembly = typeof(ToolRunnerTests).Assembly.Location;
		return
		[
			"exec",
			"--runtimeconfig",
			Path.ChangeExtension(assembly, ".runtimeconfig.json"),
			"--depsfile",
			Path.ChangeExtension(assembly, ".deps.json"),
			assembly,
			ToolRunnerTestFixture.Marker,
			mode,
			.. arguments,
		];
	}

	static bool HasExited(int processId)
	{
		try
		{
			using var process = Process.GetProcessById(processId);
			return process.HasExited;
		}
		catch (ArgumentException)
		{
			return true;
		}
	}

	sealed class ConsoleCapture : IDisposable
	{
		readonly TextWriter _original = Console.Out;
		readonly StringWriter _output = new();

		public ConsoleCapture() => Console.SetOut(_output);

		public string Text => _output.ToString();

		public void Dispose()
		{
			Console.SetOut(_original);
			_output.Dispose();
		}
	}
}
