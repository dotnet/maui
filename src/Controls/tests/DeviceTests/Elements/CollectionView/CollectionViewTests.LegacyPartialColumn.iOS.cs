using System;
using System.Linq;
using System.Threading.Tasks;
using Foundation;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Handlers.Items;
using Microsoft.Maui.Hosting;
using UIKit;
using Xunit;
using static Microsoft.Maui.DeviceTests.AssertHelpers;

namespace Microsoft.Maui.DeviceTests
{
	public partial class CollectionViewTests
	{
#pragma warning disable CS0618 // This test intentionally covers the legacy handler.
		[Theory]
		[InlineData(100, FlowDirection.LeftToRight)]
		[InlineData(1000, FlowDirection.LeftToRight)]
		[InlineData(101, FlowDirection.RightToLeft)]
		public async Task LegacyHorizontalGridDisplaysPartialLastColumn(int count, FlowDirection direction)
		{
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				RegisterCommonHandlers(handlers);
				handlers.AddHandler<CollectionView, CollectionViewHandler>();
			}));

			const int span = 3;
			const int itemWidth = 80;
			var collectionView = new CollectionView
			{
				WidthRequest = 300,
				HeightRequest = 180,
				FlowDirection = direction,
				ItemsSource = Enumerable.Range(0, count).ToArray(),
				ItemsLayout = new GridItemsLayout(span, ItemsLayoutOrientation.Horizontal),
				ItemSizingStrategy = ItemSizingStrategy.MeasureAllItems,
				ItemTemplate = new DataTemplate(() =>
				{
					var label = new Label { WidthRequest = itemWidth };
					label.SetBinding(Label.TextProperty, ".");
					return label;
				})
			};

			await CreateHandlerAndAddToWindow<CollectionViewHandler>(collectionView, async handler =>
			{
				var native = handler.Controller.CollectionView;
				var layout = Assert.IsType<GridViewLayout>(native.CollectionViewLayout);
				if (direction == FlowDirection.RightToLeft)
				{
					// Exercise UIKit's mirrored grid even when the test host uses an LTR locale.
					native.SemanticContentAttribute = UISemanticContentAttribute.ForceRightToLeft;
					layout.InvalidateLayout();
					native.LayoutIfNeeded();
				}

				await AssertEventually(() => !layout.EstimatedItemSize.IsEmpty &&
					native.Bounds.Width > 0 && native.ContentSize.Width > 2 * native.Bounds.Width);
				Assert.Equal(direction == FlowDirection.RightToLeft ? UIUserInterfaceLayoutDirection.RightToLeft : UIUserInterfaceLayoutDirection.LeftToRight,
					native.EffectiveUserInterfaceLayoutDirection);

				if (direction == FlowDirection.LeftToRight)
				{
					var viewport = native.Bounds;
					var maxVisibleColumns = (int)Math.Ceiling((double)viewport.Width / itemWidth) + 2;
					Assert.InRange(layout.LayoutAttributesForElementsInRect(viewport).Length, 1, maxVisibleColumns * span);
				}

				Assert.Null(native.CellForItem(NSIndexPath.FromItemSection(count - 1, 0)));
				collectionView.ScrollTo(count - 1, position: ScrollToPosition.MakeVisible, animate: false);

				await AssertEventually(() =>
				{
					for (var index = count - count % span; index < count; index++)
					{
						var cell = native.CellForItem(NSIndexPath.FromItemSection(index, 0));
						if (cell is null || !native.Bounds.IntersectsWith(cell.Frame))
							return false;
					}

					return true;
				}, timeout: 5000, message: "Every item in the partial last column should be visible after scrolling to the last item.");
			});
		}
#pragma warning restore CS0618
	}
}
