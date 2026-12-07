using System;
using System.Globalization;
using Microsoft.Maui.Controls.Shapes;
using Microsoft.Maui.Graphics;
using NSubstitute;
using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests
{
	public class StrokeShapeTests : BaseTestFixture
	{
		StrokeShapeTypeConverter _strokeShapeTypeConverter;

		public StrokeShapeTests()
		{
			_strokeShapeTypeConverter = new StrokeShapeTypeConverter();
		}

		[Theory]
		[InlineData("rectangle")]
		[InlineData("Rectangle")]
		public void TestRectangleConstructor(string value)
		{
			Rectangle rectangle = _strokeShapeTypeConverter.ConvertFromInvariantString(value) as Rectangle;

			Assert.NotNull(rectangle);
		}

		[Theory]
		[InlineData("roundRectangle")]
		[InlineData("RoundRectangle")]
		[InlineData("roundRectangle 12")]
		[InlineData("roundRectangle 12, 6, 24, 36")]
		[InlineData("roundRectangle 12, 12, 24, 12")]
		[InlineData("RoundRectangle 12")]
		[InlineData("RoundRectangle 12, 6, 24, 36")]
		[InlineData("RoundRectangle 12, 12, 24, 12")]
		public void TestRoundRectangleConstructor(string value)
		{
			RoundRectangle roundRectangle = _strokeShapeTypeConverter.ConvertFromInvariantString(value) as RoundRectangle;

			Assert.NotNull(roundRectangle);

			if (!string.Equals("roundRectangle", value, StringComparison.OrdinalIgnoreCase))
			{
				Assert.NotEqual(0, roundRectangle.CornerRadius.TopLeft);
				Assert.NotEqual(0, roundRectangle.CornerRadius.TopRight);
				Assert.NotEqual(0, roundRectangle.CornerRadius.BottomLeft);
				Assert.NotEqual(0, roundRectangle.CornerRadius.BottomRight);
			}
		}

		[Theory]
		[InlineData("path")]
		[InlineData("Path")]
		[InlineData("path M8.4580019,25.5C8.4580019,26.747002 10.050002,27.758995 12.013003,27.758995 13.977001,27.758995 15.569004,26.747002 15.569004,25.5z M19.000005,10C16.861005,9.9469986 14.527004,12.903999 14.822002,22.133995 14.822002,22.133995 26.036002,15.072998 20.689,10.681999 20.183003,10.265999 19.599004,10.014999 19.000005,10z M4.2539991,10C3.6549998,10.014999 3.0710002,10.265999 2.5649996,10.681999 -2.7820019,15.072998 8.4320009,22.133995 8.4320009,22.133995 8.7270001,12.903999 6.3929995,9.9469986 4.2539991,10z M11.643,0C18.073003,0 23.286002,5.8619995 23.286002,13.091995 23.286002,20.321999 18.684003,32 12.254,32 5.8239992,32 1.8224728E-07,20.321999 0,13.091995 1.8224728E-07,5.8619995 5.2129987,0 11.643,0z")]
		[InlineData("path M16.484421,0.73799322C20.831404,0.7379931 24.353395,1.1259904 24.353395,1.6049905 24.353395,2.0839829 20.831404,2.4719803 16.484421,2.47198 12.138443,2.4719803 8.6154527,2.0839829 8.6154527,1.6049905 8.6154527,1.1259904 12.138443,0.7379931 16.484421,0.73799322z M1.9454784,0.061995983C2.7564723,5.2449602 12.246436,11.341911 12.246436,11.341911 13.248431,19.240842 9.6454477,17.915854 9.6454477,17.915854 7.9604563,18.897849 6.5314603,17.171859 6.5314603,17.171859 4.1084647,18.29585 3.279473,15.359877 3.2794733,15.359877 0.82348057,15.291876 1.2804796,11.362907 1.2804799,11.362907 -1.573514,10.239915 1.2344746,6.3909473 1.2344746,6.3909473 -1.3255138,4.9869594 1.9454782,0.061996057 1.9454784,0.061995983z M30.054371,0C30.054371,9.8700468E-08 33.325355,4.9249634 30.765367,6.3289513 30.765367,6.3289513 33.574364,10.177919 30.71837,11.30191 30.71837,11.30191 31.175369,15.22988 28.721384,15.297872 28.721384,15.297872 27.892376,18.232854 25.468389,17.110862 25.468389,17.110862 24.040392,18.835847 22.355402,17.853852 22.355402,17.853852 18.752417,19.178845 19.753414,11.279907 19.753414,11.279907 29.243385,5.1829566 30.054371,0z")]
		[InlineData("Path M8.4580019,25.5C8.4580019,26.747002 10.050002,27.758995 12.013003,27.758995 13.977001,27.758995 15.569004,26.747002 15.569004,25.5z M19.000005,10C16.861005,9.9469986 14.527004,12.903999 14.822002,22.133995 14.822002,22.133995 26.036002,15.072998 20.689,10.681999 20.183003,10.265999 19.599004,10.014999 19.000005,10z M4.2539991,10C3.6549998,10.014999 3.0710002,10.265999 2.5649996,10.681999 -2.7820019,15.072998 8.4320009,22.133995 8.4320009,22.133995 8.7270001,12.903999 6.3929995,9.9469986 4.2539991,10z M11.643,0C18.073003,0 23.286002,5.8619995 23.286002,13.091995 23.286002,20.321999 18.684003,32 12.254,32 5.8239992,32 1.8224728E-07,20.321999 0,13.091995 1.8224728E-07,5.8619995 5.2129987,0 11.643,0z")]
		[InlineData("Path M16.484421,0.73799322C20.831404,0.7379931 24.353395,1.1259904 24.353395,1.6049905 24.353395,2.0839829 20.831404,2.4719803 16.484421,2.47198 12.138443,2.4719803 8.6154527,2.0839829 8.6154527,1.6049905 8.6154527,1.1259904 12.138443,0.7379931 16.484421,0.73799322z M1.9454784,0.061995983C2.7564723,5.2449602 12.246436,11.341911 12.246436,11.341911 13.248431,19.240842 9.6454477,17.915854 9.6454477,17.915854 7.9604563,18.897849 6.5314603,17.171859 6.5314603,17.171859 4.1084647,18.29585 3.279473,15.359877 3.2794733,15.359877 0.82348057,15.291876 1.2804796,11.362907 1.2804799,11.362907 -1.573514,10.239915 1.2344746,6.3909473 1.2344746,6.3909473 -1.3255138,4.9869594 1.9454782,0.061996057 1.9454784,0.061995983z M30.054371,0C30.054371,9.8700468E-08 33.325355,4.9249634 30.765367,6.3289513 30.765367,6.3289513 33.574364,10.177919 30.71837,11.30191 30.71837,11.30191 31.175369,15.22988 28.721384,15.297872 28.721384,15.297872 27.892376,18.232854 25.468389,17.110862 25.468389,17.110862 24.040392,18.835847 22.355402,17.853852 22.355402,17.853852 18.752417,19.178845 19.753414,11.279907 19.753414,11.279907 29.243385,5.1829566 30.054371,0z")]
		public void TestPathConstructor(string value)
		{
			Path path = _strokeShapeTypeConverter.ConvertFromInvariantString(value) as Path;

			Assert.NotNull(path);
			if (!string.Equals("path", value, StringComparison.OrdinalIgnoreCase))
			{
				Assert.NotNull(path.Data);
			}
		}

		[Theory]
		[InlineData("polygon")]
		[InlineData("Polygon")]
		[InlineData("polygon 10,110 60,10 110,110")]
		[InlineData("polygon 0 48, 0 144, 96 150, 100 0, 192 0, 192 96, 50 96, 48 192, 150 200 144 48")]
		[InlineData("Polygon 10,110 60,10 110,110")]
		[InlineData("Polygon 0 48, 0 144, 96 150, 100 0, 192 0, 192 96, 50 96, 48 192, 150 200 144 48")]
		public void TestPolygonConstructor(string value)
		{
			Polygon polygon = _strokeShapeTypeConverter.ConvertFromInvariantString(value) as Polygon;

			Assert.NotNull(polygon);
			if (!string.Equals("polygon", value, StringComparison.OrdinalIgnoreCase))
			{
				Assert.NotEmpty(polygon.Points);
			}
		}

		[Theory]
		[InlineData("line")]
		[InlineData("Line")]
		[InlineData("line 1 2")]
		[InlineData("Line 1 2 3 4")]
		public void TestLineConstructor(string value)
		{
			Line line = _strokeShapeTypeConverter.ConvertFromInvariantString(value) as Line;

			Assert.NotNull(line);
			if (!string.Equals("line", value, StringComparison.OrdinalIgnoreCase))
			{
				Assert.True(line.X1 != 0);
				Assert.True(line.Y1 != 0);
			}
		}

		[Theory]
		[InlineData("polyline")]
		[InlineData("Polyline")]
		[InlineData("polyline 10,110 60,10 110,110")]
		[InlineData("polyline 0 48, 0 144, 96 150, 100 0, 192 0, 192 96, 50 96, 48 192, 150 200 144 48")]
		[InlineData("Polyline 10,110 60,10 110,110")]
		[InlineData("Polyline 0 48, 0 144, 96 150, 100 0, 192 0, 192 96, 50 96, 48 192, 150 200 144 48")]
		public void TestPolylineConstructor(string value)
		{
			Polyline polyline = _strokeShapeTypeConverter.ConvertFromInvariantString(value) as Polyline;

			Assert.NotNull(polyline);
			if (!string.Equals("polyline", value, StringComparison.OrdinalIgnoreCase))
			{
				Assert.NotEmpty(polyline.Points);
			}
		}

		[Theory]
		[InlineData("ellipse")]
		[InlineData("Ellipse")]
		public void TestEllipseConstructor(string value)
		{
			Ellipse ellipse = _strokeShapeTypeConverter.ConvertFromInvariantString(value) as Ellipse;

			Assert.NotNull(ellipse);
		}

		[Theory]
		[InlineData("20")]
		public void TestRoundRectangleSingleValue(string value)
		{
			RoundRectangle roundRectangle = _strokeShapeTypeConverter.ConvertFromInvariantString(value) as RoundRectangle;

			Assert.NotNull(roundRectangle);
			Assert.NotEqual(0, roundRectangle.CornerRadius.TopLeft);
			Assert.NotEqual(0, roundRectangle.CornerRadius.TopRight);
			Assert.NotEqual(0, roundRectangle.CornerRadius.BottomLeft);
			Assert.NotEqual(0, roundRectangle.CornerRadius.BottomRight);
		}

		[Theory]
		[InlineData(1.2)]
		[InlineData(2.0)]
		[InlineData(2.01)]
		[InlineData(20.0)]
		public void RectangleWithoutStrokeUsesFullBounds(double height)
		{
			var rectangle = new Rectangle
			{
				StrokeThickness = 1
			};

			rectangle.Layout(new Rect(0, 0, 20, height));

			AssertPathBounds(rectangle.GetPath(), 0, 0, 20, height);
		}

		[Fact]
		public void RectangleWithStrokeInsetsPath()
		{
			var rectangle = new Rectangle
			{
				Stroke = Colors.Black,
				StrokeThickness = 2
			};

			rectangle.Layout(new Rect(0, 0, 20, 10));

			AssertPathBounds(rectangle.GetPath(), 1, 1, 18, 8);
		}

		[Fact]
		public void PolygonChangingStrokeFromNullToNonNullInvalidatesMeasure()
		{
			var polygon = new Polygon
			{
				Points = new PointCollection
		{
			new Point(0, 0),
			new Point(100, 0),
			new Point(100, 50),
			new Point(0, 50)
		},
				StrokeThickness = 10,
				Fill = Colors.Blue,
				Stroke = null
			};

			bool measureInvalidated = false;

			polygon.MeasureInvalidated += (_, _) => measureInvalidated = true;

			polygon.Stroke = Colors.Black;

			Assert.True(measureInvalidated);
		}

		[Fact]
		public void PolygonChangingStrokeFromNonNullToNullInvalidatesMeasure()
		{
			var polygon = new Polygon
			{
				Points = new PointCollection
		{
			new Point(0, 0),
			new Point(100, 0),
			new Point(100, 50),
			new Point(0, 50)
		},
				StrokeThickness = 10,
				Fill = Colors.Blue,
				Stroke = Colors.Black
			};

			bool measureInvalidated = false;

			polygon.MeasureInvalidated += (_, _) => measureInvalidated = true;

			polygon.Stroke = null;

			Assert.True(measureInvalidated);
		}

		[Fact]
		public void RectangleUsedAsBorderStrokeShapeRetainsPathInset()
		{
			var rectangle = new Rectangle();
			var border = new Border
			{
				Stroke = Colors.Black,
				StrokeShape = rectangle
			};

			Assert.Same(border, rectangle.Parent);
			AssertPathBounds(GetBorderPath(border), 0.5, 0.5, 19, 9);
			AssertPathBounds(((IShape)rectangle).PathForBounds(new Rect(0, 0, 20, 10)), 0, 0, 20, 10);
		}

		[Fact]
		public void DefaultBorderStrokeShapeRetainsPathInset()
		{
			var firstBorder = new Border();
			var secondBorder = new Border();
			var rectangle = Assert.IsType<Rectangle>(firstBorder.StrokeShape);

			Assert.Null(rectangle.Parent);
			Assert.NotSame(firstBorder.StrokeShape, secondBorder.StrokeShape);
			AssertPathBounds(GetBorderPath(firstBorder), 0.5, 0.5, 19, 9);
		}

		[Fact]
		public void RectangleUsedAsBorderStrokeShapeWithoutBorderStrokeRetainsPathInset()
		{
			var rectangle = new Rectangle();
			var border = new Border
			{
				Stroke = null,
				StrokeShape = rectangle
			};

			Assert.Same(border, rectangle.Parent);
			AssertPathBounds(GetBorderPath(border), 0.5, 0.5, 19, 9);
		}

		[Fact]
		public void ReplacingBorderStrokeShapeDoesNotChangeEitherShapesStandaloneGeometry()
		{
			var oldRectangle = new Rectangle();
			var newRectangle = new Rectangle();
			var border = new Border
			{
				StrokeShape = oldRectangle
			};

			border.StrokeShape = newRectangle;

			Assert.Null(oldRectangle.Parent);
			Assert.Same(border, newRectangle.Parent);
			AssertPathBounds(((IShape)oldRectangle).PathForBounds(new Rect(0, 0, 20, 10)), 0, 0, 20, 10);
			AssertPathBounds(((IShape)newRectangle).PathForBounds(new Rect(0, 0, 20, 10)), 0, 0, 20, 10);
			AssertPathBounds(GetBorderPath(border), 0.5, 0.5, 19, 9);
		}

		[Fact]
		public void DynamicStrokeShapeAssignmentsImmediatelyUpdateBorderGeometry()
		{
			var border = new Border();
			var handler = Substitute.For<IViewHandler>();
			PathF renderedPath = null;

			handler.When(static handler => handler.UpdateValue(nameof(IBorderStroke.Shape)))
				.Do(_ => renderedPath = GetBorderPath(border));
			border.Handler = handler;

			var firstRectangle = new Rectangle();
			border.StrokeShape = firstRectangle;
			AssertPathBounds(renderedPath, 0.5, 0.5, 19, 9);

			var secondRectangle = new Rectangle();
			border.StrokeShape = secondRectangle;
			AssertPathBounds(renderedPath, 0.5, 0.5, 19, 9);
			AssertPathBounds(((IShape)firstRectangle).PathForBounds(new Rect(0, 0, 20, 10)), 0, 0, 20, 10);

			border.StrokeShape = firstRectangle;
			AssertPathBounds(renderedPath, 0.5, 0.5, 19, 9);
			AssertPathBounds(((IShape)secondRectangle).PathForBounds(new Rect(0, 0, 20, 10)), 0, 0, 20, 10);
		}

		[Fact]
		public void SharedShapeRetainsBorderGeometryWhenRemovedFromAnotherBorder()
		{
			var rectangle = new Rectangle();
			var firstBorder = new Border { StrokeShape = rectangle };
			var secondBorder = new Border { StrokeShape = rectangle };

			firstBorder.StrokeShape = new Rectangle();

			AssertPathBounds(GetBorderPath(secondBorder), 0.5, 0.5, 19, 9);
			AssertPathBounds(((IShape)rectangle).PathForBounds(new Rect(0, 0, 20, 10)), 0, 0, 20, 10);
		}

		[Fact]
		public void SharedShapeProducesIndependentBorderAndStandaloneGeometry()
		{
			var rectangle = new Rectangle();
			var border = new Border { StrokeShape = rectangle };

			var borderPath = GetBorderPath(border);
			var standalonePath = ((IShape)rectangle).PathForBounds(new Rect(0, 0, 20, 10));

			AssertPathBounds(borderPath, 0.5, 0.5, 19, 9);
			AssertPathBounds(standalonePath, 0, 0, 20, 10);
		}

		[Fact]
		public void EllipseWithoutStrokeUsesFullBounds()
		{
			var ellipse = new Ellipse
			{
				StrokeThickness = 2
			};

			ellipse.Layout(new Rect(0, 0, 20, 10));

			AssertPathBounds(ellipse.GetPath(), 0, 0, 20, 10);
		}

		[Fact]
		public void EllipseWithStrokeInsetsPath()
		{
			var ellipse = new Ellipse
			{
				Stroke = Colors.Black,
				StrokeThickness = 2
			};

			ellipse.Layout(new Rect(0, 0, 20, 10));

			AssertPathBounds(ellipse.GetPath(), 1, 1, 18, 8);
		}

		[Fact]
		public void RoundRectangleWithoutStrokeUsesFullInnerBounds()
		{
			var roundRectangle = new RoundRectangle
			{
				StrokeThickness = 2
			};

			roundRectangle.Layout(new Rect(0, 0, 20, 10));

			AssertPathBounds(((IRoundRectangle)roundRectangle).InnerPath(), 0, 0, 20, 10);
		}

		[Fact]
		public void RoundRectangleWithStrokeInsetsInnerPath()
		{
			var roundRectangle = new RoundRectangle
			{
				Stroke = Colors.Black,
				StrokeThickness = 2
			};

			roundRectangle.Layout(new Rect(0, 0, 20, 10));

			AssertPathBounds(((IRoundRectangle)roundRectangle).InnerPath(), 1, 1, 18, 8);
		}

		[Fact]
		public void RoundRectangleUsedAsBorderStrokeShapeRetainsInnerPathInset()
		{
			var roundRectangle = new RoundRectangle();
			var border = new Border
			{
				Stroke = Colors.Black,
				StrokeShape = roundRectangle
			};

			Assert.Same(border, roundRectangle.Parent);
			AssertPathBounds(((IRoundRectangle)roundRectangle).InnerPathForBounds(new Rect(0, 0, 20, 10), 1, includeShapeStroke: true), 0.5, 0.5, 19, 9);
		}

		[Fact]
		public void RoundRectangleUsedAsBorderShadowShapeWithoutStrokeRetainsInnerPathInset()
		{
			var roundRectangle = new RoundRectangle();
			var border = new Border
			{
				Background = Colors.Red,
				Shadow = new Shadow(),
				StrokeShape = roundRectangle
			};

			Assert.Null(border.Stroke);
			Assert.Same(border, roundRectangle.Parent);
			AssertPathBounds(((IRoundRectangle)roundRectangle).InnerPathForBounds(new Rect(0, 0, 20, 10), 1, includeShapeStroke: true), 0.5, 0.5, 19, 9);
		}

		[Theory]
		[InlineData(true)]
		[InlineData(false)]
		public void CustomShapeReimplementingIShapePathForBoundsIsHonored(bool includeStroke)
		{
			var shape = new CustomPathForBoundsShape();
			var bounds = new Rect(0, 0, 20, 10);

			var path = ((IShapeWithStroke)shape).PathForBounds(bounds, includeStroke);

			Assert.Equal(1, shape.PathForBoundsCallCount);
			Assert.Equal(bounds, shape.LastBounds);
			AssertPathBounds(path, 2, 3, 4, 5);
		}

		[Fact]
		public void CustomShapeReimplementingIShapeIsHonoredWhenUsedAsBorderShape()
		{
			var shape = new CustomPathForBoundsShape();
			var border = new Border
			{
				Stroke = Colors.Black,
				StrokeShape = shape
			};

			AssertPathBounds(GetBorderPath(border), 2, 3, 4, 5);
			Assert.Equal(1, shape.PathForBoundsCallCount);
		}

		[Fact]
		public void BuiltInShapeStrokeAwarePathDoesNotLeakIntoIShapePath()
		{
			var rectangle = new Rectangle { StrokeThickness = 2 };
			var bounds = new Rect(0, 0, 20, 10);

			AssertPathBounds(((IShapeWithStroke)rectangle).PathForBounds(bounds, includeStroke: true), 1, 1, 18, 8);
			AssertPathBounds(((IShape)rectangle).PathForBounds(bounds), 0, 0, 20, 10);
			AssertPathBounds(((IShapeWithStroke)rectangle).PathForBounds(bounds, includeStroke: false), 0, 0, 20, 10);
		}

		class CustomPathForBoundsShape : Shape, IShape
		{
			public int PathForBoundsCallCount { get; private set; }

			public Rect LastBounds { get; private set; }

			public override PathF GetPath()
			{
				var path = new PathF();
				path.AppendRectangle(0, 0, 1, 1);
				return path;
			}

			public PathF PathForBounds(Rect bounds)
			{
				PathForBoundsCallCount++;
				LastBounds = bounds;

				var path = new PathF();
				path.AppendRectangle(2, 3, 4, 5);
				return path;
			}
		}

		[Theory]
		[InlineData(1.0, false)]
		[InlineData(0.0, true)]
		[InlineData(4.0, false)]
		public void BorderDrawsDefaultStrokeShapeWithoutCreatingIt(double strokeThickness, bool shapeHasNoStrokeThickness)
		{
			var border = new Border { Stroke = Colors.Black, StrokeThickness = strokeThickness };
			var expected = new Rectangle();
			if (shapeHasNoStrokeThickness)
				expected.StrokeThickness = 0;

			var shape = ((IBorderStroke)border).Shape;

			Assert.IsNotType<Rectangle>(shape);
			Assert.False(border.HasContext(Border.StrokeShapeProperty));
			AssertSameGeometry(expected, shape);
		}

		[Fact]
		public void DefaultStrokeShapeCreatedAfterDrawingMatchesTheDrawnGeometry()
		{
			var border = new Border { StrokeThickness = 0 };
			var drawnShape = ((IBorderStroke)border).Shape;

			border.StrokeThickness = 2;
			var rectangle = Assert.IsType<Rectangle>(border.StrokeShape);

			Assert.Equal(0, rectangle.StrokeThickness);
			Assert.Null(rectangle.Parent);
			Assert.Same(rectangle, ((IBorderStroke)border).Shape);
			AssertSameGeometry(rectangle, drawnShape);
		}

		[Fact]
		public void StrokeShapeAssignedAfterDrawingTheDefaultReplacesIt()
		{
			var border = new Border();
			var handler = Substitute.For<IViewHandler>();
			IShape renderedShape = null;
			handler.When(static handler => handler.UpdateValue(nameof(IBorderStroke.Shape)))
				.Do(_ => renderedShape = ((IBorderStroke)border).Shape);
			border.Handler = handler;
			var roundRectangle = new RoundRectangle { CornerRadius = 4 };

			border.StrokeShape = roundRectangle;

			Assert.Same(roundRectangle, renderedShape);
			Assert.Same(border, roundRectangle.Parent);
		}

		[Fact]
		public void StrokeShapeIsStyledAndBoundLikeAnyChildElement()
		{
			var page = new ContentPage();
			page.Resources.Add(new Style(typeof(RoundRectangle))
			{
				Setters = { new Setter { Property = RoundRectangle.CornerRadiusProperty, Value = new CornerRadius(7) } }
			});
			page.Resources["Radius"] = new CornerRadius(9);
			var styled = new RoundRectangle();
			var dynamic = new RoundRectangle();
			dynamic.SetDynamicResource(RoundRectangle.CornerRadiusProperty, "Radius");
			var bound = new RoundRectangle();
			bound.SetBinding(RoundRectangle.CornerRadiusProperty, "Radius");

			page.Content = new VerticalStackLayout
			{
				new Border { StrokeShape = styled },
				new Border { StrokeShape = dynamic },
				new Border { StrokeShape = bound },
			};
			page.BindingContext = new { Radius = new CornerRadius(11) };

			Assert.Equal(new CornerRadius(7), styled.CornerRadius);
			Assert.Equal(new CornerRadius(9), dynamic.CornerRadius);
			Assert.Equal(new CornerRadius(11), bound.CornerRadius);
		}

		static void AssertSameGeometry(Rectangle expected, IShape actual)
		{
			foreach (var bounds in new[] { new Rect(0, 0, 20, 10), new Rect(3, 4, 20, 10), new Rect(0, 0, 1, 1), new Rect(0, 0, 0, 0) })
			{
				AssertSamePath(((IShape)expected).PathForBounds(bounds), actual.PathForBounds(bounds));
				foreach (var includeStroke in new[] { true, false })
				{
					AssertSamePath(
						((IShapeWithStroke)expected).PathForBounds(bounds, includeStroke),
						Assert.IsAssignableFrom<IShapeWithStroke>(actual).PathForBounds(bounds, includeStroke));
				}
			}

			Assert.Equal(
				((INativeShape)expected).TryGetNativeShape(out var expectedKind, out var expectedRadius, out var expectedThickness),
				Assert.IsAssignableFrom<INativeShape>(actual).TryGetNativeShape(out var kind, out var radius, out var thickness));
			Assert.Equal((expectedKind, expectedRadius, expectedThickness), (kind, radius, thickness));
		}

		static void AssertSamePath(PathF expected, PathF actual)
		{
			Assert.Equal(expected.Count, actual.Count);
			for (int i = 0; i < expected.Count; i++)
				Assert.Equal(expected[i], actual[i]);
		}

		static PathF GetBorderPath(Border border)
		{
			var shape = Assert.IsAssignableFrom<IShapeWithStroke>(((IBorderStroke)border).Shape);
			return shape.PathForBounds(new Rect(0, 0, 20, 10), includeStroke: true);
		}

		static void AssertPathBounds(PathF path, double x, double y, double width, double height)
		{
			var bounds = path.GetBoundsByFlattening(1);

			Assert.Equal(x, bounds.X, 3);
			Assert.Equal(y, bounds.Y, 3);
			Assert.Equal(width, bounds.Width, 3);
			Assert.Equal(height, bounds.Height, 3);
		}

		[Theory]
		[InlineData("1e2", 100.0)]
		[InlineData("2.5e1", 25.0)]
		[InlineData("1E2", 100.0)]
		public void TestRoundRectangleExponentNotation(string value, double expectedRadius)
		{
			var roundRectangle = Assert.IsType<RoundRectangle>(_strokeShapeTypeConverter.ConvertFromInvariantString(value));

			Assert.Equal(expectedRadius, roundRectangle.CornerRadius.TopLeft);
		}

		[Fact]
		public void TestRoundRectangleUsesProvidedCulture()
		{
			var roundRectangle = Assert.IsType<RoundRectangle>(
				_strokeShapeTypeConverter.ConvertFrom(null, CultureInfo.GetCultureInfo("fr-FR"), "1,5"));

			Assert.Equal(1.5, roundRectangle.CornerRadius.TopLeft);
		}
	}
}
