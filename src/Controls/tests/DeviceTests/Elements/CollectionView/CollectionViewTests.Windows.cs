#nullable enable annotations

using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Handlers.Items;
using Microsoft.Maui.Controls.Handlers.Items2;
using Microsoft.Maui.Controls.Platform;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Automation.Provider;
using Xunit;
using static Microsoft.Maui.DeviceTests.AssertHelpers;
using DataTemplate = Microsoft.Maui.Controls.DataTemplate;
using WSetter = Microsoft.UI.Xaml.Setter;
using System.Reflection;

namespace Microsoft.Maui.DeviceTests
{
	public partial class CollectionViewTests
	{
		[Fact]
		public Task TemplatedBoxedObservableGroupUpdatesWhenItemsChange() =>
			InvokeOnMainThreadAsync(() =>
			{
				var items = new ObservableCollection<string> { "A" };
				var owner = new CollectionView();
				var projection = new GroupedItemTemplateCollection2(
					new object[] { new BoxedObservableGroup(items) }, new Controls.DataTemplate(() => new Label()), null, null, owner);
				try
				{
					items.Add("B");
					Assert.Equal(new object[] { "A", "B" }, projection.Cast<ItemTemplateContext2>().Select(row => row.Item));
					items.RemoveAt(0);
					Assert.Equal("B", Assert.IsType<ItemTemplateContext2>(Assert.Single(projection)).Item);
				}
				finally
				{
					projection.CleanUp();
					GC.KeepAlive(owner);
				}
			});

		readonly struct BoxedObservableGroup(IEnumerable rows, ObservableCollection<string> items) : IEnumerable, INotifyCollectionChanged
		{
			public BoxedObservableGroup(ObservableCollection<string> items) : this(items, items) { }

			public event NotifyCollectionChangedEventHandler CollectionChanged
			{
				add => items.CollectionChanged += value;
				remove => items.CollectionChanged -= value;
			}

			public IEnumerator GetEnumerator() => rows.GetEnumerator();
		}

		[Fact]
		public Task UntemplatedReboxedGroupKeepsQueuedChildInsert() =>
			InvokeOnMainThreadAsync(async () =>
			{
				var items = new ObservableCollection<string> { "A" };
				var groups = new ObservableCollection<BoxedObservableGroup> { new(items) };
				var owner = new CollectionView { IsGrouped = true };
				owner.ItemTapped += (_, _) => { };
				var projection = new GroupedItemTemplateCollection2(groups, null, null, null, owner);
				try
				{
					var worker = new System.Threading.Thread(() => items.Add("B"));
					worker.Start();
					Assert.True(worker.Join(TimeSpan.FromSeconds(10)));

					groups.Add(new(new ObservableCollection<string> { "C" }));
					Assert.Equal(new object[] { "A", "C" }, projection);
					await AssertEventually(() => projection.Count == 3);
					Assert.Equal(new object[] { "A", "B", "C" }, projection);

					items.Add("D");
					Assert.Equal(new object[] { "A", "B", "D", "C" }, projection);
				}
				finally
				{
					projection.CleanUp();
					GC.KeepAlive(owner);
				}
			});

		[Fact]
		public Task RepeatedTemplatedGroupUpdatesEachOccurrenceWithoutReset() =>
			InvokeOnMainThreadAsync(() =>
			{
				var repeated = new ObservableCollection<string> { "A", "B" };
				var owner = new CollectionView();
				var template = new Controls.DataTemplate(() => new Label());
				var groups = new ObservableCollection<object> { repeated, new[] { "Unrelated" }, repeated };
				var projection = new GroupedItemTemplateCollection2(groups, template, template, template, owner);
				try
				{
					var unrelated = projection[5];
					var changes = new List<(NotifyCollectionChangedAction Action, int Index)>();
					projection.CollectionChanged += (_, args) => changes.Add(
						(args.Action, args.Action == NotifyCollectionChangedAction.Remove ? args.OldStartingIndex : args.NewStartingIndex));

					repeated[0] = "C";
					Assert.Equal(new[] { (NotifyCollectionChangedAction.Replace, 1), (NotifyCollectionChangedAction.Replace, 8) }, changes);
					Assert.Same(unrelated, projection[5]);
					Assert.Equal("C", Assert.IsType<ItemTemplateContext2>(projection[1]).Item);
					Assert.Equal("C", Assert.IsType<ItemTemplateContext2>(projection[8]).Item);

					changes.Clear();
					repeated.Insert(1, "D");
					Assert.Equal(new[] { (NotifyCollectionChangedAction.Add, 2), (NotifyCollectionChangedAction.Add, 10) }, changes);
					Assert.Same(unrelated, projection[6]);
					Assert.Equal("D", Assert.IsType<ItemTemplateContext2>(projection[2]).Item);
					Assert.Equal("D", Assert.IsType<ItemTemplateContext2>(projection[10]).Item);

					changes.Clear();
					repeated.RemoveAt(2);
					Assert.Equal(new[] { (NotifyCollectionChangedAction.Remove, 3), (NotifyCollectionChangedAction.Remove, 10) }, changes);
					Assert.Same(unrelated, projection[5]);

					changes.Clear();
					repeated.Move(1, 0);
					Assert.Equal(new[]
					{
						(NotifyCollectionChangedAction.Remove, 2), (NotifyCollectionChangedAction.Add, 1),
						(NotifyCollectionChangedAction.Remove, 9), (NotifyCollectionChangedAction.Add, 8)
					}, changes);
					Assert.Equal(new object[] { "D", "C", "Unrelated", "D", "C" },
						projection.Cast<ItemTemplateContext2>().Where(row => !row.IsHeader && !row.IsFooter).Select(row => row.Item));
					Assert.Same(unrelated, projection[5]);

					changes.Clear();
					repeated.Clear();
					Assert.Equal((NotifyCollectionChangedAction.Reset, -1), Assert.Single(changes));
					Assert.Equal("Unrelated", Assert.Single(projection.Cast<ItemTemplateContext2>().Where(row => !row.IsHeader && !row.IsFooter)).Item);

					repeated.Add("C");
					groups.RemoveAt(0);
					changes.Clear();
					repeated[0] = "E";
					Assert.Equal((NotifyCollectionChangedAction.Replace, 4), Assert.Single(changes));
					Assert.Equal("E", Assert.IsType<ItemTemplateContext2>(projection[4]).Item);
				}
				finally
				{
					projection.CleanUp();
					GC.KeepAlive(owner);
				}
			});

		[Fact]
		public Task RepeatedTemplatedGroupDoesNotReplayAddAfterReentrantRebuild() =>
			InvokeOnMainThreadAsync(() =>
			{
				var repeated = new ObservableCollection<string> { "A" };
				var owner = new CollectionView();
				var template = new Controls.DataTemplate(() => new Label());
				var groups = new ObservableCollection<object> { repeated, new[] { "Unrelated" }, repeated };
				var projection = new GroupedItemTemplateCollection2(groups, template, null, null, owner);
				try
				{
					var changes = new List<(NotifyCollectionChangedAction Action, int Index)>();
					projection.CollectionChanged += (_, args) =>
					{
						changes.Add((args.Action, args.NewStartingIndex));
						if (changes.Count == 1 && args.Action == NotifyCollectionChangedAction.Add)
							groups.Insert(0, new[] { "New group item" });
					};

					repeated.Add("B");

					Assert.Equal(new[] { (NotifyCollectionChangedAction.Add, 1), (NotifyCollectionChangedAction.Reset, -1) }, changes);
					Assert.Equal(new object[] { "New group item", "A", "B", "Unrelated", "A", "B" }, projection.Cast<ItemTemplateContext2>().Select(row => row.Item));
				}
				finally
				{
					projection.CleanUp();
					GC.KeepAlive(owner);
				}
			});

		[Theory]
		[InlineData(1)]
		[InlineData(2)]
		public Task RepeatedUntemplatedGroupReconcilesNestedIncrementalChanges(int triggerOccurrence) =>
			InvokeOnMainThreadAsync(() =>
			{
				var group = new ObservableCollection<string> { "A" };
				var owner = new CollectionView();
				var projection = new GroupedItemTemplateCollection2(new[] { group, group, group }, null, null, null, owner);
				try
				{
					var actions = new List<NotifyCollectionChangedAction>();
					projection.CollectionChanged += (_, args) =>
					{
						actions.Add(args.Action);
						if (args.Action == NotifyCollectionChangedAction.Add && actions.Count == triggerOccurrence)
							group.Insert(0, "C");
					};

					group.Add("B");

					Assert.Equal(Enumerable.Repeat(NotifyCollectionChangedAction.Add, triggerOccurrence)
						.Append(NotifyCollectionChangedAction.Reset), actions);
					Assert.Equal(new object[] { "C", "A", "B", "C", "A", "B", "C", "A", "B" }, projection);
					Assert.True(projection.TryGetUntemplatedGroupRow(8, out var occurrence, out var indexInGroup));
					Assert.Equal(2, occurrence!.Occurrence);
					Assert.Equal(2, indexInGroup);
				}
				finally
				{
					projection.CleanUp();
					GC.KeepAlive(owner);
				}
			});

		[Fact]
		public Task UntemplatedGroupSupportsUnequalReplaceAndRangeMove() =>
			InvokeOnMainThreadAsync(() =>
			{
				var group = new RangeNotifyingGroup { "A", "B", "C", "D", "E", "F" };
				var owner = new CollectionView();
				var projection = new GroupedItemTemplateCollection2(new[] { group }, null, null, null, owner);
				try
				{
					group.MoveRange(1, 3, 2);
					Assert.Equal(new object[] { "A", "D", "E", "B", "C", "F" }, projection);
					group.ReplaceWithRange(1, "X", "Y");
					Assert.Equal(new object[] { "A", "X", "Y", "E", "B", "C", "F" }, projection);
					Assert.True(projection.TryGetUntemplatedGroupRow(6, out _, out var indexInGroup));
					Assert.Equal(6, indexInGroup);
				}
				finally
				{
					projection.CleanUp();
					GC.KeepAlive(owner);
				}
			});

		[Theory]
		[InlineData(NotifyCollectionChangedAction.Add)]
		[InlineData(NotifyCollectionChangedAction.Remove)]
		[InlineData(NotifyCollectionChangedAction.Replace)]
		public Task UntemplatedGroupRebuildsAfterUnknownChangeIndex(NotifyCollectionChangedAction action) =>
			InvokeOnMainThreadAsync(() =>
			{
				var group = new RangeNotifyingGroup { "A", "B", "C" };
				var owner = new CollectionView();
				var projection = new GroupedItemTemplateCollection2(new[] { group, group }, null, null, null, owner);
				try
				{
					var changes = new List<NotifyCollectionChangedAction>();
					projection.CollectionChanged += (_, args) => changes.Add(args.Action);
					group.ChangeWithoutIndex(action);

					Assert.Equal(NotifyCollectionChangedAction.Reset, Assert.Single(changes));
					Assert.Equal(group.Concat(group), projection.Cast<string>());
				}
				finally
				{
					projection.CleanUp();
					GC.KeepAlive(owner);
				}
			});

		[Theory]
		[InlineData(true)]
		[InlineData(false)]
		public Task IndexlessTemplatedGroupAddOnlyKeepsUnrelatedRowsForAppend(bool append) =>
			InvokeOnMainThreadAsync(() =>
			{
				var group = new RangeNotifyingGroup { "A", "B" };
				var owner = new CollectionView();
				var projection = new GroupedItemTemplateCollection2(
					new[] { group, new RangeNotifyingGroup { "Sibling" } }, new DataTemplate(() => new Label()), null, null, owner);
				try
				{
					var unrelated = projection[2];
					var changes = new List<NotifyCollectionChangedEventArgs>();
					projection.CollectionChanged += (_, args) => changes.Add(args);

					if (append)
						group.AppendWithoutIndex("C");
					else
						group.ChangeWithoutIndex(NotifyCollectionChangedAction.Add);

					var change = Assert.Single(changes);
					if (append)
					{
						Assert.Equal(NotifyCollectionChangedAction.Add, change.Action);
						Assert.Equal(2, change.NewStartingIndex);
						Assert.Same(unrelated, projection[3]);
					}
					else
					{
						Assert.Equal(NotifyCollectionChangedAction.Reset, change.Action);
					}
					Assert.Equal(group.Append("Sibling"), projection.Cast<ItemTemplateContext2>().Select(row => Assert.IsType<string>(row.Item)));
				}
				finally
				{
					projection.CleanUp();
					GC.KeepAlive(owner);
				}
			});

		[Theory]
		[InlineData(0, false, false, NotifyCollectionChangedAction.Remove)]
		[InlineData(0, true, false, NotifyCollectionChangedAction.Remove)]
		[InlineData(0, true, true, NotifyCollectionChangedAction.Reset)]
		[InlineData(1, false, false, NotifyCollectionChangedAction.Reset)]
		[InlineData(1, true, false, NotifyCollectionChangedAction.Remove)]
		[InlineData(1, true, true, NotifyCollectionChangedAction.Reset)]
		public Task IndexlessTemplatedGroupRemovalPreservesVerifiedPrefixRemoval(
			int index, bool repeatedIdentity, bool observeTaps, NotifyCollectionChangedAction expected) =>
			InvokeOnMainThreadAsync(() =>
			{
				var group = repeatedIdentity
					? new RangeNotifyingGroup { "A", "A", "B" }
					: new RangeNotifyingGroup { "A", "B", "C" };
				var owner = new CollectionView();
				if (observeTaps)
					owner.ItemTapped += (_, _) => { };
				var projection = new GroupedItemTemplateCollection2(
					new[] { group, new RangeNotifyingGroup { "Sibling" } }, new DataTemplate(() => new Label()), null, null, owner);
				try
				{
					var survivor = projection[1];
					var sibling = projection[3];
					var first = projection[0];
					var changes = new List<NotifyCollectionChangedEventArgs>();
					projection.CollectionChanged += (_, args) => changes.Add(args);

					group.RemoveWithoutIndex(index);

					var change = Assert.Single(changes);
					Assert.Equal(expected, change.Action);
					Assert.Equal(group.Append("Sibling"), projection.Cast<ItemTemplateContext2>().Select(row => Assert.IsType<string>(row.Item)));
					if (expected == NotifyCollectionChangedAction.Remove)
					{
						Assert.Equal(0, change.OldStartingIndex);
						Assert.Same(survivor, projection[0]);
						Assert.Same(sibling, projection[2]);
					}
					else if (repeatedIdentity)
					{
						Assert.NotSame(first, projection[0]);
					}
				}
				finally
				{
					projection.CleanUp();
					GC.KeepAlive(owner);
				}
			});

		[Theory]
		[InlineData(0, false, false, false, NotifyCollectionChangedAction.Replace)]
		[InlineData(0, false, true, true, NotifyCollectionChangedAction.Replace)]
		[InlineData(0, true, true, false, NotifyCollectionChangedAction.Replace)]
		[InlineData(1, false, false, false, NotifyCollectionChangedAction.Reset)]
		[InlineData(1, true, true, true, NotifyCollectionChangedAction.Reset)]
		public Task IndexlessTemplatedGroupReplacementPreservesVerifiedPrefix(
			int index, bool repeatedIdentity, bool sameIdentity, bool observeTaps, NotifyCollectionChangedAction expected) =>
			InvokeOnMainThreadAsync(() =>
			{
				var group = new RangeNotifyingGroup { "A", repeatedIdentity ? "A" : "B" };
				if (repeatedIdentity)
					group.Add("B");
				var owner = new CollectionView();
				if (observeTaps)
					owner.ItemTapped += (_, _) => { };
				var template = new DataTemplate(() => new Label());
				var projection = new GroupedItemTemplateCollection2(
					new[] { group, new RangeNotifyingGroup { "Sibling" } }, template, template, template, owner);
				try
				{
					var siblingIndex = group.Count + 3;
					var sibling = projection[siblingIndex];
					var first = projection[1];
					var survivor = projection[2];
					var changes = new List<NotifyCollectionChangedEventArgs>();
					projection.CollectionChanged += (_, args) => changes.Add(args);

					var replacement = sameIdentity ? group[index] : "C";
					group.ReplaceWithoutIndex(index, replacement);

					var change = Assert.Single(changes);
					Assert.Equal(expected, change.Action);
					Assert.Equal(replacement, Assert.IsType<ItemTemplateContext2>(projection[index + 1]).Item);
					if (index == 0)
					{
						Assert.Equal(1, change.NewStartingIndex);
						Assert.NotSame(first, projection[1]);
						Assert.Same(survivor, projection[2]);
						Assert.Same(sibling, projection[siblingIndex]);
					}
				}
				finally
				{
					projection.CleanUp();
					GC.KeepAlive(owner);
				}
			});

		[Theory]
		[InlineData(false, NotifyCollectionChangedAction.Replace)]
		[InlineData(true, NotifyCollectionChangedAction.Reset)]
		public Task IndexlessTemplatedGroupReplacementChecksRepeatedRangeInLinearTime(
			bool repeated, NotifyCollectionChangedAction expected) =>
			InvokeOnMainThreadAsync(() =>
			{
				const int rangeSize = 512;
				var group = new RangeNotifyingGroup();
				for (var i = 0; i < rangeSize * 2; i++)
					group.Add(i == rangeSize - 1 || (repeated && i == rangeSize * 2 - 1) ? "B" : "A");
				var owner = new CollectionView();
				owner.ItemTapped += (_, _) => { };
				var projection = new GroupedItemTemplateCollection2(
					new[] { group }, new DataTemplate(() => new Label()), null, null, owner);
				try
				{
					var changes = new List<NotifyCollectionChangedEventArgs>();
					projection.CollectionChanged += (_, args) => changes.Add(args);
					group.RefreshPrefixWithoutIndex(rangeSize);
					Assert.Equal(expected, Assert.Single(changes).Action);
					Assert.InRange(group.IndexerReads, 1, group.Count * 6);
				}
				finally
				{
					projection.CleanUp();
					GC.KeepAlive(owner);
				}
			});

		sealed class RangeNotifyingGroup : ObservableCollection<string>, IList
		{
			internal int IndexerReads { get; private set; }

			object IList.this[int index]
			{
				get
				{
					IndexerReads++;
					return this[index];
				}
				set => this[index] = (string)value;
			}

			internal void RefreshPrefixWithoutIndex(int count)
			{
				var prefix = Items.Take(count).ToArray();
				OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Replace, prefix, prefix));
			}

			internal void ReplaceWithoutIndex(int index, string item)
			{
				var oldItem = Items[index];
				Items[index] = item;
				OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Replace, item, oldItem));
			}

			internal void AppendWithoutIndex(string item)
			{
				Items.Add(item);
				OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Add, item));
			}

			internal void RemoveWithoutIndex(int index)
			{
				var item = Items[index];
				Items.RemoveAt(index);
				OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Remove, item));
			}

			internal void ChangeWithoutIndex(NotifyCollectionChangedAction action)
			{
				var oldItem = Items[1];
				const string newItem = "X";
				switch (action)
				{
					case NotifyCollectionChangedAction.Add:
						Items.Insert(1, newItem);
						OnCollectionChanged(new NotifyCollectionChangedEventArgs(action, newItem));
						break;
					case NotifyCollectionChangedAction.Remove:
						Items.RemoveAt(1);
						OnCollectionChanged(new NotifyCollectionChangedEventArgs(action, oldItem));
						break;
					case NotifyCollectionChangedAction.Replace:
						Items[1] = newItem;
						OnCollectionChanged(new NotifyCollectionChangedEventArgs(action, newItem, oldItem));
						break;
				}
			}

			internal void MoveRange(int oldIndex, int newIndex, int count)
			{
				var moved = this.Skip(oldIndex).Take(count).ToArray();
				for (var i = 0; i < count; i++)
					Items.RemoveAt(oldIndex);
				for (var i = 0; i < count; i++)
					Items.Insert(newIndex + i, moved[i]);
				OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Move, moved, newIndex, oldIndex));
			}

			internal void ReplaceWithRange(int index, params string[] replacement)
			{
				var old = new[] { Items[index] };
				Items.RemoveAt(index);
				for (var i = 0; i < replacement.Length; i++)
					Items.Insert(index + i, replacement[i]);
				OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Replace, replacement, old, index));
			}
		}

		[Fact]
		public Task GroupProjectionKeepsSubscriptionsForSurvivingOccurrences() =>
			InvokeOnMainThreadAsync(() =>
			{
				var repeatedItems = new SubscriptionTrackingGroup { "A" };
				object repeated = new BoxedObservableGroup(repeatedItems);
				var removed = new SubscriptionTrackingGroup { "B" };
				var added = new SubscriptionTrackingGroup { "C" };
				var owner = new CollectionView();
				var groups = new ObservableCollection<object> { repeated, removed, repeated };
				var projection = new GroupedItemTemplateCollection2(groups, new Controls.DataTemplate(() => new Label()), null, null, owner);
				try
				{
					groups.Move(0, 2);
					groups.RemoveAt(0);
					groups.RemoveAt(0);
					groups.Add(added);

					Assert.Equal(1, repeatedItems.SubscriptionCount);
					Assert.Equal(0, repeatedItems.UnsubscriptionCount);
					Assert.Equal(1, removed.UnsubscriptionCount);
					Assert.Equal(1, added.SubscriptionCount);
					repeatedItems.Add("D");
					removed.Add("Ignored");
					added.Add("E");
					Assert.Equal(new object[] { "A", "D", "C", "E" }, projection.Cast<ItemTemplateContext2>().Select(row => row.Item));
				}
				finally
				{
					projection.CleanUp();
					GC.KeepAlive(owner);
				}

				Assert.Equal(1, repeatedItems.UnsubscriptionCount);
				Assert.Equal(1, added.UnsubscriptionCount);
			});

		sealed class SubscriptionTrackingGroup : ObservableCollection<string>
		{
			public int SubscriptionCount { get; private set; }
			public int UnsubscriptionCount { get; private set; }

			public override event NotifyCollectionChangedEventHandler CollectionChanged
			{
				add
				{
					SubscriptionCount++;
					base.CollectionChanged += value;
				}
				remove
				{
					UnsubscriptionCount++;
					base.CollectionChanged -= value;
				}
			}
		}

		[Fact]
		public async Task QueuedItemTappedDoesNotReachReplacementWindowsHandler()
		{
			SetupBuilderCollectionView2();
			var collectionView = new CollectionView { ItemsSource = new[] { "A" } };
			var taps = new List<object>();
			collectionView.ItemTapped += (_, args) => taps.Add(args.Item);

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async original =>
			{
				var queue = ((FrameworkElement)((IElementHandler)original).PlatformView).DispatcherQueue;
				original.ReportItemTapped(0);

				var replacement = new CollectionViewHandler2();
				replacement.SetMauiContext(MauiContext);
				replacement.SetVirtualView(collectionView);
				Assert.Same(replacement, collectionView.Handler);
				try
				{
					var drained = new TaskCompletionSource();
					Assert.True(queue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () => drained.SetResult()));
					await drained.Task;
					Assert.Empty(taps);
				}
				finally
				{
					((IElementHandler)replacement).DisconnectHandler();
				}
			});
		}

		[Fact]
		public Task LegacyTemplatedClickUsesVerifiedFocusBeforeScanningRows() =>
			InvokeOnMainThreadAsync(() =>
			{
				var collectionView = new CollectionView();
				var template = new DataTemplate(() => new Label());
				var first = new ItemTemplateContext(template, "A", collectionView);
				var clicked = new ItemTemplateContext(template, "A", collectionView);
				var rows = new EnumerationTrackingRows(first, clicked);

				Assert.Equal(1, SelectableItemsViewHandler<CollectionView>.ResolveItemRow(rows, clicked, 1));
				Assert.Equal(0, rows.EnumerationCount);
				Assert.Equal(1, SelectableItemsViewHandler<CollectionView>.ResolveItemRow(rows, clicked, 0));
			});

		sealed class EnumerationTrackingRows(params object[] items) : List<object>(items), IEnumerable
		{
			public int EnumerationCount { get; private set; }

			IEnumerator IEnumerable.GetEnumerator()
			{
				EnumerationCount++;
				return base.GetEnumerator();
			}
		}

		[Fact]
		public async Task LegacyClickCaptureUsesTheDisplayedDeferredGroup()
		{
			SetupBuilder();
			var collectionView = new CollectionView
			{
				IsGrouped = true,
				ItemsSource = Enumerable.Range(0, 2).Select(_ => new[] { "A" }),
				ItemTemplate = new DataTemplate(() => new Label()),
				GroupFooterTemplate = new DataTemplate(() => new Label())
			};
			collectionView.ItemTapped += (_, _) => { };

			await CreateHandlerAndAddToWindow<CollectionViewHandler>(collectionView, handler =>
			{
				var platform = handler.PlatformView;
				var row = Assert.IsType<ItemTemplateContext>(platform.Items[2]);
				var footer = Assert.IsType<GroupFooterItemTemplateContext>(platform.Items[3]);
				var tap = handler.CaptureItemClick(platform, row);
				Assert.Equal("A", tap.Item);
				Assert.Same(footer.Item, tap.Group);
				Assert.Equal(3, tap.ItemIndex);
				Assert.Null(handler.CaptureItemClick(platform, footer));
				return Task.CompletedTask;
			});
		}

		[Fact]
		public async Task LegacyClickCaptureUsesThePressedRowWithoutFocus()
		{
			SetupBuilder();
			var repeated = new object();
			var collectionView = new CollectionView { ItemsSource = new[] { repeated, new object(), repeated } };
			collectionView.ItemTapped += (_, _) => { };

			await CreateHandlerAndAddToWindow<CollectionViewHandler>(collectionView, async handler =>
			{
				var platform = handler.PlatformView;
				await AssertEventually(() => platform.ContainerFromIndex(2) is not null);
				var lastRow = Assert.IsAssignableFrom<UI.Xaml.Controls.Primitives.SelectorItem>(platform.ContainerFromIndex(2));
				lastRow.AllowFocusOnInteraction = false;
				Assert.Equal(FocusState.Unfocused, lastRow.FocusState);

				lastRow.ApplyTemplate();
				var pointerSource = UI.Xaml.Media.VisualTreeHelper.GetChild(lastRow, 0);
				handler.CaptureItemPointerPress(platform, pointerSource, pointerId: 1);
				var tap = handler.CaptureItemClick(platform, repeated);
				Assert.Same(repeated, tap.Item);
				Assert.Equal(2, tap.ItemIndex);
				Assert.Equal(0, handler.CaptureItemClick(platform, repeated).ItemIndex);
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task TemplatedGroupedItemTappedUsesDisplayedGroupAfterEarlierGroupGrows(bool groupTemplates)
		{
			SetupBuilderCollectionView2();
			var firstGroup = new List<string> { "A" };
			var secondGroup = new List<string> { "B" };
			var collectionView = new CollectionView
			{
				IsGrouped = true,
				ItemsSource = new[] { firstGroup, secondGroup },
				ItemTemplate = new DataTemplate(() => new Label()),
				GroupHeaderTemplate = groupTemplates ? new DataTemplate(() => new Label()) : null,
				GroupFooterTemplate = groupTemplates ? new DataTemplate(() => new Label()) : null
			};
			var taps = new List<ItemTappedEventArgs>();
			collectionView.ItemTapped += (_, args) => taps.Add(args);

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
			{
				firstGroup.Add("X");
				var row = groupTemplates ? 4 : 1;
				var rows = Assert.IsAssignableFrom<UI.Xaml.Data.ICollectionView>(handler.PlatformView.ItemsSource);
				Assert.Equal("B", Assert.IsType<ItemTemplateContext2>(rows[row]).Item);
				handler.ReportItemTapped(row);
				if (groupTemplates)
					handler.ReportItemTapped(row + 1);
				await AssertEventually(() => taps.Count > 0);

				var tap = Assert.Single(taps);
				Assert.Equal("B", tap.Item);
				Assert.Same(secondGroup, tap.Group);
				Assert.Equal(4, tap.ItemIndex);
			});
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(true, true)]
		public async Task DeferredGroupedItemTappedUsesMaterializedCoordinates(bool templated, bool groupTemplates)
		{
			SetupBuilderCollectionView2();
			var template = new Controls.DataTemplate(() => new Label());
			var collectionView = new CollectionView
			{
				IsGrouped = true,
				ItemsSource = Enumerable.Range(0, 2).Select(i => i == 0 ? Array.Empty<string>() : new[] { "A", "B" }),
				ItemTemplate = templated ? template : null,
				GroupHeaderTemplate = groupTemplates ? template : null,
				GroupFooterTemplate = groupTemplates ? template : null
			};
			var taps = new List<ItemTappedEventArgs>();
			collectionView.ItemTapped += (_, args) => taps.Add(args);

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
			{
				handler.ReportItemTapped(groupTemplates ? 4 : 1);
				await AssertEventually(() => taps.Count > 0);

				var tap = Assert.Single(taps);
				Assert.Equal("B", tap.Item);
				Assert.Equal(3, tap.ItemIndex);
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task CountableProjectingGroupReportsDisplayedItemIndex(bool templated)
		{
			SetupBuilderCollectionView2();
			var group = new CountableProjectingGroup();
			var collectionView = new CollectionView
			{
				IsGrouped = true,
				ItemsSource = new[] { group },
				ItemTemplate = templated ? new DataTemplate(() => new Label()) : null
			};
			var taps = new List<ItemTappedEventArgs>();
			collectionView.ItemTapped += (_, args) => taps.Add(args);

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
			{
				var row = Assert.IsType<GroupedItemTemplateCollection2>(handler.GroupedRows)[1];
				var displayedItem = row is ItemTemplateContext2 context ? context.Item : row;
				handler.ReportItemTapped(1);
				await AssertEventually(() => taps.Count > 0);
				var tap = Assert.Single(taps);
				Assert.Same(displayedItem, tap.Item);
				Assert.Same(group, tap.Group);
				Assert.Equal(2, tap.ItemIndex);
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task StableCountableGroupDoesNotReportIndexForSilentlyReplacedRow(bool templated)
		{
			SetupBuilderCollectionView2();
			var displayedItem = new GeneratedRow(1);
			var group = new LinkedList<GeneratedRow>(new[] { new GeneratedRow(0), displayedItem });
			var collectionView = new CollectionView
			{
				IsGrouped = true,
				ItemsSource = new[] { group },
				ItemTemplate = templated ? new DataTemplate(() => new Label()) : null
			};
			var taps = new List<ItemTappedEventArgs>();
			collectionView.ItemTapped += (_, args) => taps.Add(args);

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
			{
				group.Last!.Value = new GeneratedRow(1);
				handler.ReportItemTapped(1);
				await AssertEventually(() => taps.Count > 0);

				var tap = Assert.Single(taps);
				Assert.Same(displayedItem, tap.Item);
				Assert.Same(group, tap.Group);
				Assert.Equal(-1, tap.ItemIndex);
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task AppendingGroupPreservesCountableProjectedRows(bool templated)
		{
			SetupBuilderCollectionView2();
			var groups = new ObservableCollection<IEnumerable> { new CountableProjectingGroup() };
			var collectionView = new CollectionView
			{
				IsGrouped = true,
				SelectionMode = SelectionMode.Multiple,
				ItemsSource = groups,
				ItemTemplate = templated ? new DataTemplate(() => new Label()) : null
			};
			collectionView.ItemTapped += (_, _) => { };

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
			{
				var platform = handler.PlatformView;
				var rows = Assert.IsAssignableFrom<UI.Xaml.Data.ICollectionView>(platform.ItemsSource);
				var selectedRow = rows[0];
				var selected = templated ? Assert.IsType<ItemTemplateContext2>(selectedRow).Item : selectedRow;
				collectionView.SelectedItems.Add(selected);
				await AssertEventually(() => platform.SelectedItems.Any(item => ReferenceEquals(selectedRow, item)));

				groups.Add(new[] { "Sibling" });

				var drained = new TaskCompletionSource();
				Assert.True(platform.DispatcherQueue.TryEnqueue(
					Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () => drained.SetResult()));
				await drained.Task;
				rows = Assert.IsAssignableFrom<UI.Xaml.Data.ICollectionView>(platform.ItemsSource);
				Assert.Equal(3, rows.Count);
				Assert.Same(selectedRow, rows[0]);
				Assert.Same(selectedRow, Assert.Single(platform.SelectedItems));
				Assert.Same(selected, Assert.Single(collectionView.SelectedItems));
			});
		}

		sealed class CountableProjectingGroup : ICollection
		{
			public int Count => 2;
			public bool IsSynchronized => false;
			public object SyncRoot => this;
			public IEnumerator GetEnumerator() => Enumerable.Range(0, Count).Select(i => new GeneratedRow(i)).GetEnumerator();
			public void CopyTo(Array array, int index)
			{
				foreach (var item in this)
					array.SetValue(item, index++);
			}
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(false, true)]
		[InlineData(true, true)]
		public async Task CountableOuterSourceReportsDisplayedIndexOnlyForRegeneratedGroups(bool templated, bool replace)
		{
			SetupBuilderCollectionView2();
			var group = new[] { "A", "B" };
			var source = new CountableProjectingOuterSource(replace ? () => group : () => new[] { "A", "B" });
			var collectionView = new CollectionView
			{
				IsGrouped = true,
				ItemsSource = source,
				ItemTemplate = templated ? new DataTemplate(() => new Label()) : null
			};
			var taps = new List<ItemTappedEventArgs>();
			collectionView.ItemTapped += (_, args) => taps.Add(args);

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
			{
				if (replace)
					group = new[] { "A", "B" };

				handler.ReportItemTapped(1);
				await AssertEventually(() => taps.Count > 0);

				var tap = Assert.Single(taps);
				Assert.Equal("B", tap.Item);
				Assert.Equal(replace ? -1 : 2, tap.ItemIndex);
			});
		}

		sealed class CountableProjectingOuterSource(params Func<object>[] createGroups) : ICollection
		{
			public int Count => createGroups.Length;
			public bool IsSynchronized => false;
			public object SyncRoot => this;

			public IEnumerator GetEnumerator()
			{
				foreach (var createGroup in createGroups)
					yield return createGroup();
			}

			public void CopyTo(Array array, int index)
			{
				foreach (var item in this)
					array.SetValue(item, index++);
			}
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task NotifyingDeferredOuterSourceReportsDisplayedGroupedItemIndex(bool templated)
		{
			SetupBuilderCollectionView2();
			var groups = new List<Func<IEnumerable>> { () => new[] { "A", "B" } };
			var source = new NotifyingDeferredOuterSource(groups);
			var collectionView = new CollectionView
			{
				IsGrouped = true,
				ItemsSource = source,
				ItemTemplate = templated ? new DataTemplate(() => new Label()) : null
			};
			var taps = new List<ItemTappedEventArgs>();
			collectionView.ItemTapped += (_, args) => taps.Add(args);

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
			{
				handler.ReportItemTapped(1);
				await AssertEventually(() => taps.Count == 1);
				Assert.Equal("B", taps[0].Item);
				Assert.Equal(2, taps[0].ItemIndex);

				groups.Insert(0, () => new[] { "prefix" });
				source.Reset();
				handler.ReportItemTapped(2);
				await AssertEventually(() => taps.Count == 2);
				Assert.Equal("B", taps[1].Item);
				Assert.Equal(4, taps[1].ItemIndex);
			});
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(false, true)]
		[InlineData(true, true)]
		public async Task DeferredOuterSourceWithObservableGroupsReportsDisplayedGroupedItemIndex(bool templated, bool notifying)
		{
			SetupBuilderCollectionView2();
			var groups = new List<Func<IEnumerable>> { () => new ObservableCollection<string> { "A", "B" } };
			var source = new NotifyingDeferredOuterSource(groups);
			var collectionView = new CollectionView
			{
				IsGrouped = true,
				ItemsSource = notifying ? source : groups.Select(group => group()),
				ItemTemplate = templated ? new DataTemplate(() => new Label()) : null
			};
			var taps = new List<ItemTappedEventArgs>();
			collectionView.ItemTapped += (_, args) => taps.Add(args);

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
			{
				handler.ReportItemTapped(1);
				await AssertEventually(() => taps.Count == 1);
				Assert.Equal("B", taps[0].Item);
				Assert.Equal(2, taps[0].ItemIndex);
				var displayedGroup = Assert.IsType<ObservableCollection<string>>(taps[0].Group);

				displayedGroup.Insert(0, "prefix");
				handler.ReportItemTapped(2);
				await AssertEventually(() => taps.Count == 2);
				Assert.Same(displayedGroup, taps[1].Group);
				Assert.Equal("B", taps[1].Item);
				Assert.Equal(3, taps[1].ItemIndex);
			});
		}

		[Theory]
		[InlineData(true, false)]
		[InlineData(true, true)]
		[InlineData(false, false)]
		[InlineData(false, true)]
		public async Task DeferredOuterSourceDoesNotReportIndexForSilentlyRemovedGroup(bool notifying, bool templated)
		{
			SetupBuilderCollectionView2();
			var group = new List<string> { "A" };
			var groups = new List<Func<IEnumerable>> { () => group };
			var collectionView = new CollectionView
			{
				IsGrouped = true,
				ItemsSource = notifying ? new NotifyingDeferredOuterSource(groups) : groups.Select(create => create()),
				ItemTemplate = templated ? new DataTemplate(() => new Label()) : null
			};
			var taps = new List<ItemTappedEventArgs>();
			collectionView.ItemTapped += (_, args) => taps.Add(args);

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
			{
				groups.Clear();
				handler.ReportItemTapped(0);
				await AssertEventually(() => taps.Count == 1);
				var tap = Assert.Single(taps);
				Assert.Same(group, tap.Group);
				Assert.Equal("A", tap.Item);
				Assert.Equal(-1, tap.ItemIndex);
			});
		}

		sealed class NotifyingDeferredOuterSource(List<Func<IEnumerable>> groups) : IEnumerable, INotifyCollectionChanged
		{
			public event NotifyCollectionChangedEventHandler CollectionChanged;

			public IEnumerator GetEnumerator()
			{
				foreach (var group in groups)
					yield return group();
			}

			public void Reset() =>
				CollectionChanged?.Invoke(this, new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task DeferredGroupedItemTappedDoesNotSearchEveryProjectedGroupForEachMiss(bool templated)
		{
			SetupBuilderCollectionView2();
			const int groupCount = 128;
			var generation = 0;
			var comparisons = 0;
			var collectionView = new CollectionView
			{
				IsGrouped = true,
				ItemsSource = Enumerable.Range(0, groupCount)
					.Select(_ => new CountingGroup(generation++, () => comparisons++)),
				ItemTemplate = templated ? new DataTemplate(() => new Label()) : null
			};
			var taps = new List<ItemTappedEventArgs>();
			collectionView.ItemTapped += (_, args) => taps.Add(args);

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
			{
				foreach (var row in new[] { 0, groupCount - 1 })
				{
					var start = generation;
					comparisons = 0;
					handler.ReportItemTapped(row);
					Assert.InRange(generation - start, 0, 2 * groupCount);
					Assert.InRange(comparisons, 0, groupCount * 2 + 1);
				}
				await AssertEventually(() => taps.Count == 2);
				Assert.Equal(new[] { 1, groupCount * 2 - 1 }, taps.Select(tap => tap.ItemIndex));
			});
		}

		readonly struct CountingGroup(int id, Action compare) : IEnumerable
		{
			int Id => id;

			public IEnumerator GetEnumerator()
			{
				yield return "A";
			}

			public override bool Equals(object obj)
			{
				compare();
				return obj is CountingGroup other && Id == other.Id;
			}

			public override int GetHashCode() => Id;
		}

		[Fact]
		public Task TemplatedDeferredGroupRefreshesWithoutTapObserver() =>
			InvokeOnMainThreadAsync(() =>
			{
				var backing = new List<string> { "A" };
				var groups = new RefreshableGroups<string> { backing.Where(_ => true) };
				var owner = new CollectionView();
				var projection = new GroupedItemTemplateCollection2(
					groups, new DataTemplate(() => new Label()), null, null, owner);
				try
				{
					backing[0] = "B";
					groups.Add(new[] { "C" });

					Assert.Equal(new[] { "B", "C" },
						projection.Cast<ItemTemplateContext2>().Select(context => context.Item));
				}
				finally
				{
					projection.CleanUp();
					GC.KeepAlive(owner);
				}
			});

		[Fact]
		public Task TapObserverPreservesNotifyingDeferredGroupAcrossKnownOuterEdit() =>
			InvokeOnMainThreadAsync(() =>
			{
				var group = new ProjectingNotifyingGroup(1);
				var groups = new ObservableCollection<IEnumerable> { group };
				var owner = new CollectionView();
				owner.ItemTapped += (_, _) => { };
				var projection = new GroupedItemTemplateCollection2(
					groups, new DataTemplate(() => new Label()), null, null, owner);
				try
				{
					var displayedRow = Assert.IsType<ItemTemplateContext2>(projection[0]);
					groups.Insert(0, new[] { new GeneratedRow(2) });

					Assert.Same(displayedRow, projection[1]);
					Assert.Equal(1, displayedRow.GroupEntry?.SourceIndex);
				}
				finally
				{
					projection.CleanUp();
					GC.KeepAlive(owner);
				}
			});

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task ChildResetPreservesOnlyUnaffectedDeferredGroups(bool templated) =>
			InvokeOnMainThreadAsync(() =>
			{
				var unaffected = Enumerable.Range(0, 1).Select(i => new GeneratedRow(i));
				var changed = new ProjectingNotifyingGroup(1);
				var groups = new ObservableCollection<IEnumerable> { unaffected, changed };
				var owner = new CollectionView();
				owner.ItemTapped += (_, _) => { };
				var projection = new GroupedItemTemplateCollection2(
					groups, templated ? new DataTemplate(() => new Label()) : null, null, null, owner);
				try
				{
					var unaffectedRow = projection[0];
					var changedRow = projection[1];

					changed.Refresh();

					Assert.Same(unaffectedRow, projection[0]);
					Assert.NotSame(changedRow, projection[1]);
					if (templated)
						Assert.NotSame(Assert.IsType<ItemTemplateContext2>(changedRow).Item,
							Assert.IsType<ItemTemplateContext2>(projection[1]).Item);
				}
				finally
				{
					projection.CleanUp();
					GC.KeepAlive(owner);
				}
			});

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task ReentrantGroupUpdatePreservesOnlyUnaffectedDeferredRows(bool templated) =>
			InvokeOnMainThreadAsync(() =>
			{
				var unaffected = new ProjectingNotifyingGroup(1);
				var changed = new ProjectingNotifyingGroup(2);
				var repeated = new ObservableCollection<string> { "A" };
				var groups = new ObservableCollection<IEnumerable> { unaffected, changed, repeated, repeated };
				var owner = new CollectionView();
				owner.ItemTapped += (_, _) => { };
				var projection = new GroupedItemTemplateCollection2(
					groups, templated ? new DataTemplate(() => new Label()) : null, null, null, owner);
				try
				{
					var unaffectedRow = projection[0];
					var changedRow = projection[1];
					projection.CollectionChanged += (_, e) =>
					{
						if (e.Action != NotifyCollectionChangedAction.Add)
							return;

						groups.Insert(0, new[] { "prefix" });
						changed.Refresh();
						groups.Move(1, groups.Count - 1);
					};

					repeated.Add("B");

					Assert.Equal(7, projection.Count);
					Assert.Equal("B", GetItem(projection[3]));
					Assert.Equal("B", GetItem(projection[5]));
					Assert.Same(unaffectedRow, projection[6]);
					Assert.IsType<GeneratedRow>(GetItem(projection[1]));
					Assert.NotSame(GetItem(changedRow), GetItem(projection[1]));

					static object GetItem(object row) => row is ItemTemplateContext2 context ? context.Item : row;
				}
				finally
				{
					projection.CleanUp();
					GC.KeepAlive(owner);
				}
			});

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task ReentrantOuterAddCompletesRepeatedDeferredGroupUpdate(bool queueAnotherChildEdit) =>
			InvokeOnMainThreadAsync(async () =>
			{
				var repeated = new ProjectingNotifyingGroup(1);
				var unaffected = new ProjectingNotifyingGroup(3);
				var groups = new ObservableCollection<IEnumerable> { repeated, repeated, unaffected };
				var owner = new CollectionView();
				owner.ItemTapped += (_, _) => { };
				var projection = new GroupedItemTemplateCollection2(groups, null, null, null, owner);
				try
				{
					var firstOccurrence = projection[0];
					var secondOccurrence = projection[1];
					var unaffectedRow = projection[2];
					var actions = new List<NotifyCollectionChangedAction>();
					projection.CollectionChanged += (_, e) =>
					{
						actions.Add(e.Action);
						if (actions.Count == 1 && e.Action == NotifyCollectionChangedAction.Add)
						{
							if (queueAnotherChildEdit)
							{
								var worker = new System.Threading.Thread(() => repeated.AddRange(2, [4]));
								worker.Start();
								Assert.True(worker.Join(TimeSpan.FromSeconds(10)));
							}
							groups.Add(new[] { "New group item" });
						}
					};

					repeated.AddRange(1, [2]);

					Assert.Equal(new[] { NotifyCollectionChangedAction.Add, NotifyCollectionChangedAction.Reset }, actions);
					Assert.Equal(new[] { "Item 1", "Item 2", "Item 1", "Item 2", "Item 3", "New group item" },
						projection.Select(item => item?.ToString()));
					Assert.Same(firstOccurrence, projection[0]);
					Assert.Same(secondOccurrence, projection[2]);
					Assert.Same(unaffectedRow, projection[4]);

					if (queueAnotherChildEdit)
					{
						var drained = new TaskCompletionSource();
						Assert.True(owner.Dispatcher.Dispatch(() => drained.SetResult()));
						await drained.Task;
						Assert.Equal(new[] { "Item 1", "Item 2", "Item 4", "Item 1", "Item 2", "Item 4", "Item 3", "New group item" },
							projection.Select(item => item?.ToString()));
					}
				}
				finally
				{
					projection.CleanUp();
					GC.KeepAlive(owner);
				}
			});

		[Fact]
		public Task ReentrantOuterResetRefreshesDeferredRowsEvenWhenTheGroupIsUnchanged() =>
			InvokeOnMainThreadAsync(() =>
			{
				var version = 0;
				var deferred = Enumerable.Range(0, 1).Select(_ => new GeneratedRow(version));
				var repeated = new ObservableCollection<object> { "A" };
				var groups = new RefreshableGroups<object> { deferred, repeated, repeated };
				var owner = new CollectionView();
				owner.ItemTapped += (_, _) => { };
				var projection = new GroupedItemTemplateCollection2(groups, null, null, null, owner);
				try
				{
					var oldRow = projection[0];
					projection.CollectionChanged += (_, e) =>
					{
						if (e.Action != NotifyCollectionChangedAction.Add)
							return;

						groups.Insert(0, new object[] { "prefix" });
						version = 1;
						groups.Refresh();
					};

					repeated.Add("B");

					Assert.Same(deferred, groups[1]);
					Assert.NotSame(oldRow, projection[1]);
					Assert.Equal("Item 1", Assert.IsType<GeneratedRow>(projection[1]).ToString());
				}
				finally
				{
					projection.CleanUp();
					GC.KeepAlive(owner);
				}
			});

		class ProjectingNotifyingGroup(int seed, int count = 1) : IEnumerable, INotifyCollectionChanged
		{
			readonly List<int> _values = Enumerable.Range(seed, count).ToList();
			protected int Count => _values.Count;
			public event NotifyCollectionChangedEventHandler CollectionChanged;

			public IEnumerator GetEnumerator() => _values.Select(value => new GeneratedRow(value)).GetEnumerator();

			public void ReplaceLastItem()
			{
				var oldValue = _values[^1]++;
				CollectionChanged?.Invoke(this, new(NotifyCollectionChangedAction.Replace, _values[^1], (object)oldValue, _values.Count - 1));
			}

			public void ReplaceRange(int index, int oldCount, int[] values)
			{
				var removed = _values.GetRange(index, oldCount);
				_values.RemoveRange(index, oldCount);
				_values.InsertRange(index, values);
				CollectionChanged?.Invoke(this, new(NotifyCollectionChangedAction.Replace, values, removed, index));
			}

			public void AddRange(int index, int[] values)
			{
				_values.InsertRange(index, values);
				CollectionChanged?.Invoke(this, new(NotifyCollectionChangedAction.Add, values, index));
			}

			public void RemoveRange(int index, int count)
			{
				var removed = _values.GetRange(index, count);
				_values.RemoveRange(index, count);
				CollectionChanged?.Invoke(this, new(NotifyCollectionChangedAction.Remove, removed, index));
			}

			public void Move(int oldIndex, int newIndex)
			{
				var value = _values[oldIndex];
				_values.RemoveAt(oldIndex);
				_values.Insert(newIndex, value);
				CollectionChanged?.Invoke(this, new(NotifyCollectionChangedAction.Move, value, newIndex, oldIndex));
			}

			public void MoveRange(int oldIndex, int newIndex, int count)
			{
				var values = _values.GetRange(oldIndex, count);
				_values.RemoveRange(oldIndex, count);
				_values.InsertRange(newIndex, values);
				CollectionChanged?.Invoke(this, new(NotifyCollectionChangedAction.Move, values, newIndex, oldIndex));
			}

			public void Refresh() =>
				CollectionChanged?.Invoke(this, new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
		}

		sealed class CountableProjectingNotifyingGroup(int seed, int count) : ProjectingNotifyingGroup(seed, count), ICollection
		{
			int ICollection.Count => Count;
			bool ICollection.IsSynchronized => false;
			object ICollection.SyncRoot => this;

			void ICollection.CopyTo(Array array, int index)
			{
				foreach (var item in this)
					array.SetValue(item, index++);
			}
		}

		[Fact]
		public async Task UntemplatedQueuedGroupEditsUseRowsFromEachNotification()
		{
			SetupBuilderCollectionView2();
			await InvokeOnMainThreadAsync(async () =>
			{
				var group = new ProjectingNotifyingGroup(3, count: 2);
				var owner = new CollectionView { IsGrouped = true };
				owner.ItemTapped += (_, _) => { };
				var projection = new GroupedItemTemplateCollection2(new[] { group }, null, null, null, owner);
				try
				{
					var survivor = projection[0];
					var worker = new System.Threading.Thread(() =>
					{
						group.ReplaceLastItem();
						group.AddRange(0, [1]);
						group.AddRange(0, [2]);
					});
					worker.Start();
					Assert.True(worker.Join(TimeSpan.FromSeconds(10)));

					await AssertEventually(() => projection.Count == 4);
					Assert.Equal("Item 2", projection[0].ToString());
					Assert.Equal("Item 1", projection[1].ToString());
					Assert.Same(survivor, projection[2]);
					Assert.Equal("Item 5", projection[3].ToString());
				}
				finally
				{
					projection.CleanUp();
					GC.KeepAlive(owner);
				}
			});
		}

		[Theory]
		[InlineData(false, false, false)]
		[InlineData(true, false, false)]
		[InlineData(false, true, false)]
		[InlineData(false, true, true)]
		public async Task QueuedProjectedGroupResetDoesNotReplayInsertTwice(bool templated, bool countable, bool resetSibling)
		{
			SetupBuilderCollectionView2();
			await InvokeOnMainThreadAsync(async () =>
			{
				var group = countable ? new CountableProjectingNotifyingGroup(3, 1) : new ProjectingNotifyingGroup(3);
				var sibling = new ProjectingNotifyingGroup(4);
				var groups = resetSibling ? new[] { sibling, group } : new[] { group };
				var owner = new CollectionView { IsGrouped = true };
				owner.ItemTapped += (_, _) => { };
				var projection = new GroupedItemTemplateCollection2(groups,
					templated ? new DataTemplate(() => new Label()) : null, null, null, owner);
				try
				{
					var original = projection[^1];
					var applied = 0;
					projection.CollectionChanged += (_, _) => applied++;
					var worker = new System.Threading.Thread(() =>
					{
						(resetSibling ? sibling : group).Refresh();
						group.AddRange(0, [2]);
					});
					worker.Start();
					Assert.True(worker.Join(TimeSpan.FromSeconds(10)));

					await AssertEventually(() => applied == 2);
					Assert.Equal(resetSibling ? new[] { "Item 4", "Item 2", "Item 3" } : new[] { "Item 2", "Item 3" },
						projection.Select(row => (row is ItemTemplateContext2 context ? context.Item : row)?.ToString()));
					if (resetSibling)
						Assert.Same(original, projection[^1]);
					else
						Assert.NotSame(original, projection[^1]);
				}
				finally
				{
					projection.CleanUp();
					GC.KeepAlive(owner);
				}
			});
		}

		[Theory]
		[InlineData(false, false, false)]
		[InlineData(false, true, false)]
		[InlineData(true, false, false)]
		[InlineData(false, false, true)]
		public async Task QueuedOuterResetDoesNotReplayChildInsertTwice(bool listGroup, bool addOnUIThread, bool templated)
		{
			SetupBuilderCollectionView2();
			await InvokeOnMainThreadAsync(async () =>
			{
				var group = new ProjectingNotifyingGroup(3);
				var list = new ObservableCollection<string> { "Item 3" };
				var groups = new NotifyingDeferredOuterSource([() => listGroup ? list : group]);
				var owner = new CollectionView { IsGrouped = true };
				owner.ItemTapped += (_, _) => { };
				var projection = new GroupedItemTemplateCollection2(groups,
					templated ? new DataTemplate(() => new Label()) : null, null, null, owner);
				try
				{
					var worker = new System.Threading.Thread(() =>
					{
						groups.Reset();
						if (!addOnUIThread)
							AddItem();
					});
					worker.Start();
					Assert.True(worker.Join(TimeSpan.FromSeconds(10)));
					if (addOnUIThread)
						AddItem();

					var drained = new TaskCompletionSource();
					Assert.True(owner.Dispatcher.Dispatch(() => drained.SetResult()));
					await drained.Task;
					Assert.Equal(new[] { "Item 3", "Item 4" },
						projection.Select(row => (row is ItemTemplateContext2 context ? context.Item : row)?.ToString()));
				}
				finally
				{
					projection.CleanUp();
					GC.KeepAlive(owner);
				}

				void AddItem()
				{
					if (listGroup)
						list.Add("Item 4");
					else
						group.AddRange(1, [4]);
				}
			});
		}

		[Fact]
		public Task SynchronousOuterResetDoesNotReplayQueuedChildInsert() =>
			InvokeOnMainThreadAsync(async () =>
			{
				var group = new ObservableCollection<string> { "A" };
				var groups = new RefreshableGroups<string> { group };
				var owner = new CollectionView { IsGrouped = true };
				owner.ItemTapped += (_, _) => { };
				var projection = new GroupedItemTemplateCollection2(groups, null, null, null, owner);
				try
				{
					var worker = new System.Threading.Thread(() => group.Add("B"));
					worker.Start();
					Assert.True(worker.Join(TimeSpan.FromSeconds(10)));
					Assert.Equal(new object[] { "A" }, projection);

					groups.Refresh();
					Assert.Equal(new object[] { "A", "B" }, projection);

					worker = new System.Threading.Thread(() => group.Add("C"));
					worker.Start();
					Assert.True(worker.Join(TimeSpan.FromSeconds(10)));
					var drained = new TaskCompletionSource();
					Assert.True(owner.Dispatcher.Dispatch(() => drained.SetResult()));
					await drained.Task.WaitAsync(TimeSpan.FromSeconds(10));
					Assert.Equal(new object[] { "A", "B", "C" }, projection);
				}
				finally
				{
					projection.CleanUp();
					GC.KeepAlive(owner);
				}
			});

		[Theory]
		[InlineData(false, false, false, false, false)]
		[InlineData(true, false, false, false, false)]
		[InlineData(true, true, false, false, false)]
		[InlineData(true, false, true, false, false)]
		[InlineData(true, true, true, false, false)]
		[InlineData(true, false, true, true, false)]
		[InlineData(true, true, true, true, false)]
		[InlineData(false, false, false, false, true)]
		[InlineData(true, false, true, false, true)]
		[InlineData(false, false, false, true, true)]
		[InlineData(true, false, true, true, true)]
		public Task OuterAddOrReplacementDoesNotReplayChildInsertTwice(bool repeated, bool deferred,
			bool addGroup, bool templated, bool outerEditOnUIThread) =>
			InvokeOnMainThreadAsync(async () =>
			{
				var list = new ObservableCollection<string> { "Item 1" };
				var projected = new ProjectingNotifyingGroup(1);
				IEnumerable group = deferred ? projected : list;
				var groups = new ObservableCollection<IEnumerable> { group };
				if (repeated && !addGroup)
					groups.Add(group);
				var owner = new CollectionView { IsGrouped = true };
				owner.ItemTapped += (_, _) => { };
				var projection = new GroupedItemTemplateCollection2(groups,
					templated ? new DataTemplate(() => new Label()) : null, null, null, owner);
				try
				{
					var survivingRow = projection[^1];
					var worker = new System.Threading.Thread(() =>
					{
						if (!outerEditOnUIThread)
							EditOuterGroups();
						Append(2);
					});
					worker.Start();
					Assert.True(worker.Join(TimeSpan.FromSeconds(10)));
					if (outerEditOnUIThread)
						EditOuterGroups();

					var drained = new TaskCompletionSource();
					Assert.True(owner.Dispatcher.Dispatch(() => drained.SetResult()));
					await drained.Task.WaitAsync(TimeSpan.FromSeconds(10));
					Assert.Equal(repeated ? new[] { "Item 1", "Item 2", "Item 1", "Item 2" } : ["Item 1", "Item 2"],
						projection.Select(GetRowText));
					if (repeated && (!templated || deferred))
						Assert.Same(survivingRow, projection[addGroup ? 0 : 2]);

					Append(3);
					Assert.Equal(repeated
						? new[] { "Item 1", "Item 2", "Item 3", "Item 1", "Item 2", "Item 3" }
						: ["Item 1", "Item 2", "Item 3"], projection.Select(GetRowText));
				}
				finally
				{
					projection.CleanUp();
					GC.KeepAlive(owner);
				}

				static string? GetRowText(object? row) =>
					(row is ItemTemplateContext2 context ? context.Item : row)?.ToString();

				void EditOuterGroups()
				{
					if (addGroup)
						groups.Add(group);
					else
						groups[0] = group;
				}

				void Append(int value)
				{
					if (deferred)
						projected.AddRange(value - 1, [value]);
					else
						list.Add($"Item {value}");
				}
			});

		[Fact]
		public async Task QueuedOuterResetKeepsChangesMadeBeforeChildSubscription()
		{
			SetupBuilderCollectionView2();
			await InvokeOnMainThreadAsync(async () =>
			{
				var group = new ObservableCollection<string> { "A" };
				var groups = new RefreshableGroups<string>();
				var owner = new CollectionView { IsGrouped = true };
				owner.ItemTapped += (_, _) => { };
				var projection = new GroupedItemTemplateCollection2(groups, null, null, null, owner);
				try
				{
					var applied = 0;
					projection.CollectionChanged += (_, _) =>
					{
						if (++applied == 1)
							group.Add("B");
					};
					var worker = new System.Threading.Thread(() =>
					{
						groups.Add(group);
						groups.Refresh();
						group[0] = "A2";
					});
					worker.Start();
					Assert.True(worker.Join(TimeSpan.FromSeconds(10)));

					await AssertEventually(() => applied == 2);
					var drained = new TaskCompletionSource();
					Assert.True(owner.Dispatcher.Dispatch(() => drained.SetResult()));
					await drained.Task;
					Assert.Equal(new[] { "A2", "B" }, projection.Cast<string>());
				}
				finally
				{
					projection.CleanUp();
					GC.KeepAlive(owner);
				}
			});
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(false, true)]
		[InlineData(true, false)]
		public async Task QueuedUntemplatedListGroupResetDoesNotReplayInsertTwice(bool resetSibling, bool addOnUIThread)
		{
			SetupBuilderCollectionView2();
			await InvokeOnMainThreadAsync(async () =>
			{
				var group = new ObservableCollection<string> { "A" };
				var sibling = new ObservableCollection<string> { "Sibling" };
				var owner = new CollectionView { IsGrouped = true };
				owner.ItemTapped += (_, _) => { };
				var projection = new GroupedItemTemplateCollection2(new[] { sibling, group }, null, null, null, owner);
				try
				{
					var applied = 0;
					projection.CollectionChanged += (_, _) => applied++;
					var worker = new System.Threading.Thread(() =>
					{
						(resetSibling ? sibling : group).Clear();
						if (!addOnUIThread)
							group.Add("B");
					});
					worker.Start();
					Assert.True(worker.Join(TimeSpan.FromSeconds(10)));
					if (addOnUIThread)
						group.Add("B");

					await AssertEventually(() => applied == 2);
					Assert.Equal(resetSibling ? new[] { "A", "B" } : new[] { "Sibling", "B" }, projection.Cast<string>());
				}
				finally
				{
					projection.CleanUp();
					GC.KeepAlive(owner);
				}
			});
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(false, true)]
		public async Task UntemplatedQueuedOuterInsertsKeepTheSelectedDeferredRow(bool secondEditOnUIThread, bool resetSibling)
		{
			SetupBuilderCollectionView2();
			var groups = new ObservableCollection<IEnumerable> { new ProjectingNotifyingGroup(3) };
			var sibling = new ObservableCollection<string> { "Sibling" };
			if (resetSibling)
				groups.Add(sibling);
			var collectionView = new CollectionView
			{
				IsGrouped = true,
				SelectionMode = SelectionMode.Multiple,
				ItemsSource = groups
			};
			collectionView.ItemTapped += (_, _) => { };

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
			{
				var rows = Assert.IsAssignableFrom<UI.Xaml.Data.ICollectionView>(handler.PlatformView.ItemsSource);
				var selected = rows[0];
				collectionView.SelectedItems.Add(selected);
				await AssertEventually(() => handler.PlatformView.SelectedItems.Any(item => ReferenceEquals(selected, item)));

				var worker = new System.Threading.Thread(() =>
				{
					if (resetSibling)
						sibling.Clear();
					groups.Insert(0, new[] { "First" });
					if (!secondEditOnUIThread)
						groups.Insert(0, new[] { "Second" });
				});
				worker.Start();
				Assert.True(worker.Join(TimeSpan.FromSeconds(10)));
				if (secondEditOnUIThread)
					groups.Insert(0, new[] { "Second" });
				Assert.Equal(resetSibling ? 2 : 1, rows.Count);

				await AssertEventually(() => rows.Count == 3);
				Assert.Equal("Second", rows[0]);
				Assert.Equal("First", rows[1]);
				Assert.Same(selected, rows[2]);
				Assert.Same(selected, Assert.Single(handler.PlatformView.SelectedItems));
				Assert.Same(selected, Assert.Single(collectionView.SelectedItems));
			});
		}

		[Fact]
		public Task ProjectedGroupAppliesWorkerInsertBeforeUIInsert() =>
			InvokeOnMainThreadAsync(async () =>
			{
				var group = new ProjectingNotifyingGroup(3);
				var owner = new CollectionView { IsGrouped = true };
				owner.ItemTapped += (_, _) => { };
				var projection = new GroupedItemTemplateCollection2(new[] { group }, null, null, null, owner);
				try
				{
					var survivor = projection[0];
					var worker = new System.Threading.Thread(() => group.AddRange(0, [1]));
					worker.Start();
					Assert.True(worker.Join(TimeSpan.FromSeconds(10)));
					group.AddRange(0, [2]);

					Assert.Single(projection);
					await AssertEventually(() => projection.Count == 3);
					Assert.Equal(new[] { "Item 2", "Item 1", "Item 3" }, projection.Select(row => row?.ToString()));
					Assert.Same(survivor, projection[2]);
				}
				finally
				{
					projection.CleanUp();
					GC.KeepAlive(owner);
				}
			});

		[Fact]
		public Task UntemplatedGroupRangeEditsKeepScopedNotificationsAndSurvivingRows() =>
			InvokeOnMainThreadAsync(() =>
			{
				const int rangeSize = 4096;
				var group = new ProjectingNotifyingGroup(0, rangeSize * 2);
				var owner = new CollectionView { IsGrouped = true };
				owner.ItemTapped += (_, _) => { };
				var projection = new GroupedItemTemplateCollection2(new[] { group }, null, null, null, owner);
				try
				{
					var survivor = projection[rangeSize];
					var changes = new List<NotifyCollectionChangedEventArgs>();
					projection.CollectionChanged += (_, args) => changes.Add(args);

					group.RemoveRange(0, rangeSize);
					Assert.Same(survivor, projection[0]);
					group.AddRange(0, Enumerable.Range(0, rangeSize).ToArray());
					Assert.Same(survivor, projection[rangeSize]);

					Assert.Collection(changes,
						change =>
						{
							Assert.Equal(NotifyCollectionChangedAction.Remove, change.Action);
							Assert.Equal(0, change.OldStartingIndex);
							Assert.Equal(rangeSize, change.OldItems.Count);
						},
						change =>
						{
							Assert.Equal(NotifyCollectionChangedAction.Add, change.Action);
							Assert.Equal(0, change.NewStartingIndex);
							Assert.Equal(rangeSize, change.NewItems.Count);
						});
				}
				finally
				{
					projection.CleanUp();
					GC.KeepAlive(owner);
				}
			});

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task UntemplatedIndexedGroupEditsKeepUnchangedSelection(bool countable)
		{
			SetupBuilderCollectionView2();
			var group = countable ? new CountableProjectingNotifyingGroup(1, 2) : new ProjectingNotifyingGroup(1, 2);
			var collectionView = new CollectionView
			{
				IsGrouped = true,
				SelectionMode = SelectionMode.Multiple,
				ItemsSource = new[] { group }
			};
			collectionView.ItemTapped += (_, _) => { };

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
			{
				var rows = Assert.IsAssignableFrom<UI.Xaml.Data.ICollectionView>(handler.PlatformView.ItemsSource);
				var selected = rows[0];
				var replaced = rows[1];
				collectionView.SelectedItems.Add(selected);
				await AssertEventually(() => handler.PlatformView.SelectedItems.Any(item => ReferenceEquals(selected, item)));

				group.ReplaceLastItem();

				Assert.Same(selected, rows[0]);
				Assert.Same(selected, Assert.Single(collectionView.SelectedItems));
				Assert.IsType<GeneratedRow>(rows[1]);
				Assert.NotSame(replaced, rows[1]);

				var replacement = rows[1];
				group.AddRange(1, [7, 8]);
				Assert.Same(replacement, rows[3]);
				Assert.IsType<GeneratedRow>(rows[1]);
				Assert.IsType<GeneratedRow>(rows[2]);

				group.RemoveRange(1, 2);
				Assert.Same(replacement, rows[1]);

				group.Move(1, 0);
				Assert.Same(replacement, rows[0]);
				Assert.Same(selected, rows[1]);
				Assert.Same(selected, Assert.Single(collectionView.SelectedItems));
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task TemplatedIndexedGroupEditsKeepUnchangedSelection(bool dispatch)
		{
			SetupBuilderCollectionView2();
			var group = new ProjectingNotifyingGroup(1, count: 2);
			var collectionView = new CollectionView
			{
				IsGrouped = true,
				SelectionMode = SelectionMode.Multiple,
				ItemsSource = new[] { group },
				ItemTemplate = new DataTemplate(() => new Label())
			};
			var taps = new List<ItemTappedEventArgs>();
			collectionView.ItemTapped += (_, args) => taps.Add(args);

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
			{
				var platform = handler.PlatformView;
				var rows = Assert.IsAssignableFrom<UI.Xaml.Data.ICollectionView>(platform.ItemsSource);
				var selected = Assert.IsType<ItemTemplateContext2>(rows[0]);
				var replaced = Assert.IsType<ItemTemplateContext2>(rows[1]);
				collectionView.SelectedItems.Add(selected.Item);
				await AssertEventually(() => platform.SelectedItems.Any(item => ReferenceEquals(selected, item)));

				if (dispatch)
				{
					var worker = new System.Threading.Thread(group.ReplaceLastItem);
					worker.Start();
					Assert.True(worker.Join(TimeSpan.FromSeconds(10)));
				}
				else
					group.ReplaceLastItem();

				await AssertEventually(() =>
					!ReferenceEquals(replaced, Assert.IsAssignableFrom<UI.Xaml.Data.ICollectionView>(platform.ItemsSource)[1]));
				rows = Assert.IsAssignableFrom<UI.Xaml.Data.ICollectionView>(platform.ItemsSource);
				Assert.Equal("Item 3", Assert.IsType<GeneratedRow>(Assert.IsType<ItemTemplateContext2>(rows[1]).Item).ToString());
				Assert.Same(selected, rows[0]);
				Assert.Same(selected, Assert.Single(platform.SelectedItems));
				Assert.Same(selected.Item, Assert.Single(collectionView.SelectedItems));

				var replacement = rows[1];
				group.AddRange(2, [7, 8]);
				Assert.Same(selected, rows[0]);
				Assert.Same(replacement, rows[1]);
				var moved = rows[3];

				group.RemoveRange(2, 1);
				Assert.Same(moved, rows[2]);
				group.Move(2, 1);
				Assert.Same(moved, rows[1]);
				Assert.Same(replacement, rows[2]);
				Assert.Same(selected, rows[0]);
				Assert.Same(selected, Assert.Single(platform.SelectedItems));
				Assert.Same(selected.Item, Assert.Single(collectionView.SelectedItems));

				if (dispatch)
				{
					var worker = new System.Threading.Thread(() => group.MoveRange(1, 0, 2));
					worker.Start();
					Assert.True(worker.Join(TimeSpan.FromSeconds(10)));
					await AssertEventually(() => !ReferenceEquals(selected, rows[0]));
				}
				else
					group.MoveRange(1, 0, 2);

				Assert.Same(moved, rows[0]);
				Assert.Same(replacement, rows[1]);
				Assert.Same(selected, rows[2]);
				Assert.Same(selected, Assert.Single(platform.SelectedItems));
				Assert.Same(selected.Item, Assert.Single(collectionView.SelectedItems));

				handler.ReportItemTapped(2);
				await AssertEventually(() => taps.Count > 0);
				Assert.Same(selected.Item, Assert.Single(taps).Item);
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task UntemplatedGroupingRefreshesOnlyChangedNotifyingDeferredRowsOnTapOptIn(bool countable)
		{
			SetupBuilderCollectionView2();
			var unchanged = countable ? new CountableProjectingNotifyingGroup(1, 1) : new ProjectingNotifyingGroup(1);
			var changed = countable ? new CountableProjectingNotifyingGroup(2, 1) : new ProjectingNotifyingGroup(2);
			var collectionView = new CollectionView
			{
				IsGrouped = true,
				SelectionMode = SelectionMode.Multiple,
				ItemsSource = new[] { unchanged, changed }
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
			{
				var rows = Assert.IsAssignableFrom<UI.Xaml.Data.ICollectionView>(handler.PlatformView.ItemsSource);
				var selectedRow = rows[0];
				var staleRow = rows[1];
				collectionView.SelectedItems.Add(selectedRow);
				await AssertEventually(() => handler.PlatformView.SelectedItems.Any(item => ReferenceEquals(selectedRow, item)));

				changed.Refresh();
				Assert.Same(staleRow, rows[1]);

				collectionView.ItemTapped += (_, _) => { };
				rows = Assert.IsAssignableFrom<UI.Xaml.Data.ICollectionView>(handler.PlatformView.ItemsSource);
				Assert.NotSame(staleRow, rows[1]);
				Assert.Same(selectedRow, rows[0]);
				Assert.Same(selectedRow, Assert.Single(handler.PlatformView.SelectedItems));
				Assert.Same(selectedRow, Assert.Single(collectionView.SelectedItems));

				var refreshedRow = rows[1];
				changed.Refresh();
				Assert.NotSame(refreshedRow, rows[1]);
				Assert.Same(selectedRow, rows[0]);
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task UntemplatedCountableProjectedRowsKeepSelectionOnObserverChange(bool optIn)
		{
			SetupBuilderCollectionView2();
			var collectionView = new CollectionView
			{
				IsGrouped = true,
				SelectionMode = SelectionMode.Multiple,
				ItemsSource = new[] { new CountableProjectingGroup() }
			};
			EventHandler<ItemTappedEventArgs> observer = (_, _) => { };
			if (!optIn)
				collectionView.ItemTapped += observer;

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
			{
				var platform = handler.PlatformView;
				var rows = Assert.IsAssignableFrom<UI.Xaml.Data.ICollectionView>(platform.ItemsSource);
				var selected = rows[0];
				collectionView.SelectedItems.Add(selected);
				await AssertEventually(() => platform.SelectedItems.Count() == 1);
				Assert.Same(selected, Assert.Single(platform.SelectedItems));

				if (optIn)
					collectionView.ItemTapped += observer;
				else
					collectionView.ItemTapped -= observer;

				rows = Assert.IsAssignableFrom<UI.Xaml.Data.ICollectionView>(platform.ItemsSource);
				Assert.Same(selected, rows[0]);
				Assert.Same(selected, Assert.Single(platform.SelectedItems));
				Assert.Same(selected, Assert.Single(collectionView.SelectedItems));
			});
		}

		[Fact]
		public async Task UntemplatedReboxedProjectedGroupKeepsSelectionAndTracksEditsOnTapOptIn()
		{
			SetupBuilderCollectionView2();
			var items = new ObservableCollection<string> { "A" };
			var collectionView = new CollectionView
			{
				IsGrouped = true,
				SelectionMode = SelectionMode.Multiple,
				ItemsSource = new ObservableCollection<BoxedObservableGroup>
				{
					new(items.Select((_, index) => new GeneratedRow(index)), items)
				}
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
			{
				var platform = handler.PlatformView;
				var selected = ((UI.Xaml.Data.ICollectionView)platform.ItemsSource)[0];
				collectionView.SelectedItems.Add(selected);
				await AssertEventually(() => platform.SelectedItems.Count() == 1);

				collectionView.ItemTapped += (_, _) => { };
				var rows = Assert.IsAssignableFrom<UI.Xaml.Data.ICollectionView>(platform.ItemsSource);
				Assert.Same(selected, rows[0]);
				Assert.Same(selected, Assert.Single(platform.SelectedItems));

				items.Add("B");
				Assert.Equal(2, rows.Count);
				Assert.Same(selected, rows[0]);
				Assert.Same(selected, Assert.Single(collectionView.SelectedItems));
			});
		}

		[Fact]
		public async Task TemplatedProjectedRowKeepsSelectionAfterTapOptOutAndSiblingAppend()
		{
			SetupBuilderCollectionView2();
			var groups = new ObservableCollection<IEnumerable> { Enumerable.Range(0, 1).Select(i => new GeneratedRow(i)) };
			var collectionView = new CollectionView
			{
				IsGrouped = true,
				SelectionMode = SelectionMode.Multiple,
				ItemTemplate = new DataTemplate(() => new Label()),
				ItemsSource = groups
			};
			EventHandler<ItemTappedEventArgs> observer = (_, _) => { };
			collectionView.ItemTapped += observer;

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
			{
				var platform = handler.PlatformView;
				var rows = Assert.IsAssignableFrom<UI.Xaml.Data.ICollectionView>(platform.ItemsSource);
				var selected = Assert.IsType<ItemTemplateContext2>(rows[0]);
				collectionView.SelectedItems.Add(selected.Item);
				await AssertEventually(() => platform.SelectedItems.Count() == 1);

				collectionView.ItemTapped -= observer;
				groups.Add(new[] { "Sibling" });
				Assert.Same(selected, rows[0]);
				Assert.Same(selected, Assert.Single(platform.SelectedItems));
				Assert.Same(selected.Item, Assert.Single(collectionView.SelectedItems));

				collectionView.SelectedItems.Clear();
				groups.Add(new[] { "Another sibling" });
				Assert.NotSame(selected, rows[0]);
			});
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(false, true)]
		[InlineData(true, false)]
		[InlineData(true, true)]
		public async Task TemplatedProjectedRowKeepsSelectionAfterTapOptOutAndChildAppend(bool countable, bool appendOnWorker)
		{
			SetupBuilderCollectionView2();
			ProjectingNotifyingGroup group = countable ? new CountableProjectingNotifyingGroup(0, 1) : new ProjectingNotifyingGroup(0);
			var collectionView = new CollectionView
			{
				IsGrouped = true,
				SelectionMode = SelectionMode.Multiple,
				ItemTemplate = new DataTemplate(() => new Label()),
				ItemsSource = new[] { group }
			};
			EventHandler<ItemTappedEventArgs> observer = (_, _) => { };
			collectionView.ItemTapped += observer;

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
			{
				var platform = handler.PlatformView;
				var rows = Assert.IsAssignableFrom<UI.Xaml.Data.ICollectionView>(platform.ItemsSource);
				var selected = Assert.IsType<ItemTemplateContext2>(rows[0]);
				collectionView.SelectedItems.Add(selected.Item);
				await AssertEventually(() => platform.SelectedItems.Count() == 1);

				collectionView.ItemTapped -= observer;
				if (appendOnWorker)
				{
					var worker = new System.Threading.Thread(() => group.AddRange(1, [1]));
					worker.Start();
					Assert.True(worker.Join(TimeSpan.FromSeconds(10)));
					await AssertEventually(() => rows.Count == 2);
				}
				else
					group.AddRange(1, [1]);

				Assert.Equal(2, rows.Count);
				Assert.Same(selected, rows[0]);
				Assert.Equal("Item 1", Assert.IsType<ItemTemplateContext2>(rows[1]).Item?.ToString());
				Assert.Same(selected, Assert.Single(platform.SelectedItems));
				Assert.Same(selected.Item, Assert.Single(collectionView.SelectedItems));
			});
		}

		[Fact]
		public async Task UntemplatedGroupingRefreshesQueuedChildInsertAfterTapOptOut()
		{
			SetupBuilderCollectionView2();
			var group = new ProjectingNotifyingGroup(1);
			var collectionView = new CollectionView { IsGrouped = true, ItemsSource = new[] { group } };
			void OnTap(object sender, ItemTappedEventArgs args) { }
			collectionView.ItemTapped += OnTap;

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, handler =>
			{
				var worker = new System.Threading.Thread(() => group.AddRange(1, [2]));
				worker.Start();
				Assert.True(worker.Join(TimeSpan.FromSeconds(10)));

				Assert.Single(Assert.IsType<GroupedItemTemplateCollection2>(handler.GroupedRows));
				collectionView.ItemTapped -= OnTap;
				Assert.Single(Assert.IsType<GroupedItemTemplateCollection2>(handler.GroupedRows));
				collectionView.ItemTapped += OnTap;

				Assert.Equal(new[] { "Item 1", "Item 2" },
					Assert.IsType<GroupedItemTemplateCollection2>(handler.GroupedRows).Select(row => row?.ToString()));
			});
		}

		[Fact]
		public async Task UntemplatedGroupingObservesChangesOnlyWithItemTapEnabled()
		{
			SetupBuilderCollectionView2();
			var group = new ObservableCollection<string> { "A" };
			var collectionView = new CollectionView { IsGrouped = true, ItemsSource = new[] { group } };
			void OnTap(object sender, ItemTappedEventArgs args) { }

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, handler =>
			{
				var rows = Assert.IsAssignableFrom<UI.Xaml.Data.ICollectionView>(handler.PlatformView.ItemsSource);
				group.Add("B");
				Assert.Equal(1, rows.Count);

				collectionView.ItemTapped += OnTap;
				rows = Assert.IsAssignableFrom<UI.Xaml.Data.ICollectionView>(handler.PlatformView.ItemsSource);
				Assert.Equal(2, rows.Count);
				group.Add("C");
				Assert.Equal(3, rows.Count);

				collectionView.ItemTapped -= OnTap;
				rows = Assert.IsAssignableFrom<UI.Xaml.Data.ICollectionView>(handler.PlatformView.ItemsSource);
				group.Add("D");
				Assert.Equal(3, rows.Count);
				return Task.CompletedTask;
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task TapObserverChangesDoNotRebuildOtherItemSources(bool grouped)
		{
			SetupBuilderCollectionView2();
			var collectionView = new CollectionView
			{
				IsGrouped = grouped,
				ItemsSource = grouped ? new object[] { new[] { "A" } } : new[] { "A" },
				ItemTemplate = grouped ? new DataTemplate(() => new Label()) : null
			};
			void OnTap(object sender, ItemTappedEventArgs args) { }

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, handler =>
			{
				var rows = handler.PlatformView.ItemsSource;
				collectionView.ItemTapped += OnTap;
				Assert.Same(rows, handler.PlatformView.ItemsSource);
				collectionView.ItemTapped -= OnTap;
				Assert.Same(rows, handler.PlatformView.ItemsSource);
				return Task.CompletedTask;
			});
		}

		[Fact]
		public Task UntemplatedGroupedTapObserverChangesRunItemsSourceMapping()
		{
			var mappedSources = new List<object?>();
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				RegisterCommonHandlers(handlers);
				var mapper = new PropertyMapper<CollectionView, CollectionViewHandler2>(CollectionViewHandler2.Mapper);
				mapper.AppendToMapping(nameof(ItemsView.ItemsSource), (handler, _) =>
					mappedSources.Add(handler.PlatformView.ItemsSource));
				handlers.AddHandler<CollectionView>(_ => new CollectionViewHandler2(mapper));
			}));

			var collectionView = new CollectionView { IsGrouped = true, ItemsSource = new[] { new[] { "A" } } };
			void OnTap(object? sender, ItemTappedEventArgs args) { }

			return CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, handler =>
			{
				var original = handler.PlatformView.ItemsSource;
				mappedSources.Clear();

				collectionView.ItemTapped += OnTap;
				Assert.NotSame(original, handler.PlatformView.ItemsSource);
				Assert.Same(handler.PlatformView.ItemsSource, Assert.Single(mappedSources));

				collectionView.ItemTapped -= OnTap;
				Assert.Equal(2, mappedSources.Count);
				Assert.NotSame(mappedSources[0], mappedSources[1]);
				Assert.Same(handler.PlatformView.ItemsSource, mappedSources[1]);
			});
		}

		[Fact]
		public Task UntemplatedGroupedTapObserverRemovalPrefersNewerManagedSelection()
		{
			SetupBuilderCollectionView2();
			var first = new object();
			var second = new object();
			var replacement = new object();
			var collectionView = new CollectionView
			{
				IsGrouped = true,
				SelectionMode = SelectionMode.Multiple,
				ItemsSource = new[] { new[] { first, second, replacement } },
				SelectedItems = new[] { first }
			};
			collectionView.ItemTapped += OnTap;

			return CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
			{
				var platform = handler.PlatformView;
				await AssertEventually(() => platform.SelectedItems.Count() == 1);
				var sourceProperty = UI.Xaml.Controls.ItemsView.ItemsSourceProperty;
				var updatedSelection = false;
				var token = platform.RegisterPropertyChangedCallback(sourceProperty, (_, _) =>
				{
					updatedSelection = true;
					collectionView.SelectedItems = new[] { replacement };
				});
				platform.SelectionChanged += OnNativeSelectionChanged;
				try
				{
					platform.Select(1);
					await AssertEventually(() => updatedSelection);
					var drained = new TaskCompletionSource();
					Assert.True(platform.DispatcherQueue.TryEnqueue(
						Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () => drained.SetResult()));
					await drained.Task;
					Assert.Same(replacement, Assert.Single(platform.SelectedItems));
					Assert.Same(replacement, Assert.Single(collectionView.SelectedItems));
				}
				finally
				{
					platform.SelectionChanged -= OnNativeSelectionChanged;
					platform.UnregisterPropertyChangedCallback(sourceProperty, token);
				}

				void OnNativeSelectionChanged(UI.Xaml.Controls.ItemsView sender, UI.Xaml.Controls.ItemsViewSelectionChangedEventArgs args)
				{
					sender.SelectionChanged -= OnNativeSelectionChanged;
					Assert.Same(first, Assert.Single(collectionView.SelectedItems));
					collectionView.ItemTapped -= OnTap;
				}
			});

			static void OnTap(object? sender, ItemTappedEventArgs args) { }
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task ItemTappedReleasesOriginalBindingAfterNativeReplacement(bool useItems2)
		{
			if (useItems2)
				SetupBuilderCollectionView2();
			else
				SetupBuilder();

			return InvokeOnMainThreadAsync(async () =>
			{
				var collectionView = new CollectionView { ItemsSource = new[] { "Item" } };
				IElementHandler handler = useItems2
					? CreateHandler<NativeInvokedCollectionViewHandler>(collectionView)
					: CreateHandler<NativeClickCollectionViewHandler>(collectionView);
				var platformView = Assert.IsAssignableFrom<FrameworkElement>(handler.PlatformView);
				var property = useItems2
					? UI.Xaml.Controls.ItemsView.IsItemInvokedEnabledProperty
					: UI.Xaml.Controls.ListViewBase.IsItemClickEnabledProperty;
				try
				{
					var (source, replacement) = ReplaceActivationBinding(collectionView, platformView, property);
					await AssertionExtensions.WaitForGC(source);
					Assert.True(collectionView.IsItemTapEnabled);
					Assert.Same(replacement, platformView.GetBindingExpression(property)?.ParentBinding);
					Assert.True(Assert.IsType<bool>(platformView.GetValue(property)));
					handler.UpdateValue(SelectableItemsView.IsItemTapEnabledMapperKey);
					Assert.Same(replacement, platformView.GetBindingExpression(property)?.ParentBinding);
					GC.KeepAlive(handler);
				}
				finally
				{
					handler.DisconnectHandler();
				}
			});
		}

		[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
		static (WeakReference Source, UI.Xaml.Data.Binding Replacement) ReplaceActivationBinding(
			CollectionView collectionView, FrameworkElement platformView, DependencyProperty property)
		{
			var source = new UI.Xaml.Controls.ToggleSwitch();
			platformView.SetBinding(property, new UI.Xaml.Data.Binding
			{
				Source = source,
				Path = new PropertyPath(nameof(UI.Xaml.Controls.ToggleSwitch.IsOn))
			});
			Assert.False(Assert.IsType<bool>(platformView.GetValue(property)));
			collectionView.ItemTapped += (_, _) => { };
			Assert.True(Assert.IsType<bool>(platformView.GetValue(property)));

			var replacement = new UI.Xaml.Data.Binding { Source = true };
			platformView.SetBinding(property, replacement);
			Assert.Same(replacement, platformView.GetBindingExpression(property)?.ParentBinding);
			return (new WeakReference(source), replacement);
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(false, true)]
		[InlineData(true, false)]
		[InlineData(true, true)]
		public async Task UntemplatedGroupingKeepsScrollOffsetAndSelectionWhenTapObservationChanges(bool useCommand, bool horizontal)
		{
			SetupBuilderCollectionView2();
			var collectionView = new CollectionView
			{
				IsGrouped = true,
				HeightRequest = 200,
				WidthRequest = 200,
				ItemsLayout = new LinearItemsLayout(horizontal ? ItemsLayoutOrientation.Horizontal : ItemsLayoutOrientation.Vertical),
				SelectionMode = SelectionMode.Multiple,
				ItemsSource = new[] { Enumerable.Range(0, 100).Select(i => new GeneratedRow(i)) }
			};
			void OnTap(object sender, ItemTappedEventArgs args) { }
			var command = new Command(() => { });

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
			{
				var displayedRow = ((UI.Xaml.Data.ICollectionView)handler.PlatformView.ItemsSource)[1];
				collectionView.SelectedItems.Add(displayedRow);
				await AssertEventually(() => handler.PlatformView.SelectedItems.Any(item => ReferenceEquals(displayedRow, item)));
				var scroller = handler.PlatformView.GetFirstDescendant<UI.Xaml.Controls.ScrollViewer>();
				Assert.NotNull(scroller);
				double GetOffset() => horizontal ? scroller.HorizontalOffset : scroller.VerticalOffset;
				var initialOffset = GetOffset();
				handler.PlatformView.StartBringItemIntoView(20, new UI.Xaml.BringIntoViewOptions
				{
					AnimationDesired = false,
					HorizontalAlignmentRatio = 0,
					VerticalAlignmentRatio = 0
				});
				await AssertEventually(() => GetOffset() > initialOffset + 100);
				await DrainLayout();
				var offsetBeforeObservationChange = GetOffset();
				Assert.True(offsetBeforeObservationChange > initialOffset + 100);

				foreach (var enable in new[] { true, false })
				{
					var rows = handler.PlatformView.ItemsSource;
					if (useCommand)
						collectionView.ItemTappedCommand = enable ? command : null;
					else if (enable)
						collectionView.ItemTapped += OnTap;
					else
						collectionView.ItemTapped -= OnTap;
					Assert.NotSame(rows, handler.PlatformView.ItemsSource);

					await DrainLayout();
					await AssertEventually(() => Math.Abs(GetOffset() - offsetBeforeObservationChange) < 1);
					Assert.Same(displayedRow, ((UI.Xaml.Data.ICollectionView)handler.PlatformView.ItemsSource)[1]);
					Assert.Same(displayedRow, Assert.Single(handler.PlatformView.SelectedItems));
					Assert.Same(displayedRow, Assert.Single(collectionView.SelectedItems));
				}

				async Task DrainLayout()
				{
					handler.PlatformView.UpdateLayout();
					var idle = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
					Assert.True(scroller.DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () => idle.SetResult()));
					await idle.Task.WaitAsync(TimeSpan.FromSeconds(5));
				}
			});
		}

		sealed class GeneratedRow(int index)
		{
			public override string ToString() => $"Item {index}";
		}

		sealed class RefreshableGroups<T> : ObservableCollection<IEnumerable<T>>
		{
			public void Refresh() => OnCollectionChanged(new(NotifyCollectionChangedAction.Reset));
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(false, true)]
		public async Task UntemplatedGroupingKeepsSelectionWhenDeferredOuterSourceChangesTapObservation(bool notifying, bool countable)
		{
			SetupBuilderCollectionView2();
			var sourceReads = 0;
			IEnumerable CreateGroup()
			{
				sourceReads++;
				return new[] { new GeneratedRow(sourceReads) };
			}

			var source = new NotifyingDeferredOuterSource([CreateGroup]);
			var collectionView = new CollectionView
			{
				IsGrouped = true,
				SelectionMode = SelectionMode.Multiple,
				ItemsSource = countable ? new CountableProjectingOuterSource(CreateGroup)
					: notifying ? source : Enumerable.Range(0, 1).Select(_ => CreateGroup())
			};
			void OnTap(object sender, ItemTappedEventArgs args) { }

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
			{
				var displayedRow = ((UI.Xaml.Data.ICollectionView)handler.PlatformView.ItemsSource)[0];
				collectionView.SelectedItems.Add(displayedRow);
				await AssertEventually(() => handler.PlatformView.SelectedItems.Any(item => ReferenceEquals(displayedRow, item)));

				var initialReads = sourceReads;
				collectionView.ItemTapped += OnTap;
				AssertSelection();
				collectionView.ItemTapped -= OnTap;
				AssertSelection();

				if (notifying)
				{
					source.Reset();
					AssertSelection();
					collectionView.ItemTapped += OnTap;
					Assert.NotSame(displayedRow, ((UI.Xaml.Data.ICollectionView)handler.PlatformView.ItemsSource)[0]);
				}

				void AssertSelection()
				{
					if (!countable)
						Assert.Equal(initialReads, sourceReads);
					Assert.Same(displayedRow, ((UI.Xaml.Data.ICollectionView)handler.PlatformView.ItemsSource)[0]);
					Assert.Same(displayedRow, Assert.Single(handler.PlatformView.SelectedItems));
					Assert.Same(displayedRow, Assert.Single(collectionView.SelectedItems));
				}
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task UntemplatedGroupingKeepsSelectionWhenEnablingTapsAfterOuterEdits(bool repeatedGroup)
		{
			SetupBuilderCollectionView2();
			var group = Enumerable.Range(0, 1).Select(i => new GeneratedRow(i));
			var groups = new ObservableCollection<IEnumerable> { group };
			if (repeatedGroup)
				groups.Add(group);
			var collectionView = new CollectionView
			{
				IsGrouped = true,
				SelectionMode = SelectionMode.Multiple,
				ItemsSource = groups
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
			{
				var oldRows = Assert.IsAssignableFrom<UI.Xaml.Data.ICollectionView>(handler.PlatformView.ItemsSource);
				var displayedRow = oldRows[repeatedGroup ? 1 : 0];
				collectionView.SelectedItems.Add(displayedRow);
				await AssertEventually(() => handler.PlatformView.SelectedItems.Any(item => ReferenceEquals(displayedRow, item)));

				if (repeatedGroup)
					groups.RemoveAt(0);
				var insertedRow = new GeneratedRow(1);
				groups.Insert(0, new[] { insertedRow });
				Assert.Same(displayedRow, oldRows[repeatedGroup ? 1 : 0]);

				collectionView.ItemTapped += (_, _) => { };
				var rows = Assert.IsAssignableFrom<UI.Xaml.Data.ICollectionView>(handler.PlatformView.ItemsSource);
				Assert.Equal(2, rows.Count);
				Assert.Same(insertedRow, rows[0]);
				Assert.Same(displayedRow, rows[1]);
				Assert.Same(displayedRow, Assert.Single(handler.PlatformView.SelectedItems));
				Assert.Same(displayedRow, Assert.Single(collectionView.SelectedItems));
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task UntemplatedGroupingKeepsDisplayedRowsAcrossOuterGroupChanges(bool repeatedGroup)
		{
			SetupBuilderCollectionView2();
			var group = Enumerable.Range(0, 2).Select(i => new GeneratedRow(i));
			var groups = new RefreshableGroups<GeneratedRow> { group };
			if (repeatedGroup)
				groups.Add(group);
			var collectionView = new CollectionView
			{
				IsGrouped = true,
				SelectionMode = SelectionMode.Multiple,
				ItemsSource = groups
			};
			var taps = new List<ItemTappedEventArgs>();
			collectionView.ItemTapped += (_, args) => taps.Add(args);

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
			{
				var rows = Assert.IsAssignableFrom<UI.Xaml.Data.ICollectionView>(handler.PlatformView.ItemsSource);
				var displayedRow = rows[repeatedGroup ? 3 : 1];
				collectionView.SelectedItems.Add(displayedRow);
				await AssertEventually(() => handler.PlatformView.SelectedItems.Any(item => ReferenceEquals(displayedRow, item)));

				if (repeatedGroup)
				{
					groups.RemoveAt(0);
					Assert.Same(displayedRow, Assert.Single(handler.PlatformView.SelectedItems));
				}
				groups.Insert(0, new[] { new GeneratedRow(2) });
				Assert.Equal(3, rows.Count);
				Assert.Same(displayedRow, rows[2]);
				handler.ReportItemTapped(2);
				await AssertEventually(() => taps.Count == 1);
				var tap = Assert.Single(taps);
				Assert.Same(displayedRow, tap.Item);
				Assert.Same(group, tap.Group);
				Assert.Equal(4, tap.ItemIndex);
				Assert.Same(displayedRow, Assert.Single(handler.PlatformView.SelectedItems));
				Assert.Same(displayedRow, Assert.Single(collectionView.SelectedItems));

				groups.Refresh();
				Assert.NotSame(displayedRow, rows[2]);
				await AssertEventually(() => collectionView.SelectedItems.Count == 0);
				Assert.Empty(handler.PlatformView.SelectedItems);
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task UntemplatedGroupingKeepsDisplayedSelectedRowWhenDeferredOuterSiblingResets(bool countable)
		{
			SetupBuilderCollectionView2();
			var sibling = new ObservableCollection<object> { new GeneratedRow(2) };
			Func<object>[] createEntries =
			[
				() => new[] { new GeneratedRow(1) },
				() => "not a group",
				() => Enumerable.Range(2, 1).Select(value => new GeneratedRow(value)),
				() => sibling
			];
			var collectionView = new CollectionView
			{
				IsGrouped = true,
				SelectionMode = SelectionMode.Multiple,
				ItemsSource = countable
					? new CountableProjectingOuterSource(createEntries)
					: createEntries.Select(createEntry => createEntry())
			};
			collectionView.ItemTapped += (_, _) => { };

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
			{
				var rows = Assert.IsAssignableFrom<UI.Xaml.Data.ICollectionView>(handler.PlatformView.ItemsSource);
				var displayedRow = rows[0];
				var displayedDeferredRow = rows[1];
				collectionView.SelectedItems.Add(displayedRow);
				collectionView.SelectedItems.Add(rows[2]);
				await AssertEventually(() => handler.PlatformView.SelectedItems.Count() == 2);

				sibling.Clear();

				Assert.Equal(2, rows.Count);
				Assert.Same(displayedRow, rows[0]);
				Assert.Same(displayedDeferredRow, rows[1]);
				Assert.Same(displayedRow, Assert.Single(handler.PlatformView.SelectedItems));
				await AssertEventually(() => collectionView.SelectedItems.Count == 1);
				Assert.Same(displayedRow, Assert.Single(collectionView.SelectedItems));
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task UntemplatedRebuildKeepsPendingNativeSelection(bool removeObserver)
		{
			SetupBuilderCollectionView2();
			var group = new ProjectingNotifyingGroup(1, count: 2);
			var sibling = new ObservableCollection<object> { new GeneratedRow(3) };
			var collectionView = new CollectionView
			{
				IsGrouped = true,
				SelectionMode = SelectionMode.Multiple,
				ItemsSource = new IEnumerable[] { group, sibling }
			};
			void OnTap(object? sender, ItemTappedEventArgs args) { }
			collectionView.ItemTapped += OnTap;

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
			{
				var platform = handler.PlatformView;
				var rows = Assert.IsAssignableFrom<UI.Xaml.Data.ICollectionView>(platform.ItemsSource);
				var first = rows[0];
				var second = rows[1];
				collectionView.SelectedItems.Add(first);
				await AssertEventually(() => platform.SelectedItems.Count() == 1);
				platform.SelectionChanged += OnNativeSelectionChanged;
				try
				{
					platform.Select(1);
					await AssertEventually(() => (removeObserver ? !collectionView.IsItemTapEnabled : sibling.Count == 0) &&
						collectionView.SelectedItems.Count == 2);
					Assert.Same(second, Assert.IsAssignableFrom<UI.Xaml.Data.ICollectionView>(platform.ItemsSource)[1]);
					Assert.Collection(collectionView.SelectedItems, item => Assert.Same(first, item), item => Assert.Same(second, item));
					Assert.Contains(second, platform.SelectedItems);
				}
				finally
				{
					platform.SelectionChanged -= OnNativeSelectionChanged;
				}

				void OnNativeSelectionChanged(UI.Xaml.Controls.ItemsView sender, UI.Xaml.Controls.ItemsViewSelectionChangedEventArgs args)
				{
					sender.SelectionChanged -= OnNativeSelectionChanged;
					Assert.Single(collectionView.SelectedItems);
					if (removeObserver)
						collectionView.ItemTapped -= OnTap;
					else
						sibling.Clear();
				}
			});
		}

		[Fact]
		public async Task UntemplatedGroupedResetPrefersManagedSelectionChangedDuringNotification()
		{
			SetupBuilderCollectionView2();
			var first = new object();
			var second = new object();
			var replacement = new object();
			var sibling = new ObservableCollection<object> { new object() };
			var collectionView = new CollectionView
			{
				IsGrouped = true,
				SelectionMode = SelectionMode.Multiple,
				ItemsSource = new IEnumerable[] { new[] { first, second, replacement }, sibling },
				SelectedItems = new[] { first }
			};
			collectionView.ItemTapped += (_, _) => { };

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
			{
				var platform = handler.PlatformView;
				var rows = Assert.IsType<GroupedItemTemplateCollection2>(handler.GroupedRows);
				await AssertEventually(() => platform.SelectedItems.Count() == 1);
				rows.CollectionChanged += OnRowsChanged;
				platform.SelectionChanged += OnNativeSelectionChanged;
				try
				{
					platform.Select(1);
					await AssertEventually(() => sibling.Count == 0);
					var drained = new TaskCompletionSource();
					Assert.True(platform.DispatcherQueue.TryEnqueue(
						Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () => drained.SetResult()));
					await drained.Task;
					Assert.Same(replacement, Assert.Single(platform.SelectedItems));
					Assert.Same(replacement, Assert.Single(collectionView.SelectedItems));
				}
				finally
				{
					rows.CollectionChanged -= OnRowsChanged;
					platform.SelectionChanged -= OnNativeSelectionChanged;
				}

				void OnNativeSelectionChanged(UI.Xaml.Controls.ItemsView sender, UI.Xaml.Controls.ItemsViewSelectionChangedEventArgs args)
				{
					sender.SelectionChanged -= OnNativeSelectionChanged;
					Assert.Same(first, Assert.Single(collectionView.SelectedItems));
					sibling.Clear();
				}

				void OnRowsChanged(object? sender, NotifyCollectionChangedEventArgs args)
				{
					if (args.Action == NotifyCollectionChangedAction.Reset)
						collectionView.SelectedItems = new[] { replacement };
				}
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task ReentrantProjectedGroupEditsKeepSelectionBeforeLoaded(bool replace)
		{
			SetupBuilderCollectionView2();
			return InvokeOnMainThreadAsync(() =>
			{
				var group = new ProjectingNotifyingGroup(0);
				var collectionView = new CollectionView
				{
					IsGrouped = true,
					SelectionMode = SelectionMode.Multiple,
					ItemsSource = new[] { group, group }
				};
				collectionView.ItemTapped += (_, _) => { };
				var handler = CreateHandler<CollectionViewHandler2>(collectionView);
				Assert.False(handler.PlatformView.IsLoaded);
				var rows = Assert.IsType<GroupedItemTemplateCollection2>(handler.GroupedRows);
				var first = rows[0];
				var second = rows[1];
				collectionView.SelectedItems.Add(second);
				rows.CollectionChanged += OnRowsChanged;
				try
				{
					group.AddRange(1, [1]);
				}
				finally
				{
					rows.CollectionChanged -= OnRowsChanged;
				}

				var expected = replace
					? new[] { "Item 0", "Item 3", "Item 4", "Item 2" }
					: new[] { "Item 0", "Item 1", "Item 2" };
				Assert.Equal(expected.Concat(expected), rows.Select(row => row?.ToString()));
				Assert.Same(first, rows[0]);
				Assert.Same(second, rows[expected.Length]);
				Assert.Same(second, Assert.Single(collectionView.SelectedItems));

				void OnRowsChanged(object? sender, NotifyCollectionChangedEventArgs args)
				{
					if (args.Action != NotifyCollectionChangedAction.Add)
						return;

					rows.CollectionChanged -= OnRowsChanged;
					group.AddRange(2, [2]);
					if (replace)
						group.ReplaceRange(1, 1, [3, 4]);
				}
			});
		}

		[Fact]
		public Task UntemplatedProjectedRangeMoveKeepsSelectionBeforeLoaded()
		{
			SetupBuilderCollectionView2();
			return InvokeOnMainThreadAsync(() =>
			{
				var group = new ProjectingNotifyingGroup(0, count: 6);
				var collectionView = new CollectionView
				{
					IsGrouped = true,
					SelectionMode = SelectionMode.Multiple,
					ItemsSource = new[] { group }
				};
				collectionView.ItemTapped += (_, _) => { };
				var handler = CreateHandler<CollectionViewHandler2>(collectionView);
				Assert.False(handler.PlatformView.IsLoaded);
				var rows = Assert.IsAssignableFrom<UI.Xaml.Data.ICollectionView>(handler.PlatformView.ItemsSource);
				var original = rows.Cast<object>().ToArray();
				collectionView.SelectedItems.Add(original[0]);
				collectionView.SelectedItems.Add(original[1]);

				group.MoveRange(1, 3, 2);

				var order = new[] { 0, 3, 4, 1, 2, 5 };
				for (var i = 0; i < order.Length; i++)
					Assert.Same(original[order[i]], rows[i]);
				Assert.Collection(collectionView.SelectedItems,
					item => Assert.Same(original[0], item),
					item => Assert.Same(original[1], item));
			});
		}

		[Fact]
		public Task UntemplatedProjectedUnequalReplaceKeepsUnchangedSelection()
		{
			SetupBuilderCollectionView2();
			return InvokeOnMainThreadAsync(() =>
			{
				var group = new ProjectingNotifyingGroup(0, count: 3);
				var collectionView = new CollectionView
				{
					IsGrouped = true,
					SelectionMode = SelectionMode.Multiple,
					ItemsSource = new[] { group }
				};
				collectionView.ItemTapped += (_, _) => { };
				var handler = CreateHandler<CollectionViewHandler2>(collectionView);
				Assert.False(handler.PlatformView.IsLoaded);
				var rows = Assert.IsAssignableFrom<UI.Xaml.Data.ICollectionView>(handler.PlatformView.ItemsSource);
				var original = rows.Cast<object>().ToArray();
				collectionView.SelectedItems.Add(original[0]);
				collectionView.SelectedItems.Add(original[1]);
				collectionView.SelectedItems.Add(original[2]);

				group.ReplaceRange(1, 1, [3, 4]);

				Assert.Equal(4, rows.Count);
				Assert.Same(original[0], rows[0]);
				Assert.Equal("Item 3", Assert.IsType<GeneratedRow>(rows[1]).ToString());
				Assert.Equal("Item 4", Assert.IsType<GeneratedRow>(rows[2]).ToString());
				Assert.Same(original[2], rows[3]);
				Assert.Collection(collectionView.SelectedItems,
					item => Assert.Same(original[0], item),
					item => Assert.Same(original[2], item));
			});
		}

		[Fact]
		public async Task TemplatedProjectedUnequalReplaceKeepsUnchangedSelection()
		{
			SetupBuilderCollectionView2();
			var group = new ProjectingNotifyingGroup(0, count: 3);
			var collectionView = new CollectionView
			{
				IsGrouped = true,
				SelectionMode = SelectionMode.Multiple,
				ItemTemplate = new DataTemplate(() => new Label()),
				ItemsSource = new[] { group }
			};
			collectionView.ItemTapped += (_, _) => { };

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
			{
				var platform = handler.PlatformView;
				var rows = Assert.IsAssignableFrom<UI.Xaml.Data.ICollectionView>(platform.ItemsSource);
				var original = rows.Cast<ItemTemplateContext2>().ToArray();
				foreach (var row in original)
					collectionView.SelectedItems.Add(row.Item);
				await AssertEventually(() => platform.SelectedItems.Count() == 3);

				group.ReplaceRange(1, 1, [3, 4]);

				Assert.Equal(4, rows.Count);
				Assert.Same(original[0], rows[0]);
				Assert.Equal("Item 3", Assert.IsType<ItemTemplateContext2>(rows[1]).Item?.ToString());
				Assert.Equal("Item 4", Assert.IsType<ItemTemplateContext2>(rows[2]).Item?.ToString());
				Assert.Same(original[2], rows[3]);
				await AssertEventually(() => platform.SelectedItems.Count() == 2 && collectionView.SelectedItems.Count == 2);
				Assert.Contains(original[0], platform.SelectedItems);
				Assert.Contains(original[2], platform.SelectedItems);
				Assert.Contains(original[0].Item, collectionView.SelectedItems);
				Assert.Contains(original[2].Item, collectionView.SelectedItems);
			});
		}

		[Fact]
		public async Task UntemplatedGroupingKeepsSelectionWhenSelectedRowMoves()
		{
			SetupBuilderCollectionView2();
			var group = new ObservableCollection<string> { "A", "B" };
			var collectionView = new CollectionView
			{
				IsGrouped = true,
				ItemsSource = new[] { group },
				SelectionMode = SelectionMode.Multiple
			};
			collectionView.ItemTapped += (_, _) => { };

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
			{
				collectionView.SelectedItems.Add("B");
				await AssertEventually(() => handler.PlatformView.SelectedItems.Count() == 1);
				Assert.Equal("B", Assert.Single(handler.PlatformView.SelectedItems));
				var selectionChanges = 0;
				collectionView.SelectionChanged += (_, _) => selectionChanges++;

				group.Move(1, 0);

				var drained = new TaskCompletionSource();
				Assert.True(handler.PlatformView.DispatcherQueue.TryEnqueue(
					Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () => drained.SetResult()));
				await drained.Task;

				var rows = Assert.IsAssignableFrom<UI.Xaml.Data.ICollectionView>(handler.PlatformView.ItemsSource);
				Assert.Equal("B", rows[0]);
				Assert.Equal("B", Assert.Single(handler.PlatformView.SelectedItems));
				Assert.Equal("B", Assert.Single(collectionView.SelectedItems));
				Assert.Equal(0, selectionChanges);
			});
		}

		[Fact]
		public async Task TemplatedProjectedRangeMoveKeepsSelectionInsideMovedRange()
		{
			SetupBuilderCollectionView2();
			var group = new ProjectingNotifyingGroup(0, count: 6);
			var collectionView = new CollectionView
			{
				IsGrouped = true,
				SelectionMode = SelectionMode.Multiple,
				ItemsSource = new[] { group },
				ItemTemplate = new DataTemplate(() => new Label())
			};
			collectionView.ItemTapped += (_, _) => { };

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
			{
				var platform = handler.PlatformView;
				var rows = Assert.IsAssignableFrom<UI.Xaml.Data.ICollectionView>(platform.ItemsSource);
				var selected = Assert.IsType<ItemTemplateContext2>(rows[1]);
				collectionView.SelectedItems.Add(selected.Item);
				await AssertEventually(() => platform.SelectedItems.Any(row => ReferenceEquals(row, selected)));

				group.MoveRange(1, 3, 2);

				var drained = new TaskCompletionSource();
				Assert.True(platform.DispatcherQueue.TryEnqueue(
					Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () => drained.SetResult()));
				await drained.Task;
				Assert.Same(selected, rows[3]);
				Assert.Same(selected, Assert.Single(platform.SelectedItems));
				Assert.Same(selected.Item, Assert.Single(collectionView.SelectedItems));
			});
		}

		[Fact]
		public async Task ShiftedNonCountableOuterProjectionKeepsSelectedDeferredRow()
		{
			SetupBuilderCollectionView2();
			var retired = new[] { new object() };
			var sibling = new ObservableCollection<object> { "Sibling" };
			var groups = new List<IEnumerable> { retired, new CountableProjectingGroup(), sibling };
			var collectionView = new CollectionView
			{
				IsGrouped = true,
				SelectionMode = SelectionMode.Multiple,
				ItemsSource = groups.Where(_ => true),
				ItemTemplate = new DataTemplate(() => new Label())
			};
			collectionView.ItemTapped += (_, _) => { };

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
			{
				var platform = handler.PlatformView;
				var rows = Assert.IsAssignableFrom<UI.Xaml.Data.ICollectionView>(platform.ItemsSource);
				var selected = Assert.IsType<ItemTemplateContext2>(rows[1]);
				collectionView.SelectedItems.Add(selected.Item);
				await AssertEventually(() => platform.SelectedItems.Any(row => ReferenceEquals(row, selected)));

				Assert.True(groups.Remove(retired));
				sibling.Clear();

				rows = Assert.IsAssignableFrom<UI.Xaml.Data.ICollectionView>(platform.ItemsSource);
				Assert.Same(selected, rows[0]);
				Assert.Same(selected, Assert.Single(platform.SelectedItems));
				Assert.Same(selected.Item, Assert.Single(collectionView.SelectedItems));
			});
		}

		[Fact]
		public Task TemplatedGroupsCaptureSelectionWithoutQuadraticComparisonsAfterTapOptOut()
		{
			SetupBuilderCollectionView2();
			return InvokeOnMainThreadAsync(() =>
			{
				const int rowCount = 128;
				var comparisons = 0;
				var unselected = Enumerable.Range(0, rowCount).Select(i => new CountingSelectionRow(i, () => comparisons++)).ToArray();
				var selected = Enumerable.Range(rowCount, rowCount).Select(i => (object)new CountingSelectionRow(i, () => comparisons++)).ToArray();
				var groups = new ObservableCollection<IEnumerable> { unselected.Where(_ => true), selected.Where(_ => true) };
				var owner = new CollectionView { SelectionMode = SelectionMode.Multiple };
				EventHandler<ItemTappedEventArgs> observer = (_, _) => { };
				owner.ItemTapped += observer;
				var projection = new GroupedItemTemplateCollection2(groups, new DataTemplate(() => new Label()), null, null, owner);
				try
				{
					var retained = projection[rowCount];
					owner.UpdateSelectedItems(selected);
					owner.ItemTapped -= observer;
					comparisons = 0;

					groups.Add(new[] { "Sibling" });

					Assert.InRange(comparisons, 0, rowCount * 4);
					Assert.Same(retained, projection[rowCount]);
				}
				finally
				{
					projection.CleanUp();
					GC.KeepAlive(owner);
				}
			});
		}

		[Fact]
		public async Task UntemplatedGroupingPrunesRemovedSelectionBeforeLoading()
		{
			SetupBuilderCollectionView2();
			const int rowCount = 128;
			var comparisons = 0;
			var survivors = Enumerable.Range(0, rowCount).Select(i => (object)new CountingSelectionRow(i, () => comparisons++)).ToArray();
			var removed = new object();
			var sibling = new ObservableCollection<object> { removed };
			var collectionView = new CollectionView
			{
				IsGrouped = true,
				ItemsSource = new IEnumerable<object>[] { survivors, sibling },
				SelectionMode = SelectionMode.Multiple
			};
			collectionView.ItemTapped += (_, _) => { };

			await InvokeOnMainThreadAsync(() =>
			{
				var handler = CreateHandler<CollectionViewHandler2>(collectionView);
				Assert.False(handler.PlatformView.IsLoaded);
				collectionView.UpdateSelectedItems(survivors.Append(removed).ToList());

				comparisons = 0;
				sibling.Clear();

				Assert.InRange(comparisons, 0, rowCount * 4);
				Assert.Equal(survivors, collectionView.SelectedItems);
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task UntemplatedGroupingPrunesRemovedReferenceBeforeLoading(bool referenceMembership)
		{
			SetupBuilderCollectionView2();
			var selected = new CountingSelectionRow(1, () => { });
			var equalButUnselected = new CountingSelectionRow(1, () => { });
			var selectedGroup = new ObservableCollection<object> { selected };
			var collectionView = new CollectionView
			{
				IsGrouped = true,
				SelectionMode = SelectionMode.Multiple,
				ItemsSource = new IEnumerable[] { selectedGroup, new[] { equalButUnselected } },
				SelectedItems = referenceMembership
					? new ReferenceSelectionList { selected }
					: new ValueSelectionList { selected }
			};
			collectionView.ItemTapped += (_, _) => { };

			return InvokeOnMainThreadAsync(() =>
			{
				var handler = CreateHandler<CollectionViewHandler2>(collectionView);
				Assert.False(handler.PlatformView.IsLoaded);
				Assert.Same(selected, Assert.Single(collectionView.SelectedItems));
				selectedGroup.Clear();
				if (referenceMembership)
					Assert.Empty(collectionView.SelectedItems);
				else
					Assert.Same(equalButUnselected, Assert.Single(collectionView.SelectedItems));
			});
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(false, true)]
		public Task UntemplatedGroupingKeepsSelectedAliasBeforeLoading(bool removeSelectedSibling, bool multipleEqualSelections)
		{
			SetupBuilderCollectionView2();
			var saved = new CountingSelectionRow(1, () => { });
			var displayed = new CountingSelectionRow(1, () => { });
			var removed = new object();
			var sibling = new ObservableCollection<object> { removed };
			object[] expected = multipleEqualSelections
				? [displayed, saved, new CountingSelectionRow(1, () => { })]
				: [saved];
			var selection = new Collection<object>(expected.ToList());
			if (removeSelectedSibling)
				selection.Add(removed);
			var collectionView = new CollectionView
			{
				IsGrouped = true,
				SelectionMode = SelectionMode.Multiple,
				ItemsSource = new IEnumerable[] { new[] { displayed }, sibling },
				SelectedItems = selection
			};
			collectionView.ItemTapped += (_, _) => { };

			return InvokeOnMainThreadAsync(() =>
			{
				var handler = CreateHandler<CollectionViewHandler2>(collectionView);
				Assert.False(handler.PlatformView.IsLoaded);
				var selectionChanges = 0;
				collectionView.SelectionChanged += (_, _) => selectionChanges++;

				sibling.Clear();

				Assert.Equal(expected.Length, selection.Count);
				Assert.Equal(expected.Length, collectionView.SelectedItems.Count);
				for (var i = 0; i < expected.Length; i++)
				{
					Assert.Same(expected[i], selection[i]);
					Assert.Same(expected[i], collectionView.SelectedItems[i]);
				}
				Assert.Equal(removeSelectedSibling ? 1 : 0, selectionChanges);
			});
		}

		sealed class ValueSelectionList : List<object> { }

		[Theory]
		[InlineData(false, false, false)]
		[InlineData(true, false, false)]
		[InlineData(false, true, false)]
		[InlineData(false, false, true)]
		[InlineData(true, false, true)]
		[InlineData(false, true, true)]
		public Task UntemplatedGroupingKeepsMultipleContainsOnlyAliasesBeforeLoading(
			bool selectSibling, bool replaceAliasRow, bool duplicateDisplayedKey)
		{
			SetupBuilderCollectionView2();
			var first = new SelectionKeyRow(1);
			var second = new SelectionKeyRow(2);
			var removed = new SelectionKeyRow(3);
			var secondRow = new SelectionKeyRow(2);
			var sibling = new ObservableCollection<object> { removed };
			var firstRow = new SelectionKeyRow(1);
			var retained = duplicateDisplayedKey
				? new[] { firstRow, new SelectionKeyRow(1), secondRow }
				: new[] { firstRow, secondRow };
			var groups = new ObservableCollection<IEnumerable<object>> { retained, sibling };
			var selection = new KeySelectionList(useKeyIndex: false) { first, second };
			if (selectSibling)
				selection.Add(removed);
			var collectionView = new CollectionView
			{
				IsGrouped = true,
				SelectionMode = SelectionMode.Multiple,
				ItemsSource = groups,
				SelectedItems = selection
			};
			collectionView.ItemTapped += (_, _) => { };

			return InvokeOnMainThreadAsync(() =>
			{
				var handler = CreateHandler<CollectionViewHandler2>(collectionView);
				Assert.False(handler.PlatformView.IsLoaded);
				var selectionChanges = 0;
				collectionView.SelectionChanged += (_, _) => selectionChanges++;

				if (replaceAliasRow)
				{
					groups[0] = new[] { new SelectionKeyRow(2), secondRow };
					Assert.NotEmpty(selection);
					Assert.All(selection, item => Assert.Equal(2, Assert.IsType<SelectionKeyRow>(item).Id));
				}
				else
				{
					sibling.Clear();
					Assert.Collection(selection, item => Assert.Same(first, item), item => Assert.Same(second, item));
				}

				Assert.Equal(selectSibling || replaceAliasRow ? 1 : 0, selectionChanges);
			});
		}

		[Theory]
		[InlineData(false, false, false, false)]
		[InlineData(true, true, false, false)]
		[InlineData(true, false, false, false)]
		[InlineData(true, false, true, false)]
		[InlineData(true, false, true, true)]
		public Task UntemplatedGroupingKeepsSelectedKeyAliasBeforeLoading(
			bool selectSibling, bool useKeyIndex, bool removeAliasRow, bool leaveSiblingKeyDuplicate)
		{
			SetupBuilderCollectionView2();
			var saved = new SelectionKeyRow(1);
			var displayed = new SelectionKeyRow(1);
			var removed = new SelectionKeyRow(2);
			var aliasGroup = new ObservableCollection<object> { displayed };
			var siblingRow = leaveSiblingKeyDuplicate ? new SelectionKeyRow(2) : removed;
			var sibling = new ObservableCollection<object> { siblingRow };
			if (leaveSiblingKeyDuplicate)
				aliasGroup.Add(removed);
			var selection = new KeySelectionList(useKeyIndex) { saved };
			if (selectSibling)
				selection.Add(removed);
			var collectionView = new CollectionView
			{
				IsGrouped = true,
				SelectionMode = SelectionMode.Multiple,
				ItemsSource = new IEnumerable[] { aliasGroup, sibling },
				SelectedItems = selection
			};
			collectionView.ItemTapped += (_, _) => { };

			return InvokeOnMainThreadAsync(() =>
			{
				var handler = CreateHandler<CollectionViewHandler2>(collectionView);
				Assert.False(handler.PlatformView.IsLoaded);
				var selectionChanges = 0;
				collectionView.SelectionChanged += (_, _) => selectionChanges++;

				if (removeAliasRow)
					aliasGroup.Clear();
				else
					sibling.Clear();

				var expected = removeAliasRow ? siblingRow : saved;
				Assert.Same(expected, Assert.Single(selection));
				Assert.Same(expected, Assert.Single(collectionView.SelectedItems));
				Assert.Equal(selectSibling ? 1 : 0, selectionChanges);
			});
		}

		[Theory]
		[InlineData(false, 1, false)]
		[InlineData(false, 2, false)]
		[InlineData(true, 2, false)]
		[InlineData(false, 2, true)]
		public async Task UntemplatedGroupingKeepsSelectedKeyAliasAfterLoading(bool useKeyIndex, int aliasCount, bool removeSelectedSibling)
		{
			SetupBuilderCollectionView2();
			var saved = Enumerable.Range(1, aliasCount).Select(id => new SelectionKeyRow(id)).ToArray();
			var displayed = saved.Select(row => new SelectionKeyRow(row.Id)).ToList();
			var siblingRow = new SelectionKeyRow(aliasCount + 1);
			var sibling = new ObservableCollection<object> { siblingRow };
			var selection = new KeySelectionList(useKeyIndex);
			selection.AddRange(saved);
			if (removeSelectedSibling)
			{
				displayed.Add(new SelectionKeyRow(saved[0].Id));
				selection.Add(siblingRow);
			}
			var collectionView = new CollectionView
			{
				IsGrouped = true,
				SelectionMode = SelectionMode.Multiple,
				ItemsSource = new IEnumerable[] { displayed, sibling },
				SelectedItems = selection
			};
			collectionView.ItemTapped += (_, _) => { };

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
			{
				var platform = handler.PlatformView;
				var initialNativeCount = displayed.Count + (removeSelectedSibling ? 1 : 0);
				await AssertEventually(() => platform.IsLoaded && platform.SelectedItems.Count() == initialNativeCount);
				Assert.All(displayed, row => Assert.Contains(row, platform.SelectedItems));
				if (removeSelectedSibling)
					Assert.Contains(siblingRow, platform.SelectedItems);
				var selectionChanges = 0;
				collectionView.SelectionChanged += (_, _) => selectionChanges++;

				sibling.Clear();
				var drained = new TaskCompletionSource();
				Assert.True(platform.DispatcherQueue.TryEnqueue(
					Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () => drained.SetResult()));
				await drained.Task;

				Assert.Equal(displayed.Count, platform.SelectedItems.Count());
				Assert.All(displayed, row => Assert.Contains(row, platform.SelectedItems));
				Assert.Equal(saved, collectionView.SelectedItems.Cast<SelectionKeyRow>());
				Assert.Equal(saved, selection.Cast<SelectionKeyRow>());
				Assert.Equal(removeSelectedSibling ? 1 : 0, selectionChanges);
			});
		}

		sealed class SelectionKeyRow(int id)
		{
			public int Id { get; } = id;
		}

		sealed class KeySelectionList(bool useKeyIndex) : List<object>, IList<object>
		{
			bool ICollection<object>.Contains(object item) => FindKey(item) >= 0;
			int IList<object>.IndexOf(object item) => useKeyIndex ? FindKey(item) : IndexOf(item);

			int FindKey(object item) => item is SelectionKeyRow row
				? FindIndex(entry => entry is SelectionKeyRow selected && selected.Id == row.Id)
				: -1;
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task UntemplatedGroupingPrunesIndexedEditBeforeLoading(bool replace)
		{
			SetupBuilderCollectionView2();
			var removed = new object();
			var retained = new object();
			var group = new ObservableCollection<object> { removed, retained };
			var collectionView = new CollectionView
			{
				IsGrouped = true,
				SelectionMode = SelectionMode.Multiple,
				ItemsSource = new[] { group }
			};
			collectionView.ItemTapped += (_, _) => { };

			return InvokeOnMainThreadAsync(() =>
			{
				var handler = CreateHandler<CollectionViewHandler2>(collectionView);
				Assert.False(handler.PlatformView.IsLoaded);
				collectionView.UpdateSelectedItems([removed, retained]);
				var selectionChanges = 0;
				collectionView.SelectionChanged += (_, _) => selectionChanges++;

				if (replace)
					group[0] = new object();
				else
					group.RemoveAt(0);

				Assert.Same(retained, Assert.Single(collectionView.SelectedItems));
				Assert.Equal(1, selectionChanges);
			});
		}

		[Fact]
		public async Task UntemplatedGroupingRestoresLoadedSelectionWithoutQuadraticComparisons()
		{
			SetupBuilderCollectionView2();
			const int rowCount = 256;
			var comparisons = 0;
			var survivors = Enumerable.Range(0, rowCount).Select(i => (object)new CountingSelectionRow(i, () => comparisons++)).ToArray();
			var removed = new object();
			var sibling = new ObservableCollection<object> { removed };
			var collectionView = new CollectionView
			{
				IsGrouped = true,
				ItemsSource = new IEnumerable<object>[] { survivors, sibling },
				SelectionMode = SelectionMode.Multiple
			};
			collectionView.ItemTapped += (_, _) => { };

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
			{
				collectionView.UpdateSelectedItems(survivors.Append(removed).ToList());
				await AssertEventually(() => handler.PlatformView.SelectedItems.Count() == rowCount + 1);

				comparisons = 0;
				sibling.Clear();

				Assert.InRange(comparisons, 0, rowCount * 8);
				Assert.Equal(rowCount, handler.PlatformView.SelectedItems.Count());
				await AssertEventually(() => collectionView.SelectedItems.Count == rowCount);
				Assert.Equal(survivors, collectionView.SelectedItems);
			});
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(false, true)]
		[InlineData(true, false)]
		[InlineData(true, true)]
		public async Task GroupedResetHonorsSelectedItemsContains(bool templated, bool queueNativeSelection)
		{
			SetupBuilderCollectionView2();
			var first = new CountingSelectionRow(1, () => { });
			var equalButUnselected = new CountingSelectionRow(1, () => { });
			var second = new object();
			var pending = new object();
			var firstSibling = new ObservableCollection<object> { new object() };
			var secondSibling = new ObservableCollection<object> { new object() };
			var items = new[] { first, equalButUnselected, second, pending };
			var collectionView = new CollectionView
			{
				IsGrouped = true,
				SelectionMode = SelectionMode.Multiple,
				ItemsSource = new IEnumerable[] { templated ? items.Where(static _ => true) : items, firstSibling, secondSibling },
				ItemTemplate = templated ? new DataTemplate(() => new Label()) : null,
				SelectedItems = new ReferenceSelectionList { first, second }
			};
			collectionView.ItemTapped += (_, _) => { };

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
			{
				var platform = handler.PlatformView;
				await AssertEventually(() => platform.SelectedItems.Count() == 2);
				var drained = new TaskCompletionSource();
				Assert.True(platform.DispatcherQueue.TryEnqueue(
					Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () => drained.SetResult()));
				await drained.Task;
				Assert.False(collectionView.SelectedItems.Contains(equalButUnselected));
				AssertSelection(includePending: false);

				if (queueNativeSelection)
				{
					var resetFromNativeSelection = false;
					platform.SelectionChanged += OnNativeSelectionChanged;
					try
					{
						platform.Select(3);
						await AssertEventually(() => resetFromNativeSelection);
					}
					finally
					{
						platform.SelectionChanged -= OnNativeSelectionChanged;
					}

					await AssertEventually(() => collectionView.SelectedItems.Contains(pending));
					AssertSelection(includePending: true);

					void OnNativeSelectionChanged(UI.Xaml.Controls.ItemsView sender, UI.Xaml.Controls.ItemsViewSelectionChangedEventArgs args)
					{
						if (sender.SelectedItems.Count() != 3)
							return;

						sender.SelectionChanged -= OnNativeSelectionChanged;
						AssertSelection(includePending: true);
						Assert.False(collectionView.SelectedItems.Contains(pending));
						firstSibling.Clear();
						AssertSelection(includePending: true);
						resetFromNativeSelection = true;
					}
				}
				else
				{
					firstSibling.Clear();
					AssertSelection(includePending: false);
				}
				secondSibling.Clear();
				AssertSelection(includePending: queueNativeSelection);

				void AssertSelection(bool includePending)
				{
					Assert.Equal(includePending ? 3 : 2, platform.SelectedItems.Count());
					Assert.Contains(platform.SelectedItems, item => ReferenceEquals(first, Unwrap(item)));
					Assert.Contains(platform.SelectedItems, item => ReferenceEquals(second, Unwrap(item)));
					if (includePending)
						Assert.Contains(platform.SelectedItems, item => ReferenceEquals(pending, Unwrap(item)));
				}

				static object? Unwrap(object? row) => row is ItemTemplateContext2 context ? context.Item : row;
			});
		}

		sealed class ReferenceSelectionList : List<object>, IList<object>
		{
			bool ICollection<object>.Contains(object item) => this.Any(selected => ReferenceEquals(selected, item));
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task GroupedNativeSelectionKeepsExistingEqualSelectionInstance(bool observeTaps)
		{
			SetupBuilderCollectionView2();
			var saved = new CountingSelectionRow(1, () => { });
			var displayed = new CountingSelectionRow(1, () => { });
			var next = new CountingSelectionRow(2, () => { });
			var collectionView = new CollectionView
			{
				IsGrouped = true,
				SelectionMode = SelectionMode.Multiple,
				ItemsSource = new[] { new[] { displayed, next } },
				ItemTemplate = new DataTemplate(() => new Label()),
				SelectedItems = new Collection<object> { saved }
			};
			if (observeTaps)
				collectionView.ItemTapped += (_, _) => { };

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
			{
				var platform = handler.PlatformView;
				await AssertEventually(() => platform.SelectedItems.Count() == 1);
				Assert.Same(displayed, Assert.IsType<ItemTemplateContext2>(Assert.Single(platform.SelectedItems)).Item);
				Assert.Same(saved, Assert.Single(collectionView.SelectedItems));

				SelectionChangedEventArgs? selectionChanged = null;
				collectionView.SelectionChanged += (_, args) => selectionChanged = args;
				platform.Select(1);

				await AssertEventually(() => selectionChanged?.CurrentSelection.Count == 2);
				Assert.Collection(collectionView.SelectedItems, item => Assert.Same(saved, item), item => Assert.Same(next, item));
				Assert.Collection(selectionChanged!.CurrentSelection, item => Assert.Same(saved, item), item => Assert.Same(next, item));
			});
		}

		[Theory]
		[InlineData(false, false, false)]
		[InlineData(true, false, false)]
		[InlineData(true, true, false)]
		[InlineData(false, false, true)]
		public async Task GroupedResetKeepsPendingNativeReplacementByAnEqualReference(bool templated, bool wrapSelection, bool removeObserver)
		{
			SetupBuilderCollectionView2();
			var first = new CountingSelectionRow(1, () => { });
			var replacement = new CountingSelectionRow(1, () => { });
			var second = new object();
			var firstSibling = new ObservableCollection<object> { new object() };
			var secondSibling = new ObservableCollection<object> { new object() };
			var selection = new ReferenceSelectionList { first, second };
			var collectionView = new CollectionView
			{
				IsGrouped = true,
				SelectionMode = SelectionMode.Multiple,
				ItemsSource = new IEnumerable[] { new[] { first, replacement, second }, firstSibling, secondSibling },
				ItemTemplate = templated ? new DataTemplate(() => new Label()) : null,
				SelectedItems = wrapSelection ? new Collection<object>(selection) : selection
			};
			EventHandler<ItemTappedEventArgs> observer = (_, _) => { };
			collectionView.ItemTapped += observer;

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
			{
				var platform = handler.PlatformView;
				await AssertEventually(() => platform.SelectedItems.Count() == 2, message: "The initial selection never reached the native view.");
				await DrainSelectionQueue();
				var reset = false;
				platform.SelectionChanged += OnNativeSelectionChanged;
				try
				{
					platform.Deselect(0);
					platform.Select(1);
					await AssertEventually(() => reset, message: "The native replacement was never selected.");
				}
				finally
				{
					platform.SelectionChanged -= OnNativeSelectionChanged;
				}

				await AssertEventually(() => collectionView.SelectedItems.Contains(replacement),
					message: "The reset dropped the pending native replacement from SelectedItems.");
				AssertSelection();
				secondSibling.Clear();
				await DrainSelectionQueue();
				AssertSelection();

				void OnNativeSelectionChanged(UI.Xaml.Controls.ItemsView sender, UI.Xaml.Controls.ItemsViewSelectionChangedEventArgs args)
				{
					if (!sender.SelectedItems.Any(item => ReferenceEquals(replacement, Unwrap(item))))
						return;

					sender.SelectionChanged -= OnNativeSelectionChanged;
					Assert.False(collectionView.SelectedItems.Contains(replacement));
					if (removeObserver)
						collectionView.ItemTapped -= observer;
					else
						firstSibling.Clear();
					reset = true;
				}

				void AssertSelection()
				{
					Assert.Collection(collectionView.SelectedItems, item => Assert.Same(second, item), item => Assert.Same(replacement, item));
					Assert.Equal(2, platform.SelectedItems.Count());
					Assert.Contains(platform.SelectedItems, item => ReferenceEquals(replacement, Unwrap(item)));
					Assert.Contains(platform.SelectedItems, item => ReferenceEquals(second, Unwrap(item)));
				}

				Task DrainSelectionQueue()
				{
					var drained = new TaskCompletionSource();
					Assert.True(platform.DispatcherQueue.TryEnqueue(
						Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () => drained.SetResult()));
					return drained.Task;
				}

				static object? Unwrap(object? row) => row is ItemTemplateContext2 context ? context.Item : row;
			});
		}

		sealed class CountingSelectionRow(int id, Action compare)
		{
			int Id => id;

			public override bool Equals(object obj)
			{
				compare();
				return obj is CountingSelectionRow other && Id == other.Id;
			}

			public override int GetHashCode() => Id;
		}

		[Fact]
		public async Task UntemplatedGroupingKeepsRepeatedRowsInSyncWithObservableChanges()
		{
			SetupBuilderCollectionView2();
			var item = new object();
			var inserted = new object();
			var group = new ObservableCollection<object> { item, item };
			var groups = new ObservableCollection<ObservableCollection<object>> { group, group };
			var collectionView = new CollectionView { IsGrouped = true, ItemsSource = groups };
			var taps = new List<ItemTappedEventArgs>();
			collectionView.ItemTapped += (_, args) => taps.Add(args);

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
			{
				var rows = Assert.IsAssignableFrom<UI.Xaml.Data.ICollectionView>(handler.PlatformView.ItemsSource);
				group.Insert(0, inserted);
				Assert.Equal(6, rows.Count);
				Assert.Same(inserted, rows[0]);
				Assert.Same(inserted, rows[3]);
				handler.ReportItemTapped(2);
				handler.ReportItemTapped(5);

				groups.RemoveAt(0);
				Assert.Equal(3, rows.Count);
				Assert.Same(item, rows[2]);
				handler.ReportItemTapped(2);

				group.RemoveAt(2);
				Assert.Equal(2, rows.Count);
				handler.ReportItemTapped(2);
				handler.ReportItemTapped(1);

				await AssertEventually(() => taps.Count == 4);
				Assert.All(taps, tap =>
				{
					Assert.Same(group, tap.Group);
					Assert.Same(item, tap.Item);
				});
				Assert.Equal(new[] { 3, 7, 3, 2 }, taps.Select(tap => tap.ItemIndex));
			});
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(true, true)]
		public async Task DeferredGroupedItemTappedDoesNotUseMaterializedIndexForRemovedObservableGroup(bool hasSibling, bool appendGroup)
		{
			SetupBuilderCollectionView2();
			var displayedGroup = new ObservableCollection<string> { "A" };
			var groups = new List<ObservableCollection<string>> { displayedGroup };
			if (hasSibling)
				groups.Add(new ObservableCollection<string> { "B" });
			var collectionView = new CollectionView
			{
				IsGrouped = true,
				ItemsSource = groups.Where(_ => true)
			};
			var taps = new List<ItemTappedEventArgs>();
			collectionView.ItemTapped += (_, args) => taps.Add(args);

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
			{
				groups.RemoveAt(0);
				if (appendGroup)
					groups.Add(new ObservableCollection<string> { "C" });
				var rows = Assert.IsAssignableFrom<UI.Xaml.Data.ICollectionView>(handler.PlatformView.ItemsSource);
				Assert.Equal("A", rows[0]);
				handler.ReportItemTapped(0);
				await AssertEventually(() => taps.Count > 0);

				var tap = Assert.Single(taps);
				Assert.Equal("A", tap.Item);
				Assert.Same(displayedGroup, tap.Group);
				Assert.Equal(-1, tap.ItemIndex);
			});
		}

		[Theory]
		[InlineData(false, "B", false)]
		[InlineData(true, "B", false)]
		[InlineData(false, "B", true)]
		[InlineData(true, "B", true)]
		[InlineData(false, "A", true)]
		[InlineData(true, "A", true)]
		public async Task DeferredGroupedTapDoesNotUseReplacementGroupsIndex(bool templated, string replacementItem, bool observable)
		{
			SetupBuilderCollectionView2();
			IEnumerable CreateGroup(string item) => observable ? new ObservableCollection<string> { item } : new List<string> { item };
			var displayedGroup = CreateGroup("A");
			var groups = new List<IEnumerable> { displayedGroup };
			var collectionView = new CollectionView
			{
				IsGrouped = true,
				ItemsSource = groups.Where(static _ => true),
				ItemTemplate = templated ? new DataTemplate(() => new Label()) : null
			};
			var taps = new List<ItemTappedEventArgs>();
			collectionView.ItemTapped += (_, args) => taps.Add(args);

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
			{
				groups[0] = CreateGroup(replacementItem);
				var rows = Assert.IsAssignableFrom<UI.Xaml.Data.ICollectionView>(handler.PlatformView.ItemsSource);
				Assert.Equal("A", rows[0] is ItemTemplateContext2 context ? context.Item : rows[0]);
				handler.ReportItemTapped(0);
				await AssertEventually(() => taps.Count > 0);

				var tap = Assert.Single(taps);
				Assert.Equal("A", tap.Item);
				Assert.Same(displayedGroup, tap.Group);
				Assert.Equal(-1, tap.ItemIndex);
			});
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(false, true)]
		[InlineData(true, true)]
		public async Task DeferredGroupedTapCountsPrecedingGroups(bool templated, bool stableReplacement)
		{
			SetupBuilderCollectionView2();
			var stable = new[] { "B" };
			var precedingCount = 2;
			var precedingItemReads = 0;
			IEnumerable CreatePrecedingGroup() =>
				Enumerable.Range(0, precedingCount).Select(item => { precedingItemReads++; return item; });
			var groups = new List<Func<IEnumerable>> { CreatePrecedingGroup, () => stable };
			var collectionView = new CollectionView
			{
				IsGrouped = true,
				ItemsSource = groups.Select(create => create()),
				ItemTemplate = templated ? new DataTemplate(() => new Label()) : null
			};
			var taps = new List<ItemTappedEventArgs>();
			collectionView.ItemTapped += (_, args) => taps.Add(args);

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
			{
				precedingCount = 3;
				if (stableReplacement)
				{
					var replacement = CreatePrecedingGroup();
					groups[0] = () => replacement;
				}

				var readsBeforeTap = precedingItemReads;
				handler.ReportItemTapped(2);
				await AssertEventually(() => taps.Count == 1);
				var tap = Assert.Single(taps);
				Assert.Same(stable, tap.Group);
				Assert.Equal("B", tap.Item);
				Assert.Equal(stableReplacement ? 5 : 4, tap.ItemIndex);
				Assert.Equal(readsBeforeTap + (stableReplacement ? 3 : 0), precedingItemReads);
			});
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(false, true)]
		public async Task RegeneratedGroupTapCountsLivePrecedingItems(bool templated, bool includeDeferredNeighbors)
		{
			SetupBuilderCollectionView2();
			var preceding = new List<string> { "A" };
			var groups = new List<Func<IEnumerable>> { () => preceding, () => new[] { "B" } };
			var deferredReads = 0;
			if (includeDeferredNeighbors)
			{
				groups.Insert(0, () => Enumerable.Range(0, 1).Select(value => { deferredReads++; return value; }));
				groups.Add(() => Enumerable.Range(0, 1).Select(value => { deferredReads++; return value; }));
			}
			var collectionView = new CollectionView
			{
				IsGrouped = true,
				ItemsSource = groups.Select(create => create()),
				ItemTemplate = templated ? new DataTemplate(() => new Label()) : null
			};
			var taps = new List<ItemTappedEventArgs>();
			collectionView.ItemTapped += (_, args) => taps.Add(args);

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
			{
				preceding.Add("X");
				var rowIndex = includeDeferredNeighbors ? 2 : 1;
				var rows = Assert.IsAssignableFrom<UI.Xaml.Data.ICollectionView>(handler.PlatformView.ItemsSource);
				object displayedGroup;
				if (templated)
				{
					var row = Assert.IsType<ItemTemplateContext2>(rows[rowIndex]);
					Assert.Equal("B", row.Item);
					displayedGroup = row.GroupEntry!.Group;
				}
				else
				{
					Assert.Equal("B", rows[rowIndex]);
					Assert.True(handler.GroupedRows!.TryGetUntemplatedGroupRow(rowIndex, out var group, out _));
					displayedGroup = group!.Group;
				}

				var readsBeforeTap = deferredReads;
				handler.ReportItemTapped(rowIndex);
				await AssertEventually(() => taps.Count == 1);
				var tap = Assert.Single(taps);
				Assert.Same(displayedGroup, tap.Group);
				Assert.Equal("B", tap.Item);
				Assert.Equal(includeDeferredNeighbors ? 6 : 4, tap.ItemIndex);
				Assert.Equal(readsBeforeTap, deferredReads);
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task DeferredInnerGroupTapUsesItsMaterializedRowAndIndex(bool templated)
		{
			SetupBuilderCollectionView2();
			var precedingReads = 0;
			var groupReads = 0;
			var preceding = Enumerable.Range(0, 2).Select(_ =>
			{
				precedingReads++;
				return new object();
			});
			var mutable = new List<object> { new object() };
			var group = Enumerable.Range(0, 2).Select(_ =>
			{
				groupReads++;
				return new object();
			});
			var collectionView = new CollectionView
			{
				IsGrouped = true,
				ItemsSource = new IEnumerable<object>[] { preceding, mutable, group },
				ItemTemplate = templated ? new DataTemplate(() => new Label()) : null
			};
			var taps = new List<ItemTappedEventArgs>();
			collectionView.ItemTapped += (_, args) => taps.Add(args);

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
			{
				var rows = Assert.IsAssignableFrom<UI.Xaml.Data.ICollectionView>(handler.PlatformView.ItemsSource);
				var row = rows[4];
				mutable.Add(new object());
				var readsAtTap = (precedingReads, groupReads);
				handler.ReportItemTapped(4);
				Assert.Equal(readsAtTap, (precedingReads, groupReads));
				await AssertEventually(() => taps.Count == 1);

				var tap = Assert.Single(taps);
				Assert.Same(row is ItemTemplateContext2 context ? context.Item : row, tap.Item);
				Assert.Same(group, tap.Group);
				Assert.Equal(8, tap.ItemIndex);
			});
		}

		[Theory]
		[InlineData(false, false, false)]
		[InlineData(true, false, false)]
		[InlineData(false, true, false)]
		[InlineData(false, false, true)]
		[InlineData(true, false, true)]
		[InlineData(false, true, true)]
		public async Task GroupedItemTappedTracksRepeatedOccurrenceAfterSilentEdits(bool templated, bool insertIdenticalItem, bool linked)
		{
			SetupBuilderCollectionView2();
			var item = new object();
			ICollection group = linked ? new LinkedList<object>(new[] { item, item }) : new List<object> { item, item };
			var collectionView = new CollectionView
			{
				IsGrouped = true,
				ItemsSource = new[] { group },
				ItemTemplate = templated ? new DataTemplate(() => new Label()) : null
			};
			var taps = new List<ItemTappedEventArgs>();
			collectionView.ItemTapped += (_, args) => taps.Add(args);

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
			{
				var inserted = insertIdenticalItem ? item : new object();
				if (group is LinkedList<object> linkedGroup)
					linkedGroup.AddFirst(inserted);
				else
					((IList)group).Insert(0, inserted);
				handler.ReportItemTapped(1);
				await AssertEventually(() => taps.Count == 1);

				var tap = Assert.Single(taps);
				Assert.Same(item, tap.Item);
				Assert.Same(group, tap.Group);
				Assert.Equal(insertIdenticalItem ? -1 : 3, tap.ItemIndex);
			});
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(false, true)]
		[InlineData(true, false)]
		public async Task UntemplatedGroupedItemTappedReportsDisplayedGroupOccurrence(bool useValueTypeGroups, bool insertGroup)
		{
			SetupBuilderCollectionView2();
			var repeatedGroup = new List<string> { "A" };
			var referenceGroups = new List<List<string>> { repeatedGroup, repeatedGroup };
			var valueGroups = new[] { new ArraySegment<string>(new[] { "A" }), new ArraySegment<string>(new[] { "B" }) };
			var collectionView = new CollectionView
			{
				IsGrouped = true,
				ItemsSource = useValueTypeGroups ? valueGroups : referenceGroups
			};
			var taps = new List<ItemTappedEventArgs>();
			collectionView.ItemTapped += (_, args) => taps.Add(args);

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
			{
				if (insertGroup)
					referenceGroups.Insert(0, new List<string> { "X" });

				var item = useValueTypeGroups ? "B" : "A";
				var rows = Assert.IsAssignableFrom<UI.Xaml.Data.ICollectionView>(handler.PlatformView.ItemsSource);
				Assert.Equal(item, rows[1]);

				handler.ReportItemTapped(1);
				await AssertEventually(() => taps.Count > 0);

				var tap = Assert.Single(taps);
				Assert.Equal(item, tap.Item);
				Assert.Equal(insertGroup ? 5 : 3, tap.ItemIndex);
				if (useValueTypeGroups)
					Assert.Equal(valueGroups[1], Assert.IsType<ArraySegment<string>>(tap.Group));
				else
					Assert.Same(repeatedGroup, tap.Group);
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task SyntheticItemTapHonorsNativeInvocationPolicy(bool templated)
		{
			SetupBuilderCollectionView2();
			var collectionView = new CollectionView
			{
				SelectionMode = SelectionMode.Single,
				ItemsSource = new[] { "Row" },
				ItemTemplate = templated ? new DataTemplate(() => new Label { Text = "Row" }) : null
			};
			var events = new List<object>();
			var commands = 0;
			collectionView.ItemTapped += (_, args) => events.Add(args.Item);
			collectionView.ItemTappedCommand = new Command(() => commands++);

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
			{
				var platform = Assert.IsType<MauiItemsView>(handler.PlatformView);
				await AssertEventually(() => platform.ItemsRepeaterControl?.TryGetElement(0) is UI.Xaml.Controls.ItemContainer);
				var item = Assert.IsAssignableFrom<UI.Xaml.Controls.ItemContainer>(platform.ItemsRepeaterControl!.TryGetElement(0));
				UIElement source = templated ? Assert.IsType<ElementWrapper>(item.Child) : item;
				var peer = Assert.IsAssignableFrom<AutomationPeer>(FrameworkElementAutomationPeer.CreatePeerForElement(item));
				Assert.True(platform.IsItemInvokedEnabled);
				Assert.IsAssignableFrom<IInvokeProvider>(peer.GetPattern(PatternInterface.Invoke));

				try
				{
					SetListInvocation(false);
					await AssertEventually(() => peer.GetPattern(PatternInterface.Invoke) is null);

					handler.ReportSyntheticItemTapped(source);
					await DrainTaps();
					Assert.Empty(events);
					Assert.Equal(0, commands);
				}
				finally
				{
					SetListInvocation(true);
				}

				await AssertEventually(() => peer.GetPattern(PatternInterface.Invoke) is IInvokeProvider);
				handler.ReportSyntheticItemTapped(source);
				await DrainTaps();
				Assert.Equal("Row", Assert.Single(events));
				Assert.Equal(1, commands);

				void SetListInvocation(bool enabled) => platform.SetBinding(
					UI.Xaml.Controls.ItemsView.IsItemInvokedEnabledProperty,
					new UI.Xaml.Data.Binding { Source = enabled });

				Task DrainTaps()
				{
					var drained = new TaskCompletionSource();
					Assert.True(platform.DispatcherQueue.TryEnqueue(
						Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () => drained.SetResult()));
					return drained.Task;
				}
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task OnlyDataRowsExposeInvokeInTemplatedGroups(bool configureNativeAccessibility)
		{
			SetupBuilderCollectionView2();
			var template = new DataTemplate(() =>
			{
				var label = new Label { Text = "Content", HeightRequest = 32 };
				SemanticProperties.SetDescription(label, "Group or item content");
				return label;
			});
			var collectionView = new CollectionView
			{
				IsGrouped = true,
				SelectionMode = SelectionMode.None,
				ItemsSource = new[] { new[] { "A" } },
				ItemTemplate = template,
				GroupHeaderTemplate = template,
				GroupFooterTemplate = template
			};
			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
			{
				handler.PlatformView.IsItemInvokedEnabled = true;
				await AssertEventually(() =>
					handler.PlatformView.GetFirstDescendant<UI.Xaml.Controls.ItemsRepeater>() is { } realized &&
					realized.TryGetElement(0) is UI.Xaml.Controls.ItemContainer &&
					realized.TryGetElement(1) is UI.Xaml.Controls.ItemContainer &&
					realized.TryGetElement(2) is UI.Xaml.Controls.ItemContainer);

				var repeater = Assert.IsAssignableFrom<UI.Xaml.Controls.ItemsRepeater>(
					handler.PlatformView.GetFirstDescendant<UI.Xaml.Controls.ItemsRepeater>());
				var header = Assert.IsType<UI.Xaml.Controls.ItemContainer>(repeater.TryGetElement(0));
				var item = Assert.IsType<UI.Xaml.Controls.ItemContainer>(repeater.TryGetElement(1));
				var footer = Assert.IsType<UI.Xaml.Controls.ItemContainer>(repeater.TryGetElement(2));
				var accessibilityProperty = UI.Xaml.Automation.AutomationProperties.AccessibilityViewProperty;
				UI.Xaml.Data.Binding? footerBinding = null;
				if (configureNativeAccessibility)
				{
					header.SetValue(accessibilityProperty, AccessibilityView.Control);
					footerBinding = new UI.Xaml.Data.Binding { Source = AccessibilityView.Control };
					footer.SetBinding(accessibilityProperty, footerBinding);
				}
				var itemPeer = GetPeer(item);
				AssertExposed(header);
				AssertExposed(footer);

				collectionView.ItemTappedCommand = new Command(() => { });
				AssertContentExposed(header);
				Assert.IsAssignableFrom<IInvokeProvider>(itemPeer.GetPattern(PatternInterface.Invoke));
				AssertContentExposed(footer);

				collectionView.ItemTappedCommand = null;
				if (footerBinding is not null)
				{
					Assert.Equal(AccessibilityView.Control, header.ReadLocalValue(accessibilityProperty));
					Assert.Same(footerBinding, footer.GetBindingExpression(accessibilityProperty)?.ParentBinding);
				}
				AssertExposed(header);
				AssertExposed(footer);
			});

			static void AssertExposed(UI.Xaml.Controls.ItemContainer container)
			{
				Assert.NotEqual(AccessibilityView.Raw, UI.Xaml.Automation.AutomationProperties.GetAccessibilityView(container));
				Assert.IsAssignableFrom<IInvokeProvider>(GetPeer(container).GetPattern(PatternInterface.Invoke));
			}

			static void AssertContentExposed(UI.Xaml.Controls.ItemContainer container)
			{
				Assert.Equal(AccessibilityView.Raw, UI.Xaml.Automation.AutomationProperties.GetAccessibilityView(container));
				var wrapper = Assert.IsType<ElementWrapper>(container.Child);
				var content = Assert.IsAssignableFrom<FrameworkElement>(wrapper.Content);
				Assert.NotEqual(AccessibilityView.Raw, UI.Xaml.Automation.AutomationProperties.GetAccessibilityView(content));
				Assert.Equal("Group or item content", UI.Xaml.Automation.AutomationProperties.GetName(content));
			}

			static AutomationPeer GetPeer(FrameworkElement element) =>
				Assert.IsAssignableFrom<AutomationPeer>(FrameworkElementAutomationPeer.CreatePeerForElement(element));
		}

		[Fact]
		public async Task SyntheticItemTapRequiresInvokeOnTheRealizedRow()
		{
			SetupBuilderCollectionView2();
			var collectionView = new CollectionView
			{
				ItemsSource = new[] { "Row" },
				ItemTemplate = new DataTemplate(() => new Label { Text = "Row" })
			};
			var events = new List<object>();
			var commands = 0;
			collectionView.ItemTapped += (_, args) => events.Add(args.Item);
			collectionView.ItemTappedCommand = new Command(() => commands++);

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
			{
				var platform = Assert.IsType<MauiItemsView>(handler.PlatformView);
				await AssertEventually(() => platform.ItemsRepeaterControl?.TryGetElement(0) is UI.Xaml.Controls.ItemContainer);
				var row = Assert.IsType<UI.Xaml.Controls.ItemContainer>(platform.ItemsRepeaterControl!.TryGetElement(0));
				var peer = Assert.IsAssignableFrom<AutomationPeer>(FrameworkElementAutomationPeer.CreatePeerForElement(row));
				Assert.True(platform.IsItemInvokedEnabled);
				Assert.IsAssignableFrom<IInvokeProvider>(peer.GetPattern(PatternInterface.Invoke));

				UI.Xaml.Controls.ItemContainer? checkedRow = null;
				handler.ReportSyntheticItemTapped(row, candidate =>
				{
					checkedRow = candidate;
					return false;
				});
				Assert.Same(row, checkedRow);
				var drained = new TaskCompletionSource();
				Assert.True(platform.DispatcherQueue.TryEnqueue(
					Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () => drained.SetResult()));
				await drained.Task;
				Assert.Empty(events);
				Assert.Equal(0, commands);

				handler.ReportSyntheticItemTapped(row);
				await AssertEventually(() => events.Count == 1);
				Assert.Equal("Row", Assert.Single(events));
				Assert.Equal(1, commands);
			});
		}

		[Fact]
		public async Task TogglingItemTapPreservesSupplementaryContentAccessibilityBinding()
		{
			SetupBuilderCollectionView2();
			var template = new DataTemplate(() => new Label { Text = "Content", HeightRequest = 32 });
			var collectionView = new CollectionView
			{
				IsGrouped = true,
				ItemsSource = new[] { new[] { "Row" } },
				ItemTemplate = template,
				GroupHeaderTemplate = template
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
			{
				var platform = Assert.IsType<MauiItemsView>(handler.PlatformView);
				await AssertEventually(() => platform.ItemsRepeaterControl?.TryGetElement(0) is
					UI.Xaml.Controls.ItemContainer { Child: ElementWrapper { Content: FrameworkElement } });
				var header = Assert.IsType<UI.Xaml.Controls.ItemContainer>(platform.ItemsRepeaterControl!.TryGetElement(0));
				var wrapper = Assert.IsType<ElementWrapper>(header.Child);
				var content = Assert.IsAssignableFrom<FrameworkElement>(wrapper.Content);
				var view = Assert.IsType<Label>(wrapper.VirtualView);
				var property = UI.Xaml.Automation.AutomationProperties.AccessibilityViewProperty;
				var defaultView = UI.Xaml.Automation.AutomationProperties.GetAccessibilityView(content);
				var binding = new UI.Xaml.Data.Binding { Source = AccessibilityView.Raw };
				content.SetBinding(property, binding);

				collectionView.ItemTappedCommand = new Command(() => { });
				AssertBindingPreserved();
				collectionView.ItemTappedCommand = null;
				AssertBindingPreserved();

				AutomationProperties.SetIsInAccessibleTree(view, false);
				Assert.Equal(AccessibilityView.Raw, UI.Xaml.Automation.AutomationProperties.GetAccessibilityView(content));
				view.ClearValue(AutomationProperties.IsInAccessibleTreeProperty);
				Assert.Equal(defaultView, UI.Xaml.Automation.AutomationProperties.GetAccessibilityView(content));

				void AssertBindingPreserved()
				{
					Assert.Same(binding, content.GetBindingExpression(property)?.ParentBinding);
					Assert.Equal(AccessibilityView.Raw, UI.Xaml.Automation.AutomationProperties.GetAccessibilityView(content));
				}
			});
		}

		[Fact]
		public async Task InvokedUntemplatedDuplicateReportsCurrentGroup()
		{
			SetupBuilderCollectionView2();
			var firstGroup = new[] { "A" };
			var secondGroup = new[] { "A" };
			var collectionView = new CollectionView
			{
				IsGrouped = true,
				ItemsSource = new[] { firstGroup, secondGroup }
			};
			var taps = new List<ItemTappedEventArgs>();
			collectionView.ItemTapped += (_, args) => taps.Add(args);

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
			{
				var rows = Assert.IsAssignableFrom<UI.Xaml.Data.ICollectionView>(handler.PlatformView.ItemsSource);
				Assert.Equal(rows[0], rows[1]);

				var platform = handler.PlatformView;
				await AssertEventually(() =>
				{
					var realizedRepeater = platform.GetFirstDescendant<UI.Xaml.Controls.ItemsRepeater>();
					return realizedRepeater?.TryGetElement(0) is UI.Xaml.Controls.ItemContainer &&
						realizedRepeater.TryGetElement(1) is UI.Xaml.Controls.ItemContainer;
				});
				var repeater = Assert.IsAssignableFrom<UI.Xaml.Controls.ItemsRepeater>(
					platform.GetFirstDescendant<UI.Xaml.Controls.ItemsRepeater>());
				var firstRow = Assert.IsAssignableFrom<UI.Xaml.Controls.ItemContainer>(repeater.TryGetElement(0));
				var secondRow = Assert.IsAssignableFrom<UI.Xaml.Controls.ItemContainer>(repeater.TryGetElement(1));
				// WinUI updates the current item for keyboard focus and can redirect focus entering the repeater.
				Assert.True(firstRow.Focus(FocusState.Keyboard));
				Assert.True(secondRow.Focus(FocusState.Keyboard));
				await AssertEventually(() => platform.CurrentItemIndex == 1);
				var peer = Assert.IsAssignableFrom<AutomationPeer>(FrameworkElementAutomationPeer.CreatePeerForElement(secondRow));
				Assert.IsAssignableFrom<IInvokeProvider>(peer.GetPattern(PatternInterface.Invoke)).Invoke();
				await AssertEventually(() => taps.Count > 0);

				var tap = Assert.Single(taps);
				Assert.Equal("A", tap.Item);
				Assert.Same(secondGroup, tap.Group);
				Assert.Equal(3, tap.ItemIndex);
			});
		}

		[Theory]
		[InlineData(false, false, 4)]
		[InlineData(true, false, 5)]
		[InlineData(false, true, -1)]
		public async Task UntemplatedGroupedItemTappedKeepsDisplayedRowsGroupAfterMutation(bool moveItem, bool removeItem, int expectedIndex)
		{
			SetupBuilderCollectionView2();
			var firstGroup = new List<string> { "A" };
			var secondGroup = new List<string> { "B" };
			var collectionView = new CollectionView
			{
				IsGrouped = true,
				ItemsSource = new[] { firstGroup, secondGroup }
			};
			var taps = new List<ItemTappedEventArgs>();
			collectionView.ItemTapped += (_, args) => taps.Add(args);

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
			{
				firstGroup.Add("X");
				if (moveItem)
					secondGroup.Insert(0, "Y");
				if (removeItem)
				{
					firstGroup.Add("B");
					secondGroup.Clear();
				}

				var rows = Assert.IsAssignableFrom<UI.Xaml.Data.ICollectionView>(handler.PlatformView.ItemsSource);
				Assert.Equal("B", rows[1]);

				handler.ReportItemTapped(1);
				await AssertEventually(() => taps.Count > 0);

				var tap = Assert.Single(taps);
				Assert.Equal("B", tap.Item);
				Assert.Same(secondGroup, tap.Group);
				Assert.Equal(expectedIndex, tap.ItemIndex);
			});
		}

		[Fact]
		public async Task UntemplatedGroupedItemTappedUsesIndexedPositionWithoutEnumeratingGroup()
		{
			SetupBuilderCollectionView2();
			var group = new EnumerationTrackingList { 10, 20, 30 };
			var collectionView = new CollectionView
			{
				IsGrouped = true,
				ItemsSource = new[] { group }
			};
			var taps = new List<ItemTappedEventArgs>();
			collectionView.ItemTapped += (_, args) => taps.Add(args);

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
			{
				var enumerations = group.EnumerationCount;
				handler.ReportItemTapped(2);
				Assert.Equal(enumerations, group.EnumerationCount);
				await AssertEventually(() => taps.Count > 0);

				var tap = Assert.Single(taps);
				Assert.Same(group, tap.Group);
				Assert.Equal(30, tap.Item);
				Assert.Equal(3, tap.ItemIndex);
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task RepeatedGroupedItemTapsReuseProjectedOccurrenceCounts(bool templated)
		{
			SetupBuilderCollectionView2();
			var comparisons = 0;
			void CountComparison() => comparisons++;
			var group = new EnumerationTrackingList();
			for (var i = 0; i < 64; i++)
				group.Add(new ComparisonTrackingItem(i % 32, CountComparison));

			var collectionView = new CollectionView
			{
				IsGrouped = true,
				ItemsSource = new[] { group },
				ItemTemplate = templated ? new DataTemplate(() => new Label()) : null
			};
			var taps = new List<ItemTappedEventArgs>();
			collectionView.ItemTapped += (_, args) => taps.Add(args);

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
			{
				handler.ReportItemTapped(32);
				await AssertEventually(() => taps.Count == 1);
				Assert.Equal(33, taps[0].ItemIndex);

				comparisons = 0;
				var indexedReads = group.IndexedReads;
				handler.ReportItemTapped(33);
				Assert.Equal(group.Count, group.IndexedReads - indexedReads);
				Assert.InRange(comparisons, 0, group.Count + 4);
				await AssertEventually(() => taps.Count == 2);
				Assert.Equal(34, taps[1].ItemIndex);

				group.Add(new ComparisonTrackingItem(1, CountComparison));
				handler.ReportItemTapped(33);
				await AssertEventually(() => taps.Count == 3);
				Assert.Equal(-1, taps[2].ItemIndex);
			});
		}

		readonly struct ComparisonTrackingItem(int value, Action countComparison)
		{
			readonly int _value = value;

			public override bool Equals(object obj)
			{
				countComparison();
				return obj is ComparisonTrackingItem other && _value == other._value;
			}

			public override int GetHashCode() => _value;
		}

		sealed class EnumerationTrackingList : ArrayList
		{
			public int EnumerationCount { get; private set; }
			public int IndexedReads { get; private set; }

			public override object this[int index]
			{
				get
				{
					IndexedReads++;
					return base[index];
				}
				set => base[index] = value;
			}

			public override IEnumerator GetEnumerator()
			{
				EnumerationCount++;
				return base.GetEnumerator();
			}
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task ItemTappedRestoresNativeActivationSetting(bool useItems2)
		{
			if (useItems2)
				SetupBuilderCollectionView2();
			else
				SetupBuilder();

			return InvokeOnMainThreadAsync(() =>
			{
				var collectionView = new CollectionView { ItemsSource = new[] { "Item" } };
				IElementHandler handler = useItems2
					? CreateHandler<NativeInvokedCollectionViewHandler>(collectionView)
					: CreateHandler<NativeClickCollectionViewHandler>(collectionView);
				var platformView = Assert.IsAssignableFrom<FrameworkElement>(handler.PlatformView);
				var property = useItems2
					? UI.Xaml.Controls.ItemsView.IsItemInvokedEnabledProperty
					: UI.Xaml.Controls.ListViewBase.IsItemClickEnabledProperty;
				void OnItemTapped(object sender, ItemTappedEventArgs args) { }
				var replacementBinding = new UI.Xaml.Data.Binding { Source = true };

				try
				{
					Assert.Equal(true, platformView.ReadLocalValue(property));
					collectionView.SelectionMode = SelectionMode.Single;
					Assert.Equal(true, platformView.ReadLocalValue(property));
					collectionView.ItemTapped += OnItemTapped;
					Assert.True(Assert.IsType<bool>(platformView.GetValue(property)));
					collectionView.ItemTapped -= OnItemTapped;
					Assert.Equal(true, platformView.ReadLocalValue(property));

					platformView.ClearValue(property);
					var nativeDefault = platformView.GetValue(property);
					collectionView.ItemTappedCommand = new Command(() => { });
					Assert.True(Assert.IsType<bool>(platformView.GetValue(property)));
					collectionView.ItemTappedCommand = null;
					Assert.Equal(DependencyProperty.UnsetValue, platformView.ReadLocalValue(property));
					Assert.Equal(nativeDefault, platformView.GetValue(property));

					var nativeBinding = new UI.Xaml.Data.Binding { Source = false };
					platformView.SetBinding(property, nativeBinding);
					collectionView.ItemTapped += OnItemTapped;
					Assert.True(Assert.IsType<bool>(platformView.GetValue(property)));
					collectionView.ItemTapped -= OnItemTapped;
					Assert.Same(nativeBinding, platformView.GetBindingExpression(property)?.ParentBinding);
					Assert.False(Assert.IsType<bool>(platformView.GetValue(property)));

					collectionView.ItemTapped += OnItemTapped;
					platformView.SetBinding(property, replacementBinding);
					collectionView.ItemTapped -= OnItemTapped;
					Assert.Same(replacementBinding, platformView.GetBindingExpression(property)?.ParentBinding);

					collectionView.ItemTapped += OnItemTapped;
				}
				finally
				{
					handler.DisconnectHandler();
				}

				Assert.True(Assert.IsType<bool>(platformView.GetValue(property)));
				Assert.Same(replacementBinding, platformView.GetBindingExpression(property)?.ParentBinding);
			});
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(false, true)]
		[InlineData(true, false)]
		[InlineData(true, true)]
		public async Task DisconnectHandlerAllowsRemovingLastItemTapObserver(bool useItems2, bool useCommand)
		{
			if (useItems2)
				SetupBuilderCollectionView2();
			else
				SetupBuilder();

			var collectionView = new CollectionView
			{
				IsGrouped = true,
				ItemsSource = new[] { new[] { "Item" } }
			};
			void OnTap(object sender, ItemTappedEventArgs args) { }
			if (useCommand)
				collectionView.ItemTappedCommand = new Command(() => { });
			else
				collectionView.ItemTapped += OnTap;

			await InvokeOnMainThreadAsync(() =>
			{
				IElementHandler handler = useItems2
					? CreateHandler<CollectionViewHandler2>(collectionView)
					: CreateHandler<CollectionViewHandler>(collectionView);
				collectionView.HandlerChanging += (_, args) =>
				{
					if (args.NewHandler is not null)
						return;

					if (useCommand)
						collectionView.ItemTappedCommand = null;
					else
						collectionView.ItemTapped -= OnTap;
				};

				handler.DisconnectHandler();

				Assert.Null(collectionView.Handler);
				Assert.Null(handler.PlatformView);
				Assert.False(collectionView.IsItemTapEnabled);
			});
		}

		sealed class NativeClickCollectionViewHandler : CollectionViewHandler
		{
			public NativeClickCollectionViewHandler() { }

			protected override UI.Xaml.Controls.ListViewBase CreatePlatformView()
			{
				var platformView = base.CreatePlatformView();
				platformView.IsItemClickEnabled = true;
				return platformView;
			}
		}

		sealed class NativeInvokedCollectionViewHandler : CollectionViewHandler2
		{
			public NativeInvokedCollectionViewHandler() { }

			protected override UI.Xaml.Controls.ItemsView CreatePlatformView()
			{
				var platformView = base.CreatePlatformView();
				platformView.IsItemInvokedEnabled = true;
				return platformView;
			}
		}

		[Fact]
		public async Task CollectionView2HorizontalGroupHeaderAlignmentDoesNotOverrideNewerItemScroll()
		{
			SetupBuilderCollectionView2();

			const int groupSize = 5;
			var groups = Enumerable.Range(0, 16)
				.Select(_ => new[] { 56d, 96d, 144d, 56d, 96d }).ToArray();
			var collectionView = new CollectionView
			{
				WidthRequest = 300,
				HeightRequest = 120,
				IsGrouped = true,
				ItemsSource = groups,
				ItemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Horizontal),
				ItemSizingStrategy = ItemSizingStrategy.MeasureAllItems,
				ItemTemplate = new Controls.DataTemplate(() =>
				{
					var item = new Label { Text = "Item" };
					item.SetBinding(VisualElement.WidthRequestProperty, ".");
					return item;
				}),
				GroupHeaderTemplate = new Controls.DataTemplate(() => new Label { WidthRequest = 48, Text = "Group" })
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
			{
				var native = Assert.IsType<MauiItemsView>(handler.PlatformView);
				await AssertEventually(() => native.ScrollViewerControl is { ViewportWidth: > 0 } viewer &&
					viewer.ScrollableWidth > 2 * viewer.ViewportWidth);
				var scroll = native.ScrollViewerControl;
				const int nextGroup = 5;
				const int nextHeaderIndex = nextGroup * (groupSize + 1);

				// Put the target well to the left without first requiring another group-header correction.
				Assert.True(scroll.ChangeView(scroll.ScrollableWidth, null, null, disableAnimation: true));
				await AssertEventually(() => scroll.HorizontalOffset > scroll.ScrollableWidth / 2);
				await DrainDispatcher();
				Assert.Null(native.ItemsRepeaterControl.TryGetElement(nextHeaderIndex));
				double previousOffset = scroll.HorizontalOffset;

				var itemRequested = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
				scroll.ViewChanged += OnHeaderScrollCompleted;
				try
				{
					collectionView.ScrollToGroup(nextGroup, animate: false);
					await itemRequested.Task.WaitAsync(TimeSpan.FromSeconds(5));
					await AssertEventually(() => IsAligned(nextHeaderIndex - 1), timeout: 5000);
					await DrainDispatcher();
					Assert.True(IsAligned(nextHeaderIndex - 1));
					var supersededHeader = Assert.IsAssignableFrom<FrameworkElement>(native.ItemsRepeaterControl.TryGetElement(nextHeaderIndex));
					Assert.InRange(supersededHeader.TransformToVisual(scroll).TransformPoint(default).X, 2, scroll.ViewportWidth);
				}
				finally
				{
					scroll.ViewChanged -= OnHeaderScrollCompleted;
				}

				void OnHeaderScrollCompleted(object sender, Microsoft.UI.Xaml.Controls.ScrollViewerViewChangedEventArgs args)
				{
					// Realizing the header can first shift the offset by a few pixels inside ScrollToGroup's own layout;
					// wait for the scroll to the header, which moves the view left by more than a viewport.
					if (args.IsIntermediate || scroll.HorizontalOffset >= previousOffset - scroll.ViewportWidth)
						return;

					// The handler queues the header correction on the same final ViewChanged, before this listener.
					scroll.ViewChanged -= OnHeaderScrollCompleted;
					collectionView.ScrollTo(groupSize - 1, nextGroup - 1, ScrollToPosition.Start, animate: false);
					scroll.UpdateLayout();
					itemRequested.SetResult();
				}

				bool IsAligned(int index) =>
					native.ItemsRepeaterControl?.TryGetElement(index) is FrameworkElement { ActualWidth: > 0 } item &&
					Math.Abs(item.TransformToVisual(scroll).TransformPoint(default).X) <= 1;

				Task DrainDispatcher()
				{
					var idle = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
					Assert.True(scroll.DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () => idle.SetResult()));
					return idle.Task.WaitAsync(TimeSpan.FromSeconds(5));
				}
			});
		}

		[Fact]
		public async Task CollectionView2AlignedGroupHeaderDoesNotOverrideLaterNativeScroll()
		{
			SetupBuilderCollectionView2();
			var collectionView = new CollectionView
			{
				WidthRequest = 300,
				HeightRequest = 120,
				IsGrouped = true,
				ItemsSource = new[] { Enumerable.Range(0, 20).ToArray() },
				ItemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Horizontal),
				ItemTemplate = new Controls.DataTemplate(() => new Label { WidthRequest = 60, Text = "Item" }),
				GroupHeaderTemplate = new Controls.DataTemplate(() => new Label { WidthRequest = 80, Text = "Group" })
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
			{
				var native = Assert.IsType<MauiItemsView>(handler.PlatformView);
				await AssertEventually(() => native.ScrollViewerControl is { ScrollableWidth: > 30 } &&
					native.ItemsRepeaterControl.TryGetElement(0) is FrameworkElement { ActualWidth: > 30 });
				var scroll = native.ScrollViewerControl;
				Assert.Equal(0, scroll.HorizontalOffset);

				collectionView.ScrollToGroup(0, animate: false);
				await DrainDispatcher();
				var completed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
				scroll.ViewChanged += OnScrollCompleted;
				try
				{
					Assert.True(scroll.ChangeView(30, null, null, disableAnimation: true));
					await completed.Task.WaitAsync(TimeSpan.FromSeconds(5));
					await DrainDispatcher();
					var header = Assert.IsAssignableFrom<FrameworkElement>(native.ItemsRepeaterControl.TryGetElement(0));
					Assert.InRange(header.TransformToVisual(scroll).TransformPoint(default).X, -31, -29);
					Assert.InRange(scroll.HorizontalOffset, 29, 31);
				}
				finally
				{
					scroll.ViewChanged -= OnScrollCompleted;
				}

				void OnScrollCompleted(object sender, Microsoft.UI.Xaml.Controls.ScrollViewerViewChangedEventArgs args)
				{
					if (!args.IsIntermediate && Math.Abs(scroll.HorizontalOffset - 30) < 1)
						completed.TrySetResult();
				}

				Task DrainDispatcher()
				{
					var idle = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
					Assert.True(scroll.DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () => idle.SetResult()));
					return idle.Task.WaitAsync(TimeSpan.FromSeconds(5));
				}
			});
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(false, true)]
		[InlineData(true, false)]
		[InlineData(true, true)]
		public async Task CollectionView2ScrollToGroupAlignsEmptyGroupHeader(bool byObject, bool animate)
		{
			SetupBuilderCollectionView2();

			var first = Enumerable.Range(0, 30).ToArray();
			var empty = Array.Empty<int>();
			var last = Enumerable.Range(30, 30).ToArray();
			var collectionView = new CollectionView
			{
				WidthRequest = 300,
				HeightRequest = 240,
				IsGrouped = true,
				ItemsSource = new[] { first, empty, last },
				ItemTemplate = new Controls.DataTemplate(() => new Label { HeightRequest = 48, Text = "Item" }),
				GroupHeaderTemplate = new Controls.DataTemplate(() => new Label { HeightRequest = 32, Text = "Group" })
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
			{
				var native = Assert.IsType<MauiItemsView>(handler.PlatformView);
				await AssertEventually(() => native.ScrollViewerControl is { ScrollableHeight: > 0 } &&
					native.ItemsRepeaterControl.TryGetElement(0) is FrameworkElement { IsLoaded: true, ActualHeight: > 0 });
				var scroll = native.ScrollViewerControl;
				var repeater = native.ItemsRepeaterControl;
				int emptyHeaderIndex = first.Length + 1;
				Assert.Null(repeater.TryGetElement(emptyHeaderIndex));

				var scrollCompleted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
				scroll.ViewChanged += OnScrollCompleted;
				try
				{
					if (byObject)
						collectionView.ScrollToGroup(empty, animate);
					else
						collectionView.ScrollToGroup(1, animate);

					await scrollCompleted.Task.WaitAsync(TimeSpan.FromSeconds(5));
					await AssertEventually(() =>
						scroll.VerticalOffset > 1 && scroll.VerticalOffset < scroll.ScrollableHeight - 1 &&
						repeater.TryGetElement(emptyHeaderIndex) is FrameworkElement { IsLoaded: true, ActualHeight: > 0 } header &&
						Math.Abs(header.TransformToVisual(scroll).TransformPoint(default).Y) <= 1, timeout: 5000);
				}
				finally
				{
					scroll.ViewChanged -= OnScrollCompleted;
				}

				var context = Assert.IsType<ItemTemplateContext2>(repeater.ItemsSourceView.GetAt(emptyHeaderIndex));
				Assert.True(context.IsHeader);
				Assert.Same(empty, context.Item);

				void OnScrollCompleted(object sender, Microsoft.UI.Xaml.Controls.ScrollViewerViewChangedEventArgs args)
				{
					if (!args.IsIntermediate && scroll.VerticalOffset > 1)
						scrollCompleted.TrySetResult();
				}
			});
		}

		[Theory]
		[InlineData(global::Windows.System.VirtualKey.Right, 40d)]
		[InlineData(global::Windows.System.VirtualKey.A, 0d)]
		public async Task CollectionView2OnlyNavigationKeysCancelQueuedGroupHeaderAlignment(global::Windows.System.VirtualKey key, double expectedOffset)
		{
			SetupBuilderCollectionView2();
			var collectionView = new CollectionView
			{
				WidthRequest = 300,
				HeightRequest = 120,
				IsGrouped = true,
				ItemsSource = new[] { Enumerable.Range(0, 20).ToArray() },
				ItemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Horizontal),
				ItemTemplate = new Controls.DataTemplate(() => new Label { WidthRequest = 60, Text = "Item" }),
				GroupHeaderTemplate = new Controls.DataTemplate(() => new Label { WidthRequest = 80, Text = "Group" })
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
			{
				var native = Assert.IsType<MauiItemsView>(handler.PlatformView);
				await AssertEventually(() => native.ScrollViewerControl is { ScrollableWidth: > 40 } &&
					native.ItemsRepeaterControl.TryGetElement(0) is FrameworkElement { ActualWidth: > 40 });
				var scroll = native.ScrollViewerControl;
				Assert.True(scroll.ChangeView(20, null, null, disableAnimation: true));
				await AssertEventually(() => Math.Abs(scroll.HorizontalOffset - 20) <= 1);
				await DrainDispatcher();
				Assert.True(IsHeaderAt(-20));

				var newerScroll = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
				var replacementCompleted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
				scroll.ViewChanged += OnHeaderScrollCompleted;
				scroll.ViewChanged += OnReplacementCompleted;
				try
				{
					collectionView.ScrollToGroup(0, animate: false);
					Assert.True(await newerScroll.Task.WaitAsync(TimeSpan.FromSeconds(5)));
					await replacementCompleted.Task.WaitAsync(TimeSpan.FromSeconds(5));
					await AssertEventually(() => Math.Abs(scroll.HorizontalOffset - expectedOffset) <= 1);
					await DrainDispatcher();
					Assert.InRange(scroll.HorizontalOffset, expectedOffset - 1, expectedOffset + 1);
					Assert.True(IsHeaderAt(-expectedOffset));
				}
				finally
				{
					scroll.ViewChanged -= OnHeaderScrollCompleted;
					scroll.ViewChanged -= OnReplacementCompleted;
				}

				void OnHeaderScrollCompleted(object sender, Microsoft.UI.Xaml.Controls.ScrollViewerViewChangedEventArgs args)
				{
					if (args.IsIntermediate || Math.Abs(scroll.HorizontalOffset) > 1)
						return;

					// The handler queues its correction before this listener sees the final ViewChanged.
					scroll.ViewChanged -= OnHeaderScrollCompleted;
					handler.CancelHeaderAlignmentForNavigationKey(key);
					bool moved = scroll.ChangeView(40, null, null, disableAnimation: true);
					scroll.UpdateLayout();
					newerScroll.SetResult(moved);
				}

				void OnReplacementCompleted(object sender, Microsoft.UI.Xaml.Controls.ScrollViewerViewChangedEventArgs args)
				{
					if (!args.IsIntermediate && Math.Abs(scroll.HorizontalOffset - 40) <= 1)
						replacementCompleted.TrySetResult();
				}

				bool IsHeaderAt(double offset) =>
					native.ItemsRepeaterControl.TryGetElement(0) is FrameworkElement { ActualWidth: > 0 } header &&
					Math.Abs(header.TransformToVisual(scroll).TransformPoint(default).X - offset) <= 1;

				Task DrainDispatcher()
				{
					var idle = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
					Assert.True(scroll.DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () => idle.SetResult()));
					return idle.Task.WaitAsync(TimeSpan.FromSeconds(5));
				}
			});
		}

		[Theory]
		[InlineData(SnapPointsType.None, false)]
		[InlineData(SnapPointsType.MandatorySingle, false)]
		[InlineData(SnapPointsType.MandatorySingle, true)]
		public async Task CollectionView2ScrollToGroupRealizesNeighborsAfterDistantGridJumps(SnapPointsType snapPoints, bool animate)
		{
			SetupBuilderCollectionView2();

			const int groupSize = 10;
			var groups = Enumerable.Range(0, 18)
				.Select(group => Enumerable.Range(0, groupSize).Select(item => $"{group}: {item}").ToArray())
				.ToList<object>();
			groups.Insert(1, null);
			var collectionView = new CollectionView
			{
				WidthRequest = 300,
				HeightRequest = 240,
				IsGrouped = true,
				ItemsSource = groups,
				ItemsLayout = new GridItemsLayout(2, ItemsLayoutOrientation.Vertical) { SnapPointsType = snapPoints },
				ItemTemplate = new Controls.DataTemplate(() => new Label { HeightRequest = 50, Text = "Item" }),
				GroupHeaderTemplate = new Controls.DataTemplate(() => new Label { HeightRequest = 32, Text = "Group" })
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
			{
				var native = Assert.IsType<MauiItemsView>(handler.PlatformView);
				await AssertEventually(() => native.ScrollViewerControl is { ScrollableHeight: > 0 });
				var scroll = native.ScrollViewerControl;
				const int distantGroup = 12;
				int distantHeader = distantGroup * (groupSize + 1);

				foreach (var (sourceIndex, headerIndex) in new[] { (distantGroup + 1, distantHeader), (0, 0) })
				{
					collectionView.ScrollToGroup(sourceIndex, animate);
					await AssertEventually(() =>
					{
						var repeater = native.ItemsRepeaterControl;
						return repeater?.TryGetElement(headerIndex) is FrameworkElement { ActualHeight: > 0 } header &&
							Math.Abs(header.TransformToVisual(scroll).TransformPoint(default).Y) <= 1 &&
							HasVisibleNeighbor(headerIndex + 1) && HasVisibleNeighbor(headerIndex + 2) &&
							HasVisibleNeighbor(headerIndex + 7) && HasVisibleNeighbor(headerIndex + 8);

						bool HasVisibleNeighbor(int index)
						{
							if (repeater.TryGetElement(index) is not FrameworkElement { ActualHeight: > 0, ActualWidth: > 0 } item)
								return false;

							double top = item.TransformToVisual(scroll).TransformPoint(default).Y;
							return top > 0 && top + item.ActualHeight <= scroll.ViewportHeight + 1;
						}
					});
				}
			});
		}

		[Fact]
		public async Task CollectionView2ScrollToGroupedItemUsesUpdatedRanges()
		{
			SetupBuilderCollectionView2();

			var first = new ObservableCollection<string>(Enumerable.Range(0, 20).Select(i => $"First {i}"));
			var second = new ObservableCollection<string>(Enumerable.Range(0, 20).Select(i => $"Second {i}"));
			var collectionView = new CollectionView
			{
				HeightRequest = 240,
				IsGrouped = true,
				ItemsSource = new System.Collections.IEnumerable[] { first, second, first.ToArray() },
				ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset,
				ItemTemplate = new Controls.DataTemplate(() => new Label { HeightRequest = 50, Text = "Item" }),
				GroupHeaderTemplate = new Controls.DataTemplate(() => new Label { HeightRequest = 32, Text = "Group" }),
				GroupFooterTemplate = new Controls.DataTemplate(() => new Label { HeightRequest = 32, Text = "End of group" })
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
			{
				var native = Assert.IsType<MauiItemsView>(handler.PlatformView);
				await AssertEventually(() => native.ScrollViewerControl is { ScrollableHeight: > 0 });
				var scroll = native.ScrollViewerControl;

				first.Insert(0, "Inserted");
				collectionView.ScrollTo(12, 1, ScrollToPosition.Start, animate: false);
				await AssertEventually(() => IsAligned(first.Count + 3 + 12));

				first.RemoveAt(0);
				collectionView.ScrollTo(second[4], second, ScrollToPosition.Start, animate: false);
				await AssertEventually(() => IsAligned(first.Count + 3 + 4));

				double previousOffset = scroll.VerticalOffset;
				collectionView.ScrollTo(second.Count, 1, ScrollToPosition.Start, animate: false);
				native.UpdateLayout();
				await Task.Yield();
				Assert.InRange(scroll.VerticalOffset - previousOffset, -1, 1);

				bool IsAligned(int index) =>
					native.ItemsRepeaterControl?.TryGetElement(index) is FrameworkElement { ActualHeight: > 0 } item &&
					Math.Abs(item.TransformToVisual(scroll).TransformPoint(default).Y) <= 1;
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task LegacyGridLayoutReplacementUpdatesPanelAndSubscription(bool useItemTemplate)
		{
			SetupBuilder();

			var items = new[] { "First", "Second", "Third", "Fourth", "Fifth", "Sixth", "Seventh", "Eighth" };
			var originalLayout = new GridItemsLayout(2, ItemsLayoutOrientation.Vertical);
			var collectionView = new CollectionView
			{
				WidthRequest = 400,
				HeightRequest = 400,
				ItemsSource = items,
				ItemsLayout = originalLayout,
				SelectionMode = Controls.SelectionMode.Single,
				SelectedItem = items[0]
			};

			if (useItemTemplate)
			{
				collectionView.ItemTemplate = new Controls.DataTemplate(() =>
				{
					var label = new Label();
					label.SetBinding(Label.TextProperty, ".");
					return label;
				});
			}

			await CreateHandlerAndAddToWindow<CollectionViewHandler>(collectionView, async handler =>
			{
				var gridView = Assert.IsType<FormsGridView>(handler.PlatformView);
				await AssertEventually(() => gridView.IsLoaded && gridView.ItemsPanelRoot is UI.Xaml.Controls.ItemsWrapGrid);

				var replacementLayout = new GridItemsLayout(4, ItemsLayoutOrientation.Horizontal);
				collectionView.ItemsLayout = replacementLayout;
				gridView.UpdateLayout();

				await AssertEventually(() =>
					gridView.ItemsPanelRoot is UI.Xaml.Controls.ItemsWrapGrid panel &&
					panel.Orientation == UI.Xaml.Controls.Orientation.Vertical &&
					panel.MaximumRowsOrColumns == 4 &&
					gridView.ContainerFromIndex(3) is UI.Xaml.Controls.GridViewItem item &&
					item.ActualHeight > 0);

				var first = Assert.IsType<UI.Xaml.Controls.GridViewItem>(gridView.ContainerFromIndex(0));
				var firstPosition = first.TransformToVisual(gridView).TransformPoint(new global::Windows.Foundation.Point());
				var previousY = firstPosition.Y;
				for (int i = 1; i < 4; i++)
				{
					var item = Assert.IsType<UI.Xaml.Controls.GridViewItem>(gridView.ContainerFromIndex(i));
					var position = item.TransformToVisual(gridView).TransformPoint(new global::Windows.Foundation.Point());
					Assert.Equal(firstPosition.X, position.X, 1);
					Assert.True(position.Y > previousY);
					previousY = position.Y;
				}

				Assert.Same(gridView, handler.PlatformView);
				Assert.Same(items[0], collectionView.SelectedItem);
				Assert.Single(gridView.SelectedItems);
				Assert.Equal(UI.Xaml.Controls.ScrollMode.Enabled, UI.Xaml.Controls.ScrollViewer.GetHorizontalScrollMode(gridView));
				Assert.Equal(UI.Xaml.Controls.ScrollMode.Disabled, UI.Xaml.Controls.ScrollViewer.GetVerticalScrollMode(gridView));

				replacementLayout.Span = 3;
				await AssertEventually(() =>
					gridView.ItemsPanelRoot is UI.Xaml.Controls.ItemsWrapGrid panel && panel.MaximumRowsOrColumns == 3);
				originalLayout.Span = 7;
				Assert.Equal(3, gridView.Span);

				replacementLayout.HorizontalItemSpacing = 10;
				replacementLayout.VerticalItemSpacing = 6;
				var margin = Assert.Single(gridView.ItemContainerStyle.Setters.OfType<WSetter>(),
					setter => setter.Property == FrameworkElement.MarginProperty);
				Assert.Equal(new UI.Xaml.Thickness(5, 3, 5, 3), Assert.IsType<UI.Xaml.Thickness>(margin.Value));

				collectionView.ItemsLayout = new GridItemsLayout(2, ItemsLayoutOrientation.Vertical);
				gridView.UpdateLayout();
				await AssertEventually(() =>
					gridView.ItemsPanelRoot is UI.Xaml.Controls.ItemsWrapGrid panel &&
					panel.Orientation == UI.Xaml.Controls.Orientation.Horizontal &&
					panel.MaximumRowsOrColumns == 2);

				Assert.Equal(UI.Xaml.Controls.ScrollMode.Disabled, UI.Xaml.Controls.ScrollViewer.GetHorizontalScrollMode(gridView));
				Assert.Equal(UI.Xaml.Controls.ScrollMode.Enabled, UI.Xaml.Controls.ScrollViewer.GetVerticalScrollMode(gridView));
				Assert.Equal(UI.Xaml.Controls.ScrollBarVisibility.Disabled, UI.Xaml.Controls.ScrollViewer.GetHorizontalScrollBarVisibility(gridView));
				Assert.Same(items[0], collectionView.SelectedItem);
				Assert.Single(gridView.SelectedItems);
			});
		}

		[Fact(DisplayName = "Legacy CollectionView Keeps Custom ScrollBar Mapping After Orientation Change")]
		public async Task LegacyOrientationChangeKeepsCustomScrollBarMapping()
		{
			var mapper = new PropertyMapper<CollectionView, CollectionViewHandler>(CollectionViewHandler.Mapper);
			mapper.AppendToMapping(nameof(CollectionView.HorizontalScrollBarVisibility), (handler, view) =>
				UI.Xaml.Controls.ScrollViewer.SetHorizontalScrollBarVisibility(handler.PlatformView, UI.Xaml.Controls.ScrollBarVisibility.Hidden));
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				RegisterCommonHandlers(handlers);
				handlers.AddHandler<CollectionView>(_ => new CollectionViewHandler(mapper));
			}));

			var collectionView = new CollectionView
			{
				ItemsSource = Enumerable.Range(0, 30).ToArray(),
				ItemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Vertical)
			};
			var layout = new Grid { WidthRequest = 400, HeightRequest = 400, Children = { collectionView } };

			await CreateHandlerAndAddToWindow<LayoutHandler>(layout, async _ =>
			{
				var handler = (CollectionViewHandler)collectionView.Handler;
				await AssertEventually(() => handler.PlatformView.IsLoaded);

				collectionView.ItemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Horizontal);

				var horizontalList = Assert.IsType<FormsListView>(handler.PlatformView);
				Assert.Equal(UI.Xaml.Controls.ScrollBarVisibility.Hidden, UI.Xaml.Controls.ScrollViewer.GetHorizontalScrollBarVisibility(horizontalList));
			});
		}

		[Theory]
		[InlineData(ItemsLayoutOrientation.Vertical)]
		[InlineData(ItemsLayoutOrientation.Horizontal)]
		public async Task LegacyCustomItemsPanelDoesNotReplaceMatchingList(ItemsLayoutOrientation initialOrientation)
		{
			var mappingCount = 0;
			var mapper = new PropertyMapper<CollectionView, CollectionViewHandler>(CollectionViewHandler.Mapper);
			mapper.AppendToMapping(nameof(CollectionView.ItemsSource), (handler, view) =>
			{
				// Stop a faulty replay before it can overflow the test process's stack.
				if (++mappingCount > 8)
					throw new InvalidOperationException("ItemsSource mapping repeatedly replayed for a matching custom panel.");

				if (view.ItemsLayout is LinearItemsLayout linearLayout)
				{
					handler.PlatformView.ItemsPanel = (UI.Xaml.Controls.ItemsPanelTemplate)UI.Xaml.Markup.XamlReader.Load(
						$"<ItemsPanelTemplate xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\"><ItemsStackPanel Orientation=\"{linearLayout.Orientation}\" /></ItemsPanelTemplate>");
				}
			});
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				RegisterCommonHandlers(handlers);
				handlers.AddHandler<CollectionView>(_ => new CollectionViewHandler(mapper));
			}));

			var collectionView = new CollectionView
			{
				ItemsSource = Enumerable.Range(0, 30).ToArray(),
				ItemsLayout = new LinearItemsLayout(initialOrientation)
			};
			var layout = new Grid { WidthRequest = 400, HeightRequest = 400, Children = { collectionView } };

			await CreateHandlerAndAddToWindow<LayoutHandler>(layout, async _ =>
			{
				var handler = (CollectionViewHandler)collectionView.Handler;
				await AssertEventually(() => handler.PlatformView.IsLoaded);

				async Task AssertMatchingList(ItemsLayoutOrientation orientation)
				{
					var list = Assert.IsType<FormsListView>(handler.PlatformView);
					await AssertEventually(() => list.ItemsPanelRoot is UI.Xaml.Controls.ItemsStackPanel panel &&
						panel.Orientation == (orientation == ItemsLayoutOrientation.Horizontal
							? UI.Xaml.Controls.Orientation.Horizontal : UI.Xaml.Controls.Orientation.Vertical));
					var count = mappingCount;
					handler.UpdateValue(nameof(CollectionView.ItemsLayout));
					Assert.Same(list, handler.PlatformView);
					Assert.Equal(count, mappingCount);
				}

				await AssertMatchingList(initialOrientation);
				var oppositeOrientation = initialOrientation == ItemsLayoutOrientation.Vertical
					? ItemsLayoutOrientation.Horizontal : ItemsLayoutOrientation.Vertical;
				var originalList = handler.PlatformView;
				collectionView.ItemsLayout = new LinearItemsLayout(oppositeOrientation);
				Assert.NotSame(originalList, handler.PlatformView);
				await AssertMatchingList(oppositeOrientation);

				foreach (var orientation in new[] { ItemsLayoutOrientation.Horizontal, ItemsLayoutOrientation.Vertical })
				{
					collectionView.ItemsLayout = new GridItemsLayout(2, ItemsLayoutOrientation.Vertical);
					Assert.IsType<FormsGridView>(handler.PlatformView);
					collectionView.ItemsLayout = new LinearItemsLayout(orientation);
					await AssertMatchingList(orientation);
				}
			});
		}

		[Fact(DisplayName = "Legacy CollectionView Replaces Platform View When Layout Kind Changes")]
		public async Task LegacyLayoutKindChangeReplacesPlatformView()
		{
			SetupBuilder();

			var items = Enumerable.Range(0, 8).Select(i => $"Item {i}").ToArray();
			var header = new Label { Text = "Header" };
			var footer = new Label { Text = "Footer" };
			var collectionView = new CollectionView
			{
				ItemsSource = items,
				Header = header,
				Footer = footer,
				SelectionMode = Controls.SelectionMode.Single,
				SelectedItem = items[1],
				ItemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Vertical),
				ItemTemplate = new Controls.DataTemplate(() =>
				{
					var label = new Label { HeightRequest = 40 };
					label.SetBinding(Label.TextProperty, ".");
					return label;
				})
			};
			var layout = new Grid { WidthRequest = 400, HeightRequest = 400, Children = { collectionView } };

			await CreateHandlerAndAddToWindow<LayoutHandler>(layout, async layoutHandler =>
			{
				var handler = (CollectionViewHandler)collectionView.Handler;
				var verticalList = Assert.IsType<FormsListView>(handler.PlatformView);
				await AssertEventually(() => verticalList.IsLoaded && verticalList.ItemsPanelRoot is UI.Xaml.Controls.ItemsStackPanel);

				collectionView.ItemsLayout = new GridItemsLayout(2, ItemsLayoutOrientation.Vertical);

				var gridView = Assert.IsType<FormsGridView>(handler.PlatformView);
				Assert.Same(layoutHandler.PlatformView, gridView.Parent);
				Assert.Null(verticalList.Parent);
				Assert.Null(verticalList.Header);
				Assert.Null(verticalList.Footer);
				await AssertEventually(() =>
					gridView.ItemsPanelRoot is UI.Xaml.Controls.ItemsWrapGrid { MaximumRowsOrColumns: 2 } &&
					gridView.ContainerFromIndex(1) is UI.Xaml.Controls.GridViewItem { ActualWidth: > 0 });

				var first = Assert.IsType<UI.Xaml.Controls.GridViewItem>(gridView.ContainerFromIndex(0));
				var second = Assert.IsType<UI.Xaml.Controls.GridViewItem>(gridView.ContainerFromIndex(1));
				var firstPosition = first.TransformToVisual(gridView).TransformPoint(new global::Windows.Foundation.Point());
				var secondPosition = second.TransformToVisual(gridView).TransformPoint(new global::Windows.Foundation.Point());
				Assert.Equal(firstPosition.Y, secondPosition.Y, 1);
				Assert.True(secondPosition.X > firstPosition.X);
				Assert.Same(header, gridView.Header);
				Assert.Same(footer, gridView.Footer);
				await AssertEventually(() => ((FrameworkElement)header.Handler.PlatformView).IsLoaded);
				Assert.Same(items[1], collectionView.SelectedItem);
				Assert.Single(gridView.SelectedItems);

				collectionView.ItemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Horizontal);

				var horizontalList = Assert.IsType<FormsListView>(handler.PlatformView);
				Assert.Same(layoutHandler.PlatformView, horizontalList.Parent);
				Assert.Null(gridView.Parent);
				await AssertEventually(() =>
					horizontalList.ItemsPanelRoot is UI.Xaml.Controls.ItemsStackPanel { Orientation: UI.Xaml.Controls.Orientation.Horizontal });

				collectionView.ItemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Vertical);

				var finalList = Assert.IsType<FormsListView>(handler.PlatformView);
				Assert.NotSame(horizontalList, finalList);
				Assert.Same(layoutHandler.PlatformView, finalList.Parent);
				await AssertEventually(() =>
					finalList.ItemsPanelRoot is UI.Xaml.Controls.ItemsStackPanel { Orientation: UI.Xaml.Controls.Orientation.Vertical });
				Assert.Same(header, finalList.Header);
				Assert.Single(finalList.SelectedItems);
			});
		}

		[Fact(DisplayName = "Legacy CollectionView In Border Stays Hosted And Scrollable When Orientation Changes")]
		public async Task LegacyOrientationChangeInBorderKeepsContentAndScrolling()
		{
			EnsureHandlerCreated(builder =>
			{
				builder.ConfigureMauiHandlers(handlers =>
				{
					RegisterCommonHandlers(handlers);
					handlers.AddHandler<CollectionView, CollectionViewHandler>();
					handlers.AddHandler<Border, BorderHandler>();
				});
			});

			var collectionView = new CollectionView
			{
				ItemsSource = Enumerable.Range(0, 30).Select(i => $"Item {i}").ToArray(),
				ItemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Vertical),
				ItemTemplate = new Controls.DataTemplate(() =>
				{
					var label = new Label { WidthRequest = 100, HeightRequest = 40 };
					label.SetBinding(Label.TextProperty, ".");
					return label;
				})
			};
			var border = new Border
			{
				WidthRequest = 400,
				HeightRequest = 400,
				StrokeShape = new Controls.Shapes.RoundRectangle { CornerRadius = 10 },
				Content = collectionView
			};

			await CreateHandlerAndAddToWindow<BorderHandler>(border, async borderHandler =>
			{
				var handler = (CollectionViewHandler)collectionView.Handler;
				var contentPanel = Assert.IsType<ContentPanel>(borderHandler.PlatformView);
				var verticalList = Assert.IsType<FormsListView>(handler.PlatformView);
				await AssertEventually(() => verticalList.IsLoaded);

				collectionView.ItemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Horizontal);

				var horizontalList = Assert.IsType<FormsListView>(handler.PlatformView);
				Assert.NotSame(verticalList, horizontalList);
				Assert.Same(horizontalList, contentPanel.Content);
				Assert.Null(verticalList.Parent);
				Assert.NotEqual(UI.Xaml.Controls.ScrollBarVisibility.Disabled, UI.Xaml.Controls.ScrollViewer.GetHorizontalScrollBarVisibility(horizontalList));
				await AssertEventually(() =>
					horizontalList.GetFirstDescendant<UI.Xaml.Controls.ScrollViewer>() is { ScrollableWidth: > 0 });
			});
		}

		[Fact(DisplayName = "Legacy CollectionView Restores Native ScrollBar Default After Orientation Change")]
		public async Task LegacyOrientationChangeRestoresNativeScrollBarDefault()
		{
			SetupBuilder();

			var collectionView = new CollectionView
			{
				ItemsSource = Enumerable.Range(0, 30).Select(i => $"Item {i}").ToArray(),
				HorizontalScrollBarVisibility = ScrollBarVisibility.Never,
				ItemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Vertical)
			};
			var layout = new Grid { WidthRequest = 400, HeightRequest = 400, Children = { collectionView } };

			await CreateHandlerAndAddToWindow<LayoutHandler>(layout, async _ =>
			{
				var handler = (CollectionViewHandler)collectionView.Handler;
				await AssertEventually(() => handler.PlatformView.IsLoaded);

				collectionView.ItemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Horizontal);
				var horizontalList = Assert.IsType<FormsListView>(handler.PlatformView);
				Assert.Equal(UI.Xaml.Controls.ScrollBarVisibility.Hidden, UI.Xaml.Controls.ScrollViewer.GetHorizontalScrollBarVisibility(horizontalList));

				collectionView.HorizontalScrollBarVisibility = ScrollBarVisibility.Default;
				Assert.Equal(UI.Xaml.Controls.ScrollBarVisibility.Auto, UI.Xaml.Controls.ScrollViewer.GetHorizontalScrollBarVisibility(horizontalList));
			});
		}

		[Theory(DisplayName = "Legacy CollectionView Restores Native ScrollBar Defaults After Switching To Grid")]
		[InlineData(ItemsLayoutOrientation.Vertical)]
		[InlineData(ItemsLayoutOrientation.Horizontal)]
		public async Task LegacyLinearToGridRestoresNativeScrollBarDefaults(ItemsLayoutOrientation gridOrientation)
		{
			SetupBuilder();

			var items = Enumerable.Range(0, 30).Select(i => $"Item {i}").ToArray();
			var collectionView = new CollectionView
			{
				ItemsSource = items,
				HorizontalScrollBarVisibility = ScrollBarVisibility.Never,
				VerticalScrollBarVisibility = ScrollBarVisibility.Never,
				ItemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Vertical)
			};
			var reference = new CollectionView
			{
				ItemsSource = items,
				ItemsLayout = new GridItemsLayout(2, gridOrientation)
			};
			var layout = new Grid
			{
				WidthRequest = 400,
				HeightRequest = 400,
				RowDefinitions = new RowDefinitionCollection(new RowDefinition(), new RowDefinition()),
				Children = { collectionView, reference }
			};
			Grid.SetRow(reference, 1);

			await CreateHandlerAndAddToWindow<LayoutHandler>(layout, async _ =>
			{
				var handler = (CollectionViewHandler)collectionView.Handler;
				var referenceView = ((CollectionViewHandler)reference.Handler).PlatformView;
				await AssertEventually(() => handler.PlatformView.IsLoaded && referenceView.IsLoaded);

				collectionView.ItemsLayout = new GridItemsLayout(2, gridOrientation);
				var gridView = Assert.IsType<FormsGridView>(handler.PlatformView);
				Assert.Equal(UI.Xaml.Controls.ScrollBarVisibility.Hidden, UI.Xaml.Controls.ScrollViewer.GetHorizontalScrollBarVisibility(gridView));
				Assert.Equal(UI.Xaml.Controls.ScrollBarVisibility.Hidden, UI.Xaml.Controls.ScrollViewer.GetVerticalScrollBarVisibility(gridView));

				collectionView.HorizontalScrollBarVisibility = ScrollBarVisibility.Default;
				collectionView.VerticalScrollBarVisibility = ScrollBarVisibility.Default;

				Assert.Equal(UI.Xaml.Controls.ScrollViewer.GetHorizontalScrollBarVisibility(referenceView), UI.Xaml.Controls.ScrollViewer.GetHorizontalScrollBarVisibility(gridView));
				Assert.Equal(UI.Xaml.Controls.ScrollViewer.GetVerticalScrollBarVisibility(referenceView), UI.Xaml.Controls.ScrollViewer.GetVerticalScrollBarVisibility(gridView));
			});
		}

		[Fact(DisplayName = "Legacy CollectionView Scroll Deltas Start From New View After Orientation Change")]
		public async Task LegacyOrientationChangeResetsScrollDeltaBaseline()
		{
			SetupBuilder();

			var collectionView = new CollectionView
			{
				ItemsSource = Enumerable.Range(0, 50).Select(i => $"Item {i}").ToArray(),
				ItemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Vertical),
				ItemTemplate = new Controls.DataTemplate(() =>
				{
					var label = new Label { WidthRequest = 100, HeightRequest = 40 };
					label.SetBinding(Label.TextProperty, ".");
					return label;
				})
			};
			var layout = new Grid { WidthRequest = 400, HeightRequest = 400, Children = { collectionView } };
			var scrolledEvents = new List<ItemsViewScrolledEventArgs>();
			collectionView.Scrolled += (_, e) => scrolledEvents.Add(e);

			await CreateHandlerAndAddToWindow<LayoutHandler>(layout, async _ =>
			{
				var handler = (CollectionViewHandler)collectionView.Handler;
				var verticalList = handler.PlatformView;
				await AssertEventually(() => verticalList.GetFirstDescendant<UI.Xaml.Controls.ScrollViewer>() is { ScrollableHeight: > 500 });
				var verticalScrollViewer = verticalList.GetFirstDescendant<UI.Xaml.Controls.ScrollViewer>();
				verticalScrollViewer.ChangeView(null, 500, null, true);
				await AssertEventually(() => verticalScrollViewer.VerticalOffset > 400 && scrolledEvents.Count > 0 && scrolledEvents[^1].VerticalOffset > 400);

				collectionView.ItemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Horizontal);
				var horizontalList = handler.PlatformView;
				await AssertEventually(() => horizontalList.GetFirstDescendant<UI.Xaml.Controls.ScrollViewer>() is { ScrollableWidth: > 100 });
				scrolledEvents.Clear();

				horizontalList.GetFirstDescendant<UI.Xaml.Controls.ScrollViewer>().ChangeView(100, null, null, true);
				await AssertEventually(() => scrolledEvents.Count > 0);

				Assert.Equal(0, scrolledEvents[0].VerticalDelta);
				Assert.Equal(scrolledEvents[0].HorizontalOffset, scrolledEvents[0].HorizontalDelta);
			});
		}

		[Fact(DisplayName = "Legacy CollectionView Keeps EmptyView When Layout Kind Changes")]
		public async Task LegacyLayoutKindChangeKeepsEmptyView()
		{
			SetupBuilder();

			var emptyView = new Label { Text = "No items" };
			var collectionView = new CollectionView
			{
				ItemsSource = new ObservableCollection<string>(),
				EmptyView = emptyView,
				ItemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Vertical)
			};
			var layout = new Grid { WidthRequest = 400, HeightRequest = 400, Children = { collectionView } };

			await CreateHandlerAndAddToWindow<LayoutHandler>(layout, async layoutHandler =>
			{
				var handler = (CollectionViewHandler)collectionView.Handler;
				await AssertEventually(() => ((FrameworkElement)emptyView.Handler.PlatformView).IsLoaded);

				collectionView.ItemsLayout = new GridItemsLayout(2, ItemsLayoutOrientation.Vertical);

				var gridView = Assert.IsType<FormsGridView>(handler.PlatformView);
				Assert.Equal(UI.Xaml.Visibility.Visible, gridView.EmptyViewVisibility);
				await AssertEventually(() =>
					emptyView.Handler?.PlatformView is FrameworkElement { IsLoaded: true } platformEmptyView &&
					platformEmptyView.ActualWidth > 0);
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task LegacyHorizontalGridOnlyMeasuresAllItemWidthsWhenOptedIn(bool optIn)
		{
			SetupBuilder();

			var items = new[] { "A", "Capuchin Monkey Squirrel Monkey" };
			var itemsLayout = new GridItemsLayout(1, ItemsLayoutOrientation.Horizontal);
			var collectionView = new CollectionView
			{
				WidthRequest = 400,
				HeightRequest = 300,
				ItemsSource = items,
				ItemsLayout = itemsLayout,
				ItemTemplate = new Controls.DataTemplate(() =>
				{
					var label = new Label { LineBreakMode = LineBreakMode.WordWrap };
					label.SetBinding(Label.TextProperty, ".");
					return label;
				})
			};

			await RunLegacyHorizontalGridSizingTest(collectionView, async handler =>
			{
				var gridView = Assert.IsType<FormsGridView>(handler.PlatformView);
				await AssertEventually(() => gridView.IsLoaded &&
					gridView.ContainerFromIndex(1) is UI.Xaml.Controls.GridViewItem { ActualHeight: > 0 });

				var first = Assert.IsType<UI.Xaml.Controls.GridViewItem>(gridView.ContainerFromIndex(0));
				var longerItem = Assert.IsType<UI.Xaml.Controls.GridViewItem>(gridView.ContainerFromIndex(1));
				var scrollViewer = gridView.GetFirstDescendant<UI.Xaml.Controls.ScrollViewer>();
				Assert.NotNull(scrollViewer);
				var text = longerItem.GetFirstDescendant<UI.Xaml.Controls.TextBlock>();
				Assert.NotNull(text);

				var widthProbe = new UI.Xaml.Controls.TextBlock
				{
					Text = items[1],
					FontFamily = text.FontFamily,
					FontSize = text.FontSize,
					FontWeight = text.FontWeight,
					FontStyle = text.FontStyle
				};
				widthProbe.Measure(new global::Windows.Foundation.Size(double.PositiveInfinity, double.PositiveInfinity));
				var requiredWidth = widthProbe.DesiredSize.Width;

				if (!optIn)
				{
					Assert.True(text.ActualHeight > widthProbe.DesiredSize.Height);
					Assert.True(longerItem.ActualWidth < requiredWidth);
					return;
				}

				await AssertEventually(() =>
				{
					return first.ActualWidth >= requiredWidth - 1 &&
						longerItem.ActualWidth >= requiredWidth - 1 &&
						first.ActualWidth < scrollViewer.ViewportWidth - 1;
				});
			}, optIn);
		}

		async Task RunLegacyHorizontalGridSizingTest(CollectionView view, Func<CollectionViewHandler, Task> action, bool optIn = true)
		{
			const string switchName = FormsGridView.MeasureAllHorizontalGridItemsSwitch;
			AppContext.TryGetSwitch(switchName, out var previousValue);
			AppContext.SetSwitch(switchName, optIn);
			try
			{
				await CreateHandlerAndAddToWindow(view, action);
			}
			finally
			{
				AppContext.SetSwitch(switchName, previousValue);
			}
		}

		[Theory]
		[InlineData(NotifyCollectionChangedAction.Remove, false)]
		[InlineData(NotifyCollectionChangedAction.Replace, false)]
		[InlineData(NotifyCollectionChangedAction.Reset, false)]
		[InlineData(NotifyCollectionChangedAction.Remove, true)]
		[InlineData(NotifyCollectionChangedAction.Replace, true)]
		[InlineData(NotifyCollectionChangedAction.Reset, true)]
		public async Task LegacyHorizontalGridRecalculatesItemWidthAfterCollectionChanges(NotifyCollectionChangedAction change, bool isGrouped)
		{
			SetupBuilder();

			const string shortItem = "A";
			var items = new ObservableCollection<string> { shortItem, new string('W', 48) };
			var collectionView = new CollectionView
			{
				WidthRequest = 400,
				HeightRequest = 200,
				IsGrouped = isGrouped,
				ItemsSource = isGrouped ? new ObservableCollection<ObservableCollection<string>> { items } : items,
				ItemsLayout = new GridItemsLayout(1, ItemsLayoutOrientation.Horizontal),
				ItemSizingStrategy = ItemSizingStrategy.MeasureAllItems,
				ItemTemplate = new Controls.DataTemplate(() =>
				{
					var label = new Label { LineBreakMode = LineBreakMode.NoWrap };
					label.SetBinding(Label.TextProperty, ".");
					return label;
				})
			};

			await RunLegacyHorizontalGridSizingTest(collectionView, async handler =>
			{
				var gridView = Assert.IsType<FormsGridView>(handler.PlatformView);
				await AssertEventually(() =>
					gridView.ContainerFromIndex(1) is UI.Xaml.Controls.GridViewItem { ActualWidth: > 100 });

				var wideWidth = Assert.IsType<UI.Xaml.Controls.GridViewItem>(gridView.ContainerFromIndex(1)).ActualWidth;

				switch (change)
				{
					case NotifyCollectionChangedAction.Remove:
						items.RemoveAt(1);
						break;
					case NotifyCollectionChangedAction.Replace:
						items[1] = shortItem;
						break;
					case NotifyCollectionChangedAction.Reset:
						items.Clear();
						items.Add(shortItem);
						break;
				}

				await AssertEventually(() =>
					gridView.ContainerFromIndex(0) is UI.Xaml.Controls.GridViewItem { ActualWidth: > 0 } item &&
					item.ActualWidth < wideWidth - 1);
			});
		}

		[Fact(DisplayName = "CollectionView2 reset does not scroll its parent (issue #42361)")]
		public async Task CollectionView2ResetDoesNotScrollParentWhenAllItemsFit()
		{
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				RegisterCommonHandlers(handlers);
				handlers.AddHandler<CollectionView, CollectionViewHandler2>();
				handlers.AddHandler<ScrollView, ScrollViewHandler>();
			}));

			var items = new ObservableCollection<string>(Enumerable.Range(0, 100).Select(index => $"Item {index}"));
			var collectionView = new CollectionView
			{
				ItemsSource = items,
				ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepItemsInView,
				SelectionMode = SelectionMode.Single,
				ItemTemplate = new Controls.DataTemplate(() =>
				{
					var label = new Label { HeightRequest = 40 };
					label.SetBinding(Label.TextProperty, ".");
					return label;
				})
			};
			var reset = new Button { Text = "Reset", Margin = new Thickness(0, 100, 0, 0) };
			reset.Clicked += (_, _) =>
			{
				items.Clear();
				for (var index = 0; index < 100; index++)
					items.Add($"Reset item {index}");
			};
			var grid = new Grid
			{
				RowDefinitions = new RowDefinitionCollection(new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Star))
			};
			grid.Add(new VerticalStackLayout { Children = { reset } });
			grid.Add(collectionView, row: 1);
			var scrollView = new ScrollView { Content = grid, WidthRequest = 300, HeightRequest = 300 };

			await CreateHandlerAndAddToWindow<ScrollViewHandler>(scrollView, async handler =>
			{
				var parent = handler.PlatformView;
				var native = Assert.IsType<CollectionViewHandler2>(collectionView.Handler).PlatformView;
				await AssertEventually(() => native.IsLoaded &&
					native.GetFirstDescendant<UI.Xaml.Controls.ScrollViewer>() is { ViewportHeight: > 0 } &&
					parent.ScrollableHeight > 1000,
					timeout: 5000, message: "The populated CollectionView must overflow the outer ScrollView.");
				var inner = native.GetFirstDescendant<UI.Xaml.Controls.ScrollViewer>();
				Assert.NotSame(parent, inner);
				Assert.Equal(0, inner.ScrollableHeight);
				Assert.True(collectionView.Y >= 100, "The first item must be below the parent's initial scroll position.");

				async Task SettleLayoutAsync()
				{
					// ItemsChanged waits for LayoutUpdated, then dispatches StartBringItemIntoView.
					// Drain that work at low priority and allow subsequent native view changes to complete.
					for (var pass = 0; pass < 3; pass++)
					{
						parent.UpdateLayout();
						native.UpdateLayout();
						var drained = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
						Assert.True(parent.DispatcherQueue.TryEnqueue(UI.Dispatching.DispatcherQueuePriority.Low,
							() => drained.SetResult()));
						await drained.Task.WaitAsync(TimeSpan.FromSeconds(2));
						await Task.Delay(100);
					}
				}

				await SettleLayoutAsync();
				parent.ChangeView(null, 0, null, true);
				await SettleLayoutAsync();
				Assert.Equal(0, parent.VerticalOffset);
				var baseline = parent.VerticalOffset;
				var largestOffsetChange = 0d;
				void OnViewChanged(object sender, UI.Xaml.Controls.ScrollViewerViewChangedEventArgs args)
					=> largestOffsetChange = Math.Max(largestOffsetChange, Math.Abs(parent.VerticalOffset - baseline));

				parent.ViewChanged += OnViewChanged;
				try
				{
					((IButtonController)reset).SendClicked();
					await AssertEventually(() => collectionView.LogicalChildrenInternal.OfType<Label>().Any(label =>
						label.Text == "Reset item 0" &&
						label.Handler?.PlatformView is FrameworkElement { IsLoaded: true, ActualHeight: > 0 }),
						timeout: 5000, message: "The repopulated item template was not laid out.");
					await SettleLayoutAsync();

					Assert.Equal(100, items.Count);
					Assert.True(parent.ScrollableHeight > 1000);
					Assert.Equal(0, inner.ScrollableHeight);
					Assert.Equal(baseline, parent.VerticalOffset, precision: 1);
					Assert.True(largestOffsetChange < 0.5,
						$"Resetting the CollectionView moved the outer ScrollViewer by {largestOffsetChange}.");
				}
				finally
				{
					parent.ViewChanged -= OnViewChanged;
				}
			});
		}

		[Theory]
		[InlineData(ItemsUpdatingScrollMode.KeepItemsInView, false)]
		[InlineData(ItemsUpdatingScrollMode.KeepItemsInView, true)]
		[InlineData(ItemsUpdatingScrollMode.KeepLastItemInView, false)]
		[InlineData(ItemsUpdatingScrollMode.KeepLastItemInView, true)]
		public async Task CollectionView2SharedItemsSourceUpdatesWhileHidden(ItemsUpdatingScrollMode scrollMode, bool hiddenFirst)
		{
			SetupBuilderCollectionView2();

			var items = new ObservableCollection<string> { "Item 1", "Item 2", "Item 3" };
			var itemTemplate = new Controls.DataTemplate(() =>
			{
				var label = new Label { HeightRequest = 40 };
				label.SetBinding(Label.TextProperty, ".");
				return label;
			});
			var visible = new CollectionView
			{
				ItemsSource = items,
				ItemTemplate = itemTemplate,
				ItemsUpdatingScrollMode = scrollMode,
				HeightRequest = 200
			};
			var hidden = new CollectionView
			{
				ItemsSource = items,
				ItemTemplate = itemTemplate,
				ItemsUpdatingScrollMode = scrollMode,
				HeightRequest = 200,
				IsVisible = false
			};
			var layout = new VerticalStackLayout();
			layout.Add(hiddenFirst ? hidden : visible);
			layout.Add(hiddenFirst ? visible : hidden);

			await CreateHandlerAndAddToWindow<LayoutHandler>(layout, async handler =>
			{
				var visiblePlatformView = Assert.IsType<CollectionViewHandler2>(visible.Handler).PlatformView;
				var hiddenPlatformView = Assert.IsType<CollectionViewHandler2>(hidden.Handler).PlatformView;
				await AssertEventually(() => visiblePlatformView.IsLoaded && hiddenPlatformView.IsLoaded);

				items.Add("Item 4");
				handler.PlatformView.UpdateLayout();
				await Task.Delay(100);

				Assert.Equal(items, Assert.IsAssignableFrom<System.Collections.IEnumerable>(visiblePlatformView.ItemsSource)
					.Cast<ItemTemplateContext2>().Select(context => Assert.IsType<string>(context.Item)));
				Assert.Equal(items, Assert.IsAssignableFrom<System.Collections.IEnumerable>(hiddenPlatformView.ItemsSource)
					.Cast<ItemTemplateContext2>().Select(context => Assert.IsType<string>(context.Item)));

				hidden.IsVisible = true;
				await AssertEventually(() => hidden.LogicalChildrenInternal.OfType<Label>()
					.Any(label => label.Text == "Item 4" && label.IsLoaded));

				// Hide after layout has queued a scroll but before the dispatcher executes it.
				items.Add("Item 5");
				handler.PlatformView.UpdateLayout();
				hidden.IsVisible = false;
				await Task.Delay(100);

				items.RemoveAt(0);
				items[0] = "Updated item";
				items.Move(0, items.Count - 1);
				items.Clear();
				items.Add("After reset");
				handler.PlatformView.UpdateLayout();
				await Task.Delay(100);

				Assert.Equal(items, Assert.IsAssignableFrom<System.Collections.IEnumerable>(visiblePlatformView.ItemsSource)
					.Cast<ItemTemplateContext2>().Select(context => Assert.IsType<string>(context.Item)));
				Assert.Equal(items, Assert.IsAssignableFrom<System.Collections.IEnumerable>(hiddenPlatformView.ItemsSource)
					.Cast<ItemTemplateContext2>().Select(context => Assert.IsType<string>(context.Item)));

				hidden.IsVisible = true;
				await AssertEventually(() => hidden.LogicalChildrenInternal.OfType<Label>()
					.Any(label => label.Text == "After reset" && label.IsLoaded));
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task GroupStyleDoesNotRequireManagedSelector(bool isGrouped)
		{
			SetupBuilder();

			var collectionView = new CollectionView
			{
				IsGrouped = isGrouped,
				ItemsSource = isGrouped ? new[] { new[] { "Item" } } : new object[] { "Item" },
				ItemTemplate = new Controls.DataTemplate(() => new Label { Text = "Item" })
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler>(collectionView, handler =>
			{
				var control = handler.PlatformView;

				void AssertGroupStyle()
				{
					Assert.Null(control.GroupStyleSelector);
					var style = Assert.Single(control.GroupStyle);
					Assert.Same(UI.Xaml.Application.Current.Resources["GroupHeaderTemplate"], style.HeaderTemplate);
				}

				AssertGroupStyle();
				for (int i = 0; i < 3; i++)
				{
					collectionView.ItemTemplate = new Controls.DataTemplate(() => new Label { Text = "Updated item" });
					collectionView.ItemsLayout = i % 2 == 0
						? new GridItemsLayout(2, ItemsLayoutOrientation.Vertical)
						: new LinearItemsLayout(ItemsLayoutOrientation.Vertical);
					AssertGroupStyle();
				}

				collectionView.ItemsSource = null;
				collectionView.IsGrouped = !isGrouped;
				collectionView.ItemsSource = isGrouped ? new object[] { "Item" } : new[] { new[] { "Item" } };
				AssertGroupStyle();

				return Task.CompletedTask;
			});
		}

		[Theory]
		[InlineData(false, SelectionMode.Single, false)]
		[InlineData(false, SelectionMode.Single, true)]
		[InlineData(false, SelectionMode.Multiple, false)]
		[InlineData(false, SelectionMode.Multiple, true)]
		[InlineData(true, SelectionMode.Single, false)]
		[InlineData(true, SelectionMode.Single, true)]
		[InlineData(true, SelectionMode.Multiple, false)]
		[InlineData(true, SelectionMode.Multiple, true)]
		public async Task LegacyGroupFooterPreservesSelectionAndHitTestingUnlessOptedIn(bool useGridLayout, SelectionMode selectionMode, bool enableInteraction)
		{
			SetupBuilder();

			var group = new[] { "Item" };
			Label realizedFooter = null;
			var collectionView = new CollectionView
			{
				WidthRequest = 300,
				HeightRequest = 300,
				IsGrouped = true,
				ItemsLayout = useGridLayout
					? new GridItemsLayout(1, ItemsLayoutOrientation.Vertical)
					: new LinearItemsLayout(ItemsLayoutOrientation.Vertical),
				ItemsSource = new[] { group },
				SelectionMode = selectionMode,
				ItemTemplate = new Controls.DataTemplate(() => new Label { Text = "Item" }),
				GroupFooterTemplate = new Controls.DataTemplate(() => realizedFooter = new Label { Text = "Group footer" })
			};

			AppContext.TryGetSwitch(InteractiveGroupFooterSwitch, out var previousValue);
			if (enableInteraction)
				AppContext.SetSwitch(InteractiveGroupFooterSwitch, true);
			try
			{
				await CreateHandlerAndAddToWindow<CollectionViewHandler>(collectionView, async handler =>
				{
					var list = handler.PlatformView;

					await AssertEventually(() => realizedFooter?.IsLoaded == true && list.Items.Count == 2 &&
						list.ContainerFromIndex(0) is UIElement && list.ContainerFromIndex(1) is UIElement);

					var footer = Assert.Single(list.Items.OfType<GroupFooterItemTemplateContext>());
					var row = Assert.Single(list.Items.OfType<ItemTemplateContext>().Where(item => !ReferenceEquals(item, footer)));

					Assert.Same(group, realizedFooter.BindingContext);
					Assert.Equal(enableInteraction, ((UIElement)list.ContainerFromItem(footer)).IsHitTestVisible);
					Assert.True(((UIElement)list.ContainerFromItem(row)).IsHitTestVisible);

					if (selectionMode == SelectionMode.Single)
					{
						collectionView.SelectedItem = group;
						Assert.Same(group, collectionView.SelectedItem);
						Assert.Same(enableInteraction ? null : footer, list.SelectedItem);
					}
					else
					{
						collectionView.SelectedItems.Add(group);
						Assert.Same(group, Assert.Single(collectionView.SelectedItems));
						if (enableInteraction)
							Assert.Empty(list.SelectedItems);
						else
							Assert.Same(footer, Assert.Single(list.SelectedItems));
					}

					Assert.Equal(!enableInteraction, realizedFooter.IsItemSelected);

					if (selectionMode == SelectionMode.Single)
					{
						collectionView.SelectedItem = null;
						Assert.Null(list.SelectedItem);
					}
					else
					{
						collectionView.SelectedItems.Clear();
						Assert.Empty(list.SelectedItems);
					}

					Assert.False(realizedFooter.IsItemSelected);
				});
			}
			finally
			{
				if (enableInteraction)
					AppContext.SetSwitch(InteractiveGroupFooterSwitch, previousValue);
			}
		}

		[Theory]
		[InlineData(false, SelectionMode.None)]
		[InlineData(false, SelectionMode.Single)]
		[InlineData(false, SelectionMode.Multiple)]
		[InlineData(true, SelectionMode.None)]
		[InlineData(true, SelectionMode.Single)]
		[InlineData(true, SelectionMode.Multiple)]
		public async Task LegacyGroupFooterAllowsInputWithoutChangingSelection(bool useGridLayout, SelectionMode selectionMode)
		{
			SetupBuilder();

			var animal = "Bear";
			var collectionView = new CollectionView
			{
				WidthRequest = 300,
				HeightRequest = 300,
				IsGrouped = true,
				ItemsLayout = useGridLayout
					? new GridItemsLayout(1, ItemsLayoutOrientation.Vertical)
					: new LinearItemsLayout(ItemsLayoutOrientation.Vertical),
				ItemsSource = new[] { new[] { animal }, new[] { animal } },
				SelectionMode = selectionMode,
				ItemTemplate = new Controls.DataTemplate(() => new Label { Text = "Animal" }),
				GroupFooterTemplate = new Controls.DataTemplate(() => new Button { Text = "Footer button" })
			};

			AppContext.TryGetSwitch(InteractiveGroupFooterSwitch, out var previousValue);
			AppContext.SetSwitch(InteractiveGroupFooterSwitch, true);
			try
			{
				await RunInteractiveFooterTest();
			}
			finally
			{
				AppContext.SetSwitch(InteractiveGroupFooterSwitch, previousValue);
			}

			Task RunInteractiveFooterTest() => CreateHandlerAndAddToWindow<CollectionViewHandler>(collectionView, async handler =>
			{
				var list = handler.PlatformView;
				GroupFooterItemTemplateContext footer = null;
				UIElement footerContainer = null;

				await AssertEventually(() =>
				{
					footer = list.Items.OfType<GroupFooterItemTemplateContext>().LastOrDefault();
					footerContainer = footer is null ? null : list.ContainerFromItem(footer) as UIElement;
					return footerContainer is not null;
				});

				Assert.True(footerContainer.IsHitTestVisible);
				if (selectionMode == SelectionMode.None)
					return;

				var rows = list.Items.OfType<ItemTemplateContext>().Where(item => item is not GroupFooterItemTemplateContext).ToArray();
				Assert.Equal(2, rows.Length);
				var row = rows[1];
				if (selectionMode == SelectionMode.Single)
				{
					list.SelectedItem = row;
					Assert.Same(row, list.SelectedItem);
				}
				else
					list.SelectedItems.Add(row);

				int selectionChanges = 0;
				collectionView.SelectionChanged += (_, _) => selectionChanges++;

				if (selectionMode == SelectionMode.Single)
				{
					Assert.Equal(animal, collectionView.SelectedItem);
					list.SelectedItem = footer;
					Assert.Same(row, list.SelectedItem);
					Assert.Equal(animal, collectionView.SelectedItem);
				}
				else
				{
					Assert.Contains(animal, collectionView.SelectedItems);
					list.SelectedItems.Add(footer);
					Assert.DoesNotContain(footer, list.SelectedItems);
					Assert.Single(collectionView.SelectedItems);
					Assert.Contains(animal, collectionView.SelectedItems);
				}

				Assert.Equal(0, selectionChanges);
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task GroupHeadersAndFootersRenderWithoutSelector(bool useGridLayout)
		{
			SetupBuilder();

			var collectionView = new CollectionView
			{
				IsGrouped = true,
				ItemsSource = new[] { new[] { "First item" }, new[] { "Second item" } },
				ItemsLayout = useGridLayout
					? new GridItemsLayout(2, ItemsLayoutOrientation.Vertical)
					: new LinearItemsLayout(ItemsLayoutOrientation.Vertical),
				ItemTemplate = new Controls.DataTemplate(() =>
				{
					var label = new Label();
					label.SetBinding(Label.TextProperty, ".");
					return label;
				}),
				GroupHeaderTemplate = new Controls.DataTemplate(() => new Label { Text = "Group header" }),
				GroupFooterTemplate = new Controls.DataTemplate(() => new Label { Text = "Group footer" })
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler>(collectionView, async handler =>
			{
				var control = handler.PlatformView;

				bool HasText(string text) => control.GetChildren<UI.Xaml.Controls.TextBlock>().Any(label => label.Text == text);

				await AssertEventually(() => HasText("Group header") && HasText("Group footer") &&
					HasText("First item") && HasText("Second item"));

				collectionView.ItemTemplate = new Controls.DataTemplate(() => new Label { Text = "Updated item" });
				collectionView.GroupHeaderTemplate = new Controls.DataTemplate(() => new Label { Text = "Updated header" });
				collectionView.GroupFooterTemplate = new Controls.DataTemplate(() => new Label { Text = "Updated footer" });

				await AssertEventually(() => HasText("Updated header") && HasText("Updated footer") && HasText("Updated item"));
				Assert.Null(control.GroupStyleSelector);
				Assert.Single(control.GroupStyle);

				collectionView.ItemsSource = null;
				collectionView.IsGrouped = false;
				collectionView.ItemTemplate = new Controls.DataTemplate(() => new Label { Text = "Ungrouped item" });
				collectionView.ItemsSource = new[] { "Ungrouped item" };
				await AssertEventually(() => HasText("Ungrouped item") && !HasText("Updated header"));

				collectionView.ItemsSource = null;
				collectionView.IsGrouped = true;
				collectionView.ItemTemplate = new Controls.DataTemplate(() => new Label { Text = "Regrouped item" });
				collectionView.ItemsSource = new[] { new[] { "Regrouped item" } };
				await AssertEventually(() => HasText("Updated header") && HasText("Updated footer") && HasText("Regrouped item"));
			});
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(false, true)]
		[InlineData(true, false)]
		[InlineData(true, true)]
		public async Task EmptyViewDisplayedWhenItemsSourceIsNull(bool useTemplate, bool initiallyNull)
		{
			SetupBuilder();

			var items = new ObservableCollection<string> { "Item 1" };
			var collectionView = new CollectionView
			{
				ItemsSource = initiallyNull ? null : items,
				HeightRequest = 200,
				WidthRequest = 200
			};

			if (useTemplate)
			{
				collectionView.EmptyViewTemplate = new Controls.DataTemplate(() => new Label { Text = "No items" });
			}
			else
			{
				collectionView.EmptyView = new Label { Text = "No items" };
			}

			await CreateHandlerAndAddToWindow<CollectionViewHandler>(collectionView, async handler =>
			{
				var emptyView = Assert.IsAssignableFrom<IEmptyView>(handler.PlatformView);

				if (!initiallyNull)
				{
					Assert.Equal(UI.Xaml.Visibility.Collapsed, emptyView.EmptyViewVisibility);
					collectionView.ItemsSource = null;
				}

				Assert.Null(handler.PlatformView.ItemsSource);
				Assert.Equal(UI.Xaml.Visibility.Visible, emptyView.EmptyViewVisibility);

				await AssertEventually(() => handler.PlatformView
					.GetChildren<UI.Xaml.Controls.TextBlock>()
					.Any(textBlock => textBlock.Text == "No items" && textBlock.ActualHeight > 0));

				collectionView.ItemsSource = items;
				Assert.Equal(UI.Xaml.Visibility.Collapsed, emptyView.EmptyViewVisibility);
				Assert.Single(handler.PlatformView.Items);

				collectionView.ItemsSource = null;
				Assert.Null(handler.PlatformView.ItemsSource);
				Assert.Equal(UI.Xaml.Visibility.Visible, emptyView.EmptyViewVisibility);

				collectionView.ItemsSource = items;
				items.Clear();
				Assert.Equal(UI.Xaml.Visibility.Visible, emptyView.EmptyViewVisibility);

				items.Add("Item 2");
				Assert.Equal(UI.Xaml.Visibility.Collapsed, emptyView.EmptyViewVisibility);
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task CollectionView2ItemsSourceCanBeClearedAndRestored(bool useItemTemplate)
		{
			SetupBuilderCollectionView2();

			var items = new List<string> { "Item 1", "Item 2", "Item 3" };
			var collectionView = new CollectionView
			{
				ItemsSource = items,
				EmptyView = new Label { Text = "No items" },
				HeightRequest = 300,
				WidthRequest = 300
			};

			if (useItemTemplate)
			{
				collectionView.ItemTemplate = new Controls.DataTemplate(() =>
				{
					var label = new Label();
					label.SetBinding(Label.TextProperty, ".");
					return label;
				});
			}

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
			{
				for (int i = 0; i < 2; i++)
				{
					handler.PlatformView.UpdateLayout();
					Assert.Equal(items.Count,
						Assert.IsAssignableFrom<System.Collections.IEnumerable>(handler.PlatformView.ItemsSource)
							.Cast<object>().Count());
					var platformItemTemplate = handler.PlatformView.ItemTemplate;
					Assert.NotNull(platformItemTemplate);

					collectionView.ItemsSource = null;
					handler.PlatformView.UpdateLayout();
					Assert.Null(handler.PlatformView.ItemsSource);
					Assert.Contains((View)collectionView.EmptyView, collectionView.LogicalChildrenInternal);
					if (!useItemTemplate)
					{
						Assert.Same(platformItemTemplate, handler.PlatformView.ItemTemplate);
					}
					await Task.Yield();

					items = new List<string>(items);
					collectionView.ItemsSource = items;
					handler.PlatformView.UpdateLayout();
					Assert.DoesNotContain((View)collectionView.EmptyView, collectionView.LogicalChildrenInternal);
					if (!useItemTemplate)
					{
						Assert.Same(platformItemTemplate, handler.PlatformView.ItemTemplate);
					}
				}

				Assert.Equal(items.Count,
					Assert.IsAssignableFrom<System.Collections.IEnumerable>(handler.PlatformView.ItemsSource)
						.Cast<object>().Count());
			});
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(true, true)]
		public async Task CollectionView2CanClearAndRestoreItemTemplate(bool initiallyHasItems, bool clearTemplateFirst)
		{
			SetupBuilderCollectionView2();

			var items = new ObservableCollection<string> { "Original item" };
			var itemTemplate = new Controls.DataTemplate(() => new Label { Text = "Templated item" });
			var collectionView = new CollectionView
			{
				ItemsSource = initiallyHasItems ? items : null,
				ItemTemplate = itemTemplate,
				EmptyView = new Label { Text = "No items" },
				HeightRequest = 300,
				WidthRequest = 300
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
			{
				await AssertEventually(() => handler.PlatformView.IsLoaded);
				if (initiallyHasItems)
				{
					await AssertEventually(() => CollectionView2HasRealizedText(handler, "Templated item"));
				}

				if (clearTemplateFirst)
				{
					collectionView.ItemTemplate = null;
					await AssertEventually(() => CollectionView2HasRealizedText(handler, "Original item"));
				}

				collectionView.ItemsSource = null;
				if (!clearTemplateFirst)
				{
					collectionView.ItemTemplate = null;
				}

				Assert.Null(collectionView.ItemTemplate);
				Assert.Null(collectionView.ItemsSource);
				Assert.Null(handler.PlatformView.ItemsSource);
				var emptyView = Assert.IsAssignableFrom<IEmptyView>(handler.PlatformView);
				Assert.Equal(UI.Xaml.Visibility.Visible, emptyView.EmptyViewVisibility);

				var restoredItems = new ObservableCollection<string>();
				collectionView.ItemsSource = restoredItems;
				Assert.Equal(UI.Xaml.Visibility.Visible, emptyView.EmptyViewVisibility);
				collectionView.ItemTemplate = itemTemplate;
				collectionView.ItemTemplate = null;
				restoredItems.Add("Restored item");
				await AssertEventually(() => CollectionView2HasRealizedText(handler, "Restored item"));
				Assert.Equal(UI.Xaml.Visibility.Collapsed, emptyView.EmptyViewVisibility);

				collectionView.ItemTemplate = itemTemplate;
				await AssertEventually(() => CollectionView2HasRealizedText(handler, "Templated item"));
				collectionView.ItemTemplate = null;
				await AssertEventually(() => CollectionView2HasRealizedText(handler, "Restored item"));
			});
		}

		[Fact]
		public async Task CollectionView2ClearingTemplateRestoresNativeTemplate()
		{
			SetupBuilderCollectionView2();

			var collectionView = new CollectionView
			{
				ItemsSource = new[] { "Original item" },
				HeightRequest = 300,
				WidthRequest = 300
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
			{
				await AssertEventually(() => CollectionView2HasRealizedText(handler, "Original item"));
				var nativeTemplate = Assert.IsType<UI.Xaml.DataTemplate>(handler.PlatformView.ItemTemplate);

				for (int i = 0; i < 2; i++)
				{
					collectionView.ItemTemplate = new Controls.DataTemplate(() => new Label { Text = "Templated item" });
					await AssertEventually(() => CollectionView2HasRealizedText(handler, "Templated item"));
					collectionView.ItemTemplate = null;
					Assert.Same(nativeTemplate, handler.PlatformView.ItemTemplate);
					await AssertEventually(() => CollectionView2HasRealizedText(handler, "Original item"));
				}
			});
		}

		[Fact]
		public async Task CollectionView2ClearingTemplateBeforeRepeaterCreationPreservesNativeItems()
		{
			SetupBuilderCollectionView2();

			var collectionView = new CollectionView
			{
				ItemTemplate = new Controls.DataTemplate(() => new Label { Text = "Templated item" }),
				HeightRequest = 300,
				WidthRequest = 300
			};

			await InvokeOnMainThreadAsync(async () =>
			{
				var child = new UI.Xaml.Controls.Button { Content = "Native child" };
				var nativeItem = new UI.Xaml.Controls.ItemContainer { Child = child };
				var handler = new CollectionViewHandler2();
				handler.SetMauiContext(MauiContext);

				try
				{
					// CreateHandler arranges the native view, which can apply its control template.
					handler.SetVirtualView(collectionView);
					var platformView = (MauiItemsView)handler.PlatformView;
					Assert.Null(platformView.ItemsRepeaterControl);
					Assert.IsType<ItemFactory>(platformView.ItemTemplate);
					collectionView.ItemTemplate = null;
					collectionView.ItemsSource = new[] { nativeItem };
					Assert.Null(platformView.ItemTemplate);

					await platformView.AttachAndRun(async () =>
					{
						await AssertEventually(() =>
							ReferenceEquals(nativeItem, platformView.GetChildren<UI.Xaml.Controls.ItemsRepeater>()
								.FirstOrDefault()?.TryGetElement(0)));
						Assert.Same(child, nativeItem.Child);
					}, MauiContext);
				}
				finally
				{
					((IElementHandler)handler).DisconnectHandler();
				}
			});
		}

		[Fact]
		public async Task CollectionView2ClearingTemplateWithNoSourcePreservesNativeItemsAddedLater()
		{
			SetupBuilderCollectionView2();

			var collectionView = new CollectionView
			{
				ItemTemplate = new Controls.DataTemplate(() => new Label { Text = "Templated item" }),
				HeightRequest = 300,
				WidthRequest = 300
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
			{
				var child = new UI.Xaml.Controls.Button { Content = "Native child" };
				var nativeItem = new UI.Xaml.Controls.ItemContainer { Child = child };
				await AssertEventually(() => handler.PlatformView.IsLoaded);
				collectionView.ItemTemplate = null;
				collectionView.ItemsSource = new[] { nativeItem };

				await AssertEventually(() =>
					ReferenceEquals(nativeItem, handler.PlatformView
						.GetChildren<UI.Xaml.Controls.ItemsRepeater>().FirstOrDefault()?.TryGetElement(0)));
				Assert.Same(child, nativeItem.Child);

				collectionView.ItemsSource = new[] { "Data item" };
				await AssertEventually(() =>
					handler.PlatformView.GetChildren<UI.Xaml.Controls.ItemsRepeater>()
						.FirstOrDefault()?.TryGetElement(0) is UI.Xaml.Controls.ItemContainer
					{
						Child: UI.Xaml.Controls.TextBlock { Text: "Data item" }
					});

				collectionView.ItemsSource = new[] { nativeItem };
				await AssertEventually(() =>
					ReferenceEquals(nativeItem, handler.PlatformView
						.GetChildren<UI.Xaml.Controls.ItemsRepeater>().FirstOrDefault()?.TryGetElement(0)));
			});
		}

		static bool CollectionView2HasRealizedText(CollectionViewHandler2 handler, string text)
		{
			var repeater = handler.PlatformView.GetChildren<UI.Xaml.Controls.ItemsRepeater>().FirstOrDefault();
			return repeater?.TryGetElement(0) is UI.Xaml.Controls.ItemContainer item &&
				item.GetChildren<UI.Xaml.Controls.TextBlock>()
					.Any(textBlock => textBlock is not null && textBlock.Text == text && textBlock.ActualHeight > 0);
		}

		[Fact(DisplayName = "CollectionView Header Keeps Its BindingContext")]
		public async Task CollectionViewHeaderKeepsItsBindingContext()
		{
			SetupBuilder();

			var context = new object();
			var header = new Label();
			var footer = new Label();
			var lostContext = 0;
			header.BindingContextChanged += (_, _) => { if (header.BindingContext is null) lostContext++; };
			footer.BindingContextChanged += (_, _) => { if (footer.BindingContext is null) lostContext++; };

			var collectionView = new CollectionView
			{
				BindingContext = context,
				Header = header,
				Footer = footer,
				ItemsSource = new ObservableCollection<string> { "Item 1" },
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler>(collectionView, handler =>
			{
				Assert.Same(context, header.BindingContext);
				Assert.Same(context, footer.BindingContext);
				Assert.Equal(0, lostContext);
				return Task.CompletedTask;
			});
		}

		[Theory]
		[InlineData(false, false, false)]
		[InlineData(false, true, true)]
		[InlineData(true, false, true)]
		[InlineData(true, true, false)]
		public async Task CollectionViewEmptyViewIsArrangedBetweenHeaderAndFooter(bool grid, bool horizontal, bool templates)
		{
			SetupBuilder();

			var header = new Label { Text = "Header", HeightRequest = 50, WidthRequest = 50 };
			var footer = new Label { Text = "Footer", HeightRequest = 50, WidthRequest = 50 };
			var emptyView = new Label { Text = "Empty" };
			var orientation = horizontal ? ItemsLayoutOrientation.Horizontal : ItemsLayoutOrientation.Vertical;

			var collectionView = new CollectionView
			{
				HeightRequest = 400,
				WidthRequest = 300,
				Header = header,
				Footer = footer,
				EmptyView = emptyView,
				ItemsSource = null,
				ItemsLayout = grid ? new GridItemsLayout(2, orientation) : new LinearItemsLayout(orientation),
			};

			if (templates)
			{
				collectionView.Header = new object();
				collectionView.HeaderTemplate = new Controls.DataTemplate(() =>
					header = new Label { Text = "Header", HeightRequest = 50, WidthRequest = 50 });
				collectionView.Footer = new object();
				collectionView.FooterTemplate = new Controls.DataTemplate(() =>
					footer = new Label { Text = "Footer", HeightRequest = 50, WidthRequest = 50 });
			}

			await CreateHandlerAndAddToWindow<CollectionViewHandler>(collectionView, async handler =>
			{
				var listView = handler.PlatformView;
				await AssertEventually(() => listView.IsLoaded && emptyView.Handler?.PlatformView is FrameworkElement { ActualHeight: > 0 });

				Rect Bounds(View view)
				{
					var element = (FrameworkElement)view.Handler.PlatformView;
					var bounds = element.TransformToVisual(listView).TransformBounds(
						new global::Windows.Foundation.Rect(0, 0, element.ActualWidth, element.ActualHeight));
					return new Rect(bounds.X, bounds.Y, bounds.Width, bounds.Height);
				}

				void AssertEmptyViewBounds()
				{
					listView.UpdateLayout();
					var headerBounds = Bounds(header);
					var emptyBounds = Bounds(emptyView);
					var footerBounds = Bounds(footer);

					Assert.True(emptyBounds.Width > 0 && emptyBounds.Height > 0, $"EmptyView is not visible: {emptyBounds}");
					Assert.True(horizontal ? emptyBounds.Left >= headerBounds.Right - 1 : emptyBounds.Top >= headerBounds.Bottom - 1,
						$"EmptyView {emptyBounds} overlaps header {headerBounds}");
					Assert.True(horizontal ? emptyBounds.Right <= footerBounds.Left + 1 : emptyBounds.Bottom <= footerBounds.Top + 1,
						$"EmptyView {emptyBounds} overlaps footer {footerBounds}");
				}

				AssertEmptyViewBounds();
			});
		}

		[Fact(DisplayName = "CollectionView Renders KeyValuePair Items With Composite Values")]
		public async Task CollectionViewRendersKeyValuePairItemsWithCompositeValues()
		{
			SetupBuilder();

			var items = new List<KeyValuePair<string, KeyValuePairItemModel>>
			{
				new("first", new KeyValuePairItemModel { Name = "First Model" }),
				new("second", new KeyValuePairItemModel { Name = "Second Model" }),
			};

			var collectionView = new CollectionView
			{
				ItemTemplate = new Controls.DataTemplate(() =>
				{
					var label = new Label();
					label.SetBinding(Label.TextProperty, new Binding("Value.Name"));
					return label;
				}),
				ItemsSource = items,
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler>(collectionView, async handler =>
			{
				bool itemsRendered()
				{
					var texts = handler.PlatformView.GetChildren<UI.Xaml.Controls.TextBlock>()
						.Select(textBlock => textBlock.Text)
						.ToList();

					return texts.Contains("First Model") && texts.Contains("Second Model");
				}

				await AssertEventually(itemsRendered, timeout: 5000);

				var boundItems = handler.PlatformView.GetChildren<ItemContentControl>()
					.Select(control => control.GetVisualElement()?.BindingContext)
					.ToList();

				Assert.Contains(items[0], boundItems);
				Assert.Contains(items[1], boundItems);
			});
		}

		class KeyValuePairItemModel
		{
			public string Name { get; set; } = string.Empty;
		}

		[Fact(DisplayName = "CollectionView Disconnects Correctly")]
		public async Task CollectionViewHandlerDisconnects()
		{
			SetupBuilder();

			ObservableCollection<string> data = new ObservableCollection<string>()
			{
				"Item 1",
				"Item 2",
				"Item 3"
			};

			var collectionView = new CollectionView()
			{
				ItemTemplate = new Controls.DataTemplate(() =>
				{
					return new VerticalStackLayout()
					{
						new Label()
					};
				}),
				SelectionMode = SelectionMode.Single,
				ItemsSource = data
			};

			var layout = new VerticalStackLayout()
			{
				collectionView
			};

			await CreateHandlerAndAddToWindow<LayoutHandler>(layout, (handler) =>
			{
				// Validate that no exceptions are thrown
				var collectionViewHandler = (IElementHandler)collectionView.Handler;
				collectionViewHandler.DisconnectHandler();

				((IElementHandler)handler).DisconnectHandler();

				return Task.CompletedTask;
			});
		}

		[Fact(DisplayName = "CollectionView Disconnects Correctly with MultiSelection")]
		public async Task CollectionViewHandlerDisconnectsWithMultiSelect()
		{
			SetupBuilder();

			ObservableCollection<string> data = new ObservableCollection<string>()
			{
				"Item 1",
				"Item 2",
				"Item 3"
			};

			var collectionView = new CollectionView()
			{
				ItemTemplate = new Controls.DataTemplate(() =>
				{
					return new VerticalStackLayout()
					{
						new Label()
					};
				}),
				SelectionMode = SelectionMode.Multiple,
				ItemsSource = data
			};

			var layout = new VerticalStackLayout()
			{
				collectionView
			};

			await CreateHandlerAndAddToWindow<LayoutHandler>(layout, (handler) =>
			{
				collectionView.SelectedItems.Add(data[0]);
				collectionView.SelectedItems.Add(data[2]);

				// Validate that no exceptions are thrown
				var collectionViewHandler = (IElementHandler)collectionView.Handler;
				collectionViewHandler.DisconnectHandler();

				((IElementHandler)handler).DisconnectHandler();

				return Task.CompletedTask;
			});
		}

		[Fact]
		public async Task ValidateItemContainerDefaultHeight()
		{
			SetupBuilder();
			ObservableCollection<string> data = new ObservableCollection<string>()
			{
				"Item 1",
				"Item 2",
				"Item 3"
			};

			var collectionView = new CollectionView()
			{
				ItemTemplate = new Controls.DataTemplate(() =>
				{
					return new VerticalStackLayout()
					{
						new Label()
					};
				}),
				ItemsSource = data
			};

			var layout = new VerticalStackLayout()
			{
				collectionView
			};

			await CreateHandlerAndAddToWindow<LayoutHandler>(layout, async (handler) =>
			{
				await Task.Delay(100);
				ValidateItemContainerStyle(collectionView);
			});
		}

		void ValidateItemContainerStyle(CollectionView collectionView)
		{
			var handler = (CollectionViewHandler)collectionView.Handler;
			var control = handler.PlatformView;

			var minHeight = control.ItemContainerStyle.Setters
				.OfType<WSetter>()
				.FirstOrDefault(X => X.Property == FrameworkElement.MinHeightProperty).Value;

			Assert.Equal(0d, minHeight);
		}

		[Theory]
		[InlineData(ItemsLayoutOrientation.Vertical, 0)]
		[InlineData(ItemsLayoutOrientation.Vertical, 7.5)]
		[InlineData(ItemsLayoutOrientation.Vertical, 30)]
		[InlineData(ItemsLayoutOrientation.Horizontal, 0)]
		[InlineData(ItemsLayoutOrientation.Horizontal, 7.5)]
		[InlineData(ItemsLayoutOrientation.Horizontal, 30)]
		public async Task LinearItemSpacingMatchesRenderedGap(ItemsLayoutOrientation orientation, double spacing)
		{
			SetupBuilder();

			var itemsLayout = new LinearItemsLayout(orientation) { ItemSpacing = spacing };
			var labels = new List<Label>();
			var collectionView = new CollectionView
			{
				WidthRequest = 400,
				HeightRequest = 400,
				ItemsLayout = itemsLayout,
				ItemsSource = new[] { "First", "Second" },
				ItemTemplate = new Controls.DataTemplate(() =>
				{
					var label = new Label { WidthRequest = 80, HeightRequest = 40, BackgroundColor = Colors.Blue };
					label.SetBinding(Label.TextProperty, ".");
					labels.Add(label);
					return label;
				})
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler>(collectionView, async handler =>
			{
				async Task AssertGap(double expected)
				{
					double gap = double.NaN;
					FrameworkElement first = null;
					var matched = await Wait(() =>
					{
						first = FindRealizedSpacingItem(labels, "First", handler.PlatformView);
						var second = FindRealizedSpacingItem(labels, "Second", handler.PlatformView);
						if (first is null || second is null)
							return false;

						var firstPosition = first.TransformToVisual(handler.PlatformView).TransformPoint(default);
						var secondPosition = second.TransformToVisual(handler.PlatformView).TransformPoint(default);
						gap = orientation == ItemsLayoutOrientation.Vertical
							? secondPosition.Y - firstPosition.Y - first.ActualHeight
							: secondPosition.X - firstPosition.X - first.ActualWidth;

						return first.ActualWidth > 0 && first.ActualHeight > 0 && Math.Abs(gap - expected) <= 1;
					});
					Assert.True(matched, $"Expected {expected} DIP gap, got {gap}; first item {first?.ActualWidth}x{first?.ActualHeight}.");
					Assert.Equal(80, first.ActualWidth, 1d);
					Assert.Equal(40, first.ActualHeight, 1d);
				}

				await AssertGap(spacing);
				foreach (var updatedSpacing in new[] { 10d, 0d, 30d })
				{
					itemsLayout.ItemSpacing = updatedSpacing;
					await AssertGap(updatedSpacing);
				}
			});
		}

		[Theory]
		[InlineData(ItemsLayoutOrientation.Vertical)]
		[InlineData(ItemsLayoutOrientation.Horizontal)]
		public async Task GridItemSpacingMatchesRenderedGap(ItemsLayoutOrientation orientation)
		{
			SetupBuilder();

			var labels = new List<Label>();
			var itemsLayout = new GridItemsLayout(2, orientation)
			{
				HorizontalItemSpacing = 30,
				VerticalItemSpacing = 10
			};
			var collectionView = new CollectionView
			{
				WidthRequest = 400,
				HeightRequest = 400,
				ItemsLayout = itemsLayout,
				ItemsSource = new[] { "First", "Second", "Third", "Fourth" },
				ItemTemplate = new Controls.DataTemplate(() =>
				{
					var label = new Label
					{
						BackgroundColor = Colors.Blue,
						WidthRequest = orientation == ItemsLayoutOrientation.Horizontal ? 80 : -1,
						HeightRequest = orientation == ItemsLayoutOrientation.Vertical ? 80 : -1
					};
					label.SetBinding(Label.TextProperty, ".");
					labels.Add(label);
					return label;
				})
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler>(collectionView, async handler =>
			{
				async Task AssertSpacing(double horizontal, double vertical)
				{
					var margin = (UI.Xaml.Thickness)handler.PlatformView.ItemContainerStyle.Setters
						.OfType<WSetter>().Single(setter => setter.Property == FrameworkElement.MarginProperty).Value;
					Assert.Equal(horizontal / 2, margin.Left);
					Assert.Equal(horizontal / 2, margin.Right);
					Assert.Equal(vertical / 2, margin.Top);
					Assert.Equal(vertical / 2, margin.Bottom);
					double horizontalGap = double.NaN;
					double verticalGap = double.NaN;
					FrameworkElement first = null;
					var matched = await Wait(() =>
					{
						first = FindRealizedSpacingItem(labels, "First", handler.PlatformView);
						var second = FindRealizedSpacingItem(labels, "Second", handler.PlatformView);
						var third = FindRealizedSpacingItem(labels, "Third", handler.PlatformView);
						if (first is null || second is null || third is null)
							return false;

						var horizontalNeighbor = orientation == ItemsLayoutOrientation.Vertical ? second : third;
						var verticalNeighbor = orientation == ItemsLayoutOrientation.Vertical ? third : second;
						var origin = first.TransformToVisual(handler.PlatformView).TransformPoint(default);
						var right = horizontalNeighbor.TransformToVisual(handler.PlatformView).TransformPoint(default);
						var below = verticalNeighbor.TransformToVisual(handler.PlatformView).TransformPoint(default);
						horizontalGap = right.X - origin.X - first.ActualWidth;
						verticalGap = below.Y - origin.Y - first.ActualHeight;
						return first.ActualWidth > 0 && first.ActualHeight > 0 &&
							Math.Abs(horizontalGap - horizontal) <= 1 &&
							Math.Abs(verticalGap - vertical) <= 1;
					});
					Assert.True(matched, $"Expected gaps {horizontal}/{vertical}, got {horizontalGap}/{verticalGap}; first item {first?.ActualWidth}x{first?.ActualHeight}.");
				}

				await AssertSpacing(30, 10);
				itemsLayout.HorizontalItemSpacing = 7.5;
				await AssertSpacing(7.5, 10);
				itemsLayout.VerticalItemSpacing = 3.5;
				await AssertSpacing(7.5, 3.5);
				itemsLayout.HorizontalItemSpacing = 0;
				itemsLayout.VerticalItemSpacing = 0;
				await AssertSpacing(0, 0);
			});
		}

		[Theory]
		[InlineData(ItemsLayoutOrientation.Vertical)]
		[InlineData(ItemsLayoutOrientation.Horizontal)]
		public async Task UntemplatedLinearItemSpacingIsSharedBetweenAdjacentContainers(ItemsLayoutOrientation orientation)
		{
			SetupBuilder();

			var itemsLayout = new LinearItemsLayout(orientation) { ItemSpacing = 7.5 };
			var collectionView = new CollectionView
			{
				ItemsLayout = itemsLayout,
				ItemsSource = new[] { "First", "Second" }
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler>(collectionView, handler =>
			{
				void AssertSpacing(double spacing)
				{
					var property = orientation == ItemsLayoutOrientation.Vertical
						? FrameworkElement.MarginProperty
						: UI.Xaml.Controls.Control.PaddingProperty;
					var thickness = (UI.Xaml.Thickness)handler.PlatformView.ItemContainerStyle.Setters
						.OfType<WSetter>().Single(setter => setter.Property == property).Value;
					Assert.Equal(orientation == ItemsLayoutOrientation.Horizontal ? spacing / 2 : 0, thickness.Left);
					Assert.Equal(orientation == ItemsLayoutOrientation.Horizontal ? spacing / 2 : 0, thickness.Right);
					Assert.Equal(orientation == ItemsLayoutOrientation.Vertical ? spacing / 2 : 0, thickness.Top);
					Assert.Equal(orientation == ItemsLayoutOrientation.Vertical ? spacing / 2 : 0, thickness.Bottom);
				}

				AssertSpacing(7.5);
				itemsLayout.ItemSpacing = 0;
				AssertSpacing(0);
				return Task.CompletedTask;
			});
		}

		static FrameworkElement FindRealizedSpacingItem(List<Label> labels, string text, UI.Xaml.Controls.ListViewBase collectionView)
		{
			// Changing the container style can replace the realized item templates.
			for (int i = labels.Count - 1; i >= 0; i--)
			{
				var label = labels[i];
				if (label.Text != text || !label.IsLoaded || label.Handler is null)
					continue;

				var platformView = label.ToPlatform();
				if (!platformView.IsLoaded)
					continue;

				for (DependencyObject parent = platformView; parent != null; parent = UI.Xaml.Media.VisualTreeHelper.GetParent(parent))
				{
					if (parent == collectionView)
						return platformView;
				}
			}

			return null;
		}

		[Fact]
		public async Task ValidateItemsVirtualize()
		{
			SetupBuilder();

			const int listItemCount = 1000;

			var collectionView = new CollectionView()
			{
				ItemTemplate = new Controls.DataTemplate(() =>
				{
					var template = new Grid()
					{
						ColumnDefinitions = new ColumnDefinitionCollection(
						[
							new ColumnDefinition(25),
							new ColumnDefinition(25),
							new ColumnDefinition(25),
							new ColumnDefinition(25),
							new ColumnDefinition(25),
						])
					};

					for (int i = 0; i < 5; i++)
					{
						var label = new Label();
						label.SetBinding(Label.TextProperty, new Binding("Symbol"));
						Grid.SetColumn(label, i);
						template.Add(label);
					}

					return template;
				}),
				ItemsSource = Enumerable.Range(0, listItemCount)
					.Select(x => new { Symbol = x })
					.ToList()
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler>(collectionView, async handler =>
			{
				var listView = (UI.Xaml.Controls.ListView)collectionView.Handler.PlatformView;

				int childCount = 0;
				int prevChildCount = -1;

				await Task.Delay(2000);

				bool listIsDoneGrowing()
				{
					prevChildCount = childCount;
					childCount = listView.GetChildren<UI.Xaml.Controls.TextBlock>().Count();
					return childCount == prevChildCount;
				}

				await AssertEventually(listIsDoneGrowing, timeout: 10000);

				// If this is broken we'll get way more than 1000 elements
				Assert.True(childCount < 1000);
			});
		}

		[Fact]
		public async Task ValidateCorrectHorzScroll()
		{
			SetupBuilder();
			ObservableCollection<string> data = new ObservableCollection<string>()
			{
				"Item 1",
				"Item 2",
				"Item 3"
			};

			var collectionView = new CollectionView()
			{
				ItemTemplate = new Controls.DataTemplate(() =>
				{
					return new VerticalStackLayout()
					{
						new Label()
					};
				}),
				ItemsSource = data,
				ItemsLayout = new GridItemsLayout(ItemsLayoutOrientation.Horizontal)
				{
					Span = 2,
					HorizontalItemSpacing = 4,
					VerticalItemSpacing = 4
				}
			};

			var layout = new VerticalStackLayout()
			{
				collectionView
			};
			await CreateHandlerAndAddToWindow<LayoutHandler>(layout, async (handler) =>
			{
				await Task.Delay(100);

				var cvHandler = (CollectionViewHandler)collectionView.Handler;
				var control = cvHandler.PlatformView;

				var horzScrollMode = (Microsoft.UI.Xaml.Controls.ScrollMode)control.GetValue(UI.Xaml.Controls.ScrollViewer.HorizontalScrollModeProperty);
				var vertScrollMode = (Microsoft.UI.Xaml.Controls.ScrollMode)control.GetValue(UI.Xaml.Controls.ScrollViewer.VerticalScrollModeProperty);
				Assert.True(horzScrollMode == UI.Xaml.Controls.ScrollMode.Enabled);
				Assert.True(vertScrollMode == UI.Xaml.Controls.ScrollMode.Disabled);
			});
		}

		[Fact]
		public async Task ValidateSendRemainingItemsThresholdReached()
		{
			SetupBuilder();
			ObservableCollection<string> data = new();
			for (int i = 0; i < 20; i++)
			{
				data.Add($"Item {i + 1}");
			}

			CollectionView collectionView = new();
			collectionView.ItemsSource = data;
			collectionView.HeightRequest = 200;

			var layout = new VerticalStackLayout()
			{
				collectionView
			};

			collectionView.RemainingItemsThreshold = 1;
			collectionView.RemainingItemsThresholdReached += (s, e) =>
			{
				for (int i = 20; i < 30; i++)
				{
					data.Add($"Item {i + 1}");
				}
			};

			await CreateHandlerAndAddToWindow<LayoutHandler>(layout, async (handler) =>
			{
				await Task.Delay(200);
				collectionView.ScrollTo(19, -1, position: ScrollToPosition.End, false);
				await Task.Delay(200);
				Assert.True(data.Count == 30);
			});
		}

		[Theory(DisplayName = "Grid CollectionView Scrolled reports source item indexes after containers are recycled")]
		[InlineData(ItemsLayoutOrientation.Vertical)]
		[InlineData(ItemsLayoutOrientation.Horizontal)]
		public async Task GridScrolledReportsSourceIndexesAfterRecycling(ItemsLayoutOrientation orientation)
		{
			SetupBuilder();

			const int itemCount = 1000;
			var collectionView = CreateGridThresholdCollectionView(orientation, Enumerable.Range(0, itemCount).Select(i => $"Item {i}").ToList());

			ItemsViewScrolledEventArgs lastScrolledArgs = null;
			collectionView.Scrolled += (_, args) => lastScrolledArgs = args;

			await CreateHandlerAndAddToWindow<CollectionViewHandler>(collectionView, async handler =>
			{
				Assert.IsType<UI.Xaml.Controls.ItemsWrapGrid>(handler.PlatformView.ItemsPanelRoot);

				// Only part of the source stays realized at the end of a long virtualized list,
				// so positions among realized containers differ from source indexes.
				collectionView.ScrollTo(itemCount - 1, position: ScrollToPosition.End, animate: false);
				await AssertEventually(() => lastScrolledArgs?.LastVisibleItemIndex == itemCount - 1,
					timeout: 5000,
					message: $"Expected LastVisibleItemIndex {itemCount - 1}, got {lastScrolledArgs?.LastVisibleItemIndex}");

				Assert.InRange(lastScrolledArgs.FirstVisibleItemIndex, itemCount - 40, itemCount - 1);
				Assert.InRange(lastScrolledArgs.CenterItemIndex, lastScrolledArgs.FirstVisibleItemIndex, lastScrolledArgs.LastVisibleItemIndex);

				const int middleIndex = itemCount / 2;
				collectionView.ScrollTo(middleIndex, position: ScrollToPosition.Start, animate: false);
				await AssertEventually(() => lastScrolledArgs?.FirstVisibleItemIndex == middleIndex,
					timeout: 5000,
					message: $"Expected FirstVisibleItemIndex {middleIndex}, got {lastScrolledArgs?.FirstVisibleItemIndex}");

				Assert.InRange(lastScrolledArgs.LastVisibleItemIndex, middleIndex + 1, middleIndex + 40);
				Assert.InRange(lastScrolledArgs.CenterItemIndex, lastScrolledArgs.FirstVisibleItemIndex, lastScrolledArgs.LastVisibleItemIndex);
			});
		}

		[Fact(DisplayName = "Grid CollectionView raises RemainingItemsThresholdReached for every loaded page")]
		public async Task GridRemainingItemsThresholdReachedFiresForEveryPage()
		{
			SetupBuilder();

			const int pageSize = 40;
			const int maxItems = pageSize * 5;
			var data = new ObservableCollection<string>();
			void AddPage()
			{
				int start = data.Count;
				for (int i = start; i < start + pageSize; i++)
				{
					data.Add($"Item {i}");
				}
			}
			AddPage();

			var collectionView = CreateGridThresholdCollectionView(ItemsLayoutOrientation.Vertical, data);
			collectionView.RemainingItemsThreshold = 5;

			// Scrolled can fire repeatedly at the end; load each page only once.
			int lastLoadedCount = -1;
			collectionView.RemainingItemsThresholdReached += (_, _) =>
			{
				if (data.Count == lastLoadedCount || data.Count >= maxItems)
				{
					return;
				}

				lastLoadedCount = data.Count;
				AddPage();
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler>(collectionView, async handler =>
			{
				for (int expectedCount = pageSize * 2; expectedCount <= maxItems; expectedCount += pageSize)
				{
					collectionView.ScrollTo(data.Count - 1, position: ScrollToPosition.End, animate: false);
					await AssertEventually(() => data.Count == expectedCount,
						timeout: 5000,
						message: $"Expected {expectedCount} items after reaching the end, got {data.Count}");
				}
			});
		}

		[Theory(DisplayName = "Grid scrolling reports source indexes and reaches the remaining-items threshold after recycling")]
		[InlineData(ItemsLayoutOrientation.Vertical)]
		[InlineData(ItemsLayoutOrientation.Horizontal)]
		public async Task GridScrollReportsSourceIndexesAndRaisesThresholdAfterRecycling(ItemsLayoutOrientation orientation)
		{
			SetupBuilder();

			const int itemCount = 1000;
			const int threshold = 5;
			var collectionView = CreateGridThresholdCollectionView(
				orientation,
				Enumerable.Range(0, itemCount).Select(index => $"Item {index}").ToList());
			collectionView.RemainingItemsThreshold = threshold;

			UI.Xaml.Controls.ItemsWrapGrid panel = null;
			var requestedIndex = itemCount / 2;
			int scrolledFirstVisibleItemIndex = -1;
			int scrolledLastVisibleItemIndex = -1;
			int panelFirstVisibleIndex = -1;
			int panelLastVisibleIndex = -1;
			int thresholdReachedCount = 0;

			collectionView.Scrolled += (_, args) =>
			{
				if (panel is null || panel.LastVisibleIndex < requestedIndex)
				{
					return;
				}

				scrolledFirstVisibleItemIndex = args.FirstVisibleItemIndex;
				scrolledLastVisibleItemIndex = args.LastVisibleItemIndex;
				panelFirstVisibleIndex = panel.FirstVisibleIndex;
				panelLastVisibleIndex = panel.LastVisibleIndex;
			};
			collectionView.RemainingItemsThresholdReached += (_, _) => thresholdReachedCount++;

			await CreateHandlerAndAddToWindow<CollectionViewHandler>(collectionView, async handler =>
			{
				var control = handler.PlatformView;
				panel = Assert.IsType<UI.Xaml.Controls.ItemsWrapGrid>(control.ItemsPanelRoot);
				var scrollViewer = control.GetFirstDescendant<UI.Xaml.Controls.ScrollViewer>();
				Assert.NotNull(scrollViewer);
				await AssertEventually(() => scrollViewer.ViewportWidth > 0 && scrollViewer.ViewportHeight > 0);

				collectionView.ScrollTo(requestedIndex, position: ScrollToPosition.Start, animate: false);
				await AssertEventually(
					() => panelFirstVisibleIndex >= requestedIndex / 2 && panelLastVisibleIndex >= requestedIndex,
					timeout: 5000,
					message: "The grid did not scroll to the middle of the source.");

				Assert.Equal(panelFirstVisibleIndex, scrolledFirstVisibleItemIndex);
				Assert.Equal(panelLastVisibleIndex, scrolledLastVisibleItemIndex);
				Assert.Equal(0, thresholdReachedCount);

				requestedIndex = itemCount - 1;
				scrolledFirstVisibleItemIndex = -1;
				scrolledLastVisibleItemIndex = -1;
				panelFirstVisibleIndex = -1;
				panelLastVisibleIndex = -1;

				collectionView.ScrollTo(requestedIndex, position: ScrollToPosition.End, animate: false);
				await AssertEventually(
					() => panelLastVisibleIndex == itemCount - 1 && thresholdReachedCount > 0,
					timeout: 5000,
					message: "Scrolling to the last item should reach RemainingItemsThreshold.");

				Assert.Equal(panelFirstVisibleIndex, scrolledFirstVisibleItemIndex);
				Assert.Equal(itemCount - 1, scrolledLastVisibleItemIndex);
			});
		}

		static CollectionView CreateGridThresholdCollectionView(ItemsLayoutOrientation orientation, System.Collections.IEnumerable itemsSource) =>
			new()
			{
				HeightRequest = 300,
				WidthRequest = 300,
				ItemsLayout = new GridItemsLayout(2, orientation),
				ItemsSource = itemsSource,
				ItemTemplate = new Controls.DataTemplate(() =>
				{
					var label = new Label { HeightRequest = 50, WidthRequest = 100 };
					label.SetBinding(Label.TextProperty, ".");
					return label;
				})
			};

		[Fact]
		public async Task VerifyGroupCollectionDoesntLeak()
		{
			var groupHeaderTemplate = new Controls.DataTemplate(() =>
			{
				var label = new Label();
				label.SetBinding(Label.TextProperty, new Binding("Name"));
				return label;
			});
			var footerTemplate = new Controls.DataTemplate(() =>
			{
				var label = new Label();
				label.SetBinding(Label.TextProperty, new Binding("Count"));
				return label;
			});
			var itemTemplate = new Controls.DataTemplate(() =>
			{
				var label = new Label();
				label.SetBinding(Label.TextProperty, new Binding("Name"));
				return label;
			});

			WeakReference reference;
			var itemSource = new ObservableCollection<string>() { "Hello", "World" };
			{
				var collection = new GroupedItemTemplateCollection(itemSource,
					itemTemplate, groupHeaderTemplate, footerTemplate, null);

				reference = new WeakReference(collection);
				collection.Dispose();
			}

			await Task.Yield();
			GC.Collect();
			GC.WaitForPendingFinalizers();

			Assert.False(reference.IsAlive, "Subscriber should not be alive!");
		}

		[Fact]
		public async Task CollectionViewContentHeightChanged()
		{
			// Tests that when a control's HeightRequest is changed, the control is rendered using the new value https://github.com/dotnet/maui/issues/18078

			SetupBuilder();

			var collectionView = new CollectionView
			{
				ItemTemplate = new Controls.DataTemplate(() =>
				{
					var label = new Label { WidthRequest = 450 };
					label.SetBinding(Label.TextProperty, new Binding("."));
					return label;
				}),
				ItemsSource = new ObservableCollection<string>()
				{
					"Item 1",
				}
			};

			var layout = new Grid
			{
				collectionView
			};

			var frame = collectionView.Frame;

			await CreateHandlerAndAddToWindow<LayoutHandler>(layout, async handler =>
			{
				await WaitForUIUpdate(frame, collectionView);
				frame = collectionView.Frame;

				var labels = collectionView.LogicalChildrenInternal;
				var originalHeight = ((Label)labels[0]).Height;
				var expectedHeight = originalHeight + 10;

				((Label)labels[0]).HeightRequest = expectedHeight;

				await WaitForUIUpdate(frame, collectionView);

				var finalHeight = ((Label)labels[0]).Height;

				// The first label's height should be smaller than the second one since the text won't wrap
				Assert.Equal(expectedHeight, finalHeight);
			});
		}

		Rect GetCollectionViewCellBounds(IView cellContent)
		{
			if (!cellContent.ToPlatform().IsLoaded())
			{
				throw new System.Exception("The cell is not in the visual tree");
			}

			return cellContent.ToPlatform().GetParentOfType<ItemContentControl>().GetBoundingBox();
		}

		[Fact(DisplayName = "CollectionView2 restores focus to CollectionView")]
		public async Task CollectionView2RestoresFocusToCollectionView()
		{
			SetupBuilderCollectionView2();

			var data = new ObservableCollection<string>
			{
			"Item 1", "Item 2", "Item 3", "Item 4", "Item 5"
			};

			var collectionView = new CollectionView
			{
				ItemTemplate = new Controls.DataTemplate(() => new Label()),
				SelectionMode = SelectionMode.None,
				ItemsSource = data
			};

			var button = new Button { Text = "After" };
			var layout = new VerticalStackLayout { collectionView, button };

			await CreateHandlerAndAddToWindow<LayoutHandler>(layout, async handler =>
			{
				var mauiItemsView = (MauiItemsView)collectionView.Handler.PlatformView;

				await AssertEventually(
					() => mauiItemsView.IsTabStop,
					timeout: 5000);

				mauiItemsView.Focus(FocusState.Keyboard);
				await Task.Delay(100);

				button.ToPlatform().Focus(FocusState.Keyboard);
				await Task.Delay(100);

				mauiItemsView.Focus(FocusState.Keyboard);

				await AssertEventually(() =>
				{
					var focused =
						UI.Xaml.Input.FocusManager.GetFocusedElement(mauiItemsView.XamlRoot);

					return object.ReferenceEquals(focused, mauiItemsView);
				},
				timeout: 3000,
				message: "Focus was not restored to CollectionView");

				var finalFocused =
					UI.Xaml.Input.FocusManager.GetFocusedElement(mauiItemsView.XamlRoot);

				Assert.Same(mauiItemsView, finalFocused);
			});
		}

		[Fact(DisplayName = "CollectionView2 receives focus on first keyboard entry")]
		public async Task CollectionView2ReceivesFocusOnFirstKeyboardEntry()
		{
			SetupBuilderCollectionView2();

			var data = new ObservableCollection<string>
			{
			"Item 1", "Item 2", "Item 3", "Item 4", "Item 5"
			};

			var collectionView = new CollectionView
			{
				ItemTemplate = new Controls.DataTemplate(() => new Label()),
				SelectionMode = SelectionMode.Single,
				ItemsSource = data,
				SelectedItem = data[3]
			};

			var button = new Button { Text = "Before" };
			var layout = new VerticalStackLayout { button, collectionView };

			await CreateHandlerAndAddToWindow<LayoutHandler>(layout, async handler =>
			{
				var mauiItemsView = (MauiItemsView)collectionView.Handler.PlatformView;

				await AssertEventually(
					() => mauiItemsView.IsTabStop,
					timeout: 5000);

				button.ToPlatform().Focus(FocusState.Keyboard);
				await Task.Delay(100);

				mauiItemsView.Focus(FocusState.Keyboard);

				await AssertEventually(() =>
				{
					var focused =
						UI.Xaml.Input.FocusManager.GetFocusedElement(mauiItemsView.XamlRoot);

					return object.ReferenceEquals(focused, mauiItemsView);
				},
				timeout: 3000,
				message: "CollectionView did not receive keyboard focus");

				var finalFocused =
					UI.Xaml.Input.FocusManager.GetFocusedElement(mauiItemsView.XamlRoot);

				Assert.Same(mauiItemsView, finalFocused);
			});
		}

		[Theory(DisplayName = "CollectionView2 does not take focus back when its items change right after focus leaves")]
		[InlineData("ClearSource")]
		[InlineData("ReplaceSource")]
		[InlineData("ReplaceTemplate")]
		[InlineData("Reset")]
		public async Task CollectionView2DoesNotTakeFocusBackWhenItemsChange(string change)
		{
			SetupBuilderCollectionView2();

			var data = new ResettableCollection { "Item 1", "Item 2", "Item 3" };

			var collectionView = new CollectionView
			{
				ItemTemplate = new Controls.DataTemplate(() => new Label()),
				SelectionMode = SelectionMode.Single,
				ItemsSource = data
			};

			var button = new Button { Text = "Before" };
			var layout = new VerticalStackLayout { button, collectionView };

			await CreateHandlerAndAddToWindow<LayoutHandler>(layout, async handler =>
			{
				var mauiItemsView = (MauiItemsView)collectionView.Handler.PlatformView;
				var platformButton = button.ToPlatform();

				await AssertEventually(
					() => mauiItemsView.IsTabStop && mauiItemsView.ItemsRepeaterControl?.TryGetElement(0) is not null,
					timeout: 5000);

				var container = (UI.Xaml.Controls.ItemContainer)mauiItemsView.ItemsRepeaterControl.TryGetElement(0);
				var gotFocus = false;
				container.GotFocus += (_, _) => gotFocus = true;
				container.Focus(FocusState.Keyboard);
				await AssertEventually(() => gotFocus, message: "The item did not receive focus");

				// Change the items in the same turn, before WinUI raises LostFocus for the item.
				platformButton.Focus(FocusState.Keyboard);
				switch (change)
				{
					case "ClearSource":
						collectionView.ItemsSource = null;
						break;
					case "ReplaceSource":
						collectionView.ItemsSource = new ObservableCollection<string> { "Item A", "Item B", "Item C" };
						break;
					case "ReplaceTemplate":
						collectionView.ItemTemplate = new Controls.DataTemplate(() => new Label());
						break;
					case "Reset":
						data.Reset();
						break;
				}

				// Give a queued focus request the chance to run.
				await Task.Delay(200);

				Assert.Same(platformButton, UI.Xaml.Input.FocusManager.GetFocusedElement(mauiItemsView.XamlRoot));
			});
		}

		[Theory(DisplayName = "CollectionView2 can receive focus again after its items changed while it had focus")]
		[InlineData("ReplaceSource", true)]
		[InlineData("ReplaceSource", false)]
		[InlineData("ReplaceTemplate", true)]
		[InlineData("ReplaceTemplate", false)]
		[InlineData("Reset", true)]
		[InlineData("Reset", false)]
		public async Task CollectionView2CanReceiveFocusAgainAfterItemsChange(string change, bool leaveFirst)
		{
			SetupBuilderCollectionView2();

			var data = new ResettableCollection { "Item 1", "Item 2", "Item 3" };

			var collectionView = new CollectionView
			{
				ItemTemplate = new Controls.DataTemplate(() => new Label()),
				SelectionMode = SelectionMode.Single,
				ItemsSource = data
			};

			var button = new Button { Text = "Before" };
			var layout = new VerticalStackLayout { button, collectionView };

			await CreateHandlerAndAddToWindow<LayoutHandler>(layout, async handler =>
			{
				var mauiItemsView = (MauiItemsView)collectionView.Handler.PlatformView;
				var platformButton = button.ToPlatform();

				UI.Xaml.Controls.ItemContainer FirstContainer() =>
					mauiItemsView.ItemsRepeaterControl?.TryGetElement(0) as UI.Xaml.Controls.ItemContainer;
				bool HasFocus(object element) =>
					ReferenceEquals(element, UI.Xaml.Input.FocusManager.GetFocusedElement(mauiItemsView.XamlRoot));

				await AssertEventually(() => mauiItemsView.IsTabStop && FirstContainer() is not null, timeout: 5000);

				FirstContainer().Focus(FocusState.Keyboard);
				await AssertEventually(() => HasFocus(FirstContainer()), message: "The item did not receive focus");
				await Task.Delay(100);

				if (leaveFirst)
				{
					platformButton.Focus(FocusState.Keyboard);
				}

				switch (change)
				{
					case "ReplaceSource":
						collectionView.ItemsSource = new ObservableCollection<string> { "Item A", "Item B", "Item C" };
						break;
					case "ReplaceTemplate":
						collectionView.ItemTemplate = new Controls.DataTemplate(() => new Label());
						break;
					case "Reset":
						data.Reset();
						break;
				}

				await Task.Delay(200);
				platformButton.Focus(FocusState.Keyboard);
				await Task.Delay(100);
				Assert.True(HasFocus(platformButton));

				await AssertEventually(() => FirstContainer() is { IsLoaded: true }, message: "The items were not realized again");
				// The list may pass focus on to the item that had it last.
				FirstContainer().Focus(FocusState.Keyboard);
				await AssertEventually(() => HasFocusWithin(mauiItemsView), message: "The list did not receive focus again");
			});
		}

		[Fact(DisplayName = "CollectionView2 can be entered with the keyboard right after its items changed")]
		public async Task CollectionView2CanBeEnteredRightAfterItemsChange()
		{
			SetupBuilderCollectionView2();

			var collectionView = new CollectionView
			{
				ItemTemplate = new Controls.DataTemplate(() => new Label()),
				SelectionMode = SelectionMode.Single,
				ItemsSource = new ObservableCollection<string> { "Item 1", "Item 2", "Item 3" }
			};

			var button = new Button { Text = "Before" };
			var layout = new VerticalStackLayout { button, collectionView };

			await CreateHandlerAndAddToWindow<LayoutHandler>(layout, async handler =>
			{
				var mauiItemsView = (MauiItemsView)collectionView.Handler.PlatformView;

				UI.Xaml.Controls.ItemContainer FirstContainer() =>
					mauiItemsView.ItemsRepeaterControl?.TryGetElement(0) as UI.Xaml.Controls.ItemContainer;

				await AssertEventually(() => mauiItemsView.IsTabStop && FirstContainer() is not null, timeout: 5000);

				FirstContainer().Focus(FocusState.Keyboard);
				await AssertEventually(() => HasFocusWithin(mauiItemsView), message: "The item did not receive focus");
				await Task.Delay(100);

				// LostFocus is raised asynchronously, so the list has not seen it yet when the user moves focus back.
				button.ToPlatform().Focus(FocusState.Keyboard);
				collectionView.ItemsSource = new ObservableCollection<string> { "Item A", "Item B", "Item C" };
				Assert.False(HasFocusWithin(mauiItemsView));

				UI.Xaml.Input.FocusManager.TryMoveFocus(
					UI.Xaml.Input.FocusNavigationDirection.Down,
					new UI.Xaml.Input.FindNextElementOptions { SearchRoot = layout.ToPlatform() });

				await AssertEventually(() => HasFocusWithin(mauiItemsView), message: "The user could not move focus into the list");
			});
		}

		[Fact(DisplayName = "CollectionView2 header can receive programmatic focus immediately after a row is removed")]
		public async Task CollectionView2HeaderCanReceiveProgrammaticFocusAfterRemovingFocusedRow()
		{
			SetupBuilderCollectionView2();

			const int focusedRowIndex = 1;
			var data = new ObservableCollection<string> { "Item 1", "Item 2" };
			var header = new Button { Text = "Header" };
			var collectionView = new CollectionView
			{
				Header = header,
				ItemTemplate = new Controls.DataTemplate(() => new Label { HeightRequest = 40 }),
				SelectionMode = SelectionMode.Single,
				ItemsSource = data
			};

			var sibling = new Button { Text = "Before" };
			var layout = new VerticalStackLayout { sibling, collectionView };

			await CreateHandlerAndAddToWindow<LayoutHandler>(layout, async handler =>
			{
				var itemsView = (MauiItemsView)collectionView.Handler.PlatformView;

				await AssertEventually(() => itemsView.IsTabStop &&
					header.Handler?.PlatformView is FrameworkElement { IsLoaded: true } &&
					itemsView.ItemsRepeaterControl?.TryGetElement(focusedRowIndex) is UI.Xaml.Controls.ItemContainer { IsLoaded: true });

				var repeater = itemsView.ItemsRepeaterControl;
				var row = (UI.Xaml.Controls.ItemContainer)repeater.TryGetElement(focusedRowIndex);
				var platformHeader = header.ToPlatform();
				var platformSibling = sibling.ToPlatform();
				object FocusedElement() => UI.Xaml.Input.FocusManager.GetFocusedElement(itemsView.XamlRoot);

				platformSibling.Focus(FocusState.Keyboard);
				Assert.Same(platformSibling, FocusedElement());

				var gotRowFocus = false;
				void OnGotFocus(object sender, RoutedEventArgs args) => gotRowFocus |= ReferenceEquals(row, FocusedElement());

				itemsView.GotFocus += OnGotFocus;
				try
				{
					row.Focus(FocusState.Keyboard);
					await AssertEventually(() => gotRowFocus);
				}
				finally
				{
					itemsView.GotFocus -= OnGotFocus;
				}

				// Do not yield: the row's LostFocus is still pending when the header requests focus.
				Assert.True(platformSibling.Focus(FocusState.Keyboard));
				Assert.Same(platformSibling, FocusedElement());
				data.RemoveAt(focusedRowIndex);
				Assert.Equal(-1, repeater.GetElementIndex(row));
				Assert.Same(platformSibling, FocusedElement());

				Assert.True(platformHeader.Focus(FocusState.Programmatic));
				Assert.Same(platformHeader, FocusedElement());
			});
		}

		static bool HasFocusWithin(FrameworkElement element)
		{
			var current = UI.Xaml.Input.FocusManager.GetFocusedElement(element.XamlRoot) as DependencyObject;
			while (current is not null && !ReferenceEquals(current, element))
			{
				current = UI.Xaml.Media.VisualTreeHelper.GetParent(current);
			}

			return current is not null;
		}

		class ResettableCollection : ObservableCollection<string>
		{
			public void Reset() => OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
		}

		class Subscriber
		{
			public void OnCollectionChanged(object sender, NotifyCollectionChangedEventArgs e) { }
		}

		private interface IItem { }

		private class AnimalGroup : ObservableCollection<IItem>, IItem
		{
			internal string Name { get; }

			internal AnimalGroup(string name, ObservableCollection<IItem> animals) : base(animals)
			{
				Name = name;
			}
		}

		private class Animal : IItem
		{
			internal string Name { get; }
			internal string Location { get; }

			internal Animal(string name, string location)
			{
				Name = name;
				Location = location;
			}
		}

		[Fact(DisplayName = "Replacing ItemsSource Releases Old Item Content")]
		public async Task ReplacingItemsSourceReleasesOldItemContent()
		{
			SetupBuilder();

			// https://github.com/dotnet/maui/issues/40193
			var items = new[] { "First", "Second", "Third" };
			var rows = new List<Grid>();

			var collectionView = new CollectionView
			{
				WidthRequest = 400,
				HeightRequest = 400,
				ItemsSource = new ObservableCollection<string>(items),
				ItemTemplate = new Controls.DataTemplate(() =>
				{
					var label = new Label { Shadow = CreateShadow() };
					label.SetBinding(Label.TextProperty, ".");
					var row = new Grid { HeightRequest = 80, Shadow = CreateShadow(), Children = { label } };
					rows.Add(row);
					return row;
				})
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler>(collectionView, async handler =>
			{
				for (int i = 0; i < 2; i++)
				{
					await AssertEventually(() => rows.Count(IsRealized) == items.Length);
					var oldRows = rows.Where(IsRealized).ToArray();
					var oldContents = oldRows.Select(row =>
					{
						var wrapper = Assert.IsType<WrapperView>(Assert.IsAssignableFrom<IViewHandler>(row.Handler).ContainerView);
						var container = wrapper.GetParentOfType<ItemContentControl>();
						Assert.NotNull(container);
						Assert.Same(wrapper, container.Content);
						return (wrapper, container);
					}).ToArray();

					var sorted = i % 2 == 0 ? items.Reverse().ToArray() : items;
					collectionView.ItemsSource = new ObservableCollection<string>(sorted);
					foreach (var (wrapper, container) in oldContents)
						Assert.NotSame(wrapper, container.Content);

					await AssertEventually(() => rows.Except(oldRows).Count(IsRealized) == items.Length);

					foreach (var row in oldRows)
					{
						Assert.Null(row.Handler);
						Assert.DoesNotContain(row, collectionView.LogicalChildrenInternal);
					}
				}
			});

			static bool IsRealized(Grid row) =>
				row.Handler?.PlatformView is FrameworkElement { IsLoaded: true, ActualHeight: > 0 };

			static Shadow CreateShadow() => new Shadow
			{
				Brush = new SolidColorBrush(Colors.Black),
				Offset = new Point(2, 2),
				Radius = 4,
				Opacity = 0.5f
			};
		}

		[Fact]
		public async Task LegacyCollectionHeaderAndFooterSurviveGroupFooterTemplateChange()
		{
			SetupBuilder();

			var collectionView = new CollectionView
			{
				WidthRequest = 400,
				HeightRequest = 400,
				Header = new object(),
				HeaderTemplate = new Controls.DataTemplate(() => new Label { Text = "Collection header" }),
				Footer = new object(),
				FooterTemplate = new Controls.DataTemplate(() => new Label { Text = "Collection footer" }),
				IsGrouped = true,
				ItemsSource = new[] { new[] { "Item" } },
				ItemTemplate = new Controls.DataTemplate(() => new Label { Text = "Item" }),
				GroupFooterTemplate = new Controls.DataTemplate(() => new Label { Text = "Group footer" }),
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler>(collectionView, async handler =>
			{
				bool HasText(string text) => handler.PlatformView.GetChildren<UI.Xaml.Controls.TextBlock>()
					.Any(label => label.Text == text && label.IsLoaded);

				await AssertEventually(() => HasText("Collection header") && HasText("Collection footer") &&
					HasText("Group footer"));

				var labels = collectionView.LogicalChildrenInternal.OfType<Label>();
				var header = Assert.Single(labels, label => label.Text == "Collection header");
				var footer = Assert.Single(labels, label => label.Text == "Collection footer");
				var headerHandler = header.Handler;
				var footerHandler = footer.Handler;
				Assert.NotNull(headerHandler);
				Assert.NotNull(footerHandler);

				collectionView.GroupFooterTemplate = new Controls.DataTemplate(() => new Label { Text = "Updated group footer" });

				await AssertEventually(() => HasText("Updated group footer") && HasText("Collection header") &&
					HasText("Collection footer"));
				Assert.Same(headerHandler, header.Handler);
				Assert.Same(footerHandler, footer.Handler);
				Assert.Contains(header, collectionView.LogicalChildrenInternal);
				Assert.Contains(footer, collectionView.LogicalChildrenInternal);
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task CollectionView2AnimatedScrollToItemAfterAppendOverridesKeepItemsInView(bool queueAutomaticScroll)
		{
			SetupBuilderCollectionView2();

			var items = new ObservableCollection<string>(Enumerable.Range(0, 30).Select(i => $"Item {i}"));

			// Matches the report: default KeepItemsInView and no ItemTemplate.
			var collectionView = new CollectionView
			{
				ItemsSource = items,
				HeightRequest = 200
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
			{
				await AssertEventually(() => handler.PlatformView.IsLoaded);
				var scrollViewer = handler.PlatformView.GetFirstDescendant<UI.Xaml.Controls.ScrollViewer>()!;

				for (int i = 0; i < 3; i++)
				{
					var item = $"Added {i}";
					await ScrollAndWaitForSettle(handler.PlatformView, scrollViewer, () =>
					{
						items.Add(item);
						if (queueAutomaticScroll)
							ForceCollectionLayout(handler.PlatformView);
						collectionView.ScrollTo(item, position: ScrollToPosition.End, animate: true);
					});

					Assert.True(scrollViewer.ScrollableHeight > 0 && scrollViewer.VerticalOffset >= scrollViewer.ScrollableHeight - 1,
						$"Attempt {i}: expected the end, but offset was {scrollViewer.VerticalOffset} of {scrollViewer.ScrollableHeight}.");
				}

				// Without an explicit ScrollTo, KeepItemsInView still returns to the first item.
				items.Add("Not scrolled");
				await AssertEventually(() => scrollViewer.VerticalOffset < 1);
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task CollectionView2AnimatedScrollToNonLastItemAfterAppendOverridesKeepLastItemInView(bool queueAutomaticScroll)
		{
			SetupBuilderCollectionView2();

			var items = new ObservableCollection<string>(Enumerable.Range(0, 30).Select(i => $"Item {i}"));
			var collectionView = new CollectionView
			{
				ItemsSource = items,
				ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepLastItemInView,
				HeightRequest = 200
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
			{
				await AssertEventually(() => handler.PlatformView.IsLoaded);
				var scrollViewer = handler.PlatformView.GetFirstDescendant<UI.Xaml.Controls.ScrollViewer>()!;
				var repeater = handler.PlatformView.GetFirstDescendant<UI.Xaml.Controls.ItemsRepeater>()!;

				// Targeting a non-last item distinguishes the explicit scroll from KeepLastItemInView.
				foreach (var targetIndex in new[] { 5, 10, 15 })
				{
					await ScrollAndWaitForSettle(handler.PlatformView, scrollViewer, () =>
					{
						items.Add($"Added before {targetIndex}");
						if (queueAutomaticScroll)
							ForceCollectionLayout(handler.PlatformView);
						collectionView.ScrollTo(items[targetIndex], position: ScrollToPosition.Start, animate: true);
					});

					Assert.True(scrollViewer.VerticalOffset < scrollViewer.ScrollableHeight - 1,
						$"Target {targetIndex}: KeepLastItemInView overrode ScrollTo (offset {scrollViewer.VerticalOffset} of {scrollViewer.ScrollableHeight}).");
					var target = repeater.TryGetElement(targetIndex);
					Assert.NotNull(target);
					var top = target.TransformToVisual(scrollViewer).TransformPoint(new global::Windows.Foundation.Point()).Y;
					Assert.True(Math.Abs(top) <= 1, $"Target {targetIndex}: expected it at the top, but it was at {top}.");
				}
			});
		}

		[Fact]
		public async Task CollectionView2CanceledKeepLastItemInViewDoesNotConsumeNewerScroll()
		{
			SetupBuilderCollectionView2();

			var items = new ObservableCollection<string>(Enumerable.Range(0, 30).Select(i => $"Item {i}"));
			var collectionView = new CollectionView
			{
				ItemsSource = items,
				ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepLastItemInView,
				HeightRequest = 200
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
			{
				var platformView = handler.PlatformView;
				await AssertEventually(() => platformView.IsLoaded);
				await WaitForUIQueueIdle(platformView);
				var pendingIndex = typeof(ItemsViewHandler2<ReorderableItemsView>)
					.GetField("_pendingScrollToIndex", BindingFlags.Instance | BindingFlags.NonPublic);
				Assert.NotNull(pendingIndex);

				var indexAfterCanceledScroll = new TaskCompletionSource<object>(TaskCreationOptions.RunContinuationsAsynchronously);
				var indexAfterNewerScroll = new TaskCompletionSource<object>(TaskCreationOptions.RunContinuationsAsynchronously);
				var dispatcher = collectionView.Dispatcher;
				items.Add("Canceled target");
				ForceCollectionLayout(platformView);
				Assert.Equal(items.Count - 1, Assert.IsType<int>(pendingIndex.GetValue(handler)));
				collectionView.ScrollTo(15, position: ScrollToPosition.Start, animate: false);
				Assert.Equal(-1, Assert.IsType<int>(pendingIndex.GetValue(handler)));

				// Observe which dispatcher callback consumes the target, independent of WinUI's final scroll offset.
				Assert.True(dispatcher.Dispatch(() => indexAfterCanceledScroll.SetResult(pendingIndex.GetValue(handler))));

				items.Add("New target");
				ForceCollectionLayout(platformView);
				Assert.Equal(items.Count - 1, Assert.IsType<int>(pendingIndex.GetValue(handler)));
				Assert.True(dispatcher.Dispatch(() => indexAfterNewerScroll.SetResult(pendingIndex.GetValue(handler))));

				Assert.Equal(items.Count - 1,
					Assert.IsType<int>(await indexAfterCanceledScroll.Task.WaitAsync(TimeSpan.FromSeconds(5))));
				Assert.Equal(-1,
					Assert.IsType<int>(await indexAfterNewerScroll.Task.WaitAsync(TimeSpan.FromSeconds(5))));
			});
		}

		[Theory]
		[InlineData(ItemsUpdatingScrollMode.KeepItemsInView)]
		[InlineData(ItemsUpdatingScrollMode.KeepLastItemInView)]
		public async Task CollectionView2ScrollToFromEarlierLayoutUpdatedOverridesItemsUpdatingScrollMode(ItemsUpdatingScrollMode mode)
		{
			SetupBuilderCollectionView2();

			var items = new ObservableCollection<string>(Enumerable.Range(0, 30).Select(i => $"Item {i}"));
			var collectionView = new CollectionView
			{
				ItemsSource = items,
				ItemsUpdatingScrollMode = mode,
				HeightRequest = 200
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler2>(collectionView, async handler =>
			{
				await AssertEventually(() => handler.PlatformView.IsLoaded);
				var scrollViewer = handler.PlatformView.GetFirstDescendant<UI.Xaml.Controls.ScrollViewer>()!;
				var repeater = handler.PlatformView.GetFirstDescendant<UI.Xaml.Controls.ItemsRepeater>()!;
				const int targetIndex = 15;

				// Subscribed before the add, so this runs before the handler's own LayoutUpdated callback
				// has a chance to queue an automatic scroll.
				void OnLayoutUpdated(object sender, object e)
				{
					handler.PlatformView.LayoutUpdated -= OnLayoutUpdated;
					collectionView.ScrollTo(targetIndex, position: ScrollToPosition.Start, animate: false);
				}

				await ScrollAndWaitForSettle(handler.PlatformView, scrollViewer, () =>
				{
					handler.PlatformView.LayoutUpdated += OnLayoutUpdated;
					items.Add("Added");
				});

				var target = repeater.TryGetElement(targetIndex);
				Assert.NotNull(target);
				var top = target.TransformToVisual(scrollViewer).TransformPoint(new global::Windows.Foundation.Point()).Y;
				Assert.True(Math.Abs(top) <= 1, $"Expected item {targetIndex} at the top, but it was at {top}.");
			});
		}

		static void ForceCollectionLayout(FrameworkElement platformView)
		{
			bool layoutUpdated = false;
			void OnLayoutUpdated(object sender, object args) => layoutUpdated = true;

			platformView.LayoutUpdated += OnLayoutUpdated;
			try
			{
				platformView.InvalidateMeasure();
				platformView.UpdateLayout();
			}
			finally
			{
				platformView.LayoutUpdated -= OnLayoutUpdated;
			}

			Assert.True(layoutUpdated, "Expected a synchronous layout pass before calling ScrollTo or yielding to the dispatcher.");
		}

		// Runs the action, then waits until a scroll has completed and a full UI-queue and layout pass
		// starts no further scroll, so a later automatic scroll cannot go unnoticed.
		static async Task ScrollAndWaitForSettle(UI.Xaml.FrameworkElement platformView, UI.Xaml.Controls.ScrollViewer scrollViewer, Action action)
		{
			int viewChanges = 0;
			bool scrolled = false;
			void OnViewChanged(object sender, UI.Xaml.Controls.ScrollViewerViewChangedEventArgs e)
			{
				viewChanges++;
				scrolled = !e.IsIntermediate;
			}

			scrollViewer.ViewChanged += OnViewChanged;
			try
			{
				action();
				for (int i = 0; i < 100; i++)
				{
					var before = viewChanges;
					await WaitForUIQueueIdle(platformView);
					platformView.UpdateLayout();
					await WaitForUIQueueIdle(platformView);
					if (scrolled && viewChanges == before)
					{
						return;
					}

					await Task.Delay(50);
				}

				Assert.Fail($"Scrolling did not settle (offset {scrollViewer.VerticalOffset} of {scrollViewer.ScrollableHeight}).");
			}
			finally
			{
				scrollViewer.ViewChanged -= OnViewChanged;
			}
		}

		static Task WaitForUIQueueIdle(UI.Xaml.FrameworkElement element)
		{
			var idle = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			if (!element.DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () => idle.TrySetResult()))
			{
				throw new InvalidOperationException("Unable to queue work on the UI thread.");
			}

			return idle.Task.WaitAsync(TimeSpan.FromSeconds(5));
		}

		[Fact]
		public async Task MakeVisibleForAlreadyVisibleItemCompletesWithoutScrolling()
		{
			SetupBuilder();

			var collectionView = new CollectionView
			{
				HeightRequest = 200,
				WidthRequest = 200,
				ItemsSource = Enumerable.Range(0, 10).ToArray(),
				ItemTemplate = new Controls.DataTemplate(() => new Label { HeightRequest = 40 })
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler>(collectionView, async handler =>
			{
				var list = handler.PlatformView;
				var scrollViewer = list.GetFirstDescendant<UI.Xaml.Controls.ScrollViewer>();
				Assert.NotNull(scrollViewer);
				await AssertEventually(() =>
				{
					if (!list.IsLoaded || list.ContainerFromIndex(1) is not FrameworkElement { IsLoaded: true } container ||
						scrollViewer.Content is not UIElement content)
						return false;

					var top = container.TransformToVisual(content).TransformPoint(default).Y;
					return container.DesiredSize.Height > 0 && top > scrollViewer.VerticalOffset &&
						top + container.DesiredSize.Height < scrollViewer.VerticalOffset + scrollViewer.ViewportHeight;
				}, timeout: 5000, message: "The target must be realized and fully visible before scrolling.");

				var target = Assert.IsAssignableFrom<FrameworkElement>(list.ContainerFromIndex(1));
				var item = list.ItemFromContainer(target);
				Assert.NotNull(list.ContainerFromItem(item));
				var offset = scrollViewer.VerticalOffset;
				for (int i = 0; i < 2; i++)
				{
					var scroll = ScrollHelpers.AnimateToItemAsync(list, item, ScrollToPosition.MakeVisible);
					Assert.True(scroll.IsCompletedSuccessfully, "An already-visible item should not wait for ViewChanged.");
					Assert.Equal(offset, scrollViewer.VerticalOffset);
				}
			});
		}

		[Theory(DisplayName = "MakeVisible aligns bottom-clipped items and keeps them at the viewport end")]
		[InlineData(ItemsLayoutOrientation.Vertical, false, false, 0)]
		[InlineData(ItemsLayoutOrientation.Vertical, false, true, 0)]
		[InlineData(ItemsLayoutOrientation.Vertical, true, false, 0)]
		[InlineData(ItemsLayoutOrientation.Vertical, true, true, 0)]
		[InlineData(ItemsLayoutOrientation.Horizontal, false, false, 0)]
		[InlineData(ItemsLayoutOrientation.Horizontal, false, true, 0)]
		[InlineData(ItemsLayoutOrientation.Vertical, false, false, 20)]
		[InlineData(ItemsLayoutOrientation.Vertical, false, true, 20)]
		[InlineData(ItemsLayoutOrientation.Vertical, true, false, 20)]
		[InlineData(ItemsLayoutOrientation.Vertical, true, true, 20)]
		[InlineData(ItemsLayoutOrientation.Horizontal, false, false, 20)]
		[InlineData(ItemsLayoutOrientation.Horizontal, false, true, 20)]
		public async Task MakeVisibleKeepsItemAtViewportEnd(ItemsLayoutOrientation orientation, bool grouped, bool byObject, double clippedLength)
		{
			SetupBuilder();

			var items = Enumerable.Range(0, 40).Select(i => $"Item {i}").ToArray();
			var collectionView = new CollectionView
			{
				HeightRequest = 200,
				WidthRequest = 200,
				ItemsLayout = new LinearItemsLayout(orientation),
				IsGrouped = grouped,
				ItemsSource = grouped ? (System.Collections.IEnumerable)new[] { items } : items,
				ItemTemplate = new Controls.DataTemplate(() =>
				{
					var label = new Label { HeightRequest = 40, WidthRequest = 40 };
					label.SetBinding(Label.TextProperty, ".");
					return label;
				})
			};

			const int targetIndex = 6;
			void ScrollToTarget(ScrollToPosition position, bool animate)
			{
				if (byObject)
					collectionView.ScrollTo(items[targetIndex], grouped ? items : null, position, animate);
				else
					collectionView.ScrollTo(targetIndex, grouped ? 0 : -1, position, animate);
			}

			await CreateHandlerAndAddToWindow<CollectionViewHandler>(collectionView, async handler =>
			{
				var list = handler.PlatformView;
				var scrollViewer = list.GetFirstDescendant<UI.Xaml.Controls.ScrollViewer>();
				Assert.NotNull(scrollViewer);
				await AssertEventually(() => list.IsLoaded && scrollViewer.ViewportWidth > 0 && scrollViewer.ViewportHeight > 0);

				double GetOffset() => orientation == ItemsLayoutOrientation.Vertical
					? scrollViewer.VerticalOffset : scrollViewer.HorizontalOffset;
				double GetViewportLength() => orientation == ItemsLayoutOrientation.Vertical
					? scrollViewer.ViewportHeight : scrollViewer.ViewportWidth;
				bool TryGetBounds(out global::Windows.Foundation.Rect bounds)
				{
					if (list.ContainerFromIndex(targetIndex) is not FrameworkElement container ||
						!container.IsLoaded || container.ActualWidth <= 0 || container.ActualHeight <= 0)
					{
						bounds = default;
						return false;
					}

					bounds = container.TransformToVisual(scrollViewer).TransformBounds(
						new global::Windows.Foundation.Rect(0, 0, container.ActualWidth, container.ActualHeight));
					return true;
				}
				double GetLeading(global::Windows.Foundation.Rect bounds) =>
					orientation == ItemsLayoutOrientation.Vertical ? bounds.Top : bounds.Left;
				double GetTrailing(global::Windows.Foundation.Rect bounds) =>
					orientation == ItemsLayoutOrientation.Vertical ? bounds.Bottom : bounds.Right;

				bool ChangeOffset(double offset) => scrollViewer.ChangeView(
					orientation == ItemsLayoutOrientation.Horizontal ? offset : null,
					orientation == ItemsLayoutOrientation.Vertical ? offset : null,
					null, true);

				// Keep the target near the initial viewport to avoid a large virtualized jump.
				Assert.True(ChangeOffset(160), "The initial scroll should be accepted.");
				var targetVisible = await Wait(() => TryGetBounds(out var bounds) &&
					GetLeading(bounds) < GetViewportLength() && GetTrailing(bounds) > 0,
					timeout: 5000);
				var hasBounds = TryGetBounds(out var visibleBounds);
				Assert.True(targetVisible, $"The target container should be realized and visible. " +
					$"Has bounds: {hasBounds}, bounds: {visibleBounds}, offset: {GetOffset()}, viewport: {GetViewportLength()}.");

				// WinUI can revise virtualized item offsets during a scroll, so position from
				// the current viewport bounds rather than a previously calculated content offset.
				for (int attempt = 0; attempt < 10; attempt++)
				{
					Assert.True(TryGetBounds(out var bounds), "The target container should remain realized.");
					var adjustment = GetTrailing(bounds) - GetViewportLength() - clippedLength;
					if (Math.Abs(adjustment) < 1)
						break;

					Assert.True(ChangeOffset(GetOffset() + adjustment), "The target positioning scroll should be accepted.");
					await Task.Delay(100);
				}

				Assert.True(TryGetBounds(out var initialBounds), "The target container should remain realized.");
				Assert.InRange(Math.Abs(GetTrailing(initialBounds) - GetViewportLength() - clippedLength), 0, 1);
				Assert.True(GetLeading(initialBounds) >= 0, "The target's leading edge should be visible.");

				for (int i = 0; i < 2; i++)
				{
					ScrollToTarget(ScrollToPosition.MakeVisible, true);
					await AssertEventually(() => TryGetBounds(out var bounds) &&
						Math.Abs(GetTrailing(bounds) - GetViewportLength()) < 1,
						timeout: 5000, message: "MakeVisible should align the target with the viewport end.");
					await Task.Delay(1000);
					Assert.True(TryGetBounds(out var bounds), "The target container should remain realized.");
					Assert.InRange(Math.Abs(GetTrailing(bounds) - GetViewportLength()), 0, 1);
				}

				Assert.True(TryGetBounds(out var beforeStartBounds), "The target container should remain realized.");
				ScrollToTarget(ScrollToPosition.Start, false);
				await AssertEventually(() => TryGetBounds(out var bounds) &&
					GetLeading(bounds) < GetLeading(beforeStartBounds) - 5,
					timeout: 5000, message: "Start should still reposition the visible item.");
			});
		}

		[Theory]
		[InlineData(ItemsLayoutOrientation.Vertical, false)]
		[InlineData(ItemsLayoutOrientation.Horizontal, false)]
		[InlineData(ItemsLayoutOrientation.Vertical, true)]
		public async Task MakeVisibleAlignsLeadingEdgeOfOversizedItemInViewport(ItemsLayoutOrientation orientation, bool grouped)
		{
			SetupBuilder();

			var vertical = orientation == ItemsLayoutOrientation.Vertical;
			var items = new[] { 40d, grouped ? 170d : 300d, 200d };
			var collectionView = new CollectionView
			{
				HeightRequest = 200,
				WidthRequest = 200,
				ItemsLayout = new LinearItemsLayout(orientation),
				IsGrouped = grouped,
				ItemsSource = grouped ? (System.Collections.IEnumerable)new[] { items } : items,
				GroupHeaderTemplate = grouped ? new Controls.DataTemplate(() => new Label { HeightRequest = 60 }) : null,
				ItemTemplate = new Controls.DataTemplate(() =>
				{
					var label = new Label { HeightRequest = 40, WidthRequest = 40 };
					label.SetBinding(vertical ? VisualElement.HeightRequestProperty : VisualElement.WidthRequestProperty, ".");
					return label;
				})
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler>(collectionView, async handler =>
			{
				var list = handler.PlatformView;
				var scrollViewer = list.GetFirstDescendant<UI.Xaml.Controls.ScrollViewer>();
				Assert.NotNull(scrollViewer);
				double GetOffset() => vertical ? scrollViewer.VerticalOffset : scrollViewer.HorizontalOffset;
				double GetViewportLength() => vertical ? scrollViewer.ViewportHeight : scrollViewer.ViewportWidth;
				double GetLeading(FrameworkElement container, UIElement content)
				{
					var point = container.TransformToVisual(content).TransformPoint(default);
					return (vertical ? point.Y : point.X) - GetOffset();
				}
				double GetHeaderHeight(FrameworkElement container) =>
					grouped && list.GroupHeaderContainerFromItemContainer(container) is UI.Xaml.Controls.ListViewHeaderItem header
						? header.ActualHeight : 0;

				await AssertEventually(() =>
				{
					if (!list.IsLoaded || list.ContainerFromIndex(1) is not FrameworkElement { IsLoaded: true } container ||
						scrollViewer.Content is not UIElement content)
						return false;

					var leading = GetLeading(container, content);
					var headerHeight = GetHeaderHeight(container);
					var viewport = GetViewportLength();
					var length = vertical ? container.DesiredSize.Height : container.DesiredSize.Width;
					return (!grouped || (headerHeight > 0 && length < viewport)) &&
						leading > headerHeight + 1 && leading < viewport - 1 &&
						length > viewport - headerHeight + 1;
				}, timeout: 5000, message: "The oversized target must start inside the usable viewport.");

				var target = Assert.IsAssignableFrom<FrameworkElement>(list.ContainerFromIndex(1));
				var item = list.ItemFromContainer(target);
				Assert.NotNull(list.ContainerFromItem(item));
				await ScrollHelpers.AnimateToItemAsync(list, item, ScrollToPosition.MakeVisible)
					.WaitAsync(TimeSpan.FromSeconds(5));
				// The scroll completes from ScrollViewer.ViewChanged, which WinUI can raise during layout.
				// Leave that callback before the test ends so the window is not closed mid-layout.
				await Task.Yield();

				var aligned = Assert.IsAssignableFrom<FrameworkElement>(list.ContainerFromIndex(1));
				var alignedContent = Assert.IsAssignableFrom<UIElement>(scrollViewer.Content);
				Assert.InRange(Math.Abs(GetLeading(aligned, alignedContent) - GetHeaderHeight(aligned)), 0, 1);
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task CollectionView2CancelsQueuedFocusWithoutCrashing(bool disconnectHandler)
		{
			SetupBuilderCollectionView2();

			var collectionView = new CollectionView
			{
				HeightRequest = 200,
				ItemTemplate = new Controls.DataTemplate(() => new Label { Text = "Item", HeightRequest = 40 }),
				ItemsSource = new[] { "First", "Second" }
			};
			var button = new Button { Text = "Before" };
			var layout = new VerticalStackLayout { button, collectionView };

			await CreateHandlerAndAddToWindow<LayoutHandler>(layout, async _ =>
			{
				var collectionViewHandler = Assert.IsType<CollectionViewHandler2>(collectionView.Handler);
				var mauiItemsView = Assert.IsType<MauiItemsView>(collectionViewHandler.PlatformView);
				await AssertEventually(() =>
					mauiItemsView.IsLoaded && mauiItemsView.IsTabStop &&
					mauiItemsView.ItemsRepeaterControl is UI.Xaml.Controls.ItemsRepeater realizedRepeater &&
					realizedRepeater.TryGetElement(0) is UI.Xaml.Controls.ItemContainer { IsLoaded: true });

				var repeater = Assert.IsType<UI.Xaml.Controls.ItemsRepeater>(mauiItemsView.ItemsRepeaterControl);
				var container = Assert.IsType<UI.Xaml.Controls.ItemContainer>(repeater.TryGetElement(0));
				var platformButton = button.ToPlatform();
				// Programmatic Focus() is not keyboard input, so it doesn't trigger the GettingFocus
				// redirect; queue the container focus directly. An uncancelled request must land.
				Assert.True(platformButton.Focus(FocusState.Keyboard));
				mauiItemsView.QueueAccessibilityFocus(container);
				await AssertEventually(() =>
					ReferenceEquals(container, UI.Xaml.Input.FocusManager.GetFocusedElement(mauiItemsView.XamlRoot)));

				Assert.True(platformButton.Focus(FocusState.Keyboard));
				// ItemsRepeater tracks its last focused child from the async LostFocus event and, if that
				// child is cleared by a source reset, moves focus to a neighbouring container. Let that
				// event run so the reset below can only observe our queued request.
				await DrainDispatcherAsync(mauiItemsView);
				Assert.Same(platformButton, UI.Xaml.Input.FocusManager.GetFocusedElement(mauiItemsView.XamlRoot));

				// Invalidate the queued focus request before yielding to the dispatcher.
				mauiItemsView.QueueAccessibilityFocus(container);
				if (disconnectHandler)
				{
					((IElementHandler)collectionViewHandler).DisconnectHandler();
				}
				else
				{
					collectionView.ItemsSource = new[] { "Replacement" };
				}

				await DrainDispatcherAsync(mauiItemsView);

				Assert.Same(platformButton, UI.Xaml.Input.FocusManager.GetFocusedElement(mauiItemsView.XamlRoot));
			});

			static async Task DrainDispatcherAsync(MauiItemsView view)
			{
				var drained = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
				Assert.True(view.DispatcherQueue.TryEnqueue(
					Microsoft.UI.Dispatching.DispatcherQueuePriority.Low,
					() => drained.TrySetResult(true)));
				await drained.Task.WaitAsync(TimeSpan.FromSeconds(3));
			}
		}
	}
}
