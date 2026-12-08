using BenchmarkDotNet.Running;

namespace Microsoft.Maui.Handlers.Benchmarks
{
	class Program
	{
		static void Main(string[] args)
		{
			if (args.Length > 0 && args[0] == "--startup-profile")
			{
				StartupProfiling.Run(args);
				return;
			}

			BenchmarkSwitcher.FromAssembly(typeof(Program).Assembly).Run(args);
		}
	}
}