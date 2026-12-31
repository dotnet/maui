#nullable disable
using Microsoft.Maui.Graphics;
using Rect = Microsoft.Maui.Graphics.Rect;

namespace Microsoft.Maui.Controls.Shapes
{
	/// <summary>
	/// Represents a geometry that describes a rounded rectangle.
	/// </summary>
	public class RoundRectangleGeometry : GeometryGroup
	{
		/// <summary>
		/// Initializes a new instance of the <see cref="RoundRectangleGeometry"/> class.
		/// </summary>
		public RoundRectangleGeometry()
		{
		}

		/// <summary>
		/// Initializes a new instance of the <see cref="RoundRectangleGeometry"/> class with the specified corner radius and rectangle.
		/// </summary>
		/// <param name="cornerRadius">The corner radius for the rounded rectangle.</param>
		/// <param name="rect">The rectangle that defines the bounds of the geometry.</param>
		public RoundRectangleGeometry(CornerRadius cornerRadius, Rect rect)
		{
			CornerRadius = cornerRadius;
			Rect = rect;
		}

		/// <summary>Bindable property for <see cref="Rect"/>.</summary>
		[BindableProperty<Rect>]
		public static readonly BindableProperty RectProperty =
		   BindableProperty<Rect>.CreateCompatible(nameof(Rect), typeof(RoundRectangleGeometry), new Rect(),
			   propertyChanged: OnRectChanged);

		static void OnRectChanged(BindableObject bindable, Rect oldValue, Rect newValue)
		{
			(bindable as RoundRectangleGeometry)?.UpdateGeometry();
		}

		/// <summary>
		/// Gets or sets the rectangle that defines the bounds of the geometry.
		/// </summary>
		/// <value>A <see cref="Rect"/> that defines the bounds of the geometry.</value>
		public Rect Rect
		{
			set { SetValue((BindableProperty<Rect>)RectProperty, value); }
			get { return GetValue((BindableProperty<Rect>)RectProperty); }
		}

		/// <summary>Bindable property for <see cref="CornerRadius"/>.</summary>
		[BindableProperty<CornerRadius>]
		public static readonly BindableProperty CornerRadiusProperty =
			BindableProperty<CornerRadius>.CreateCompatible(nameof(CornerRadius), typeof(RoundRectangleGeometry), new CornerRadius(),
				propertyChanged: OnCornerRadiusChanged);

		static void OnCornerRadiusChanged(BindableObject bindable, CornerRadius oldValue, CornerRadius newValue)
		{
			(bindable as RoundRectangleGeometry)?.UpdateGeometry();
		}

		/// <summary>
		/// Gets or sets the corner radius for the round rectangle geometry.
		/// </summary>
		/// <value>A <see cref="CornerRadius"/> value that specifies the radius for each corner of the round rectangle geometry.</value>
		/// <remarks>When specifying corner radii, the order of values is top left, top right, bottom left, and bottom right.</remarks>
		public CornerRadius CornerRadius
		{
			set { SetValue((BindableProperty<CornerRadius>)CornerRadiusProperty, value); }
			get { return GetValue((BindableProperty<CornerRadius>)CornerRadiusProperty); }
		}

		void UpdateGeometry()
		{
			FillRule = FillRule.Nonzero;
			Children.Clear();
			Children.Add(new LegacyGeometryGroup(CornerRadius, Rect) { FillRule = FillRule.Nonzero });
		}

		// Legacy geometry consumers traverse Children rather than calling AppendPath.
		sealed class LegacyGeometryGroup(CornerRadius cornerRadius, Rect rect) : GeometryGroup(createChildren: false)
		{
			private protected override GeometryCollection CreateDefaultChildren()
			{
				var children = GetRoundRectangleChildren(cornerRadius, rect);
				UpdateChildren(null, children);
				return children;
			}
		}

		static GeometryCollection GetRoundRectangleChildren(CornerRadius cornerRadius, Rect rect)
		{
			var children = new GeometryCollection();

			if (cornerRadius.TopLeft > 0)
				children.Add(
					new EllipseGeometry(new Point(rect.X + cornerRadius.TopLeft, rect.Y + cornerRadius.TopLeft), cornerRadius.TopLeft, cornerRadius.TopLeft));

			if (cornerRadius.TopRight > 0)
				children.Add(
					new EllipseGeometry(new Point(rect.X + rect.Width - cornerRadius.TopRight, rect.Y + cornerRadius.TopRight), cornerRadius.TopRight, cornerRadius.TopRight));

			if (cornerRadius.BottomRight > 0)
				children.Add(
					new EllipseGeometry(new Point(rect.X + rect.Width - cornerRadius.BottomRight, rect.Y + rect.Height - cornerRadius.BottomRight), cornerRadius.BottomRight, cornerRadius.BottomRight));

			if (cornerRadius.BottomLeft > 0)
				children.Add(
					new EllipseGeometry(new Point(rect.X + cornerRadius.BottomLeft, rect.Y + rect.Height - cornerRadius.BottomLeft), cornerRadius.BottomLeft, cornerRadius.BottomLeft));

			PathFigure pathFigure = new PathFigure
			{
				IsClosed = true,
				StartPoint = new Point(rect.X + cornerRadius.TopLeft, rect.Y),
				Segments = new PathSegmentCollection
				{
					new LineSegment { Point = new Point(rect.X + rect.Width - cornerRadius.TopRight, rect.Y) },
					new LineSegment { Point = new Point(rect.X + rect.Width, rect.Y + cornerRadius.TopRight) },
					new LineSegment { Point = new Point(rect.X + rect.Width, rect.Y + rect.Height - cornerRadius.BottomRight) },
					new LineSegment { Point = new Point(rect.X + rect.Width - cornerRadius.BottomRight, rect.Y + rect.Height) },
					new LineSegment { Point = new Point(rect.X + cornerRadius.BottomLeft, rect.Y + rect.Height) },
					new LineSegment { Point = new Point(rect.X, rect.Y + rect.Height - cornerRadius.BottomLeft) },
					new LineSegment { Point = new Point(rect.X, rect.Y + cornerRadius.TopLeft) }
				}
			};

			PathFigureCollection pathFigureCollection = new PathFigureCollection
			{
				pathFigure
			};

			children.Add(new PathGeometry(pathFigureCollection, FillRule.Nonzero));

			return children;
		}

		public override void AppendPath(Graphics.PathF path)
		{
			float x = (float)Rect.X;
			float y = (float)Rect.Y;
			float w = (float)Rect.Width;
			float h = (float)Rect.Height;

			float tl = (float)CornerRadius.TopLeft;
			float tr = (float)CornerRadius.TopRight;
			float bl = (float)CornerRadius.BottomLeft;
			float br = (float)CornerRadius.BottomRight;

			path.AppendRoundedRectangle(x, y, w, h, tl, tr, bl, br);
		}
	}
}