using Android.App;
using Android.Content.PM;
using Android.OS;
using Android.Views;

namespace Maui.Controls.CollectionViewScrollBenchmark;

// The fixed name lets the scripts start the activity whatever ApplicationId a build uses.
[Activity(
	Name = "com.microsoft.maui.cvscrollbenchmark.MainActivity",
	Theme = "@style/Maui.MainTheme.NoActionBar",
	MainLauncher = true,
	Exported = true,
	ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Density)]
public class MainActivity : MauiAppCompatActivity
{
	protected override void OnCreate(Bundle? savedInstanceState)
	{
		// Read before base.OnCreate, which creates the window and the page.
		BenchmarkOptions.Current = BenchmarkOptions.Parse(Intent?.GetStringExtra("args"));
		base.OnCreate(savedInstanceState);

		// No frames are drawn while the screen is off.
		Window?.AddFlags(WindowManagerFlags.KeepScreenOn);
	}
}
