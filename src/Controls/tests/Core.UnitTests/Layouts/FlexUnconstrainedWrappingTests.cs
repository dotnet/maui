using Microsoft.Maui.Graphics;
using Microsoft.Maui.Layouts;
using NSubstitute;
using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests.Layouts;

public class FlexUnconstrainedWrappingTests : BaseTestFixture
{
	[Theory]
	[InlineData(FlexDirection.Column)]
	[InlineData(FlexDirection.Row)]
	public void FiniteMeasureStillWrapsAfterUnboundedMeasure(FlexDirection direction)
	{
		var layout = new FlexLayout { Direction = direction, Wrap = FlexWrap.Wrap };
		new Grid().Add(layout);
		for (var i = 0; i < 2; i++)
		{
			var child = Substitute.For<IView>();
			child.Measure(Arg.Any<double>(), Arg.Any<double>()).Returns(new Size(100, 100));
			layout.Add(child);
		}
		var column = direction == FlexDirection.Column;
		var flexLayout = (IFlexLayout)layout;
		flexLayout.CrossPlatformMeasure(column ? 400 : double.PositiveInfinity, column ? double.PositiveInfinity : 400);

		flexLayout.CrossPlatformMeasure(column ? 400 : 150, column ? 150 : 400);

		var first = flexLayout.GetFlexFrame(layout[0]);
		var second = flexLayout.GetFlexFrame(layout[1]);
		Assert.True(column ? second.X > first.X : second.Y > first.Y);
		Assert.Equal(0, column ? second.Y : second.X);
		Assert.Equal(FlexWrap.Wrap, layout.Wrap);
	}

	[Theory]
	[InlineData(FlexDirection.Column, FlexWrap.NoWrap)]
	[InlineData(FlexDirection.Column, FlexWrap.Wrap)]
	[InlineData(FlexDirection.Row, FlexWrap.NoWrap)]
	[InlineData(FlexDirection.Row, FlexWrap.Wrap)]
	public void UnboundedMainAxisDoesNotWrapIntrinsicChildren(FlexDirection direction, FlexWrap wrap)
	{
		var layout = new FlexLayout { Direction = direction, Wrap = wrap, AlignItems = FlexAlignItems.Stretch };
		new Grid().Add(layout);
		for (var i = 0; i < 2; i++)
		{
			var child = Substitute.For<IView>();
			child.Measure(Arg.Any<double>(), Arg.Any<double>()).Returns(new Size(100, 100));
			layout.Add(child);
			layout.SetGrow(child, 1);
		}

		var column = direction == FlexDirection.Column;
		var measured = ((IFlexLayout)layout).CrossPlatformMeasure(column ? 400 : double.PositiveInfinity, column ? double.PositiveInfinity : 400);

		Assert.Equal(200, column ? measured.Height : measured.Width);
		var flexLayout = (IFlexLayout)layout;
		Assert.Equal(100, column ? flexLayout.GetFlexFrame(layout[0]).Height : flexLayout.GetFlexFrame(layout[0]).Width);
		Assert.Equal(100, column ? flexLayout.GetFlexFrame(layout[1]).Y : flexLayout.GetFlexFrame(layout[1]).X);
		Assert.Equal(wrap, layout.Wrap);
	}
}
