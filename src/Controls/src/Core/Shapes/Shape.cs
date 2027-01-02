using System;
using System.IO;
using System.Numerics;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Layouts;
using Microsoft.Maui.Primitives;

namespace Microsoft.Maui.Controls.Shapes
{
	/// <summary>
	/// Base class for shape elements, such as <see cref="Ellipse"/>, <see cref="Line"/>, <see cref="Polygon"/>, <see cref="Polyline"/>, and <see cref="Rectangle"/>.
	/// </summary>
	public abstract partial class Shape : View, IShapeView, IShape, IShapeWithStroke, IVersionedShape, IShapeWithReusablePath
	{
		WeakBrushChangedProxy? _fillProxy = null;
		WeakBrushChangedProxy? _strokeProxy = null;
		EventHandler? _fillChanged, _strokeChanged;
		int _version;
		PathCache? _pathCache;

		/// <summary>
		/// Initializes a new instance of the <see cref="Shape"/> class.
		/// </summary>
		public Shape()
		{
		}

		int IVersionedShape.Version => _version;

		protected override void OnPropertyChanged(string? propertyName = null)
		{
			if (_pathCache is { } cache && (propertyName is null or "" ||
				this is Rectangle && propertyName is (nameof(Rectangle.RadiusX) or nameof(Rectangle.RadiusY)) ||
				this is Line && propertyName is (nameof(Line.X1) or nameof(Line.X2) or nameof(Line.Y1) or nameof(Line.Y2)) ||
				this is (Polygon or Polyline) && propertyName == nameof(Polygon.Points) ||
				this is Path && propertyName == nameof(Path.Data)))
			{
				cache.PendingPath = cache.DrawPath = null;
			}

			unchecked
			{
				// Increase the version before propagating the property changed notification
				// so that any code responding to the notification can get the latest version.
				++_version;
			}

			base.OnPropertyChanged(propertyName);
		}

		public abstract PathF GetPath();

		private protected double _fallbackWidth;
		private protected double _fallbackHeight;

		/// <summary>Bindable property for <see cref="Fill"/>.</summary>
		[BindableProperty<Brush>]
		public static readonly BindableProperty FillProperty =
			BindableProperty<Brush?>.CreateCompatible(nameof(Fill), typeof(Shape), null,
				compareByReference: true,
				propertyChanging: (bindable, oldvalue, newvalue) =>
				{
					if (oldvalue != null && !ReferenceEquals(oldvalue, newvalue))
						(bindable as Shape)?.StopNotifyingFillChanges();
				},
				propertyChanged: (bindable, oldvalue, newvalue) =>
				{
					if (newvalue != null && !ReferenceEquals(oldvalue, newvalue))
						(bindable as Shape)?.NotifyFillChanges();
				});

		/// <summary>Bindable property for <see cref="Stroke"/>.</summary>
		[BindableProperty<Brush>]
		public static readonly BindableProperty StrokeProperty =
			BindableProperty<Brush?>.CreateCompatible(nameof(Stroke), typeof(Shape), null,
				compareByReference: true,
				propertyChanging: (bindable, oldvalue, newvalue) =>
				{
					if (oldvalue != null && !ReferenceEquals(oldvalue, newvalue))
						(bindable as Shape)?.StopNotifyingStrokeChanges();
				},
				propertyChanged: (bindable, oldvalue, newvalue) =>
				{
					var shape = (Shape)bindable;

					if (newvalue != null && !ReferenceEquals(oldvalue, newvalue))
					{
						shape.NotifyStrokeChanges();
					}

					if ((oldvalue is null) != (newvalue is null))
					{
						shape.InvalidateMeasure();
					}
				});

		/// <summary>Bindable property for <see cref="StrokeThickness"/>.</summary>
		[BindableProperty<double>]
		public static readonly BindableProperty StrokeThicknessProperty =
			BindableProperty<double>.CreateCompatible(nameof(StrokeThickness), typeof(Shape), 1.0);

		/// <summary>Bindable property for <see cref="StrokeDashArray"/>.</summary>
		[BindableProperty<DoubleCollection>]
		public static readonly BindableProperty StrokeDashArrayProperty =
			BindableProperty<DoubleCollection?>.CreateCompatible(nameof(StrokeDashArray), typeof(Shape), null,
				defaultValueCreator: static bindable => new DoubleCollection()).WithDeferredDefaultValueCreation();

		/// <summary>Bindable property for <see cref="StrokeDashOffset"/>.</summary>
		[BindableProperty<double>]
		public static readonly BindableProperty StrokeDashOffsetProperty =
			BindableProperty<double>.CreateCompatible(nameof(StrokeDashOffset), typeof(Shape), 0.0);

		/// <summary>Bindable property for <see cref="StrokeLineCap"/>.</summary>
		[BindableProperty<PenLineCap>]
		public static readonly BindableProperty StrokeLineCapProperty =
			BindableProperty<PenLineCap>.CreateCompatible(nameof(StrokeLineCap), typeof(Shape), PenLineCap.Flat);

		/// <summary>Bindable property for <see cref="StrokeLineJoin"/>.</summary>
		[BindableProperty<PenLineJoin>]
		public static readonly BindableProperty StrokeLineJoinProperty =
			BindableProperty<PenLineJoin>.CreateCompatible(nameof(StrokeLineJoin), typeof(Shape), PenLineJoin.Miter);

		/// <summary>Bindable property for <see cref="StrokeMiterLimit"/>.</summary>
		[BindableProperty<double>]
		public static readonly BindableProperty StrokeMiterLimitProperty =
			BindableProperty<double>.CreateCompatible(nameof(StrokeMiterLimit), typeof(Shape), 10.0);

		/// <summary>Bindable property for <see cref="Aspect"/>.</summary>
		[BindableProperty<Stretch>]
		public static readonly BindableProperty AspectProperty =
			((BindableProperty<Stretch>)BindableProperty<Stretch>.CreateCompatible(nameof(Aspect), typeof(Shape), Stretch.None))
				.WithInstanceDefault(static bindable => bindable is Shape shape ? shape.DefaultAspect : Stretch.None);

		/// <summary>The <see cref="Aspect"/> of this kind of shape when nothing sets one.</summary>
		private protected virtual Stretch DefaultAspect => Stretch.None;

		/// <summary>
		/// Gets or sets the <see cref="Brush"/> used to paint the shape's interior. This is a bindable property.
		/// </summary>
		public Brush Fill
		{
			set { SetValue((BindableProperty<Brush?>)FillProperty, value); }
			get { return GetValue((BindableProperty<Brush>)FillProperty); }
		}

		/// <summary>
		/// Gets or sets the <see cref="Brush"/> used to paint the shape's outline. This is a bindable property.
		/// </summary>
		public Brush Stroke
		{
			set { SetValue((BindableProperty<Brush?>)StrokeProperty, value); }
			get { return GetValue((BindableProperty<Brush>)StrokeProperty); }
		}

		/// <summary>
		/// Gets or sets the width of the shape's outline. This is a bindable property.
		/// </summary>
		public double StrokeThickness
		{
			set { SetValue((BindableProperty<double>)StrokeThicknessProperty, value); }
			get { return GetValue((BindableProperty<double>)StrokeThicknessProperty); }
		}

		/// <summary>
		/// Gets whether the path for given bounds only depends on those bounds and the shape's own
		/// stroke thickness, so a platform can build an equivalent path itself.
		/// </summary>
		internal bool CanUseNativeShape =>
			Aspect == Stretch.Fill && Width == -1 && Height == -1 && StrokeThickness >= 0;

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
			set { SetValue((BindableProperty<DoubleCollection?>)StrokeDashArrayProperty, value); }
			get { return GetValue((BindableProperty<DoubleCollection>)StrokeDashArrayProperty); }
		}

		/// <summary>
		/// Gets or sets the distance within the dash pattern where a dash begins. This is a bindable property.
		/// </summary>
		public double StrokeDashOffset
		{
			set { SetValue((BindableProperty<double>)StrokeDashOffsetProperty, value); }
			get { return GetValue((BindableProperty<double>)StrokeDashOffsetProperty); }
		}

		/// <summary>
		/// Gets or sets the type of cap used at the start and end of the shape's outline. This is a bindable property.
		/// </summary>
		public PenLineCap StrokeLineCap
		{
			set { SetValue((BindableProperty<PenLineCap>)StrokeLineCapProperty, value); }
			get { return GetValue((BindableProperty<PenLineCap>)StrokeLineCapProperty); }
		}

		/// <summary>
		/// Gets or sets the type of join used at the vertices of the shape's outline. This is a bindable property.
		/// </summary>
		public PenLineJoin StrokeLineJoin
		{
			set { SetValue((BindableProperty<PenLineJoin>)StrokeLineJoinProperty, value); }
			get { return GetValue((BindableProperty<PenLineJoin>)StrokeLineJoinProperty); }
		}

		/// <summary>
		/// Gets or sets the limit on the ratio of the miter length to half the stroke thickness. This is a bindable property.
		/// </summary>
		public double StrokeMiterLimit
		{
			set { SetValue((BindableProperty<double>)StrokeMiterLimitProperty, value); }
			get { return GetValue((BindableProperty<double>)StrokeMiterLimitProperty); }
		}

		/// <summary>
		/// Gets or sets how the shape is stretched to fill its allocated space. This is a bindable property.
		/// </summary>
		public Stretch Aspect
		{
			set { SetValue((BindableProperty<Stretch>)AspectProperty, value); }
			get { return GetValue((BindableProperty<Stretch>)AspectProperty); }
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

		Paint? IShapeView.Fill => Fill?.GetPaint();

		Paint? IStroke.Stroke => Stroke?.GetPaint();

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

		/// <summary>Gets the stroke dash pattern used for rendering.</summary>
		/// <remarks>
		/// The returned array is cached and must not be modified. Update <see cref="StrokeDashArray"/>
		/// to change the pattern. Shapes using the same collection share the cached array.
		/// </remarks>
		public float[] StrokeDashPattern
			// Drawing must not create the mutable default collection exposed by StrokeDashArray.
			=> (GetContext(StrokeDashArrayProperty)?.Values.GetValue() as DoubleCollection)?.GetStrokeDashPattern()
				?? Array.Empty<float>();

		float IStroke.StrokeDashOffset => (float)StrokeDashOffset;

		float IStroke.StrokeMiterLimit => (float)StrokeMiterLimit;

		void NotifyFillChanges()
		{
			var fill = Fill;

			if (fill is ImmutableBrush)
				return;

			if (fill is not null)
			{
				BrushBindingContext.Apply(fill, this, FillProperty);
				_fillChanged ??= (sender, e) => OnPropertyChanged(nameof(Fill));
				_fillProxy ??= new();
				TrackWeakEventProxy(_fillProxy);
				_fillProxy.Subscribe(fill, _fillChanged);

				RefreshResourcesOnBrushAttachment();
				AddResourceScopeChangedListener(fill.ParentResourcesChangedHandler);
			}
		}

		void StopNotifyingFillChanges()
		{
			var fill = Fill;

			if (fill is ImmutableBrush)
				return;

			if (fill is not null)
			{
				((IElementDefinition)this).RemoveResourcesChangedListener(fill.ParentResourcesChangedHandler);

				BrushBindingContext.Release(fill, this, FillProperty);
				_fillProxy?.Detach();
			}
		}

		void NotifyStrokeChanges()
		{
			var stroke = Stroke;

			if (stroke is ImmutableBrush)
				return;

			if (stroke is not null)
			{
				BrushBindingContext.Apply(stroke, this, StrokeProperty);
				_strokeChanged ??= (sender, e) => OnPropertyChanged(nameof(Stroke));
				_strokeProxy ??= new();
				TrackWeakEventProxy(_strokeProxy);
				_strokeProxy.Subscribe(stroke, _strokeChanged);

				RefreshResourcesOnBrushAttachment();
				AddResourceScopeChangedListener(stroke.ParentResourcesChangedHandler);
			}
		}

		void StopNotifyingStrokeChanges()
		{
			var stroke = Stroke;

			if (stroke is ImmutableBrush)
				return;

			if (stroke is not null)
			{
				((IElementDefinition)this).RemoveResourcesChangedListener(stroke.ParentResourcesChangedHandler);

				BrushBindingContext.Release(stroke, this, StrokeProperty);
				_strokeProxy?.Detach();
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

		PathF IShapeWithReusablePath.GetReusablePathForBounds(Graphics.Rect viewBounds)
		{
			// A subclass can reimplement IShape.PathForBounds.
			if (this is not (Ellipse or Rectangle or Polygon or Polyline or Line or Path))
				return ((IShape)this).PathForBounds(viewBounds);

			_fallbackHeight = viewBounds.Height;
			_fallbackWidth = viewBounds.Width;

			var strokeInset = GetPathStrokeInset();
			var cache = GetPathCache(strokeInset);
			if (cache is null)
				return ((IShape)this).PathForBounds(viewBounds);

			var aspect = Aspect;
			if (cache.DrawPath is null || cache.DrawBounds != viewBounds ||
				cache.DrawStrokeInset != strokeInset || cache.DrawAspect != aspect)
			{
				// Consume the untransformed path from measurement. Keep only its bounds
				// so transforming a new draw path never needs a second copy.
				var path = cache.PendingPath ?? GetPath(strokeInset);
#if PLATFORM
				var transform = GetPathTransform(cache.RawBounds, viewBounds, strokeInset, aspect);
				if (!transform.IsIdentity)
					path.Transform(transform);
#endif
				cache.PendingPath = null;
				cache.DrawBounds = viewBounds;
				cache.DrawStrokeInset = strokeInset;
				cache.DrawAspect = aspect;
				cache.DrawPath = path;
			}

			return cache.DrawPath;
		}

		PathCache? GetPathCache(double strokeInset)
		{
			(double Width, double Height, double StrokeInset, int PointsVersion) key = default;
			switch (this)
			{
				case Ellipse or Rectangle:
					key = (WidthForPathComputation, HeightForPathComputation, strokeInset, 0);
					break;
				case Polygon polygon:
					key.PointsVersion = polygon.Points?.Version ?? 0;
					break;
				case Polyline polyline:
					key.PointsVersion = polyline.Points?.Version ?? 0;
					break;
				case Line or Path:
					break;
				default:
					// Subclasses may generate a path from state that Shape cannot observe.
					return null;
			}

			var cache = _pathCache;
			if (cache is not null && cache.Key == key && (cache.PendingPath is not null || cache.DrawPath is not null))
				return cache;

			if (this is Path path && !path.CanCacheGeometry())
				return null;

			var rawPath = GetPath(strokeInset);
			var rawBounds = rawPath.GetBoundsByFlattening(1);
			cache ??= new PathCache();
			cache.Key = key;
			cache.PendingPath = rawPath;
			cache.RawBounds = rawBounds;
			cache.DrawPath = null;
			return _pathCache = cache;
		}

		sealed class PathCache
		{
			public (double Width, double Height, double StrokeInset, int PointsVersion) Key;
			public PathF? PendingPath;
			public RectF RawBounds;
			public PathF? DrawPath;
			public Graphics.Rect DrawBounds;
			public double DrawStrokeInset;
			public Stretch DrawAspect;
		}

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
#if PLATFORM
			TransformPathForBounds(path, viewBounds, strokeInset, Aspect);
#endif
		}

		internal static void TransformPathForBounds(PathF path, Graphics.Rect viewBounds, double strokeInset, Stretch aspect)
		{
#if PLATFORM
			// TODO: not using this.GetPath().Bounds.Size;
			//       since default GetBoundsByFlattening(0.001) returns incorrect results for curves
			var transform = GetPathTransform(path.GetBoundsByFlattening(1), viewBounds, strokeInset, aspect);
			if (!transform.IsIdentity)
				path.Transform(transform);
#endif
		}

#if PLATFORM
		static Matrix3x2 GetPathTransform(RectF pathBounds, Graphics.Rect viewBounds, double strokeInset, Stretch aspect)
		{
			viewBounds.X += strokeInset / 2;
			viewBounds.Y += strokeInset / 2;
			viewBounds.Width -= strokeInset;
			viewBounds.Height -= strokeInset;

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

			return transform;
		}
#endif

		protected override void OnBindingContextChanged()
		{
			PropagateBindingContextToBrush();

			base.OnBindingContextChanged();
		}

		void PropagateBindingContextToBrush()
		{
			if (Fill is not null)
				BrushBindingContext.Apply(Fill, this, FillProperty);

			if (Stroke is not null)
				BrushBindingContext.Apply(Stroke, this, StrokeProperty);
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
				pathBounds = GetPathCache(GetPathStrokeInset())?.RawBounds ?? GetPath().GetBoundsByFlattening(1);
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
