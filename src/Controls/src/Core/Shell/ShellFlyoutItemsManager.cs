#nullable disable
using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace Microsoft.Maui.Controls
{
	internal class ShellFlyoutItemsManager
	{
		readonly Shell _shell;
		readonly Action _notifyHandler;
		List<List<Element>> _lastGeneratedFlyoutItems;
		EventHandler _flyoutItemsChanged;
		IShellController ShellController => _shell;
		ReadOnlyObservableCollectionWithSource<IReadOnlyList<Element>> _flyoutItemsReadonly;

		// While nothing has read the flyout items or subscribed to changes and the Shell has no handler,
		// structural changes only mark the grouping as stale. This avoids regenerating the whole grouping
		// for every item added while a Shell is being constructed.
		bool _isObserved;
		bool _isDirty;
		bool _notifyingChanges;
		bool _syncingCollection;
		bool _needsCollectionSync;

		const int SmallWindow = 8;
		HashSet<Element> _window;

		public event EventHandler FlyoutItemsChanged
		{
			add
			{
				EnsureUpToDate();
				_flyoutItemsChanged += value;
			}
			remove { _flyoutItemsChanged -= value; }
		}

		public IEnumerable FlyoutItems
		{
			get
			{
				EnsureUpToDate();
				return _flyoutItemsReadonly;
			}
		}

		public ShellFlyoutItemsManager(Shell shell, Action notifyHandler = null)
		{
			_shell = shell;
			_notifyHandler = notifyHandler;
			_flyoutItemsReadonly = new ReadOnlyObservableCollectionWithSource<IReadOnlyList<Element>>();
		}

		void EnsureUpToDate()
		{
			_isObserved = true;
			if (!_notifyingChanges && !_syncingCollection)
				ProcessPendingChanges(notify: false);
		}

		void ProcessPendingChanges(bool notify)
		{
			if (_isDirty)
			{
				_isDirty = false;
				if (UpdateFlyoutGroupings())
				{
					_needsCollectionSync = true;
					if (notify)
						NotifyFlyoutItemsChanged();
				}
			}

			var wasSyncing = _syncingCollection;
			_syncingCollection = true;
			try
			{
				while (_needsCollectionSync)
				{
					var grouping = _lastGeneratedFlyoutItems;
					_needsCollectionSync = false;
					var succeeded = false;
					try
					{
						SyncFlyoutItemsToReadOnlyCollection(grouping);
						succeeded = true;
					}
					finally
					{
						if (!succeeded)
							_needsCollectionSync = true;
					}
				}
			}
			finally
			{
				_syncingCollection = wasSyncing;
			}
		}

		void NotifyFlyoutItemsChanged()
		{
			var wasNotifying = _notifyingChanges;
			_notifyingChanges = true;
			try
			{
				_notifyHandler?.Invoke();
				_flyoutItemsChanged?.Invoke(this, EventArgs.Empty);
			}
			finally
			{
				_notifyingChanges = wasNotifying;
			}
		}

		void SyncFlyoutItemsToReadOnlyCollection(List<List<Element>> grouping)
		{
			var flyoutItems = _flyoutItemsReadonly.List;

			// sync the number of groups
			for (var i = flyoutItems.Count; i < grouping.Count; i++)
			{
				flyoutItems.Add(new ReadOnlyObservableCollectionWithSource<Element>());
				if (!ReferenceEquals(grouping, _lastGeneratedFlyoutItems))
					return;
			}

			for (var i = flyoutItems.Count - 1; i >= grouping.Count; i--)
			{
				flyoutItems.RemoveAt(i);
				if (!ReferenceEquals(grouping, _lastGeneratedFlyoutItems))
					return;
			}

			for (var i = 0; i < grouping.Count; i++)
			{
				SyncGroup(grouping, grouping[i], ((ReadOnlyObservableCollectionWithSource<Element>)flyoutItems[i]).List);
				if (!ReferenceEquals(grouping, _lastGeneratedFlyoutItems))
					return;
			}
		}

		// Brings dest in line with source using the fewest collection changes we can find cheaply.
		// Elements are unique within a group, so the common prefix and suffix are identical on both sides
		// and only the window between them needs to be diffed. A typical structural change (one item added,
		// removed or hidden) produces a window of one item, so syncing a group is O(n) with no allocations.
		void SyncGroup(List<List<Element>> grouping, List<Element> source, ObservableCollection<Element> dest)
		{
			var min = Math.Min(source.Count, dest.Count);
			var start = 0;
			while (start < min && Equals(source[start], dest[start]))
				start++;

			if (start == source.Count && start == dest.Count)
				return;

			var suffix = 0;
			while (suffix < min - start && Equals(source[source.Count - 1 - suffix], dest[dest.Count - 1 - suffix]))
				suffix++;

			var sourceEnd = source.Count - suffix;
			var useSets = sourceEnd - start > SmallWindow || dest.Count - suffix - start > SmallWindow;
			// Nested collection notifications can synchronize a newer grouping before this pass returns.
			var window = useSets ? _window ?? new HashSet<Element>() : null;
			if (window is not null && ReferenceEquals(_window, window))
				_window = null;

			try
			{
				if (window is not null)
				{
					for (var j = start; j < sourceEnd; j++)
						window.Add(source[j]);
				}

				for (var j = dest.Count - suffix - 1; j >= start; j--)
				{
					var item = dest[j];
					if (window is not null ? !window.Contains(item) : source.IndexOf(item, start, sourceEnd - start) < 0)
					{
						dest.RemoveAt(j);
						if (!ReferenceEquals(grouping, _lastGeneratedFlyoutItems))
							return;
					}
				}

				if (window is not null)
				{
					window.Clear();
					for (var j = start; j < dest.Count - suffix; j++)
						window.Add(dest[j]);
				}

				for (var j = start; j < sourceEnd; j++)
				{
					var item = source[j];

					if (j < dest.Count && Equals(dest[j], item))
						continue;

					var destIndex = window is null || window.Contains(item)
						? IndexOf(dest, item, j + 1, dest.Count - suffix)
						: -1;

					if (destIndex >= 0)
						dest.Move(destIndex, j);
					else if (j < dest.Count)
						dest.Insert(j, item);
					else
						dest.Add(item);

					if (!ReferenceEquals(grouping, _lastGeneratedFlyoutItems))
						return;
				}
			}
			finally
			{
				if (window is not null)
				{
					window.Clear();
					_window = window;
				}
			}

			static int IndexOf(ObservableCollection<Element> list, Element item, int from, int to)
			{
				for (var k = from; k < to; k++)
				{
					if (Equals(list[k], item))
						return k;
				}

				return -1;
			}
		}

		public void CheckIfFlyoutItemsChanged()
		{
			_isDirty = true;
			if (!_isObserved && _shell.Handler is null)
				return;

			ProcessPendingChanges(notify: true);
		}

		public List<List<Element>> GenerateFlyoutGrouping()
		{
			EnsureUpToDate();

			if (_lastGeneratedFlyoutItems == null)
				UpdateFlyoutGroupings();

			return _lastGeneratedFlyoutItems;
		}

		bool UpdateFlyoutGroupings()
		{
			// The idea here is to create grouping such that the Flyout would
			// render correctly if it renderered each item in the groups in order
			// but put a line between the groups. This is needed because our grouping can
			// actually go 3 layers deep.

			// Ideally this lets us control where lines are drawn in the core code
			// just by changing how we generate these groupings

			var result = new List<List<Element>>();

			var currentGroup = new List<Element>();

			foreach (var shellItem in ShellController.GetItems())
			{
				if (!ShowInFlyoutMenu(shellItem))
					continue;

				if (Routing.IsImplicit(shellItem) || shellItem.FlyoutDisplayOptions == FlyoutDisplayOptions.AsMultipleItems)
				{
					if (shellItem.FlyoutDisplayOptions == FlyoutDisplayOptions.AsMultipleItems)
						IncrementGroup();

					foreach (var shellSection in (shellItem as IShellItemController).GetItems())
					{
						if (!ShowInFlyoutMenu(shellSection))
							continue;

						var shellContents = ((IShellSectionController)shellSection).GetItems();
						if (Routing.IsImplicit(shellSection) || shellSection.FlyoutDisplayOptions == FlyoutDisplayOptions.AsMultipleItems)
						{
							foreach (var shellContent in shellContents)
							{
								if (!ShowInFlyoutMenu(shellContent))
									continue;

								currentGroup.Add(shellContent);
								if (shellContent == shellSection.CurrentItem)
								{
									AddMenuItems(shellContent.MenuItems);
								}
							}

							if (shellSection.FlyoutDisplayOptions == FlyoutDisplayOptions.AsMultipleItems)
								IncrementGroup();
						}
						else
						{
							if (!(shellSection.Parent is TabBar))
							{
								if (Routing.IsImplicit(shellSection) && shellContents.Count == 1)
								{
									if (!ShowInFlyoutMenu(shellContents[0]))
										continue;

									currentGroup.Add(shellContents[0]);
								}
								else
									currentGroup.Add(shellSection);
							}

							// If we have only a single child we will also show the items menu items
							if (shellContents.Count == 1 && shellSection == shellItem.CurrentItem && shellSection.CurrentItem.MenuItems.Count > 0)
							{
								AddMenuItems(shellSection.CurrentItem.MenuItems);
							}
						}
					}

					if (shellItem.FlyoutDisplayOptions == FlyoutDisplayOptions.AsMultipleItems)
						IncrementGroup();
				}
				else
				{
					if (!(shellItem is TabBar))
						currentGroup.Add(shellItem);
				}
			}

			IncrementGroup();

			// If the flyout groupings haven't changed just return
			// the same instance so the caller knows it hasn't changed
			// at a later point this will all get converted to an observable collection
			if (_lastGeneratedFlyoutItems?.Count == result.Count)
			{
				bool hasChanged = false;
				for (var i = 0; i < result.Count && !hasChanged; i++)
				{
					var topLevelNew = result[i];
					var topLevelPrevious = _lastGeneratedFlyoutItems[i];

					if (topLevelNew.Count != topLevelPrevious.Count)
					{
						hasChanged = true;
						break;
					}

					for (var j = 0; j < topLevelNew.Count; j++)
					{
						if (topLevelNew[j] != topLevelPrevious[j])
						{
							hasChanged = true;
							break;
						}
					}

				}

				if (!hasChanged)
					return false;
			}

			_lastGeneratedFlyoutItems = result;
			return true;

			bool ShowInFlyoutMenu(BindableObject bo)
			{
				if (bo is MenuShellItem msi)
					return Shell.GetFlyoutItemIsVisible(msi.MenuItem);

				return Shell.GetFlyoutItemIsVisible(bo);
			}

			void AddMenuItems(MenuItemCollection menuItems)
			{
				foreach (var item in menuItems)
				{
					if (ShowInFlyoutMenu(item))
						currentGroup.Add(item);
				}
			}

			void IncrementGroup()
			{
				if (currentGroup.Count > 0)
				{
					result.Add(currentGroup);
					currentGroup = new List<Element>();
				}
			}
		}

		class ReadOnlyObservableCollectionWithSource<T> : ReadOnlyObservableCollection<T>
		{
			public ReadOnlyObservableCollectionWithSource() : this(new ObservableCollection<T>())
			{
			}

			public ReadOnlyObservableCollectionWithSource(ObservableCollection<T> list) : base(list)
			{
				List = list;
			}

			public ObservableCollection<T> List { get; }
		}
	}
}
