using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Android.App;
using Android.Content;
using Android.Net;
using Microsoft.Maui.ApplicationModel;
using Debug = System.Diagnostics.Debug;

namespace Microsoft.Maui.Networking
{
	partial class ConnectivityImplementation : IConnectivity
	{
		/// <summary>
		/// Unique identifier for the connectivity changed action on Android.
		/// </summary>
		public const string ConnectivityChangedAction = "com.maui.essentials.ESSENTIALS_CONNECTIVITY_CHANGED";
		static ConnectivityManager ConnectivityManager =>
			Application.Context.GetSystemService(Context.ConnectivityService) as ConnectivityManager;

		readonly object connectivityLock = new();
		ConnectivityBroadcastReceiver conectivityReceiver;
		EssentialsNetworkCallback networkCallback;

		void StartListeners()
		{
			Permissions.EnsureDeclared<Permissions.NetworkState>();

			if (OperatingSystem.IsAndroidVersionAtLeast(24))
			{
				RegisterNetworkCallback();
				return;
			}

#pragma warning disable CS0618 // Type or member is obsolete
			using var filter = new IntentFilter(ConnectivityManager.ConnectivityAction);
#pragma warning restore CS0618 // Type or member is obsolete
			conectivityReceiver = new ConnectivityBroadcastReceiver(OnConnectivityChanged);

			PlatformUtils.RegisterBroadcastReceiver(conectivityReceiver, filter);
		}

		void StopListeners()
		{
			if (OperatingSystem.IsAndroidVersionAtLeast(24))
			{
				UnregisterNetworkCallback();
				return;
			}

			if (conectivityReceiver == null)
			{
				return;
			}

			try
			{
				Application.Context.UnregisterReceiver(conectivityReceiver);
			}
			catch (Java.Lang.IllegalArgumentException)
			{
				Debug.WriteLine("Connectivity receiver already unregistered. Disposing of it.");
			}

			conectivityReceiver = null;
		}

		void RegisterNetworkCallback()
		{
			if (!OperatingSystem.IsAndroidVersionAtLeast(24))
			{
				return;
			}

			var manager = ConnectivityManager;
			if (manager == null)
			{
				return;
			}

			using var builder = new NetworkRequest.Builder();
			using var request = builder.Build();
			var callback = new EssentialsNetworkCallback(RefreshFromCallback);
			try
			{
				manager.RegisterNetworkCallback(request, callback);
			}
			catch
			{
				callback.Dispose();
				throw;
			}

			networkCallback = callback;
		}

		void UnregisterNetworkCallback()
		{
			if (!OperatingSystem.IsAndroidVersionAtLeast(24))
			{
				return;
			}

			var callback = networkCallback;
			if (callback == null)
			{
				return;
			}

			networkCallback = null;
			try
			{
				ConnectivityManager.UnregisterNetworkCallback(callback);
			}
			catch (Java.Lang.IllegalArgumentException)
			{
				Debug.WriteLine("Connectivity callback already unregistered.");
			}
		}

		sealed class EssentialsNetworkCallback(Action<EssentialsNetworkCallback> onChanged) : ConnectivityManager.NetworkCallback
		{
			int pending;

			public override void OnAvailable(Network network) =>
				ScheduleRefresh();

			public override void OnLost(Network network) =>
				ScheduleRefresh();

			public override void OnCapabilitiesChanged(Network network, NetworkCapabilities networkCapabilities) =>
				ScheduleRefresh();

			public override void OnUnavailable() =>
				ScheduleRefresh();

			public override void OnLinkPropertiesChanged(Network network, LinkProperties linkProperties) =>
				ScheduleRefresh();

			public override void OnLosing(Network network, int maxMsToLive) =>
				ScheduleRefresh();

			void ScheduleRefresh()
			{
				if (Interlocked.CompareExchange(ref pending, 1, 0) == 0)
					_ = RefreshAfterDelayAsync();
			}

			async Task RefreshAfterDelayAsync()
			{
				// The manager can still be settling when Android delivers the first callback.
				await Task.Delay(1500).ConfigureAwait(false);
				MainThread.BeginInvokeOnMainThread(() =>
				{
					Volatile.Write(ref pending, 0);
					onChanged(this);
				});
			}
		}

		void OnConnectivityChanged() =>
			MainThread.BeginInvokeOnMainThread(() => RefreshFromCallback(null));

		void RefreshFromCallback(EssentialsNetworkCallback callback)
		{
			EventHandler<ConnectivityChangedEventArgs> handlers;
			ConnectivityChangedEventArgs args;

			lock (connectivityLock)
			{
				if (!ReferenceEquals(networkCallback, callback) || ConnectivityChangedInternal is null)
					return;

				var profiles = new List<ConnectionProfile>();
				var access = GetNetworkAccess(profiles);
				if (currentAccess == access && currentProfiles.SequenceEqual(profiles))
					return;

				currentAccess = access;
				currentProfiles = profiles;
				handlers = ConnectivityChangedInternal;
				args = new ConnectivityChangedEventArgs(access, profiles.AsReadOnly());
			}

			handlers(null, args);
		}

		public NetworkAccess NetworkAccess => GetNetworkAccess(null);

		NetworkAccess GetNetworkAccess(List<ConnectionProfile> profiles)
		{
			Permissions.EnsureDeclared<Permissions.NetworkState>();

			try
			{
				var access = NetworkAccess.None;
				var manager = ConnectivityManager;

#pragma warning disable CA1422 // Validate platform compatibility
				var networks = manager.GetAllNetworks();
#pragma warning restore CA1422 // Validate platform compatibility

				if (networks.Length == 0 && !OperatingSystem.IsAndroidVersionAtLeast(23))
				{
					try
					{
						// Some API 21-22 devices return no networks; only the default network is available here.
#pragma warning disable CS0618 // Type or member is obsolete
						using var info = manager.ActiveNetworkInfo;
						if (info == null || !info.IsAvailable)
							return NetworkAccess.None;
						if (info.IsConnected)
							return NetworkAccess.Internet;
						return info.IsConnectedOrConnecting ? NetworkAccess.ConstrainedInternet : NetworkAccess.None;
#pragma warning restore CS0618 // Type or member is obsolete
					}
					catch (Exception ex)
					{
						Debug.WriteLine("Failed to query active network info: {0}", ex);
						return NetworkAccess.None;
					}
				}

				foreach (var network in networks)
				{
					using (network)
					{
						try
						{
							using var capabilities = manager.GetNetworkCapabilities(network);
							if (capabilities == null)
								continue;

							var networkAccess = NetworkAccess.Local;
							if (capabilities.HasCapability(NetCapability.Internet))
							{
								// Validation distinguishes usable internet from a captive portal.
								networkAccess = !OperatingSystem.IsAndroidVersionAtLeast(23) || capabilities.HasCapability(NetCapability.Validated)
									? NetworkAccess.Internet
									: NetworkAccess.ConstrainedInternet;
								profiles?.Add(GetConnectionTypeFromCapabilities(capabilities));
							}

							if (networkAccess > access)
								access = networkAccess;
						}
						catch (Exception ex)
						{
							Debug.WriteLine("Failed to get network capabilities: {0}", ex);
						}
					}
				}
				return access;
			}
			catch (Exception e)
			{
				Debug.WriteLine("Unable to get connected state - do you have ACCESS_NETWORK_STATE permission? - error: {0}", e);
				return NetworkAccess.Unknown;
			}
		}

		public IEnumerable<ConnectionProfile> ConnectionProfiles
		{
			get
			{
				Permissions.EnsureDeclared<Permissions.NetworkState>();

				var manager = ConnectivityManager;
#pragma warning disable CA1422 // Validate platform compatibility
				var networks = manager.GetAllNetworks();
#pragma warning restore CA1422 // Validate platform compatibility
				foreach (var network in networks)
				{
					NetworkCapabilities capabilities = null;
					try
					{
						capabilities = manager.GetNetworkCapabilities(network);
					}
					catch (Exception ex)
					{
						Debug.WriteLine("Failed to get network capabilities for profile: {0}", ex);
					}

					var p = ProcessNetworkCapabilities(capabilities);
					if (p.HasValue)
					{
						yield return p.Value;
					}
				}

				static ConnectionProfile? ProcessNetworkCapabilities(NetworkCapabilities capabilities)
				{
					if (capabilities == null)
					{
						return null;
					}

					// Only include networks that declare internet capability
					if (!capabilities.HasCapability(NetCapability.Internet))
					{
						return null;
					}

					return GetConnectionTypeFromCapabilities(capabilities);
				}
			}
		}

		internal static ConnectionProfile GetConnectionTypeFromCapabilities(NetworkCapabilities capabilities)
		{
			if (capabilities == null)
			{
				return ConnectionProfile.Unknown;
			}

			// A network may advertise multiple transports (e.g. WiFi + VPN).
			// We return the first "underlying" transport match, prioritising the
			// physical link type over overlay transports like VPN.
			if (capabilities.HasTransport(TransportType.Wifi))
			{
				return ConnectionProfile.WiFi;
			}

			if (capabilities.HasTransport(TransportType.Cellular))
			{
				return ConnectionProfile.Cellular;
			}

			if (capabilities.HasTransport(TransportType.Ethernet))
			{
				return ConnectionProfile.Ethernet;
			}

			if (capabilities.HasTransport(TransportType.Bluetooth))
			{
				return ConnectionProfile.Bluetooth;
			}

			return ConnectionProfile.Unknown;
		}

		internal static ConnectionProfile GetConnectionType(ConnectivityType connectivityType, string typeName)
		{
			switch (connectivityType)
			{
				case ConnectivityType.Ethernet:
					return ConnectionProfile.Ethernet;
				case ConnectivityType.Wifi:
					return ConnectionProfile.WiFi;
				case ConnectivityType.Bluetooth:
					return ConnectionProfile.Bluetooth;
				case ConnectivityType.Wimax:
				case ConnectivityType.Mobile:
				case ConnectivityType.MobileDun:
				case ConnectivityType.MobileHipri:
				case ConnectivityType.MobileMms:
					return ConnectionProfile.Cellular;
				case ConnectivityType.Dummy:
					return ConnectionProfile.Unknown;
				default:
					if (string.IsNullOrWhiteSpace(typeName))
					{
						return ConnectionProfile.Unknown;
					}

					if (typeName.Contains("mobile", StringComparison.OrdinalIgnoreCase))
					{
						return ConnectionProfile.Cellular;
					}

					if (typeName.Contains("wimax", StringComparison.OrdinalIgnoreCase))
					{
						return ConnectionProfile.Cellular;
					}

					if (typeName.Contains("wifi", StringComparison.OrdinalIgnoreCase))
					{
						return ConnectionProfile.WiFi;
					}

					if (typeName.Contains("ethernet", StringComparison.OrdinalIgnoreCase))
					{
						return ConnectionProfile.Ethernet;
					}

					if (typeName.Contains("bluetooth", StringComparison.OrdinalIgnoreCase))
					{
						return ConnectionProfile.Bluetooth;
					}

					return ConnectionProfile.Unknown;
			}
		}
	}

	[BroadcastReceiver(Enabled = true, Exported = false, Label = "Essentials Connectivity Broadcast Receiver")]
	class ConnectivityBroadcastReceiver : BroadcastReceiver
	{
		Action onChanged;

		/// <summary>
		/// Initializes a new instance of the <see cref="ConnectivityBroadcastReceiver"/> class.
		/// </summary>
		public ConnectivityBroadcastReceiver()
		{
		}

		/// <summary>
		/// Initializes a new instance of the <see cref="ConnectivityBroadcastReceiver"/> class.
		/// </summary>
		/// <param name="onChanged">The action that is triggered whenever the connectivity changes.</param>
		public ConnectivityBroadcastReceiver(Action onChanged) =>
			this.onChanged = onChanged;

		public override async void OnReceive(Context context, Intent intent)
		{
#pragma warning disable CS0618 // Type or member is obsolete
			if (intent.Action != ConnectivityManager.ConnectivityAction && intent.Action != ConnectivityImplementation.ConnectivityChangedAction)
#pragma warning restore CS0618 // Type or member is obsolete
			{
				return;
			}

			// await 1500ms to ensure that the the connection manager updates
			await Task.Delay(1500);
			onChanged?.Invoke();
		}
	}
}
