#nullable enable
using System.Collections.Specialized;
using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests
{

	public class ToolbarItemTests
		: MenuItemTests
	{
		[Theory]
		[InlineData(new string?[] { null, null, null }, new bool[] { false, false, false })]
		[InlineData(new string?[] { "edit", "edit", "share", "edit", "Edit", null, null },
			new bool[] { false, false, true, true, true, true, false })]
		[InlineData(new string?[] { null, "", "", null },
			new bool[] { false, true, false, true })]
		public void OverflowSectionsSplitOnlyAtAdjacentGroupChanges(string?[] groups, bool[] expected)
		{
			var tracker = new ToolbarItemGroupTracker();
			var boundaries = new bool[groups.Length];
			for (int i = 0; i < groups.Length; i++)
				boundaries[i] = tracker.StartsNewGroup(groups[i]);

			Assert.Equal(expected, boundaries);
		}

		[Fact]
		public void BoundGroupChangesWithoutRemovingItem()
		{
			var source = new Entry { Text = "edit" };
			var item = new ToolbarItem { Order = ToolbarItemOrder.Secondary };
			var page = new ContentPage { BindingContext = source, ToolbarItems = { item } };
			var collection = (INotifyCollectionChanged)page.ToolbarItems;
			var collectionChanges = 0;
			var groupChanges = 0;
			collection.CollectionChanged += (_, _) => collectionChanges++;
			item.PropertyChanged += (_, e) =>
			{
				if (e.PropertyName == nameof(ToolbarItem.Group))
					groupChanges++;
			};

			item.SetBinding(ToolbarItem.GroupProperty, nameof(Entry.Text));
			Assert.Equal("edit", item.Group);

			source.Text = "share";
			Assert.Equal("share", item.Group);
			source.Text = null;
			Assert.Null(item.Group);
			source.Text = "";
			Assert.Equal("", item.Group);

			Assert.Equal(4, groupChanges);
			Assert.Same(item, Assert.Single(page.ToolbarItems));
			Assert.Same(page, item.Parent);
			Assert.Equal(0, collectionChanges);
		}

		[Fact]
		public void BoundVisibilityChangesWithoutRemovingItem()
		{
			var source = new Switch();
			var item = new ToolbarItem();
			var page = new ContentPage { BindingContext = source, ToolbarItems = { item } };
			var collection = (INotifyCollectionChanged)page.ToolbarItems;
			var collectionChanges = 0;
			collection.CollectionChanged += (_, _) => collectionChanges++;

			Assert.True(item.IsVisible);
			item.SetBinding(ToolbarItem.IsVisibleProperty, nameof(Switch.IsToggled));
			Assert.False(item.IsVisible);

			source.IsToggled = true;
			Assert.True(item.IsVisible);
			source.IsToggled = false;
			Assert.False(item.IsVisible);
			source.IsToggled = true;
			Assert.True(item.IsVisible);

			Assert.Same(item, Assert.Single(page.ToolbarItems));
			Assert.Same(page, item.Parent);
			Assert.Same(source, item.BindingContext);
			Assert.Equal(0, collectionChanges);
		}
	}
}