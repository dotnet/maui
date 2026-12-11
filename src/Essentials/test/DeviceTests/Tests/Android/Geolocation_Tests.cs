using System;
using System.Collections.Generic;
using System.Runtime.Versioning;
using System.Threading;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Devices.Sensors;
using Xunit;
using AndroidLocation = Android.Locations.Location;
using AndroidLocationManager = Android.Locations.LocationManager;
using ILocationListener = Android.Locations.ILocationListener;
using LocationRequestQuality = Android.Locations.LocationRequestQuality;

namespace Microsoft.Maui.Essentials.DeviceTests
{
	[Category("Geolocation")]
	public class Android_Geolocation_Tests
	{
		const string FusedProvider = "fused";

		public static IEnumerable<object[]> AccuracyDistances =>
			new[]
			{
				new object[] { GeolocationAccuracy.Lowest, 500f },
				new object[] { GeolocationAccuracy.Low, 500f },
				new object[] { GeolocationAccuracy.Default, 250f },
				new object[] { GeolocationAccuracy.Medium, 250f },
				new object[] { GeolocationAccuracy.High, 100f },
				new object[] { GeolocationAccuracy.Best, 50f },
			};

		public static IEnumerable<object[]> StandardProviderPreferences =>
			new[]
			{
				new object[] { GeolocationAccuracy.Lowest, AndroidLocationManager.NetworkProvider },
				new object[] { GeolocationAccuracy.Low, AndroidLocationManager.NetworkProvider },
				new object[] { GeolocationAccuracy.Default, AndroidLocationManager.NetworkProvider },
				new object[] { GeolocationAccuracy.Medium, AndroidLocationManager.NetworkProvider },
				new object[] { GeolocationAccuracy.High, AndroidLocationManager.GpsProvider },
				new object[] { GeolocationAccuracy.Best, AndroidLocationManager.GpsProvider },
			};

		[SupportedOSPlatform("android31.0")]
		public static IEnumerable<object[]> AccuracyQualities =>
			new[]
			{
				new object[] { GeolocationAccuracy.Lowest, LocationRequestQuality.LowPower },
				new object[] { GeolocationAccuracy.Low, LocationRequestQuality.LowPower },
				new object[] { GeolocationAccuracy.Default, LocationRequestQuality.BalancedPowerAccuracy },
				new object[] { GeolocationAccuracy.Medium, LocationRequestQuality.BalancedPowerAccuracy },
				new object[] { GeolocationAccuracy.High, LocationRequestQuality.HighAccuracy },
				new object[] { GeolocationAccuracy.Best, LocationRequestQuality.HighAccuracy },
			};

		[Theory]
		[MemberData(nameof(AccuracyDistances))]
		public void GetAccuracyDistance_ReturnsExpectedDistance(GeolocationAccuracy accuracy, float expectedDistance)
		{
			Assert.Equal(expectedDistance, GeolocationImplementation.GetAccuracyDistance(accuracy));
		}

		[Theory]
		[InlineData(PermissionStatus.Restricted, false, false, false, true)]
		[InlineData(PermissionStatus.Restricted, true, false, false, false)]
		[InlineData(PermissionStatus.Restricted, true, false, true, true)]
		[InlineData(PermissionStatus.Restricted, false, true, false, false)]
		[InlineData(PermissionStatus.Restricted, false, true, true, true)]
		[InlineData(PermissionStatus.Granted, false, false, false, false)]
		[InlineData(PermissionStatus.Granted, true, false, true, false)]
		public void SingleLocationListener_CompletesOnceOrKeepsBetterFallback(
			PermissionStatus status, bool hasTimeout, bool hasCallerCancellation, bool acceptBeforeTimeout, bool acceptsApproximateFix)
		{
			var timeout = hasTimeout ? TimeSpan.FromSeconds(20) : TimeSpan.Zero;
			using var callerCancellation = hasCallerCancellation ? new CancellationTokenSource() : null;
			var acceptApproximateFix = GeolocationImplementation.ShouldAcceptApproximateFix(
				status, timeout, callerCancellation?.Token ?? CancellationToken.None, acceptBeforeTimeout);
			using var listener = new SingleLocationListener(null, 50f, [], acceptApproximateFix);
			using var first = new AndroidLocation("test") { Accuracy = 2000f, Time = 1000 };
			using var better = new AndroidLocation("test") { Accuracy = 1000f, Time = 2000 };
			using var precise = new AndroidLocation("test") { Accuracy = 20f, Time = 3000 };
			var received = new List<AndroidLocation>();
			listener.LocationHandler = received.Add;

			var callbacks = (ILocationListener)listener;
			callbacks.OnLocationChanged(first);
			callbacks.OnLocationChanged(better);

			if (acceptsApproximateFix)
				Assert.Same(first, Assert.Single(received));
			else
			{
				Assert.Empty(received);
				Assert.Same(better, listener.BestLocation);
			}

			callbacks.OnLocationChanged(precise);
			Assert.Same(acceptsApproximateFix ? first : precise, Assert.Single(received));
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void ContinuousLocationListener_DeliversUpdatesAtAllowedAccuracy(bool reducedAccuracy)
		{
			using var listener = new ContinuousLocationListener(null, 50f, [], reducedAccuracy);
			using var first = new AndroidLocation("test") { Accuracy = 2000f };
			using var better = new AndroidLocation("test") { Accuracy = 1000f };
			using var precise = new AndroidLocation("test") { Accuracy = 20f };
			var received = new List<AndroidLocation>();
			listener.LocationHandler = received.Add;

			var callbacks = (ILocationListener)listener;
			callbacks.OnLocationChanged(first);
			callbacks.OnLocationChanged(better);
			callbacks.OnLocationChanged(precise);

			AndroidLocation[] expected = reducedAccuracy ? [first, better, precise] : [precise];
			Assert.Equal(expected, received);
		}

		[Theory]
		[MemberData(nameof(AccuracyQualities))]
		public void CreateLocationRequest_UsesQualityForAccuracy(GeolocationAccuracy accuracy, LocationRequestQuality expectedQuality)
		{
			if (!OperatingSystem.IsAndroidVersionAtLeast(31))
				return;

			var request = GeolocationImplementation.CreateLocationRequest(1000, 5, accuracy);

			Assert.Equal((int)expectedQuality, request.Quality);
			Assert.Equal(1000, request.IntervalMillis);
			Assert.Equal(1000, request.MinUpdateIntervalMillis);
			Assert.Equal(5f, request.MinUpdateDistanceMeters);
		}

		[Theory]
		[MemberData(nameof(StandardProviderPreferences))]
		public void SelectProvider_UsesAccuracyPreferenceWhenFusedIsUnavailable(GeolocationAccuracy accuracy, string expectedProvider)
		{
			var enabledProviders = new[] { AndroidLocationManager.GpsProvider, AndroidLocationManager.NetworkProvider };

			var provider = GeolocationImplementation.SelectProvider(enabledProviders, accuracy);

			Assert.Equal(expectedProvider, provider);
		}

		[Fact]
		public void SelectProvider_PrefersFusedProvider()
		{
			var enabledProviders = new[] { AndroidLocationManager.GpsProvider, AndroidLocationManager.NetworkProvider, FusedProvider };

			var provider = GeolocationImplementation.SelectProvider(enabledProviders, GeolocationAccuracy.Best);

			Assert.Equal(FusedProvider, provider);
		}

		[Fact]
		public void SelectProvider_FallsBackToFirstNonPassiveProvider()
		{
			var enabledProviders = new[] { AndroidLocationManager.PassiveProvider, "local_database", "custom" };

			var provider = GeolocationImplementation.SelectProvider(enabledProviders, GeolocationAccuracy.Default);

			Assert.Equal("custom", provider);
		}

		[Fact]
		public void SelectFallbackProvider_IgnoresPassiveAndLocalDatabaseProviders()
		{
			var enabledProviders = new[] { AndroidLocationManager.PassiveProvider, "local_database", "custom" };

			var provider = GeolocationImplementation.SelectFallbackProvider(enabledProviders);

			Assert.Equal("custom", provider);
		}

		[Theory]
		[InlineData(GeolocationAccuracy.Best, AndroidLocationManager.NetworkProvider)]
		[InlineData(GeolocationAccuracy.Lowest, AndroidLocationManager.GpsProvider)]
		public void SelectProvider_UsesAlternateStandardProvider(GeolocationAccuracy accuracy, string enabledProvider)
		{
			var provider = GeolocationImplementation.SelectProvider(new[] { enabledProvider }, accuracy);

			Assert.Equal(enabledProvider, provider);
		}

		[Fact]
		public void SelectProvider_ReturnsNullWhenOnlyIgnoredProvidersAreEnabled()
		{
			var enabledProviders = new[] { AndroidLocationManager.PassiveProvider, "local_database" };

			var provider = GeolocationImplementation.SelectProvider(enabledProviders, GeolocationAccuracy.Default);

			Assert.Null(provider);
		}

		[Fact]
		public void SelectProvider_ReturnsNullWhenProvidersAreUnavailable()
		{
			var provider = GeolocationImplementation.SelectProvider(null, GeolocationAccuracy.Default);

			Assert.Null(provider);
		}

		[Fact]
		public void GetProviders_UsesGpsAndNetworkForLegacySelection()
		{
			var allProviders = new[] { "custom", AndroidLocationManager.NetworkProvider, AndroidLocationManager.GpsProvider };

			var providers = GeolocationImplementation.GetProviders(allProviders, "custom", useExplicitProvider: false);

			Assert.Equal(new[] { AndroidLocationManager.GpsProvider, AndroidLocationManager.NetworkProvider }, providers);
		}

		[Theory]
		[InlineData(FusedProvider)]
		[InlineData(AndroidLocationManager.GpsProvider)]
		[InlineData(AndroidLocationManager.NetworkProvider)]
		public void GetProviders_UsesOnlyExplicitProvider(string selectedProvider)
		{
			var enabledProviders = new[] { FusedProvider, AndroidLocationManager.NetworkProvider, AndroidLocationManager.GpsProvider };

			var providers = GeolocationImplementation.GetProviders(enabledProviders, selectedProvider, useExplicitProvider: true);

			Assert.Equal(new[] { selectedProvider }, providers);
		}

		[Fact]
		public void GetProviders_UsesLegacyFallbackWhenStandardProvidersAreUnavailable()
		{
			var providers = GeolocationImplementation.GetProviders(new[] { "custom" }, "custom", useExplicitProvider: false);

			Assert.Equal(new[] { "custom" }, providers);
		}

		[Theory]
		[InlineData(FusedProvider)]
		[InlineData("custom")]
		public void GetProviders_UsesFallbackWhenStandardProvidersAreUnavailable(string fallbackProvider)
		{
			var providers = GeolocationImplementation.GetProviders(new[] { fallbackProvider }, fallbackProvider, useExplicitProvider: true);

			Assert.Equal(new[] { fallbackProvider }, providers);
		}

		[Fact]
		public void ToLocation_NoAltitude_UsesUnspecifiedReferenceSystem()
		{
			var androidLocation = new AndroidLocation("test");

			var location = androidLocation.ToLocation();

			Assert.Null(location.Altitude);
			Assert.Equal(AltitudeReferenceSystem.Unspecified, location.AltitudeReferenceSystem);
			Assert.Null(location.VerticalAccuracy);
		}

		[Fact]
		public void ToLocation_EllipsoidalAltitude_UsesEllipsoidReferenceSystem()
		{
			var androidLocation = new AndroidLocation("test")
			{
				Altitude = 123.45,
			};

			if (OperatingSystem.IsAndroidVersionAtLeast(26))
				androidLocation.VerticalAccuracyMeters = 5.0f;

			var location = androidLocation.ToLocation();

			Assert.Equal(123.45, location.Altitude);
			Assert.Equal(AltitudeReferenceSystem.Ellipsoid, location.AltitudeReferenceSystem);

			if (OperatingSystem.IsAndroidVersionAtLeast(26))
				Assert.Equal(5.0, location.VerticalAccuracy);
			else
				Assert.Null(location.VerticalAccuracy);
		}

		[Fact]
		public void ToLocation_MslAltitude_UsesGeoidReferenceSystem()
		{
			var androidLocation = new AndroidLocation("test")
			{
				Altitude = 123.45,
			};

			// Baseline: without MSL altitude set, we must get Ellipsoid on any API level.
			// This guarantees an assertion runs even on pre-34 devices so the test cannot
			// silently pass if the API-34 branch is accidentally taken or the fallback
			// regresses.
			var baseline = androidLocation.ToLocation();
			Assert.Equal(123.45, baseline.Altitude);
			Assert.Equal(AltitudeReferenceSystem.Ellipsoid, baseline.AltitudeReferenceSystem);

			// The remaining assertions exercise the API 34+ MSL path. MslAltitudeMeters is
			// only meaningful on API 34+, so below that we stop after validating the
			// fallback above.
			if (!OperatingSystem.IsAndroidVersionAtLeast(34))
				return;

			androidLocation.MslAltitudeMeters = 100.0;
			androidLocation.MslAltitudeAccuracyMeters = 2.5f;
			androidLocation.VerticalAccuracyMeters = 5.0f; // ellipsoidal accuracy, must NOT be surfaced

			var location = androidLocation.ToLocation();

			Assert.Equal(100.0, location.Altitude);
			Assert.Equal(AltitudeReferenceSystem.Geoid, location.AltitudeReferenceSystem);
			// VerticalAccuracy must be paired with the chosen altitude reference system,
			// so the MSL accuracy is used rather than the ellipsoidal one.
			Assert.Equal(2.5, location.VerticalAccuracy);
		}

		[Fact]
		public void ToLocation_MslAltitudeWithoutMslAccuracy_ReportsNullVerticalAccuracy()
		{
			var androidLocation = new AndroidLocation("test");

			// Baseline: a location with no altitude reports Unspecified on any API level.
			// This keeps the test meaningful on pre-34 devices instead of silently passing.
			var baseline = androidLocation.ToLocation();
			Assert.Null(baseline.Altitude);
			Assert.Equal(AltitudeReferenceSystem.Unspecified, baseline.AltitudeReferenceSystem);
			Assert.Null(baseline.VerticalAccuracy);

			if (!OperatingSystem.IsAndroidVersionAtLeast(34))
				return;

			// On API 34+, an MSL altitude without an MSL accuracy must NOT surface the
			// ellipsoidal VerticalAccuracyMeters — they describe a different reference system.
			androidLocation.MslAltitudeMeters = 100.0;
			androidLocation.VerticalAccuracyMeters = 5.0f;

			var location = androidLocation.ToLocation();

			Assert.Equal(100.0, location.Altitude);
			Assert.Equal(AltitudeReferenceSystem.Geoid, location.AltitudeReferenceSystem);
			Assert.Null(location.VerticalAccuracy);
		}

		[Fact]
		public void LocationCopyConstructor_PreservesAltitudeReferenceSystem()
		{
			var original = new Location(51.5, -0.1)
			{
				Altitude = 100.0,
				AltitudeReferenceSystem = AltitudeReferenceSystem.Geoid,
				VerticalAccuracy = 2.5
			};

			var copy = new Location(original);

			Assert.Equal(original.Altitude, copy.Altitude);
			Assert.Equal(original.AltitudeReferenceSystem, copy.AltitudeReferenceSystem);
			Assert.Equal(original.VerticalAccuracy, copy.VerticalAccuracy);
		}
	}
}
