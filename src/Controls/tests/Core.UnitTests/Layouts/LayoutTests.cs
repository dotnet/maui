#nullable enable
using System;
using System.Collections.Generic;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Layouts;
using NSubstitute;
using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests.Layouts
{
	[Category("Layout")]
	public class LayoutTests : BaseTestFixture
	{
		[Fact]
		public void UsingIndexUpdatesParent()
		{
			var layout = new VerticalStackLayout();

			var child0 = new Button();
			var child1 = new Button();

			Assert.Null(child0.Parent);
			Assert.Null(child1.Parent);

			layout.Add(child0);

			Assert.Equal(layout, child0.Parent);
			Assert.Null(child1.Parent);

			layout[0] = child1;

			Assert.Null(child0.Parent);
			Assert.Equal(layout, child1.Parent);
		}

		[Fact]
		public void InsertAfterNonElementKeepsLogicalChildrenInViewOrder()
		{
			var layout = new VerticalStackLayout();
			var coreView = Substitute.For<IView>();
			var first = new Label();
			var inserted = new Label();
			var handler = Substitute.For<ILayoutHandler>();
			layout.Handler = handler;
			layout.Add(coreView);
			layout.Add(first);

			layout.Insert(1, inserted);

			Assert.Equal(new IView[] { coreView, inserted, first }, layout.Children);
			Assert.Equal(new IVisualTreeElement[] { inserted, first }, ((IVisualTreeElement)layout).GetVisualChildren());
			Assert.Same(layout, inserted.Parent);
			handler.Received().Invoke(nameof(ILayoutHandler.Insert),
				Arg.Is<LayoutHandlerUpdate>(update => update.Index == 1 && update.View == inserted));
		}

		[Fact]
		public void InsertAtEndAfterNonElementsDoesNotThrow()
		{
			var layout = new VerticalStackLayout();
			var first = new Label();
			var inserted = new Label();
			layout.Add(first);
			layout.Add(Substitute.For<IView>());
			layout.Add(Substitute.For<IView>());

			layout.Insert(3, inserted);

			Assert.Equal(new IVisualTreeElement[] { first, inserted }, ((IVisualTreeElement)layout).GetVisualChildren());
			Assert.Same(layout, inserted.Parent);
		}

		[Theory]
		[InlineData(true)]
		[InlineData(false)]
		public void ReplacingViewAfterNonElementKeepsLogicalChildrenInViewOrder(bool replaceElement)
		{
			var layout = new VerticalStackLayout();
			var old = new Label();
			var last = new Label();
			var replacement = new Label();
			layout.Add(Substitute.For<IView>());
			layout.Add(replaceElement ? old : Substitute.For<IView>());
			layout.Add(last);

			layout[1] = replacement;

			Assert.Equal(new IVisualTreeElement[] { replacement, last }, ((IVisualTreeElement)layout).GetVisualChildren());
			Assert.Null(old.Parent);
			Assert.Same(layout, replacement.Parent);
		}

		[Fact]
		public void InsertPreservesLogicalOnlyChildrenWhenPossible()
		{
			var layout = new VerticalStackLayout();
			var standIn = new Label();
			var first = new Label();
			var inserted = new Label();
			layout.Add(Substitute.For<IView>());
			layout.AddLogicalChild(standIn);
			layout.Add(first);

			layout.Insert(1, inserted);

			Assert.Equal(new IVisualTreeElement[] { standIn, inserted, first }, ((IVisualTreeElement)layout).GetVisualChildren());
		}

		[Fact]
		public void InsertAfterElementAccountsForEarlierLogicalOnlyChildren()
		{
			var layout = new VerticalStackLayout();
			var logicalOnly1 = new Label();
			var logicalOnly2 = new Label();
			var first = new Label();
			var last = new Label();
			var inserted = new Label();
			layout.AddLogicalChild(logicalOnly1);
			layout.AddLogicalChild(logicalOnly2);
			layout.Add(first);
			layout.Add(Substitute.For<IView>());
			layout.Add(last);

			layout.Insert(2, inserted);

			Assert.Equal(new IVisualTreeElement[] { logicalOnly1, logicalOnly2, first, inserted, last },
				((IVisualTreeElement)layout).GetVisualChildren());
		}

		[Fact]
		public void ClearUpdatesParent()
		{
			var layout = new VerticalStackLayout();

			var child0 = new Button();
			var child1 = new Button();

			layout.Add(child0);
			layout.Add(child1);

			Assert.Equal(layout, child0.Parent);
			Assert.Equal(layout, child1.Parent);

			layout.Clear();

			Assert.Null(child0.Parent);
			Assert.Null(child1.Parent);
		}

		[Theory]
		[InlineData(typeof(VerticalStackLayout))]
		[InlineData(typeof(HorizontalStackLayout))]
		[InlineData(typeof(Grid))]
		[InlineData(typeof(StackLayout))]
		public void AddCallsCorrectHandlerMethod(Type TLayout)
		{
			var layout = CreateLayout(TLayout);
			var handler = Substitute.For<ILayoutHandler>();
			layout.Handler = handler;

			var child0 = new Button();
			layout.Add(child0);

			var command = Arg.Is(nameof(ILayoutHandler.Add));
			var args = Arg.Is<LayoutHandlerUpdate>(lhu => lhu.Index == 0 && lhu.View == child0);

			handler.Received().Invoke(command, args);
		}

		[Theory]
		[InlineData(typeof(VerticalStackLayout))]
		[InlineData(typeof(HorizontalStackLayout))]
		[InlineData(typeof(Grid))]
		[InlineData(typeof(StackLayout))]
		public void RemoveCallsCorrectHandlerMethod(Type TLayout)
		{
			var layout = CreateLayout(TLayout);
			var handler = Substitute.For<ILayoutHandler>();
			layout.Handler = handler;

			var child0 = new Button();
			layout.Add(child0);
			layout.Remove(child0);

			var command = Arg.Is(nameof(ILayoutHandler.Remove));
			var args = Arg.Is<LayoutHandlerUpdate>(lhu => lhu.Index == 0 && lhu.View == child0);

			handler.Received().Invoke(command, args);
		}

		[Theory]
		[InlineData(typeof(VerticalStackLayout))]
		[InlineData(typeof(HorizontalStackLayout))]
		[InlineData(typeof(Grid))]
		[InlineData(typeof(StackLayout))]
		public void InsertCallsCorrectHandlerMethod(Type TLayout)
		{
			var events = new List<(string Name, LayoutHandlerUpdate? Args)>();

			var layout = CreateLayout(TLayout);
			var handler = Substitute.For<ILayoutHandler>();
			layout.Handler = handler;

			var child0 = new Button();
			var child1 = new Button();
			var child2 = new Button();

			layout.Add(child0);
			layout.Add(child2);
			layout.Insert(1, child1);

			var command = Arg.Is(nameof(ILayoutHandler.Insert));
			var args = Arg.Is<LayoutHandlerUpdate>(lhu => lhu.Index == 1 && lhu.View == child1);

			handler.Received().Invoke(command, args);
		}

		static Layout CreateLayout(Type TLayout)
		{
			var layout = (Layout)Activator.CreateInstance(TLayout)!;
			return layout;
		}

		IMauiContext SetupContext(ILayoutManagerFactory layoutManagerFactory)
		{
			var services = Substitute.For<IServiceProvider>();
			services.GetService(typeof(ILayoutManagerFactory)).Returns(layoutManagerFactory);
			var context = Substitute.For<IMauiContext>();
			context.Services.Returns(services);

			return context;
		}

		class AlternateLayoutManager : ILayoutManager
		{
			readonly double _width;
			readonly double _height;

			public AlternateLayoutManager(double width, double height)
			{
				_width = width;
				_height = height;
			}

			public Size ArrangeChildren(Rect bounds)
			{
				throw new NotImplementedException();
			}

			public Size Measure(double widthConstraint, double heightConstraint)
			{
				return new Size(_width, _height);
			}
		}

		[Fact]
		public void CanUseFactoryForAlternateManager()
		{
			var layoutManagerFactory = Substitute.For<Controls.ILayoutManagerFactory>();
			layoutManagerFactory.CreateLayoutManager(Arg.Any<Layout>()).Returns(new AlternateLayoutManager(8765, 4321));

			var context = SetupContext(layoutManagerFactory);

			var handler = Substitute.For<IViewHandler>();
			handler.MauiContext.Returns(context);

			var layout = new Grid
			{
				Handler = handler
			};

			var result = layout.CrossPlatformMeasure(100, 100);

			Assert.Equal(8765, result.Width);
			Assert.Equal(4321, result.Height);
		}

		[Theory]
		[InlineData(false, true, false, false)]
		[InlineData(false, false, false, null)]
		[InlineData(false, true, true, null)]
		[InlineData(true, true, false, true)]
		[InlineData(true, false, false, null)]
		[InlineData(true, true, true, null)]
		public void StackReportsStandardOrientationOnlyForItsExactManagerType(
			bool horizontal, bool managerOwnsStack, bool useDerivedManager, bool? expectedOrientation)
		{
			StackBase stack = horizontal ? new HorizontalStackLayout() : new VerticalStackLayout();
			StackBase managerStack = managerOwnsStack ? stack : horizontal ? new HorizontalStackLayout() : new VerticalStackLayout();
			ILayoutManager manager = (horizontal, useDerivedManager) switch
			{
				(true, true) => new DerivedHorizontalStackLayoutManager(managerStack),
				(true, false) => new HorizontalStackLayoutManager(managerStack),
				(false, true) => new DerivedVerticalStackLayoutManager(managerStack),
				_ => new VerticalStackLayoutManager(managerStack)
			};
			var factory = Substitute.For<ILayoutManagerFactory>();
			factory.CreateLayoutManager(stack).Returns(manager);
			var context = SetupContext(factory);

			var handler = Substitute.For<IViewHandler>();
			handler.MauiContext.Returns(context);
			stack.Handler = handler;
			stack.CrossPlatformArrange(new Rect(0, 0, 80, 80));

			Assert.Equal(expectedOrientation, ((IStackLayoutOrientation)stack).IsHorizontal);
		}

		[Theory]
		[InlineData(false, true, false, false)]
		[InlineData(false, false, false, null)]
		[InlineData(false, true, true, null)]
		[InlineData(true, true, false, true)]
		[InlineData(true, false, false, null)]
		[InlineData(true, true, true, null)]
		public void LegacyStackReportsOrientationOnlyForItsOwnExactManagerType(
			bool horizontal, bool managerOwnsStack, bool useDerivedManager, bool? expectedOrientation)
		{
			var stack = new StackLayout { Orientation = horizontal ? StackOrientation.Horizontal : StackOrientation.Vertical };
			var managerStack = managerOwnsStack ? stack : new StackLayout { Orientation = stack.Orientation };
			var factory = Substitute.For<ILayoutManagerFactory>();
			factory.CreateLayoutManager(stack).Returns(useDerivedManager
				? new DerivedLegacyStackLayoutManager(managerStack)
				: new Controls.StackLayoutManager(managerStack));
			var context = SetupContext(factory);
			var handler = Substitute.For<IViewHandler>();
			handler.MauiContext.Returns(context);
			stack.Handler = handler;
			stack.CrossPlatformArrange(new Rect(0, 0, 80, 80));

			Assert.Equal(expectedOrientation, ((IStackLayoutOrientation)stack).IsHorizontal);
		}

		sealed class DerivedLegacyStackLayoutManager(StackLayout stack) : Controls.StackLayoutManager(stack)
		{
		}

		sealed class DerivedVerticalStackLayoutManager(StackBase stack) : VerticalStackLayoutManager(stack)
		{
		}

		sealed class DerivedHorizontalStackLayoutManager(StackBase stack) : HorizontalStackLayoutManager(stack)
		{
		}

		class NullLayoutManagerFactory : Controls.ILayoutManagerFactory
		{
			public ILayoutManager? CreateLayoutManager(Layout layout)
			{
				return null;
			}
		}

		[Fact]
		public void FactoryCanPuntAndUseOriginalType()
		{
			var layoutManagerFactory = new NullLayoutManagerFactory();
			var context = SetupContext(layoutManagerFactory);

			var handler = Substitute.For<IViewHandler>();
			handler.MauiContext.Returns(context);

			var layout = new VerticalStackLayout();
			layout.Handler = handler;

			var view = new Label { Text = "a", WidthRequest = 100, HeightRequest = 100 };
			layout.Add(view);

			var result = layout.CrossPlatformMeasure(100, 100);

			Assert.Equal(0, result.Width);
			Assert.Equal(0, result.Height);
		}

		class ChoosyLayoutManagerFactory : Controls.ILayoutManagerFactory
		{
			public ILayoutManager? CreateLayoutManager(Layout layout)
			{
				if (layout is AbsoluteLayout)
				{
					return new AlternateLayoutManager(1234, 1234);
				}

				return new AlternateLayoutManager(4567, 4567);
			}
		}

		[Fact]
		public void FactoryCanCustomizeBasedOnLayoutType()
		{
			var layoutManagerFactory = new ChoosyLayoutManagerFactory();
			var context = SetupContext(layoutManagerFactory);

			var handler = Substitute.For<IViewHandler>();
			handler.MauiContext.Returns(context);

			var absLayout = new AbsoluteLayout
			{
				Handler = handler
			};

			var view = new Label { Text = "a", WidthRequest = 100, HeightRequest = 100 };
			absLayout.Add(view);

			var absResult = absLayout.CrossPlatformMeasure(100, 100);

			Assert.Equal(1234, absResult.Width);
			Assert.Equal(1234, absResult.Height);

			var vsl = new VerticalStackLayout
			{
				Handler = handler // Obviously this wouldn't be okay in a real app, but it works well enough for this test
			};

			var vslResult = vsl.CrossPlatformMeasure(100, 100);

			Assert.Equal(4567, vslResult.Width);
			Assert.Equal(4567, vslResult.Height);
		}
	}
}
