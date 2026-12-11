using System.Diagnostics;
using System.Reflection;

namespace Microsoft.Maui.TestUtils.UnitTests;

static class AppiumLifecycleProcessFixture
{
	internal const string Argument = "--appium-lifecycle-process-fixture";
	const int HeavyOutputLength = 2 * 1024 * 1024;

	internal static bool TryRun(string[] arguments, out int exitCode)
	{
		exitCode = 0;
		if (arguments.Length < 2 || arguments[0] != Argument)
			return false;

		exitCode = arguments[1] switch
		{
			"heavy-output" => WriteHeavyOutputAsync().GetAwaiter().GetResult(),
			"success" => 0,
			"nonzero" => 23,
			"sleep" => SleepForever(),
			"timeout" => StartChildAndBlock(arguments),
			"orphan" => StartChildAndExit(arguments),
			_ => throw new ArgumentException($"Unknown fixture mode '{arguments[1]}'."),
		};
		return true;
	}

	static async Task<int> WriteHeavyOutputAsync()
	{
		await Task.WhenAll(
			WriteBytesAsync(Console.OpenStandardOutput(), (byte)'o'),
			WriteBytesAsync(Console.OpenStandardError(), (byte)'e'));
		return 0;
	}

	static async Task WriteBytesAsync(Stream stream, byte value)
	{
		var buffer = Enumerable.Repeat(value, 8192).ToArray();
		for (var remaining = HeavyOutputLength; remaining > 0; remaining -= buffer.Length)
			await stream.WriteAsync(buffer.AsMemory(0, Math.Min(buffer.Length, remaining)));
		await stream.FlushAsync();
	}

	static int SleepForever()
	{
		Thread.Sleep(Timeout.Infinite);
		return 0;
	}

	static int StartChildAndBlock(string[] arguments)
	{
		StartChildAndRecordPid(arguments[2]);
		return SleepForever();
	}

	static int StartChildAndExit(string[] arguments)
	{
		StartChildAndRecordPid(arguments[2]);
		return 0;
	}

	static void StartChildAndRecordPid(string pidFile)
	{
		var startInfo = new ProcessStartInfo(
			Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? "dotnet")
		{
			UseShellExecute = false,
		};
		startInfo.ArgumentList.Add(Assembly.GetExecutingAssembly().Location);
		startInfo.ArgumentList.Add(Argument);
		startInfo.ArgumentList.Add("sleep");
		var child = Process.Start(startInfo) ?? throw new InvalidOperationException("Could not start fixture child.");
		File.WriteAllText(pidFile, child.Id.ToString());
		Console.Out.WriteLine(child.Id);
		Console.Out.Flush();
	}
}
