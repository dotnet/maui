#nullable enable
using System;
using System.Diagnostics;
using System.Threading.Tasks;
using Android.App;
using Android.Content;
using Android.Content.Res;
using Android.Hardware.Display;
using Android.Runtime;
using Android.Util;
using Android.Views;
using Microsoft.Maui.ApplicationModel;

namespace Microsoft.Maui.Devices
{
	partial class DeviceDisplayImplementation
	{
		OrientationEventListener? orientationListener;

		protected override bool GetKeepScreenOn()
		{
			var window = ActivityStateManager.Default.GetCurrentActivity(true)?.Window;
			var flags = window?.Attributes?.Flags ?? 0;
			return flags.HasFlag(WindowManagerFlags.KeepScreenOn);
		}

		protected override void SetKeepScreenOn(bool keepScreenOn)
		{
			var window = ActivityStateManager.Default.GetCurrentActivity(true)?.Window;
			if (keepScreenOn)
				window?.AddFlags(WindowManagerFlags.KeepScreenOn);
			else
				window?.ClearFlags(WindowManagerFlags.KeepScreenOn);
		}

		// The default display, and the parts of its info that change only with the configuration. Reading them
		// creates several Java objects, and toolkits read MainDisplayInfo often (even while measuring), so
		// they're read once and read again only after a configuration change (rotation, density, size, ...).
		readonly object cacheLock = new();
		Display? cachedDisplay;
		ConfigurationMetrics? cachedMetrics;
		int cacheVersion;
		ConfigurationChangeListener? configurationListener;

		protected override DisplayInfo GetMainDisplayInfo()
		{
			var display = GetCachedDisplay();
			var metrics = GetConfigurationMetrics(display);

			// The rotation can change without a configuration change (a 180° turn), and the refresh rate changes
			// with the display mode, so they're read every time; reading them creates no Java objects.
			return new DisplayInfo(
				width: metrics.Width,
				height: metrics.Height,
				density: metrics.Density,
				orientation: metrics.Orientation,
				rotation: CalculateRotation(display),
				rate: display?.RefreshRate ?? 0);
		}

		/// <summary>
		/// Forgets the cached display info, so that it's read again when it's next used.
		/// </summary>
		internal void InvalidateMainDisplayInfo()
		{
			lock (cacheLock)
			{
				cachedMetrics = null;
				cacheVersion++;
			}
		}

		void OnConfigurationChanged()
		{
			InvalidateMainDisplayInfo();

			// The orientation listener reads the info only after the device turns, which may be before the
			// configuration changed, so the change is reported again with the new configuration.
			if (orientationListener is not null)
				OnMainDisplayInfoChanged();
		}

		Display? GetCachedDisplay()
		{
			var display = cachedDisplay;
			if (display is not null)
				return display;

			display = GetDefaultDisplay();
			lock (cacheLock)
			{
				if (cachedDisplay is null)
					cachedDisplay = display;
				else if (!ReferenceEquals(cachedDisplay, display))
					display?.Dispose();

				return cachedDisplay;
			}
		}

		ConfigurationMetrics GetConfigurationMetrics(Display? display)
		{
			int version;
			lock (cacheLock)
			{
				if (cachedMetrics is { } cached)
					return cached;

				version = cacheVersion;
				EnsureConfigurationListener();
			}

			var metrics = ReadConfigurationMetrics(display);

			lock (cacheLock)
			{
				// If the configuration changed while it was read, it may be stale, so it's read again next time.
				// Without a display there are no metrics to cache; the display is looked up again next time.
				if (version == cacheVersion && display is not null)
					cachedMetrics = metrics;
			}

			return metrics;
		}

		void EnsureConfigurationListener()
		{
			if (configurationListener is not null)
				return;

			try
			{
				configurationListener = new ConfigurationChangeListener(this);
				Application.Context.RegisterComponentCallbacks(configurationListener);
			}
			catch (Exception ex)
			{
				// Without the listener the info can't be invalidated, so it isn't cached.
				Debug.WriteLine($"Unable to listen for configuration changes: {ex}");
				configurationListener?.Dispose();
				configurationListener = null;
				cacheVersion++;
				return;
			}

			try
			{
				// The display's size can also change without a public configuration change.
				var displayManager = Application.Context.GetSystemService(Context.DisplayService) as DisplayManager;
				displayManager?.RegisterDisplayListener(configurationListener, new global::Android.OS.Handler(global::Android.OS.Looper.MainLooper!));
			}
			catch (Exception ex)
			{
				Debug.WriteLine($"Unable to listen for display changes: {ex}");
			}
		}

		static ConfigurationMetrics ReadConfigurationMetrics(Display? display)
		{
			using var displayMetrics = new DisplayMetrics();
#pragma warning disable CS0618 // Type or member is obsolete
#pragma warning disable CA1422 // Validate platform compatibility
#pragma warning disable CA1416 // Validate platform compatibility
			display?.GetRealMetrics(displayMetrics);
#pragma warning restore CS0618 // Type or member is obsolete
#pragma warning restore CA1422 // Validate platform compatibility
#pragma warning restore CA1416 // Validate platform compatibility

			return new ConfigurationMetrics(
				displayMetrics.WidthPixels,
				displayMetrics.HeightPixels,
				displayMetrics.Density,
				CalculateOrientation());
		}

		protected override void StartScreenMetricsListeners()
		{
			orientationListener = new Listener(Application.Context, OnMainDisplayInfoChanged);
			orientationListener.Enable();
		}

		protected override void StopScreenMetricsListeners()
		{
			orientationListener?.Disable();
			orientationListener?.Dispose();
			orientationListener = null;
		}

		static DisplayRotation CalculateRotation(Display? display) =>
			display?.Rotation switch
			{
				SurfaceOrientation.Rotation270 => DisplayRotation.Rotation270,
				SurfaceOrientation.Rotation180 => DisplayRotation.Rotation180,
				SurfaceOrientation.Rotation90 => DisplayRotation.Rotation90,
				SurfaceOrientation.Rotation0 => DisplayRotation.Rotation0,
				_ => DisplayRotation.Unknown,
			};

		static DisplayOrientation CalculateOrientation() =>
			Application.Context.Resources?.Configuration?.Orientation switch
			{
				Orientation.Landscape => DisplayOrientation.Landscape,
				Orientation.Portrait => DisplayOrientation.Portrait,
				Orientation.Square => DisplayOrientation.Portrait,
				_ => DisplayOrientation.Unknown
			};

		static Display? GetDefaultDisplay()
		{
			try
			{
				using var service = Application.Context.GetSystemService(Context.WindowService);
				using var windowManager = service?.JavaCast<IWindowManager>();
				return windowManager?.DefaultDisplay;
			}
			catch (Exception ex)
			{
				Debug.WriteLine($"Unable to get default display: {ex}");
				return null;
			}
		}

		readonly record struct ConfigurationMetrics(int Width, int Height, double Density, DisplayOrientation Orientation);

		sealed class ConfigurationChangeListener : Java.Lang.Object, IComponentCallbacks, DisplayManager.IDisplayListener
		{
			// The implementation is the static DeviceDisplay.Current, or one a test created.
			readonly WeakReference<DeviceDisplayImplementation> owner;

			internal ConfigurationChangeListener(DeviceDisplayImplementation owner) =>
				this.owner = new WeakReference<DeviceDisplayImplementation>(owner);

			public void OnConfigurationChanged(Configuration newConfig)
			{
				if (owner.TryGetTarget(out var implementation))
					implementation.OnConfigurationChanged();
			}

			public void OnLowMemory()
			{
			}

			public void OnDisplayChanged(int displayId)
			{
				if (displayId == Display.DefaultDisplay && owner.TryGetTarget(out var implementation))
					implementation.InvalidateMainDisplayInfo();
			}

			public void OnDisplayAdded(int displayId)
			{
			}

			public void OnDisplayRemoved(int displayId)
			{
			}
		}

		class Listener : OrientationEventListener
		{
			readonly Action onChanged;

			internal Listener(Context context, Action handler)
				: base(context) => onChanged = handler;

			public override async void OnOrientationChanged(int orientation)
			{
				await Task.Delay(500);
				onChanged();
			}
		}
	}
}
