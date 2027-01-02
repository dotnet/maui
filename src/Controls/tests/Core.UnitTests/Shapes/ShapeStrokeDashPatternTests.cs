using System;
using System.ComponentModel;
using Microsoft.Maui.Controls.Shapes;
using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests.Shapes
{
	public class ShapeStrokeDashPatternTests : BaseTestFixture
	{
		[Fact]
		public void DrawingSolidShapeDoesNotCreateDashCollection()
		{
			var shape = new Rectangle();

			Assert.Empty(((IStroke)shape).StrokeDashPattern);
			Assert.Null(shape.GetContext(Shape.StrokeDashArrayProperty));

			var collection = shape.StrokeDashArray;
			Assert.NotNull(collection);
			Assert.Same(collection, shape.StrokeDashArray);
			Assert.NotSame(collection, new Rectangle().StrokeDashArray);
			collection.Add(2);
			Assert.Equal(new float[] { 2 }, shape.StrokeDashPattern);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void RepeatedPatternReadsDoNotAllocate(bool dashed)
		{
			var shape = new Rectangle();
			if (dashed)
				shape.StrokeDashArray = new DoubleCollection { 1.25, 2.5 };

			IStroke stroke = shape;
			var pattern = stroke.StrokeDashPattern;
			long before = GC.GetAllocatedBytesForCurrentThread();
			for (int i = 0; i < 100; i++)
				pattern = stroke.StrokeDashPattern;
			long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

			Assert.Equal(0, allocated);
			Assert.Equal(dashed ? new float[] { 1.25f, 2.5f } : Array.Empty<float>(), pattern);
			GC.KeepAlive(shape);
		}

		[Fact]
		public void PatternTracksCollectionEditsBeforeCollectionChangedSubscribers()
		{
			var collection = new DoubleCollection { 1, 2, 3 };
			var shape = new Rectangle { StrokeDashArray = collection };
			Assert.Equal(new float[] { 1, 2, 3 }, shape.StrokeDashPattern);
			float[] expected = null;
			((INotifyPropertyChanged)collection).PropertyChanged += (_, _) => Assert.Equal(expected, shape.StrokeDashPattern);
			collection.CollectionChanged += (_, _) => Assert.Equal(expected, shape.StrokeDashPattern);

			expected = new float[] { 1, 2, 3, 4 };
			collection.Add(4);
			expected = new float[] { 5, 2, 3, 4 };
			collection[0] = 5;
			expected = new float[] { 5, 3, 4 };
			collection.RemoveAt(1);
			expected = new float[] { 4, 5, 3 };
			collection.Move(2, 0);
			expected = Array.Empty<float>();
			collection.Clear();
		}

		[Fact]
		public void PatternTracksReplacementNullAndClearValue()
		{
			var oldCollection = new DoubleCollection { 1, 2 };
			var shape = new Rectangle { StrokeDashArray = oldCollection };
			var oldPattern = shape.StrokeDashPattern;

			shape.StrokeDashArray = new DoubleCollection { 3, 4 };
			Assert.Equal(new float[] { 3, 4 }, shape.StrokeDashPattern);
			oldCollection.Add(5);
			Assert.Equal(new float[] { 3, 4 }, shape.StrokeDashPattern);
			Assert.Equal(new float[] { 1, 2 }, oldPattern);

			shape.StrokeDashArray = null;
			Assert.Empty(shape.StrokeDashPattern);
			shape.ClearValue(Shape.StrokeDashArrayProperty);
			Assert.Empty(shape.StrokeDashPattern);
			shape.StrokeDashArray.Add(6);
			Assert.Equal(new float[] { 6 }, shape.StrokeDashPattern);
		}

		[Fact]
		public void SharedCollectionUpdatesBothShapes()
		{
			var collection = new DoubleCollection { 1, 2 };
			var first = new Rectangle { StrokeDashArray = collection };
			var second = new Ellipse { StrokeDashArray = collection };
			var previous = first.StrokeDashPattern;
			Assert.Equal(previous, second.StrokeDashPattern);

			collection[0] = 3;

			Assert.Equal(new float[] { 3, 2 }, first.StrokeDashPattern);
			Assert.Equal(first.StrokeDashPattern, second.StrokeDashPattern);
			Assert.Equal(new float[] { 1, 2 }, previous);
		}
	}
}
