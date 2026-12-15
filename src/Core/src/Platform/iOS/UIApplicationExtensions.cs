using System;
using UIKit;

namespace Microsoft.Maui.Platform
{
	public static class UIApplicationExtensions
	{
		internal static UIEdgeInsets GetSafeAreaInsetsForWindow(this UIApplication application)
		{
			var window = application.FindWindow(allowNonKeyWindow: true);
			return window?.SafeAreaInsets ?? UIEdgeInsets.Zero;
		}

		public static UIWindow? GetKeyWindow(this UIApplication application) =>
			application.FindWindow(allowNonKeyWindow: false);

		static UIWindow? FindWindow(this UIApplication application, bool allowNonKeyWindow)
		{
			UIWindow? firstWindow = null;
			bool hasWindowScene = false;
			using var scenes = application.ConnectedScenes;
			foreach (var scene in scenes)
			{
				if (scene is not UIWindowScene windowScene)
					continue;

				hasWindowScene = true;

				if (windowScene.KeyWindow is UIWindow keyWindow)
					return keyWindow;

				if (allowNonKeyWindow && firstWindow is null && windowScene.Windows is { Length: > 0 } windows)
					firstWindow = windows[0];
			}

			if (hasWindowScene)
				return firstWindow;

			// Apps without a scene manifest create their window on the application delegate.
			var delegateWindow = application.Delegate?.GetWindow();
			return allowNonKeyWindow || delegateWindow?.IsKeyWindow == true ? delegateWindow : null;
		}

		public static IWindow? GetWindow(this UIApplication application)
		{
			// If there's only one window to return then just return that window
			var windows = IPlatformApplication.Current?.Application?.Windows ?? Array.Empty<IWindow>();

			if (windows.Count == 1)
				return windows[0];

			using (var scenes = application.ConnectedScenes)
			{
				foreach (var scene in scenes)
				{
					if (scene is UIWindowScene windowScene &&
						windowScene.Windows is [var platformWindow] &&
						platformWindow.GetWindow() is IWindow window)
						return window;
				}
			}

			return application.GetKeyWindow().GetWindow();
		}
	}
}