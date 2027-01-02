#nullable disable
using System;
using System.Collections.Generic;
using Android.Content;
using AndroidX.RecyclerView.Widget;
using Object = Java.Lang.Object;
using ViewGroup = Android.Views.ViewGroup;

namespace Microsoft.Maui.Controls.Handlers.Items
{
	// Lets Android layout helpers reach the items source without knowing the adapter's generic arguments.
	internal interface IItemsViewAdapter
	{
		IItemsViewSource ItemsSource { get; }
	}

	public class ItemsViewAdapter<TItemsView, TItemsViewSource> : RecyclerView.Adapter, IItemsViewAdapter
		where TItemsView : ItemsView
		where TItemsViewSource : IItemsViewSource
	{
		protected readonly TItemsView ItemsView;
		readonly Func<View, Context, ItemContentView> _createItemContentView;
		WeakReference<ObservableGroupedSource> _createdGroupedSourceReference;
		bool _verifyEmptyGroupedSourceWrapper;
		List<ObservableGroupedSource> _additionalCreatedGroupedSources;
		List<WeakReference<ObservableGroupedSource>> _replacementGroupedSources;
		bool _verifyReplacementGroupedSources;
		WeakReference<IItemsViewSource> _groupedSourceWrapper;
		ObservableGroupedSource.DisposalState _groupedSourceDisposalState;
		bool _installedWithoutGroupedItems;
		bool _creatingItemsSource;
		GroupCountObserver _groupCountObserver;
		GroupNotificationTail _groupNotificationTail;
		RecyclerView.AdapterDataObserver _firstGroupNotificationObserver;
		RecyclerView.AdapterDataObserver _observerBelowGroupNotificationTail;
		bool _atLastGroupNotificationObserver;
		bool _lastGroupNotificationObserverRemoved;
		List<GroupCountObserver> _retiredGroupCountObservers;
		int _attachedRecyclerViews;
		HashSet<RecyclerView.AdapterDataObserver> _otherAdapterObservers;
		bool _otherObserverRemoved;
		bool _synchronousGroupDetachment;
		bool _synchronousSubclassDetachment;
		bool _assumeNoReentrantGroupDetachment;
		int _groupNotificationDepth;
		bool _groupNotificationStartedDetached;
		bool _groupNotificationCleanupScheduled;
		bool _allowCleanupAfterDetachedObserverRemoval;
		protected internal TItemsViewSource ItemsSource;

		IItemsViewSource IItemsViewAdapter.ItemsSource => ItemsSource;

		ObservableGroupedSource CreatedGroupedSource
		{
			get => _createdGroupedSourceReference != null && _createdGroupedSourceReference.TryGetTarget(out var source) ? source : null;
			set
			{
				if (value == null)
					_createdGroupedSourceReference = null;
				else if (_createdGroupedSourceReference == null)
					_createdGroupedSourceReference = new(value);
				else
					_createdGroupedSourceReference.SetTarget(value);
			}
		}

		bool _disposed;
		bool GroupNotificationPending => _groupNotificationDepth != 0 || _atLastGroupNotificationObserver;
		// A derived adapter can install grouped data without being recreated by the handler.
		bool CanObserveGroupCounts(ObservableGroupedSource grouped) => grouped != null
			|| ItemsSource is IGroupableItemsViewSource && ItemsView is GroupableItemsView view
				&& (view.IsGrouped && (_installedWithoutGroupedItems || view.ItemsSource == null)
					|| (!view.IsGrouped || _initiallyUngrouped || ItemsSource is UngroupedItemsSource)
						&& GetType().Assembly != typeof(ItemsViewAdapter<TItemsView, TItemsViewSource>).Assembly);
		readonly bool _initiallyUngrouped;
		bool _usingItemTemplate = false;
		DataTemplateSelector _itemTemplateSelector = null;

		protected internal ItemsViewAdapter(TItemsView itemsView, Func<View, Context, ItemContentView> createItemContentView = null)
		{
			ItemsView = itemsView ?? throw new ArgumentNullException(nameof(itemsView));
			_installedWithoutGroupedItems = ItemsView is GroupableItemsView { IsGrouped: true, ItemsSource: null };
			_initiallyUngrouped = ItemsView is GroupableItemsView { IsGrouped: false };

			UpdateUsingItemTemplate();

			ItemsView.PropertyChanged += ItemsViewPropertyChanged;

			_createItemContentView = createItemContentView;
			_creatingItemsSource = true;
			try
			{
				ItemsSource = CreateItemsSource();
			}
			finally
			{
				_creatingItemsSource = false;
			}

			if (ItemsSource is not ObservableGroupedSource)
				CreatedGroupedSource = FindWrappedGroupedSource();
			else
				CreatedGroupedSource = null;
			_additionalCreatedGroupedSources = null;

			if (ItemsSource is IGroupableItemsViewSource)
				_groupedSourceWrapper = new(ItemsSource);
			UpdateGroupedSourceDisposalState(ItemsSource as ObservableGroupedSource ?? CreatedGroupedSource);

			if (_createItemContentView == null)
			{
				_createItemContentView = (view, context) => new ItemContentView(context);
			}
		}

		protected virtual TItemsViewSource CreateItemsSource()
		{
			return (TItemsViewSource)ItemsSourceFactory.Create(ItemsView, this);
		}

		private protected void RecordCreatedGroupedSource(IGroupableItemsViewSource source)
		{
			// The initial override may wrap the built-in source or dispose it in favor of its own.
			if (source is not ObservableGroupedSource grouped)
				return;

			if (!_creatingItemsSource)
			{
				if (!_disposed)
				{
					var replacements = _replacementGroupedSources ??= new();
					for (int i = replacements.Count - 1; i >= 0; i--)
					{
						if (!replacements[i].TryGetTarget(out var candidate) || candidate.IsDisposed)
							replacements.RemoveAt(i);
					}
					replacements.Add(new(grouped));
				}
				return;
			}

			if (CreatedGroupedSource is not { IsDisposed: false })
				CreatedGroupedSource = grouped;
			else
				(_additionalCreatedGroupedSources ??= new()).Add(grouped);
		}

		ObservableGroupedSource FindWrappedGroupedSource()
		{
			var survivor = CreatedGroupedSource is { IsDisposed: false } created ? created : null;
			if (_additionalCreatedGroupedSources is { } candidates)
			{
				foreach (var candidate in candidates)
				{
					if (candidate.IsDisposed)
						continue;
					if (survivor != null)
						return null;
					survivor = candidate;
				}
			}
			return survivor;
		}

		ObservableGroupedSource GroupedSource
		{
			get
			{
				var previousDisposed = false;
				IItemsViewSource previousWrapper = null;
				var hadWrapper = _groupedSourceWrapper != null;
				_groupedSourceWrapper?.TryGetTarget(out previousWrapper);
				var wrapperChanged = !ReferenceEquals(ItemsSource, previousWrapper)
					&& (hadWrapper || ItemsSource is IGroupableItemsViewSource);
				if (wrapperChanged)
				{
					var previous = previousWrapper as ObservableGroupedSource ?? CreatedGroupedSource;
					previousDisposed = previous is { IsDisposed: true } || _groupedSourceDisposalState is { IsDisposed: true };
					if (ItemsSource is not IGroupableItemsViewSource)
						_groupedSourceWrapper = null;
					else if (_groupedSourceWrapper == null)
						_groupedSourceWrapper = new(ItemsSource);
					else
						_groupedSourceWrapper.SetTarget(ItemsSource);
					_installedWithoutGroupedItems = false;
					CreatedGroupedSource = null;
					_verifyEmptyGroupedSourceWrapper = false;
					_verifyReplacementGroupedSources = false;
					if (previous is { IsDisposed: false }
						&& ItemsSource is IGroupableItemsViewSource wrapper && ItemsSource is not ObservableGroupedSource
						&& previous.IsForwardedBy(wrapper))
					{
						// A replacement can match the old rows before the old wrapper is disposed.
						// Prefer a newly created source that actually owns the wrapper's children.
						CreatedGroupedSource = FindReplacementWithMatchingChildren(wrapper, previous) ?? previous;
						// An empty source has no child identity to compare until the first group arrives.
						_verifyEmptyGroupedSourceWrapper = previous.GroupCount == 0;
					}
					if (CreatedGroupedSource is { GroupCount: > 0 }
						|| ItemsSource is not IGroupableItemsViewSource or ObservableGroupedSource)
						_replacementGroupedSources = null;
				}

				if (_verifyEmptyGroupedSourceWrapper && CreatedGroupedSource is { IsDisposed: false, GroupCount: > 0 } deferred)
				{
					_verifyEmptyGroupedSourceWrapper = false;
					if (ItemsSource is not IGroupableItemsViewSource wrapper || !deferred.IsForwardedBy(wrapper))
						CreatedGroupedSource = null;
				}

				// A refresh can see two empty sources before their child identities differ.
				if (_replacementGroupedSources is { } replacements
					&& (wrapperChanged || _verifyReplacementGroupedSources || _groupedSourceDisposalState is { IsDisposed: true })
					&& ItemsSource is IGroupableItemsViewSource replacementWrapper and not ObservableGroupedSource)
					MatchReplacementGroupedSource(replacements, replacementWrapper, previousDisposed);

				var grouped = ItemsSource as ObservableGroupedSource ?? CreatedGroupedSource;
				UpdateGroupedSourceDisposalState(grouped);
				return grouped is { IsDisposed: false } ? grouped : null;
			}
		}

		void UpdateGroupedSourceDisposalState(ObservableGroupedSource grouped) =>
			// Keep the disposed marker for replacement matching, not the source or its data.
			_groupedSourceDisposalState = grouped?.GetDisposalState();

		ObservableGroupedSource FindReplacementWithMatchingChildren(IGroupableItemsViewSource wrapper, ObservableGroupedSource previous)
		{
			if (previous.GroupCount == 0 || _replacementGroupedSources is not { Count: > 0 } replacements
				|| previous.IsForwardedBy(wrapper, requireChildIdentity: true))
				return null;

			foreach (var reference in replacements)
			{
				if (reference.TryGetTarget(out var candidate) && candidate is { IsDisposed: false, GroupCount: > 0 }
					&& candidate.IsForwardedBy(wrapper, requireChildIdentity: true))
					return candidate;
			}

			return null;
		}

		void MatchReplacementGroupedSource(List<WeakReference<ObservableGroupedSource>> replacements,
			IGroupableItemsViewSource wrapper, bool previousDisposed)
		{
			_verifyReplacementGroupedSources = false;
			if (CreatedGroupedSource is { IsDisposed: false, GroupCount: > 0 })
			{
				_replacementGroupedSources = null;
				return;
			}

			ObservableGroupedSource match = null;
			bool hasEmptyCandidate = false;
			for (int i = 0; i < replacements.Count; i++)
			{
				if (!replacements[i].TryGetTarget(out var candidate) || candidate.IsDisposed)
					continue;
				if (!previousDisposed)
				{
					if (candidate.GroupCount == 0)
					{
						hasEmptyCandidate = true;
						continue;
					}
					if (!candidate.IsForwardedBy(wrapper))
						continue;
				}
				if (match != null)
				{
					_replacementGroupedSources = null;
					return;
				}
				match = candidate;
			}

			if (match != null)
			{
				CreatedGroupedSource = match;
				_verifyEmptyGroupedSourceWrapper = false;
			}
			if (match != null || !hasEmptyCandidate)
				_replacementGroupedSources = null;
			else
				_verifyReplacementGroupedSources = true;
		}

		public override void RegisterAdapterDataObserver(RecyclerView.AdapterDataObserver observer)
		{
			var grouped = GroupedSource;
			// AndroidX walks its observers in reverse registration order. Observe
			// completion after the application and RecyclerView observers have returned.
			var installsTail = CanObserveGroupCounts(grouped) && !_disposed && observer != null && _groupNotificationTail == null;
			var isFirstAppObserver = installsTail && !HasObservers && observer.GetType().DeclaringType != typeof(RecyclerView);
			var appObserverIsLast = isFirstAppObserver && _attachedRecyclerViews == 0
				&& (!AppContext.TryGetSwitch("Microsoft.Maui.Controls.Android.UseSynchronousGroupedAdapterDetachment",
					out var synchronousDetachment) || synchronousDetachment);
			if (appObserverIsLast)
			{
				base.RegisterAdapterDataObserver(observer);
				_observerBelowGroupNotificationTail = observer;
			}
			if (installsTail)
			{
				_groupNotificationTail = new GroupNotificationTail(this);
				base.RegisterAdapterDataObserver(_groupNotificationTail);
			}
			if (!appObserverIsLast)
				base.RegisterAdapterDataObserver(observer);
			if (_groupNotificationTail != null)
			{
				_atLastGroupNotificationObserver = false;
				_lastGroupNotificationObserverRemoved = false;
				var wasObserved = _otherAdapterObservers is { Count: > 0 };
				(_otherAdapterObservers ??= new()).Add(observer);
				if (_disposed)
					return;

				// Only the app observer registered immediately after a fresh tail
				// can safely occupy slot zero when that tail is moved above it.
				if (isFirstAppObserver)
					_firstGroupNotificationObserver = observer;

				if (_attachedRecyclerViews == 0)
				{
					// RecyclerView registers its own observer just before OnAttachedToRecyclerView.
					if (observer.GetType().DeclaringType == typeof(RecyclerView))
						return;

					if (_groupCountObserver == null || !wasObserved)
					{
						if (installsTail)
						{
							_allowCleanupAfterDetachedObserverRemoval = true;
							_synchronousGroupDetachment = !AppContext.TryGetSwitch(
								"Microsoft.Maui.Controls.Android.UseSynchronousGroupedAdapterDetachment", out var synchronous) || synchronous;
							ReadNoReentrantGroupDetachmentSwitch();
						}
						grouped?.UpdateGroupCounts();
					}
				}

				PrioritizeGroupCountObserver();
			}
		}

		public override void UnregisterAdapterDataObserver(RecyclerView.AdapterDataObserver observer)
		{
			base.UnregisterAdapterDataObserver(observer);
			if (_otherAdapterObservers?.Remove(observer) != true)
				return;

			if (ReferenceEquals(observer, _firstGroupNotificationObserver))
				_firstGroupNotificationObserver = null;

			var removingLastObserver = false;
			if (ReferenceEquals(observer, _observerBelowGroupNotificationTail))
			{
				_lastGroupNotificationObserverRemoved = _atLastGroupNotificationObserver && _otherAdapterObservers.Count == 1;
				removingLastObserver = _atLastGroupNotificationObserver && _groupNotificationDepth == 0;
				_observerBelowGroupNotificationTail = null;

				// Once slot zero is removed, no callback in that traversal can still
				// be waiting. Don't carry its last-slot marker into later removals.
				if (removingLastObserver && _attachedRecyclerViews == 0 && _synchronousGroupDetachment
					&& _otherAdapterObservers.Count > 1)
					_atLastGroupNotificationObserver = false;
			}

			// Removing slot zero after the tail ran is safe even from that slot's callback:
			// AndroidX has no lower index left to visit.
			if (!_disposed && (!GroupNotificationPending || removingLastObserver)
				&& !_otherObserverRemoved && _attachedRecyclerViews == 0
				&& _synchronousGroupDetachment && _observerBelowGroupNotificationTail == null
				&& _groupCountObserver is { IsDispatching: false } && _otherAdapterObservers.Count == 1)
				MoveDetachedTailAboveRemainingObserver();

			if (!_disposed && _attachedRecyclerViews == 0 && _allowCleanupAfterDetachedObserverRemoval && _synchronousGroupDetachment
				&& _otherAdapterObservers.Count == 0 && (!GroupNotificationPending || _assumeNoReentrantGroupDetachment || removingLastObserver)
				&& _groupCountObserver is { IsDispatching: false })
			{
				StopObservingGroupCounts();
				return;
			}

			var isRecyclerViewObserver = observer.GetType().DeclaringType == typeof(RecyclerView);
			// Removing an observer above slot zero cannot disturb the final callback.
			var onlyFinalObserverCanBeRunning = _synchronousGroupDetachment && _atLastGroupNotificationObserver
				&& _groupNotificationDepth == 0 && _observerBelowGroupNotificationTail != null;
			if (!onlyFinalObserverCanBeRunning
				&& (!isRecyclerViewObserver || _otherAdapterObservers.Count != 0 && !_atLastGroupNotificationObserver)
				&& (GroupNotificationPending || _groupNotificationTail == null || !_synchronousGroupDetachment)
				&& !_otherObserverRemoved)
			{
				_otherObserverRemoved = true;
				// A self-removing observer can still be in the current AndroidX traversal.
				ItemsView.Dispatcher.Dispatch(() => _otherObserverRemoved = false);
			}

			if (!_disposed && _attachedRecyclerViews == 0 && _otherAdapterObservers.Count == 0 && _groupCountObserver != null)
				ItemsView.Dispatcher.Dispatch(StopObservingDetachedGroupCounts);
		}

		public override void OnAttachedToRecyclerView(RecyclerView recyclerView)
		{
			base.OnAttachedToRecyclerView(recyclerView);

			var groupedSource = GroupedSource;
			if ((_groupNotificationTail != null || CanObserveGroupCounts(groupedSource)) && _attachedRecyclerViews++ == 0)
			{
				_allowCleanupAfterDetachedObserverRemoval = false;
				_synchronousGroupDetachment = !AppContext.TryGetSwitch(
					"Microsoft.Maui.Controls.Android.UseSynchronousGroupedAdapterDetachment", out var synchronous) || synchronous;
				_synchronousSubclassDetachment = !AppContext.TryGetSwitch(
					"Microsoft.Maui.Controls.Android.UseSynchronousGroupedAdapterSubclassDetachment", out var synchronousSubclass)
					|| synchronousSubclass;
				var allowsSynchronousDetachment = recyclerView.GetType() == typeof(RecyclerView)
					|| _synchronousGroupDetachment && _synchronousSubclassDetachment;
				if (allowsSynchronousDetachment
					&& !GroupNotificationPending && !_otherObserverRemoved
					&& _groupNotificationTail != null && _otherAdapterObservers is { Count: 2 })
					MoveTailAboveFirstAppObserver();
				ReadNoReentrantGroupDetachmentSwitch();
				groupedSource?.UpdateGroupCounts();
				PrioritizeGroupCountObserver();
			}
		}

		void MoveDetachedTailAboveRemainingObserver()
		{
			foreach (var remaining in _otherAdapterObservers)
			{
				if (remaining.GetType().DeclaringType == typeof(RecyclerView))
					return;

				// The remaining app observer must occupy slot zero before it can remove
				// itself and the internal observers synchronously from its callback.
				ReleaseRetiredGroupCountObservers();
				base.UnregisterAdapterDataObserver(_groupCountObserver);
				base.UnregisterAdapterDataObserver(_groupNotificationTail);
				base.RegisterAdapterDataObserver(_groupNotificationTail);
				base.RegisterAdapterDataObserver(_groupCountObserver);
				_observerBelowGroupNotificationTail = remaining;
				_atLastGroupNotificationObserver = false;
				_lastGroupNotificationObserverRemoved = false;
			}
		}

		void MoveTailAboveFirstAppObserver()
		{
			RecyclerView.AdapterDataObserver appObserver = null;
			RecyclerView.AdapterDataObserver recyclerViewObserver = null;
			foreach (var observer in _otherAdapterObservers)
			{
				if (observer.GetType().DeclaringType == typeof(RecyclerView))
					recyclerViewObserver = observer;
				else
					appObserver = observer;
			}

			if (appObserver == null || !ReferenceEquals(appObserver, _firstGroupNotificationObserver)
				|| recyclerViewObserver == null || ReferenceEquals(appObserver, _observerBelowGroupNotificationTail))
				return;

			// This marker now runs between RecyclerView and the original
			// app observer, whose callback occupies slot zero.
			base.UnregisterAdapterDataObserver(recyclerViewObserver);
			base.UnregisterAdapterDataObserver(_groupNotificationTail);
			base.RegisterAdapterDataObserver(_groupNotificationTail);
			base.RegisterAdapterDataObserver(recyclerViewObserver);
			_observerBelowGroupNotificationTail = appObserver;
		}

		void ReadNoReentrantGroupDetachmentSwitch()
		{
			_assumeNoReentrantGroupDetachment = AppContext.TryGetSwitch(
				"Microsoft.Maui.Controls.Android.AssumeNoReentrantGroupedAdapterDetachment", out var assumeNoReentrancy)
				&& assumeNoReentrancy;
		}

		void PrioritizeGroupCountObserver()
		{
			// AndroidX visits the newest observer first. Do not remove the previous
			// observer from an active traversal when a callback registers another observer.
			if (_groupCountObserver is { } previousObserver)
			{
				if (!ItemsView.Dispatcher.Dispatch(ReleaseRetiredGroupCountObservers))
				{
					_synchronousGroupDetachment = false;
					return;
				}
				(_retiredGroupCountObservers ??= new()).Add(previousObserver);
			}

			_groupCountObserver = new GroupCountObserver(this);
			base.RegisterAdapterDataObserver(_groupCountObserver);
		}

		public override void OnDetachedFromRecyclerView(RecyclerView recyclerView)
		{
			if (_groupCountObserver != null && --_attachedRecyclerViews == 0)
			{
				// AndroidX unregisters its own observer before detaching, but an app
				// observer might still be handling the notification after unregistering.
				var plainRecyclerView = recyclerView.GetType() == typeof(RecyclerView);
				var allowSynchronousSubclassDetachment = _synchronousGroupDetachment && _synchronousSubclassDetachment;
				var allowsSynchronousDetachment = plainRecyclerView || allowSynchronousSubclassDetachment;
				var removingLastObserver = allowsSynchronousDetachment && _synchronousGroupDetachment
					&& _lastGroupNotificationObserverRemoved && _groupNotificationDepth == 0;
				_allowCleanupAfterDetachedObserverRemoval = plainRecyclerView
					|| allowSynchronousSubclassDetachment && (!GroupNotificationPending || _assumeNoReentrantGroupDetachment);
				if (_otherAdapterObservers is not { Count: > 0 } && !_groupCountObserver.IsDispatching
					&& allowsSynchronousDetachment
					&& (!GroupNotificationPending || _assumeNoReentrantGroupDetachment || removingLastObserver)
					&& (!_otherObserverRemoved
						|| _synchronousGroupDetachment && !GroupNotificationPending
						|| _assumeNoReentrantGroupDetachment || removingLastObserver))
					StopObservingGroupCounts();
				else
					ItemsView.Dispatcher.Dispatch(StopObservingDetachedGroupCounts);
			}

			base.OnDetachedFromRecyclerView(recyclerView);
		}

		void StopObservingDetachedGroupCounts()
		{
			if (_attachedRecyclerViews == 0 && _otherAdapterObservers is not { Count: > 0 })
				StopObservingGroupCounts();
		}

		void MarkGroupNotificationPending()
		{
			// Keep the dispatcher fallback for a traversal which aborts before its last observer.
			_atLastGroupNotificationObserver = false;
			_lastGroupNotificationObserverRemoved = false;
			// Nested notifications must not release observers from an outer attached traversal.
			if (_groupNotificationDepth == 0)
				_groupNotificationStartedDetached = _attachedRecyclerViews == 0;
			_groupNotificationDepth++;
			if (!_groupNotificationCleanupScheduled)
				_groupNotificationCleanupScheduled = ItemsView.Dispatcher.Dispatch(ResetGroupNotificationDepth);
		}

		void ResetGroupNotificationDepth()
		{
			_groupNotificationDepth = 0;
			_groupNotificationCleanupScheduled = false;
			_atLastGroupNotificationObserver = false;
			_lastGroupNotificationObserverRemoved = false;
		}

		void StopObservingGroupCounts()
		{
			_firstGroupNotificationObserver = null;
			_observerBelowGroupNotificationTail = null;
			_atLastGroupNotificationObserver = false;
			_lastGroupNotificationObserverRemoved = false;
			if (_groupCountObserver is { } observer)
			{
				UnregisterGroupCountObserver(observer);
				_groupCountObserver = null;
			}
			ReleaseRetiredGroupCountObservers();
			if (_groupNotificationTail is { } tail)
			{
				if (!this.IsDisposed())
				{
					base.UnregisterAdapterDataObserver(tail);
					tail.Dispose();
				}
				_groupNotificationTail = null;
			}
		}

		void ReleaseRetiredGroupCountObservers()
		{
			if (_retiredGroupCountObservers is not { } observers)
				return;

			foreach (var observer in observers)
				UnregisterGroupCountObserver(observer);
			observers.Clear();
		}

		void UnregisterGroupCountObserver(GroupCountObserver observer)
		{
			// Java.Interop releases the adapter's peer as soon as Dispose(bool) returns, so
			// dispatched cleanup can run after the native adapter is gone. Its observers are
			// then released with it; disposing them could break a Java traversal still in progress.
			if (this.IsDisposed())
				return;

			base.UnregisterAdapterDataObserver(observer);
			observer.Dispose();
		}

		protected virtual void ItemsViewPropertyChanged(object sender, System.ComponentModel.PropertyChangedEventArgs property)
		{
			if (property.Is(Microsoft.Maui.Controls.ItemsView.ItemTemplateProperty))
			{
				UpdateUsingItemTemplate();
			}
		}

		public override void OnViewRecycled(Object holder)
		{
			// A holder that still has an adapter position was scrolled out of view. Its view stays a
			// logical child of the ItemsView while the holder is pooled, so binding it again only
			// changes its BindingContext; the holder removes it when RecyclerView releases it from
			// the pool. The views of removed items, or of a data set that changed, leave now.
			if (holder is TemplatedItemViewHolder templatedItemViewHolder)
			{
				if (ItemsView.Handler?.PlatformView is not IItemViewRecycling { KeepItemViewsParented: true }
					|| templatedItemViewHolder.AbsoluteAdapterPosition == RecyclerView.NoPosition)
				{
					templatedItemViewHolder.Recycle(ItemsView);
				}
				else
				{
					templatedItemViewHolder.ListenForPoolRelease();
				}
			}
			else if (holder is RebindableFooterViewHolder footerViewHolder)
			{
				footerViewHolder.Recycle(ItemsView);
			}

			base.OnViewRecycled(holder);
		}

		public override void OnBindViewHolder(RecyclerView.ViewHolder holder, int position)
		{
			switch (holder)
			{
				case TextViewHolder textViewHolder:
					var textItem = GetItemForBinding(position, out var textItemIsDeferred);
					textViewHolder.TextView.Text = textItem.ToString();
					OnItemBound(holder, textItem, textItemIsDeferred);
					break;
				case TemplatedItemViewHolder templatedItemViewHolder:
					var item = GetItemForBinding(position, out var itemIsDeferred);
					BindTemplatedItemViewHolder(templatedItemViewHolder, item);
					OnItemBound(holder, item, itemIsDeferred);
					break;
			}
		}

		private protected virtual object GetItemForBinding(int position, out bool isDeferred)
		{
			isDeferred = false;
			return ItemsSource.GetItem(position);
		}

		private protected virtual void OnItemBound(RecyclerView.ViewHolder holder, object item, bool isDeferred)
		{
		}

		protected virtual bool IsSelectionEnabled(ViewGroup parent, int viewType) => true;

		public override RecyclerView.ViewHolder OnCreateViewHolder(ViewGroup parent, int viewType)
		{
			var context = parent.Context;

			if (viewType == ItemViewType.TextItem)
			{
				return new TextViewHolder(context, IsSelectionEnabled(parent, viewType)) { UsesAdapterClickPolicy = true };
			}

			var itemContentView = _createItemContentView.Invoke(ItemsView, context);
			var tapOnly = ItemsView is SelectableItemsView { SelectionMode: SelectionMode.None, IsItemTapEnabled: true };

			// See if our cached templates have a match
			var template = _viewTypeDataTemplates.TryGetValue(viewType, out var dataTemplate) ? dataTemplate : ItemsView.ItemTemplate;
			return new TemplatedItemViewHolder(itemContentView, template, IsSelectionEnabled(parent, viewType), tapOnly) { UsesAdapterClickPolicy = true };
		}

		public override int ItemCount => ItemsSource.Count;

		System.Collections.Generic.Dictionary<int, DataTemplate> _viewTypeDataTemplates = new();

		public override int GetItemViewType(int position)
		{
			if (_usingItemTemplate)
			{
				if (_itemTemplateSelector is null)
					return ItemViewType.TemplatedItem;

				var item = ItemsSource?.GetItem(position);

				var template = _itemTemplateSelector?.SelectTemplate(item, ItemsView);
				var id = template?.Id ?? ItemViewType.TemplatedItem;

				// Cache the data template for future use
				_viewTypeDataTemplates.TryAdd(id, template);
				return id;
			}

			// No template, just use the Text view
			return ItemViewType.TextItem;
		}

		protected override void Dispose(bool disposing)
		{
			if (!_disposed)
			{
				_disposed = true;
				if (disposing)
				{
					ItemsSource?.Dispose();
					CreatedGroupedSource = null;
					_replacementGroupedSources = null;
					_groupedSourceWrapper = default;
					_groupedSourceDisposalState = null;
					ItemsView.PropertyChanged -= ItemsViewPropertyChanged;

					if (_groupCountObserver is { } observer)
					{
						// The observer below the tail occupies slot zero. Once only that
						// callback can remain, removing our observers cannot shift another callback.
						var synchronous = _attachedRecyclerViews == 0 && !observer.IsDispatching
							&& (_groupNotificationDepth == 0 && !_otherObserverRemoved
							|| AppContext.TryGetSwitch("Microsoft.Maui.Controls.Android.AssumeNoReentrantDetachedGroupedAdapterDisposal",
								out var enabled) && enabled);
						if (synchronous)
							StopObservingGroupCounts();
						else if (ItemsView.Dispatcher.Dispatch(FinishDisposingGroupCounts))
							return;
					}
				}

				base.Dispose(disposing);
			}
		}

		void FinishDisposingGroupCounts()
		{
			StopObservingGroupCounts();
			base.Dispose(true);
		}

		public override long GetItemId(int position)
		{
			return position;
		}

		public virtual int GetPositionForItem(object item)
		{
			return ItemsSource.GetPosition(item);
		}

		protected virtual void BindTemplatedItemViewHolder(TemplatedItemViewHolder templatedItemViewHolder, object context)
		{
			templatedItemViewHolder.Bind(context, ItemsView);
		}

		/// <summary>
		/// Clears any cached item size used by the MeasureFirstItem sizing strategy.
		/// Called when the RecyclerView's size changes (e.g., after an orientation change).
		/// </summary>
		internal virtual void ClearMeasureCache()
		{
		}

		void UpdateUsingItemTemplate()
		{
			_usingItemTemplate = ItemsView.ItemTemplate != null;
			_itemTemplateSelector = ItemsView.ItemTemplate as DataTemplateSelector;
		}

		sealed class GroupNotificationTail(ItemsViewAdapter<TItemsView, TItemsViewSource> adapter) : RecyclerView.AdapterDataObserver
		{
			void Complete(bool finishDetachedCleanup)
			{
				if (adapter._groupNotificationDepth != 0)
				{
					adapter._groupNotificationDepth--;
					adapter._atLastGroupNotificationObserver = adapter._groupNotificationDepth == 0
						&& adapter._observerBelowGroupNotificationTail != null;
					if (adapter._groupNotificationDepth == 0 && adapter._synchronousGroupDetachment)
					{
						// Any observer above the tail that removed itself has returned.
						// Only slot zero can still run, and cleanup cannot shift it.
						adapter._otherObserverRemoved = false;
					}
					if (finishDetachedCleanup && adapter._groupNotificationDepth == 0
						&& !adapter._atLastGroupNotificationObserver
						&& !adapter._disposed && adapter._attachedRecyclerViews == 0
						&& adapter._allowCleanupAfterDetachedObserverRemoval && adapter._synchronousGroupDetachment
						&& adapter._otherAdapterObservers is not { Count: > 0 }
						&& adapter._groupCountObserver is { IsDispatching: false })
					{
						// The tail occupies slot zero after the detached app observer removes itself.
						adapter.StopObservingGroupCounts();
					}
				}
			}

			public override void OnChanged() => Complete(adapter._groupNotificationStartedDetached);
			public override void OnItemRangeInserted(int positionStart, int itemCount) => Complete(adapter._groupNotificationStartedDetached);
			public override void OnItemRangeRemoved(int positionStart, int itemCount) => Complete(adapter._groupNotificationStartedDetached);
			public override void OnItemRangeMoved(int fromPosition, int toPosition, int itemCount) => Complete(adapter._groupNotificationStartedDetached);
			public override void OnItemRangeChanged(int positionStart, int itemCount) => Complete(finishDetachedCleanup: true);
			public override void OnItemRangeChanged(int positionStart, int itemCount, Object payload) => Complete(finishDetachedCleanup: true);
		}

		sealed class GroupCountObserver : RecyclerView.AdapterDataObserver
		{
			readonly ItemsViewAdapter<TItemsView, TItemsViewSource> _adapter;
			int _dispatchDepth;

			public GroupCountObserver(ItemsViewAdapter<TItemsView, TItemsViewSource> adapter) => _adapter = adapter;

			ObservableGroupedSource ActiveSource => !_adapter._disposed
				&& (_adapter._attachedRecyclerViews != 0 || _adapter._otherAdapterObservers is { Count: > 0 })
				? _adapter.GroupedSource : null;

			public bool IsDispatching => _dispatchDepth != 0;

			enum Notification { Reset, Insert, Remove, Move, Change }

			void Reconcile(Notification notification, int position = 0, int count = 0, int toPosition = 0)
			{
				if (!ReferenceEquals(_adapter._groupCountObserver, this))
					return;

				// The tail also runs on nested notifications after reconciliation has stopped.
				_adapter.MarkGroupNotificationPending();
				if (ActiveSource is not { } source)
					return;

				_dispatchDepth++;
				try
				{
					switch (notification)
					{
						case Notification.Reset: source.UpdateGroupCounts(); break;
						case Notification.Insert: source.ReconcileNativeGroupCount(position, count); break;
						case Notification.Remove: source.ReconcileNativeGroupCount(position, -count); break;
						case Notification.Move: source.ReconcileNativeGroupMove(position, toPosition, count); break;
						case Notification.Change: source.ReconcileNativeGroupChange(position, count); break;
					}
				}
				finally
				{
					_dispatchDepth--;
				}
			}

			public override void OnChanged() => Reconcile(Notification.Reset);

			public override void OnItemRangeInserted(int positionStart, int itemCount) =>
				Reconcile(Notification.Insert, positionStart, itemCount);

			public override void OnItemRangeRemoved(int positionStart, int itemCount) =>
				Reconcile(Notification.Remove, positionStart, itemCount);

			public override void OnItemRangeMoved(int fromPosition, int toPosition, int itemCount) =>
				Reconcile(Notification.Move, fromPosition, itemCount, toPosition);

			public override void OnItemRangeChanged(int positionStart, int itemCount) =>
				Reconcile(Notification.Change, positionStart, itemCount);

			public override void OnItemRangeChanged(int positionStart, int itemCount, Object payload) =>
				Reconcile(Notification.Change, positionStart, itemCount);
		}
	}
}
