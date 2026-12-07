using System;
using System.Linq;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Maui.Animations;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Dispatching;
using Microsoft.Maui.TestUtils.DeviceTests.Runners;

namespace Microsoft.Maui.DeviceTests.Stubs
{
	public class ContextStub : IMauiContext, IServiceProvider, IDisposable
	{
		IServiceProvider _services;
		IAnimationManager _manager;
#if WINDOWS || ANDROID
		NavigationRootManager _windowManager;
#endif
#if ANDROID
		global::Android.Content.Context _androidContext;
		IFontManager _fontManager;
#endif

#if WINDOWS
		UI.Xaml.Window _window;
		bool _ownsWindow;
#endif

		public ContextStub(IServiceProvider services)
		{
			_services = services;
		}

		public IServiceProvider Services => this;

		public object GetService(Type serviceType)
		{
			// Don't add serviceType == typeof(IApplication) here
			// The headless runner doesn't set Application.Current
			// so you'll get confusing behavior if you do.

			if (serviceType == typeof(IAnimationManager))
				return _manager ??= _services.GetRequiredService<IAnimationManager>();
#if ANDROID
			if (serviceType == typeof(IFontManager))
				return _fontManager ??= _services.GetRequiredService<IFontManager>();

			if (serviceType == typeof(global::Android.Content.Context))
				return MauiProgramDefaults.DefaultContext;

			if (serviceType == typeof(global::Android.App.Activity))
				return (global::Android.App.Activity)MauiProgramDefaults.DefaultContext;

			if (serviceType == typeof(NavigationRootManager))
				return _windowManager ??= new NavigationRootManager(this);
#elif IOS || MACCATALYST
			if (serviceType == typeof(UIKit.UIWindow))
#if MACCATALYST
			{
				// A destroyed scene can still contribute a key window with no root controller.
				return UIKit.UIApplication.SharedApplication.ConnectedScenes
					.OfType<UIKit.UIWindowScene>()
					.Where(scene => scene.ActivationState == UIKit.UISceneActivationState.ForegroundActive ||
						scene.ActivationState == UIKit.UISceneActivationState.ForegroundInactive)
					.SelectMany(scene => scene.Windows)
					.Where(window => !window.Hidden && window.RootViewController is not null)
					.OrderByDescending(window => window.IsKeyWindow)
					.FirstOrDefault()
					?? throw new InvalidOperationException("No live foreground window is available for the device-test fixture.");
			}
#else
				return UIKit.UIApplication.SharedApplication.GetKeyWindow();
#endif
#elif WINDOWS
			if (serviceType == typeof(NavigationRootManager))
				return _windowManager ??= new NavigationRootManager((UI.Xaml.Window)this.GetService(typeof(UI.Xaml.Window)));

			if (serviceType == typeof(UI.Xaml.Window))
			{
				if (_window is not null)
					return _window;

				_window = _services.GetService<UI.Xaml.Window>();
				_ownsWindow = _window is null;
				_window ??= new UI.Xaml.Window();

				// If a single test needs to open multiple windows then we need to clear the window
				// once it's closed. This way, the next request will get a new window instead of
				// trying to reuse a closed window and crashing.
				_window.Closed += OnWindowClosed;
				return _window;
			}
#endif
			if (serviceType == typeof(IDispatcher))
				return _services.GetService(serviceType) ?? TestDispatcher.Current;

			if (serviceType.IsGenericType && serviceType.GetGenericTypeDefinition() == typeof(ILogger<>) ||
				serviceType == typeof(ILogger) ||
				serviceType == typeof(ILoggerFactory))
			{
				// This verifies that the test itself hasn't registered a logger
				// if the test itself has registered a logger than return that because the logger is under tests
				var registeredLogger = _services.GetService(serviceType);
				var registeredLoggerType = registeredLogger.GetType();

				if (registeredLogger is NullLoggerFactory)
				{
					return TestServices.Services.GetService(serviceType) ?? registeredLogger;
				}

				if (registeredLogger is NullLogger ||
					registeredLoggerType.IsGenericType && registeredLoggerType.GetGenericTypeDefinition() == typeof(NullLogger<>))
				{
					return TestServices.Services.GetService(serviceType) ?? registeredLogger;
				}
			}

			return _services.GetService(serviceType);
		}

#if WINDOWS
		void OnWindowClosed(object sender, UI.Xaml.WindowEventArgs args)
		{
			if (sender is UI.Xaml.Window w)
				w.Closed -= OnWindowClosed;

			_window = null;
			_ownsWindow = false;
			_windowManager = null;
		}
#endif

		public void Dispose()
		{
#if WINDOWS
			var window = _window;
			var ownsWindow = _ownsWindow;
			var windowManager = _windowManager;
			_window = null;
			_ownsWindow = false;
			_windowManager = null;
			if (window is not null)
				window.Closed -= OnWindowClosed;
			try
			{
				windowManager?.Disconnect();
			}
			finally
			{
				if (ownsWindow)
					window?.Close();
			}
#endif
		}

		public IMauiHandlersFactory Handlers =>
			Services.GetRequiredService<IMauiHandlersFactory>();

#if __ANDROID__
		public global::Android.Content.Context Context
		{
			get => Services.GetRequiredService<global::Android.Content.Context>();
			set => _androidContext = value;
		}
#endif

		public static ContextStub CreateNew(IMauiContext mauiContext)
		{
			var returnValue = new ContextStub(mauiContext.Services);
#if ANDROID
			var activity = returnValue.GetActivity();
			returnValue.Context = new global::Android.Views.ContextThemeWrapper(activity, Resource.Style.Maui_MainTheme_NoActionBar);
#endif
			return returnValue;
		}
	}
}