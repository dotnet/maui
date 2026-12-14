using BenchmarkDotNet.Running;

namespace Microsoft.Maui.Graphics.Benchmarks
{
	class Program
	{
		static void Main(string[] args)
		{
			if (args.Length == 1 && args[0] == "--compare-bounds")
			{
				PathBoundsBenchmarker.PrintComparison();
				return;
			}

			BenchmarkSwitcher.FromAssembly(typeof(Program).Assembly).Run(args);
		}
	}
}
