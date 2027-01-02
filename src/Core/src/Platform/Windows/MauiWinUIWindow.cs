using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.LifecycleEvents;
using Microsoft.UI;
using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml.Media;
using Windows.Graphics;
using ViewManagement = Windows.UI.ViewManagement;

namespace Microsoft.Maui
{
	public class MauiWinUIWindow : UI.Xaml.Window, IPlatformSizeRestrictedWindow
	{
		static readonly SizeInt32 DefaultMinimumSize = new SizeInt32(0, 0);
		static readonly SizeInt32 DefaultMaximumSize = new SizeInt32(int.MaxValue, int.MaxValue);

		const int MF_POPUP = 0x0010;
		const int MF_SYSMENU = 0x2000;
		const int MNC_CLOSE = 1;

		readonly WindowMessageManager _windowManager;

		IntPtr _windowIcon;
		bool _enableResumeEvent;
		bool _isActivated;
		bool _processingActivation;
		Queue<UI.Xaml.WindowActivatedEventArgs>? _pendingActivationEvents;
		ViewManagement.UISettings _viewSettings;

		public MauiWinUIWindow()
		{
			_windowManager = WindowMessageManager.Get(this);
			_viewSettings = new ViewManagement.UISettings();

			Activated += OnActivated;
			Closed += OnClosedPrivate;
			VisibilityChanged += OnVisibilityChanged;

			// We set this to true by default so later on if it's
			// set to false we know the user toggled this to false 
			// and then we can react accordingly
			if (AppWindowTitleBar.IsCustomizationSupported())
			{
				var titleBar = this.GetAppWindow()?.TitleBar;

				if (titleBar is not null)
				{
					titleBar.ExtendsContentIntoTitleBar = true;
				}

				_viewSettings.ColorValuesChanged += ViewSettingsColorValuesChanged;
				SetTileBarButtonColors();
			}

			if (MicaController.IsSupported())
			{
				base.SystemBackdrop = new MicaBackdrop() { Kind = MicaKind.BaseAlt };
			}

			SubClassingWin32();
			SetIcon();
		}

		protected virtual void OnActivated(object sender, UI.Xaml.WindowActivatedEventArgs args)
		{
			if (_processingActivation)
			{
				(_pendingActivationEvents ??= new()).Enqueue(args);
				return;
			}

			_processingActivation = true;
			try
			{
				// Finish Resumed/Activated before processing native events raised by their callbacks.
				ProcessActivation(args);
				while (_pendingActivationEvents?.Count > 0)
					ProcessActivation(_pendingActivationEvents.Dequeue());
			}
			finally
			{
				_processingActivation = false;
				_pendingActivationEvents?.Clear();
			}
		}

		void ProcessActivation(UI.Xaml.WindowActivatedEventArgs args)
		{
			if (args.WindowActivationState != UI.Xaml.WindowActivationState.Deactivated)
			{
				// We have to track isActivated calls because WinUI will call OnActivated Twice
				// when maximizing a window
				// https://github.com/microsoft/microsoft-ui-xaml/issues/7343
				if (_isActivated)
				{
					return;
				}

				_isActivated = true;

				if (_enableResumeEvent)
				{
					Services?.InvokeLifecycleEvents<WindowsLifecycle.OnResumed>(del => del(this));
				}
				else
				{
					_enableResumeEvent = true;
				}
			}
			else if (args.WindowActivationState == UI.Xaml.WindowActivationState.Deactivated &&
				!_isActivated)
			{
				// Don't invoke deactivated event if we're not activated. It's possible we can
				// receive this event multiple times if we start a new child process and that 
				// process creates a new window
				return;
			}
			else
			{
				_isActivated = false;
			}

			Services?.InvokeLifecycleEvents<WindowsLifecycle.OnActivated>(del => del(this, args));
		}

		void OnClosedPrivate(object sender, UI.Xaml.WindowEventArgs args)
		{
			OnClosed(sender, args);

			Activated -= OnActivated;
			Closed -= OnClosedPrivate;
			VisibilityChanged -= OnVisibilityChanged;
			_viewSettings.ColorValuesChanged -= ViewSettingsColorValuesChanged;
			_windowManager.WindowMessage -= OnWindowMessage;

			if (_windowIcon != IntPtr.Zero)
			{
				unsafe
				{
					// SAFETY: _windowIcon was returned by ExtractAssociatedIcon, is owned by this window
					// and is cleared below, so it is destroyed exactly once.
					_ = DestroyIcon(_windowIcon);
				}
				_windowIcon = IntPtr.Zero;
			}

			Window = null;
		}

		protected virtual void OnClosed(object sender, UI.Xaml.WindowEventArgs args)
		{
			Services?.InvokeLifecycleEvents<WindowsLifecycle.OnClosed>(del => del(this, args));
		}

		protected virtual void OnVisibilityChanged(object sender, UI.Xaml.WindowVisibilityChangedEventArgs args)
		{
			Services?.InvokeLifecycleEvents<WindowsLifecycle.OnVisibilityChanged>(del => del(this, args));
		}

		public IntPtr WindowHandle => _windowManager.WindowHandle;

		void SubClassingWin32()
		{
			Services?.InvokeLifecycleEvents<WindowsLifecycle.OnPlatformWindowSubclassed>(
				del => del(this, new WindowsPlatformWindowSubclassedEventArgs(WindowHandle)));

			_windowManager.WindowMessage += OnWindowMessage;
		}

		void OnWindowMessage(object? sender, WindowMessageEventArgs e)
		{
			if (e.MessageId == PlatformMethods.MessageIds.WM_GETMINMAXINFO)
			{
				var win = this as IPlatformSizeRestrictedWindow;
				var minSize = win.MinimumSize;
				var maxSize = win.MaximumSize;

				var changedMinSize = minSize != DefaultMinimumSize;
				var changedMaxSize = maxSize != DefaultMaximumSize;

				if (changedMinSize || changedMaxSize)
				{
					PlatformMethods.MinMaxInfo rect;
					unsafe
					{
						// SAFETY: For WM_GETMINMAXINFO, Windows passes in LParam a pointer to a writable
						// MINMAXINFO that stays valid while the message is being handled.
						rect = Marshal.PtrToStructure<PlatformMethods.MinMaxInfo>(e.LParam);
					}

					if (changedMinSize)
					{
						var newMinSize = new PlatformMethods.POINT
						{
							X = Math.Max(minSize.Width, rect.MinTrackSize.X),
							Y = Math.Max(minSize.Height, rect.MinTrackSize.Y)
						};
						rect.MinTrackSize = newMinSize;
					}

					if (changedMaxSize)
					{
						var newMaxSize = new PlatformMethods.POINT
						{
							X = Math.Min(maxSize.Width, rect.MaxTrackSize.X),
							Y = Math.Min(maxSize.Height, rect.MaxTrackSize.Y)
						};
						rect.MaxTrackSize = newMaxSize;
					}

					unsafe
					{
						// SAFETY: LParam is the same MINMAXINFO buffer read above, still valid and writable
						// during this message. MinMaxInfo is blittable, so fDeleteOld frees nothing.
						Marshal.StructureToPtr(rect, e.LParam, true);
					}
				}
			}
			else if (e.MessageId == PlatformMethods.MessageIds.WM_STYLECHANGING)
			{
				if (e.WParam == (int)PlatformMethods.WindowLongFlags.GWL_STYLE)
				{
					PlatformMethods.STYLESTRUCT styleChange;
					unsafe
					{
						// SAFETY: For WM_STYLECHANGING, Windows passes in LParam a pointer to a STYLESTRUCT
						// that stays valid while the message is being handled.
						styleChange = Marshal.PtrToStructure<PlatformMethods.STYLESTRUCT>(e.LParam);
					}
					bool hasTitleBar = PlatformMethods.HasStyle(styleChange.StyleNew, PlatformMethods.WindowStyles.WS_CAPTIONANDSYSTEMMENU);

					var rootManager = Window?.Handler?.MauiContext?.GetNavigationRootManager();
					if (rootManager is not null)
					{
						rootManager?.SetTitleBarVisibility(hasTitleBar);
					}
				}
			}

			Services?.InvokeLifecycleEvents<WindowsLifecycle.OnPlatformMessage>(
				m => m.Invoke(this, new WindowsPlatformMessageEventArgs(e.Hwnd, e.MessageId, e.WParam, e.LParam)));
		}

		/// <summary>
		/// Default the Window Icon to the icon stored in the .exe, if any.
		/// 
		/// The Icon can be overridden by callers by calling SetIcon themselves.
		/// </summary>
		void SetIcon()
		{
			var processPath = Environment.ProcessPath;
			// ExtractAssociatedIcon may write back to the path buffer, which must hold MAX_PATH characters
			// including the null terminator, so longer paths cannot be passed to it.
			if (!string.IsNullOrEmpty(processPath) && processPath.Length < MaxPath)
			{
				var iconPath = new char[MaxPath];
				processPath.CopyTo(0, iconPath, 0, processPath.Length);
				ushort index = 0; // 0 = first icon in resources

				unsafe
				{
					// SAFETY: iconPath is a zero-initialized, null-terminated buffer of exactly MAX_PATH
					// characters, as ExtractAssociatedIconW requires for its in/out path parameter, and it
					// is pinned for the duration of the call. index is a WORD, matching the native WORD*.
					_windowIcon = ExtractAssociatedIcon(IntPtr.Zero, iconPath, ref index);
				}
				if (_windowIcon != IntPtr.Zero)
				{
					var appWindow = AppWindow.GetFromWindowId(Win32Interop.GetWindowIdFromWindow(WindowHandle));
					if (appWindow is not null)
					{
						var iconId = Win32Interop.GetIconIdFromIcon(_windowIcon);
						appWindow.SetIcon(iconId);
					}
				}
			}
		}

		void ViewSettingsColorValuesChanged(ViewManagement.UISettings sender, object args)
		{
			DispatcherQueue.TryEnqueue(SetTileBarButtonColors);
		}

		void SetTileBarButtonColors()
		{
			if (AppWindowTitleBar.IsCustomizationSupported())
			{
				var titleBar = this.GetAppWindow()?.TitleBar;

				if (titleBar is null)
				{
					return;
				}

				titleBar.ButtonBackgroundColor = Colors.Transparent;
				titleBar.ButtonInactiveBackgroundColor = Colors.Transparent;
			}
		}

		SizeInt32 IPlatformSizeRestrictedWindow.MinimumSize { get; set; } = DefaultMinimumSize;

		SizeInt32 IPlatformSizeRestrictedWindow.MaximumSize { get; set; } = DefaultMaximumSize;

		internal IWindow? Window { get; private set; }

		internal IServiceProvider? Services =>
			Window?.Handler?.GetServiceProvider() ??
			IPlatformApplication.Current?.Services;

		const int MaxPath = 260;

		/// <summary>
		/// HICON ExtractAssociatedIconW(HINSTANCE hInst, LPWSTR pszIconPath, WORD* piIcon).
		/// </summary>
		/// <safety>
		/// <paramref name="iconPath"/> must be a null-terminated buffer of at least MAX_PATH
		/// characters, because the function may overwrite it with the path of the file containing the icon.
		/// </safety>
		[DllImport("shell32.dll", EntryPoint = "ExtractAssociatedIconW", CharSet = CharSet.Unicode, ExactSpelling = true)]
		static unsafe extern IntPtr ExtractAssociatedIcon(IntPtr hInst, [In, Out] char[] iconPath, ref ushort index);

		/// <summary>BOOL DestroyIcon(HICON hIcon).</summary>
		/// <safety>
		/// <paramref name="hIcon"/> must be an icon handle owned by the caller that has not already been destroyed.
		/// </safety>
		[DllImport("user32.dll", SetLastError = true)]
		static unsafe extern int DestroyIcon(IntPtr hIcon);

		internal void SetWindow(IWindow window)
		{
			Window = window;
		}
	}

	interface IPlatformSizeRestrictedWindow
	{
		SizeInt32 MinimumSize { get; set; }

		SizeInt32 MaximumSize { get; set; }
	}
}
