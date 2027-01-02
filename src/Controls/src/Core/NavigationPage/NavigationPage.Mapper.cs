#nullable disable
using System;
using Microsoft.Maui.Controls.Compatibility;
using Microsoft.Maui.Handlers;
#if IOS || MACCATALYST
using Microsoft.Maui.Controls.Handlers.Compatibility;
#endif

namespace Microsoft.Maui.Controls
{
	public partial class NavigationPage
	{
		static readonly OneTimeInitializationAction s_remappedForControls = new(RemapForControlsOnce);
		internal override void RemapForControls()
		{
			base.RemapForControls();
			s_remappedForControls.InvokeOnce();
		}

		static void RemapForControlsOnce()
		{
			// Adjust the mappings to preserve Controls.NavigationPage legacy behaviors
#if IOS || MACCATALYST
			NavigationViewHandler.Mapper.ReplaceMappingForControls<NavigationPage, NavigationViewHandler>(PlatformConfiguration.iOSSpecific.NavigationPage.PrefersLargeTitlesProperty.PropertyName, MapPrefersLargeTitles);
			NavigationViewHandler.Mapper.ReplaceMappingForControls<NavigationPage, NavigationViewHandler>(Page.TitleProperty.PropertyName, MapTitle);
			NavigationViewHandler.Mapper.ReplaceMappingForControls<NavigationPage, NavigationViewHandler>(NavigationPage.BarBackgroundColorProperty.PropertyName, MapBarBackground);
			NavigationViewHandler.Mapper.ReplaceMappingForControls<NavigationPage, NavigationViewHandler>(NavigationPage.BarBackgroundProperty.PropertyName, MapBarBackground);
			NavigationViewHandler.Mapper.ReplaceMappingForControls<NavigationPage, NavigationViewHandler>(NavigationPage.BarTextColorProperty.PropertyName, MapBarTextColor);
			NavigationViewHandler.Mapper.ReplaceMappingForControls<NavigationPage, NavigationViewHandler>(PlatformConfiguration.iOSSpecific.NavigationPage.HideNavigationBarSeparatorProperty.PropertyName, MapHideNavigationBarSeparator);
			NavigationViewHandler.Mapper.ReplaceMappingForControls<NavigationPage, NavigationViewHandler>(PlatformConfiguration.iOSSpecific.NavigationPage.StatusBarTextColorModeProperty.PropertyName, MapStatusBarTextColorMode);
			NavigationViewHandler.Mapper.ReplaceMappingForControls<NavigationPage, NavigationViewHandler>(PlatformConfiguration.iOSSpecific.Page.PrefersHomeIndicatorAutoHiddenProperty.PropertyName, MapPrefersHomeIndicatorAutoHidden);
			NavigationViewHandler.Mapper.ReplaceMappingForControls<NavigationPage, NavigationViewHandler>(PlatformConfiguration.iOSSpecific.Page.PrefersStatusBarHiddenProperty.PropertyName, MapPrefersStatusBarHidden);
			NavigationViewHandler.Mapper.ReplaceMappingForControls<NavigationPage, NavigationViewHandler>(PlatformConfiguration.iOSSpecific.Page.PreferredStatusBarUpdateAnimationProperty.PropertyName, MapPreferredStatusBarUpdateAnimation);

#pragma warning disable CS0618 // Type or member is obsolete
			NavigationViewHandler.Mapper.ReplaceMappingForControls<NavigationPage, NavigationViewHandler>(PlatformConfiguration.iOSSpecific.NavigationPage.IsNavigationBarTranslucentProperty.PropertyName, MapIsNavigationBarTranslucent);
#pragma warning restore CS0618 // Type or member is obsolete

			// Wire all Controls-layer integration in one place.
			// This connects the Core-layer NavigationViewHandler to Controls-layer
			// NavigationPage features (toolbar, lifecycle, nav bar type).
			NavigationViewHandler.ControlsConfiguration = new NavigationViewHandlerControlsConfiguration
			{
				NavigationBarType = typeof(Handlers.Compatibility.MauiNavigationBar),
				CreateViewControllerForPage = NavigationViewHandlerToolbarHelper.CreateViewControllerForPage,
				HasQueuedNavigation = static navigationView => navigationView is NavigationPage { _waitingCount: > 1 },
				OnNativePopsReconciled = static (navigationView, poppedPages, nativeRoot, retainedNativeRoot) =>
				{
					if (navigationView is NavigationPage navPage && nativeRoot is Page page)
						navPage.ReconcileNativePopsInQueuedNavigation(poppedPages, page, retainedNativeRoot);
				},
				OnNativePopCompleted = (navigationView, poppedPage, completedDestination) =>
				{
					if (navigationView is NavigationPage navPage && poppedPage is Page page)
					{
						// Navigation completion handlers can already have pushed this page again.
						if (navPage.InternalChildren.Contains(page))
						{
							navPage.Popped?.Invoke(navPage, new NavigationEventArgs(page));
							return;
						}

						// Match renderer's RemoveAsyncInner — fire lifecycle events
						// that NavigationFinished (stack sync) does not handle.
						navPage.FireDisappearing(page);

						// Fire NavigatedFrom on the popped page directly, bypassing
						// SendNavigatedFromHandler's HasNavigatedTo guard which blocks
						// subsequent pages in a multi-pop scenario.
						var destination = completedDestination as Page;
						page.SendNavigatedFrom(new NavigatedFromEventArgs(destination ?? navPage.CurrentPage, NavigationType.Pop));

						// A newer navigation may have changed CurrentPage before or during these callbacks.
						if (destination is not null && destination == navPage.CurrentPage && !destination.HasNavigatedTo)
						{
							navPage.FireAppearing(destination);
							if (destination == navPage.CurrentPage)
								destination.SendNavigatedTo(new NavigatedToEventArgs(page, NavigationType.Pop));
						}

						navPage.Popped?.Invoke(navPage, new NavigationEventArgs(page));
					}
				},
				OnControllerAppeared = (navigationView) =>
				{
					if (navigationView is NavigationPage appearedPage)
						appearedPage.RefreshLargeTitleBarAfterReappearing();

					if (navigationView is VisualElement ve)
					{
						ve.RefreshPlatformLoadedStatus();
					}
					(navigationView as Page)?.SendAppearing();

					// Fire deferred NavigatedTo if it was skipped in OnHandlerChangedCore
					// because NavigationProxy.Inner wasn't wired yet at handler init time.
					// By ViewDidAppear, the Window has parented the page and Inner is set.
					// Also set status bar style when the nav controller appears (ViewDidAppear),
					// matching renderer's ViewWillAppear -> SetStatusBarStyle() pattern.
					if (navigationView is NavigationPage navPage)
					{
						navPage.FireDeferredNavigatedTo();
						SetStatusBarStyle(navPage);
					}
				},
				OnControllerDisappeared = (navigationView) =>
				{
					if (navigationView is NavigationPage disappearedPage)
						disappearedPage.CaptureCoveredNavigationSize();

					(navigationView as Page)?.SendDisappearing();
				},
				OnMidStackChanged = (topVC) =>
				{
					if (topVC is NavigationHandlerParentingViewController parentingVC)
					{
						parentingVC.NotifyStackChanged();
					}
				},
				OnBackButtonPressed = (navigationView) =>
				{
					if (navigationView is NavigationPage navPage)
					{
						return navPage.CurrentPage?.SendBackButtonPressed() == true;
					}
					return false;
				}
			};
#endif
		}
	}
}
