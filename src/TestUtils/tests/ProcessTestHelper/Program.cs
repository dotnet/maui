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
				if (arguments.Length is not (2 or 3) || !int.TryParse(arguments[1], out var byteCount) || byteCount < 0)
					return 2;
				if (arguments.Length == 3)
					await File.WriteAllTextAsync(arguments[2], Environment.ProcessId.ToString());
				await Task.WhenAll(
					WriteAsync(Console.OpenStandardOutput(), (byte)'O', byteCount),
					WriteAsync(Console.OpenStandardError(), (byte)'E', byteCount));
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
		return OperatingSystem.IsWindows()
			? $"\"{argument.Replace("\"", "\\\"", StringComparison.Ordinal)}\""
			: $"'{argument.Replace("'", "'\"'\"'", StringComparison.Ordinal)}'";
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
