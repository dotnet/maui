using System;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Handlers.Compatibility;
using Microsoft.Maui.Controls.Platform;
using Microsoft.Maui.Controls.Platform.Compatibility;
using Microsoft.Maui.DeviceTests.Stubs;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Platform;
using UIKit;
using Xunit;

namespace Microsoft.Maui.DeviceTests
{
	public partial class ControlsHandlerTestBase
	{
#if MACCATALYST
		// TEMPORARY CI diagnostics: identify which test leaves an AppKit popup menu open.
		static string s_previousTest;
		static readonly Foundation.NSObject s_diagInvoker = new();

		public ControlsHandlerTestBase()
		{
			var current = TestContext.Current?.Test?.TestDisplayName ?? GetType().Name;
			var previous = s_previousTest;
			s_previousTest = current;
			try
			{
				string visible = null;
				s_diagInvoker.InvokeOnMainThread(() => visible = DiagVisiblePopupWindows());
				if (visible is not null)
					Console.WriteLine($"CATALYST-POPUP-DIAG open at start of '{current}', previous test '{previous}': {visible}");
			}
			catch (Exception e)
			{
				Console.WriteLine($"CATALYST-POPUP-DIAG failed: {e.GetType().Name}: {e.Message}");
			}
		}

		static string DiagVisiblePopupWindows()
		{
			// SAFETY: NSApplication is the process-lifetime singleton; windows returns an NSArray owned by AppKit,
			// and each selector's signature matches the declared objc_msgSend overload.
			unsafe
			{
				var application = DiagPopup_IntPtr_objc_msgSend(ObjCRuntime.Class.GetHandle("NSApplication"), ObjCRuntime.Selector.GetHandle("sharedApplication"));
				var windows = ObjCRuntime.Runtime.GetNSObject<Foundation.NSArray>(DiagPopup_IntPtr_objc_msgSend(application, ObjCRuntime.Selector.GetHandle("windows")));
				var isVisible = ObjCRuntime.Selector.GetHandle("isVisible");
				string result = null;
				for (nuint i = 0; windows is not null && i < windows.Count; i++)
				{
					var nsWindow = windows.ValueAt(i);
					var name = new ObjCRuntime.Class(DiagPopup_object_getClass(nsWindow)).Name;
					if (name.Contains("PopupMenuWindow", StringComparison.Ordinal) && DiagPopup_bool_objc_msgSend(nsWindow, isVisible))
						result = (result is null ? "" : result + ", ") + name;
				}
				return result;
			}
		}

		[System.Runtime.InteropServices.DllImport(ObjCRuntime.Constants.ObjectiveCLibrary, EntryPoint = "objc_msgSend")]
		static unsafe extern IntPtr DiagPopup_IntPtr_objc_msgSend(IntPtr receiver, IntPtr selector);

		[System.Runtime.InteropServices.DllImport(ObjCRuntime.Constants.ObjectiveCLibrary, EntryPoint = "objc_msgSend")]
		[return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.I1)]
		static unsafe extern bool DiagPopup_bool_objc_msgSend(IntPtr receiver, IntPtr selector);

		[System.Runtime.InteropServices.DllImport(ObjCRuntime.Constants.ObjectiveCLibrary, EntryPoint = "object_getClass")]
		static unsafe extern IntPtr DiagPopup_object_getClass(IntPtr obj);
#endif

		Task SetupWindowForTests<THandler>(IWindow window, Func<Task> runTests, IMauiContext mauiContext = null)
		where THandler : class, IElementHandler
		{
			mauiContext ??= MauiContext;
			return InvokeOnMainThreadAsync(async () =>
			{
				IElementHandler windowHandler = null;
				try
				{
					windowHandler = window.ToHandler(mauiContext);
					await runTests.Invoke();
				}
				finally
				{
					var nativeWindow = windowHandler?.PlatformView as UIWindow ??
						mauiContext.Services.GetService<UIWindow>();

					if (windowHandler is WindowHandlerStub windowHandlerStub)
					{
						if (windowHandlerStub.IsDisconnected)
							await windowHandlerStub.FinishedDisconnecting;
					}

					if (windowHandler is not null)
					{
						if (window is Window controlsWindow && controlsWindow.Navigation.ModalStack.Count > 0)
						{
							for (int i = 0; i < controlsWindow.Navigation.ModalStack.Count; i++)
							{
								var page = controlsWindow.Navigation.ModalStack[i];
								if (page.Handler is IPlatformViewHandler pvh &&
									pvh.ViewController?.ParentViewController is ModalWrapper modal &&
									modal.PresentingViewController is not null)
								{
									await modal.PresentingViewController.DismissViewControllerAsync(false);
								}
							}
						}
					}

					if (windowHandler is WindowHandlerStub whs)
					{
						if (!whs.IsDisconnected)
							window.Handler.DisconnectHandler();

						await whs.FinishedDisconnecting;
					}
					else
						window.Handler?.DisconnectHandler();

					var vc =
						(window.Content?.Handler as IPlatformViewHandler)?
							.ViewController;

					vc?.RemoveFromParentViewController();
					vc?.View?.RemoveFromSuperview();

					var rootView = nativeWindow?.RootViewController;

					bool dangling = false;

					while (rootView?.PresentedViewController is not null)
					{
						dangling = true;
						await rootView.DismissViewControllerAsync(false);
					}

					Assert.False(dangling, "Test failed to cleanup modals");
				}
			});
		}

		internal ControlsModalWrapper GetModalWrapper(Page modalPage)
		{
			var pageVC = (modalPage.Handler as IPlatformViewHandler).ViewController;
			return (ControlsModalWrapper)pageVC.ParentViewController;
		}

		protected bool IsBackButtonVisible(IElementHandler handler)
		{
			var toolbar = GetPlatformToolbar(handler);
			return toolbar?.HasBackButton() ?? false;
		}

		protected bool IsNavigationBarVisible(IElementHandler handler)
		{
			var platformToolbar = GetPlatformToolbar(handler);
			return platformToolbar?.Window is not null;
		}

		protected object GetTitleView(IElementHandler handler)
		{
			var activeVC = GetVisibleViewController(handler);
			if (activeVC?.NavigationItem?.TitleView is
				ShellPageRendererTracker.TitleViewContainer tvc)
			{
				return tvc.Subviews[0];
			}

			return null;
		}

		UIViewController[] GetActiveChildViewControllers(IElementHandler handler)
		{
			if (handler.VirtualView is IWindow window)
			{
				handler = window.Content.Handler;
			}

			if (handler.VirtualView is Page page)
				handler = page.GetCurrentPage()?.Handler;

			if (handler is null)
				return Array.Empty<UIViewController>();

			var navControllerResponder = (handler.PlatformView as UIView).FindResponder<UINavigationController>();

			if (navControllerResponder?.ChildViewControllers is not null)
				return navControllerResponder.ChildViewControllers;

			var contentResponder = (handler.PlatformView as UIView).FindResponder<ContainerViewController>();

			if (contentResponder?.NavigationController is not null)
				return contentResponder.NavigationController.ChildViewControllers;

			return Array.Empty<UIViewController>();
		}

		UIViewController GetVisibleViewController(IElementHandler handler)
		{
			var vcs = GetActiveChildViewControllers(handler);
			if (vcs.Length == 0)
				return null;

			return vcs[vcs.Length - 1];
		}

		protected UINavigationBar GetPlatformToolbar(IElementHandler handler)
		{
			var visibleController = GetVisibleViewController(handler);

			if (visibleController is null)
				return null;

			if (visibleController is UINavigationController nc)
				return nc.NavigationBar;

			var navController = visibleController.NavigationController;

			if (navController?.NavigationBar is UINavigationBar bar)
				return bar;

			return null;
		}

		protected Size GetTitleViewExpectedSize(IElementHandler handler)
		{
			var titleContainer = GetPlatformToolbar(handler).FindDescendantView<UIView>(result =>
			{
				return result.Class.Name?.Contains("UINavigationBarTitleControl", StringComparison.OrdinalIgnoreCase) == true;
			});

			if (!OperatingSystem.IsIOSVersionAtLeast(16))
			{
				titleContainer = titleContainer ?? GetPlatformToolbar(handler).FindDescendantView<UIView>(result =>
				{
					return result.Class.Name?.Contains("TitleViewContainer", StringComparison.OrdinalIgnoreCase) == true;
				});
			}

			_ = titleContainer ?? throw new Exception("Unable to Locate TitleView Container");

			return new Size(titleContainer.Frame.Width, titleContainer.Frame.Height);
		}

		protected string GetToolbarTitle(IElementHandler handler)
		{
			var toolbar = GetPlatformToolbar(handler);
			return AssertionExtensions.GetToolbarTitle(toolbar);
		}

		protected string GetBackButtonText(IElementHandler handler)
		{
			var toolbar = GetPlatformToolbar(handler);
			return AssertionExtensions.GetBackButtonText(toolbar);
		}
	}
}
