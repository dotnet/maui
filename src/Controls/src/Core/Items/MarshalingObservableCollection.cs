#nullable disable
using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Runtime.CompilerServices;
using System.Threading;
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
		readonly IList _internalCollection;
		readonly IDispatcher _dispatcher;
		WeakNotifyCollectionChangedProxy _proxy;
		readonly NotifyCollectionChangedEventHandler _internalCollectionChanged;
		readonly Func<bool> _isComputingLayout;
		Queue<NotifyCollectionChangedEventArgs> _layoutChanges;
		bool _disposed;
		// Unsubscribes _proxy from the source when this collection is collected without being disposed; otherwise
		// a long-lived source that rarely changes would accumulate a dead proxy for every discarded collection.
		WeakEventProxyFinalizer _proxyFinalizer;

		/// <param name="list">The list parameter.</param>
		public MarshalingObservableCollection(IList list) : this(list, null)
		{
		}

		internal MarshalingObservableCollection(IList list, Func<bool> isComputingLayout)
		{
			if (!(list is INotifyCollectionChanged incc))
				throw new ArgumentException($"{nameof(list)} must implement {nameof(INotifyCollectionChanged)}");

			_internalCollection = list;
			_dispatcher = Dispatcher.GetForCurrentThread();
			_isComputingLayout = isComputingLayout;
			_internalCollectionChanged = InternalCollectionChanged;
			_proxy = new WeakNotifyCollectionChangedProxy(incc, _internalCollectionChanged);
			WeakEventProxyFinalizer.Track(ref _proxyFinalizer, _proxy);

			foreach (var item in _internalCollection)
			{
				Add(item);
			}
		}

		internal bool HasPendingLayoutChanges => _layoutChanges is not null;

		class ResetNotifyCollectionChangedEventArgs : NotifyCollectionChangedEventArgs
		{
			public IList Items { get; }
			public ResetNotifyCollectionChangedEventArgs(IList items)
				: base(NotifyCollectionChangedAction.Reset) => Items = items;
		}

		public event NotifyCollectionChangedEventHandler CollectionChanged;

		void OnCollectionChanged(NotifyCollectionChangedEventArgs args)
		{
			if (_deferredInFlightReplacements != null && (args.Action == NotifyCollectionChangedAction.Reset
				|| Volatile.Read(ref _queuedCollectionChanges) == 0 && Count == _internalCollection.Count))
			{
				var replacements = _deferredInFlightReplacements;
				_deferredInFlightReplacements = null;
				if (args.Action != NotifyCollectionChangedAction.Reset)
				{
					foreach (var replacement in replacements)
						RepairInFlightReplacement(replacement);
				}
			}

			CollectionChanged?.Invoke(this, args);
		}

		void InternalCollectionChanged(object sender, NotifyCollectionChangedEventArgs args)
		{
			if (args.Action == NotifyCollectionChangedAction.Reset)
				args = CaptureReset();

			if (_dispatcher is null || !_dispatcher.IsDispatchRequired)
			{
				_dispatcher.DispatchIfRequired(() => HandleCollectionChange(args));
				return;
			}

			_dispatcher.DispatchIfRequired((Collection: this, Args: args), static state => state.Collection.ApplyOrDeferChange(state.Args));
		}

		void ApplyOrDeferChange(NotifyCollectionChangedEventArgs args)
		{
			if (_isComputingLayout is null)
			{
				HandleCollectionChange(args);
				return;
			}

			if (_disposed)
				return;

			if (_layoutChanges is { } pending)
			{
				pending.Enqueue(args);
				return;
			}

			if (args.Action != NotifyCollectionChangedAction.Move || !_isComputingLayout())
			{
				HandleCollectionChange(args);
				return;
			}

			// RecyclerView must see both the old item order and the old notification state
			// until layout returns. Later changes must not overtake this move.
			_layoutChanges = new();
			_layoutChanges.Enqueue(args);
			PostLayoutChanges();
		}

		void PostLayoutChanges()
		{
			if (!_dispatcher.Dispatch(DrainLayoutChanges))
			{
				_layoutChanges = null;
				throw new InvalidOperationException("Could not dispatch CollectionView changes after layout.");
			}
		}

		void DrainLayoutChanges()
		{
			if (_layoutChanges is not { } pending)
				return;

			if (_isComputingLayout())
			{
				PostLayoutChanges();
				return;
			}

			try
			{
				while (pending.TryDequeue(out var args))
					HandleCollectionChange(args);
			}
			finally
			{
				_layoutChanges = null;
			}
		}

		void HandleCollectionChange(NotifyCollectionChangedEventArgs args)
		{
			var isReplacement = args.Action == NotifyCollectionChangedAction.Replace
				&& args.OldItems.Count == args.NewItems.Count;
			if (!isReplacement)
				_structuralVersion++;

			if (_hasUnpublishedStructureAtMove)
			{
				_hasUnpublishedStructureAtMove = false;
				if (Volatile.Read(ref _queuedCollectionChanges) == 0 && (args.Action == NotifyCollectionChangedAction.Reset
					|| (long)Count + (args.NewItems?.Count ?? 0) - (args.OldItems?.Count ?? 0) != _internalCollection.Count))
				{
					// A nested callback arrived before the retired subscription could publish
					// the earlier edit. Invalidate those callbacks before publishing the live snapshot.
					_proxy.Unsubscribe();
					_proxy.Subscribe((INotifyCollectionChanged)_internalCollection, _internalCollectionChanged);
					if (args.Action != NotifyCollectionChangedAction.Reset)
						args = CaptureReset();
				}
			}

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
					Reset(args);
					break;
			}
		}

		void Move(NotifyCollectionChangedEventArgs args)
		{
			var count = args.OldItems.Count;

			for (int n = 0; n < count; n++)
			{
				var toMove = this[args.OldStartingIndex];
				RemoveAt(args.OldStartingIndex);
				Insert(args.NewStartingIndex, toMove);
			}

			OnCollectionChanged(args);
		}

		void Remove(NotifyCollectionChangedEventArgs args)
		{
			var startIndex = args.OldStartingIndex + args.OldItems.Count - 1;
			for (int n = startIndex; n >= args.OldStartingIndex; n--)
			{
				RemoveAt(n);
			}

			OnCollectionChanged(args);
		}

		void Replace(NotifyCollectionChangedEventArgs args)
		{
			var startIndex = args.NewStartingIndex;
			foreach (var item in args.NewItems)
			{
				this[startIndex] = item;
				startIndex += 1;
			}

			OnCollectionChanged(args);
		}

		void ApplyRetiredCollectionChange(NotifyCollectionChangedEventArgs args, int snapshotVersion)
		{
			_dispatcher.DispatchIfRequired(() =>
			{
				if (args.Action == NotifyCollectionChangedAction.Move)
				{
					if (Volatile.Read(ref _queuedCollectionChanges) == 0 && !CanReplayRetiredMove(args))
					{
						ResetAfterRetiredChange();
						return;
					}
					HandleCollectionChange(args);
					return;
				}

				// A structural change already queued to the UI can shift the live rows
				// before it shifts this snapshot. Repair when those counts line up.
				if (Volatile.Read(ref _queuedCollectionChanges) != 0 || Count != _internalCollection.Count)
					(_deferredInFlightReplacements ??= new()).Add(args);
				else
					RepairInFlightReplacement(args, snapshotVersion == _structuralVersion, allowReset: true);
			});
		}

		void ResetAfterRetiredChange()
		{
			_proxy.Unsubscribe();
			_proxy.Subscribe((INotifyCollectionChanged)_internalCollection, _internalCollectionChanged);
			HandleCollectionChange(CaptureReset());
		}

		bool CanReplayRetiredMove(NotifyCollectionChangedEventArgs args)
		{
			var from = args.OldStartingIndex;
			var to = args.NewStartingIndex;
			if (Count != _internalCollection.Count || args.OldItems.Count != 1
				|| (uint)from >= (uint)Count || (uint)to >= (uint)Count)
				return false;

			// A nested edit may have published against the pre-move snapshot even
			// though the count never changed. Only replay if it yields the live order.
			for (int index = 0; index < Count; index++)
			{
				int previous = index == to ? from
					: from <= index && index < to ? index + 1
					: to < index && index <= from ? index - 1
					: index;
				if (!SameRowForMoveReplay(this[previous], _internalCollection[index]))
					return false;
			}
			return true;
		}

		static bool SameRowForMoveReplay(object expected, object actual) =>
			ReferenceEquals(expected, actual)
			|| (expected is decimal or DateTime or DateTimeOffset or TimeSpan or Guid or Enum
				|| expected?.GetType().IsPrimitive == true) && SameItem(expected, actual);

		void RepairInFlightReplacement(NotifyCollectionChangedEventArgs args, bool unchangedStructure = false, bool allowReset = false)
		{
			var start = args.NewStartingIndex;
			var count = args.NewItems.Count;
			if (start < 0)
				return;

			Dictionary<(object Before, object After), (int Remaining, int First, List<int> Additional)> displacedRows = null;
			Dictionary<(object Before, object After), (int First, Queue<int> Additional)> exactRows = null;
			for (var n = 0; n < count; n++)
			{
				var index = start + n;
				var before = args.OldItems[n];
				var after = args.NewItems[n];
				// Successive moves can retire a newer replacement before the previous
				// one has reached the snapshot. Its index is still usable if no rows shifted.
				if (unchangedStructure && (uint)index < (uint)Count && SameItem(after, _internalCollection[index]))
				{
					this[index] = _internalCollection[index];
					continue;
				}

				// Value equality can hide different row data, including at the old index.
				// Prefer a displaced row with exact boxed values to an equal positional match.
				if (!unchangedStructure && !ReferenceEquals(before, after)
					&& SameItem(before, after) && Count == _internalCollection.Count)
				{
					int shiftedIndex;
					if (count == 1)
						shiftedIndex = FindDisplacedRowByReference(before, after);
					else
					{
						exactRows ??= IndexDisplacedRowsByReference();
						var pair = (before, after);
						shiftedIndex = -1;
						if (exactRows.TryGetValue(pair, out var matches))
						{
							shiftedIndex = matches.First;
							if (matches.Additional is { Count: > 0 } additional)
								exactRows[pair] = (additional.Dequeue(), additional);
							else
								exactRows.Remove(pair);
						}
					}

					if (TryApplyReplacement(shiftedIndex, before, after))
						continue;
				}

				// A reentrant change may already have published a newer value, including
				// the original value. Do not overwrite it with the retired event's value.
				if (!TryApplyReplacement(index, before, after) && Count == _internalCollection.Count)
				{
					if (count == 1)
					{
						var shiftedIndex = FindDisplacedRow(before, after);
						if (!TryApplyReplacement(shiftedIndex, before, after) && allowReset && !unchangedStructure
							&& HasDisplacedUnrepairedRow(before))
						{
							// A newer retired replacement may have superseded this one.
							// Rebind from a coherent snapshot rather than guessing which row changed.
							ResetAfterRetiredChange();
							return;
						}
					}
					else
					{
						displacedRows ??= new(ReplacementComparer.Instance);
						var pair = (before, after);
						displacedRows.TryGetValue(pair, out var matches);
						displacedRows[pair] = (matches.Remaining + 1, -1, null);
					}
				}
			}

			if (displacedRows != null && Count == _internalCollection.Count)
				ApplyDisplacedRows(displacedRows);
		}

		int FindDisplacedRowByReference(object before, object after)
		{
			for (int i = 0; i < Count; i++)
			{
				if (ReferenceEquals(before, this[i]) && ReferenceEquals(after, _internalCollection[i]))
					return i;
			}
			return -1;
		}

		Dictionary<(object Before, object After), (int First, Queue<int> Additional)> IndexDisplacedRowsByReference()
		{
			Dictionary<(object Before, object After), (int First, Queue<int> Additional)> rows = new(ReplacementComparer.ByReference);
			for (int index = 0; index < Count; index++)
			{
				var row = (this[index], _internalCollection[index]);
				if (ReferenceEquals(row.Item1, row.Item2))
					continue;
				if (rows.TryGetValue(row, out var matches))
				{
					(matches.Additional ??= new()).Enqueue(index);
					rows[row] = matches;
				}
				else
					rows.Add(row, (index, null));
			}
			return rows;
		}

		int FindDisplacedRow(object before, object after)
		{
			for (int i = 0; i < Count; i++)
			{
				// For repeated matches, consume just one discrepancy per retired
				// event. Each discrepancy already has this replacement in the live list.
				if (MatchesReplacement(i, before, after))
					return i;
			}
			return -1;
		}

		bool HasDisplacedUnrepairedRow(object before)
		{
			for (int i = 0; i < Count; i++)
			{
				if (SameItem(before, this[i]) && !SameItem(this[i], _internalCollection[i]))
					return true;
			}
			return false;
		}

		void ApplyDisplacedRows(Dictionary<(object Before, object After), (int Remaining, int First, List<int> Additional)> rows)
		{
			// Direct matches are already applied. More discrepancies than remaining
			// occurrences of a pair means we cannot identify its displaced rows.
			for (int i = 0; i < Count && i < _internalCollection.Count; i++)
			{
				var before = this[i];
				var after = _internalCollection[i];
				var pair = (before, after);
				if (rows.TryGetValue(pair, out var matches) && matches.Remaining >= 0)
				{
					if (matches.Remaining == 0)
						rows[pair] = (-1, -1, null);
					else if (matches.First < 0)
						rows[pair] = (matches.Remaining - 1, i, null);
					else
					{
						(matches.Additional ??= new()).Add(i);
						rows[pair] = (matches.Remaining - 1, matches.First, matches.Additional);
					}
				}
			}

			foreach (var entry in rows)
			{
				var pair = entry.Key;
				var matches = entry.Value;
				if (matches.First < 0)
					continue;

				TryApplyReplacement(matches.First, pair.Before, pair.After);
				if (matches.Additional != null)
				{
					foreach (var index in matches.Additional)
						TryApplyReplacement(index, pair.Before, pair.After);
				}
			}
		}

		bool TryApplyReplacement(int index, object before, object after)
		{
			if ((uint)index < (uint)Count && (uint)index < (uint)_internalCollection.Count && SameItem(before, this[index]))
			{
				var current = _internalCollection[index];
				if (SameItem(after, current))
				{
					this[index] = current;
					return true;
				}
			}

			return false;
		}

		bool MatchesReplacement(int index, object before, object after) =>
			(uint)index < (uint)Count && (uint)index < (uint)_internalCollection.Count
				&& SameItem(before, this[index]) && SameItem(after, _internalCollection[index]);

		static bool SameItem(object expected, object actual) =>
			ReferenceEquals(expected, actual)
			|| expected switch
			{
				decimal value => actual is decimal other && SameDecimalRepresentation(value, other),
				DateTime value => actual is DateTime other && value.Ticks == other.Ticks
					&& value.Kind == other.Kind && value.ToBinary() == other.ToBinary(),
				DateTimeOffset value => actual is DateTimeOffset other && value.EqualsExact(other),
				float value => actual is float other && SingleBits(value) == SingleBits(other),
				double value => actual is double other && BitConverter.DoubleToInt64Bits(value) == BitConverter.DoubleToInt64Bits(other),
				ValueType value => value.Equals(actual),
				_ => false,
			};

		static int SingleBits(float value)
		{
#if NET
			return BitConverter.SingleToInt32Bits(value);
#else
			return BitConverter.ToInt32(BitConverter.GetBytes(value), 0);
#endif
		}

		static bool SameDecimalRepresentation(decimal first, decimal second)
		{
#if NET
			Span<int> firstBits = stackalloc int[4];
			Span<int> secondBits = stackalloc int[4];
			decimal.GetBits(first, firstBits);
			decimal.GetBits(second, secondBits);
			return firstBits.SequenceEqual(secondBits);
#else
			return first == second && decimal.GetBits(first)[3] == decimal.GetBits(second)[3];
#endif
		}

		sealed class ReplacementComparer(bool byReference = false) : IEqualityComparer<(object Before, object After)>
		{
			internal static readonly ReplacementComparer Instance = new();
			internal static readonly ReplacementComparer ByReference = new(byReference: true);

			public bool Equals((object Before, object After) x, (object Before, object After) y) =>
				byReference ? ReferenceEquals(x.Before, y.Before) && ReferenceEquals(x.After, y.After)
					: SameItem(x.Before, y.Before) && SameItem(x.After, y.After);

			public int GetHashCode((object Before, object After) row) =>
				unchecked(ItemHashCode(row.Before) * 397 ^ ItemHashCode(row.After));

			int ItemHashCode(object item) =>
				!byReference && item is ValueType ? item.GetHashCode() : RuntimeHelpers.GetHashCode(item);
		}

		void Add(NotifyCollectionChangedEventArgs args)
		{
			var startIndex = args.NewStartingIndex;
			foreach (var item in args.NewItems)
			{
				Insert(startIndex, item);
				startIndex += 1;
			}

			OnCollectionChanged(args);
		}

		void Reset(NotifyCollectionChangedEventArgs args)
		{
			if (!(args is ResetNotifyCollectionChangedEventArgs resetArgs))
			{
				throw new InvalidOperationException($"Cannot guarantee collection accuracy for Resets which do not use {nameof(ResetNotifyCollectionChangedEventArgs)}");
			}

			Clear();
			foreach (var item in resetArgs.Items)
			{
				Add(item);
			}

			OnCollectionChanged(args);
		}

		internal void MoveCollectionChangedSubscriptionToEnd(bool suppressInFlightReplacement)
		{
			if (suppressInFlightReplacement)
			{
				_hasUnpublishedStructureAtMove = Volatile.Read(ref _queuedCollectionChanges) == 0 && Count != _internalCollection.Count;
				_proxy = _proxy.MoveToEnd(_retiredCollectionChange ??= ApplyRetiredCollectionChange, _structuralVersion);
			}
			else
			{
				_hasUnpublishedStructureAtMove = false;
				_proxy.Subscribe((INotifyCollectionChanged)_internalCollection, _internalCollectionChanged);
			}
		}

		internal void Dispose()
		{
			_disposed = true;
			_layoutChanges?.Clear();
			_layoutChanges = null;
			_proxy.Unsubscribe();
			WeakEventProxyFinalizer.Untrack(_proxyFinalizer, _proxy);
		}
	}
}
