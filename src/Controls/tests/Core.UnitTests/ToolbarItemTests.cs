using System.Collections.Specialized;
using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests
{

	public class ToolbarItemTests
		: MenuItemTests
	{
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