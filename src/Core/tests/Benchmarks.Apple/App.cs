using Foundation;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Hosting;
using Microsoft.Maui.Hosting;
using UIKit;
using MauiControlsApplication = Microsoft.Maui.Controls.Application;
using MauiWindow = Microsoft.Maui.Controls.Window;

namespace Benchmarks.Apple;

public static class Program
{
	static void Main(string[] args) => UIApplication.Main(args, null, typeof(AppDelegate));
}

[Register("AppDelegate")]
public sealed class AppDelegate : MauiUIApplicationDelegate
{
	protected override MauiApp CreateMauiApp() => MauiApp.CreateBuilder().UseMauiApp<RebindApp>().Build();

	public override bool FinishedLaunching(UIApplication application, NSDictionary? launchOptions)
	{
		var result = base.FinishedLaunching(application, launchOptions);
		BenchmarkHost.StartWhenReady();
		return result;
	}
}

[Register("SceneDelegate")]
public sealed class SceneDelegate : MauiUISceneDelegate
{
}

public sealed class RebindApp : MauiControlsApplication
{
	internal ContentPage Page { get; } = new();

	protected override MauiWindow CreateWindow(IActivationState? activationState) => new(Page);
}
