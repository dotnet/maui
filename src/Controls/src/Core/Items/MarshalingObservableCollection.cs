#nullable disable
using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.Specialized;
using Microsoft.Maui.Dispatching;

namespace Microsoft.Maui.Controls
{
	// Wraps a List which implements INotifyCollectionChanged (usually an ObservableCollection)
	// and marshals all of the list modifications to the main thread. Modifications to the underlying 
	// collection which are made off of the main thread remain invisible to consumers on the main thread
	// until they have been processed by the main thread.

	/// <summary>
	/// A thread-safe observable collection that marshals all collection changes to the main thread.
	/// </summary>
	/// <remarks>
	/// This collection wraps an <see cref="INotifyCollectionChanged"/> collection and ensures that all collection change notifications
	/// are processed on the main UI thread, making it safe to bind to UI controls even when the underlying collection is modified from background threads.
	/// </remarks>
	public class MarshalingObservableCollection : List<object>, INotifyCollectionChanged
	{
		readonly IEnumerable _internalCollection;
		readonly IDispatcher _dispatcher;
		readonly bool _recoverIndexlessAdd;
		readonly bool _recoverIndexlessReplace;
		readonly bool _isGroupedRoot;
		readonly WeakNotifyCollectionChangedProxy _proxy;
		readonly NotifyCollectionChangedEventHandler _internalCollectionChanged;
		bool _disposed;
		// Unsubscribes _proxy from the source when this collection is collected without being disposed; otherwise
		// a long-lived source that rarely changes would accumulate a dead proxy for every discarded collection.
		WeakEventProxyFinalizer _proxyFinalizer;

		/// <param name="list">The list parameter.</param>
		public MarshalingObservableCollection(IList list)
			: this(list, Dispatcher.GetForCurrentThread())
		{
		}

		internal MarshalingObservableCollection(IEnumerable list, IDispatcher dispatcher, bool recoverIndexlessAdd = false, bool recoverIndexlessReplace = false, bool isGroupedRoot = false)
		{
			if (!(list is INotifyCollectionChanged incc))
				throw new ArgumentException($"{nameof(list)} must implement {nameof(INotifyCollectionChanged)}");

			_internalCollection = list;
			_dispatcher = dispatcher;
			_recoverIndexlessAdd = recoverIndexlessAdd;
			_recoverIndexlessReplace = recoverIndexlessReplace;
			_isGroupedRoot = isGroupedRoot;
			_internalCollectionChanged = InternalCollectionChanged;
			_proxy = new WeakNotifyCollectionChangedProxy(incc, _internalCollectionChanged);
			WeakEventProxyFinalizer.Track(ref _proxyFinalizer, _proxy);

			foreach (var item in _internalCollection)
			{
				Add(item);
			}
		}

		internal IEnumerable OriginalCollection => _internalCollection;
		internal bool IsGroupedRoot => _isGroupedRoot;

		internal interface ICollectionChangeDispatcher
		{
			void DispatchChange(Action action, bool preservesIndices, NotifyCollectionChangedEventArgs change, MarshalingObservableCollection snapshot);
			void BeforeSynchronousChange(MarshalingObservableCollection snapshot, NotifyCollectionChangedEventArgs change) { }
		}

		// Android item sources own these snapshots and normally dispose them with their adapters.
		internal sealed class OwnedSnapshot : MarshalingObservableCollection
		{
			internal Func<NotifyCollectionChangedEventArgs, bool, Action, Action> PrepareChange { get; set; }
			internal bool PreserveSynchronousIndexlessInsert { get; init; }

			internal OwnedSnapshot(IEnumerable list, IDispatcher dispatcher, bool recoverIndexlessAdd = false, bool recoverIndexlessReplace = false, bool isGroupedRoot = false)
				: base(list, dispatcher, recoverIndexlessAdd, recoverIndexlessReplace, isGroupedRoot)
			{
			}
		}

		internal sealed class ResetNotifyCollectionChangedEventArgs : NotifyCollectionChangedEventArgs
		{
			public IList Items { get; }
			public NotifyCollectionChangedEventArgs OriginalChange { get; }
			internal int RootEditIndex { get; set; } = -1;

			public ResetNotifyCollectionChangedEventArgs(IList items, NotifyCollectionChangedEventArgs originalChange)
				: base(NotifyCollectionChangedAction.Reset)
			{
				Items = items;
				OriginalChange = originalChange;
			}
		}

		internal sealed class RecoveredAddEventArgs(IList items, int index)
			: NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Add, items, index)
		{
		}

		public event NotifyCollectionChangedEventHandler CollectionChanged;

		void OnCollectionChanged(NotifyCollectionChangedEventArgs args)
		{
			CollectionChanged?.Invoke(this, args);
		}

		void InternalCollectionChanged(object sender, NotifyCollectionChangedEventArgs args)
		{
			var invalidProjectedRange = false;
			var capturedNewItems = false;
			if (this is OwnedSnapshot && !_isGroupedRoot && _internalCollection is not IList &&
				args.NewStartingIndex >= 0 && args.NewItems is { Count: > 0 } newItems &&
				(args.Action == NotifyCollectionChangedAction.Add ||
				 args.Action == NotifyCollectionChangedAction.Replace && args.NewStartingIndex == args.OldStartingIndex))
			{
				// A projecting enumerable can forward notifications from its backing collection.
				var projectedItems = new object[newItems.Count];
				if (Handlers.Items.DeferredItemsSnapshot.TryReadRange(_internalCollection, args.NewStartingIndex, projectedItems))
				{
					args = args.Action == NotifyCollectionChangedAction.Add
						? new NotifyCollectionChangedEventArgs(args.Action, projectedItems, args.NewStartingIndex)
						: new NotifyCollectionChangedEventArgs(args.Action, projectedItems, args.OldItems, args.NewStartingIndex);
					capturedNewItems = true;
				}
				else
				{
					invalidProjectedRange = true;
				}
			}

			if (invalidProjectedRange || args.Action == NotifyCollectionChangedAction.Reset ||
				(args.NewStartingIndex < 0 && args.Action is NotifyCollectionChangedAction.Add or NotifyCollectionChangedAction.Replace or NotifyCollectionChangedAction.Move) ||
				(args.OldStartingIndex < 0 && args.Action is NotifyCollectionChangedAction.Remove or NotifyCollectionChangedAction.Replace or NotifyCollectionChangedAction.Move))
			{
				var items = new List<object>();
				if (_internalCollection is IList list)
				{
					for (int n = 0; n < list.Count; n++)
						items.Add(list[n]);
				}
				else
				{
					foreach (var item in _internalCollection)
						items.Add(item);
				}

				// Android's scroll handling distinguishes insertions from resets, and CarouselView
				// also distinguishes replacements.
				var originalChange = invalidProjectedRange ? null : args.Action switch
				{
					NotifyCollectionChangedAction.Add when _recoverIndexlessAdd => args,
					NotifyCollectionChangedAction.Replace when _recoverIndexlessReplace || _isGroupedRoot => args,
					NotifyCollectionChangedAction.Remove or NotifyCollectionChangedAction.Move when this is OwnedSnapshot => args,
					_ => null,
				};
				args = new ResetNotifyCollectionChangedEventArgs(items, originalChange);
			}

			if (_dispatcher is ICollectionChangeDispatcher dispatcher)
			{
				var deferred = _dispatcher.IsDispatchRequired;
				if (deferred)
					args = CaptureDeferredChange(args, capturedNewItems);
				Action deliver = () => HandleCollectionChange(args, !deferred && this is OwnedSnapshot { PreserveSynchronousIndexlessInsert: true });
				if (this is OwnedSnapshot { PrepareChange: { } prepare })
					deliver = prepare(args, deferred, deliver);
				if (deferred)
				{
					var preservesIndices = !_isGroupedRoot && args.Action == NotifyCollectionChangedAction.Replace &&
						args.OldStartingIndex >= 0 && args.NewStartingIndex == args.OldStartingIndex &&
						args.OldItems?.Count == args.NewItems?.Count;
					dispatcher.DispatchChange(deliver, preservesIndices, args, this);
				}
				else
				{
					dispatcher.BeforeSynchronousChange(this, args);
					deliver();
				}
			}
			else
			{
				_dispatcher.DispatchIfRequired(() => HandleCollectionChange(args));
			}
		}

		static NotifyCollectionChangedEventArgs CaptureDeferredChange(NotifyCollectionChangedEventArgs args, bool capturedNewItems = false) => args.Action switch
		{
			NotifyCollectionChangedAction.Add when capturedNewItems => args,
			NotifyCollectionChangedAction.Add => new(args.Action, CopyItems(args.NewItems), args.NewStartingIndex),
			NotifyCollectionChangedAction.Remove => new(args.Action, CopyItems(args.OldItems), args.OldStartingIndex),
			NotifyCollectionChangedAction.Replace => new(args.Action, capturedNewItems ? args.NewItems : CopyItems(args.NewItems), CopyItems(args.OldItems), args.NewStartingIndex),
			NotifyCollectionChangedAction.Move => new(args.Action, CopyItems(args.NewItems), args.NewStartingIndex, args.OldStartingIndex),
			NotifyCollectionChangedAction.Reset when args is ResetNotifyCollectionChangedEventArgs { OriginalChange: { } original } reset =>
				new ResetNotifyCollectionChangedEventArgs(reset.Items, CaptureDeferredChange(original)),
			_ => args
		};

		static IList CopyItems(IList items)
		{
			var copy = new object[items.Count];
			for (int i = 0; i < copy.Length; i++)
				copy[i] = items[i];
			return copy;
		}

		void HandleCollectionChange(NotifyCollectionChangedEventArgs args, bool preserveSynchronousInsert = false)
		{
			if (_disposed)
				return;

			switch (args.Action)
			{
				case NotifyCollectionChangedAction.Add:
					Add(args);
					break;
				case NotifyCollectionChangedAction.Move:
					Move(args);
					break;
				case NotifyCollectionChangedAction.Remove:
					Remove(args);
					break;
				case NotifyCollectionChangedAction.Replace:
					Replace(args);
					break;
				case NotifyCollectionChangedAction.Reset:
					Reset(args, preserveSynchronousInsert);
					break;
			}
		}

		void Move(NotifyCollectionChangedEventArgs args)
		{
			var count = args.OldItems.Count;

			if (count == 1)
			{
				var toMove = this[args.OldStartingIndex];
				RemoveAt(args.OldStartingIndex);
				Insert(args.NewStartingIndex, toMove);
			}
			else
			{
				var toMove = GetRange(args.OldStartingIndex, count);
				RemoveRange(args.OldStartingIndex, count);
				InsertRange(args.NewStartingIndex, toMove);
			}

			OnCollectionChanged(args);
		}

		void Remove(NotifyCollectionChangedEventArgs args)
		{
			RemoveRange(args.OldStartingIndex, args.OldItems.Count);

			OnCollectionChanged(args);
		}

		void Replace(NotifyCollectionChangedEventArgs args)
		{
			var startIndex = args.NewStartingIndex;
			if (args.OldItems.Count != args.NewItems.Count)
			{
				var items = new object[args.NewItems.Count];
				for (int i = 0; i < items.Length; i++)
					items[i] = args.NewItems[i];

				RemoveRange(args.OldStartingIndex, args.OldItems.Count);
				InsertRange(startIndex, items);
				OnCollectionChanged(args);
				return;
			}

			foreach (var item in args.NewItems)
			{
				this[startIndex] = item;
				startIndex += 1;
			}

			OnCollectionChanged(args);
		}

		void Add(NotifyCollectionChangedEventArgs args)
		{
			var items = args.NewItems;
			if (items.Count == 1)
			{
				Insert(args.NewStartingIndex, items[0]);
			}
			else
			{
				var added = new object[items.Count];
				for (int i = 0; i < added.Length; i++)
					added[i] = items[i];

				InsertRange(args.NewStartingIndex, added);
			}

			OnCollectionChanged(args);
		}

		void Reset(NotifyCollectionChangedEventArgs args, bool preserveSynchronousInsert)
		{
			if (!(args is ResetNotifyCollectionChangedEventArgs resetArgs))
			{
				throw new InvalidOperationException($"Cannot guarantee collection accuracy for Resets which do not use {nameof(ResetNotifyCollectionChangedEventArgs)}");
			}

			var change = resetArgs.OriginalChange;
			// Resolve the root splice while the old scalar items are still in the staged snapshot.
			if (_isGroupedRoot)
				resetArgs.RootEditIndex = change?.Action switch
				{
					NotifyCollectionChangedAction.Replace => FindReplacementIndex(this, resetArgs.Items, change),
					NotifyCollectionChangedAction.Remove when change.OldItems is { } removed => FindInsertionIndex(resetArgs.Items, this, removed),
					NotifyCollectionChangedAction.Move when change.OldStartingIndex < 0 =>
						FindIndexlessMoveSourceIndex(this, resetArgs.Items, change.NewStartingIndex, change.NewItems),
					_ => -1,
				};
			var indexedChange = change?.Action switch
			{
				NotifyCollectionChangedAction.Add => RecoverAdd(resetArgs.Items, change.NewItems, preserveSynchronousInsert),
				NotifyCollectionChangedAction.Replace when _recoverIndexlessReplace => RecoverReplace(resetArgs.Items, change),
				_ => null,
			};

			Clear();
			foreach (var item in resetArgs.Items)
			{
				Add(item);
			}

			OnCollectionChanged(indexedChange ?? args);
		}

		internal static int FindIndexlessMoveSourceIndex(IList before, IList after, int destination, IList moved)
		{
			if (moved is not { Count: > 0 } || after.Count != before.Count ||
				destination < 0 || destination > after.Count - moved.Count)
				return -1;

			for (var i = 0; i < moved.Count; i++)
				if (!SameItem(after[destination + i], moved[i]))
					return -1;

			// Remove the known destination, then find where the range fits in the full old root.
			var stationary = new object[after.Count - moved.Count];
			for (var i = 0; i < stationary.Length; i++)
				stationary[i] = after[i < destination ? i : i + moved.Count];
			return FindInsertionIndex(stationary, before, moved);
		}

		NotifyCollectionChangedEventArgs RecoverReplace(IList items, NotifyCollectionChangedEventArgs change)
		{
			if (change.OldItems.Count != change.NewItems.Count)
				return null;

			var index = FindReplacementIndex(this, items, change);
			return index < 0 ? null : new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Replace, change.NewItems, change.OldItems, index);
		}

		internal static int FindReplacementIndex(IList before, IList after, NotifyCollectionChangedEventArgs change)
		{
			var oldCount = change.OldItems.Count;
			var newCount = change.NewItems.Count;
			var delta = newCount - oldCount;
			if (after.Count - before.Count != delta || oldCount > before.Count)
				return -1;
			if (oldCount == 0)
				return FindInsertionIndex(before, after, change.NewItems);
			if (newCount == 0)
				return FindInsertionIndex(after, before, change.OldItems);

			// Include any unchanged edge items from the original notification, which may need to rebind.
			var limit = before.Count - oldCount;
			var lastStart = Math.Min(MatchingPrefix(before, after), limit);
			var firstStart = limit;
			while (firstStart > 0 && SameItem(before[firstStart + oldCount - 1], after[firstStart + newCount - 1]))
				firstStart--;

			if (delta == 0)
				return FindUniqueMatch(new MatchSequence(before, after), new MatchSequence(change.OldItems, change.NewItems),
					firstStart, lastStart);
			if (firstStart >= lastStart)
				return firstStart == lastStart &&
					MatchesAt(new MatchSequence(before), firstStart, new MatchSequence(change.OldItems)) &&
					MatchesAt(new MatchSequence(after), firstStart, new MatchSequence(change.NewItems)) ? firstStart : -1;

			// Different payload lengths require two independent matches at the same offset.
			var oldMatches = new bool[lastStart - firstStart + 1];
			FindUniqueMatch(new MatchSequence(before), new MatchSequence(change.OldItems), firstStart, lastStart, record: oldMatches);
			return FindUniqueMatch(new MatchSequence(after), new MatchSequence(change.NewItems), firstStart, lastStart, filter: oldMatches);
		}

		NotifyCollectionChangedEventArgs RecoverAdd(IList items, IList added, bool preserveSynchronousInsert)
		{
			var index = FindInsertionIndex(this, items, added);
			if (index < 0 && preserveSynchronousInsert && added.Count > 0 && items.Count - Count == added.Count)
			{
				// The old adapters could use the first matching item. Only reuse that index if
				// the event payload and both unchanged sides prove it produces the new snapshot.
				var legacyIndex = items.IndexOf(added[0]);
				if (legacyIndex >= 0 && legacyIndex <= Count && legacyIndex <= MatchingPrefix(this, items) &&
					MatchesAt(new MatchSequence(items), legacyIndex, new MatchSequence(added)))
				{
					var suffix = Count - 1;
					while (suffix >= legacyIndex && SameItem(this[suffix], items[suffix + added.Count]))
						suffix--;
					if (suffix < legacyIndex)
						index = legacyIndex;
				}
			}
			return index < 0 ? null : new RecoveredAddEventArgs(added, index);
		}

		internal static int FindInsertionIndex(IList before, IList after, IList added)
		{
			var count = added.Count;
			if (count == 0 || after.Count - before.Count != count)
				return -1;

			var lastStart = MatchingPrefix(before, after);
			var firstStart = before.Count;
			while (firstStart > 0 && SameItem(before[firstStart - 1], after[firstStart - 1 + count]))
				firstStart--;

			return FindUniqueMatch(new MatchSequence(after), new MatchSequence(added), firstStart, lastStart);
		}

		internal static int FindUniqueRange(IList items, IList range) => range.Count == 0 ? -1 :
			FindUniqueMatch(new MatchSequence(items), new MatchSequence(range), 0, items.Count - range.Count);

		static int FindUniqueMatch(MatchSequence items, MatchSequence expected, int firstStart, int lastStart,
			bool[] record = null, bool[] filter = null)
		{
			if (firstStart > lastStart)
				return -1;
			if (firstStart == lastStart)
				return MatchesAt(items, firstStart, expected) ? firstStart : -1;

			// Track which prefix remains matched after a mismatch so overlapping candidates
			// do not rescan the same items (Knuth-Morris-Pratt).
			var prefixes = new int[expected.Count];
			int matched = 0;
			for (int i = 1; i < expected.Count; i++)
			{
				matched = MatchNext(expected, prefixes, matched, expected[i]);
				prefixes[i] = matched;
			}

			int index = -1;
			matched = 0;
			for (int i = firstStart; i < lastStart + expected.Count; i++)
			{
				matched = MatchNext(expected, prefixes, matched, items[i]);
				if (matched == expected.Count)
				{
					var candidate = i - matched + 1;
					if (record != null)
						record[candidate - firstStart] = true;
					else if (filter == null || filter[candidate - firstStart])
					{
						if (index >= 0)
							return -1;
						index = candidate;
					}
					matched = prefixes[matched - 1];
				}
			}

			return index;
		}

		static int MatchNext(MatchSequence expected, int[] prefixes, int matched, (object First, object Second) item)
		{
			while (!expected.Matches(matched, item))
			{
				if (matched == 0)
					return 0;
				matched = prefixes[matched - 1];
			}

			return matched + 1;
		}

		static int MatchingPrefix(IList before, IList after)
		{
			int index = 0;
			int count = Math.Min(before.Count, after.Count);
			while (index < count && SameItem(before[index], after[index]))
				index++;
			return index;
		}

		static bool SameItem(object previous, object current) =>
			ReferenceEquals(previous, current) || (previous is ValueType && Equals(previous, current));

		static bool MatchesAt(MatchSequence items, int start, MatchSequence expected)
		{
			for (int i = 0; i < expected.Count; i++)
			{
				if (!expected.Matches(i, items[start + i]))
					return false;
			}

			return true;
		}

		// A replacement matches only when both payloads match at the same candidate offset.
		readonly struct MatchSequence(IList first, IList second = null)
		{
			readonly IList _first = first;
			readonly IList _second = second;

			public int Count => _first.Count;

			public (object First, object Second) this[int index] => (_first[index], _second?[index]);

			public bool Matches(int index, (object First, object Second) item) =>
				SameItem(_first[index], item.First) && (_second == null || SameItem(_second[index], item.Second));
		}

		internal void Dispose()
		{
			_disposed = true;
			_proxy.Unsubscribe();
			WeakEventProxyFinalizer.Untrack(_proxyFinalizer, _proxy);
		}
	}
}
