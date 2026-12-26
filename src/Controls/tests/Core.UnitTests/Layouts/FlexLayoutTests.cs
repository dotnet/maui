using System;
using System.Transactions;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Layouts;
using Microsoft.Maui.Primitives;
using NSubstitute;
using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests.Layouts
{
	[CollectionDefinition(nameof(FlexLayoutTests), DisableParallelization = true)]
	public sealed class FlexLayoutTestCollection;

	[Collection(nameof(FlexLayoutTests))]
	[Category("Layout")]
	public class FlexLayoutTests
	{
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

		class BasisSettingView : View
		{
			protected override Size MeasureOverride(double widthConstraint, double heightConstraint)
			{
				FlexLayout.SetBasis(this, new FlexBasis(80));
				return new Size(40, 20);
			}
		}

		[Theory]
		[InlineData(true, false)]
		[InlineData(true, true)]
		[InlineData(false, false)]
		public void ParentMeasuresVisibleNestedFlexLayoutAtItsAllocatedSize(bool visible, bool explicitContentSize)
		{
			var parent = new FlexLayout();
			var root = new Grid();
			if (explicitContentSize)
				AttachWithExplicitContentSizing(root, parent);
			else
				root.Add(parent);

			var handler = Substitute.For<IViewHandler>();
			handler.GetDesiredSize(Arg.Any<double>(), Arg.Any<double>())
				.Returns(args => new Size(args.ArgAt<double>(0), args.ArgAt<double>(1)));
			var nested = new FlexLayout
			{
				WidthRequest = 80,
				HeightRequest = 30,
				Margin = new Thickness(3, 5),
				IsVisible = visible,
				Handler = handler
			};
			parent.Add(nested);

			((IFlexLayout)parent).CrossPlatformMeasure(240, 120);

			if (visible)
			{
				handler.Received(1).GetDesiredSize(80, 30);
				Assert.Equal(new Size(86, 40), ((IView)nested).DesiredSize);
			}
			else
			{
				handler.DidNotReceiveWithAnyArgs().GetDesiredSize(default, default);
			}
		}

		[Theory]
		[InlineData(FlexDirection.Row)]
		[InlineData(FlexDirection.Column)]
		public void ParentClampsNestedFlexLayoutMeasureWhenMarginsExceedCrossAxis(FlexDirection direction)
		{
			var parent = new FlexLayout { Direction = direction };
			var root = new Grid { parent };
			var handler = Substitute.For<IViewHandler>();
			var nested = new FlexLayout
			{
				Margin = direction == FlexDirection.Row ? new Thickness(0, 15) : new Thickness(15, 0),
				Handler = handler
			};
			FlexLayout.SetGrow(nested, 1);
			parent.Add(nested);

			((IFlexLayout)parent).CrossPlatformMeasure(20, 20);

			if (direction == FlexDirection.Row)
				handler.Received(1).GetDesiredSize(20, 0);
			else
				handler.Received(1).GetDesiredSize(0, 20);
		}

		[Fact]
		public void LegacyLayoutUsesBasisSetDuringMeasure()
		{
			var root = new Grid();
			var layout = new FlexLayout();
			root.Add(layout);
			layout.Add(new BasisSettingView());

			IFlexLayout flexLayout = layout;
			Assert.Equal(new Size(80, 20), flexLayout.CrossPlatformMeasure(100, double.PositiveInfinity));
		}

		class FixedSizeLabel : Label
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
			var flexLayout = new FlexLayout() as IFlexLayout;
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
			var flexLayout = new FlexLayout() as IFlexLayout;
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

		// A pure Core view without an explicit size, which measures to the given size
		static IView CreateCoreView(Size size)
		{
			var view = Substitute.For<IView>();
			view.Width.Returns(Dimension.Unset);
			view.Height.Returns(Dimension.Unset);
			view.Measure(Arg.Any<double>(), Arg.Any<double>()).Returns(size);
			return view;
		}

		(IFlexLayout, IView) SetUpUnconstrainedTest(Action<FlexLayout> configure = null)
		{
			var root = new Grid(); // FlexLayout requires a parent, at least for now

			var controlsFlexLayout = new FlexLayout();
			configure?.Invoke(controlsFlexLayout);

			var flexLayout = controlsFlexLayout as IFlexLayout;

			var view = CreateCoreView(new Size(100, 100));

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

		[Theory]
		[InlineData(FlexDirection.Row, false, 0)]
		[InlineData(FlexDirection.Column, false, 0)]
		[InlineData(FlexDirection.Row, true, 8)]
		public void CenterUnconstrainedCrossAxisIncludesChildPadding(FlexDirection direction, bool useAlignSelf, double padding)
		{
			var root = new Grid();
			var flexLayout = new FlexLayout
			{
				Direction = direction,
				AlignItems = useAlignSelf ? FlexAlignItems.Start : FlexAlignItems.Center,
				Padding = padding
			};
			var smallChild = new FixedSizeLabel(100, 20);
			var paddedChild = new Label { Padding = 12 };
			var paddedSize = new Size(100 + paddedChild.Padding.HorizontalThickness, 20 + paddedChild.Padding.VerticalThickness);
			var handler = Substitute.For<IViewHandler>();
			handler.GetDesiredSize(Arg.Any<double>(), Arg.Any<double>()).Returns(paddedSize);
			paddedChild.Handler = handler;

			if (useAlignSelf)
			{
				FlexLayout.SetAlignSelf(smallChild, FlexAlignSelf.Center);
				FlexLayout.SetAlignSelf(paddedChild, FlexAlignSelf.Center);
			}

			root.Add(flexLayout);
			flexLayout.Add(smallChild);
			flexLayout.Add(paddedChild);

			var horizontal = direction == FlexDirection.Row || direction == FlexDirection.RowReverse;
			var measure = flexLayout.CrossPlatformMeasure(
				horizontal ? 400 : double.PositiveInfinity,
				horizontal ? double.PositiveInfinity : 400);

			Assert.Equal((horizontal ? paddedSize.Height : paddedSize.Width) + padding * 2, horizontal ? measure.Height : measure.Width);

			flexLayout.CrossPlatformArrange(new Rect(Point.Zero, measure));

			var smallFrame = flexLayout.GetFlexFrame(smallChild);
			var paddedFrame = flexLayout.GetFlexFrame(paddedChild);
			var expectedOffset = (horizontal ? paddedSize.Height - 20 : paddedSize.Width - 100) / 2;

			Assert.Equal(expectedOffset, horizontal ? smallFrame.Y : smallFrame.X);
			Assert.Equal(0, horizontal ? paddedFrame.Y : paddedFrame.X);
			Assert.Equal(expectedOffset + padding, horizontal ? smallChild.Frame.Y : smallChild.Frame.X);
			Assert.Equal(padding, horizontal ? paddedChild.Frame.Y : paddedChild.Frame.X);
			Assert.Equal(paddedSize, paddedFrame.Size);
		}

		[Fact]
		public void CenterWrappedUnconstrainedHeightIncludesAllLines()
		{
			var root = new Grid();
			var flexLayout = new FlexLayout { AlignItems = FlexAlignItems.Center, Wrap = FlexWrap.Wrap };
			root.Add(flexLayout);
			flexLayout.Add(new FixedSizeLabel(100, 20));
			flexLayout.Add(new FixedSizeLabel(124, 44));

			var measure = flexLayout.CrossPlatformMeasure(150, double.PositiveInfinity);

			Assert.Equal(64, measure.Height);
		}

		[Fact]
		public void FlexLayoutPaddingShouldBeAppliedCorrectly_RowDirection()
		{
			// Arrange
			var padding = 16;
			var root = new Grid();
			var flexLayout = new FlexLayout { Padding = padding };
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
			var flexLayout = new FlexLayout { Padding = padding, Direction = FlexDirection.Column };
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
			var flexLayout = new FlexLayout() { Direction = FlexDirection.Row };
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
			var flexLayout = new FlexLayout() { Direction = FlexDirection.Column };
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
			var flexLayout = new FlexLayout() { Direction = FlexDirection.Row };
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
			var flexLayout = new FlexLayout() { Direction = FlexDirection.Row };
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
			var controlsFlexLayout = new FlexLayout();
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
			var controlsFlexLayout = new FlexLayout { Direction = FlexDirection.Column };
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
			var controlsFlexLayout = new FlexLayout { Direction = FlexDirection.Row };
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
			var controlsFlexLayout = new FlexLayout { Direction = FlexDirection.Row };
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
			var controlsFlexLayout = new FlexLayout { Direction = FlexDirection.Row };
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
			var controlsFlexLayout = new FlexLayout { Direction = direction };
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

		[Fact]
		public void WrappedExplicitBordersWithMarginAreMeasuredAtRequestedHeight_Issue41519()
		{
			var root = new Grid();
			var controlsFlexLayout = new FlexLayout
			{
				Direction = FlexDirection.Row,
				Wrap = FlexWrap.Wrap,
				AlignItems = FlexAlignItems.Center
			};
			var flexLayout = (IFlexLayout)controlsFlexLayout;

			root.Add(controlsFlexLayout);
			var borders = new Border[6];
			var measuredHeights = new double[6];
			for (var i = 0; i < borders.Length; i++)
			{
				var index = i;
				var handler = Substitute.For<IViewHandler>();
				handler.GetDesiredSize(Arg.Any<double>(), Arg.Any<double>())
					.Returns(args =>
					{
						measuredHeights[index] = args.ArgAt<double>(1);
						return new Size(100, Math.Min(100, measuredHeights[index]));
					});

				borders[i] = new Border
				{
					WidthRequest = 100,
					HeightRequest = 100,
					Margin = new Thickness(10),
					Handler = handler
				};
				flexLayout.Add(borders[i]);
			}

			_ = flexLayout.CrossPlatformMeasure(400, 240);
			flexLayout.CrossPlatformArrange(new Rect(0, 0, 400, 240));

			Assert.True(flexLayout.GetFlexFrame(borders[3]).Y > flexLayout.GetFlexFrame(borders[0]).Y);
			Assert.All(measuredHeights, height => Assert.True(height >= 100, $"Expected at least 100, got {height}"));
		}

		[Theory]
		[InlineData(0)]
		[InlineData(10)]
		public void ExplicitCrossAxisWidthIsUsedToMeasureAutoHeight(double horizontalMargin)
		{
			const double requestedWidth = 100;
			var root = new Grid();
			var layout = new FlexLayout { Direction = FlexDirection.Column, AlignItems = FlexAlignItems.Start };
			root.Add(layout);

			var handler = Substitute.For<IViewHandler>();
			handler.GetDesiredSize(Arg.Any<double>(), Arg.Any<double>())
				.Returns(args =>
				{
					var width = args.ArgAt<double>(0);
					return new Size(requestedWidth, width <= requestedWidth ? 60 : 20);
				});
			var view = new View
			{
				WidthRequest = requestedWidth,
				Margin = new Thickness(horizontalMargin, 0),
				Handler = handler
			};
			layout.Add(view);

			var flexLayout = (IFlexLayout)layout;
			_ = flexLayout.CrossPlatformMeasure(400, 200);
			flexLayout.CrossPlatformArrange(new Rect(0, 0, 400, 200));

			Assert.Equal(new Size(requestedWidth, 60), view.Frame.Size);
			handler.Received().GetDesiredSize(requestedWidth, Arg.Any<double>());
		}

		[Theory]
		[InlineData(FlexDirection.Row, true)]
		[InlineData(FlexDirection.Row, false)]
		[InlineData(FlexDirection.Column, true)]
		[InlineData(FlexDirection.Column, false)]
		public void BorderWithSingleSizeRequestAndMarginMeasuresEachAxisIndependently(FlexDirection direction, bool requestWidth)
		{
			const double requestedSize = 100;
			var margin = new Thickness(10, 15);
			// Leave exactly enough space for the request and its margin on the explicit axis.
			var width = requestWidth ? requestedSize + margin.HorizontalThickness : 240;
			var height = requestWidth ? 240 : requestedSize + margin.VerticalThickness;
			var controlsFlexLayout = new FlexLayout { Direction = direction };
			var root = new Grid();
			root.Add(controlsFlexLayout);
			var flexLayout = (IFlexLayout)controlsFlexLayout;
			var handler = Substitute.For<IViewHandler>();
			var measured = new Size(double.NaN, double.NaN);
			handler.GetDesiredSize(Arg.Any<double>(), Arg.Any<double>())
				.Returns(args =>
				{
					measured = new Size(args.ArgAt<double>(0), args.ArgAt<double>(1));
					return requestWidth
						? new Size(Math.Min(requestedSize, measured.Width), measured.Height)
						: new Size(measured.Width, Math.Min(requestedSize, measured.Height));
				});
			var border = new Border { Margin = margin, Handler = handler };
			if (requestWidth)
				border.WidthRequest = requestedSize;
			else
				border.HeightRequest = requestedSize;
			flexLayout.Add(border);

			_ = flexLayout.CrossPlatformMeasure(width, height);
			flexLayout.CrossPlatformArrange(new Rect(0, 0, width, height));

			Assert.Equal(requestedSize, requestWidth ? measured.Width : measured.Height);
			Assert.Equal(requestWidth ? border.Frame.Height : border.Frame.Width,
				requestWidth ? measured.Height : measured.Width);
		}

		static View CreateHandlerBackedView(Size measuredSize)
		{
			var handler = Substitute.For<IViewHandler>();
			handler.GetDesiredSize(Arg.Any<double>(), Arg.Any<double>()).Returns(measuredSize);
			return new View { Handler = handler };
		}

		static IFlexLayout AttachWithExplicitContentSizing(Layout parent, FlexLayout layout)
		{
			const string switchName = "Microsoft.Maui.Controls.FlexLayout.UseExplicitContentSize";
			bool wasEnabled = AppContext.TryGetSwitch(switchName, out var enabled) && enabled;
			AppContext.SetSwitch(switchName, true);
			try
			{
				parent.Add(layout);
				return layout;
			}
			finally
			{
				AppContext.SetSwitch(switchName, wasEnabled);
			}
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void ExplicitItemsWithSymmetricMarginsKeepLegacyLineBreakUnlessOptedIn(bool optIn)
		{
			var root = new Grid();
			var layout = new FlexLayout { Wrap = FlexWrap.Wrap };
			if (optIn)
				AttachWithExplicitContentSizing(root, layout);
			else
				root.Add(layout);

			var first = CreateHandlerBackedView(new Size(40, 40));
			var second = CreateHandlerBackedView(new Size(40, 40));
			foreach (var view in new[] { first, second })
			{
				view.WidthRequest = 40;
				view.HeightRequest = 40;
				view.Margin = new Thickness(5, 0);
				layout.Add(view);
			}

			_ = layout.CrossPlatformMeasure(92, double.PositiveInfinity);
			layout.CrossPlatformArrange(new Rect(0, 0, 92, 80));

			Assert.Equal(new Rect(optIn ? 5 : 3, 0, 40, 40), first.Frame);
			Assert.Equal(optIn ? new Rect(5, 40, 40, 40) : new Rect(49, 0, 40, 40), second.Frame);
		}

		[Theory]
		[InlineData(false, true, 94, true)]
		[InlineData(true, true, 94, true)]
		[InlineData(false, false, 94, true)]
		[InlineData(true, false, 94, true)]
		[InlineData(false, false, 95, false)]
		[InlineData(true, false, 95, false)]
		public void AutoSizedItemWrapsWhenPrecedingFixedItemCannotShrink(
			bool hasBasis, bool fixedItemHasShrink, double availableWidth, bool wraps)
		{
			var flexLayout = AttachWithExplicitContentSizing(new Grid(), new FlexLayout { Wrap = FlexWrap.Wrap });
			var fixedSize = CreateHandlerBackedView(new Size(40, 40));
			fixedSize.WidthRequest = 40;
			fixedSize.Margin = new Thickness(10, 0, 0, 0);
			if (!fixedItemHasShrink)
				FlexLayout.SetShrink(fixedSize, 0);
			var autoSize = CreateHandlerBackedView(new Size(40, 40));
			autoSize.Margin = new Thickness(5, 0, 0, 0);
			FlexLayout.SetShrink(autoSize, 0);
			if (hasBasis)
				FlexLayout.SetBasis(autoSize, new FlexBasis(45));
			flexLayout.Add(fixedSize);
			flexLayout.Add(autoSize);

			var measured = flexLayout.CrossPlatformMeasure(availableWidth, double.PositiveInfinity);
			flexLayout.CrossPlatformArrange(new Rect(0, 0, availableWidth, measured.Height));

			Assert.Equal(new Rect(10, 0, 40, 40), fixedSize.Frame);
			Assert.Equal(wraps ? new Rect(5, 40, 40, 40) : new Rect(55, 0, 40, 40), autoSize.Frame);
			Assert.Equal(wraps ? 80 : 40, measured.Height);
		}

		[Theory]
		[InlineData(FlexDirection.Row, 85, false)]
		[InlineData(FlexDirection.Row, 84, true)]
		[InlineData(FlexDirection.Column, 85, false)]
		[InlineData(FlexDirection.Column, 84, true)]
		public void AutoSizedItemWrapsOnlyWhenItsOuterSizeDoesNotFit(FlexDirection direction, double available, bool wraps)
		{
			var flexLayout = AttachWithExplicitContentSizing(new Grid(), new FlexLayout { Direction = direction, Wrap = FlexWrap.Wrap });
			bool isRow = direction == FlexDirection.Row;
			var fixedSize = CreateHandlerBackedView(new Size(40, 40));
			if (isRow)
				fixedSize.WidthRequest = 40;
			else
				fixedSize.HeightRequest = 40;
			var autoSize = CreateHandlerBackedView(new Size(40, 40));
			autoSize.Margin = isRow ? new Thickness(0, 0, 5, 0) : new Thickness(0, 0, 0, 5);
			FlexLayout.SetShrink(fixedSize, 0);
			FlexLayout.SetShrink(autoSize, 0);
			flexLayout.Add(fixedSize);
			flexLayout.Add(autoSize);

			var measured = isRow
				? flexLayout.CrossPlatformMeasure(available, double.PositiveInfinity)
				: flexLayout.CrossPlatformMeasure(double.PositiveInfinity, available);
			Assert.Equal(isRow ? new Size(wraps ? 45 : 85, wraps ? 80 : 40) : new Size(wraps ? 80 : 40, wraps ? 45 : 85), measured);

			flexLayout.CrossPlatformArrange(new Rect(Point.Zero, measured));

			Assert.Equal(new Rect(0, 0, 40, 40), fixedSize.Frame);
			var secondPosition = isRow != wraps ? new Point(40, 0) : new Point(0, 40);
			Assert.Equal(new Rect(secondPosition, new Size(40, 40)), autoSize.Frame);
		}

		// A wrapping FlexLayout whose items have an explicit size and a margin was measured
		// taller than it is arranged: the measure pass counted each item's margin twice
		// (DesiredSize already includes it), so fewer items fit per line and the extra height
		// was then spread between the lines by AlignContent=Stretch.
		[Theory]
		[InlineData(FlexDirection.Row)]
		[InlineData(FlexDirection.Column)]
		public void WrappedItemsWithExplicitSizeAndMarginMeasureToArrangedSize(FlexDirection direction)
		{
			const int itemCount = 100;
			const double itemSize = 60;
			const double margin = 2;
			const double slot = itemSize + 2 * margin;
			const double containerSize = 10 * slot;

			var root = new Grid();
			var flexLayout = AttachWithExplicitContentSizing(root, new FlexLayout { Direction = direction, Wrap = FlexWrap.Wrap });

			var items = new View[itemCount];
			for (int i = 0; i < itemCount; i++)
			{
				items[i] = CreateHandlerBackedView(new Size(itemSize, itemSize));
				items[i].WidthRequest = itemSize;
				items[i].HeightRequest = itemSize;
				items[i].Margin = new Thickness(margin);
				flexLayout.Add(items[i]);
			}

			bool isRow = direction == FlexDirection.Row;

			// Measured with the container's explicit main-axis size and an unconstrained cross
			// axis, as a ScrollView with Orientation=Both does
			var measured = isRow
				? flexLayout.CrossPlatformMeasure(containerSize, double.PositiveInfinity)
				: flexLayout.CrossPlatformMeasure(double.PositiveInfinity, containerSize);

			Assert.Equal(new Size(containerSize, containerSize), measured);

			flexLayout.CrossPlatformArrange(new Rect(Point.Zero, measured));

			for (int i = 0; i < itemCount; i++)
			{
				var line = i / 10;
				var position = i % 10;
				var (x, y) = isRow ? (position, line) : (line, position);

				Assert.Equal(new Rect(x * slot + margin, y * slot + margin, itemSize, itemSize), items[i].Frame);
			}
		}

		[Fact]
		public void ExplicitlySizedItemWithAsymmetricMarginIsArrangedWithinMeasuredSize()
		{
			var root = new Grid();
			var flexLayout = AttachWithExplicitContentSizing(root, new FlexLayout());

			var view = CreateHandlerBackedView(new Size(40, 20));
			view.WidthRequest = 40;
			view.HeightRequest = 20;
			view.Margin = new Thickness(20, 10, 0, 0);
			flexLayout.Add(view);

			var measured = flexLayout.CrossPlatformMeasure(double.PositiveInfinity, double.PositiveInfinity);
			flexLayout.CrossPlatformArrange(new Rect(Point.Zero, measured));

			Assert.Equal(new Size(60, 30), measured);
			Assert.Equal(new Rect(20, 10, 40, 20), view.Frame);
		}

		[Theory]
		[InlineData(FlexDirection.Row, 92, true)]
		[InlineData(FlexDirection.Row, 100, false)]
		[InlineData(FlexDirection.Column, 92, true)]
		[InlineData(FlexDirection.Column, 100, false)]
		public void ExplicitlySizedItemsWrapWhenTheirMarginsDoNotFit(FlexDirection direction, double available, bool wraps)
		{
			var root = new Grid();
			var flexLayout = AttachWithExplicitContentSizing(root, new FlexLayout { Direction = direction, Wrap = FlexWrap.Wrap });

			var items = new View[2];
			for (int i = 0; i < items.Length; i++)
			{
				var item = CreateHandlerBackedView(new Size(40, 40));
				item.WidthRequest = 40;
				item.HeightRequest = 40;
				item.Margin = new Thickness(5);
				FlexLayout.SetShrink(item, 0);
				flexLayout.Add(item);
				items[i] = item;
			}

			bool isRow = direction == FlexDirection.Row;
			var measured = isRow
				? flexLayout.CrossPlatformMeasure(available, double.PositiveInfinity)
				: flexLayout.CrossPlatformMeasure(double.PositiveInfinity, available);
			Assert.Equal(wraps ? 100 : 50, isRow ? measured.Height : measured.Width);

			flexLayout.CrossPlatformArrange(new Rect(0, 0, isRow ? available : measured.Width, isRow ? measured.Height : available));

			Assert.Equal(new Rect(5, 5, 40, 40), items[0].Frame);
			var secondPosition = isRow != wraps ? new Point(55, 5) : new Point(5, 55);
			Assert.Equal(new Rect(secondPosition, new Size(40, 40)), items[1].Frame);
		}

		[Theory]
		[InlineData(FlexDirection.Row, true, true)]
		[InlineData(FlexDirection.Column, true, true)]
		[InlineData(FlexDirection.Row, true, false)]
		[InlineData(FlexDirection.Row, false, true)]
		public void ExplicitlySizedItemsWrapWhenShrinkCannotReduceTheirArrangedSize(
			FlexDirection direction, bool firstHasShrink, bool secondHasShrink)
		{
			var root = new Grid();
			var flexLayout = AttachWithExplicitContentSizing(root, new FlexLayout { Direction = direction, Wrap = FlexWrap.Wrap });

			bool isRow = direction == FlexDirection.Row;
			var items = new View[2];
			for (int i = 0; i < items.Length; i++)
			{
				var item = CreateHandlerBackedView(new Size(40, 40));
				item.WidthRequest = 40;
				item.HeightRequest = 40;
				item.Margin = isRow ? new Thickness(10, 0, 0, 0) : new Thickness(0, 10, 0, 0);
				if (!(i == 0 ? firstHasShrink : secondHasShrink))
					FlexLayout.SetShrink(item, 0);
				flexLayout.Add(item);
				items[i] = item;
			}

			var measured = isRow
				? flexLayout.CrossPlatformMeasure(92, double.PositiveInfinity)
				: flexLayout.CrossPlatformMeasure(double.PositiveInfinity, 92);
			Assert.Equal(isRow ? new Size(50, 80) : new Size(80, 50), measured);

			flexLayout.CrossPlatformArrange(new Rect(Point.Zero, measured));

			Assert.Equal(isRow ? new Rect(10, 0, 40, 40) : new Rect(0, 10, 40, 40), items[0].Frame);
			Assert.Equal(isRow ? new Rect(10, 40, 40, 40) : new Rect(40, 10, 40, 40), items[1].Frame);
		}

		[Theory]
		[InlineData(false, 85, true)]
		[InlineData(true, 85, true)]
		[InlineData(false, 90, false)]
		public void ExplicitlySizedItemWrapsBeforeCompressingMeasuredAutoSizedContent(
			bool explicitItemHasShrink, double availableWidth, bool wraps)
		{
			var root = new Grid();
			var flexLayout = AttachWithExplicitContentSizing(root, new FlexLayout { Wrap = FlexWrap.Wrap, AlignItems = FlexAlignItems.Start });

			var firstLine = CreateHandlerBackedView(new Size(85, 40));
			firstLine.WidthRequest = 85;
			var handler = Substitute.For<IViewHandler>();
			handler.GetDesiredSize(Arg.Any<double>(), Arg.Any<double>())
				.Returns(args => args.ArgAt<double>(0) < 40 ? new Size(args.ArgAt<double>(0), 40) : new Size(40, 20));
			var autoSized = new Label { Handler = handler };
			var explicitSize = CreateHandlerBackedView(new Size(40, 40));
			explicitSize.WidthRequest = 40;
			explicitSize.Margin = new Thickness(10, 0, 0, 0);
			if (!explicitItemHasShrink)
				FlexLayout.SetShrink(explicitSize, 0);
			flexLayout.Add(firstLine);
			flexLayout.Add(autoSized);
			flexLayout.Add(explicitSize);

			var measured = flexLayout.CrossPlatformMeasure(availableWidth, double.PositiveInfinity);
			Assert.Equal(new Size(wraps ? 85 : 90, wraps ? 100 : 80), measured);

			flexLayout.CrossPlatformArrange(new Rect(0, 0, availableWidth, measured.Height));

			Assert.Equal(new Rect(0, 40, 40, 20), autoSized.Frame);
			Assert.Equal(wraps ? new Rect(10, 60, 40, 40) : new Rect(50, 40, 40, 40), explicitSize.Frame);
		}

		[Theory]
		[InlineData(false, 92, true)]
		[InlineData(true, 92, true)]
		[InlineData(false, 100, false)]
		[InlineData(true, 100, false)]
		public void WrappingDoesNotRelyOnShrinkFromViewsThatKeepTheirDesiredWidth(
			bool useBasis, double availableWidth, bool wraps)
		{
			var flexLayout = AttachWithExplicitContentSizing(new Grid(), new FlexLayout { Wrap = FlexWrap.Wrap });
			var first = CreateHandlerBackedView(new Size(40, 40));
			first.Margin = new Thickness(10, 0, 0, 0);
			var second = CreateHandlerBackedView(new Size(40, 40));
			second.WidthRequest = 40;
			second.Margin = new Thickness(0, 0, 10, 0);

			if (useBasis)
			{
				first.WidthRequest = 40;
				FlexLayout.SetShrink(first, 0);
				FlexLayout.SetBasis(second, new FlexBasis(50));
			}
			else
			{
				first.HorizontalOptions = LayoutOptions.Start;
				FlexLayout.SetShrink(second, 0);
			}

			flexLayout.Add(first);
			flexLayout.Add(second);

			var measured = flexLayout.CrossPlatformMeasure(availableWidth, double.PositiveInfinity);
			Assert.Equal(wraps ? new Size(50, 80) : new Size(100, 40), measured);

			flexLayout.CrossPlatformArrange(new Rect(0, 0, availableWidth, measured.Height));
			Assert.Equal(new Rect(10, 0, 40, 40), first.Frame);
			Assert.Equal(wraps ? new Rect(0, 40, 40, 40) : new Rect(50, 0, 40, 40), second.Frame);
		}

		[Fact]
		public void WrappingDoesNotShrinkPreviouslyMeasuredAutoSizedContentWithMargin()
		{
			var flexLayout = AttachWithExplicitContentSizing(new Grid(), new FlexLayout { Wrap = FlexWrap.Wrap });
			var handler = Substitute.For<IViewHandler>();
			handler.GetDesiredSize(Arg.Any<double>(), Arg.Any<double>())
				.Returns(args => args.ArgAt<double>(0) < 40 ? new Size(args.ArgAt<double>(0), 40) : new Size(40, 20));
			var label = new Label { Handler = handler, Margin = new Thickness(10, 0, 0, 0) };
			var second = CreateHandlerBackedView(new Size(40, 20));
			second.WidthRequest = 40;
			second.Margin = new Thickness(0, 0, 10, 0);
			FlexLayout.SetShrink(second, 0);
			flexLayout.Add(label);
			flexLayout.Add(second);

			var measured = flexLayout.CrossPlatformMeasure(92, double.PositiveInfinity);
			flexLayout.CrossPlatformArrange(new Rect(Point.Zero, measured));

			Assert.Equal(new Size(50, 40), measured);
			Assert.Equal(new Rect(10, 0, 40, 20), label.Frame);
			Assert.Equal(new Rect(0, 20, 40, 20), second.Frame);
		}

		[Theory]
		[InlineData(false, false, false)]
		[InlineData(true, false, false)]
		[InlineData(false, true, false)]
		[InlineData(true, true, false)]
		[InlineData(false, true, true)]
		[InlineData(true, true, true)]
		public void AutoSizedBasisItemMeasuresAtItsFinalWidth(bool relative, bool grow, bool sharesLine)
		{
			var flexLayout = AttachWithExplicitContentSizing(new Grid(), new FlexLayout { Wrap = FlexWrap.Wrap });
			var handler = Substitute.For<IViewHandler>();
			handler.GetDesiredSize(Arg.Any<double>(), Arg.Any<double>())
				.Returns(args => args.ArgAt<double>(0) < 88 ? new Size(args.ArgAt<double>(0), 40) : new Size(88, 20));
			var label = new Label { Handler = handler, Margin = new Thickness(0, 0, 10, 0) };
			float basis = grow ? 62.5f : 95;
			FlexLayout.SetBasis(label, relative ? new FlexBasis(basis / 100, true) : new FlexBasis(basis));
			if (grow)
				FlexLayout.SetGrow(label, 1);
			flexLayout.Add(label);
			if (sharesLine)
			{
				var sibling = CreateHandlerBackedView(new Size(37.5, 20));
				sibling.WidthRequest = 37.5;
				flexLayout.Add(sibling);
			}

			var measured = flexLayout.CrossPlatformMeasure(100, double.PositiveInfinity);
			flexLayout.CrossPlatformArrange(new Rect(0, 0, 100, measured.Height));

			double contentWidth = sharesLine ? 52.5 : grow ? 90 : 85;
			double height = grow && !sharesLine ? 20 : 40;
			handler.Received().GetDesiredSize(contentWidth, Arg.Any<double>());
			Assert.Equal(new Size(grow ? 100 : 95, height), measured);
			Assert.Equal(new Rect(0, 0, contentWidth, height), label.Frame);
		}

		[Theory]
		[InlineData(true, true, 100, 75, 20, 2.5)]
		[InlineData(true, true, 85, 65, 40, 0)]
		[InlineData(true, false, 100, 75, 20, 0)]
		[InlineData(false, true, 100, 75, 20, 2.5)]
		public void GrowingAutoSizedBasisItemMeasuresWithMaximumExcludingMargin(
			bool horizontal, bool fill, double available, double mainSize, double crossSize, double offset)
		{
			var flexLayout = AttachWithExplicitContentSizing(new Grid(), new FlexLayout
			{
				Direction = horizontal ? FlexDirection.Row : FlexDirection.Column,
				Wrap = FlexWrap.Wrap
			});
			var handler = Substitute.For<IViewHandler>();
			handler.GetDesiredSize(Arg.Any<double>(), Arg.Any<double>())
				.Returns(args =>
				{
					// Model the handler's native maximum: it sees a constraint without margins.
					double main = Math.Min(75, args.ArgAt<double>(horizontal ? 0 : 1));
					double cross = main < 70 ? 40 : 20;
					return horizontal ? new Size(main, cross) : new Size(cross, main);
				});
			var label = new Label
			{
				Handler = handler,
				Margin = horizontal ? new Thickness(0, 0, 20, 0) : new Thickness(0, 0, 0, 20)
			};
			if (horizontal)
			{
				label.MaximumWidthRequest = 75;
				label.HorizontalOptions = fill ? LayoutOptions.Fill : LayoutOptions.Start;
			}
			else
			{
				label.MaximumHeightRequest = 75;
				label.VerticalOptions = fill ? LayoutOptions.Fill : LayoutOptions.Start;
			}
			FlexLayout.SetBasis(label, new FlexBasis(60));
			FlexLayout.SetGrow(label, 1);
			flexLayout.Add(label);

			var measured = horizontal
				? flexLayout.CrossPlatformMeasure(available, double.PositiveInfinity)
				: flexLayout.CrossPlatformMeasure(double.PositiveInfinity, available);

			if (horizontal && fill)
				handler.Received().GetDesiredSize(mainSize, Arg.Any<double>());
			else if (fill)
				handler.Received().GetDesiredSize(Arg.Any<double>(), mainSize);
			Assert.Equal(horizontal ? new Size(available, crossSize) : new Size(crossSize, available), measured);

			flexLayout.CrossPlatformArrange(new Rect(0, 0, measured.Width, measured.Height));

			Assert.Equal(horizontal ? new Rect(offset, 0, mainSize, crossSize) : new Rect(0, offset, crossSize, mainSize), label.Frame);
		}

		[Theory]
		[InlineData(95, false, false)]
		[InlineData(90, false, false)]
		[InlineData(89, true, false)]
		[InlineData(95, false, true)]
		[InlineData(90, false, true)]
		[InlineData(89, true, true)]
		public void BasisCanShrinkWithoutCompressingDesiredContentAndMargin(double available, bool wraps, bool basisFirst)
		{
			var flexLayout = AttachWithExplicitContentSizing(new Grid(), new FlexLayout { Wrap = FlexWrap.Wrap });
			var fixedItem = CreateHandlerBackedView(new Size(40, 20));
			fixedItem.WidthRequest = 40;
			FlexLayout.SetShrink(fixedItem, 0);
			var basisItem = CreateHandlerBackedView(new Size(40, 20));
			basisItem.WidthRequest = 40;
			basisItem.HorizontalOptions = LayoutOptions.Start;
			basisItem.Margin = new Thickness(0, 0, 10, 0);
			FlexLayout.SetBasis(basisItem, new FlexBasis(60));
			flexLayout.Add(basisFirst ? basisItem : fixedItem);
			flexLayout.Add(basisFirst ? fixedItem : basisItem);

			var measured = flexLayout.CrossPlatformMeasure(available, double.PositiveInfinity);
			flexLayout.CrossPlatformArrange(new Rect(0, 0, available, measured.Height));

			Assert.Equal(wraps ? 40 : 20, measured.Height);
			Assert.Equal(new Rect(basisFirst && !wraps ? available - 40 : 0, basisFirst && wraps ? 20 : 0, 40, 20), fixedItem.Frame);
			Assert.Equal(new Rect(!basisFirst && !wraps ? 40 : 0, !basisFirst && wraps ? 20 : 0, 40, 20), basisItem.Frame);
		}

		[Fact]
		public void BasisSlackDoesNotAllowAnotherItemToShrinkBelowItsMeasuredWidth()
		{
			var flexLayout = AttachWithExplicitContentSizing(new Grid(), new FlexLayout { Wrap = FlexWrap.Wrap });
			var label = new Label { Handler = Substitute.For<IViewHandler>() };
			label.Handler.GetDesiredSize(Arg.Any<double>(), Arg.Any<double>())
				.Returns(args => args.ArgAt<double>(0) < 55 ? new Size(args.ArgAt<double>(0), 40) : new Size(55, 20));
			var basisItem = CreateHandlerBackedView(new Size(40, 20));
			basisItem.WidthRequest = 40;
			basisItem.Margin = new Thickness(0, 0, 10, 0);
			FlexLayout.SetBasis(basisItem, new FlexBasis(0.6f, true));
			flexLayout.Add(label);
			flexLayout.Add(basisItem);

			var measured = flexLayout.CrossPlatformMeasure(100, double.PositiveInfinity);
			flexLayout.CrossPlatformArrange(new Rect(0, 0, 100, measured.Height));

			Assert.Equal(40, measured.Height);
			Assert.Equal(new Rect(0, 0, 55, 20), label.Frame);
			Assert.Equal(5, basisItem.Frame.X, 4);
			Assert.Equal(20, basisItem.Frame.Y);
			Assert.Equal(new Size(40, 20), basisItem.Frame.Size);
		}

		[Theory]
		[InlineData(96.6, false)]
		[InlineData(96.4, true)]
		public void FractionalExplicitSlotsWrapOnlyWhenTheyDoNotFit(double available, bool wraps)
		{
			var flexLayout = AttachWithExplicitContentSizing(new Grid(), new FlexLayout { Wrap = FlexWrap.Wrap });
			var items = new View[3];
			for (int i = 0; i < items.Length; i++)
			{
				var item = CreateHandlerBackedView(new Size(30, 20));
				item.WidthRequest = 30;
				item.Margin = new Thickness(1.1, 0);
				items[i] = item;
				flexLayout.Add(item);
			}

			var measured = flexLayout.CrossPlatformMeasure(available, double.PositiveInfinity);
			flexLayout.CrossPlatformArrange(new Rect(0, 0, available, measured.Height));

			Assert.Equal(wraps ? 40 : 20, measured.Height);
			Assert.Equal(wraps ? 20 : 0, items[2].Frame.Y);
			Assert.Equal(wraps ? 1.1 : 65.5, items[2].Frame.X, 4);
		}

		[Fact]
		public void ExplicitSizeIsClampedByMinimumSize()
		{
			var root = new Grid();
			var flexLayout = AttachWithExplicitContentSizing(root, new FlexLayout { Wrap = FlexWrap.Wrap });

			var views = new View[2];
			for (int i = 0; i < views.Length; i++)
			{
				views[i] = CreateHandlerBackedView(new Size(60, 40));
				views[i].WidthRequest = 60;
				views[i].HeightRequest = 20;
				views[i].MinimumHeightRequest = 40;
				views[i].VerticalOptions = LayoutOptions.Start;
				flexLayout.Add(views[i]);
			}

			var measured = flexLayout.CrossPlatformMeasure(60, double.PositiveInfinity);
			flexLayout.CrossPlatformArrange(new Rect(Point.Zero, measured));

			Assert.Equal(80, measured.Height);
			Assert.Equal(new Rect(0, 0, 60, 40), views[0].Frame);
			Assert.Equal(new Rect(0, 40, 60, 40), views[1].Frame);
		}

		[Fact]
		public void ExplicitCrossAxisSizeIsMeasuredAtArrangedSize()
		{
			var root = new Grid();
			var flexLayout = AttachWithExplicitContentSizing(root, new FlexLayout { Direction = FlexDirection.Column });

			double handlerMeasuredWidth = double.NaN;
			var handler = Substitute.For<IViewHandler>();
			handler.GetDesiredSize(Arg.Any<double>(), Arg.Any<double>())
				.Returns(args =>
				{
					handlerMeasuredWidth = args.ArgAt<double>(0);
					return new Size(80, 20);
				});

			var view = new View
			{
				WidthRequest = 100,
				MaximumWidthRequest = 80,
				Margin = new Thickness(10, 0),
				Handler = handler
			};
			flexLayout.Add(view);

			var measured = flexLayout.CrossPlatformMeasure(double.PositiveInfinity, double.PositiveInfinity);
			flexLayout.CrossPlatformArrange(new Rect(Point.Zero, measured));

			Assert.Equal(80, handlerMeasuredWidth);
			Assert.Equal(new Rect(10, 0, 80, 20), view.Frame);
		}

		[Fact]
		public void ExplicitCrossAxisSizeAccountsForLargerHandlerMeasurement()
		{
			var flexLayout = AttachWithExplicitContentSizing(new Grid(), new FlexLayout { Direction = FlexDirection.Column });
			var view = CreateHandlerBackedView(new Size(130, 32));
			view.WidthRequest = 94;
			view.HorizontalOptions = LayoutOptions.Start;
			view.Margin = new Thickness(10, 0);
			flexLayout.Add(view);

			var measured = flexLayout.CrossPlatformMeasure(double.PositiveInfinity, double.PositiveInfinity);
			Assert.Equal(new Size(150, 32), measured);

			flexLayout.CrossPlatformArrange(new Rect(Point.Zero, measured));
			Assert.Equal(new Rect(10, 0, 130, 32), view.Frame);
			Assert.Equal(130, flexLayout.GetFlexFrame(view).Width);

			view.WidthRequest = 110;
			flexLayout.CrossPlatformArrange(new Rect(Point.Zero, measured));
			Assert.Equal(110, flexLayout.GetFlexFrame(view).Width);
		}

		[Theory]
		[InlineData(FlexDirection.Row)]
		[InlineData(FlexDirection.Column)]
		public void ExplicitCrossAxisSizeClampedToZeroDoesNotStretch(FlexDirection direction)
		{
			var root = new Grid();
			var flexLayout = AttachWithExplicitContentSizing(root, new FlexLayout { Direction = direction });

			bool isRow = direction == FlexDirection.Row;
			var view = CreateHandlerBackedView(isRow ? new Size(40, 0) : new Size(0, 40));
			view.WidthRequest = isRow ? 40 : 30;
			view.HeightRequest = isRow ? 30 : 40;
			if (isRow)
				view.MaximumHeightRequest = 0;
			else
				view.MaximumWidthRequest = 0;
			view.Margin = new Thickness(5);
			flexLayout.Add(view);

			var measured = flexLayout.CrossPlatformMeasure(200, 200);
			Assert.Equal(isRow ? new Size(50, 10) : new Size(10, 50), measured);

			flexLayout.CrossPlatformArrange(new Rect(0, 0, 200, 200));
			Assert.Equal(isRow ? new Rect(5, 5, 40, 0) : new Rect(5, 5, 0, 40), flexLayout.GetFlexFrame(view));
		}

		[Fact]
		public void AbsoluteNestedFlexLayoutKeepsItsLeadingMargin()
		{
			var root = new Grid();
			var controlsFlexLayout = new FlexLayout();
			var flexLayout = AttachWithExplicitContentSizing(root, controlsFlexLayout);

			var nested = new FlexLayout
			{
				WidthRequest = 40,
				HeightRequest = 20,
				HorizontalOptions = LayoutOptions.Start,
				VerticalOptions = LayoutOptions.Start,
				Margin = new Thickness(20, 10, 0, 0)
			};
			AttachWithExplicitContentSizing(controlsFlexLayout, nested);
			nested.Position = FlexPosition.Absolute;

			_ = flexLayout.CrossPlatformMeasure(200, 200);
			flexLayout.CrossPlatformArrange(new Rect(0, 0, 200, 200));

			Assert.Equal(new Point(20, 10), nested.Frame.Location);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void ExplicitAbsoluteNestedFlexLayoutWithLeadingMarginsKeepsItsOrigin(bool useExplicitContentSizing)
		{
			var root = new Grid();
			var outer = new FlexLayout();
			var handler = Substitute.For<IViewHandler>();
			var nested = new FlexLayout
			{
				Position = FlexPosition.Absolute,
				WidthRequest = 80,
				HeightRequest = 40,
				Margin = new Thickness(20, 10, 0, 0),
				Handler = handler
			};
			if (useExplicitContentSizing)
			{
				AttachWithExplicitContentSizing(root, outer);
				AttachWithExplicitContentSizing(outer, nested);
			}
			else
			{
				root.Add(outer);
				outer.Add(nested);
			}

			handler.GetDesiredSize(Arg.Any<double>(), Arg.Any<double>())
				.Returns(_ => nested.CrossPlatformMeasure(80, 40));

			var measured = outer.CrossPlatformMeasure(double.PositiveInfinity, 200);
			outer.CrossPlatformArrange(new Rect(Point.Zero, measured));

			Assert.Equal(new Rect(20, 10, 80, 40), nested.Frame);
			Assert.Equal(new Size(100, 50), measured);
			handler.Received(1).GetDesiredSize(80, 40);
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(false, true)]
		public void ExplicitNestedFlexLayoutArrangesAtItsMeasuredSize(bool useStartOptions, bool useMargins)
		{
			var root = new Grid();
			var outer = new FlexLayout();
			if (useMargins)
				AttachWithExplicitContentSizing(root, outer);
			else
				root.Add(outer);

			outer.Add(new FixedSizeLabel(60, 40));

			var handler = Substitute.For<IViewHandler>();
			var nested = new FlexLayout { WidthRequest = 80, HeightRequest = 40, Handler = handler };
			if (useStartOptions)
			{
				nested.HorizontalOptions = LayoutOptions.Start;
				nested.VerticalOptions = LayoutOptions.Start;
			}

			if (useMargins)
			{
				nested.Margin = new Thickness(10, 5);
				AttachWithExplicitContentSizing(outer, nested);
			}
			else
			{
				outer.Add(nested);
			}

			handler.GetDesiredSize(80, 40).Returns(_ => nested.CrossPlatformMeasure(80, 40));

			outer.CrossPlatformMeasure(240, 80);
			((IFlexLayout)outer).CrossPlatformArrange(new Rect(0, 0, 240, 80));

			Assert.Equal(useMargins ? new Size(100, 50) : new Size(80, 40), ((IView)nested).DesiredSize);
			Assert.Equal(useMargins ? new Rect(70, 5, 80, 40) : new Rect(60, 0, 80, 40), nested.Frame);
		}

		[Fact]
		public void ExplicitNestedFlexLayoutWithLeadingMarginFitsLegacySlot()
		{
			var outer = new FlexLayout { IsClippedToBounds = true };
			new Grid().Add(outer);

			var handler = Substitute.For<IViewHandler>();
			var nested = new FlexLayout
			{
				WidthRequest = 80,
				HeightRequest = 40,
				Margin = new Thickness(20, 10, 0, 0),
				Handler = handler
			};
			outer.Add(nested);
			handler.GetDesiredSize(Arg.Any<double>(), Arg.Any<double>())
				.Returns(_ => nested.CrossPlatformMeasure(80, 40));

			outer.CrossPlatformMeasure(100, 50);
			((IFlexLayout)outer).CrossPlatformArrange(new Rect(0, 0, 100, 50));

			Assert.Equal(new Rect(20, 10, 80, 40), nested.Frame);
			handler.Received(1).GetDesiredSize(80, 40);
		}

		[Fact]
		public void BasisSizedNestedFlexLayoutWithLeadingMarginFitsItsSlot()
		{
			var outer = new FlexLayout();
			new Grid().Add(outer);

			var handler = Substitute.For<IViewHandler>();
			var nested = new FlexLayout
			{
				HorizontalOptions = LayoutOptions.Start,
				IsClippedToBounds = true,
				Margin = new Thickness(10, 0, 0, 0),
				Handler = handler
			};
			nested.Add(new FixedSizeLabel(90, 40));
			FlexLayout.SetBasis(nested, new FlexBasis(100));
			outer.Add(nested);
			handler.GetDesiredSize(Arg.Any<double>(), Arg.Any<double>())
				.Returns(args => nested.CrossPlatformMeasure(args.ArgAt<double>(0), args.ArgAt<double>(1)));

			outer.CrossPlatformMeasure(120, 40);
			((IFlexLayout)outer).CrossPlatformArrange(new Rect(0, 0, 120, 40));

			Assert.Equal(new Rect(10, 0, 90, 40), nested.Frame);
			handler.Received(1).GetDesiredSize(90, 40);
		}

		[Fact]
		public void GrowingAndStretchingNestedFlexLayoutWithMarginsFitsItsSlot()
		{
			var outer = new FlexLayout();
			new Grid().Add(outer);

			var handler = Substitute.For<IViewHandler>();
			var nested = new FlexLayout
			{
				IsClippedToBounds = true,
				Margin = new Thickness(10, 5, 0, 0),
				Handler = handler
			};
			nested.Add(new FixedSizeLabel(90, 45));
			FlexLayout.SetGrow(nested, 1);
			outer.Add(nested);
			handler.GetDesiredSize(Arg.Any<double>(), Arg.Any<double>())
				.Returns(args => nested.CrossPlatformMeasure(args.ArgAt<double>(0), args.ArgAt<double>(1)));

			outer.CrossPlatformMeasure(100, 50);
			((IFlexLayout)outer).CrossPlatformArrange(new Rect(0, 0, 100, 50));

			Assert.Equal(new Rect(10, 5, 90, 45), nested.Frame);
			handler.Received(1).GetDesiredSize(90, 45);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void WrappingNestedFlexLayoutWithLeadingCrossAxisMarginFitsItsLine(bool isColumn)
		{
			var outer = new FlexLayout
			{
				Direction = isColumn ? FlexDirection.Column : FlexDirection.Row,
				Wrap = FlexWrap.Wrap,
				AlignContent = FlexAlignContent.Start,
				IsClippedToBounds = true
			};
			new Grid().Add(outer);

			var handler = Substitute.For<IViewHandler>();
			var nested = new FlexLayout
			{
				Margin = isColumn ? new Thickness(10, 0, 0, 0) : new Thickness(0, 10, 0, 0),
				Handler = handler
			};
			FlexLayout.SetBasis(nested, new FlexBasis(60));
			outer.Add(nested);
			outer.Add(isColumn
				? new FixedSizeLabel(50, 40) { WidthRequest = 50, HeightRequest = 40 }
				: new FixedSizeLabel(40, 50) { WidthRequest = 40, HeightRequest = 50 });

			var available = isColumn ? new Size(50, 120) : new Size(120, 50);
			var measured = outer.CrossPlatformMeasure(
				isColumn ? double.PositiveInfinity : available.Width,
				isColumn ? available.Height : double.PositiveInfinity);
			outer.CrossPlatformArrange(new Rect(Point.Zero, available));

			Assert.Equal(isColumn ? new Rect(10, 0, 40, 60) : new Rect(0, 10, 60, 40), nested.Frame);
			Assert.Equal(isColumn ? new Size(50, 100) : new Size(100, 50), measured);
			handler.Received(1).GetDesiredSize(isColumn ? 40 : 60, isColumn ? 60 : 40);
		}

		[Fact]
		public void WrappingNestedFlexLayoutMeasuresWithFullCrossAxisSpaceWhenMainAxisIsUnbounded()
		{
			var outer = new FlexLayout
			{
				Wrap = FlexWrap.Wrap,
				AlignContent = FlexAlignContent.Start,
				IsClippedToBounds = true
			};
			new Grid().Add(outer);

			var handler = Substitute.For<IViewHandler>();
			var nested = new FlexLayout { Margin = new Thickness(0, 10, 0, 0), Handler = handler };
			FlexLayout.SetBasis(nested, new FlexBasis(60));
			outer.Add(nested);
			outer.Add(new FixedSizeLabel(40, 50) { WidthRequest = 40, HeightRequest = 50 });

			outer.CrossPlatformMeasure(double.PositiveInfinity, 50);
			outer.CrossPlatformArrange(new Rect(0, 0, 120, 50));

			handler.Received(1).GetDesiredSize(60, 40);
			Assert.Equal(new Rect(0, 10, 60, 40), nested.Frame);
		}

		[Fact]
		public void ShrinkingNestedFlexLayoutArrangesWithinItsSlot()
		{
			var outer = new FlexLayout();
			new Grid().Add(outer);

			var fixedItem = new FixedSizeLabel(100, 40) { WidthRequest = 100 };
			FlexLayout.SetShrink(fixedItem, 0);
			outer.Add(fixedItem);

			var handler = Substitute.For<IViewHandler>();
			var nested = new FlexLayout { WidthRequest = 80, HeightRequest = 40, Handler = handler };
			handler.GetDesiredSize(Arg.Any<double>(), Arg.Any<double>()).Returns(new Size(80, 40));
			outer.Add(nested);

			outer.CrossPlatformMeasure(140, 40);
			outer.CrossPlatformArrange(new Rect(0, 0, 140, 40));

			handler.Received(1).GetDesiredSize(40, 40);
			Assert.Equal(new Rect(100, 0, 40, 40), nested.Frame);

			outer.CrossPlatformArrange(new Rect(0, 0, 180, 40));
			Assert.Equal(new Rect(100, 0, 80, 40), nested.Frame);
		}

		[Fact]
		public void GrowingNestedFlexLayoutIsMeasuredAgainAtItsUnchangedSlot()
		{
			var root = new Grid();
			var outer = new FlexLayout();
			root.Add(outer);
			outer.Add(new FixedSizeLabel(60, 40));

			var handler = Substitute.For<IViewHandler>();
			var nested = new FlexLayout { Handler = handler };
			FlexLayout.SetGrow(nested, 1);
			outer.Add(nested);
			handler.GetDesiredSize(180, 40).Returns(_ => nested.CrossPlatformMeasure(180, 40));

			outer.CrossPlatformMeasure(240, 40);
			nested.Add(new FixedSizeLabel(50, 20));
			outer.CrossPlatformMeasure(240, 40);

			handler.Received(2).GetDesiredSize(180, 40);
			Assert.Equal(50, ((IView)nested).DesiredSize.Width);
		}

		[Theory]
		[InlineData(true)]
		[InlineData(false)]
		public void UnsizedAbsoluteNestedFlexLayoutIsMeasuredOnlyWhenVisible(bool isVisible)
		{
			var root = new Grid();
			var outer = new FlexLayout();
			root.Add(outer);

			var handler = Substitute.For<IViewHandler>();
			var nested = new FlexLayout { IsVisible = isVisible, Handler = handler };
			outer.Add(nested);
			nested.Position = FlexPosition.Absolute;

			outer.CrossPlatformMeasure(240, 40);

			if (isVisible)
				handler.Received(1).GetDesiredSize(0, 0);
			else
				handler.DidNotReceive().GetDesiredSize(Arg.Any<double>(), Arg.Any<double>());
		}

		[Fact]
		public void ExplicitSizeSetOnNestedFlexLayoutItemAfterAddingIsUsed()
		{
			var root = new Grid();
			var controlsFlexLayout = new FlexLayout { Direction = FlexDirection.Column };
			var flexLayout = AttachWithExplicitContentSizing(root, controlsFlexLayout);

			var nested = AttachWithExplicitContentSizing(controlsFlexLayout, new FlexLayout { Direction = FlexDirection.Column });

			double handlerMeasuredWidth = double.NaN;
			var handler = Substitute.For<IViewHandler>();
			handler.GetDesiredSize(Arg.Any<double>(), Arg.Any<double>())
				.Returns(args =>
				{
					handlerMeasuredWidth = args.ArgAt<double>(0);
					return new Size(handlerMeasuredWidth, 20);
				});

			var view = new View { Handler = handler };
			nested.Add(view);

			view.WidthRequest = 80;
			view.Margin = new Thickness(10, 0);

			var measured = flexLayout.CrossPlatformMeasure(160, double.PositiveInfinity);
			flexLayout.CrossPlatformArrange(new Rect(Point.Zero, measured));

			Assert.Equal(80, handlerMeasuredWidth);
			Assert.Equal(80, nested.GetFlexFrame(view).Width);
		}

		static IFlexLayout SetUpNestedPositionTest(out FixedSizeLabel last)
		{
			var root = new Grid();
			var outer = new FlexLayout();
			root.Add(outer);

			last = new FixedSizeLabel(50, 40);
			outer.Add(new FixedSizeLabel(50, 40));
			outer.Add(last);

			return outer;
		}

		[Fact]
		public void NestedPositionSetBeforeParentIsApplied()
		{
			var outer = SetUpNestedPositionTest(out var last);
			var nested = new FlexLayout { Position = FlexPosition.Absolute, WidthRequest = 100, HeightRequest = 60 };

			outer.Insert(1, nested);
			_ = outer.CrossPlatformMeasure(300, 200);
			outer.CrossPlatformArrange(new Rect(0, 0, 300, 200));

			Assert.Equal(new Rect(0, 0, 100, 60), outer.GetFlexFrame(nested));
			Assert.Equal(50, outer.GetFlexFrame(last).X);
			Assert.Equal(50, last.Frame.X);
		}

		[Fact]
		public void NestedPositionIsKeptWhenLayoutIsRemovedAndAddedAgain()
		{
			var outer = SetUpNestedPositionTest(out _);
			var nested = new FlexLayout { WidthRequest = 100, HeightRequest = 60 };
			outer.Insert(1, nested);
			nested.Position = FlexPosition.Absolute;
			_ = outer.CrossPlatformMeasure(300, 200);
			var frameWhenSetAfterParent = outer.GetFlexFrame(nested);

			outer.Remove(nested);
			outer.Insert(1, nested);
			_ = outer.CrossPlatformMeasure(300, 200);

			Assert.Equal(new Rect(0, 0, 100, 60), frameWhenSetAfterParent);
			Assert.Equal(frameWhenSetAfterParent, outer.GetFlexFrame(nested));
		}

		[Fact]
		public void FlexLayoutWithNestedFlexLayoutCanBeRemovedAndReadded()
		{
			var label = new FixedSizeLabel(20, 10);
			IFlexLayout nested = new FlexLayout { label };
			IFlexLayout outer = new FlexLayout { new FixedSizeLabel(50, 40), nested };
			var grid = new Grid { outer };

			_ = outer.CrossPlatformMeasure(300, 200);
			var nestedFrame = outer.GetFlexFrame(nested);
			var labelFrame = nested.GetFlexFrame(label);

			grid.Remove(outer);
			grid.Add(outer);
			_ = outer.CrossPlatformMeasure(300, 200);

			Assert.Equal(nestedFrame, outer.GetFlexFrame(nested));
			Assert.Equal(labelFrame, nested.GetFlexFrame(label));
		}

		[Fact]
		public void NestedPositionIsRelativeByDefault()
		{
			var outer = SetUpNestedPositionTest(out var last);
			var nested = new FlexLayout { WidthRequest = 100, HeightRequest = 60 };

			outer.Insert(1, nested);
			_ = outer.CrossPlatformMeasure(300, 200);

			Assert.Equal(new Rect(50, 0, 100, 60), outer.GetFlexFrame(nested));
			Assert.Equal(150, outer.GetFlexFrame(last).X);
		}

		[Theory]
		[InlineData(FlexPosition.Relative)]
		[InlineData(FlexPosition.Absolute)]
		public void PositionHasNoEffectOutsideAFlexLayout(FlexPosition position)
		{
			var root = new Grid();
			var flexLayout = new FlexLayout { Position = position, AlignItems = FlexAlignItems.Start };
			root.Add(flexLayout);
			var first = new FixedSizeLabel(50, 40);
			var last = new FixedSizeLabel(50, 40);
			flexLayout.Add(first);
			flexLayout.Add(last);

			_ = (flexLayout as IFlexLayout).CrossPlatformMeasure(300, 200);

			Assert.Equal(new Rect(0, 0, 50, 40), flexLayout.GetFlexFrame(first));
			Assert.Equal(new Rect(50, 0, 50, 40), flexLayout.GetFlexFrame(last));
		}
	}
}
