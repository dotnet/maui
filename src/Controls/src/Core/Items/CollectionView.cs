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
	/// On Android, an observable <c>IEnumerable</c> that does not implement <c>IList</c> is normally read from an adapter
	/// snapshot. Earlier source event subscribers can therefore see the previous adapter count.
	/// Set <c>AppContext.SetSwitch("Microsoft.Maui.RuntimeFeature.IsAndroidCollectionViewLiveEnumerableEnabled", true)</c>
	/// before attaching the handler to restore live reads. With this switch, avoid mutating the source during native
	/// RecyclerView layout, since the adapter no longer defers those changes.
	/// An observable grouped root still uses staged membership, even when it implements <c>IList</c> or the live
	/// enumerable switch is set. A source event subscriber registered before the handler can see the previous group
	/// through the adapter until the handler receives and applies the change.
	/// Set <c>AppContext.SetSwitch("Microsoft.Maui.RuntimeFeature.IsAndroidCollectionViewLiveGroupedRootLookupEnabled", true)</c>
	/// before attaching the handler to restore live adapter <c>GetGroup</c>, <c>GetPositionForItem</c> for group
	/// objects, group header/footer item reads and immediate <c>ScrollToGroup</c> target lookup for observable <c>IList</c> roots
	/// on the UI thread outside native layout when no changes or selections are pending. With this switch, mutate
	/// the root only on the UI thread. Other adapter reads and notifications still use the staged membership.
	///
	/// On Android, a UI-thread insertion may wait behind a background replacement until the pending changes are delivered.
	/// When using <see cref="ScrollAnchorMode.None"/> with <see cref="ItemsUpdatingScrollMode.KeepScrollOffset"/>
	/// or <see cref="ItemsUpdatingScrollMode.KeepItemsInView"/>,
	/// <c>AppContext.SetSwitch("Microsoft.Maui.RuntimeFeature.IsAndroidCollectionViewSynchronousAppendEnabled", true)</c>
	/// restores immediate lookup and insertion notification outside native layout when the queue contains only indexed background
	/// replacements in the same ungrouped collection or the same uniquely occurring group and the insertion is at the
	/// end or after every queued replacement range.
	/// In an ungrouped collection with <see cref="ItemsUpdatingScrollMode.KeepScrollOffset"/>, this also applies
	/// to a tail append from an adapter observer during a background insertion or indexed replacement notification,
	/// while the only pending changes are indexed replacements in the same collection.
	/// Register the observer before attaching the adapter so RecyclerView receives the original notification
	/// before the nested insertion.
	/// With no anchor in any of the three scroll modes, this switch also lets a tail append
	/// in an ungrouped <c>IList</c> or a uniquely occurring <c>IList</c> group precede pending indexed moves
	/// and replacements in that list.
	/// This also applies to an ungrouped <c>IList</c> or a uniquely occurring <c>IList</c> group with
	/// <see cref="ScrollAnchorMode.Start"/>, <see cref="ScrollAnchorMode.End"/>, or both,
	/// <see cref="ItemsUpdatingScrollMode.KeepScrollOffset"/>, and no footer. A collection header can be present.
	/// This also works with <see cref="ItemsUpdatingScrollMode.KeepItemsInView"/> under the same conditions.
	/// A start- or end-anchored ungrouped list may have a footer instead of a header.
	/// In <see cref="ItemsUpdatingScrollMode.KeepItemsInView"/>, a start- or end-anchored ungrouped list or uniquely
	/// occurring group may have a fixed collection footer and an optional fixed collection header, without templates.
	/// In <see cref="ItemsUpdatingScrollMode.KeepScrollOffset"/>, a start- or end-anchored ungrouped list can
	/// also have both a fixed collection header and a fixed collection footer.
	/// An append to a uniquely occurring group can also precede indexed background replacements in other
	/// uniquely occurring groups when no other changes are pending. This also applies with a start or end anchor enabled
	/// in all three scroll modes.
	/// With no anchor in any of the three scroll modes, a tail append to a uniquely occurring <c>IList</c> group
	/// can precede pending indexed moves and replacements confined to other uniquely occurring groups.
	/// This also applies with a start or end anchor, no footer, and either
	/// <see cref="ItemsUpdatingScrollMode.KeepScrollOffset"/> or <see cref="ItemsUpdatingScrollMode.KeepItemsInView"/>,
	/// with the same fixed-footer exception in <see cref="ItemsUpdatingScrollMode.KeepItemsInView"/> described above.
	/// In all three scroll modes with this anchor mode, the switch also lets an append of new list groups to the root precede indexed
	/// background replacements in one or more uniquely occurring child groups, provided the append does not repeat
	/// any of those groups.
	/// This root append compatibility also applies with a start or end anchor enabled.
	/// With the same anchor mode, the switch also restores synchronous insertions after every queued replacement
	/// range in <see cref="ItemsUpdatingScrollMode.KeepLastItemInView"/> in an ungrouped collection or a
	/// uniquely occurring group.
	/// The insertion notification then precedes those replacement notifications. Outside native layout and with the
	/// same anchor mode, an indexed UI-thread replacement can precede disjoint indexed background edits when it doesn't
	/// change item count and its indices are unaffected. This applies with <see cref="ItemsUpdatingScrollMode.KeepScrollOffset"/>
	/// or with <see cref="ItemsUpdatingScrollMode.KeepItemsInView"/> for ungrouped collections or uniquely occurring
	/// groups. In a uniquely occurring group with <see cref="ItemsUpdatingScrollMode.KeepItemsInView"/>,
	/// a replacement can precede disjoint indexed background replacements or trailing insertions in the same group.
	/// With a start or end anchor enabled, the synchronous append switch also lets an indexed replacement in a
	/// uniquely occurring group precede indexed background replacements in other uniquely occurring groups.
	/// With either or both anchors and <see cref="ItemsUpdatingScrollMode.KeepScrollOffset"/>, it also lets an
	/// ungrouped indexed replacement precede a disjoint background tail insertion when no scroll is pending.
	/// In an ungrouped <c>IList</c> with no header or footer, it also lets the replacement precede
	/// queued indexed removals after the replaced range and disjoint indexed replacements.
	/// With either or both anchors, it also lets an indexed replacement in an ungrouped <c>IList</c> or a uniquely
	/// occurring <c>IList</c> group precede disjoint indexed moves and replacements in the same list with
	/// <see cref="ItemsUpdatingScrollMode.KeepScrollOffset"/> or <see cref="ItemsUpdatingScrollMode.KeepItemsInView"/>,
	/// no header or footer, and no pending selection or scroll. An ungrouped list with only
	/// <see cref="ScrollAnchorMode.Start"/> or only <see cref="ScrollAnchorMode.End"/> may have a fixed
	/// collection header or footer without templates in either scroll mode.
	/// Without the switch, the replacement waits behind queued moves in these anchored configurations.
	/// In either scroll mode, an ungrouped UI-thread move can also precede indexed background replacements and
	/// insertions that don't affect the moved range. In <see cref="ItemsUpdatingScrollMode.KeepScrollOffset"/>,
	/// a move in an ungrouped <c>IList</c> or within a uniquely occurring <c>IList</c> group can also precede
	/// queued disjoint indexed moves and replacements in the same list.
	/// In an ungrouped <c>IList</c> with <see cref="ScrollAnchorMode.None"/> and
	/// <see cref="ItemsUpdatingScrollMode.KeepItemsInView"/> or <see cref="ItemsUpdatingScrollMode.KeepLastItemInView"/>,
	/// a UI-thread move normally waits behind pending background moves, delaying the adapter lookup and notification.
	/// Set <c>AppContext.SetSwitch("Microsoft.Maui.RuntimeFeature.IsAndroidCollectionViewSynchronousMoveEnabled", true)</c>
	/// to restore immediate delivery outside native layout when the queue contains only indexed background moves
	/// and replacements disjoint from the moved range in the same list.
	/// An indexed UI-thread move in a grouped <c>IList</c> root normally waits behind pending child replacements.
	/// With <see cref="ScrollAnchorMode.None"/> in any of the three scroll modes, the same switch restores immediate root order for
	/// lookup outside native layout when the root contains only groups and the queue contains only indexed
	/// background replacements in one uniquely occurring group. Fixed collection headers, fixed or templated
	/// collection footers, and group header and footer templates are supported. There must be no pending
	/// selection or pending scroll.
	/// The child replacements still arrive separately.
	/// With a start or end anchor enabled in any of the three scroll modes, a move in an ungrouped <c>IList</c>
	/// or a uniquely occurring <c>IList</c> group normally waits behind background moves in the same list.
	/// The switch restores immediate lookup and notification when only disjoint indexed moves and replacements are queued.
	/// In an ungrouped <c>IList</c> with either or both anchors,
	/// <see cref="ItemsUpdatingScrollMode.KeepScrollOffset"/>, and no header or footer, it also lets a move
	/// precede a queued tail insertion or queued indexed removals after the moved range, together with disjoint indexed replacements.
	/// Without an anchor, the timing change and switch in <see cref="ItemsUpdatingScrollMode.KeepItemsInView"/>
	/// and <see cref="ItemsUpdatingScrollMode.KeepLastItemInView"/> also apply to a move within a uniquely occurring
	/// <c>IList</c> group. In an ungrouped <c>IList</c> or a uniquely occurring <c>IList</c> group
	/// with <see cref="ItemsUpdatingScrollMode.KeepItemsInView"/>,
	/// a move normally also waits behind queued trailing removals. The switch restores immediate delivery when
	/// those removals do not shift the moved range. This also applies to an ungrouped <c>IList</c> or a uniquely occurring <c>IList</c> group
	/// with <see cref="ItemsUpdatingScrollMode.KeepLastItemInView"/>.
	/// In these two scroll modes, the switch also permits a move in a uniquely occurring <c>IList</c> group
	/// to precede indexed background replacements in another uniquely occurring group when no other changes are pending.
	/// With a start or end anchor enabled in any of the three scroll modes, the switch similarly restores immediate
	/// lookup and notification when only indexed replacements in one other uniquely occurring group are pending.
	/// In <see cref="ItemsUpdatingScrollMode.KeepLastItemInView"/>, an automatic scroll may then run against the
	/// intermediate order before the pending moves are applied.
	/// With <see cref="ItemsUpdatingScrollMode.KeepScrollOffset"/>, <see cref="ItemsUpdatingScrollMode.KeepItemsInView"/>,
	/// or <see cref="ItemsUpdatingScrollMode.KeepLastItemInView"/>, disjoint replacements can also run immediately
	/// when all queued changes are indexed background replacements in other occurrences of the same group or in the group itself.
	/// In either scroll mode, a UI-thread move within a uniquely occurring group can also precede indexed background
	/// replacements and insertions in that group that don't affect the moved range.
	/// In either scroll mode, an indexed removal in an ungrouped collection or uniquely occurring group outside native layout
	/// can precede pending indexed background replacements entirely before the removed range.
	/// With <see cref="ScrollAnchorMode.None"/> and <see cref="ItemsUpdatingScrollMode.KeepScrollOffset"/>
	/// or <see cref="ItemsUpdatingScrollMode.KeepItemsInView"/>,
	/// a removal from an ungrouped <c>IList</c> or a uniquely occurring <c>IList</c> group can also precede indexed
	/// background moves and replacements in the same list confined to the items before the removed range.
	/// A tail removal can also precede such edits in an ungrouped <c>IList</c> or a uniquely occurring <c>IList</c> group with
	/// <see cref="ItemsUpdatingScrollMode.KeepLastItemInView"/>.
	/// With <see cref="ScrollAnchorMode.Start"/>, <see cref="ScrollAnchorMode.End"/>, or both,
	/// <see cref="ItemsUpdatingScrollMode.KeepScrollOffset"/>, and no header or
	/// footer, a tail removal from an ungrouped <c>IList</c> can precede those same edits.
	/// With <see cref="ItemsUpdatingScrollMode.KeepItemsInView"/>, the synchronous move switch enables
	/// this same anchored tail removal.
	/// In both scroll modes, the synchronous move switch also enables
	/// anchored tail removal within a uniquely occurring <c>IList</c> group when the pending edits are confined to items
	/// before the removal in that group or to other uniquely occurring groups.
	/// Without the switch, the removal waits behind queued moves in these
	/// anchored configurations.
	/// With <see cref="ItemsUpdatingScrollMode.KeepScrollOffset"/> and no anchor, an adapter observer can remove a later
	/// range from an ungrouped <c>IList</c> during an indexed background replacement if the current and queued replacements
	/// are all before the removal. Register the observer before attaching the adapter so RecyclerView sees the original notification first.
	/// With no anchor and <see cref="ItemsUpdatingScrollMode.KeepScrollOffset"/> or
	/// <see cref="ItemsUpdatingScrollMode.KeepItemsInView"/>, a removal from a uniquely occurring <c>IList</c>
	/// group can also update the adapter count and lookup immediately outside native layout when only indexed
	/// moves and replacements in other uniquely occurring groups are queued.
	/// With <see cref="ItemsUpdatingScrollMode.KeepLastItemInView"/>, this also applies to a tail removal within the group.
	/// The removal notification then precedes those notifications. A pending selection or scroll can still defer it.
	/// With <see cref="ScrollAnchorMode.None"/> in any of the three scroll modes, an indexed removal from a grouped
	/// <c>IList</c> root can also run immediately outside native layout when the only pending changes are indexed
	/// background replacements in one uniquely occurring group that survives the removal.
	/// Other removals may wait behind pending changes,
	/// delaying adapter lookup updates and removal notifications until delivery.
	/// With <see cref="ScrollAnchorMode.None"/> in any of the three scroll modes, a removal from a uniquely occurring <c>IList</c>
	/// group can also precede indexed background replacements in other uniquely occurring groups because their
	/// adapter positions are calculated at delivery. With a start or end anchor, this applies by default in
	/// <see cref="ItemsUpdatingScrollMode.KeepScrollOffset"/>; the synchronous append switch extends it to
	/// <see cref="ItemsUpdatingScrollMode.KeepItemsInView"/> and <see cref="ItemsUpdatingScrollMode.KeepLastItemInView"/>.
	/// With <see cref="ItemsUpdatingScrollMode.KeepLastItemInView"/> and <see cref="ScrollAnchorMode.None"/>,
	/// an indexed replacement outside native layout in an ungrouped collection or uniquely occurring group can
	/// precede disjoint indexed background replacements and trailing insertions in the same collection.
	/// A replacement in a uniquely occurring group can also precede disjoint indexed background replacements in
	/// other uniquely occurring groups when no other changes are pending.
	/// In an ungrouped <c>IList</c>, a replacement in this mode can also precede disjoint indexed background moves
	/// when no indexed insertions or removals are pending.
	/// A move in an ungrouped collection or uniquely occurring group can also precede indexed background
	/// replacements outside the moved range and insertions after it in the same collection.
	/// With <see cref="ScrollAnchorMode.None"/> and <see cref="ItemsUpdatingScrollMode.KeepScrollOffset"/>,
	/// a replacement in a uniquely occurring group can precede indexed insertions or removals in another group
	/// if all its occurrences are later and cannot shift the replacement's adapter position.
	/// In that scroll mode, an indexed move in a uniquely occurring <c>IList</c> group can precede a trailing
	/// removal in that group or replacements in another uniquely occurring group.
	/// With <see cref="ScrollAnchorMode.None"/>, a uniquely occurring <c>IList</c> group can replace a range
	/// not affected by queued indexed moves in the same or another uniquely occurring group in all three modes.
	/// With <see cref="ScrollAnchorMode.Start"/>, <see cref="ScrollAnchorMode.End"/>, or both, the same switch
	/// lets an indexed replacement outside native layout precede disjoint background replacements in the same
	/// ungrouped collection or uniquely occurring group. In <see cref="ItemsUpdatingScrollMode.KeepLastItemInView"/>,
	/// this grouped replacement compatibility applies to <c>IList</c> groups. In these anchor modes with
	/// <see cref="ItemsUpdatingScrollMode.KeepScrollOffset"/> or <see cref="ItemsUpdatingScrollMode.KeepItemsInView"/>,
	/// it also restores synchronous tail appends when the pending replacements are in the same ungrouped
	/// collection or uniquely occurring group. With <see cref="ItemsUpdatingScrollMode.KeepLastItemInView"/>,
	/// it restores these tail appends in ungrouped collections or uniquely occurring groups with replacements
	/// in the same group. Without the switch, they wait behind the pending replacements.
	/// In those anchor modes, a move in an ungrouped collection or uniquely occurring group can precede disjoint
	/// indexed background replacements in that collection without the switch. In
	/// <see cref="ItemsUpdatingScrollMode.KeepLastItemInView"/>, this applies to <c>IList</c> sources.
	/// With <see cref="ItemsUpdatingScrollMode.KeepScrollOffset"/> or <see cref="ItemsUpdatingScrollMode.KeepItemsInView"/>,
	/// a removal in an ungrouped collection or uniquely occurring group can precede indexed background replacements
	/// in the same collection entirely before the removed range without the switch.
	/// A removal in an ungrouped collection or uniquely occurring group with
	/// <see cref="ItemsUpdatingScrollMode.KeepLastItemInView"/> can also precede indexed background replacements
	/// entirely before the removed range, with <see cref="ScrollAnchorMode.None"/> or, for <c>IList</c> sources,
	/// with either anchor enabled. Other edits can still wait behind queued changes.
	/// Until delivery, adapter lookups reflect the previous snapshot, and adapter notifications can arrive in a
	/// different order than before.
	/// Posted background changes can be delivered in batches, so an application dispatcher callback posted between
	/// two changes may observe both changes already applied. Set
	/// <c>AppContext.SetSwitch("Microsoft.Maui.RuntimeFeature.IsAndroidItemsViewPreserveBackgroundDispatchOrderEnabled", true)</c>
	/// before attaching the handler to preserve separate background delivery turns outside native layout.
	/// Changes still wait while RecyclerView is computing a layout.
	/// A scroll called directly on the Android platform view may be deferred. Custom platform views should move
	/// effects that must run after the native scroll from their <c>ScrollTo</c> override to <c>OnScrollToApplied</c>;
	/// by default, the original <c>ScrollTo</c> override is not called again when a direct request is replayed.
	/// If an existing override can run more than once for the same request, set
	/// <c>AppContext.SetSwitch("Microsoft.Maui.RuntimeFeature.IsAndroidItemsViewPlatformScrollOverrideReplayEnabled", true)</c>
	/// to call it again when the deferred scroll is applied.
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
