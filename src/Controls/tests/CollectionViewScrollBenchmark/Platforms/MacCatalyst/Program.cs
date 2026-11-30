using Foundation;
using UIKit;

namespace Maui.Controls.CollectionViewScrollBenchmark;

public static class Program
{
	static NSObject? s_activity;

	static void Main(string[] args)
	{
		BenchmarkOptions.Current = BenchmarkOptions.Parse(Environment.GetEnvironmentVariable("CVSCROLL_ARGS"));

		// Keeps App Nap from throttling the app while it runs in the background.
		s_activity = NSProcessInfo.ProcessInfo.BeginActivity(
			NSActivityOptions.UserInitiated | NSActivityOptions.LatencyCritical, "CollectionView scroll benchmark");

		UIApplication.Main(args, null, typeof(AppDelegate));
	}
}
