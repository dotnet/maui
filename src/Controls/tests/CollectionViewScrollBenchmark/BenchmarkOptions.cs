using System.Globalization;

namespace Maui.Controls.CollectionViewScrollBenchmark;

/// <summary>
/// Run settings, parsed from "key=value" pairs separated by ',' or ';'. Android passes them as the "args" string
/// extra of the launch intent; iOS and Mac Catalyst read the CVSCROLL_ARGS environment variable.
/// </summary>
sealed class BenchmarkOptions
{
	public static BenchmarkOptions Current { get; set; } = new();

	/// <summary>Items in the list. A pass scrolls through about frames * step / row height of them.</summary>
	public int Items { get; private set; } = 1000;

	/// <summary>Passes after the first (cold) one that are reported, but left out of the warm medians.</summary>
	public int Warmup { get; private set; } = 1;

	/// <summary>Measured (warm) passes, after the cold and the warm-up passes.</summary>
	public int Passes { get; private set; } = 5;

	/// <summary>Frames per pass; every frame scrolls by <see cref="Step"/>.</summary>
	public int Frames { get; private set; } = 240;

	/// <summary>Scroll distance per frame in device-independent units (dp on Android, points on iOS).</summary>
	public double Step { get; private set; } = 100;

	/// <summary>Idle time before each pass, after the list has been reset to the top.</summary>
	public int SettleMs { get; private set; } = 500;

	/// <summary>Exit the process when done (iOS and Mac Catalyst; Android runs are stopped by the driver).</summary>
	public bool Exit { get; private set; }

	/// <summary>Labels that are copied to every result line, so that runs of different builds can be told apart.</summary>
	public string Variant { get; private set; } = "";
	public string Launch { get; private set; } = "";

	public static BenchmarkOptions Parse(string? args)
	{
		var options = new BenchmarkOptions();
		if (string.IsNullOrWhiteSpace(args))
			return options;

		foreach (var pair in args.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
		{
			var separator = pair.IndexOf('=', StringComparison.Ordinal);
			if (separator <= 0)
				throw new ArgumentException($"Expected key=value, got '{pair}'.");

			var key = pair[..separator].Trim().ToLowerInvariant();
			var value = pair[(separator + 1)..].Trim();
			switch (key)
			{
				case "items":
					options.Items = int.Parse(value, CultureInfo.InvariantCulture);
					break;
				case "warmup":
					options.Warmup = int.Parse(value, CultureInfo.InvariantCulture);
					break;
				case "passes":
					options.Passes = int.Parse(value, CultureInfo.InvariantCulture);
					break;
				case "frames":
					options.Frames = int.Parse(value, CultureInfo.InvariantCulture);
					break;
				case "step":
					options.Step = double.Parse(value, CultureInfo.InvariantCulture);
					break;
				case "settle":
					options.SettleMs = int.Parse(value, CultureInfo.InvariantCulture);
					break;
				case "exit":
					options.Exit = value == "1" || string.Equals(value, "true", StringComparison.OrdinalIgnoreCase);
					break;
				case "variant":
					options.Variant = value;
					break;
				case "launch":
					options.Launch = value;
					break;
				default:
					throw new ArgumentException($"Unknown option '{key}'.");
			}
		}

		return options;
	}
}
