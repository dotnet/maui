using System;
using System.IO;
using System.Linq;
using System.Numerics;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Layouts;
using Microsoft.Maui.Primitives;

namespace Microsoft.Maui.Controls.Shapes
{
	/// <summary>
	/// Base class for shape elements, such as <see cref="Ellipse"/>, <see cref="Line"/>, <see cref="Polygon"/>, <see cref="Polyline"/>, and <see cref="Rectangle"/>.
	/// </summary>
	public abstract partial class Shape : View, IShapeView, IShape, IShapeWithStroke, IVersionedShape
	{
		WeakBrushChangedProxy? _fillProxy = null;
		WeakBrushChangedProxy? _strokeProxy = null;
		EventHandler? _fillChanged, _strokeChanged;
		int _version;

		/// <summary>
		/// Initializes a new instance of the <see cref="Shape"/> class.
		/// </summary>
		public Shape()
		{
		}

		~Shape()
		{
			_fillProxy?.Unsubscribe();
			_strokeProxy?.Unsubscribe();
		}

		int IVersionedShape.Version => _version;

		protected override void OnPropertyChanged(string? propertyName = null)
		{
			unchecked
			{
				// Increase the version before propagating the property changed notification
				// so that any code responding to the notification can get the latest version.
				++_version;
			}

			base.OnPropertyChanged(propertyName);
		}

		public abstract PathF GetPath();

		double _fallbackWidth;
		double _fallbackHeight;

		/// <summary>Bindable property for <see cref="Fill"/>.</summary>
		public static readonly BindableProperty FillProperty =
			BindableProperty.Create(nameof(Fill), typeof(Brush), typeof(Shape), null,
				propertyChanging: (bindable, oldvalue, newvalue) =>
				{
					if (oldvalue != null)
						(bindable as Shape)?.StopNotifyingFillChanges();
				},
				propertyChanged: (bindable, oldvalue, newvalue) =>
				{
					if (newvalue != null)
						(bindable as Shape)?.NotifyFillChanges();
				});

		/// <summary>Bindable property for <see cref="Stroke"/>.</summary>
		public static readonly BindableProperty StrokeProperty =
			BindableProperty.Create(nameof(Stroke), typeof(Brush), typeof(Shape), null,
				propertyChanging: (bindable, oldvalue, newvalue) =>
				{
					if (oldvalue != null)
						(bindable as Shape)?.StopNotifyingStrokeChanges();
				},
				propertyChanged: (bindable, oldvalue, newvalue) =>
				{
					var shape = (Shape)bindable;

					if (newvalue != null)
					{
						shape.NotifyStrokeChanges();
					}

					if ((oldvalue is null) != (newvalue is null))
					{
						shape.InvalidateMeasure();
					}
				});

		/// <summary>Bindable property for <see cref="StrokeThickness"/>.</summary>
		public static readonly BindableProperty StrokeThicknessProperty =
			BindableProperty.Create(nameof(StrokeThickness), typeof(double), typeof(Shape), 1.0);

		/// <summary>Bindable property for <see cref="StrokeDashArray"/>.</summary>
		public static readonly BindableProperty StrokeDashArrayProperty =
			BindableProperty.Create(nameof(StrokeDashArray), typeof(DoubleCollection), typeof(Shape), null,
				defaultValueCreator: bindable => new DoubleCollection());

		/// <summary>Bindable property for <see cref="StrokeDashOffset"/>.</summary>
		public static readonly BindableProperty StrokeDashOffsetProperty =
			BindableProperty.Create(nameof(StrokeDashOffset), typeof(double), typeof(Shape), 0.0);

		/// <summary>Bindable property for <see cref="StrokeLineCap"/>.</summary>
		public static readonly BindableProperty StrokeLineCapProperty =
			BindableProperty.Create(nameof(StrokeLineCap), typeof(PenLineCap), typeof(Shape), PenLineCap.Flat);

		/// <summary>Bindable property for <see cref="StrokeLineJoin"/>.</summary>
		public static readonly BindableProperty StrokeLineJoinProperty =
			BindableProperty.Create(nameof(StrokeLineJoin), typeof(PenLineJoin), typeof(Shape), PenLineJoin.Miter);

		/// <summary>Bindable property for <see cref="StrokeMiterLimit"/>.</summary>
		public static readonly BindableProperty StrokeMiterLimitProperty =
			BindableProperty.Create(nameof(StrokeMiterLimit), typeof(double), typeof(Shape), 10.0);

		/// <summary>Bindable property for <see cref="Aspect"/>.</summary>
		public static readonly BindableProperty AspectProperty =
			BindableProperty.Create(nameof(Aspect), typeof(Stretch), typeof(Shape), Stretch.None);

		/// <summary>
		/// Gets or sets the <see cref="Brush"/> used to paint the shape's interior. This is a bindable property.
		/// </summary>
		public Brush Fill
		{
			set { SetValue(FillProperty, value); }
			get { return (Brush)GetValue(FillProperty); }
		}

		/// <summary>
		/// Gets or sets the <see cref="Brush"/> used to paint the shape's outline. This is a bindable property.
		/// </summary>
		public Brush Stroke
		{
			set { SetValue(StrokeProperty, value); }
			get { return (Brush)GetValue(StrokeProperty); }
		}

		/// <summary>
		/// Gets or sets the width of the shape's outline. This is a bindable property.
		/// </summary>
		public double StrokeThickness
		{
			set { SetValue(StrokeThicknessProperty, value); }
			get { return (double)GetValue(StrokeThicknessProperty); }
		}

		/// <summary>
		/// Gets the stroke inset used for path and measurement calculations.
		/// </summary>
		internal double GetPathStrokeInset(bool includeStroke = false) =>
			Stroke is null && !includeStroke ? 0 : StrokeThickness;

		internal virtual PathF GetPath(double strokeInset) => GetPath();

		/// <summary>
		/// Gets or sets the collection of values that specify the pattern of dashes and gaps in the shape's outline. This is a bindable property.
		/// </summary>
		public DoubleCollection StrokeDashArray
		{
			set { SetValue(StrokeDashArrayProperty, value); }
			get { return (DoubleCollection)GetValue(StrokeDashArrayProperty); }
		}

		/// <summary>
		/// Gets or sets the distance within the dash pattern where a dash begins. This is a bindable property.
		/// </summary>
		public double StrokeDashOffset
		{
			set { SetValue(StrokeDashOffsetProperty, value); }
			get { return (double)GetValue(StrokeDashOffsetProperty); }
		}

		/// <summary>
		/// Gets or sets the type of cap used at the start and end of the shape's outline. This is a bindable property.
		/// </summary>
		public PenLineCap StrokeLineCap
		{
			set { SetValue(StrokeLineCapProperty, value); }
			get { return (PenLineCap)GetValue(StrokeLineCapProperty); }
		}

		/// <summary>
		/// Gets or sets the type of join used at the vertices of the shape's outline. This is a bindable property.
		/// </summary>
		public PenLineJoin StrokeLineJoin
		{
			set { SetValue(StrokeLineJoinProperty, value); }
			get { return (PenLineJoin)GetValue(StrokeLineJoinProperty); }
		}

		/// <summary>
		/// Gets or sets the limit on the ratio of the miter length to half the stroke thickness. This is a bindable property.
		/// </summary>
		public double StrokeMiterLimit
		{
			set { SetValue(StrokeMiterLimitProperty, value); }
			get { return (double)GetValue(StrokeMiterLimitProperty); }
		}

		/// <summary>
		/// Gets or sets how the shape is stretched to fill its allocated space. This is a bindable property.
		/// </summary>
		public Stretch Aspect
		{
			set { SetValue(AspectProperty, value); }
			get { return (Stretch)GetValue(AspectProperty); }
		}

		IShape IShapeView.Shape => this;

		PathAspect IShapeView.Aspect
			=> Aspect switch
			{
				Stretch.Fill => PathAspect.Stretch,
				Stretch.Uniform => PathAspect.AspectFit,
				Stretch.UniformToFill => PathAspect.AspectFill,
				Stretch.None => PathAspect.None,
				_ => PathAspect.None
			};

		Paint IShapeView.Fill => Fill;

		Paint IStroke.Stroke => Stroke;

		LineCap IStroke.StrokeLineCap =>
			StrokeLineCap switch
			{
				PenLineCap.Flat => LineCap.Butt,
				PenLineCap.Round => LineCap.Round,
				PenLineCap.Square => LineCap.Square,
				_ => LineCap.Butt
			};

		LineJoin IStroke.StrokeLineJoin =>
			StrokeLineJoin switch
			{
				PenLineJoin.Round => LineJoin.Round,
				PenLineJoin.Bevel => LineJoin.Bevel,
				PenLineJoin.Miter => LineJoin.Miter,
				_ => LineJoin.Round
			};

		public float[] StrokeDashPattern
			=> StrokeDashArray.Select(a => (float)a).ToArray();

		float IStroke.StrokeDashOffset => (float)StrokeDashOffset;

		float IStroke.StrokeMiterLimit => (float)StrokeMiterLimit;

		void NotifyFillChanges()
		{
			var fill = Fill;

			if (fill is ImmutableBrush)
				return;

			if (fill is not null)
			{
				SetInheritedBindingContext(fill, BindingContext);
				_fillChanged ??= (sender, e) => OnPropertyChanged(nameof(Fill));
				_fillProxy ??= new();
				_fillProxy.Subscribe(fill, _fillChanged);

				OnParentResourcesChanged(this.GetMergedResources());
				((IElementDefinition)this).AddResourcesChangedListener(fill.OnParentResourcesChanged);
			}
		}

		void StopNotifyingFillChanges()
		{
			var fill = Fill;

			if (fill is ImmutableBrush)
				return;

			if (fill is not null)
			{
				((IElementDefinition)this).RemoveResourcesChangedListener(fill.OnParentResourcesChanged);

				SetInheritedBindingContext(fill, null);
				_fillProxy?.Unsubscribe();
			}
		}

		void NotifyStrokeChanges()
		{
			var stroke = Stroke;

			if (stroke is ImmutableBrush)
				return;

			if (stroke is not null)
			{
				SetInheritedBindingContext(stroke, BindingContext);
				_strokeChanged ??= (sender, e) => OnPropertyChanged(nameof(Stroke));
				_strokeProxy ??= new();
				_strokeProxy.Subscribe(stroke, _strokeChanged);

				OnParentResourcesChanged(this.GetMergedResources());
				((IElementDefinition)this).AddResourcesChangedListener(stroke.OnParentResourcesChanged);
			}
		}

		void StopNotifyingStrokeChanges()
		{
			var stroke = Stroke;

			if (stroke is ImmutableBrush)
				return;

			if (stroke is not null)
			{
				((IElementDefinition)this).RemoveResourcesChangedListener(stroke.OnParentResourcesChanged);

				SetInheritedBindingContext(stroke, null);
				_strokeProxy?.Unsubscribe();
			}
		}

		PathF IShape.PathForBounds(Graphics.Rect viewBounds)
		{
			return PathForBounds(viewBounds, _includeStrokeInPathForBounds);
		}

		PathF IShapeWithStroke.PathForBounds(Graphics.Rect viewBounds, bool includeStroke)
		{
			// Dispatch through IShape so that derived shapes re-implementing IShape.PathForBounds
			// are still honored, because IShapeWithStroke is internal and cannot be implemented by them.
			var previousIncludeStroke = _includeStrokeInPathForBounds;
			_includeStrokeInPathForBounds = includeStroke;

			try
			{
				return ((IShape)this).PathForBounds(viewBounds);
			}
			finally
			{
				_includeStrokeInPathForBounds = previousIncludeStroke;
			}
		}

		bool _includeStrokeInPathForBounds;

		PathF PathForBounds(Graphics.Rect viewBounds, bool includeStroke)
		{
			_fallbackHeight = viewBounds.Height;
			_fallbackWidth = viewBounds.Width;

			var strokeInset = GetPathStrokeInset(includeStroke);
			var path = GetPath(strokeInset);

			TransformPathForBounds(path, viewBounds, strokeInset);

			return path;
		}

		internal void TransformPathForBounds(PathF path, Graphics.Rect viewBounds, double strokeInset)
		{
#if !(NETSTANDARD || !PLATFORM)

			// TODO: not using this.GetPath().Bounds.Size;
			//       since default GetBoundsByFlattening(0.001) returns incorrect results for curves
			RectF pathBounds = path.GetBoundsByFlattening(1);

			var aspect = Aspect;
			// Cap each inset so Uniform geometry can collapse at the frame center without flipping.
			var horizontalInset = aspect == Stretch.Uniform ? Math.Min(strokeInset, viewBounds.Width) : strokeInset;
			var verticalInset = aspect == Stretch.Uniform ? Math.Min(strokeInset, viewBounds.Height) : strokeInset;
			viewBounds.X += horizontalInset / 2;
			viewBounds.Y += verticalInset / 2;
			viewBounds.Width -= horizontalInset;
			viewBounds.Height -= verticalInset;

			Matrix3x2 transform;

			if (aspect == Stretch.None)
			{
				float translateX = 0;
				float translateY = 0;

				// Check if path needs to be shifted right to fit within view bounds (left edge)
				if (viewBounds.Left > pathBounds.Left)
				{
					translateX = (float)(viewBounds.Left - pathBounds.Left);
				}
				// Check if path needs to be shifted left to fit within view bounds (right edge)
				else if (pathBounds.Right > viewBounds.Right)
				{
					translateX = (float)(viewBounds.Right - pathBounds.Right);
				}

				// Check if path needs to be shifted down to fit within view bounds (top edge)
				if (viewBounds.Top > pathBounds.Top)
				{
					translateY = (float)(viewBounds.Top - pathBounds.Top);
				}
				// Check if path needs to be shifted up to fit within view bounds (bottom edge)
				else if (pathBounds.Bottom > viewBounds.Bottom)
				{
					translateY = (float)(viewBounds.Bottom - pathBounds.Bottom);
				}

				if (translateX != 0 || translateY != 0)
				{
					transform = Matrix3x2.CreateTranslation(translateX, translateY);
				}
				else
				{
					transform = Matrix3x2.Identity;
				}
			}
			else
			{
				transform = Matrix3x2.Identity;

				float calculatedWidth = (float)(viewBounds.Width / pathBounds.Width);
				float calculatedHeight = (float)(viewBounds.Height / pathBounds.Height);

				float widthScale = float.IsNaN(calculatedWidth) || float.IsInfinity(calculatedWidth) ? 0 : calculatedWidth;
				float heightScale = float.IsNaN(calculatedHeight) || float.IsInfinity(calculatedHeight) ? 0 : calculatedHeight;

				switch (aspect)
				{
					case Stretch.None:
						break;

					case Stretch.Fill:
						transform *= Matrix3x2.CreateScale(widthScale, heightScale);

						transform *= Matrix3x2.CreateTranslation(
							(float)(viewBounds.Left - widthScale * pathBounds.Left),
							(float)(viewBounds.Top - heightScale * pathBounds.Top));
						break;

					case Stretch.Uniform:
						float minScale = Math.Min(widthScale, heightScale);

						transform *= Matrix3x2.CreateScale(minScale, minScale);

						transform *= Matrix3x2.CreateTranslation(
							(float)(viewBounds.Left - minScale * pathBounds.Left +
							(viewBounds.Width - minScale * pathBounds.Width) / 2),
							(float)(viewBounds.Top - minScale * pathBounds.Top +
							(viewBounds.Height - minScale * pathBounds.Height) / 2));
						break;

					case Stretch.UniformToFill:
						float maxScale = Math.Max(widthScale, heightScale);

						transform *= Matrix3x2.CreateScale(maxScale, maxScale);

						transform *= Matrix3x2.CreateTranslation(
							(float)(viewBounds.Left - maxScale * pathBounds.Left),
							(float)(viewBounds.Top - maxScale * pathBounds.Top));
						break;
				}
			}

			if (!transform.IsIdentity)
				path.Transform(transform);
#endif
		}

		protected override void OnBindingContextChanged()
		{
			PropagateBindingContextToBrush();

			base.OnBindingContextChanged();
		}

		void PropagateBindingContextToBrush()
		{
			if (Fill is not null)
				SetInheritedBindingContext(Fill, BindingContext);

			if (Stroke is not null)
				SetInheritedBindingContext(Stroke, BindingContext);
		}

		protected override Size MeasureOverride(double widthConstraint, double heightConstraint)
		{
			var result = base.MeasureOverride(widthConstraint, heightConstraint);
			RectF pathBounds;

			if (result.Width != 0 && result.Height != 0 && result.Width > Margin.HorizontalThickness && result.Height > Margin.VerticalThickness)
			{
				return result;
			}

			// TODO: not using this.GetPath().Bounds.Size;
			//       since default GetBoundsByFlattening(0.001) returns incorrect results for curves
			// Get the inner path by subtracting the stroke thickness for a rounded rectangle, as the GetPath() method returns the path including the stroke thickness.
			// For other shapes, the GetPath() method excludes the stroke thickness"
			if (this is IRoundRectangle roundRectangle)
			{
				pathBounds = roundRectangle.InnerPath().GetBoundsByFlattening(1);
			}
			else
			{
				pathBounds = this.GetPath().GetBoundsByFlattening(1);
			}

			SizeF boundsByFlattening = pathBounds.Size;

			result.Height = boundsByFlattening.Height;
			result.Width = boundsByFlattening.Width;

			var strokeInset = GetPathStrokeInset();
			var aspect = Aspect;
			bool includesMargin = aspect == Stretch.Uniform || this is Line or Path or Polyline;
			bool isWidthBounded = false;
			bool isHeightBounded = false;

			if (aspect == Stretch.Uniform)
			{
				widthConstraint = Math.Max(0, widthConstraint - Margin.HorizontalThickness);
				heightConstraint = Math.Max(0, heightConstraint - Margin.VerticalThickness);

				IView view = this;
				// Use the same min/max-clamped explicit requests for scaling and frame sizing.
				widthConstraint = LayoutManager.ResolveConstraints(
					Dimension.IsExplicitSet(view.Width) ? double.PositiveInfinity : widthConstraint,
					view.Width, widthConstraint, view.MinimumWidth, view.MaximumWidth);
				heightConstraint = LayoutManager.ResolveConstraints(
					Dimension.IsExplicitSet(view.Height) ? double.PositiveInfinity : heightConstraint,
					view.Height, heightConstraint, view.MinimumHeight, view.MaximumHeight);

				isWidthBounded = !double.IsInfinity(widthConstraint);
				isHeightBounded = !double.IsInfinity(heightConstraint);

				// A stroke thicker than the available space must not leave a negative size for the geometry.
				widthConstraint = Math.Max(0, widthConstraint - strokeInset);
				heightConstraint = Math.Max(0, heightConstraint - strokeInset);
			}
			else
			{
				widthConstraint -= strokeInset;
				heightConstraint -= strokeInset;
			}

			double scaleX = widthConstraint / result.Width;
			double scaleY = heightConstraint / result.Height;
			scaleX = double.IsNaN(scaleX) || double.IsInfinity(scaleX) ? 0 : scaleX;
			scaleY = double.IsNaN(scaleY) || double.IsInfinity(scaleY) ? 0 : scaleY;

			switch (aspect)
			{
				case Stretch.None:
					result.Height += pathBounds.Y;
					result.Width += pathBounds.X;
					break;

				case Stretch.Fill:
					if (!double.IsInfinity(heightConstraint) || HeightRequest > 0)
					{
						result.Height = HeightRequest < 0 ? heightConstraint : HeightRequest;
					}

					if (!double.IsInfinity(widthConstraint) || WidthRequest > 0)
					{
						result.Width = WidthRequest < 0 ? widthConstraint : WidthRequest;
					}
					break;

				case Stretch.Uniform:
					// Only a bounded axis can limit the scale; an unbounded axis must not collapse it to 0.
					double uniformScale = (isWidthBounded, isHeightBounded) switch
					{
						(true, true) => Math.Min(scaleX, scaleY),
						(true, false) => scaleX,
						(false, true) => scaleY,
						_ => 1,
					};

					result.Height *= uniformScale;
					result.Width *= uniformScale;
					break;

				case Stretch.UniformToFill:
					scaleX = double.IsInfinity(scaleX) ? 0 : scaleX;
					scaleY = double.IsInfinity(scaleY) ? 0 : scaleY;
					double maxScale = Math.Max(scaleX, scaleY);

					if (maxScale != 0)
					{
						result.Height *= maxScale;
						result.Width *= maxScale;
					}
					break;
			}

			result.Height += strokeInset;
			result.Width += strokeInset;

			// Explicit requests size the Uniform frame; the drawing is scaled and centered inside it.
			if (aspect == Stretch.Uniform)
			{
				IView view = this;
				result.Width = LayoutManager.ResolveConstraints(double.PositiveInfinity,
					view.Width, result.Width, view.MinimumWidth, view.MaximumWidth);
				result.Height = LayoutManager.ResolveConstraints(double.PositiveInfinity,
					view.Height, result.Height, view.MinimumHeight, view.MaximumHeight);
			}

			if (includesMargin)
			{
				result.Height += Margin.VerticalThickness;
				result.Width += Margin.HorizontalThickness;
			}

			return result;
		}

		internal virtual double WidthForPathComputation
		{
			get
			{
				var width = Width;

				// If the shape has never been arranged, then Width won't actually have a value;
				// use the fallback value instead.
				return width == -1 ? _fallbackWidth : width;
			}
		}

		internal virtual double HeightForPathComputation
		{
			get
			{
				var height = Height;

				// If the shape has never been arranged, then Height won't actually have a value;
				// use the fallback value instead.
				return height == -1 ? _fallbackHeight : height;
			}
		}
	}
}
