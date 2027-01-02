#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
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

		[Fact]
		public void ClearDoesNotSearchLogicalChildrenForEachChild()
		{
			const int count = 1000;
			var layout = new VerticalStackLayout();
			var equalsCalls = new int[1];
			for (int i = 0; i < count; i++)
				layout.Add(new EqualsCountingLabel(equalsCalls));

			equalsCalls[0] = 0;
			layout.Clear();

			Assert.Empty(layout);
			Assert.Empty(((IElementController)layout).LogicalChildren);
			// A search per child would compare about count * count / 2 times.
			Assert.True(equalsCalls[0] <= count, $"Equals was called {equalsCalls[0]} times");
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void ClearRaisesRemovalEventsFromLastToFirst(bool insertAtStart)
		{
			const int count = 50;
			var layout = new IndexRecordingLayout();
			var children = new List<Label>();
			for (int i = 0; i < count; i++)
			{
				var child = new Label();
				children.Add(child);
				if (insertAtStart)
					layout.Insert(0, child);
				else
					layout.Add(child);
			}

			if (insertAtStart)
				children.Reverse();

			var events = new List<string>();
			layout.Removed = (child, index) => events.Add($"removed {children.IndexOf((Label)child)} {index}");
			layout.ChildRemoved += (_, e) => events.Add($"child {children.IndexOf((Label)e.Element)}");
			layout.DescendantRemoved += (_, e) => events.Add($"descendant {children.IndexOf((Label)e.Element)}");

			layout.Clear();

			var expected = new List<string>();
			for (int i = count - 1; i >= 0; i--)
			{
				expected.Add($"child {i}");
				expected.Add($"descendant {i}");
				expected.Add($"removed {i} {i}");
			}

			Assert.Equal(expected, events);
			Assert.All(children, child => Assert.Null(child.Parent));
		}

		[Fact]
		public void ResourceChangedDuringClearReachesOnlyRemainingChildren()
		{
			const int count = 50;
			var layout = new IndexRecordingLayout();
			layout.Resources["size"] = 10.0;
			var children = new List<Label>();
			for (int i = 0; i < count; i++)
			{
				var child = new Label();
				child.SetDynamicResource(Label.FontSizeProperty, "size");
				children.Add(child);
				layout.Add(child);
			}

			Label readded = null!;
			layout.Removed = (child, index) =>
			{
				if (index == 10)
				{
					readded = (Label)child;
					readded.Parent = layout;
				}
				else if (index == 20)
				{
					layout.Resources["size"] = 20.0;
				}
			};

			layout.Clear();
			layout.Resources["size"] = 30.0;

			for (int i = 0; i < count; i++)
			{
				var expected = children[i] == readded ? 30.0 : i < 20 ? 20.0 : 10.0;
				Assert.Equal(expected, children[i].FontSize);
			}
		}

		[Fact]
		public void ResourceChangedDuringClearReachesLastChildAfterReentrantDetach()
		{
			var layout = new IndexRecordingLayout();
			layout.Resources["size"] = 10.0;
			var children = new Label[50];
			for (int i = 0; i < children.Length; i++)
			{
				var child = new Label();
				child.SetDynamicResource(Label.FontSizeProperty, "size");
				children[i] = child;
				layout.Add(child);
			}

			bool reentered = false;
			children[^1].ParentChanging += (_, args) =>
			{
				if (args.NewParent is null && !reentered)
				{
					reentered = true;
					children[^1].Parent = null;
				}
			};
			layout.Removed = (_, index) =>
			{
				if (index == 1)
				{
					Assert.Same(layout, children[0].Parent);
					layout.Resources["size"] = 20.0;
				}
			};

			layout.Clear();

			Assert.True(reentered);
			Assert.Equal(20.0, children[0].FontSize);
			Assert.Equal(10.0, children[1].FontSize);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void ResourceNotificationSnapshotExcludesDetachedListenersWhenDeferralEnds(bool legacyNotification)
		{
			var layout = new IndexRecordingLayout();
			layout.Resources["size"] = 10.0;
			var children = new Label[50];
			for (int i = 0; i < children.Length; i++)
			{
				var child = children[i] = new Label();
				child.SetDynamicResource(Label.FontSizeProperty, "size");
				layout.Add(child);
			}

			var added = new Label();
			children[0].PropertyChanged += (_, args) =>
			{
				if (args.PropertyName == nameof(Label.FontSize) && children[0].FontSize == 20)
					layout.Add(added);
			};
			layout.Removed = (_, index) =>
			{
				if (index != 20)
					return;

				if (legacyNotification)
					layout.OnResourcesChanged(new[] { new KeyValuePair<string, object>("size", 20.0) });
				else
					layout.Resources["size"] = 20.0;
			};

			layout.Clear();

			Assert.Same(added, Assert.Single(layout));
			for (int i = 0; i < children.Length; i++)
				Assert.Equal(i < 20 ? 20.0 : 10.0, children[i].FontSize);
		}

		[Fact]
		public void ClearHandlesChildAddedByEventHandler()
		{
			const int count = 50;
			var layout = new IndexRecordingLayout();
			var children = new List<Label>();
			for (int i = 0; i < count; i++)
			{
				var child = new Label { ZIndex = i % 2 };
				children.Add(child);
				layout.Add(child);
			}

			var added = new Label { ZIndex = 1 };
			var removed = new List<(int Child, int Index)>();
			layout.Removed = (child, index) =>
			{
				removed.Add((children.IndexOf((Label)child), index));
				if (index == 40)
					layout.Add(added);
			};

			layout.Clear();

			var expected = new List<(int Child, int Index)>();
			for (int i = count - 1; i >= 0; i--)
				expected.Add((i, i));

			Assert.Equal(expected, removed);
			Assert.Equal(new IView[] { added }, layout.ToArray());
			Assert.Equal(new Element[] { added }, ((IElementController)layout).LogicalChildren.ToArray());
			Assert.Same(layout, added.Parent);
			Assert.All(children, child => Assert.Null(child.Parent));

			var defaultChild = new Label();
			layout.Add(defaultChild);
			Assert.Equal(new IView[] { defaultChild, added }, layout.OrderByZIndex());
			added.ZIndex = 0;
			Assert.True(((IZIndexTrackingLayout)layout).AllChildrenHaveDefaultZIndex);
		}

		[Fact]
		public void ClearDoesNotAllocatePerChild()
		{
			const int count = 1000;
			var layout = new VerticalStackLayout();
			var children = new Label[count];
			for (int i = 0; i < count; i++)
				children[i] = new Label();

			// Other tests can leave MAUI diagnostics enabled, which allocates event args per removed child.
			const string diagnosticsSwitch = "Microsoft.Maui.RuntimeFeature.EnableMauiDiagnostics";
			var diagnosticsWasEnabled = RuntimeFeature.EnableMauiDiagnostics;
			AppContext.SetSwitch(diagnosticsSwitch, false);
			try
			{
				// The first Clear may allocate caches that later Clears reuse.
				foreach (var child in children)
					layout.Add(child);
				layout.Clear();

				foreach (var child in children)
					layout.Add(child);

				var before = GC.GetAllocatedBytesForCurrentThread();
				layout.Clear();
				var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

				Assert.Empty(layout);
				Assert.True(allocated < count, $"Clear allocated {allocated} bytes");
			}
			finally
			{
				AppContext.SetSwitch(diagnosticsSwitch, diagnosticsWasEnabled);
			}
		}

		[Fact]
		public void ClearRemovesChildAddedTwice()
		{
			var layout = new IndexRecordingLayout();
			var children = new List<Label>();
			for (int i = 0; i < 50; i++)
			{
				var child = new Label();
				children.Add(child);
				layout.Add(child);
			}

			var duplicate = children[10];
			layout.Add(duplicate);

			var removed = new List<(Element Child, int Index)>();
			layout.Removed = (child, index) => removed.Add((child, index));

			layout.Clear();

			Assert.Empty(layout);
			Assert.Empty(((IElementController)layout).LogicalChildren);
			Assert.Equal(51, removed.Count);
			// IndexOf finds the first occurrence of the duplicate when its last entry is removed.
			Assert.Equal((duplicate, 10), removed[0]);
			Assert.All(children, child => Assert.Null(child.Parent));
		}

		class IndexRecordingLayout : VerticalStackLayout
		{
			public Action<Element, int>? Removed { get; set; }

			protected override void OnChildRemoved(Element child, int oldLogicalIndex)
			{
				base.OnChildRemoved(child, oldLogicalIndex);
				Removed?.Invoke(child, oldLogicalIndex);
			}
		}

		class EqualsCountingLabel : Label
		{
			readonly int[] _equalsCalls;

			public EqualsCountingLabel(int[] equalsCalls) => _equalsCalls = equalsCalls;

			public override bool Equals(object? obj)
			{
				_equalsCalls[0]++;
				return base.Equals(obj);
			}

			public override int GetHashCode() => base.GetHashCode();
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

		[Theory]
		[InlineData(typeof(Grid), false)]
		[InlineData(typeof(Grid), true)]
		[InlineData(typeof(AbsoluteLayout), false)]
		[InlineData(typeof(AbsoluteLayout), true)]
		[InlineData(typeof(FlexLayout), false)]
		[InlineData(typeof(FlexLayout), true)]
		public void ChildInfoRejectsInvalidViews(Type layoutType, bool hasNonBindableChild)
		{
			var layout = (Layout)Activator.CreateInstance(layoutType)!;
			if (layout is FlexLayout)
				new Grid().Add(layout); // FlexLayout initializes its flex tree when parented.

			if (hasNonBindableChild)
				layout.Add(Substitute.For<IView>());

			IView nullView = null!;
			var missingView = Substitute.For<IView>();
			switch (layout)
			{
				case Grid grid:
					Assert.Throws<ArgumentNullException>("key", () => grid.GetRow(nullView));
					Assert.Throws<ArgumentNullException>("key", () => grid.SetRow(nullView, 2));
					Assert.Throws<KeyNotFoundException>(() => grid.GetRow(missingView));
					break;
				case AbsoluteLayout absoluteLayout:
					Assert.Throws<ArgumentNullException>("key", () => absoluteLayout.GetLayoutFlags(nullView));
					Assert.Throws<ArgumentNullException>("key", () => absoluteLayout.SetLayoutFlags(nullView, AbsoluteLayoutFlags.All));
					Assert.Throws<KeyNotFoundException>(() => absoluteLayout.GetLayoutFlags(missingView));
					break;
				case FlexLayout flexLayout:
					Assert.Throws<ArgumentNullException>("key", () => flexLayout.GetOrder(nullView));
					Assert.Throws<ArgumentNullException>("key", () => flexLayout.SetOrder(nullView, 3));
					Assert.Throws<KeyNotFoundException>(() => flexLayout.GetOrder(missingView));
					break;
			}
		}

		[Theory]
		[InlineData(typeof(Grid))]
		[InlineData(typeof(AbsoluteLayout))]
		[InlineData(typeof(FlexLayout))]
		public void NonBindableChildInfoIsCreatedOnlyForNonBindableChildren(Type layoutType)
		{
			var layout = (Layout)Activator.CreateInstance(layoutType)!;
			var field = layoutType.GetField("_viewInfo", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;

			var child0 = new Button();
			var child1 = new Label();
			layout.Add(child0);
			layout.Insert(0, child1);
			layout[1] = new Button();
			layout.RemoveAt(0);
			layout.Clear();

			Assert.Null(field.GetValue(layout));

			var view = Substitute.For<IView>();
			layout.Add(view);

			Assert.NotNull(field.GetValue(layout));

			switch (layout)
			{
				case Grid grid:
					grid.SetRow(view, 2);
					Assert.Equal(2, grid.GetRow(view));
					break;
				case AbsoluteLayout absoluteLayout:
					absoluteLayout.SetLayoutFlags(view, AbsoluteLayoutFlags.All);
					Assert.Equal(AbsoluteLayoutFlags.All, absoluteLayout.GetLayoutFlags(view));
					break;
				case FlexLayout flexLayout:
					flexLayout.SetOrder(view, 3);
					Assert.Equal(3, flexLayout.GetOrder(view));
					break;
			}

			layout.Remove(view);
			layout.Clear();
		}
	}
}
