using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;

namespace Microsoft.Maui.Controls
{
	/// <summary>A <see cref="Microsoft.Maui.Controls.SelectableItemsView"/> that presents a collection of items.</summary>
	public class CollectionView : ReorderableItemsView
	{
#if ANDROID
		ConditionalWeakTable<View, View>? _recycledFooterViews;
		ConditionalWeakTable<IVisualTreeElement, View>? _recycledFooterRoots;

		internal void TrackRecycledFooter(View view)
		{
			(_recycledFooterViews ??= new()).GetValue(view, static footer => footer);
			PreserveUnboundRoot(view, ref _recycledFooterRoots);
		}

		internal void DisconnectRecycledFooters(Maui.ViewExtensions.HandlerDisconnectTraversal? traversal)
		{
			var footers = _recycledFooterViews;
			var roots = _recycledFooterRoots;
			_recycledFooterViews = null;
			_recycledFooterRoots = null;

			if (footers is null)
				return;

			foreach (var entry in footers)
			{
				var footer = entry.Key;
				if (footer.Parent is null && traversal?.Contains(footer) != true)
					footer.DisconnectHandlers();
			}

			GC.KeepAlive(roots);
		}
#endif
	}
}
