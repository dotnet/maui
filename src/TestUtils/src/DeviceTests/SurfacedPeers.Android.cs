using System;
using System.Collections.Generic;
using Java.Interop;

namespace Microsoft.Maui.DeviceTests
{
	/// <summary>
	/// Finds the managed Java peers that are currently registered, to check that code does not surface new ones.
	/// </summary>
	public static class SurfacedPeers
	{
		/// <summary>
		/// Gets the registered, valid peers that match <paramref name="predicate"/>.
		/// </summary>
		public static HashSet<IJavaPeerable> Get(Func<IJavaPeerable, bool> predicate)
		{
			var peers = new HashSet<IJavaPeerable>(ReferenceEqualityComparer.Instance);
			foreach (var entry in JniEnvironment.Runtime.ValueManager.GetSurfacedPeers())
			{
				if (entry.SurfacedPeer.TryGetTarget(out var peer) &&
					peer.PeerReference.IsValid &&
					predicate(peer))
				{
					peers.Add(peer);
				}
			}

			return peers;
		}

		/// <summary>
		/// Gets the registered, valid peers of type <typeparamref name="T"/>.
		/// </summary>
		public static HashSet<IJavaPeerable> Get<T>() => Get(static peer => peer is T);

		/// <summary>
		/// Gets the peers that match <paramref name="predicate"/> and are registered after <paramref name="action"/>
		/// runs but were not before.
		/// </summary>
		public static HashSet<IJavaPeerable> CreatedBy(Action action, Func<IJavaPeerable, bool> predicate)
		{
			var existing = Get(predicate);
			action();
			var created = Get(predicate);
			created.ExceptWith(existing);
			return created;
		}

		/// <summary>
		/// Gets the peers of type <typeparamref name="T"/> that are registered after <paramref name="action"/>
		/// runs but were not before.
		/// </summary>
		public static HashSet<IJavaPeerable> CreatedBy<T>(Action action) => CreatedBy(action, static peer => peer is T);
	}
}
