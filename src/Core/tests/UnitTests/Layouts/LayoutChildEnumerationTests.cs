#nullable enable
using System;
using System.Collections.Generic;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Layouts;
using Xunit;

namespace Microsoft.Maui.UnitTests.Layouts
{
	[Category(TestCategory.Layout)]
	public class LayoutChildEnumerationTests
	{
		static readonly Rect Bounds = new(0, 0, 100, 50);

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void RepeatedLayoutPassesDoNotAllocate(bool useFlex)
		{
			var child = new TestView();
			var layout = CreateLayout(useFlex);
			layout.Add(child);
			if (useFlex)
			{
				FlexLayout.SetGrow((BindableObject)child, 1);
			}

			for (int i = 0; i < 10; i++)
			{
				MeasureAndArrange(layout);
			}

			long before = GC.GetAllocatedBytesForCurrentThread();
			for (int i = 0; i < 100; i++)
			{
				MeasureAndArrange(layout);
			}
			long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

			Assert.Equal(0, allocated);
			Assert.Equal(Bounds, child.ArrangedBounds);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void ArrangeThrowsWhenAChildReplacesASibling(bool useFlex)
		{
			var layout = CreateLayout(useFlex);
			var child = new TestView();
			layout.Add(child);
			layout.Add(new TestView());
			Measure(layout);
			var replacement = new TestView();
			child.OnArrange = () => layout[1] = replacement;

			Assert.Throws<InvalidOperationException>(() => layout.CrossPlatformArrange(Bounds));
			Assert.Same(replacement, layout[1]);
		}

		[Fact]
		public void ArrangeHonorsCustomGridEnumeration()
		{
			var layout = new CustomGrid();
			var child = new TestView();
			layout.Add(child);

			MeasureAndArrange(layout);

			Assert.Equal(1, layout.Enumerations);
			Assert.Equal(Bounds, child.ArrangedBounds);
		}

		static Layout CreateLayout(bool useFlex) => useFlex ? new FlexLayout { Parent = new ContentView() } : new Grid();

		static void MeasureAndArrange(Layout layout)
		{
			Measure(layout);
			layout.CrossPlatformArrange(Bounds);
		}

		static void Measure(Layout layout)
		{
			if (layout is FlexLayout flex)
			{
				flex.CrossPlatformMeasure(Bounds.Width, Bounds.Height);
			}
			else
			{
				layout.CrossPlatformMeasure(Bounds.Width, Bounds.Height);
			}
		}

		sealed class TestView : View
		{
			public Rect ArrangedBounds { get; private set; }
			public Action? OnArrange { get; set; }

			protected override Size MeasureOverride(double widthConstraint, double heightConstraint) =>
				new(20, 10);

			protected override Size ArrangeOverride(Rect bounds)
			{
				ArrangedBounds = bounds;
				OnArrange?.Invoke();
				return bounds.Size;
			}
		}

		sealed class CustomGrid : Grid, IEnumerable<IView>
		{
			public int Enumerations { get; private set; }

			IEnumerator<IView> IEnumerable<IView>.GetEnumerator()
			{
				Enumerations++;
				return GetEnumerator();
			}
		}
	}
}
