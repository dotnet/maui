using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Hosting;
using Microsoft.Maui.Hosting;
using MauiControlsApplication = Microsoft.Maui.Controls.Application;
using MauiWindow = Microsoft.Maui.Controls.Window;

namespace Benchmarks.Droid;

[Application]
public sealed class BenchmarkApplication(IntPtr handle, JniHandleOwnership ownership) : MauiApplication(handle, ownership)
{
	protected override MauiApp CreateMauiApp() => MauiApp.CreateBuilder().UseMauiApp<RebindApp>().Build();
}

public sealed class RebindApp : MauiControlsApplication
{
	internal ContentPage Page { get; } = new();

	protected override MauiWindow CreateWindow(IActivationState? activationState) => new(Page);
}

[Activity(Name = "com.microsoft.maui.RebindActivity", Theme = "@style/Maui.MainTheme.NoActionBar", Exported = false)]
public sealed class RebindActivity : MauiAppCompatActivity
{
}
