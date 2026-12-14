using System.Runtime.CompilerServices;
using System.Text.Json;

namespace Microsoft.Maui.IntegrationTests;

static class ToolRunnerTestFixture
{
	internal const string Marker = "--maui-toolrunner-test-fixture";
	internal const string ArgumentsMode = "arguments";
	internal const string InputMode = "input";
	internal const string SleepMode = "sleep";
	internal const string StreamsMode = "streams";
	internal const string WorkingDirectoryMode = "working-directory";
	internal const int StreamSize = 2 * 1024 * 1024;

	[ModuleInitializer]
	internal static void Initialize()
	{
		var commandLine = Environment.GetCommandLineArgs();
		var markerIndex = Array.IndexOf(commandLine, Marker);
		if (markerIndex < 0)
			return;

		var arguments = commandLine[(markerIndex + 1)..];
		switch (arguments.Length > 0 ? arguments[0] : null)
		{
			case ArgumentsMode:
				Console.WriteLine(JsonSerializer.Serialize(arguments[1..]));
				break;
			case InputMode:
				Console.WriteLine(JsonSerializer.Serialize(Console.In.ReadToEnd()));
				break;
			case SleepMode:
				Thread.Sleep(Timeout.Infinite);
				break;
			case StreamsMode:
				WriteStreams();
				break;
			case WorkingDirectoryMode:
				Console.WriteLine(Environment.CurrentDirectory);
				break;
			default:
				throw new InvalidOperationException("A ToolRunner test fixture mode is required.");
		}

		Console.Out.Flush();
		Console.Error.Flush();
		Environment.Exit(0);
	}

	static void WriteStreams()
	{
		using var stdout = Console.OpenStandardOutput();
		using var stderr = Console.OpenStandardError();
		var stdoutBuffer = new byte[64 * 1024];
		var stderrBuffer = new byte[64 * 1024];
		Array.Fill(stdoutBuffer, (byte)'o');
		Array.Fill(stderrBuffer, (byte)'e');
		for (var remaining = StreamSize; remaining > 0; remaining -= stdoutBuffer.Length)
		{
			var length = Math.Min(stdoutBuffer.Length, remaining);
			stdout.Write(stdoutBuffer, 0, length);
			stderr.Write(stderrBuffer, 0, length);
		}
		stdout.WriteByte((byte)'\n');
		stderr.WriteByte((byte)'\n');
	}
}
