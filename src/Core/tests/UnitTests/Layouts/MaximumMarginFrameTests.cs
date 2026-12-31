using System;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Layouts;
using Microsoft.Maui.Primitives;
using NSubstitute;
using Xunit;

namespace Microsoft.Maui.UnitTests.Layouts
{
	public class MaximumMarginFrameTests
	{
		[Theory]
		[InlineData(400, 300, 30, 30)]
		[InlineData(340, 300, 30, 30)]
		[InlineData(400, 300, 10, 50)]
		[InlineData(400, 300, 0, 0)]
		public void MaximumConstrainsContentRatherThanItsMargin(double available, double maximum, double startMargin, double endMargin)
		{
			var view = Substitute.For<IView>();
			view.Width.Returns(Dimension.Unset);
			view.Height.Returns(Dimension.Unset);
			view.MaximumWidth.Returns(maximum);
			view.MaximumHeight.Returns(maximum);
			view.HorizontalLayoutAlignment.Returns(LayoutAlignment.Fill);
			view.VerticalLayoutAlignment.Returns(LayoutAlignment.Fill);
			view.Margin.Returns(new Thickness(startMargin, startMargin, endMargin, endMargin));
			var content = Math.Min(maximum, available - startMargin - endMargin);
			view.DesiredSize.Returns(new Size(content + startMargin + endMargin, content + startMargin + endMargin));

			var frame = view.ComputeFrame(new Rect(0, 0, available, available));

			Assert.Equal(content, frame.Width);
			Assert.Equal(content, frame.Height);
			Assert.Equal(startMargin + (available - content - startMargin - endMargin) / 2, frame.X);
			Assert.Equal(startMargin + (available - content - startMargin - endMargin) / 2, frame.Y);
		}
	}
}
