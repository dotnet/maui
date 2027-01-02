using System.Diagnostics;
using System.Text.Json;
using Maui.Controls.Sample.Issues;
using Microsoft.Extensions.Logging;

[assembly: XamlCompilation(XamlCompilationOptions.Compile)]

namespace Maui.Controls.Sample
{
	public static partial class MauiProgram
	{
		/// <summary>
		/// Gets the file logging path from MAUI_LOG_FILE environment variable.
		/// Returns null if not set (file logging disabled).
		/// </summary>
		static string GetFileLogPath()
		{
			return Environment.GetEnvironmentVariable("MAUI_LOG_FILE");
		}

		public static MauiApp CreateMauiApp()
		{
#if WINDOWS
			const string prefix = "--uitest-configuration=";
			var startupArgument = Environment.GetCommandLineArgs()
				.LastOrDefault(argument => argument.StartsWith(prefix, StringComparison.Ordinal));
			if (startupArgument is not null)
			{
				var configuration = JsonSerializer.Deserialize<Dictionary<string, string>>(
					Uri.UnescapeDataString(startupArgument[prefix.Length..])) ?? new();
				foreach (var argument in configuration)
					Environment.SetEnvironmentVariable(argument.Key, argument.Value);
			}
#endif
			var appBuilder = MauiApp.CreateBuilder();

#if IOS || ANDROID || MACCATALYST
			appBuilder.UseMauiMaps();
#endif

			appBuilder.UseMauiApp<App>()
				.ConfigureFonts(fonts =>
				{
					fonts.AddEmbeddedResourceFont(typeof(MauiProgram).Assembly, "Dokdo-Regular.ttf", "Dokdo");
					fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular");
					fonts.AddFont("FontAwesome.ttf", "FA");
					fonts.AddFont("ionicons.ttf", "Ion");
					fonts.AddFont("Montserrat-Bold.otf", "MontserratBold");
					fonts.AddFont("MyCustomFont.ttf", "MyCustomFont");
				})
				.RenderingPerformanceAddMappers()
				.Issue21109AddMappers()
				.Issue18720AddMappers()
				.Issue18720EditorAddMappers()
				.Issue18720DatePickerAddMappers()
				.Issue18720TimePickerAddMappers()
				.Issue28945AddMappers()
				.Issue25436RegisterNavigationService()
				.Issue36853RegisterServices()
				.Issue38361RegisterServices()
				.Issue34392AddHandlers();

#if IOS || MACCATALYST || WINDOWS
			appBuilder.ConfigureCollectionViewHandlers();
#endif

			// Register the custom handler
			appBuilder.ConfigureMauiHandlers(handlers =>
			{
#if IOS || MACCATALYST || ANDROID || WINDOWS
				handlers.AddHandler(typeof(_60122Image), typeof(_60122ImageHandler));
				handlers.AddHandler(typeof(_57114View), typeof(_57114ViewHandler));
#endif
#if IOS || MACCATALYST
				handlers.AddHandler(typeof(Issue11132Control), typeof(Issue11132ControlHandler));
				handlers.AddHandler(typeof(Issue36749Button), typeof(Issue36749ButtonHandler));
				handlers.AddHandler(typeof(Issue39061), typeof(Issue39061NavigationRenderer));
#endif
#if IOS || MACCATALYST || ANDROID
				handlers.AddHandler(typeof(UITestEditor), typeof(UITestEditorHandler));
				handlers.AddHandler(typeof(UITestEntry), typeof(UITestEntryHandler));
				handlers.AddHandler(typeof(UITestSearchBar), typeof(UITestSearchBarHandler));
#endif
#if IOS
				handlers.AddHandler(typeof(Issue30147CustomScrollView), typeof(Issue30147CustomScrollViewHandler));
				handlers.AddHandler(typeof(Issue33037CompatibilityNavigationPage),
					typeof(Microsoft.Maui.Controls.Handlers.Compatibility.NavigationRenderer));
				handlers.AddHandler(typeof(Issue33037CustomList), typeof(Issue33037CustomListHandler));
				handlers.AddHandler(typeof(Issue33037InsetProbeTable), typeof(Issue33037InsetProbeTableHandler));
				handlers.AddHandler(typeof(Issue33037ControllerTable), typeof(Issue33037ControllerTableRenderer));
				handlers.AddHandler(typeof(Issue20473Sheet), typeof(Issue20473NavigationRenderer));
#endif
#if IOS || MACCATALYST || ANDROID || WINDOWS
				handlers.AddHandler(typeof(Issue34310NativeHostView), typeof(Issue34310NativeHostViewHandler));
#endif
#if ANDROID
				// The application is built before MainActivity receives the lane's launch intent.
				handlers.AddHandler<Shell>(static _ =>
				{
					IElementHandler handler = Platform.MainActivity.UseShellRenderer
						? new Microsoft.Maui.Controls.Handlers.Compatibility.ShellRenderer()
						: new Microsoft.Maui.Controls.Handlers.ShellHandler();
					Android.Util.Log.Info("MauiUITests", $"Using {handler.GetType().Name}");
					return handler;
				});
				handlers.AddHandler(typeof(Issue7814TouchClaimView), typeof(Issue7814TouchClaimViewHandler));
#endif
			});

			appBuilder.Services.AddTransient<TransientPage>();
			appBuilder.Services.AddScoped<ScopedPage>();

			// Add file logging if MAUI_LOG_FILE environment variable is set
			var logFilePath = GetFileLogPath();
			if (!string.IsNullOrEmpty(logFilePath))
			{
				appBuilder.Logging.AddProvider(new FileLoggingProvider(logFilePath, LogLevel.Debug));
			}

			return appBuilder.Build();
		}

		static partial void OverrideMainPage(ref Page mainPage);

		public static Page CreateDefaultMainPage()
		{
			Page mainPage = null;
			OverrideMainPage(ref mainPage);
			return mainPage ?? new CoreNavigationPage();
		}

		public static string GetStartupTest()
		{
#if ANDROID
			return Microsoft.Maui.ApplicationModel.Platform.CurrentActivity?.Intent?.GetStringExtra("test");
#else
			return Environment.GetEnvironmentVariable("test");
#endif
		}

		public static Page CreateStartupPage(string testName)
		{
			if (!string.IsNullOrEmpty(testName))
			{
				// Try to get the test page directly from issues/test cases
				var testCaseScreen = new TestCases.TestCaseScreen();
				var testPage = testCaseScreen.TryToGetTestPage(testName);
				if (testPage is not null)
				{
					// Return the actual test page
					return testPage;
				}

				// If not found in test cases, try to get gallery page
				var corePageView = new CorePageView(null);
				var galleryPage = corePageView.TryToGetGalleryPage(testName);
				if (galleryPage is not null)
				{
					// Return the gallery page
					return galleryPage;
				}

				Debug.WriteLine($"Unknown startup test target: {testName}");
			}
			return null;
		}
	}

	class App : Application
	{
		public const string AppName = "CompatibilityGalleryControls";
		public const string DefaultMainPageId = "ControlGalleryMainPage";

		public App()
		{
		}

		public static bool PreloadTestCasesIssuesList { get; set; } = true;

		protected override void OnAppLinkRequestReceived(Uri uri)
		{
			base.OnAppLinkRequestReceived(uri);
		}

		protected override Window CreateWindow(IActivationState activationState)
		{
			var startupTest = MauiProgram.GetStartupTest();
#if ANDROID || IOS
			if (string.IsNullOrEmpty(startupTest))
				return new Window(MauiProgram.CreateDefaultMainPage());

			var initialPage = new ContentPage();
			var window = new Window(initialPage);
			// Fixtures can navigate during OnAppearing and need a registered, laid-out window.
			initialPage.SizeChanged += OpenFixture;

			void OpenFixture(object sender, EventArgs args)
			{
				if (initialPage.Width <= 0 || initialPage.Height <= 0)
					return;

				initialPage.SizeChanged -= OpenFixture;
				window.Dispatcher.Dispatch(() =>
				{
					if (window.Page == initialPage)
						window.Page = MauiProgram.CreateStartupPage(startupTest) ?? MauiProgram.CreateDefaultMainPage();
				});
			}
#else
			var window = new Window(MauiProgram.CreateStartupPage(startupTest) ?? MauiProgram.CreateDefaultMainPage());
#endif
#if WINDOWS || MACCATALYST

			// For desktop use a fixed window size, so that screenshots are deterministic,
			// matching (as much as possible) between dev machines and CI. Currently
			// our Windows CI machines run at 1024x768 resolution and the window size can't
			// be larger than screen size. We'll investigate increasing CI screen
			// resolution in the future so we can have a bigger window, but for now
			// this size works.
			const int desktopWindowWidth = 1024;
			const int desktopWindowHeight = 768;

			var info = Microsoft.Maui.Devices.DeviceDisplay.MainDisplayInfo;
			int screenWidth = (int)(info.Width / info.Density);
			int screenHeight = (int)(info.Height / info.Density);

#if WINDOWS
			// Give WinCore a native caption without changing the MAUI title bar in screenshots.
			window.Created += static (sender, _) =>
			{
				var platformWindow = (Microsoft.UI.Xaml.Window)((Window)sender).Handler.PlatformView;
				platformWindow.Title = "Controls.TestCases.HostApp";
			};
			window.Width = desktopWindowWidth;
			window.Height = desktopWindowHeight;

			// Center the window on the screen, to ensure no part of it goes off screen in CI
			window.X = (screenWidth - desktopWindowWidth) / 2;
			window.Y = (screenHeight - desktopWindowHeight) / 2;
#elif MACCATALYST

			// Setting max and min is currently needed to force the size on Catalyst;
			// just setting width/height has no effect on Catalyst
			window.MaximumWidth = desktopWindowWidth;
			window.MinimumWidth = desktopWindowWidth;

			window.MaximumHeight = desktopWindowHeight;
			window.MinimumHeight = desktopWindowHeight;

			// Setting X and Y without delay doesn't work on Catalyst, Issue: https://github.com/dotnet/maui/issues/27304 
			window.Dispatcher.DispatchDelayed(TimeSpan.FromMilliseconds(200), () =>
			{
				window.X = (screenWidth - desktopWindowWidth) / 2;
				window.Y = (screenHeight - desktopWindowHeight) / 2;
			});
#endif

#endif
			return window;
		}
	}
}
