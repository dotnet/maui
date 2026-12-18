using System.Text.Json;

namespace UITest.Core;

public static class StartupArguments
{
	public static string QuoteAndroidShell(string value) => "'" + value.Replace("'", "'\\''", StringComparison.Ordinal) + "'";

	public static string ToCommandLine(Dictionary<string, string> arguments) =>
		"--uitest-configuration=" + Uri.EscapeDataString(JsonSerializer.Serialize(arguments));
}
