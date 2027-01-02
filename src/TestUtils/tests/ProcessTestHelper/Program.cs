using System.Diagnostics;
using System.Text.Json;

namespace Microsoft.Maui.ProcessTestHelper;

public static class Program
{
	public static async Task<int> Main(string[] arguments)
	{
		if (arguments.Length == 0)
			return 2;

		switch (arguments[0])
		{
			case "arguments":
				Console.Write(JsonSerializer.Serialize(arguments[1..]));
				return 0;
			case "flood":
				if (arguments.Length is not (2 or 3 or 4) ||
					!int.TryParse(arguments[1], out var byteCount) || byteCount < 0)
					return 2;
				if (arguments.Length >= 3)
					await File.WriteAllTextAsync(arguments[2], Environment.ProcessId.ToString());
				await Task.WhenAll(
					WriteAsync(Console.OpenStandardOutput(), (byte)'O', byteCount),
					WriteAsync(Console.OpenStandardError(), (byte)'E', byteCount));
				if (arguments.Length == 4)
					await File.WriteAllTextAsync(arguments[3], "completed");
				return 0;
			case "inherit":
				if (arguments.Length != 2)
					return 2;
				var childInfo = new ProcessStartInfo(Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? "dotnet")
				{
					UseShellExecute = false,
				};
				childInfo.ArgumentList.Add(typeof(Program).Assembly.Location);
				childInfo.ArgumentList.Add("wait");
				childInfo.ArgumentList.Add("60000");
				using (var child = Process.Start(childInfo) ?? throw new InvalidOperationException("Child process did not start."))
				{
					await File.WriteAllTextAsync(arguments[1], child.Id.ToString());
				}
				return 0;
			case "wait":
				if (arguments.Length != 2 || !int.TryParse(arguments[1], out var delay) || delay < 0)
					return 2;
				await Task.Delay(delay);
				return 0;
			default:
				return 2;
		}
	}

	public static ProcessStartInfo CreateStartInfo(string testAssemblyPath, params string[] arguments)
	{
		var startInfo = new ProcessStartInfo(Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? "dotnet");
		startInfo.ArgumentList.Add("exec");
		startInfo.ArgumentList.Add("--runtimeconfig");
		startInfo.ArgumentList.Add(Path.ChangeExtension(testAssemblyPath, ".runtimeconfig.json"));
		startInfo.ArgumentList.Add("--depsfile");
		startInfo.ArgumentList.Add(Path.ChangeExtension(testAssemblyPath, ".deps.json"));
		startInfo.ArgumentList.Add(typeof(Program).Assembly.Location);
		foreach (var argument in arguments)
			startInfo.ArgumentList.Add(argument);
		return startInfo;
	}

	public static string CreateShellCommand(ProcessStartInfo startInfo)
	{
		return string.Join(" ",
			Enumerable.Repeat(startInfo.FileName, 1).Concat(startInfo.ArgumentList).Select(QuoteShellArgument));
	}

	static string QuoteShellArgument(string argument)
	{
		if (OperatingSystem.IsWindows())
			return argument.Any(char.IsWhiteSpace) ? $"\"{argument}\"" : argument;

		return $"'{argument.Replace("'", "'\"'\"'", StringComparison.Ordinal)}'";
	}

	static async Task WriteAsync(Stream stream, byte value, int byteCount)
	{
		using (stream)
		{
			var buffer = new byte[Math.Min(byteCount, 64 * 1024)];
			Array.Fill(buffer, value);
			while (byteCount > 0)
			{
				var length = Math.Min(byteCount, buffer.Length);
				await stream.WriteAsync(buffer.AsMemory(0, length));
				byteCount -= length;
			}
		}
	}
}
