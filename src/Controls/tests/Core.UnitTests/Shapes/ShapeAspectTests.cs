using System;
using Microsoft.Maui.Controls.Shapes;
using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests.Shapes
{
	public class ShapeAspectTests : BaseTestFixture
	{
		public static TheoryData<Func<Shape>, Stretch> DefaultAspects => new()
		{
			{ () => new Rectangle(), Stretch.Fill },
			{ () => new RoundRectangle(), Stretch.Fill },
			{ () => new Ellipse(), Stretch.Fill },
			{ () => new Path(), Stretch.None },
			{ () => new Line(), Stretch.None },
			{ () => new Polygon(), Stretch.None },
			{ () => new Polyline(), Stretch.None },
		};

		public static TheoryData<Func<Shape>> FillByDefaultShapes => new()
		{
			() => new Rectangle(),
			() => new RoundRectangle(),
			() => new Ellipse(),
		};

		[Theory]
		[MemberData(nameof(DefaultAspects))]
		public void AspectDefaultsPerShapeType(Func<Shape> createShape, Stretch expected)
		{
			var shape = createShape();

			Assert.Equal(expected, shape.Aspect);
			Assert.Equal(expected, shape.GetValue(Shape.AspectProperty));
			Assert.False(shape.HasContext(Shape.AspectProperty));
		}

		[Theory]
		[MemberData(nameof(FillByDefaultShapes))]
		public void ClearingAspectRestoresTheShapeTypeDefault(Func<Shape> createShape)
		{
			var shape = createShape();
			shape.Aspect = Stretch.Uniform;

			shape.ClearValue(Shape.AspectProperty);

			Assert.Equal(Stretch.Fill, shape.Aspect);
		}

		[Theory]
		[MemberData(nameof(FillByDefaultShapes))]
		public void ImplicitStyleSetsAspect(Func<Shape> createShape)
		{
			var shape = createShape();
			var page = new ContentPage();
			page.Resources.Add(new Style(shape.GetType())
			{
				Setters = { new Setter { Property = Shape.AspectProperty, Value = Stretch.Uniform } }
			});

			page.Content = shape;

			Assert.Equal(Stretch.Uniform, shape.Aspect);
		}

		[Theory]
		[MemberData(nameof(FillByDefaultShapes))]
		public void ImplicitStyleSetsAspectOfBorderStrokeShape(Func<Shape> createShape)
		{
			var shape = createShape();
			var page = new ContentPage();
			page.Resources.Add(new Style(shape.GetType())
			{
				Setters = { new Setter { Property = Shape.AspectProperty, Value = Stretch.Uniform } }
			});

			page.Content = new Border { StrokeShape = shape };

			Assert.Equal(Stretch.Uniform, shape.Aspect);
		}

		[Theory]
		[MemberData(nameof(FillByDefaultShapes))]
		public void LocalAspectWinsOverImplicitStyle(Func<Shape> createShape)
		{
			var shape = createShape();
			shape.Aspect = Stretch.None;
			var page = new ContentPage();
			page.Resources.Add(new Style(shape.GetType())
			{
				Setters = { new Setter { Property = Shape.AspectProperty, Value = Stretch.Uniform } }
			});

			page.Content = shape;

			Assert.Equal(Stretch.None, shape.Aspect);
		}
	}
}
