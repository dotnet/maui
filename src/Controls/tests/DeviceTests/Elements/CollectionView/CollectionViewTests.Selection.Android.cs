using System.Linq;
using System.Threading.Tasks;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Handlers.Items;
using Xunit;

namespace Microsoft.Maui.DeviceTests
{
	public partial class CollectionViewTests
	{
		[Fact]
		public async Task ItemBoundAgainWithoutRecycleIsSelectedByOneTap()
		{
			SetupBuilder();

			var collectionView = new CollectionView
			{
				HeightRequest = 300,
				SelectionMode = SelectionMode.Multiple,
				ItemsSource = Enumerable.Range(0, 20).Select(i => $"Item {i}").ToList(),
				ItemTemplate = new DataTemplate(() =>
				{
					var label = new Label { HeightRequest = 40 };
					label.SetBinding(Label.TextProperty, ".");
					return label;
				})
			};
			var frame = collectionView.Frame;

			await CreateHandlerAndAddToWindow<CollectionViewHandler>(collectionView, async handler =>
			{
				await WaitForUIUpdate(frame, collectionView);

				var recyclerView = handler.PlatformView;
				var holder = Assert.IsAssignableFrom<SelectableViewHolder>(recyclerView.FindViewHolderForAdapterPosition(0));
				recyclerView.GetAdapter()!.BindViewHolder(holder, 0);

				holder.ItemView.PerformClick();

				Assert.Equal(new object[] { "Item 0" }, collectionView.SelectedItems);
			});
		}
	}
}
