using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests
{
	public class IndicatorViewTests : BaseTestFixture
	{
		[Fact]
		public void IIndicatorViewIndicatorsShapeIsReusedUntilShapeChanges()
		{
			var indicatorView = new IndicatorView();
			IIndicatorView view = indicatorView;

			var circle = Assert.IsType<Controls.Shapes.Ellipse>(view.IndicatorsShape);
			Assert.Same(circle, view.IndicatorsShape);
			Assert.True(view.IsCircleShape());

			indicatorView.IndicatorsShape = IndicatorShape.Square;
			var square = Assert.IsType<Controls.Shapes.Rectangle>(view.IndicatorsShape);
			Assert.Same(square, view.IndicatorsShape);
			Assert.False(view.IsCircleShape());

			indicatorView.IndicatorsShape = IndicatorShape.Circle;
			Assert.IsType<Controls.Shapes.Ellipse>(view.IndicatorsShape);
			Assert.True(view.IsCircleShape());
		}

		[Fact]
		public void IndicatorStackLayoutNoItems_ResetIndicators_ShouldHaveNoChildren()
		{
			// Arrange
			var indicatorView = new IndicatorView();
			var indicatorStackLayout = new IndicatorStackLayout(indicatorView);

			// Act
			indicatorStackLayout.ResetIndicators();

			// Assert
			Assert.Empty(indicatorStackLayout.Children);
		}

		[Fact]
		public void IndicatorStackLayoutWithItems_ResetIndicators_ShouldBindChildren()
		{
			// Arrange
			var indicatorView = new IndicatorView() { ItemsSource = new List<string> { "item1", "item2" } };
			var indicatorStackLayout = new IndicatorStackLayout(indicatorView);

			// Act
			indicatorStackLayout.ResetIndicators();

			// Assert
			Assert.Equal(2, indicatorStackLayout.Children.Count);
		}

		[Theory]
		[InlineData(1, 2)]
		[InlineData(0, 2)]
		[InlineData(-2, 2)]
		public void IndicatorStackLayout_ResetIndicatorCount_ShouldBindChildren(int oldCount, int expected)
		{
			// Arrange
			var indicatorView = new IndicatorView() { ItemsSource = new List<string> { "item1", "item2" } };
			var indicatorStackLayout = new IndicatorStackLayout(indicatorView);
			Assert.Empty(indicatorStackLayout.Children);

			// Act
			indicatorStackLayout.ResetIndicatorCount(oldCount);

			// Assert
			Assert.Equal(expected, indicatorStackLayout.Children.Count);
		}

		[Fact]
		public void IndicatorLayout_ShouldBeRemovedWhenIndicatorTemplateIsNulled()
		{
			// Arrange
			var indicatorView = new IndicatorView() { ItemsSource = new List<string> { "item1", "item2" } };
			indicatorView.IndicatorTemplate = new DataTemplate();
			Assert.NotNull(indicatorView.IndicatorLayout);

			// Act
			indicatorView.IndicatorTemplate = null;

			//Assert
			Assert.Null(indicatorView.IndicatorLayout);
		}

		[Fact, Category(TestCategory.Memory)]
		public async Task IndicatorViewItemsSourceDoesNotLeak()
		{
			// A long-lived collection - e.g. a ViewModel's items that is also bound to a
			// CarouselView - must not keep every IndicatorView it was assigned to alive.
			var sharedItemsSource = new ObservableCollection<string> { "a", "b", "c" };

			var weakIndicatorView = CreateIndicatorView(sharedItemsSource);

			Assert.False(await weakIndicatorView.WaitForCollect(), "IndicatorView should not be alive!");
			GC.KeepAlive(sharedItemsSource);
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		static WeakReference CreateIndicatorView(ObservableCollection<string> itemsSource)
		{
			var indicatorView = new IndicatorView();
			indicatorView.ItemsSource = itemsSource;
			return new WeakReference(indicatorView);
		}

		[Fact, Category(TestCategory.Memory)]
		public async Task ReplacingIndicatorTemplateDoesNotLeakPreviousLayout()
		{
			var indicatorView = new IndicatorView();
			var weakLayout = ReplaceIndicatorTemplate(indicatorView);

			Assert.False(await weakLayout.WaitForCollect(), "The previous IndicatorStackLayout should not be alive!");
			GC.KeepAlive(indicatorView);
		}

		static WeakReference ReplaceIndicatorTemplate(IndicatorView indicatorView)
		{
			indicatorView.IndicatorTemplate = new DataTemplate();
			var oldLayout = Assert.IsType<IndicatorStackLayout>(indicatorView.IndicatorLayout);
			var weakLayout = new WeakReference(oldLayout);

			indicatorView.IndicatorTemplate = new DataTemplate();

			return weakLayout;
		}
	}
}
