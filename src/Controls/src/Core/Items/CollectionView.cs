using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;

namespace Microsoft.Maui.Controls
{
	/// <summary>A <see cref="Microsoft.Maui.Controls.SelectableItemsView"/> that presents a collection of items.</summary>
	/// <remarks>
	/// On Android, a UI-thread append may wait behind a background replacement until the pending changes are delivered.
	/// When using <see cref="ScrollAnchorMode.None"/> and <see cref="ItemsUpdatingScrollMode.KeepScrollOffset"/>,
	/// <c>AppContext.SetSwitch("Microsoft.Maui.RuntimeFeature.IsAndroidCollectionViewSynchronousAppendEnabled", true)</c>
	/// restores immediate lookup and insertion notification outside native layout when the queue contains only indexed background
	/// replacements in the same ungrouped collection or the same uniquely occurring group. Ungrouped collections can also
	/// use the switch with <see cref="ItemsUpdatingScrollMode.KeepItemsInView"/> and <see cref="ScrollAnchorMode.None"/>.
	/// The insertion notification then precedes those replacement notifications. With <see cref="ScrollAnchorMode.None"/>
	/// and <see cref="ItemsUpdatingScrollMode.KeepScrollOffset"/>, an indexed UI-thread replacement can precede disjoint
	/// indexed background edits when it doesn't change item count, its indices are unaffected, and native layout is not running.
	/// </remarks>
#if IOS || MACCATALYST
	[ElementHandler(typeof(Handlers.Items2.CollectionViewHandler2))]
#elif WINDOWS
	[CollectionViewHandler]
#else
	[ElementHandler(typeof(Handlers.Items.CollectionViewHandler))]
#endif
	public class CollectionView : ReorderableItemsView
	{
#if WINDOWS
		internal sealed class CollectionViewHandlerAttribute : ElementHandlerAttribute
		{
			[return: DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)]
			public override Type GetHandlerType()
			{
				if (RuntimeFeature.IsWindowsCollectionView2HandlerEnabled)
					return typeof(Handlers.Items2.CollectionViewHandler2);

				return typeof(Handlers.Items.CollectionViewHandler);
			}
		}
#endif
	}
}
