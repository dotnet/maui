using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading.Tasks;
using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests
{

	public class ShellFlyoutItemGroupTests : ShellTestBase
	{
		[Fact]
		public void FlyoutCreatesCorrectNumberOfGroupsForAsMultipleItems()
		{
			var shell = new Shell();
			var shellItem = new ShellItem() { FlyoutDisplayOptions = FlyoutDisplayOptions.AsMultipleItems, };
			var shellItem2 = new ShellItem();

			shellItem.Items.Add(CreateShellSection());
			shellItem.Items.Add(CreateShellSection());
			shellItem2.Items.Add(CreateShellContent());
			shellItem2.Items.Add(CreateShellSection());

			shell.Items.Add(shellItem);
			shell.Items.Add(shellItem2);
			IShellController shellController = shell;
			var groups = shellController.GenerateFlyoutGrouping();

			Assert.Equal(2, groups.Count);
			Assert.Equal(2, groups[0].Count);
			Assert.Single(groups[1]);
		}

		[Fact]
		public void FlyoutCreatesCorrectNumberOfGroupsForNestedAsMultipleItems()
		{
			var shell = new Shell();
			var shellItem = new ShellItem() { FlyoutDisplayOptions = FlyoutDisplayOptions.AsMultipleItems, };
			var shellItem2 = new ShellItem() { FlyoutDisplayOptions = FlyoutDisplayOptions.AsMultipleItems, };

			shellItem.Items.Add(CreateShellSection());
			shellItem.Items.Add(CreateShellSection());

			shellItem2.Items.Add(CreateShellContent());
			shellItem2.Items.Add(CreateShellSection());

			shell.Items.Add(shellItem);
			shell.Items.Add(shellItem2);

			IShellController shellController = shell;
			var groups = shellController.GenerateFlyoutGrouping();

			Assert.Equal(2, groups.Count);
			Assert.Equal(2, groups[0].Count);
			Assert.Equal(2, groups[1].Count);
		}

		[Fact]
		public void FlyoutCreatesCorrectNumberOfGroupsForAsSingleItem()
		{
			var shell = new Shell();
			var shellItem = new ShellItem() { FlyoutDisplayOptions = FlyoutDisplayOptions.AsSingleItem, };
			var shellItem2 = new ShellItem() { FlyoutDisplayOptions = FlyoutDisplayOptions.AsSingleItem, };

			shellItem.Items.Add(CreateShellSection());
			shellItem.Items.Add(CreateShellSection());
			shellItem2.Items.Add(CreateShellContent());
			shellItem2.Items.Add(CreateShellSection());


			shell.Items.Add(shellItem);
			shell.Items.Add(shellItem2);
			IShellController shellController = shell;
			var groups = shellController.GenerateFlyoutGrouping();

			Assert.Single(groups);
			Assert.Equal(2, groups[0].Count);
		}

		[Fact]
		public void MenuItemGeneratesForShellContent()
		{
			var shell = new TestShell();

			var shellContent = CreateShellContent();
			shellContent.MenuItems.Add(new MenuItem());
			shell.Items.Add(shellContent);

			IShellController shellController = (IShellController)shell;
			var groups = shellController.GenerateFlyoutGrouping();
			Assert.Single(groups.SelectMany(x => x.OfType<IMenuItemController>()));
		}


		[Fact]
		public void MenuItemGeneratesForShellSection()
		{
			var shell = new TestShell();

			var shellSection = CreateShellSection<Tab>();
			shellSection.CurrentItem.MenuItems.Add(new MenuItem());
			shellSection.FlyoutDisplayOptions = FlyoutDisplayOptions.AsMultipleItems;
			shell.Items.Add(shellSection);

			IShellController shellController = (IShellController)shell;
			var groups = shellController.GenerateFlyoutGrouping();
			Assert.Single(groups.SelectMany(x => x.OfType<IMenuItemController>()));
		}


		[Fact]
		public void FlyoutItemVisibleWorksForMenuItemsAddedAsShellItem()
		{
			var shell = new TestShell();
			var item = new MenuShellItem(CreateNonVisibleMenuItem());
			shell.Items.Add(item);

			var itemsAreEquals = item.Equals(shell.Items[0]);
			Assert.True(itemsAreEquals);

			IShellController shellController = (IShellController)shell;
			var groups = shellController.GenerateFlyoutGrouping();

			var r = groups.SelectMany(x => x.OfType<IMenuItemController>());

			Assert.Empty(r);
		}

		[Fact]
		public void FlyoutItemVisibleWorksForMenuItemsAddedAsTab()
		{
			var shell = new TestShell();

			var shellSection = CreateShellSection<Tab>();
			shellSection.Items[0].MenuItems.Add(CreateNonVisibleMenuItem());
			shell.Items.Add(shellSection);

			IShellController shellController = (IShellController)shell;
			var groups = shellController.GenerateFlyoutGrouping();
			Assert.Empty(groups.SelectMany(x => x.OfType<IMenuItemController>()));
		}

		[Fact]
		public void FlyoutItemVisibleWorksForMenuItemsAddedAsShellContent()
		{
			var shell = new TestShell();

			var shellContent = CreateShellContent();
			shellContent.MenuItems.Add(CreateNonVisibleMenuItem());
			shell.Items.Add(shellContent);

			IShellController shellController = (IShellController)shell;
			var groups = shellController.GenerateFlyoutGrouping();
			Assert.Empty(groups.SelectMany(x => x.OfType<IMenuItemController>()));
		}

		[Fact]
		public void FlyoutItemVisibleWorksForMenuItemsFlyoutItemAsMultipleItems()
		{
			var shell = new TestShell();

			var flyoutItem = CreateShellItem<FlyoutItem>();
			flyoutItem.FlyoutDisplayOptions = FlyoutDisplayOptions.AsMultipleItems;
			flyoutItem.CurrentItem.CurrentItem.MenuItems.Add(CreateNonVisibleMenuItem());
			shell.Items.Add(flyoutItem);

			var groups = shell.Controller.GenerateFlyoutGrouping();
			Assert.Empty(groups.SelectMany(x => x.OfType<IMenuItemController>()));
		}

		[Fact]
		public void FlyoutItemVisibleWorksForMenuItemsTabAsMultipleItems()
		{
			var shell = new TestShell();

			var flyoutItem = CreateShellItem<FlyoutItem>();
			flyoutItem.FlyoutDisplayOptions = FlyoutDisplayOptions.AsMultipleItems;
			flyoutItem.CurrentItem.FlyoutDisplayOptions = FlyoutDisplayOptions.AsMultipleItems;
			flyoutItem.CurrentItem.CurrentItem.MenuItems.Add(CreateNonVisibleMenuItem());
			shell.Items.Add(flyoutItem);

			IShellController shellController = (IShellController)shell;
			var groups = shellController.GenerateFlyoutGrouping();
			Assert.Empty(groups.SelectMany(x => x.OfType<IMenuItemController>()));
		}

		[Fact]
		public void FlyoutItemNotVisibleWhenShellContentSetToNotVisible()
		{
			var shell = new TestShell();
			var shellSection = CreateShellSection();
			shellSection.FlyoutDisplayOptions = FlyoutDisplayOptions.AsMultipleItems;
			shellSection.Items.Add(CreateShellContent());
			shellSection.Items[0].IsVisible = false;
			shell.Items.Add(shellSection);

			IShellController shellController = (IShellController)shell;
			var groups = shellController.GenerateFlyoutGrouping();
			Assert.Single(groups);
			Assert.Single(groups[0]);
		}

		[Fact]
		public void ReturnTheSameGroupingInstanceIfStructureHasntChanged()
		{
			var shell = new TestShell();

			shell.Items.Add(CreateShellItem<FlyoutItem>());

			var flyoutItems = shell.Controller.GenerateFlyoutGrouping();
			var flyoutItems2 = shell.Controller.GenerateFlyoutGrouping();

			Assert.Same(flyoutItems, flyoutItems2);

			shell.Items.Add(CreateShellItem<FlyoutItem>());
			flyoutItems2 = shell.Controller.GenerateFlyoutGrouping();

			Assert.NotSame(flyoutItems, flyoutItems2);
		}

		[Fact]
		public void FlyoutItemsBasicSyncTest()
		{
			var shell = new TestShell();
			shell.Items.Add(CreateShellItem<FlyoutItem>());
			shell.Items.Add(CreateShellItem<FlyoutItem>());
			shell.Items.Add(CreateShellItem<FlyoutItem>());
			shell.Items.Add(CreateShellItem<FlyoutItem>());
			shell.Items[3].IsVisible = false;

			var flyoutItems = shell.GenerateTestFlyoutItems();
			Assert.Equal(shell.Items[0], flyoutItems[0][0]);
			Assert.Equal(shell.Items[1], flyoutItems[0][1]);
			Assert.Equal(shell.Items[2], flyoutItems[0][2]);
			Assert.Equal(3, flyoutItems[0].Count);
			Assert.Single(flyoutItems);
		}

		[Fact]
		public void FlyoutItemsGroupTest()
		{
			var shell = new TestShell();
			shell.Items.Add(CreateShellItem<FlyoutItem>());
			shell.Items.Add(CreateShellItem<FlyoutItem>());
			var sec1 = shell.Items[0].Items[0];
			var sec2 = CreateShellSection<Tab>();
			var sec3 = CreateShellSection<Tab>();

			shell.Items[0].FlyoutDisplayOptions = FlyoutDisplayOptions.AsMultipleItems;
			shell.Items[0].Items.Add(sec2);
			shell.Items[0].Items.Add(sec3);

			var flyoutItems = shell.GenerateTestFlyoutItems();
			Assert.Equal(sec1, flyoutItems[0][0]);
			Assert.Equal(sec2, flyoutItems[0][1]);
			Assert.Equal(sec3, flyoutItems[0][2]);
			Assert.Equal(shell.Items[1], flyoutItems[1][0]);
		}

		[Fact]
		public void FlyoutItemsGroupTestWithRemove()
		{
			var shell = new TestShell();
			shell.Items.Add(CreateShellItem<FlyoutItem>());
			shell.Items.Add(CreateShellItem<FlyoutItem>());
			var sec1 = shell.Items[0].Items[0];
			var sec2 = CreateShellSection<Tab>();
			var sec3 = CreateShellSection<Tab>();

			shell.Items[0].FlyoutDisplayOptions = FlyoutDisplayOptions.AsMultipleItems;
			shell.Items[0].Items.Add(sec2);
			shell.Items[0].Items.Add(sec3);
			shell.Items.RemoveAt(0);

			var flyoutItems = shell.GenerateTestFlyoutItems();
			Assert.Equal(shell.Items[0], flyoutItems[0][0]);
			Assert.Single(flyoutItems);
		}

		[Fact]
		public void FlyoutItemsGroupTestMoveGroup()
		{
			var shell = new TestShell();
			shell.Items.Add(CreateShellItem<FlyoutItem>());
			shell.Items.Add(CreateShellItem<FlyoutItem>());
			var sec1 = shell.Items[0].Items[0];
			var sec2 = CreateShellSection<Tab>();
			var sec3 = CreateShellSection<Tab>();

			shell.Items[0].FlyoutDisplayOptions = FlyoutDisplayOptions.AsMultipleItems;
			shell.Items[0].Items.Add(sec2);
			shell.Items[0].Items.Add(sec3);

			var item1 = shell.Items[0];
			shell.Items.RemoveAt(0);
			shell.Items.Add(item1);
			var flyoutItems = shell.GenerateTestFlyoutItems();
			Assert.Equal(sec1, flyoutItems[1][0]);
			Assert.Equal(sec2, flyoutItems[1][1]);
			Assert.Equal(sec3, flyoutItems[1][2]);
			Assert.Equal(shell.Items[0], flyoutItems[0][0]);
		}

		[Fact]
		public void CurrentItemDoesNotChangeTheFlyoutOrderOfImplicitShellContents()
		{
			var shell = new TestShell();
			var firstContent = CreateShellContent();
			var currentContent = CreateShellContent();

			shell.CurrentItem = currentContent;
			shell.Items.Add(firstContent);
			shell.Items.Add(currentContent);

			Assert.Equal(firstContent, shell.Items[0].CurrentItem.CurrentItem);
			Assert.Equal(currentContent, shell.Items[1].CurrentItem.CurrentItem);
			Assert.Equal(currentContent, shell.CurrentItem.CurrentItem.CurrentItem);
		}

		[Fact]
		public void SameSizeFlyoutChangeIsDetected()
		{
			// Expanding a single-content section swaps [section] for [content]: the group count and
			// group sizes stay the same, so only an element-by-element comparison notices the change.
			var shell = new TestShell();
			var item = CreateShellItem<FlyoutItem>();
			item.FlyoutDisplayOptions = FlyoutDisplayOptions.AsMultipleItems;
			shell.Items.Add(item);
			var section = item.Items[0];
			var content = section.Items[0];

			Assert.Equal(new Element[] { section }, shell.Controller.GenerateFlyoutGrouping()[0]);

			int changedCount = 0;
			shell.Controller.FlyoutItemsChanged += (_, _) => changedCount++;

			section.FlyoutDisplayOptions = FlyoutDisplayOptions.AsMultipleItems;

			Assert.Equal(1, changedCount);
			Assert.Equal(new Element[] { content }, Assert.Single(shell.Controller.GenerateFlyoutGrouping()));
			Assert.Equal(new Element[] { content }, Assert.Single(shell.GenerateTestFlyoutItems()));
		}

		[Fact]
		public void MergingSeveralFlyoutGroupsRemovesAllStaleGroups()
		{
			var shell = new TestShell();
			var item1 = CreateShellItem<FlyoutItem>();
			var item2 = CreateShellItem<FlyoutItem>();
			var item3 = CreateShellItem<FlyoutItem>();
			shell.Items.Add(item1);
			shell.Items.Add(item2);
			shell.Items.Add(item3);
			var sec1 = item2.Items[0];
			var sec2 = CreateShellSection<Tab>();
			item2.Items.Add(sec2);
			item2.FlyoutDisplayOptions = FlyoutDisplayOptions.AsMultipleItems;

			Assert.Equal(3, shell.GenerateTestFlyoutItems().Count);

			item2.FlyoutDisplayOptions = FlyoutDisplayOptions.AsSingleItem;

			var flyoutItems = shell.GenerateTestFlyoutItems();
			Assert.Single(flyoutItems);
			Assert.Equal(new Element[] { item1, item2, item3 }, flyoutItems[0]);
		}

		[Fact]
		public void FlyoutItemsRaisesMinimalCollectionChangesWhenObserved()
		{
			var shell = new TestShell();
			for (int i = 0; i < 5; i++)
				shell.Items.Add(CreateShellItem<FlyoutItem>());

			var groups = (IList)shell.FlyoutItems;
			var group = (IList)groups[0];
			var changes = new List<NotifyCollectionChangedEventArgs>();
			((INotifyCollectionChanged)group).CollectionChanged += (_, e) => changes.Add(e);

			var inserted = CreateShellItem<FlyoutItem>();
			shell.Items.Insert(0, inserted);

			var add = Assert.Single(changes);
			Assert.Equal(NotifyCollectionChangedAction.Add, add.Action);
			Assert.Equal(0, add.NewStartingIndex);
			Assert.Same(inserted, add.NewItems[0]);

			changes.Clear();
			var removed = shell.Items[3];
			shell.Items.Remove(removed);

			var remove = Assert.Single(changes);
			Assert.Equal(NotifyCollectionChangedAction.Remove, remove.Action);
			Assert.Equal(3, remove.OldStartingIndex);
			Assert.Equal(shell.Items.Cast<Element>(), group.Cast<Element>());
		}

		[Fact]
		public void FlyoutGroupSyncHandlesChangesFromCollectionNotification()
		{
			var shell = new TestShell();
			var item = CreateShellItem<FlyoutItem>();
			item.FlyoutDisplayOptions = FlyoutDisplayOptions.AsMultipleItems;
			var section = item.Items[0];
			for (int i = 1; i < 10; i++)
				section.Items.Add(CreateShellContent());
			shell.Items.Add(item);

			var groups = (IList)shell.FlyoutItems;
			var group = (IList)groups[0];
			Assert.Same(section, Assert.Single(group.Cast<Element>()));
			var inserted = CreateShellContent();
			var changedModel = false;
			((INotifyCollectionChanged)group).CollectionChanged += (_, e) =>
			{
				if (!changedModel && e.Action == NotifyCollectionChangedAction.Add)
				{
					changedModel = true;
					section.Items.Insert(0, inserted);
				}
			};

			section.FlyoutDisplayOptions = FlyoutDisplayOptions.AsMultipleItems;

			Assert.True(changedModel);
			Assert.Equal(section.Items.Cast<Element>(), group.Cast<Element>());
		}

		[Fact]
		public void FlyoutCollectionCallbackSeesSynchronousGroupingAndRecoversAfterThrowing()
		{
			var shell = new TestShell();
			var items = Enumerable.Range(0, 4).Select(_ => CreateShellItem<FlyoutItem>()).ToArray();
			foreach (var item in items)
				shell.Items.Add(item);
			Shell.SetFlyoutItemIsVisible(items[3], false);

			var group = (IList)((IList)shell.FlyoutItems)[0];
			var groupChanges = new List<Element[]>();
			shell.Controller.FlyoutItemsChanged += (_, _) =>
				groupChanges.Add(shell.Controller.GenerateFlyoutGrouping()[0].ToArray());
			var expected = new Element[] { items[0], items[2], items[3] };
			var error = new InvalidOperationException("Collection subscriber failed");
			NotifyCollectionChangedEventHandler changeModel = (_, e) =>
			{
				if (e.Action == NotifyCollectionChangedAction.Add)
				{
					Shell.SetFlyoutItemIsVisible(items[1], false);
					Assert.Equal(expected, shell.Controller.GenerateFlyoutGrouping()[0]);
					Assert.Equal(2, groupChanges.Count);
					throw error;
				}
			};
			((INotifyCollectionChanged)group).CollectionChanged += changeModel;

			Assert.Same(error, Assert.Throws<InvalidOperationException>(() => Shell.SetFlyoutItemIsVisible(items[3], true)));
			((INotifyCollectionChanged)group).CollectionChanged -= changeModel;

			Assert.Equal(expected, groupChanges[1]);
			Assert.Same(group, ((IList)shell.FlyoutItems)[0]);
			Assert.Equal(expected, group.Cast<Element>());
			Assert.Equal(2, groupChanges.Count);
		}

		[Fact]
		public void FlyoutCollectionCallbackCanIncreaseGroupCount()
		{
			var shell = new TestShell();
			var first = CreateShellItem<FlyoutItem>();
			var second = CreateShellItem<FlyoutItem>();
			shell.Items.Add(first);
			shell.Items.Add(second);
			Shell.SetFlyoutItemIsVisible(second, false);

			var groups = (IList)shell.FlyoutItems;
			var firstGroup = (INotifyCollectionChanged)groups[0];
			firstGroup.CollectionChanged += (_, e) =>
			{
				if (e.Action == NotifyCollectionChangedAction.Add)
					second.FlyoutDisplayOptions = FlyoutDisplayOptions.AsMultipleItems;
			};

			Shell.SetFlyoutItemIsVisible(second, true);

			Assert.Collection(groups.Cast<IReadOnlyList<Element>>(),
				group => Assert.Same(first, Assert.Single(group)),
				group => Assert.Same(second.Items[0], Assert.Single(group)));
		}

		[Fact]
		public void FlyoutCollectionSubscriberSeesNestedVisibilityChangeSynchronously()
		{
			var shell = new TestShell();
			var first = CreateShellItem<FlyoutItem>();
			var second = CreateShellItem<FlyoutItem>();
			var third = CreateShellItem<FlyoutItem>();
			var fourth = CreateShellItem<FlyoutItem>();
			shell.Items.Add(first);
			shell.Items.Add(second);
			shell.Items.Add(third);
			shell.Items.Add(fourth);
			Shell.SetFlyoutItemIsVisible(fourth, false);

			var group = (IReadOnlyList<Element>)((IList)shell.FlyoutItems)[0];
			var expected = new Element[] { first, third, fourth };
			var observed = false;
			((INotifyCollectionChanged)group).CollectionChanged += (_, e) =>
			{
				if (e.Action != NotifyCollectionChangedAction.Add)
					return;

				Shell.SetFlyoutItemIsVisible(second, false);
				Assert.Equal(expected, group);
				observed = true;
			};

			Shell.SetFlyoutItemIsVisible(fourth, true);

			Assert.True(observed);
			Assert.Equal(expected, group);
		}

		[Fact]
		public void FlyoutItemsChangedRaisesNestedChangesSynchronously()
		{
			var shell = new TestShell();
			var first = CreateShellItem<FlyoutItem>();
			var second = CreateShellItem<FlyoutItem>();
			var third = CreateShellItem<FlyoutItem>();
			shell.Items.Add(first);
			shell.Items.Add(second);
			shell.Items.Add(third);
			var observed = new List<Element[]>();

			shell.Controller.FlyoutItemsChanged += (_, _) =>
			{
				observed.Add(shell.Controller.GenerateFlyoutGrouping()[0].ToArray());
				if (observed.Count == 1)
				{
					Shell.SetFlyoutItemIsVisible(second, false);
					Assert.Equal(2, observed.Count);
					Assert.Equal(new Element[] { first }, shell.Controller.GenerateFlyoutGrouping()[0]);
				}
			};

			Shell.SetFlyoutItemIsVisible(third, false);

			Assert.Collection(observed,
				group => Assert.Equal(new Element[] { first, second }, group),
				group => Assert.Same(first, Assert.Single(group)));
			Assert.Same(first, Assert.Single(shell.GenerateTestFlyoutItems()[0]));
		}

		[Fact]
		public void ReadingFlyoutItemsRetriesSyncAfterSubscriberThrows()
		{
			var shell = new TestShell();
			var item = CreateShellItem<FlyoutItem>();
			item.Items.Add(CreateShellSection<Tab>());
			shell.Items.Add(item);
			var groups = (IList)shell.FlyoutItems;
			var group = (INotifyCollectionChanged)groups[0];
			NotifyCollectionChangedEventHandler fail = (_, _) => throw new InvalidOperationException();
			group.CollectionChanged += fail;
			Assert.Throws<InvalidOperationException>(() => item.FlyoutDisplayOptions = FlyoutDisplayOptions.AsMultipleItems);
			group.CollectionChanged -= fail;

			var recovered = (IList)((IList)shell.FlyoutItems)[0];
			Assert.Equal(item.Items.Cast<Element>(), recovered.Cast<Element>());
		}

		[Fact]
		public void FlyoutGroupSyncDoesNotRetainTabsAfterCollectionSubscriberThrows()
		{
			var shell = new TestShell();
			var tabs = ExpandAndRemoveFlyoutGroup(shell);
			GC.Collect();
			GC.WaitForPendingFinalizers();
			GC.Collect();
			Assert.All(tabs, tab => Assert.False(tab.IsAlive));
			GC.KeepAlive(shell);
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		WeakReference[] ExpandAndRemoveFlyoutGroup(TestShell shell)
		{
			var first = CreateShellItem<FlyoutItem>();
			first.FlyoutDisplayOptions = FlyoutDisplayOptions.AsMultipleItems;
			shell.Items.Add(first);
			var item = CreateShellItem<FlyoutItem>();
			for (int i = 1; i < 10; i++)
				item.Items.Add(CreateShellSection<Tab>());
			shell.Items.Add(item);
			var groups = (IList)shell.FlyoutItems;
			var group = (INotifyCollectionChanged)groups[1];
			var tabs = item.Items.Select(tab => new WeakReference(tab)).ToArray();
			var error = new InvalidOperationException("Collection subscriber failed");
			NotifyCollectionChangedEventHandler throwsOnRemove = (_, e) =>
			{
				if (e.Action == NotifyCollectionChangedAction.Remove)
					throw error;
			};
			group.CollectionChanged += throwsOnRemove;
			Assert.Same(error, Assert.Throws<InvalidOperationException>(
				() => item.FlyoutDisplayOptions = FlyoutDisplayOptions.AsMultipleItems));
			group.CollectionChanged -= throwsOnRemove;
			Assert.True(shell.Items.Remove(item));
			Assert.Single(groups);
			return tabs;
		}

		[Fact]
		public void FlyoutItemsAreCurrentWhenFirstObservedAfterChanges()
		{
			var shell = new TestShell();
			var items = new List<ShellItem>();
			for (int i = 0; i < 4; i++)
			{
				var item = CreateShellItem<FlyoutItem>();
				items.Add(item);
				shell.Items.Add(item);
			}

			shell.Items.Remove(items[1]);
			Shell.SetFlyoutItemIsVisible(items[2], false);

			Assert.Equal(new Element[] { items[0], items[3] }, shell.GenerateTestFlyoutItems()[0]);
			Assert.Equal(new Element[] { items[0], items[3] }, shell.Controller.GenerateFlyoutGrouping()[0]);

			int changedCount = 0;
			shell.Controller.FlyoutItemsChanged += (_, _) => changedCount++;
			Shell.SetFlyoutItemIsVisible(items[2], true);

			Assert.Equal(1, changedCount);
			Assert.Equal(new Element[] { items[0], items[2], items[3] }, shell.GenerateTestFlyoutItems()[0]);
		}

		[Fact]
		public void FlyoutItemsChangedSubscriberSeesChangesMadeBeforeSubscribing()
		{
			var shell = new TestShell();
			var item1 = CreateShellItem<FlyoutItem>();
			var item2 = CreateShellItem<FlyoutItem>();
			shell.Items.Add(item1);

			int changedCount = 0;
			shell.Controller.FlyoutItemsChanged += (_, _) => changedCount++;
			Assert.Equal(new Element[] { item1 }, shell.Controller.GenerateFlyoutGrouping()[0]);

			shell.Items.Add(item2);

			Assert.Equal(1, changedCount);
			Assert.Equal(new Element[] { item1, item2 }, shell.Controller.GenerateFlyoutGrouping()[0]);
		}

		MenuItem CreateNonVisibleMenuItem()
		{
			MenuItem item = new MenuItem();
			Shell.SetFlyoutItemIsVisible(item, false);
			return item;
		}
	}
}
