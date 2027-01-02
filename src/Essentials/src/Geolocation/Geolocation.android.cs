#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.Versioning;
using System.Threading;
using System.Threading.Tasks;
using Android.App;
using Android.Content;
using Android.Locations;
using Android.OS;
using AndroidX.Core.OS;
using Microsoft.Maui.ApplicationModel;
using AndroidLocation = Android.Locations.Location;
using LocationPower = Android.Locations.Power;

namespace Microsoft.Maui.Devices.Sensors
{
	partial class GeolocationImplementation : IGeolocation
	{
		const long twoMinutes = 120000;
		static readonly string[] ignoredProviders = new string[] { LocationManager.PassiveProvider, "local_database" };

		static ContinuousLocationListener? continuousListener;
		static List<string>? listeningProviders;

		static LocationManager? LocationManager =>
			Application.Context.GetSystemService(Context.LocationService) as LocationManager;

		/// <summary>
		/// Indicates if currently listening to location updates while the app is in foreground.
		/// </summary>
		public bool IsListeningForeground { get => continuousListener is not null; }

		public bool IsEnabled
		{
			get
			{
				if (LocationManager is null)
					return false;

				return OperatingSystem.IsAndroidVersionAtLeast(28)
					? LocationManager.IsLocationEnabled
					: LocationManager.IsProviderEnabled(LocationManager.GpsProvider) || LocationManager.IsProviderEnabled(LocationManager.NetworkProvider);
			}
		}

		public async Task<Location?> GetLastKnownLocationAsync()
		{
			if (LocationManager is null)
				throw new FeatureNotSupportedException("Android LocationManager is not available");

			await Permissions.EnsureGrantedOrRestrictedAsync<Permissions.LocationWhenInUse>();

			AndroidLocation? bestLocation = null;

			foreach (var provider in LocationManager.GetProviders(true))
			{
				var location = LocationManager.GetLastKnownLocation(provider);

				if (location is not null && IsBetterLocation(location, bestLocation))
					bestLocation = location;
			}

			return bestLocation?.ToLocation();
		}

		public async Task<Location?> GetLocationAsync(GeolocationRequest request, CancellationToken cancellationToken)
		{
			ArgumentNullException.ThrowIfNull(request);

			if (LocationManager is null)
				throw new FeatureNotSupportedException("Android LocationManager is not available");

			var permissionStatus = await Permissions.EnsureGrantedOrRestrictedAsync<Permissions.LocationWhenInUse>();

			var enabledProviders = LocationManager.GetProviders(true);
			if (!enabledProviders.Any(p => !ignoredProviders.Contains(p)))
				throw new FeatureNotEnabledException("Location services are not enabled on device.");

			// get the best possible provider for the requested accuracy
			var providerInfo = GetBestProvider(LocationManager, enabledProviders, request.DesiredAccuracy);

			// if no providers exist, we can't get a location
			// let's punt and try to get the last known location
			if (string.IsNullOrEmpty(providerInfo.Provider))
				return await GetLastKnownLocationAsync();

			var tcs = new TaskCompletionSource<AndroidLocation?>();

			var useExplicitProvider = OperatingSystem.IsAndroidVersionAtLeast(34);
			var availableProviders = useExplicitProvider ? enabledProviders : LocationManager.GetProviders(false);
			var providers = GetProviders(availableProviders, providerInfo.Provider, useExplicitProvider);

			var listener = new SingleLocationListener(LocationManager, providerInfo.Accuracy, providers,
				acceptApproximateFix: ShouldAcceptApproximateFix(permissionStatus, request.Timeout, cancellationToken,
					AppContext.TryGetSwitch("Microsoft.Maui.Essentials.Android.AcceptApproximateLocationBeforeTimeout", out var enabled) && enabled));
			listener.LocationHandler = HandleLocation;

			using var timeoutTokenSource = Utils.TimeoutTokenSource(cancellationToken, request.Timeout);
			using var cancellationRegistration = timeoutTokenSource.Token.Register(Cancel);

			// start getting location updates
			// make sure to use a thread with a looper
			var looper = Looper.MyLooper() ?? Looper.MainLooper;

			foreach (var provider in providers)
				RequestLocationUpdates(LocationManager, provider, 0, 0, request.DesiredAccuracy, listener, looper);

			var androidLocation = await tcs.Task;

			if (androidLocation is null)
				return null;

			return androidLocation.ToLocation();

			void HandleLocation(AndroidLocation location)
			{
				RemoveUpdates();
				tcs.TrySetResult(location);
			}

			void Cancel()
			{
				RemoveUpdates();
				tcs.TrySetResult(listener?.BestLocation);
			}

			void RemoveUpdates()
			{
				if (LocationManager is null)
					return;

				for (var i = 0; i < providers.Count; i++)
					LocationManager.RemoveUpdates(listener);
			}
		}

		internal static bool ShouldAcceptApproximateFix(PermissionStatus permissionStatus, TimeSpan timeout,
			CancellationToken cancellationToken, bool acceptBeforeTimeout) =>
			permissionStatus == PermissionStatus.Restricted &&
			(acceptBeforeTimeout || (timeout <= TimeSpan.Zero && !cancellationToken.CanBeCanceled));

		/// <summary>
		/// Starts listening to location updates using the <see cref="Geolocation.LocationChanged"/>
		/// event or the <see cref="Geolocation.ListeningFailed"/> event. Events may only sent when
		/// the app is in the foreground. Requests <see cref="Permissions.LocationWhenInUse"/>
		/// from the user.
		/// </summary>
		/// <exception cref="ArgumentNullException">Thrown when <paramref name="request"/> is <see langword="null"/>.</exception>
		/// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="request"/> contains a negative minimum time or distance.</exception>
		/// <exception cref="FeatureNotSupportedException">Thrown if listening is not supported on this platform.</exception>
		/// <exception cref="InvalidOperationException">Thrown if already listening and <see cref="IsListeningForeground"/> returns <see langword="true"/>.</exception>
		/// <param name="request">The listening request parameters to use.</param>
		/// <returns><see langword="true"/> when listening was started, or <see langword="false"/> when listening couldn't be started.</returns>
		public async Task<bool> StartListeningForegroundAsync(GeolocationListeningRequest request)
		{
			ValidateListeningRequest(request);

			if (LocationManager is null)
				throw new FeatureNotSupportedException("Android LocationManager is not available");

			if (IsListeningForeground)
				throw new InvalidOperationException("Already listening to location changes.");

			var permissionStatus = await Permissions.EnsureGrantedOrRestrictedAsync<Permissions.LocationWhenInUse>();

			var enabledProviders = LocationManager.GetProviders(true);
			if (!enabledProviders.Any(p => !ignoredProviders.Contains(p)))
				throw new FeatureNotEnabledException("Location services are not enabled on device.");

			// get the best possible provider for the requested accuracy
			var providerInfo = GetBestProvider(LocationManager, enabledProviders, request.DesiredAccuracy);

			// if no providers exist, we can't listen for locations
			if (string.IsNullOrEmpty(providerInfo.Provider))
				return false;

			var useExplicitProvider = OperatingSystem.IsAndroidVersionAtLeast(34);
			var availableProviders = useExplicitProvider ? enabledProviders : LocationManager.GetProviders(false);
			listeningProviders = GetProviders(availableProviders, providerInfo.Provider, useExplicitProvider);

			continuousListener = new ContinuousLocationListener(LocationManager, providerInfo.Accuracy, listeningProviders,
				reducedAccuracy: permissionStatus == PermissionStatus.Restricted);
			continuousListener.LocationHandler = HandleLocation;
			continuousListener.ErrorHandler = HandleError;

			// start getting location updates
			// make sure to use a thread with a looper
			var looper = Looper.MyLooper() ?? Looper.MainLooper;

			var minTimeMilliseconds = (long)request.MinimumTime.TotalMilliseconds;

			foreach (var provider in listeningProviders)
				RequestLocationUpdates(LocationManager, provider, minTimeMilliseconds, (float)request.MinimumDistance, request.DesiredAccuracy, continuousListener, looper);

			return true;

			void HandleLocation(AndroidLocation location)
			{
				OnLocationChanged(location.ToLocation());
			}

			void HandleError(GeolocationError geolocationError)
			{
				StopListeningForeground();
				OnLocationError(geolocationError);
			}
		}

		/// <summary>
		/// Stop listening for location updates when the app is in the foreground.
		/// Has no effect when not listening and <see cref="Geolocation.IsListeningForeground"/>
		/// is currently <see langword="false"/>.
		/// </summary>
		public void StopListeningForeground()
		{
			if (continuousListener is null)
				return;

			continuousListener.LocationHandler = null;
			continuousListener.ErrorHandler = null;

			if (listeningProviders is null ||
				LocationManager is null)
				return;

			for (var i = 0; i < listeningProviders.Count; i++)
			{
				LocationManager.RemoveUpdates(continuousListener);
			}

			continuousListener = null;
		}

		static (string? Provider, float Accuracy) GetBestProvider(LocationManager locationManager, IList<string> enabledProviders, GeolocationAccuracy accuracy)
		{
			var accuracyDistance = GetAccuracyDistance(accuracy);

			if (OperatingSystem.IsAndroidVersionAtLeast(34))
				return (SelectProvider(enabledProviders, accuracy), accuracyDistance);

			var criteria = new Criteria
			{
				BearingRequired = false,
				AltitudeRequired = false,
				SpeedRequired = false
			};

			switch (accuracy)
			{
				case GeolocationAccuracy.Lowest:
					criteria.Accuracy = Accuracy.NoRequirement;
					criteria.HorizontalAccuracy = Accuracy.NoRequirement;
					criteria.PowerRequirement = LocationPower.NoRequirement;
					break;
				case GeolocationAccuracy.Low:
					criteria.Accuracy = Accuracy.Coarse;
					criteria.HorizontalAccuracy = Accuracy.Low;
					criteria.PowerRequirement = LocationPower.Low;
					break;
				case GeolocationAccuracy.Default:
				case GeolocationAccuracy.Medium:
					criteria.Accuracy = Accuracy.Coarse;
					criteria.HorizontalAccuracy = Accuracy.Medium;
					criteria.PowerRequirement = LocationPower.Medium;
					break;
				case GeolocationAccuracy.High:
					criteria.Accuracy = Accuracy.Fine;
					criteria.HorizontalAccuracy = Accuracy.High;
					criteria.PowerRequirement = LocationPower.High;
					break;
				case GeolocationAccuracy.Best:
					criteria.Accuracy = Accuracy.Fine;
					criteria.HorizontalAccuracy = Accuracy.High;
					criteria.PowerRequirement = LocationPower.High;
					break;
			}

			var provider = locationManager.GetBestProvider(criteria, true) ?? SelectFallbackProvider(enabledProviders);

			return (provider, accuracyDistance);
		}

		// LocationManager.FusedProvider is annotated as API 31+, but some older devices already expose the "fused" provider.
		const string FusedProvider = "fused";

		internal static string? SelectProvider(IList<string>? enabledProviders, GeolocationAccuracy accuracy)
		{
			if (enabledProviders is null)
				return null;

			if (enabledProviders.Contains(FusedProvider))
				return FusedProvider;

			var preferredProvider = accuracy switch
			{
				GeolocationAccuracy.High or GeolocationAccuracy.Best => LocationManager.GpsProvider,
				_ => LocationManager.NetworkProvider,
			};
			var alternateProvider = preferredProvider == LocationManager.GpsProvider
				? LocationManager.NetworkProvider
				: LocationManager.GpsProvider;

			if (enabledProviders.Contains(preferredProvider))
				return preferredProvider;
			if (enabledProviders.Contains(alternateProvider))
				return alternateProvider;

			return SelectFallbackProvider(enabledProviders);
		}

		internal static string? SelectFallbackProvider(IList<string>? enabledProviders) =>
			enabledProviders?.FirstOrDefault(provider => !ignoredProviders.Contains(provider));

		internal static List<string> GetProviders(IList<string> availableProviders, string selectedProvider, bool useExplicitProvider)
		{
			if (useExplicitProvider)
				return new List<string> { selectedProvider };

			var providers = new List<string>();

			if (availableProviders.Contains(LocationManager.GpsProvider))
				providers.Add(LocationManager.GpsProvider);
			if (availableProviders.Contains(LocationManager.NetworkProvider))
				providers.Add(LocationManager.NetworkProvider);
			if (providers.Count == 0)
				providers.Add(selectedProvider);

			return providers;
		}

		static void RequestLocationUpdates(LocationManager locationManager, string provider, long minTimeMs, float minDistanceMeters, GeolocationAccuracy accuracy, ILocationListener listener, Looper? looper)
		{
			// The legacy overload registers every provider except gps as BALANCED, so the fused provider would never turn on GPS.
			if (OperatingSystem.IsAndroidVersionAtLeast(34) && looper is not null &&
				ExecutorCompat.Create(new Handler(looper)) is { } executor)
				locationManager.RequestLocationUpdates(provider, CreateLocationRequest(minTimeMs, minDistanceMeters, accuracy), executor, listener);
			else
				locationManager.RequestLocationUpdates(provider, minTimeMs, minDistanceMeters, listener, looper);
		}

		[SupportedOSPlatform("android31.0")]
		internal static LocationRequest CreateLocationRequest(long minTimeMs, float minDistanceMeters, GeolocationAccuracy accuracy)
		{
			var quality = accuracy switch
			{
				GeolocationAccuracy.Lowest or GeolocationAccuracy.Low => LocationRequestQuality.LowPower,
				GeolocationAccuracy.High or GeolocationAccuracy.Best => LocationRequestQuality.HighAccuracy,
				_ => LocationRequestQuality.BalancedPowerAccuracy,
			};

			// Same min update interval as the legacy overload, so updates don't arrive faster than minTimeMs.
			return new LocationRequest.Builder(minTimeMs)
				.SetQuality((int)quality)
				.SetMinUpdateIntervalMillis(minTimeMs)
				.SetMinUpdateDistanceMeters(minDistanceMeters)
				.Build();
		}

		internal static float GetAccuracyDistance(GeolocationAccuracy accuracy) =>
			accuracy switch
			{
				GeolocationAccuracy.Lowest or GeolocationAccuracy.Low => 500,
				GeolocationAccuracy.Default or GeolocationAccuracy.Medium => 250,
				GeolocationAccuracy.Best => 50,
				_ => 100,
			};

		internal static bool IsBetterLocation(AndroidLocation location, AndroidLocation? bestLocation)
		{
			if (bestLocation is null)
				return true;

			var timeDelta = location.Time - bestLocation.Time;

			var isSignificantlyNewer = timeDelta > twoMinutes;
			var isSignificantlyOlder = timeDelta < -twoMinutes;
			var isNewer = timeDelta > 0;

			if (isSignificantlyNewer)
				return true;

			if (isSignificantlyOlder)
				return false;

			var accuracyDelta = (int)(location.Accuracy - bestLocation.Accuracy);
			var isLessAccurate = accuracyDelta > 0;
			var isMoreAccurate = accuracyDelta < 0;
			var isSignificantlyLessAccurage = accuracyDelta > 200;

			var isFromSameProvider = location?.Provider?.Equals(bestLocation?.Provider, StringComparison.OrdinalIgnoreCase) ?? false;

			if (isMoreAccurate)
				return true;

			if (isNewer && !isLessAccurate)
				return true;

			if (isNewer && !isSignificantlyLessAccurage && isFromSameProvider)
				return true;

			return false;
		}
	}

	class SingleLocationListener : Java.Lang.Object, ILocationListener
	{
		readonly object locationSync = new object();

		float desiredAccuracy;

		readonly bool acceptApproximateFix;

		internal AndroidLocation? BestLocation { get; set; }

		HashSet<string> activeProviders = new HashSet<string>();

		bool wasRaised = false;

		internal Action<AndroidLocation>? LocationHandler { get; set; }

		internal SingleLocationListener(LocationManager? manager, float desiredAccuracy, IEnumerable<string> activeProviders, bool acceptApproximateFix)
		{
			this.desiredAccuracy = desiredAccuracy;
			this.acceptApproximateFix = acceptApproximateFix;

			this.activeProviders = new HashSet<string>(activeProviders);

			foreach (var provider in activeProviders)
			{
				var location = manager?.GetLastKnownLocation(provider);
				if (location is not null && GeolocationImplementation.IsBetterLocation(location, BestLocation))
					BestLocation = location;
			}
		}

		void ILocationListener.OnLocationChanged(AndroidLocation location)
		{
			// Approximate locations may never meet the requested accuracy.
			if (acceptApproximateFix || location.Accuracy <= desiredAccuracy)
			{
				if (wasRaised)
					return;

				wasRaised = true;

				LocationHandler?.Invoke(location);
				return;
			}

			lock (locationSync)
			{
				if (GeolocationImplementation.IsBetterLocation(location, BestLocation))
					BestLocation = location;
			}
		}

		void ILocationListener.OnProviderDisabled(string provider)
		{
			lock (activeProviders)
				activeProviders.Remove(provider);
		}

		void ILocationListener.OnProviderEnabled(string provider)
		{
			lock (activeProviders)
				activeProviders.Add(provider);
		}

		void ILocationListener.OnStatusChanged(string? provider, Availability status, Bundle? extras)
		{
			if (provider is null)
				return;

			switch (status)
			{
				case Availability.Available:
					((ILocationListener)this).OnProviderEnabled(provider);
					break;

				case Availability.OutOfService:
					((ILocationListener)this).OnProviderDisabled(provider);
					break;
			}
		}
	}

	class ContinuousLocationListener : Java.Lang.Object, ILocationListener
	{
		float desiredAccuracy;

		readonly bool reducedAccuracy;

		HashSet<string> activeProviders = new HashSet<string>();

		internal Action<AndroidLocation>? LocationHandler { get; set; }

		internal Action<GeolocationError>? ErrorHandler { get; set; }

		internal ContinuousLocationListener(LocationManager? manager, float desiredAccuracy, IEnumerable<string> providers, bool reducedAccuracy)
		{
			this.desiredAccuracy = desiredAccuracy;
			this.reducedAccuracy = reducedAccuracy;

			foreach (var provider in providers)
			{
				if (manager is not null && manager.IsProviderEnabled(provider))
					activeProviders.Add(provider);
			}
		}

		void ILocationListener.OnLocationChanged(AndroidLocation location)
		{
			if (reducedAccuracy || location.Accuracy <= desiredAccuracy)
			{
				LocationHandler?.Invoke(location);
				return;
			}
		}

		void ILocationListener.OnProviderDisabled(string provider)
		{
			lock (activeProviders)
			{
				if (activeProviders.Remove(provider) &&
					activeProviders.Count == 0)
					ErrorHandler?.Invoke(GeolocationError.PositionUnavailable);
			}
		}

		void ILocationListener.OnProviderEnabled(string provider)
		{
			lock (activeProviders)
				activeProviders.Add(provider);
		}

		void ILocationListener.OnStatusChanged(string? provider, Availability status, Bundle? extras)
		{
			if (provider is null)
				return;

			switch (status)
			{
				case Availability.Available:
					((ILocationListener)this).OnProviderEnabled(provider);
					break;

				case Availability.OutOfService:
					((ILocationListener)this).OnProviderDisabled(provider);
					break;
			}
		}
	}
}
