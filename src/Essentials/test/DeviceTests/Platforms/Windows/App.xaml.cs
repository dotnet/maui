using System;
using System.Runtime.ExceptionServices;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Hosting;

// To learn more about WinUI, the WinUI project structure,
// and more about our project templates, see: http://aka.ms/winui-project-info.

namespace Microsoft.Maui.Essentials.DeviceTests.WinUI
{
	/// <summary>
	/// Provides application-specific behavior to supplement the default Application class.
	/// </summary>
	public partial class App : MiddleApp
	{
		internal (AppPackagingModel Model, Exception FirstChanceException) StartupPackaging { get; }

		/// <summary>
		/// Initializes the singleton application object.  This is the first line of authored code
		/// executed, and as such is the logical equivalent of main() or WinMain().
		/// </summary>
		public App()
		{
			this.InitializeComponent();

			// Read before MAUI startup or another test can populate the package identity cache.
			StartupPackaging = ReadStartupPackaging();
		}

		static (AppPackagingModel Model, Exception FirstChanceException) ReadStartupPackaging()
		{
			var threadId = Environment.CurrentManagedThreadId;
			Exception exception = null;
			AppDomain.CurrentDomain.FirstChanceException += OnFirstChanceException;
			try
			{
				var model = AppInfo.PackagingModel;
				return (model, exception);
			}
			finally
			{
				AppDomain.CurrentDomain.FirstChanceException -= OnFirstChanceException;
			}

			void OnFirstChanceException(object sender, FirstChanceExceptionEventArgs args)
			{
				if (Environment.CurrentManagedThreadId == threadId)
					exception ??= args.Exception;
			}
		}
	}

	public class MiddleApp : MauiWinUIApplication
	{
		protected override MauiApp CreateMauiApp() => MauiProgram.CreateMauiApp();
	}
}
