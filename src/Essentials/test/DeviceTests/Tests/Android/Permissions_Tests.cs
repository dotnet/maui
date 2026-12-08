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

		[Fact]
		public async Task CoarseOnlyLocationCanBeRequestedTwice()
		{
			var permission = new CoarseOnlyLocationPermission();

			for (var i = 0; i < 2; i++)
			{
				var status = await permission.RequestAsync();
				Assert.Equal(PermissionStatus.Restricted, status);
			}

			Assert.Equal(new[] { Manifest.Permission.AccessCoarseLocation }, permission.RequestedPermissions);
			Assert.Equal(1, permission.RequestCount);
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

		class CoarseOnlyLocationPermission : Permissions.LocationWhenInUse
		{
			bool coarseGranted;

			public int RequestCount { get; private set; }
			public string[] RequestedPermissions { get; private set; } = [];

			public override (string androidPermission, bool isRuntime)[] RequiredPermissions =>
				[(Manifest.Permission.AccessCoarseLocation, true)];

			protected override PermissionStatus DoCheck(string androidPermission) =>
				coarseGranted ? PermissionStatus.Granted : PermissionStatus.Denied;

			protected override Task<Permissions.PermissionResult> DoRequest(string[] permissions)
			{
				RequestedPermissions = permissions;
				RequestCount++;
				coarseGranted = true;
				return Task.FromResult(new Permissions.PermissionResult(permissions, [AndroidPermission.Granted]));
			}
		}
	}

	[CollectionDefinition("AndroidPermissions", DisableParallelization = true)]
	public class AndroidPermissionsCollection
	{
	}
}
