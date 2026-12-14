using System;
using System.Transactions;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Layouts;
using NSubstitute;
using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests.Layouts
{
	[Category("Layout")]
	public class FlexLayoutTests : IDisposable
	{
		protected const string FlexLayout2Switch = "Microsoft.Maui.RuntimeFeature.IsFlexLayout2Enabled";
		readonly bool _previousFlexLayout2Enabled = RuntimeFeature.IsFlexLayout2Enabled;

		public FlexLayoutTests() => AppContext.SetSwitch(FlexLayout2Switch, false);

		public void Dispose() => AppContext.SetSwitch(FlexLayout2Switch, _previousFlexLayout2Enabled);

		protected virtual FlexLayout CreateLayout() => new FlexLayout();

		protected static FlexLayout CreateLegacyLayout()
		{
			bool previous = RuntimeFeature.IsFlexLayout2Enabled;
			AppContext.SetSwitch(FlexLayout2Switch, false);
			try
			{
				return new FlexLayout();
			}
			finally
			{
				AppContext.SetSwitch(FlexLayout2Switch, previous);
			}
		}

		[Fact]
		public void LegacyEngineIgnoresGaps()
		{
			var layout = CreateLegacyLayout();
			layout.AlignItems = FlexAlignItems.Start;
			var first = new FixedSizeLabel(20, 10);
			var second = new FixedSizeLabel(20, 10);
			layout.Add(first);
			layout.Add(second);
			new Grid().Add(layout);
			bool invalidated = false;
			layout.MeasureInvalidated += (_, _) => invalidated = true;

			layout.RowGap = 7;
			layout.ColumnGap = 5;

			Assert.False(invalidated);
			Assert.Equal(new Size(40, 10), layout.CrossPlatformMeasure(100, double.PositiveInfinity));
			Assert.Equal(20, layout.GetFlexFrame(second).X);
		}

		class TestImage : Image
		{
			public bool Passed { get; private set; }

			protected override Size MeasureOverride(double widthConstraint, double heightConstraint)
			{
				if (double.IsPositiveInfinity(widthConstraint) && double.IsPositiveInfinity(heightConstraint))
				{
					Passed = true;
				}

				return base.MeasureOverride(widthConstraint, heightConstraint);
			}
		}

		class TestLabel : Label
		{
			protected override Size MeasureOverride(double widthConstraint, double heightConstraint)
			{
				return new Size(150, 100);
			}
		}

		protected class FixedSizeLabel : Label
		{
			readonly double _width;
			readonly double _height;

			public FixedSizeLabel(double width, double height)
			{
				_width = width;
				_height = height;
			}

			protected override Size MeasureOverride(double widthConstraint, double heightConstraint)
			{
				return new Size(_width, _height);
			}
		}

		[Fact]
		public void FlexLayoutMeasuresImagesUnconstrained()
		{
			var root = new Grid();
			var flexLayout = CreateLayout() as IFlexLayout;
			var image = new TestImage();

			root.Add(flexLayout);
			flexLayout.Add(image as IView);

			flexLayout.CrossPlatformMeasure(1000, 1000);

			Assert.True(image.Passed, "Image should be measured unconstrained even if the FlexLayout is constrained.");
		}

		[Fact]
		public void FlexLayoutRecognizesVisibilityChange()
		{
			var root = new Grid();
			var flexLayout = CreateLayout() as IFlexLayout;
			var view = new TestLabel();
			var view2 = new TestLabel();

			root.Add(flexLayout);
			flexLayout.Add(view as IView);
			flexLayout.Add(view2 as IView);

			// Measure and arrange the layout while the first view is visible
			var measure = flexLayout.CrossPlatformMeasure(1000, 1000);
			flexLayout.CrossPlatformArrange(new Rect(Point.Zero, measure));

			// Keep track of where the second view is arranged
			var whenVisible = view2.Frame.X;

			// Change the visibility
			view.IsVisible = false;

			// Measure and arrange again
			measure = flexLayout.CrossPlatformMeasure(1000, 1000);
			flexLayout.CrossPlatformArrange(new Rect(Point.Zero, measure));

			var whenInvisible = view2.Frame.X;

			// The location of the second view should have changed
			// now that the first view is not visible
			Assert.True(whenInvisible != whenVisible);
		}

		/*
		 * These next two tests deal with unconstrained measure of FlexLayout. Be default, FL
		 * wants to stretch children across each axis. But you can't stretch things across infinity
		 * without it getting weird. So for _measurement_ purposes, we treat infinity as zero and 
		 * just give the children their desired size in the unconstrained direction. Otherwise, FL
		 * would just set their flex frame sizes to zero, which can either cause blanks or layout cycles,
		 * depending on the target platform.
		 */

		(IFlexLayout, IView) SetUpUnconstrainedTest(Action<FlexLayout> configure = null)
		{
			var root = new Grid(); // FlexLayout requires a parent, at least for now

			var controlsFlexLayout = CreateLayout();
			configure?.Invoke(controlsFlexLayout);

			var flexLayout = controlsFlexLayout as IFlexLayout;

			var view = CreateMeasuredCoreView(100, 100);

			root.Add(flexLayout);
			flexLayout.Add(view);

			return (flexLayout, view);
		}

		[Fact]
		public void UnconstrainedHeightChildrenHaveHeight()
		{
			(var flexLayout, var view) = SetUpUnconstrainedTest();

			_ = flexLayout.CrossPlatformMeasure(400, double.PositiveInfinity);

			var flexFrame = flexLayout.GetFlexFrame(view);

			Assert.Equal(100, flexFrame.Height);
		}

		[Fact]
		public void UnconstrainedWidthChildrenHaveWidth()
		{
			(var flexLayout, var view) = SetUpUnconstrainedTest();

			_ = flexLayout.CrossPlatformMeasure(double.PositiveInfinity, 400);

			var flexFrame = flexLayout.GetFlexFrame(view);

			Assert.Equal(100, flexFrame.Width);
		}

		[Fact]
		public void FlexLayoutPaddingShouldBeAppliedCorrectly_RowDirection()
		{
			// Arrange
			var padding = 16;
			var root = new Grid();
			var flexLayout = CreateLayout();
			flexLayout.Padding = padding;
			var view1 = new TestLabel();
			var view2 = new TestLabel();

			root.Add(flexLayout);
			flexLayout.Add(view1 as IView);
			flexLayout.Add(view2 as IView);

			// Act
			var measure = flexLayout.CrossPlatformMeasure(1000, 1000);
			flexLayout.CrossPlatformArrange(new Rect(Point.Zero, measure));

			var view1Frame = flexLayout.Children[0].Frame;
			var view2Frame = flexLayout.Children[1].Frame;

			var leftPadding = view1Frame.X;
			var topPadding = view1Frame.Y;
			var rightPadding = measure.Width - view2Frame.Right;
			var expectedView1Width = measure.Width - (leftPadding + rightPadding + view2.Width);
			var expectedView2Width = measure.Width - (leftPadding + rightPadding + view1.Width);

			// Assert
			Assert.Equal(padding, leftPadding);
			Assert.Equal(padding, rightPadding);
			Assert.Equal(padding, topPadding);
			Assert.Equal(expectedView1Width, view1Frame.Width);
			Assert.Equal(expectedView2Width, view2Frame.Width);
		}

		[Fact]
		public void FlexLayoutPaddingShouldBeAppliedCorrectly_ColumnDirection()
		{
			// Arrange
			var padding = 16;
			var root = new Grid();
			var flexLayout = CreateLayout();
			flexLayout.Padding = padding;
			flexLayout.Direction = FlexDirection.Column;
			var view1 = new TestLabel();
			var view2 = new TestLabel();

			root.Add(flexLayout);
			flexLayout.Add(view1 as IView);
			flexLayout.Add(view2 as IView);

			// Act
			var measure = flexLayout.CrossPlatformMeasure(1000, 1000);
			flexLayout.CrossPlatformArrange(new Rect(Point.Zero, measure));

			var view1Frame = flexLayout.Children[0].Frame;
			var view2Frame = flexLayout.Children[1].Frame;

			var bottomPadding = measure.Height - view2Frame.Bottom;
			var topPadding = view1Frame.Y;
			var expectedView1Height = measure.Height - (topPadding + bottomPadding + view2.Height);
			var expectedView2Height = measure.Height - (topPadding + bottomPadding + view1.Height);

			// Assert
			Assert.Equal(padding, bottomPadding);
			Assert.Equal(view2.Height, view2Frame.Height);
			Assert.Equal(expectedView1Height, view1Frame.Height);
			Assert.Equal(expectedView2Height, view2Frame.Height);
		}

		[Theory]
		[InlineData(double.PositiveInfinity, 400, FlexDirection.RowReverse)]
		[InlineData(double.PositiveInfinity, 400, FlexDirection.Row)]
		[InlineData(400, double.PositiveInfinity, FlexDirection.ColumnReverse)]
		[InlineData(400, double.PositiveInfinity, FlexDirection.Column)]
		public void UnconstrainedMeasureHonorsFlexDirection(double widthConstraint, double heightConstraint,
			FlexDirection flexDirection)
		{
			(var flexLayout, var view) = SetUpUnconstrainedTest((fl) => { fl.Direction = flexDirection; });

			_ = flexLayout.CrossPlatformMeasure(widthConstraint, heightConstraint);

			var flexFrame = flexLayout.GetFlexFrame(view);

			Assert.Equal(0, flexFrame.X);
			Assert.Equal(0, flexFrame.Y);
		}

		// Test view that respects WidthRequest/HeightRequest in MeasureOverride,
		// simulating real controls like Grid, StackLayout, etc.
		class FlexTestView : View
		{
			protected override Size MeasureOverride(double widthConstraint, double heightConstraint)
			{
				var w = WidthRequest >= 0 ? Math.Min(WidthRequest, widthConstraint) : Math.Min(100, widthConstraint);
				var h = HeightRequest >= 0 ? Math.Min(HeightRequest, heightConstraint) : Math.Min(50, heightConstraint);
				return new Size(w, h);
			}
		}

		// Regression test for https://github.com/dotnet/maui/issues/31109
		// Verifies that dynamically changing WidthRequest on a FlexLayout child
		// is correctly reflected during an arrange-only pass (no preceding measure).
		[Fact]
		public void ArrangeOnlyPassUsesUpdatedWidthRequest()
		{
			var root = new Grid();
			var flexLayout = CreateLayout();
			flexLayout.Direction = FlexDirection.Row;
			var view = new FlexTestView { WidthRequest = 200 };

			root.Add(flexLayout);
			(flexLayout as IFlexLayout).Add(view as IView);

			// Initial measure + arrange
			var measure = flexLayout.CrossPlatformMeasure(1000, 1000);
			flexLayout.CrossPlatformArrange(new Rect(Point.Zero, measure));

			var initialFrame = (flexLayout as IFlexLayout).GetFlexFrame(view as IView);
			Assert.Equal(200, initialFrame.Width);

			// Change WidthRequest without re-measuring
			view.WidthRequest = 300;

			// Arrange-only pass (simulates Android arrange without preceding measure)
			flexLayout.CrossPlatformArrange(new Rect(0, 0, 1000, 1000));

			var updatedFrame = (flexLayout as IFlexLayout).GetFlexFrame(view as IView);
			Assert.Equal(300, updatedFrame.Width);
		}

		// Regression test for https://github.com/dotnet/maui/issues/31109
		// Verifies that changing HeightRequest during arrange-only pass works correctly.
		[Fact]
		public void ArrangeOnlyPassUsesUpdatedHeightRequest()
		{
			var root = new Grid();
			var flexLayout = CreateLayout();
			flexLayout.Direction = FlexDirection.Column;
			var view = new FlexTestView { HeightRequest = 80 };

			root.Add(flexLayout);
			(flexLayout as IFlexLayout).Add(view as IView);

			// Initial measure + arrange
			var measure = flexLayout.CrossPlatformMeasure(1000, 1000);
			flexLayout.CrossPlatformArrange(new Rect(Point.Zero, measure));

			var initialFrame = (flexLayout as IFlexLayout).GetFlexFrame(view as IView);
			Assert.Equal(80, initialFrame.Height);

			// Change HeightRequest without re-measuring
			view.HeightRequest = 120;

			// Arrange-only pass
			flexLayout.CrossPlatformArrange(new Rect(0, 0, 1000, 1000));

			var updatedFrame = (flexLayout as IFlexLayout).GetFlexFrame(view as IView);
			Assert.Equal(120, updatedFrame.Height);
		}

		// Regression test for https://github.com/dotnet/maui/issues/31109
		// Verifies that children without explicit WidthRequest still use DesiredSize during arrange.
		[Fact]
		public void ArrangeOnlyPassUsesDesiredSizeWhenNoWidthRequest()
		{
			var root = new Grid();
			var flexLayout = CreateLayout();
			flexLayout.Direction = FlexDirection.Row;
			var view = new TestLabel(); // No WidthRequest set, MeasureOverride returns (150, 100)

			root.Add(flexLayout);
			(flexLayout as IFlexLayout).Add(view as IView);

			// Initial measure + arrange
			var measure = flexLayout.CrossPlatformMeasure(1000, 1000);
			flexLayout.CrossPlatformArrange(new Rect(Point.Zero, measure));

			var initialFrame = (flexLayout as IFlexLayout).GetFlexFrame(view as IView);
			Assert.Equal(150, initialFrame.Width);

			// Arrange-only pass (should still use DesiredSize since no WidthRequest)
			flexLayout.CrossPlatformArrange(new Rect(0, 0, 1000, 1000));

			var afterFrame = (flexLayout as IFlexLayout).GetFlexFrame(view as IView);
			Assert.Equal(150, afterFrame.Width);
		}

		// Regression test for https://github.com/dotnet/maui/issues/31109
		// Verifies that clearing WidthRequest (setting to -1) falls back to DesiredSize during arrange.
		[Fact]
		public void ArrangeOnlyPassFallsBackToDesiredSizeWhenWidthRequestCleared()
		{
			var root = new Grid();
			var flexLayout = CreateLayout();
			flexLayout.Direction = FlexDirection.Row;
			var view = new FlexTestView { WidthRequest = 200 };

			root.Add(flexLayout);
			(flexLayout as IFlexLayout).Add(view as IView);

			// Initial measure + arrange with explicit WidthRequest
			var measure = flexLayout.CrossPlatformMeasure(1000, 1000);
			flexLayout.CrossPlatformArrange(new Rect(Point.Zero, measure));

			var initialFrame = (flexLayout as IFlexLayout).GetFlexFrame(view as IView);
			Assert.Equal(200, initialFrame.Width);

			// Clear WidthRequest and re-measure so DesiredSize reflects auto-sizing
			view.WidthRequest = -1;
			flexLayout.CrossPlatformMeasure(1000, 1000);
			flexLayout.CrossPlatformArrange(new Rect(0, 0, 1000, 1000));

			// Should fall back to the auto-sized DesiredSize (100 from FlexTestView default)
			var clearedFrame = (flexLayout as IFlexLayout).GetFlexFrame(view as IView);
			Assert.Equal(100, clearedFrame.Width);
		}

		[Fact]
		public void GrowItemsPreserveNaturalSizeAndDistributeFreeSpaceEqually_Issue34464()
		{
			// Items with different natural widths but equal Grow values should each receive
			// an equal share of the available free space added on top of their natural width.
			// Before the fix, the natural size was zeroed and the inflated flex_dim was
			// distributed proportionally, causing items with larger natural sizes to receive
			// less growth than smaller items (violating the flex-grow spec).
			var root = new Grid();
			var controlsFlexLayout = CreateLayout();
			var flexLayout = controlsFlexLayout as IFlexLayout;

			// item1 is narrower (50px), item2 is wider (100px); both have equal Grow
			var item1 = new FixedSizeLabel(50, 50);
			var item2 = new FixedSizeLabel(100, 50);

			FlexLayout.SetGrow(item1, 1);
			FlexLayout.SetShrink(item1, 0);
			FlexLayout.SetGrow(item2, 1);
			FlexLayout.SetShrink(item2, 0);

			root.Add(controlsFlexLayout);
			flexLayout.Add(item1 as IView);
			flexLayout.Add(item2 as IView);

			// Container = 300px; total natural width = 150px; free space = 150px.
			// With Grow=1 on both items each should receive 75px of extra space:
			//   item1 expected: 50 + 75 = 125
			//   item2 expected: 100 + 75 = 175
			_ = flexLayout.CrossPlatformMeasure(300, 200);

			var frame1 = flexLayout.GetFlexFrame(item1 as IView);
			var frame2 = flexLayout.GetFlexFrame(item2 as IView);

			Assert.Equal(125, frame1.Width);
			Assert.Equal(175, frame2.Width);
		}

		// Records the constraints passed to MeasureOverride so tests can compare them
		// with the size the view is ultimately arranged at.
		class ConstraintRecordingView : View
		{
			public double MeasuredWidthConstraint { get; private set; } = double.NaN;
			public double MeasuredHeightConstraint { get; private set; } = double.NaN;

			protected override Size MeasureOverride(double widthConstraint, double heightConstraint)
			{
				MeasuredWidthConstraint = widthConstraint;
				MeasuredHeightConstraint = heightConstraint;
				return new Size(Math.Min(100, widthConstraint), Math.Min(50, heightConstraint));
			}
		}

		// Regression test for https://github.com/dotnet/maui/issues/27520
		// A stretched item with a margin must be measured at the width it will be arranged at
		// (the container width minus its margins), not at the full container width. Otherwise
		// wrapping content (e.g. Label text) wraps against a width the item never receives,
		// and the overflow is cut off at arrange time.
		[Fact]
		public void StretchedItemWithMarginIsMeasuredAtArrangedWidth_Issue27520()
		{
			var root = new Grid();
			var controlsFlexLayout = CreateLayout();
			controlsFlexLayout.Direction = FlexDirection.Column;
			var flexLayout = controlsFlexLayout as IFlexLayout;
			var view = new ConstraintRecordingView { Margin = new Thickness(10) };

			root.Add(controlsFlexLayout);
			flexLayout.Add(view as IView);

			_ = flexLayout.CrossPlatformMeasure(400, 600);
			flexLayout.CrossPlatformArrange(new Rect(0, 0, 400, 600));

			// The bounds the child is arranged at (its flex frame) must be the same width
			// the child was measured with; otherwise wrapping content gets cut off.
			// Before the fix the child was measured at the full container width (400),
			// ignoring its own margins, but arranged 20 narrower.
			var flexFrame = flexLayout.GetFlexFrame(view as IView);
			Assert.Equal(380, view.MeasuredWidthConstraint);
			Assert.Equal(flexFrame.Width, view.MeasuredWidthConstraint);
		}

		// Regression test for https://github.com/dotnet/maui/issues/27520 (Row direction:
		// the cross axis is vertical, so the height constraint is the one at risk).
		[Fact]
		public void StretchedItemWithMarginIsMeasuredAtArrangedHeight_Issue27520()
		{
			var root = new Grid();
			var controlsFlexLayout = CreateLayout();
			controlsFlexLayout.Direction = FlexDirection.Row;
			var flexLayout = controlsFlexLayout as IFlexLayout;
			var view = new ConstraintRecordingView { Margin = new Thickness(10) };

			root.Add(controlsFlexLayout);
			flexLayout.Add(view as IView);

			_ = flexLayout.CrossPlatformMeasure(600, 400);
			flexLayout.CrossPlatformArrange(new Rect(0, 0, 600, 400));

			// The bounds the child is arranged at (its flex frame) must be the same height
			// the child was measured with; otherwise wrapping content gets cut off.
			// Before the fix the child was measured at the full container height (400),
			// ignoring its own margins, but arranged 20 shorter.
			var flexFrame = flexLayout.GetFlexFrame(view as IView);
			Assert.Equal(380, view.MeasuredHeightConstraint);
			Assert.Equal(flexFrame.Height, view.MeasuredHeightConstraint);
		}

		// Companion to the #27520 fix: the main-axis value passed to the measure callback
		// is the pre-flex basis (explicit size or 0), and grow/shrink can still change it
		// before the item is arranged. It must NOT be used to clamp the measure constraint;
		// a growing item would otherwise be measured at its basis (100) even though it is
		// arranged at the grown size (300).
		[Fact]
		public void GrowingItemMainAxisMeasureConstraintIsNotClampedToBasis_Issue27520()
		{
			var root = new Grid();
			var controlsFlexLayout = CreateLayout();
			controlsFlexLayout.Direction = FlexDirection.Row;
			var flexLayout = controlsFlexLayout as IFlexLayout;
			var view = new ConstraintRecordingView { WidthRequest = 100 };

			FlexLayout.SetGrow(view, 1);

			root.Add(controlsFlexLayout);
			flexLayout.Add(view as IView);

			_ = flexLayout.CrossPlatformMeasure(300, 200);
			flexLayout.CrossPlatformArrange(new Rect(0, 0, 300, 200));

			// The item grows to fill the 300px main axis...
			var flexFrame = flexLayout.GetFlexFrame(view as IView);
			Assert.Equal(300, flexFrame.Width);

			// ...so its measure constraint must not have been clamped to the 100px basis.
			Assert.Equal(300, view.MeasuredWidthConstraint);
		}

		// Simulates content that greedily fills whatever width it is given (like wrapping text).
		class GreedyWidthConstraintRecordingView : View
		{
			public double MeasuredWidthConstraint { get; private set; } = double.NaN;

			protected override Size MeasureOverride(double widthConstraint, double heightConstraint)
			{
				MeasuredWidthConstraint = widthConstraint;
				return new Size(double.IsPositiveInfinity(widthConstraint) ? 1000 : widthConstraint, Math.Min(50, heightConstraint));
			}
		}

		// Regression test for https://github.com/dotnet/maui/issues/27520 (Row main axis:
		// an item with horizontal margins must not be measured at the full container width
		// and then shrunk below it at arrange time; its margins bound the space it can get).
		[Fact]
		public void ShrunkRowItemWithMarginIsMeasuredAtArrangedWidth_Issue27520()
		{
			var root = new Grid();
			var controlsFlexLayout = CreateLayout();
			controlsFlexLayout.Direction = FlexDirection.Row;
			var flexLayout = controlsFlexLayout as IFlexLayout;
			var view = new GreedyWidthConstraintRecordingView { Margin = new Thickness(10, 0, 10, 0) };

			root.Add(controlsFlexLayout);
			flexLayout.Add(view as IView);

			_ = flexLayout.CrossPlatformMeasure(400, 200);
			flexLayout.CrossPlatformArrange(new Rect(0, 0, 400, 200));

			var flexFrame = flexLayout.GetFlexFrame(view as IView);

			Assert.Equal(380, flexFrame.Width);
			Assert.Equal(flexFrame.Width, view.MeasuredWidthConstraint);
		}

		// Regression test for https://github.com/dotnet/maui/issues/27520, exercising the
		// real production measure path: a plain View with a (mocked) handler goes through
		// VisualElement.MeasureOverride -> LayoutExtensions.ComputeDesiredSize, which
		// subtracts the margin from the constraint before the handler measures — and
		// ComputeFrame subtracts the margin from the arrange bounds symmetrically. The
		// width the platform (handler) measures at must equal the width of the frame the
		// view ends up arranged into, or wrapping platform content gets cut off.
		[Theory]
		[InlineData(FlexDirection.Column)] // width is the cross axis (stretch path)
		[InlineData(FlexDirection.Row)] // width is the main axis (margin/shrink path)
		public void HandlerBackedItemWithMarginIsMeasuredAtArrangedWidth_Issue27520(FlexDirection direction)
		{
			var root = new Grid();
			var controlsFlexLayout = CreateLayout();
			controlsFlexLayout.Direction = direction;
			var flexLayout = controlsFlexLayout as IFlexLayout;

			double handlerMeasuredWidth = double.NaN;
			var handler = Substitute.For<IViewHandler>();
			handler.GetDesiredSize(Arg.Any<double>(), Arg.Any<double>())
				.Returns(args =>
				{
					// Greedy, like wrapping text: consume whatever width is offered
					handlerMeasuredWidth = args.ArgAt<double>(0);
					return new Size(handlerMeasuredWidth, 50);
				});

			var view = new View { Margin = new Thickness(10), Handler = handler };

			root.Add(controlsFlexLayout);
			flexLayout.Add(view as IView);

			_ = flexLayout.CrossPlatformMeasure(400, 600);
			flexLayout.CrossPlatformArrange(new Rect(0, 0, 400, 600));

			// The width the platform control is measured at must equal the width of the
			// content frame it is arranged into. Both subtractions happen on both paths:
			// measure = 400 - flex item margin (20) - ComputeDesiredSize margin (20) = 360;
			// arrange = engine frame (380) - ComputeFrame margin (20) = 360.
			Assert.Equal(view.Frame.Width, handlerMeasuredWidth);
			Assert.Equal(360, handlerMeasuredWidth);
		}

		IFlexLayout SetUpOrderTest(out FixedSizeLabel[] labels, int count = 4)
		{
			var root = new Grid();
			var controlsFlexLayout = CreateLayout();
			controlsFlexLayout.Direction = FlexDirection.Column;
			root.Add(controlsFlexLayout);

			labels = new FixedSizeLabel[count];
			for (int i = 0; i < count; i++)
			{
				labels[i] = new FixedSizeLabel(10, 10);
				(controlsFlexLayout as IFlexLayout).Add(labels[i] as IView);
			}

			return controlsFlexLayout;
		}

		static void AssertColumnOrder(IFlexLayout flexLayout, params IView[] expectedOrder)
		{
			_ = flexLayout.CrossPlatformMeasure(100, 1000);
			for (int i = 0; i < expectedOrder.Length; i++)
			{
				Assert.Equal(i * 10, flexLayout.GetFlexFrame(expectedOrder[i]).Y);
			}
		}

		[Fact]
		public void OrderChangesAfterLayoutAreAppliedAndRevertWhenReset()
		{
			var flexLayout = SetUpOrderTest(out var l);
			AssertColumnOrder(flexLayout, l[0], l[1], l[2], l[3]);

			FlexLayout.SetOrder(l[0], 1);
			AssertColumnOrder(flexLayout, l[1], l[2], l[3], l[0]);

			FlexLayout.SetOrder(l[3], -1);
			AssertColumnOrder(flexLayout, l[3], l[1], l[2], l[0]);

			FlexLayout.SetOrder(l[0], 0);
			FlexLayout.SetOrder(l[3], 0);
			AssertColumnOrder(flexLayout, l[0], l[1], l[2], l[3]);
		}

		[Fact]
		public void EqualOrderValuesKeepInsertionOrder()
		{
			var flexLayout = SetUpOrderTest(out var l, 6);
			FlexLayout.SetOrder(l[0], 2);
			FlexLayout.SetOrder(l[1], 1);
			FlexLayout.SetOrder(l[2], 2);
			FlexLayout.SetOrder(l[3], 1);
			FlexLayout.SetOrder(l[4], int.MinValue);
			FlexLayout.SetOrder(l[5], int.MaxValue);

			AssertColumnOrder(flexLayout, l[4], l[1], l[3], l[0], l[2], l[5]);
		}

		[Fact]
		public void FlexPropertyChangesAfterLayoutAreApplied()
		{
			var flexLayout = SetUpOrderTest(out var l, 2);
			((FlexLayout)flexLayout).Direction = FlexDirection.Row;
			_ = flexLayout.CrossPlatformMeasure(100, 100);
			Assert.Equal(10, flexLayout.GetFlexFrame(l[0]).Width);

			FlexLayout.SetGrow(l[0], 1);
			_ = flexLayout.CrossPlatformMeasure(100, 100);
			Assert.Equal(90, flexLayout.GetFlexFrame(l[0]).Width);

			FlexLayout.SetBasis(l[1], new FlexBasis(30));
			_ = flexLayout.CrossPlatformMeasure(100, 100);
			Assert.Equal(70, flexLayout.GetFlexFrame(l[0]).Width);
			Assert.Equal(30, flexLayout.GetFlexFrame(l[1]).Width);

			FlexLayout.SetAlignSelf(l[1], FlexAlignSelf.Start);
			_ = flexLayout.CrossPlatformMeasure(100, 100);
			Assert.Equal(10, flexLayout.GetFlexFrame(l[1]).Height);
			Assert.Equal(100, flexLayout.GetFlexFrame(l[0]).Height);
		}

		[Fact]
		public void OrderClearedFromPropertyChangedHandlerIsApplied()
		{
			var flexLayout = SetUpOrderTest(out var l, 2);
			AssertColumnOrder(flexLayout, l[0], l[1]);

			l[0].PropertyChanged += (_, e) =>
			{
				if (e.PropertyName == FlexLayout.OrderProperty.PropertyName && l[0].IsSet(FlexLayout.OrderProperty))
					l[0].ClearValue(FlexLayout.OrderProperty);
			};

			FlexLayout.SetOrder(l[0], 1);

			Assert.False(l[0].IsSet(FlexLayout.OrderProperty));
			AssertColumnOrder(flexLayout, l[0], l[1]);
		}

		[Fact]
		public void FlexPropertiesClearedFromPropertyChangedHandlerAreApplied()
		{
			var flexLayout = SetUpOrderTest(out var l, 2);
			((FlexLayout)flexLayout).Direction = FlexDirection.Row;
			_ = flexLayout.CrossPlatformMeasure(100, 100);

			l[0].PropertyChanged += (_, e) =>
			{
				if (e.PropertyName == FlexLayout.GrowProperty.PropertyName)
					l[0].ClearValue(FlexLayout.GrowProperty);
				else if (e.PropertyName == FlexLayout.ShrinkProperty.PropertyName)
					l[0].ClearValue(FlexLayout.ShrinkProperty);
				else if (e.PropertyName == FlexLayout.BasisProperty.PropertyName)
					l[0].ClearValue(FlexLayout.BasisProperty);
				else if (e.PropertyName == FlexLayout.AlignSelfProperty.PropertyName)
					l[0].ClearValue(FlexLayout.AlignSelfProperty);
			};

			FlexLayout.SetGrow(l[0], 1);
			FlexLayout.SetShrink(l[0], 0);
			FlexLayout.SetBasis(l[0], new FlexBasis(30));
			FlexLayout.SetAlignSelf(l[0], FlexAlignSelf.Start);
			FlexLayout.SetBasis(l[1], new FlexBasis(95));

			var expectedLayout = SetUpOrderTest(out var expected, 2);
			((FlexLayout)expectedLayout).Direction = FlexDirection.Row;
			FlexLayout.SetBasis(expected[1], new FlexBasis(95));

			_ = flexLayout.CrossPlatformMeasure(100, 100);
			_ = expectedLayout.CrossPlatformMeasure(100, 100);
			Assert.Equal(expectedLayout.GetFlexFrame(expected[0]), flexLayout.GetFlexFrame(l[0]));
			Assert.Equal(expectedLayout.GetFlexFrame(expected[1]), flexLayout.GetFlexFrame(l[1]));
		}

		[Fact]
		public void FlexPropertyChangesInNestedFlexLayoutAreApplied()
		{
			var root = new Grid();
			var outer = CreateLayout();
			outer.Direction = FlexDirection.Column;
			root.Add(outer);
			var inner = CreateLayout();
			inner.Direction = FlexDirection.Row;
			var handler = Substitute.For<IViewHandler>();
			handler.GetDesiredSize(Arg.Any<double>(), Arg.Any<double>()).Returns(args =>
				((IFlexLayout)inner).CrossPlatformMeasure(args.ArgAt<double>(0), args.ArgAt<double>(1)));
			inner.Handler = handler;
			(outer as IFlexLayout).Add(inner);
			var item0 = new FixedSizeLabel(10, 10);
			var item1 = new FixedSizeLabel(10, 10);
			(inner as IFlexLayout).Add(item0);
			(inner as IFlexLayout).Add(item1);

			_ = (outer as IFlexLayout).CrossPlatformMeasure(100, 100);
			Assert.Equal(10, inner.GetFlexFrame(item0).Width);

			FlexLayout.SetGrow(item0, 1);
			FlexLayout.SetOrder(item0, 1);
			_ = (outer as IFlexLayout).CrossPlatformMeasure(100, 100);

			Assert.Equal(90, inner.GetFlexFrame(item0).Width);
			Assert.Equal(10, inner.GetFlexFrame(item0).X);
		}

		[Fact]
		public void MeasureFromPropertyChangedHandlerSeesNewOrder()
		{
			var flexLayout = SetUpOrderTest(out var l, 2);
			AssertColumnOrder(flexLayout, l[0], l[1]);

			double? yDuringNotification = null;
			l[0].PropertyChanged += (_, e) =>
			{
				if (e.PropertyName == FlexLayout.OrderProperty.PropertyName)
				{
					_ = flexLayout.CrossPlatformMeasure(100, 1000);
					yDuringNotification = flexLayout.GetFlexFrame(l[0]).Y;
				}
			};

			FlexLayout.SetOrder(l[0], 1);

			Assert.Equal(10, yDuringNotification);
		}

		[Fact]
		public void CoreViewFlexPropertyChangesAfterLayoutAreApplied()
		{
			var root = new Grid();
			var controlsFlexLayout = CreateLayout();
			controlsFlexLayout.Direction = FlexDirection.Row;
			var flexLayout = controlsFlexLayout as IFlexLayout;
			root.Add(controlsFlexLayout);

			var view0 = CreateMeasuredCoreView(10, 10);
			var view1 = CreateMeasuredCoreView(10, 10);
			flexLayout.Add(view0);
			flexLayout.Add(view1);

			_ = flexLayout.CrossPlatformMeasure(100, 100);
			Assert.Equal(0, flexLayout.GetFlexFrame(view0).X);

			controlsFlexLayout.SetOrder(view0, 1);
			controlsFlexLayout.SetGrow(view1, 1);
			_ = flexLayout.CrossPlatformMeasure(100, 100);
			Assert.Equal(0, flexLayout.GetFlexFrame(view1).X);
			Assert.Equal(90, flexLayout.GetFlexFrame(view1).Width);
			Assert.Equal(90, flexLayout.GetFlexFrame(view0).X);

			controlsFlexLayout.SetOrder(view0, 0);
			_ = flexLayout.CrossPlatformMeasure(100, 100);
			Assert.Equal(0, flexLayout.GetFlexFrame(view0).X);
		}

		[Fact]
		public void ManagedChildrenCanBeRemovedAndClearedWithoutCoreBookkeeping()
		{
			var flexLayout = CreateLayout();
			var child = new Label();
			flexLayout.Add(child);

			Assert.True(flexLayout.Remove(child));
			Assert.Empty(flexLayout);

			flexLayout.Add(child);
			flexLayout.Clear();
			Assert.Empty(flexLayout);
		}

		protected static IView CreateMeasuredCoreView(double width, double height)
		{
			var view = Substitute.For<IView>();
			view.Width.Returns(double.NaN);
			view.Height.Returns(double.NaN);
			view.MaximumWidth.Returns(double.PositiveInfinity);
			view.MaximumHeight.Returns(double.PositiveInfinity);
			view.Measure(Arg.Any<double>(), Arg.Any<double>()).Returns(new Size(width, height));
			return view;
		}

		class ReentrantMeasureLabel : Label
		{
			public Action OnFirstMeasure { get; set; }

			protected override Size MeasureOverride(double widthConstraint, double heightConstraint)
			{
				var onFirstMeasure = OnFirstMeasure;
				OnFirstMeasure = null;
				onFirstMeasure?.Invoke();
				return new Size(10, 10);
			}
		}

		// A child's measure may change sibling Order values and re-measure the same layout.
		// The outer pass must keep the child order it started with rather than picking up
		// the order computed by the nested pass.
		[Fact]
		public void ReentrantLayoutWithOrderChangesDoesNotCorruptOuterPassOrder()
		{
			var root = new Grid();
			var controlsFlexLayout = CreateLayout();
			controlsFlexLayout.Direction = FlexDirection.Column;
			var flexLayout = controlsFlexLayout as IFlexLayout;
			root.Add(controlsFlexLayout);

			var l0 = new FixedSizeLabel(10, 10);
			var l1 = new ReentrantMeasureLabel();
			var l2 = new FixedSizeLabel(10, 10);
			var l3 = new FixedSizeLabel(10, 10);
			flexLayout.Add(l0 as IView);
			flexLayout.Add(l1 as IView);
			flexLayout.Add(l2 as IView);
			flexLayout.Add(l3 as IView);
			FlexLayout.SetOrder(l0, 1);

			// Lay out once so any per-item ordering state from a previous pass already exists.
			_ = flexLayout.CrossPlatformMeasure(100, 1000);

			l1.OnFirstMeasure = () =>
			{
				FlexLayout.SetOrder(l0, 0);
				FlexLayout.SetOrder(l3, -1);
				_ = flexLayout.CrossPlatformMeasure(100, 1000);
			};

			_ = flexLayout.CrossPlatformMeasure(100, 1000);

			Assert.Null(l1.OnFirstMeasure);
			Assert.Equal(0, flexLayout.GetFlexFrame(l1).Y);
			Assert.Equal(10, flexLayout.GetFlexFrame(l2).Y);
			Assert.Equal(20, flexLayout.GetFlexFrame(l3).Y);
			Assert.Equal(30, flexLayout.GetFlexFrame(l0).Y);
		}
	}

	[Category("Layout")]
	public class FlexLayout2Tests : FlexLayoutTests
	{
		public FlexLayout2Tests() => AppContext.SetSwitch(FlexLayout2Switch, true);

		[Fact]
		public void CoreViewWrapBeforeUpdatesLineMembership()
		{
			var first = CreateMeasuredCoreView(20, 10);
			var second = CreateMeasuredCoreView(20, 10);
			var layout = new FlexLayout
			{
				Wrap = FlexWrap.Wrap,
				RowGap = 5,
				AlignItems = FlexAlignItems.Start,
				AlignContent = FlexAlignContent.Start,
				Children = { first, second }
			};
			new Grid().Add(layout);
			Assert.Equal(new Size(40, 10), layout.CrossPlatformMeasure(100, 100));
			bool invalidated = false;
			layout.MeasureInvalidated += (_, _) => invalidated = true;

			layout.SetWrapBefore(second, true);

			Assert.True(invalidated);
			Assert.True(layout.GetWrapBefore(second));
			Assert.Equal(new Size(20, 25), layout.CrossPlatformMeasure(100, 100));
			Assert.Equal(new Point(0, 15), layout.GetFlexFrame(second).Location);

			layout.SetWrapBefore(second, false);

			Assert.Equal(new Size(40, 10), layout.CrossPlatformMeasure(100, 100));
			Assert.Equal(new Point(20, 0), layout.GetFlexFrame(second).Location);
		}

		[Fact]
		public void WrapBeforeUsesFlexOrderEvenWhenMainAxisIsUnbounded()
		{
			var first = new FixedSizeLabel(20, 10);
			var second = new FixedSizeLabel(20, 10);
			var third = new FixedSizeLabel(20, 10);
			var layout = new FlexLayout
			{
				Wrap = FlexWrap.Wrap,
				RowGap = 5,
				AlignItems = FlexAlignItems.Start,
				Children = { second, first, third }
			};
			FlexLayout.SetOrder(first, -1);
			FlexLayout.SetWrapBefore(first, true);

			Assert.Equal(new Size(60, 10), layout.CrossPlatformMeasure(double.PositiveInfinity, double.PositiveInfinity));

			FlexLayout.SetWrapBefore(second, true);

			Assert.Equal(new Size(40, 25), layout.CrossPlatformMeasure(double.PositiveInfinity, double.PositiveInfinity));
			Assert.Equal(new Point(0, 0), layout.GetFlexFrame(first).Location);
			Assert.Equal(new Point(0, 15), layout.GetFlexFrame(second).Location);
			Assert.Equal(new Point(20, 15), layout.GetFlexFrame(third).Location);
		}

		[Fact]
		public void ItemLimitCountsOnlyParticipatingItemsAndCombinesWithExplicitBreak()
		{
			var first = new FixedSizeLabel(10, 20);
			var second = new FixedSizeLabel(10, 20);
			var third = new FixedSizeLabel(10, 20);
			FlexLayout.SetWrapBefore(first, true);
			FlexLayout.SetWrapBefore(third, true);
			var layout = new FlexLayout
			{
				Direction = FlexDirection.Column,
				Wrap = FlexWrap.Wrap,
				MaxItemsPerLine = 2,
				ColumnGap = 5,
				RowGap = 5,
				AlignItems = FlexAlignItems.Start,
				Children =
				{
					new FixedSizeLabel(10, 20) { IsVisible = false },
					new FlexLayout { Position = FlexPosition.Absolute, WidthRequest = 10, HeightRequest = 20 },
					first, second, third
				}
			};

			Assert.Equal(new Size(25, 45), layout.CrossPlatformMeasure(double.PositiveInfinity, double.PositiveInfinity));
			Assert.Equal(new Point(0, 0), layout.GetFlexFrame(first).Location);
			Assert.Equal(new Point(0, 25), layout.GetFlexFrame(second).Location);
			Assert.Equal(new Point(15, 0), layout.GetFlexFrame(third).Location);

			third.ClearValue(FlexLayout.WrapBeforeProperty);
			Assert.Equal(new Size(25, 45), layout.CrossPlatformMeasure(double.PositiveInfinity, double.PositiveInfinity));
			Assert.Equal(new Point(15, 0), layout.GetFlexFrame(third).Location);

			Assert.Equal(new Size(40, 20), layout.CrossPlatformMeasure(double.PositiveInfinity, 42));
			Assert.Equal(new Point(15, 0), layout.GetFlexFrame(second).Location);
			Assert.Equal(new Point(30, 0), layout.GetFlexFrame(third).Location);
		}

		[Fact]
		public void NegativeItemLimitDoesNotReplacePositiveLimit()
		{
			var layout = new FlexLayout
			{
				Wrap = FlexWrap.Wrap,
				MaxItemsPerLine = 1,
				Children = { new FixedSizeLabel(20, 10), new FixedSizeLabel(20, 10) }
			};

			layout.MaxItemsPerLine = -1;

			Assert.Equal(1, layout.MaxItemsPerLine);
			Assert.Equal(new Size(20, 20), layout.CrossPlatformMeasure(double.PositiveInfinity, double.PositiveInfinity));
			layout.ClearValue(FlexLayout.MaxItemsPerLineProperty);
			Assert.Equal(new Size(40, 10), layout.CrossPlatformMeasure(double.PositiveInfinity, double.PositiveInfinity));
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void WrapBeforeInvalidatesOnlyOptedInParent(bool useFlexLayout2)
		{
			var layout = useFlexLayout2 ? new FlexLayout() : CreateLegacyLayout();
			var child = new FixedSizeLabel(20, 10);
			layout.Add(child);
			new Grid().Add(layout);
			bool invalidated = false;
			layout.MeasureInvalidated += (_, _) => invalidated = true;

			FlexLayout.SetWrapBefore(child, true);

			Assert.Equal(useFlexLayout2, invalidated);
		}

		[Fact]
		public void JustifyLastLineOverridesOnlyTheFinalWrappedLine()
		{
			var layout = new FlexLayout
			{
				Wrap = FlexWrap.Wrap,
				AlignContent = FlexAlignContent.Start,
				AlignItems = FlexAlignItems.Start,
				MaxItemsPerLine = 3,
				JustifyContent = FlexJustify.SpaceBetween,
				JustifyLastLine = FlexJustify.Start,
				ColumnGap = 5
			};
			for (int i = 0; i < 5; i++)
				layout.Add(new FixedSizeLabel(20, 10));

			Assert.Equal(new Size(70, 20), layout.CrossPlatformMeasure(100, 20));
			layout.CrossPlatformArrange(new Rect(0, 0, 100, 20));
			Assert.Equal(new Point(80, 0), layout.GetFlexFrame(layout[2]).Location);
			Assert.Equal(new Point(25, 10), layout.GetFlexFrame(layout[4]).Location);

			layout.ClearValue(FlexLayout.JustifyLastLineProperty);
			layout.CrossPlatformArrange(new Rect(0, 0, 100, 20));
			Assert.Equal(new Point(80, 10), layout.GetFlexFrame(layout[4]).Location);

			layout.RemoveAt(4);
			layout.RemoveAt(3);
			layout.JustifyLastLine = FlexJustify.Start;
			layout.CrossPlatformArrange(new Rect(0, 0, 100, 20));
			Assert.Equal(new Point(80, 0), layout.GetFlexFrame(layout[2]).Location);
		}

		[Theory]
		[InlineData(FlexDirection.RowReverse, FlexWrap.Wrap)]
		[InlineData(FlexDirection.RowReverse, FlexWrap.Reverse)]
		[InlineData(FlexDirection.ColumnReverse, FlexWrap.Reverse)]
		public void LastLineJustificationProducesMatchingMeasuredAndArrangedReverseFrames(FlexDirection direction, FlexWrap wrap)
		{
			bool column = direction == FlexDirection.ColumnReverse;
			var layout = new FlexLayout
			{
				Direction = direction,
				Wrap = wrap,
				AlignContent = FlexAlignContent.Start,
				AlignItems = FlexAlignItems.Start,
				JustifyContent = FlexJustify.SpaceBetween,
				JustifyLastLine = FlexJustify.Start,
				ColumnGap = column ? 7 : 5,
				RowGap = column ? 5 : 7
			};
			for (int i = 0; i < 5; i++)
			{
				var child = new FixedSizeLabel(column ? 10 : 20, column ? 20 : 10);
				if (i == 3)
					FlexLayout.SetWrapBefore(child, true);
				layout.Add(child);
			}

			double width = column ? 27 : 100;
			double height = column ? 100 : 27;
			var measured = layout.CrossPlatformMeasure(width, height);
			Assert.Equal(column ? new Size(27, 70) : new Size(70, 27), measured);
			AssertFrames();
			layout.CrossPlatformArrange(new Rect(0, 0, width, height));
			AssertFrames();

			void AssertFrames()
			{
				int firstCross = wrap == FlexWrap.Reverse ? 17 : 0;
				int lastCross = 17 - firstCross;
				AssertFrame(0, 80, firstCross);
				AssertFrame(1, 40, firstCross);
				AssertFrame(2, 0, firstCross);
				AssertFrame(3, 80, lastCross);
				AssertFrame(4, 55, lastCross);
			}

			void AssertFrame(int index, int main, int cross) =>
				Assert.Equal(column ? new Rect(cross, main, 10, 20) : new Rect(main, cross, 20, 10),
					layout.GetFlexFrame(layout[index]));
		}

		[Theory]
		[InlineData(false, FlexWrap.Wrap)]
		[InlineData(true, FlexWrap.NoWrap)]
		public void LineControlsDoNotAffectLegacyOrNoWrap(bool useFlexLayout2, FlexWrap wrap)
		{
			var layout = useFlexLayout2 ? new FlexLayout() : CreateLegacyLayout();
			new Grid().Add(layout);
			layout.Wrap = wrap;
			layout.AlignItems = FlexAlignItems.Start;
			layout.MaxItemsPerLine = 1;
			layout.JustifyContent = FlexJustify.End;
			layout.JustifyLastLine = FlexJustify.Start;
			layout.Add(new FixedSizeLabel(20, 10));
			var second = new FixedSizeLabel(20, 10);
			layout.Add(second);
			FlexLayout.SetWrapBefore(second, true);

			layout.CrossPlatformMeasure(100, 20);
			layout.CrossPlatformArrange(new Rect(0, 0, 100, 20));

			Assert.Equal(new Point(80, 0), layout.GetFlexFrame(second).Location);
		}

		[Fact]
		public void SwitchSelectsEngineForNewInstancesOnly()
		{
			var enabled = new FlexLayout { ColumnGap = 5, AlignItems = FlexAlignItems.Start };
			AppContext.SetSwitch(FlexLayout2Switch, false);
			var disabled = new FlexLayout { ColumnGap = 5, AlignItems = FlexAlignItems.Start };
			AppContext.SetSwitch(FlexLayout2Switch, true);

			foreach (var layout in new[] { enabled, disabled })
			{
				new Grid().Add(layout);
				layout.Add(new FixedSizeLabel(20, 10));
				layout.Add(new FixedSizeLabel(20, 10));
			}

			Assert.Equal(new Size(45, 10), enabled.CrossPlatformMeasure(100, double.PositiveInfinity));
			Assert.Equal(25, enabled.GetFlexFrame(enabled[1]).X);
			Assert.Equal(new Size(40, 10), disabled.CrossPlatformMeasure(100, double.PositiveInfinity));
			Assert.Equal(20, disabled.GetFlexFrame(disabled[1]).X);
		}

		[Fact]
		public void CenteredChildContributesFullUnconstrainedHeight_Issue23956()
		{
			var root = new Grid();
			var layout = new FlexLayout { AlignItems = FlexAlignItems.Center };
			var child = new FixedSizeLabel(50, 40);
			root.Add(layout);
			layout.Add(child);

			var size = ((IFlexLayout)layout).CrossPlatformMeasure(300, double.PositiveInfinity);

			Assert.Equal(40, size.Height);
		}

		[Fact]
		public void AllOverflowingChildrenContributeToShrink_Issue20064()
		{
			var root = new Grid();
			var layout = new FlexLayout { AlignItems = FlexAlignItems.Start };
			root.Add(layout);

			for (int i = 0; i < 6; i++)
				layout.Add(new FixedSizeLabel(128, 20));

			var flexLayout = (IFlexLayout)layout;
			flexLayout.CrossPlatformMeasure(300, 100);

			Assert.Equal(300, flexLayout.GetFlexFrame(layout[5]).Right, 2);
		}

		class WidthSensitiveView : View
		{
			protected override Size MeasureOverride(double widthConstraint, double heightConstraint) =>
				new Size(Math.Min(100, widthConstraint), widthConstraint < 200 ? 40 : 20);
		}

		[Fact]
		public void GrowingChildrenAreMeasuredAtTheirFinalWidth_Issue22371()
		{
			var root = new Grid();
			var layout = new FlexLayout { AlignItems = FlexAlignItems.Start };
			var first = new WidthSensitiveView();
			var second = new WidthSensitiveView();
			FlexLayout.SetGrow(first, 1);
			FlexLayout.SetGrow(second, 1);
			root.Add(layout);
			layout.Add(first);
			layout.Add(second);

			var flexLayout = (IFlexLayout)layout;
			var size = flexLayout.CrossPlatformMeasure(300, double.PositiveInfinity);

			Assert.Equal(150, flexLayout.GetFlexFrame(first).Width);
			Assert.Equal(40, size.Height);

			flexLayout.CrossPlatformArrange(new Rect(0, 0, 500, 100));
			Assert.Equal(new Rect(0, 0, 250, 20), first.Frame);
			flexLayout.CrossPlatformArrange(new Rect(0, 0, 300, 100));
			Assert.Equal(new Rect(0, 0, 150, 40), first.Frame);
		}

		[Fact]
		public void ArrangeRemeasuresWhenWidthTightensToThePreviouslyMeasuredWidth()
		{
			var child = new WidthSensitiveView();
			var layout = new FlexLayout { AlignItems = FlexAlignItems.Start, Children = { child } };

			Assert.Equal(new Size(100, 20), layout.CrossPlatformMeasure(300, double.PositiveInfinity));
			layout.CrossPlatformArrange(new Rect(0, 0, 100, 100));

			Assert.Equal(new Rect(0, 0, 100, 40), child.Frame);
		}

		[Fact]
		public void UnconstrainedMainAxisDoesNotWrap_Issue6796()
		{
			var root = new Grid();
			var layout = new FlexLayout
			{
				Wrap = FlexWrap.Wrap,
				AlignContent = FlexAlignContent.Start,
				AlignItems = FlexAlignItems.Start
			};
			root.Add(layout);
			layout.Add(new FixedSizeLabel(50, 20));
			layout.Add(new FixedSizeLabel(50, 20));

			var size = ((IFlexLayout)layout).CrossPlatformMeasure(double.PositiveInfinity, 400);

			Assert.Equal(new Size(100, 20), size);
		}

		[Fact]
		public void CoreViewUsesDefaultShrink_Issue8240()
		{
			var root = new Grid();
			var layout = new FlexLayout();
			var child = Substitute.For<IView>();
			root.Add(layout);
			layout.Add(child);

			Assert.Equal(1, layout.GetShrink(child));
		}

		[Fact]
		public void CenteredWrappedContentRetainsMeasuredHeight_Issue5697()
		{
			var root = new Grid();
			var layout = new FlexLayout { Wrap = FlexWrap.Wrap, AlignContent = FlexAlignContent.Center };
			var child = new FixedSizeLabel(50, 40);
			root.Add(layout);
			layout.Add(child);

			var flexLayout = (IFlexLayout)layout;
			flexLayout.CrossPlatformMeasure(300, 200);

			Assert.Equal(40, flexLayout.GetFlexFrame(child).Height);
		}

		[Theory]
		[InlineData(FlexDirection.Row)]
		[InlineData(FlexDirection.Column)]
		public void GapsAffectWrapMeasurementAndPlacement(FlexDirection direction)
		{
			var layout = new FlexLayout
			{
				Direction = direction,
				Wrap = FlexWrap.Wrap,
				AlignItems = FlexAlignItems.Start,
				AlignContent = FlexAlignContent.Start,
				RowGap = 7,
				ColumnGap = 5
			};
			new Grid().Add(layout);
			for (int i = 0; i < 3; i++)
				layout.Add(new FixedSizeLabel(20, 10));

			var flexLayout = (IFlexLayout)layout;
			var size = direction == FlexDirection.Row
				? flexLayout.CrossPlatformMeasure(45, double.PositiveInfinity)
				: flexLayout.CrossPlatformMeasure(double.PositiveInfinity, 27);
			Assert.Equal(new Size(45, 27), size);

			flexLayout.CrossPlatformArrange(new Rect(0, 0, 45, 27));
			Assert.Equal(new Rect(0, 0, 20, 10), flexLayout.GetFlexFrame(layout[0]));
			Assert.Equal(direction == FlexDirection.Row ? new Rect(25, 0, 20, 10) : new Rect(0, 17, 20, 10),
				flexLayout.GetFlexFrame(layout[1]));
			Assert.Equal(direction == FlexDirection.Row ? new Rect(0, 17, 20, 10) : new Rect(25, 0, 20, 10),
				flexLayout.GetFlexFrame(layout[2]));
		}

		[Fact]
		public void GapsFollowReversedDirections()
		{
			var layout = new FlexLayout
			{
				Direction = FlexDirection.RowReverse,
				Wrap = FlexWrap.Reverse,
				AlignItems = FlexAlignItems.Start,
				AlignContent = FlexAlignContent.Start,
				RowGap = 7,
				ColumnGap = 5
			};
			new Grid().Add(layout);
			for (int i = 0; i < 3; i++)
				layout.Add(new FixedSizeLabel(20, 10));

			var flexLayout = (IFlexLayout)layout;
			Assert.Equal(new Size(45, 27), flexLayout.CrossPlatformMeasure(45, double.PositiveInfinity));
			Assert.Equal(new Rect(25, 17, 20, 10), flexLayout.GetFlexFrame(layout[0]));
			Assert.Equal(new Rect(0, 17, 20, 10), flexLayout.GetFlexFrame(layout[1]));
			Assert.Equal(new Rect(25, 0, 20, 10), flexLayout.GetFlexFrame(layout[2]));

			flexLayout.CrossPlatformArrange(new Rect(0, 0, 45, 27));

			Assert.Equal(new Rect(25, 17, 20, 10), flexLayout.GetFlexFrame(layout[0]));
			Assert.Equal(new Rect(0, 17, 20, 10), flexLayout.GetFlexFrame(layout[1]));
			Assert.Equal(new Rect(25, 0, 20, 10), flexLayout.GetFlexFrame(layout[2]));
		}

		[Fact]
		public void InheritedRightToLeftLeavesWrappedSlotsLogicalForPlatformArrange()
		{
			var parent = new Grid { FlowDirection = FlowDirection.RightToLeft };
			var layout = new FlexLayout
			{
				Wrap = FlexWrap.Wrap,
				AlignItems = FlexAlignItems.Start,
				AlignContent = FlexAlignContent.Start,
				RowGap = 7,
				ColumnGap = 5
			};
			parent.Add(layout);
			for (int i = 0; i < 3; i++)
				layout.Add(new FixedSizeLabel(20, 10));
			var flex = (IFlexLayout)layout;

			Assert.Equal(new Size(45, 27), flex.CrossPlatformMeasure(45, double.PositiveInfinity));
			flex.CrossPlatformArrange(new Rect(0, 0, 45, 27));

			Assert.Equal(new Rect(0, 0, 20, 10), layout[0].Frame);
			Assert.Equal(new Rect(25, 0, 20, 10), layout[1].Frame);
			Assert.Equal(new Rect(0, 17, 20, 10), layout[2].Frame);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void WrapMeasurementUsesLayoutWidthLimitBeforeAddingGaps(bool explicitWidth)
		{
			var layout = new FlexLayout { Wrap = FlexWrap.Wrap, RowGap = 7, ColumnGap = 5 };
			if (explicitWidth)
				layout.WidthRequest = 45;
			else
				layout.MaximumWidthRequest = 45;
			for (int i = 0; i < 3; i++)
				layout.Add(new FixedSizeLabel(20, 10));

			Assert.Equal(new Size(45, 27), ((IFlexLayout)layout).CrossPlatformMeasure(100, double.PositiveInfinity));
		}

		[Fact]
		public void UpdatingOrderAndBasisReflowsExistingChildren()
		{
			var layout = new FlexLayout
			{
				Wrap = FlexWrap.Wrap,
				AlignContent = FlexAlignContent.Start,
				AlignItems = FlexAlignItems.Start,
				RowGap = 7,
				ColumnGap = 5
			};
			var first = new FixedSizeLabel(20, 10);
			var second = new FixedSizeLabel(20, 10);
			layout.Add(first);
			layout.Add(second);
			var flex = (IFlexLayout)layout;
			Assert.Equal(new Size(45, 10), flex.CrossPlatformMeasure(45, double.PositiveInfinity));
			bool invalidated = false;
			layout.MeasureInvalidated += (_, _) => invalidated = true;

			FlexLayout.SetOrder(first, 1);
			FlexLayout.SetBasis(first, 30);

			Assert.True(invalidated);
			Assert.Equal(new Size(30, 27), flex.CrossPlatformMeasure(45, double.PositiveInfinity));
			flex.CrossPlatformArrange(new Rect(0, 0, 45, 27));
			Assert.Equal(new Rect(0, 0, 20, 10), second.Frame);
			Assert.Equal(new Rect(0, 17, 30, 10), first.Frame);
		}

		[Theory]
		[InlineData(FlexWrap.Wrap, FlexAlignItems.Start, 0, 27)]
		[InlineData(FlexWrap.Wrap, FlexAlignItems.Center, 5, 32)]
		[InlineData(FlexWrap.Wrap, FlexAlignItems.End, 10, 37)]
		[InlineData(FlexWrap.Reverse, FlexAlignItems.Start, 27, 0)]
		[InlineData(FlexWrap.Reverse, FlexAlignItems.Center, 32, 5)]
		[InlineData(FlexWrap.Reverse, FlexAlignItems.End, 37, 10)]
		public void StretchedLinesAlignChildrenWithinTheirExpandedBounds(
			FlexWrap wrap, FlexAlignItems align, double firstY, double secondY)
		{
			var layout = new FlexLayout
			{
				Wrap = wrap,
				AlignContent = FlexAlignContent.Stretch,
				AlignItems = align,
				RowGap = 7
			};
			new Grid().Add(layout);
			layout.Add(new FixedSizeLabel(20, 10));
			layout.Add(new FixedSizeLabel(20, 10));
			var flexLayout = (IFlexLayout)layout;

			flexLayout.CrossPlatformMeasure(20, double.PositiveInfinity);
			flexLayout.CrossPlatformArrange(new Rect(0, 0, 20, 47));
			Assert.Equal(firstY, flexLayout.GetFlexFrame(layout[0]).Y);
			Assert.Equal(secondY, flexLayout.GetFlexFrame(layout[1]).Y);
		}

		[Fact]
		public void GapUpdatesInvalidateAndExcludeCollapsedChildrenAndOuterEdges()
		{
			var layout = new FlexLayout { ColumnGap = 5, Padding = new Thickness(2, 3, 4, 5), AlignItems = FlexAlignItems.Start };
			new Grid().Add(layout);
			var first = new FixedSizeLabel(20, 10);
			var second = new FixedSizeLabel(20, 10);
			layout.Add(first);
			layout.Add(second);
			var flexLayout = (IFlexLayout)layout;

			Assert.Equal(new Size(51, 18), flexLayout.CrossPlatformMeasure(double.PositiveInfinity, double.PositiveInfinity));
			bool invalidated = false;
			layout.MeasureInvalidated += (_, _) => invalidated = true;
			layout.ColumnGap = 10;

			Assert.True(invalidated);
			Assert.Equal(new Size(56, 18), flexLayout.CrossPlatformMeasure(double.PositiveInfinity, double.PositiveInfinity));
			flexLayout.CrossPlatformArrange(new Rect(0, 0, 56, 18));
			Assert.Equal(2, first.Frame.X);
			Assert.Equal(32, second.Frame.X);

			first.IsVisible = false;
			Assert.Equal(new Size(26, 18), flexLayout.CrossPlatformMeasure(double.PositiveInfinity, double.PositiveInfinity));
		}

		[Fact]
		public void GapIsReservedBeforeDistributingFreeSpace()
		{
			var layout = new FlexLayout { ColumnGap = 5, JustifyContent = FlexJustify.SpaceBetween, AlignItems = FlexAlignItems.Start };
			new Grid().Add(layout);
			layout.Add(new FixedSizeLabel(20, 10));
			layout.Add(new FixedSizeLabel(20, 10));
			var flexLayout = (IFlexLayout)layout;

			Assert.Equal(new Size(45, 10), flexLayout.CrossPlatformMeasure(80, double.PositiveInfinity));
			flexLayout.CrossPlatformArrange(new Rect(0, 0, 80, 10));
			Assert.Equal(0, flexLayout.GetFlexFrame(layout[0]).X);
			Assert.Equal(60, flexLayout.GetFlexFrame(layout[1]).X);
		}

		[Fact]
		public void GapIsReservedBeforeShrinkingChildren()
		{
			var layout = new FlexLayout { ColumnGap = 5, AlignItems = FlexAlignItems.Start };
			new Grid().Add(layout);
			for (int i = 0; i < 3; i++)
				layout.Add(new FixedSizeLabel(30, 10));
			var flexLayout = (IFlexLayout)layout;

			flexLayout.CrossPlatformMeasure(70, 20);
			Assert.Equal(new Rect(0, 0, 20, 10), flexLayout.GetFlexFrame(layout[0]));
			Assert.Equal(new Rect(25, 0, 20, 10), flexLayout.GetFlexFrame(layout[1]));
			Assert.Equal(new Rect(50, 0, 20, 10), flexLayout.GetFlexFrame(layout[2]));
		}

		[Fact]
		public void ShrinkRedistributesSpaceAfterAChildReachesZero()
		{
			var layout = new FlexLayout { AlignItems = FlexAlignItems.Start };
			new Grid().Add(layout);
			var small = new FixedSizeLabel(10, 10);
			var large = new FixedSizeLabel(100, 10);
			FlexLayout.SetShrink(small, 10);
			layout.Add(small);
			layout.Add(large);
			var flexLayout = (IFlexLayout)layout;

			flexLayout.CrossPlatformMeasure(55, 20);
			Assert.Equal(0, flexLayout.GetFlexFrame(small).Width);
			Assert.Equal(55, flexLayout.GetFlexFrame(large).Width);
			Assert.Equal(55, flexLayout.GetFlexFrame(large).Right);
		}

		[Theory]
		[InlineData(FlexDirection.Row, true)]
		[InlineData(FlexDirection.Column, true)]
		[InlineData(FlexDirection.Row, false)]
		[InlineData(FlexDirection.Column, false)]
		public void ClampedItemsRedistributeSpaceAcrossMultipleRounds(FlexDirection direction, bool grow)
		{
			bool vertical = direction == FlexDirection.Column;
			int basis = grow ? 10 : 100;
			var first = new FixedSizeLabel(vertical ? 10 : basis, vertical ? basis : 10);
			var second = new FixedSizeLabel(vertical ? 10 : basis, vertical ? basis : 10);
			var third = new FixedSizeLabel(vertical ? 10 : basis, vertical ? basis : 10);
			var layout = new FlexLayout
			{
				Direction = direction,
				RowGap = 3,
				ColumnGap = 3,
				AlignItems = FlexAlignItems.Start,
				Children = { first, second, third }
			};
			if (grow)
			{
				if (vertical)
					(first.MaximumHeightRequest, second.MaximumHeightRequest) = (20, 40);
				else
					(first.MaximumWidthRequest, second.MaximumWidthRequest) = (20, 40);
				FlexLayout.SetGrow(first, 1);
				FlexLayout.SetGrow(second, 1);
				FlexLayout.SetGrow(third, 1);
			}
			else if (vertical)
				(first.MinimumHeightRequest, second.MinimumHeightRequest) = (85, 55);
			else
				(first.MinimumWidthRequest, second.MinimumWidthRequest) = (85, 55);

			var size = vertical ? new Size(10, grow ? 111 : 186) : new Size(grow ? 111 : 186, 10);
			Assert.Equal(size, layout.CrossPlatformMeasure(size.Width, size.Height));
			layout.CrossPlatformArrange(new Rect(Point.Zero, size));

			double offset = 0;
			var expected = grow ? new[] { 20.0, 40, 45 } : new[] { 85.0, 55, 40 };
			for (int i = 0; i < expected.Length; i++)
			{
				var frame = layout.GetFlexFrame(layout[i]);
				Assert.Equal(expected[i], vertical ? frame.Height : frame.Width, 8);
				Assert.Equal(offset, vertical ? frame.Y : frame.X, 8);
				offset += expected[i] + 3;
			}
		}

		class CountingWrappingView : View
		{
			public int MeasureCount { get; private set; }
			public double LastWidth { get; private set; }

			protected override Size MeasureOverride(double widthConstraint, double heightConstraint)
			{
				MeasureCount++;
				LastWidth = widthConstraint;
				return new Size(Math.Min(128, widthConstraint), widthConstraint < 128 ? 40 : 20);
			}
		}

		[Fact]
		public void ShrinkAndGrowReuseAllocatedMeasureWhenArrangedAtDesiredHeight()
		{
			var layout = new FlexLayout();
			var children = new[] { new CountingWrappingView(), new CountingWrappingView(), new CountingWrappingView(), new CountingWrappingView() };
			foreach (var child in children)
			{
				FlexLayout.SetGrow(child, 1);
				layout.Add(child);
			}

			foreach (var size in new[] { new Size(300, 40), new Size(600, 20) })
			{
				Assert.Equal(size, layout.CrossPlatformMeasure(size.Width, double.PositiveInfinity));
				layout.CrossPlatformArrange(new Rect(Point.Zero, size));
				Assert.All(children, child =>
				{
					Assert.Equal(size.Width / 4, child.LastWidth);
					Assert.Equal(size.Height, child.Frame.Height);
					Assert.Equal(size.Width == 300 ? 2 : 4, child.MeasureCount);
				});
			}
		}

		[Fact]
		public void AbsoluteNestedLayoutDoesNotCreateAGap()
		{
			var layout = new FlexLayout { ColumnGap = 5, AlignItems = FlexAlignItems.Start };
			new Grid().Add(layout);
			layout.Add(new FixedSizeLabel(20, 10));
			layout.Add(new MeasurableFlexLayout2 { Position = FlexPosition.Absolute, WidthRequest = 10, HeightRequest = 10 });
			layout.Add(new FixedSizeLabel(20, 10));
			var flexLayout = (IFlexLayout)layout;

			Assert.Equal(new Size(45, 10), flexLayout.CrossPlatformMeasure(double.PositiveInfinity, double.PositiveInfinity));
			Assert.Equal(25, flexLayout.GetFlexFrame(layout[2]).X);
		}

		[Fact]
		public void ZeroMainConstraintIsNotTreatedAsUnconstrained()
		{
			var layout = new FlexLayout
			{
				Wrap = FlexWrap.Wrap,
				AlignItems = FlexAlignItems.Start,
				AlignContent = FlexAlignContent.Start,
				RowGap = 7,
				ColumnGap = 5
			};
			new Grid().Add(layout);
			layout.Add(new FixedSizeLabel(20, 10));
			layout.Add(new FixedSizeLabel(20, 10));
			var flexLayout = (IFlexLayout)layout;

			Assert.Equal(new Size(0, 27), flexLayout.CrossPlatformMeasure(0, double.PositiveInfinity));
			Assert.Equal(new Size(45, 10), flexLayout.CrossPlatformMeasure(double.PositiveInfinity, double.PositiveInfinity));
		}

		[Fact]
		public void LayoutManagerFactoryIsUsedForMeasureAndArrange()
		{
			var manager = Substitute.For<ILayoutManager>();
			manager.Measure(100, 200).Returns(new Size(30, 40));
			manager.ArrangeChildren(Arg.Any<Rect>()).Returns(new Size(50, 60));
			var factory = Substitute.For<Controls.ILayoutManagerFactory>();
			factory.CreateLayoutManager(Arg.Any<Layout>()).Returns(manager);
			var services = Substitute.For<IServiceProvider>();
			services.GetService(typeof(Controls.ILayoutManagerFactory)).Returns(factory);
			var context = Substitute.For<IMauiContext>();
			context.Services.Returns(services);
			var handler = Substitute.For<IViewHandler>();
			handler.MauiContext.Returns(context);
			var layout = new FlexLayout();
			new Grid().Add(layout);
			layout.Handler = handler;
			var flexLayout = (IFlexLayout)layout;
			var bounds = new Rect(0, 0, 100, 200);

			Assert.Equal(new Size(30, 40), flexLayout.CrossPlatformMeasure(100, 200));
			Assert.Equal(new Size(50, 60), flexLayout.CrossPlatformArrange(bounds));
			manager.Received(1).ArrangeChildren(bounds);
		}

		[Fact]
		public void NestedFlexLayout2MeasuresItsWrappedContent()
		{
			var outer = new FlexLayout { AlignItems = FlexAlignItems.Start };
			var inner = new MeasurableFlexLayout2
			{
				Wrap = FlexWrap.Wrap,
				AlignContent = FlexAlignContent.Start,
				AlignItems = FlexAlignItems.Start,
				RowGap = 7,
				ColumnGap = 5
			};
			new Grid().Add(outer);
			outer.Add(inner);
			for (int i = 0; i < 3; i++)
				inner.Add(new FixedSizeLabel(20, 10));

			Assert.Equal(new Size(45, 27), ((IFlexLayout)outer).CrossPlatformMeasure(45, double.PositiveInfinity));
		}

		class MeasurableFlexLayout2 : FlexLayout
		{
			protected override Size MeasureOverride(double widthConstraint, double heightConstraint) =>
				((IFlexLayout)this).CrossPlatformMeasure(widthConstraint, heightConstraint);
		}

		[Fact]
		public void LegacyParentCanMeasureANestedFlexLayout2()
		{
			var outer = CreateLegacyLayout();
			outer.AlignItems = FlexAlignItems.Start;
			var inner = new MeasurableFlexLayout2 { AlignItems = FlexAlignItems.Start, ColumnGap = 5 };
			new Grid().Add(outer);
			outer.Add(inner);
			inner.Add(new FixedSizeLabel(20, 10));
			inner.Add(new FixedSizeLabel(20, 10));

			Assert.Equal(new Size(45, 10),
				((IFlexLayout)outer).CrossPlatformMeasure(double.PositiveInfinity, double.PositiveInfinity));
		}

		[Fact]
		public void LegacyLayoutKeepsItsExistingShrinkBehavior()
		{
			var layout = CreateLegacyLayout();
			layout.AlignItems = FlexAlignItems.Start;
			new Grid().Add(layout);
			for (int i = 0; i < 6; i++)
				layout.Add(new FixedSizeLabel(128, 20));
			var flexLayout = (IFlexLayout)layout;

			flexLayout.CrossPlatformMeasure(300, 100);
			Assert.Equal(684, flexLayout.GetFlexFrame(layout[5]).Right, 2);
		}

		[Theory]
		[InlineData(-1)]
		[InlineData(double.NaN)]
		[InlineData(double.PositiveInfinity)]
		[InlineData(1e40)]
		public void InvalidGapsAreRejected(double gap)
		{
			var layout = new FlexLayout { RowGap = 2, ColumnGap = 3 };
			layout.RowGap = gap;
			layout.ColumnGap = gap;
			Assert.Equal(2, layout.RowGap);
			Assert.Equal(3, layout.ColumnGap);
		}
	}
}
