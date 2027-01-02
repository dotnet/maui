using System;
using System.Collections;
using System.Reflection;
using System.Threading.Tasks;
using Android;
using Microsoft.Maui.ApplicationModel;
using Xunit;
using AndroidPermission = Android.Content.PM.Permission;

namespace Microsoft.Maui.Essentials.DeviceTests
{
	[Category("Permissions")]
	[Collection("AndroidPermissions")]
	public class Android_Permissions_Tests
	{
		[Fact]
		public void IsDeclaredInManifestIsCaseInsensitiveAndStableAcrossCalls()
		{
			const string declared = "ANDROID.PERMISSION.ACCESS_NETWORK_STATE";
			const string undeclared = "Microsoft.Maui.Essentials.DeviceTests.UndeclaredPermission";

			for (int i = 0; i < 3; i++)
			{
				Assert.True(Permissions.IsDeclaredInManifest(declared));
				Assert.False(Permissions.IsDeclaredInManifest(undeclared));
			}
		}

		[Fact]
		public void EnsureDeclaredSucceedsRepeatedlyAndKeepsThrowingForUndeclaredPermissions()
		{
			for (int i = 0; i < 3; i++)
			{
				Permissions.EnsureDeclared<Permissions.NetworkState>();
				Permissions.EnsureDeclared<Permissions.Vibrate>();
				Assert.Throws<PermissionException>(() => Permissions.EnsureDeclared<UndeclaredPermission>());
			}
		}

		[Fact]
		public async Task RequestAsync_FromBackgroundThread_ThrowsPermissionException()
		{
			var initialPendingRequestCount = GetPendingRequestCount();

			await Task.Run(async () =>
			{
				await Assert.ThrowsAsync<PermissionException>(
					() => Permissions.RequestAsync<TestRuntimePermission>()).ConfigureAwait(false);
			}).ConfigureAwait(false);

			Assert.Equal(initialPendingRequestCount, GetPendingRequestCount());
		}

		[Theory]
		[InlineData(false, false, PermissionStatus.Restricted, PermissionStatus.Restricted, 1)]
		[InlineData(true, false, PermissionStatus.Restricted, PermissionStatus.Denied, 2)]
		[InlineData(true, true, PermissionStatus.Granted, PermissionStatus.Granted, 1)]
		public async Task LocationRequestsUseDeclaredPermissions(bool declaresFineLocation, bool grantsFineLocation,
			PermissionStatus expectedRequestStatus, PermissionStatus expectedCheckStatus, int expectedRequestCount)
		{
			var permission = new TestLocationPermission(declaresFineLocation, grantsFineLocation);
			string[] expectedPermissions = declaresFineLocation
				? [Manifest.Permission.AccessCoarseLocation, Manifest.Permission.AccessFineLocation]
				: [Manifest.Permission.AccessCoarseLocation];

			Assert.Equal(PermissionStatus.Denied, await permission.CheckStatusAsync());
			Assert.Equal(expectedRequestStatus, await permission.RequestAsync());
			Assert.Equal(expectedPermissions, permission.RequestedPermissions);
			Assert.Equal(expectedCheckStatus, await permission.CheckStatusAsync());
			Assert.Equal(expectedRequestStatus, await permission.RequestAsync());
			Assert.Equal(expectedPermissions, permission.RequestedPermissions);
			Assert.Equal(expectedRequestCount, permission.RequestCount);
		}

		[Theory]
		[InlineData(true, true, PermissionStatus.Granted)]
		[InlineData(false, true, PermissionStatus.Restricted)]
		[InlineData(true, false, PermissionStatus.Denied)]
		[InlineData(false, false, PermissionStatus.Denied)]
		public async Task LocationRequestClassifiesAdditionalRuntimePermission(bool grantsFineLocation, bool grantsCamera,
			PermissionStatus expectedStatus)
		{
			var permission = new TestLocationPermission(true, grantsFineLocation, grantsCamera);

			Assert.Equal(expectedStatus, await permission.RequestAsync());
			Assert.Equal([Manifest.Permission.AccessCoarseLocation, Manifest.Permission.AccessFineLocation, Manifest.Permission.Camera],
				permission.RequestedPermissions);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task LocationPermissionWithoutRequirementsRemainsGranted(bool nullRequirements)
		{
			var permission = new LocationPermissionWithoutRequirements(nullRequirements);

			Assert.Equal(PermissionStatus.Granted, await permission.CheckStatusAsync());
			Assert.Equal(PermissionStatus.Granted, await permission.RequestAsync());
		}

		static int GetPendingRequestCount()
		{
			var permissionType = typeof(Permissions.BasePlatformPermission);
			var requestsField = permissionType.GetField("requests", BindingFlags.NonPublic | BindingFlags.Static);
			var lockerField = permissionType.GetField("locker", BindingFlags.NonPublic | BindingFlags.Static);

			Assert.NotNull(requestsField);
			Assert.NotNull(lockerField);

			var requests = (IDictionary)requestsField.GetValue(null);
			var locker = lockerField.GetValue(null);

			Assert.NotNull(requests);
			Assert.NotNull(locker);

			lock (locker)
			{
				return requests.Count;
			}
		}

		class LocationPermissionWithoutRequirements(bool nullRequirements) : Permissions.LocationWhenInUse
		{
			public override (string androidPermission, bool isRuntime)[] RequiredPermissions =>
				nullRequirements ? null! : [];

			protected override Task<Permissions.PermissionResult> DoRequest(string[] permissions) =>
				throw new InvalidOperationException("No runtime permission request was expected.");
		}

		public class TestRuntimePermission : Permissions.BasePlatformPermission
		{
			public override (string androidPermission, bool isRuntime)[] RequiredPermissions =>
				[(Manifest.Permission.Camera, true)];

			public override Task<PermissionStatus> CheckStatusAsync() =>
				Task.FromResult(PermissionStatus.Denied);
		}

		public class UndeclaredPermission : Permissions.BasePlatformPermission
		{
			public override (string androidPermission, bool isRuntime)[] RequiredPermissions =>
				[("Microsoft.Maui.Essentials.DeviceTests.UndeclaredPermission", false)];
		}
	}

	[CollectionDefinition("AndroidPermissions", DisableParallelization = true)]
	public class AndroidPermissionsCollection
	{
	}
}
