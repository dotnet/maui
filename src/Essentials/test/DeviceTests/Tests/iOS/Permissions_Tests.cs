using System;
using System.Threading.Tasks;
using CoreLocation;
using Microsoft.Maui.ApplicationModel;
using Xunit;

namespace Microsoft.Maui.Essentials.DeviceTests
{
	[Category("Permissions")]
	public class Permissions_iOS_Tests
	{
		[Fact]
		public Task ConcurrentLocationRequestsDoNotDisposeEachOthersManagers() =>
			MainThread.InvokeOnMainThreadAsync(VerifyConcurrentRequestsAsync);

		static async Task VerifyConcurrentRequestsAsync()
		{
			CLLocationManager firstManager = null;
			ICLLocationManagerDelegate firstDelegate = null;
			CLLocationManager secondManager = null;
			ICLLocationManagerDelegate secondDelegate = null;

			// Drive the delegates directly, without prompting or requiring system Location Services.
			var firstRequest = Permissions.LocationWhenInUse.RequestLocationCoreAsync(true, manager =>
			{
				firstManager = manager;
				firstDelegate = manager.Delegate;
			});
			var secondRequest = Permissions.LocationWhenInUse.RequestLocationCoreAsync(true, manager =>
			{
				secondManager = manager;
				secondDelegate = manager.Delegate;
			});

			try
			{
				Assert.NotNull(firstManager);
				Assert.NotNull(firstDelegate);
				Assert.NotNull(secondManager);
				Assert.NotNull(secondDelegate);
				Assert.NotSame(firstManager, secondManager);

				CompleteRequest(firstDelegate, firstManager);
				await firstRequest.WaitAsync(TimeSpan.FromSeconds(10));

				Assert.False(secondRequest.IsCompleted, "Completing the first request must not complete the second request.");
				Assert.True(secondManager.Handle != IntPtr.Zero, "Completing the first request must not dispose the second manager.");
				Assert.NotNull(secondManager.Delegate);

				CompleteRequest(secondDelegate, secondManager);
				await secondRequest.WaitAsync(TimeSpan.FromSeconds(10));
			}
			finally
			{
				if (!firstRequest.IsCompleted)
					CompleteRequest(firstDelegate, firstManager);
				if (!secondRequest.IsCompleted)
					CompleteRequest(secondDelegate, secondManager);
			}
		}

#pragma warning disable CA1422
		static void CompleteRequest(ICLLocationManagerDelegate del, CLLocationManager manager)
		{
			if (del is not null && manager is not null)
				del.AuthorizationChanged(manager, CLAuthorizationStatus.AuthorizedWhenInUse);
		}
#pragma warning restore CA1422
	}
}
