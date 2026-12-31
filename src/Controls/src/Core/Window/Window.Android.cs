using System;
using Android.App;
using Android.Views;
using AndroidX.AppCompat.App;
using Microsoft.Maui.Controls.Platform;
using Microsoft.Maui.Handlers;

namespace Microsoft.Maui.Controls
{
	public partial class Window : IPlatformEventsListener, IBackNavigationState
	{
		bool IBackNavigationState.CanConsumeBackNavigation =>
			Navigation.ModalStack.Count > 0 || CanConsumeBackNavigation(Page);

		void RefreshPredictiveBackRegistration() =>
			(Handler?.PlatformView as MauiAppCompatActivity)
				?.UpdatePredictiveBackRegistration();

		internal Activity PlatformActivity =>
			(Handler?.PlatformView as Activity) ?? throw new InvalidOperationException("Window should have an Activity set.");

		partial void HandleLoadedPageDisconnect(Page page, ref bool disconnectHandled)
		{
			// Android WindowHandler wraps an Activity, not a View with an unload event.
			if (Handler is IPlatformViewHandler { PlatformView: not null })
			{
				return;
			}

			if (page.Handler is IPlatformViewHandler { PlatformView: not null })
			{
				var outgoingHandler = page.Handler;
				page.OnUnloaded(() =>
				{
					if (ReferenceEquals(page.Handler, outgoingHandler) &&
						((IVisualTreeElement)page).GetVisualParent() is null &&
						!page.IsLoaded)
						page.DisconnectHandlers();
				});
			}
			else
			{
				page.DisconnectHandlers();
			}

			disconnectHandled = true;
		}

		[Obsolete]
		public static void MapContent(WindowHandler handler, IWindow view)
		{
		}

		[Obsolete]
		public static void MapContent(IWindowHandler handler, IWindow view)
		{
		}

		internal static void MapWindowSoftInputModeAdjust(IWindowHandler handler, IWindow view)
		{
			if (view.Parent is Application app)
			{
				var modeProperty = PlatformConfiguration.AndroidSpecific.Application.WindowSoftInputModeAdjustProperty;
				var nativeMode = handler.PlatformView?.Window?.Attributes?.SoftInputMode ?? SoftInput.AdjustUnspecified;
				// A page can opt into inset-based keyboard avoidance before its window handler is created.
				// Do not replace that native choice with the application's implicit AdjustPan default.
				if (!app.IsSet(modeProperty) && (nativeMode & SoftInput.MaskAdjust) == SoftInput.AdjustNothing)
					return;

				var setting = PlatformConfiguration.AndroidSpecific.Application.GetWindowSoftInputModeAdjust(app);
				view.UpdateWindowSoftInputModeAdjust(setting.ToPlatform());
			}
		}

		private protected override void OnParentChangedCore()
		{
			base.OnParentChangedCore();
			Handler?.UpdateValue(PlatformConfiguration.AndroidSpecific.Application.WindowSoftInputModeAdjustProperty.PropertyName);
		}


		internal event EventHandler<MotionEvent?>? DispatchTouchEvent;
		bool IPlatformEventsListener.DispatchTouchEvent(MotionEvent? e)
		{
			DispatchTouchEvent?.Invoke(this, e);
			return false;
		}
	}
}
