#nullable disable
using System;
using System.Collections.Generic;
using Foundation;

namespace Microsoft.Maui.Controls.Handlers.Items
{
	/// <summary>
	/// Caches the reuse identifiers an items view controller resolves for every dequeued cell, so
	/// scrolling doesn't build a reuse id string and marshal a new <see cref="NSString"/> per cell.
	/// The cached strings are identical to the uncached ones, so cell registration and reuse don't change.
	/// </summary>
	internal sealed class CellReuseIdCache
	{
		readonly Dictionary<(string CellTypeReuseId, bool IsHorizontal, int TemplateId), string> _templatedReuseIds = new();
		readonly HashSet<string> _registeredReuseIds = new(StringComparer.Ordinal);
		readonly Dictionary<string, NSString> _nativeReuseIds = new(StringComparer.Ordinal);
		readonly Dictionary<NSString, string> _managedReuseIds = new(ReferenceEqualityComparer.Instance);

		/// <summary>
		/// Returns the templated reuse id for the given key, creating it with <paramref name="createReuseId"/>
		/// and registering <paramref name="cellType"/> for it on <paramref name="collectionView"/> the first time.
		/// </summary>
		public string GetOrRegisterTemplatedReuseId(
			UIKit.UICollectionView collectionView,
			Type cellType,
			string cellTypeReuseId,
			bool isHorizontal,
			int templateId,
			Func<string, bool, int, string> createReuseId)
		{
			var key = (cellTypeReuseId, isHorizontal, templateId);
			if (!_templatedReuseIds.TryGetValue(key, out var reuseId))
			{
				reuseId = createReuseId(cellTypeReuseId, isHorizontal, templateId);
				_templatedReuseIds.Add(key, reuseId);

				if (_registeredReuseIds.Add(reuseId))
				{
					collectionView.RegisterClassForCell(cellType, GetNativeReuseId(reuseId));
				}
			}

			return reuseId;
		}

		/// <summary>
		/// Returns the managed string of a native reuse id, converting it only once per instance.
		/// </summary>
		public string GetManagedReuseId(NSString nativeReuseId)
		{
			if (!_managedReuseIds.TryGetValue(nativeReuseId, out var reuseId))
			{
				reuseId = nativeReuseId.ToString();
				_managedReuseIds.Add(nativeReuseId, reuseId);
				_nativeReuseIds.TryAdd(reuseId, nativeReuseId);
			}

			return reuseId;
		}

		/// <summary>
		/// Returns a native string for a reuse id, creating it only once per distinct value.
		/// </summary>
		public NSString GetNativeReuseId(string reuseId)
		{
			if (!_nativeReuseIds.TryGetValue(reuseId, out var nativeReuseId))
			{
				nativeReuseId = new NSString(reuseId);
				_nativeReuseIds.Add(reuseId, nativeReuseId);
			}

			return nativeReuseId;
		}
	}
}
