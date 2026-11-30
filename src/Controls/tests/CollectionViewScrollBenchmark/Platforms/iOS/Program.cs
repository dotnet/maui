using UIKit;

namespace Maui.Controls.CollectionViewScrollBenchmark;

public static class Program
{
	static void Main(string[] args)
	{
		BenchmarkOptions.Current = BenchmarkOptions.Parse(Environment.GetEnvironmentVariable("CVSCROLL_ARGS"));
		UIApplication.Main(args, null, typeof(AppDelegate));
	}
}
