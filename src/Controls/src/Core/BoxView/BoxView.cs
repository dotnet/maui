#nullable disable
using System;
using System.Runtime.CompilerServices;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Controls.Handlers;

namespace Microsoft.Maui.Controls
{
	/// <summary>
	/// A <see cref="View" /> used to draw a solid colored rectangle.
	/// </summary>
	/// <remarks>
	/// To restore rendering the background behind <see cref="Color"/> or <see cref="Fill"/>,
	/// set the <c>Microsoft.Maui.Controls.BoxView.UseLegacyBackgroundLayering</c>
	/// AppContext switch to <see langword="true"/> before creating your views.
	/// </remarks>
	[ElementHandler<BoxViewHandler>]
	public partial class BoxView : View, IColorElement, ICornerElement, IElementConfiguration<BoxView>, IShapeView, IShape, IShapeWithReusablePath, IShapeViewWithSolidFill
	{
		WeakBrushChangedProxy _fillProxy = null;
		EventHandler _fillChanged;

		/// <summary>Bindable property for <see cref="Color"/>.</summary>
		[BindableProperty<Color>]
		public static readonly BindableProperty ColorProperty = ColorElement.ColorProperty;

		/// <summary>Bindable property for <see cref="CornerRadius"/>.</summary>
		[BindableProperty<CornerRadius>]
		public static readonly BindableProperty CornerRadiusProperty = CornerElement.CornerRadiusProperty;

		/// <summary>Bindable property for <see cref="Fill"/>.</summary>
		[BindableProperty<Brush>]
		public static readonly BindableProperty FillProperty =
			BindableProperty<Brush>.CreateCompatible(nameof(Fill), typeof(BoxView), null,
				compareByReference: true,
				propertyChanging: (bindable, oldvalue, newvalue) =>
				{
					if (oldvalue != null && !ReferenceEquals(oldvalue, newvalue))
					{
						(bindable as BoxView)?.StopNotifyingFillChanges();
					}
				},
				propertyChanged: (bindable, oldvalue, newvalue) =>
				{
					if (newvalue != null && !ReferenceEquals(oldvalue, newvalue))
					{
						(bindable as BoxView)?.NotifyFillChanges();
					}
				});

		PlatformConfigurationRegistry<BoxView> _platformConfigurationRegistry;

		/// <summary>
		/// Initializes a new instance of the BoxView class.
		/// </summary>
		public BoxView()
		{
		}

		/// <summary>
		/// Gets or sets the color which will fill the rectangle. This is a bindable property.
		/// </summary>
		/// <value>The color that is used to fill the rectangle.</value>
		public Color Color
		{
			get => GetValue((BindableProperty<Color>)ColorElement.ColorProperty);
			set => SetValue((BindableProperty<Color>)ColorElement.ColorProperty, value);
		}

		/// <summary>
		/// Gets or sets the brush that fills the interior of the BoxView.
		/// </summary>
		/// <value>
		/// A <see cref="Brush"/> object that describes how the BoxView's interior is painted.
		/// The default value is <see langword="null"/>.
		/// </value>
		public Brush Fill
		{
			get => GetValue((BindableProperty<Brush>)FillProperty);
			set => SetValue((BindableProperty<Brush>)FillProperty, value);
		}

		/// <summary>
		/// Gets or sets the corner radius for the box view.
		/// </summary>
		/// <value>The corner radius for the box view.</value>
		/// <remarks>When specifying corner radii, the order of values is top left, top right, bottom left, and bottom right.</remarks>
		public CornerRadius CornerRadius
		{
			get => GetValue((BindableProperty<CornerRadius>)CornerElement.CornerRadiusProperty);
			set => SetValue((BindableProperty<CornerRadius>)CornerElement.CornerRadiusProperty, value);
		}

		/// <inheritdoc/>
		public IPlatformElementConfiguration<T, BoxView> On<T>() where T : IConfigPlatform
		{
			return (_platformConfigurationRegistry ??= new PlatformConfigurationRegistry<BoxView>(this)).On<T>();
		}

		/// <summary>
		/// Measures the desired size of the BoxView.
		/// </summary>
		/// <param name="widthConstraint">The available width.</param>
		/// <param name="heightConstraint">The available height.</param>
		/// <returns>A <see cref="SizeRequest"/> with a default size of 40x40.</returns>
		[Obsolete("Use MeasureOverride instead")]
		protected override SizeRequest OnMeasure(double widthConstraint, double heightConstraint)
		{
			return new SizeRequest(new Size(40, 40));
		}

		void NotifyFillChanges()
		{
			var fill = Fill;

			if (fill is ImmutableBrush)
			{
				return;
			}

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
			{
				return;
			}

			if (fill is not null)
			{
				((IElementDefinition)this).RemoveResourcesChangedListener(fill.ParentResourcesChangedHandler);

				BrushBindingContext.Release(fill, this, FillProperty);
				_fillProxy?.Detach();
			}
		}

#nullable enable
		/// <inheritdoc/>
		protected override void OnPropertyChanged([CallerMemberName] string? propertyName = null)
		{
			base.OnPropertyChanged(propertyName);

			if (propertyName == BackgroundColorProperty.PropertyName ||
				propertyName == ColorProperty.PropertyName ||
				propertyName == FillProperty.PropertyName ||
				propertyName == IsVisibleProperty.PropertyName ||
				propertyName == BackgroundProperty.PropertyName ||
#if IOS || MACCATALYST
				// Request a shape redraw when resizing an initially empty BoxView on Apple platforms.
				// Other platforms already redraw on resize and do not need this additional shape update.
				propertyName == WidthRequestProperty.PropertyName ||
				propertyName == HeightRequestProperty.PropertyName ||
#endif
				propertyName == CornerRadiusProperty.PropertyName)
			{
				Handler?.UpdateValue(nameof(IShapeView.Shape));
			}
		}

		IShape? IShapeView.Shape => this;

		PathAspect IShapeView.Aspect => PathAspect.None;

		SolidPaint? _colorPaint;

		Paint? IShapeView.Fill
		{
			get
			{
				if (Fill is { } fill)
					return fill.GetPaint();

				var color = Color;
				if (color is null)
					return _colorPaint = null;

				if (!ReferenceEquals(_colorPaint?.Color, color))
					_colorPaint = new SolidPaint(color);

				return _colorPaint;
			}
		}

		Color? IShapeViewWithSolidFill.SolidFillColor => Fill is null ? Color : null;

		// Color and Fill take the place of the background instead of being drawn over it,
		// so a translucent Color blends with what is behind the BoxView.
		Paint? IView.Background
		{
			get
			{
				if ((Fill is not null || Color is not null) &&
					!(AppContext.TryGetSwitch("Microsoft.Maui.Controls.BoxView.UseLegacyBackgroundLayering", out var enabled) && enabled))
					return null;
				var background = Background;
				if (background is not null && !background.IsEmpty)
					return background.GetPaint();
				if (BackgroundColor.IsNotDefault())
					return new SolidPaint(BackgroundColor);

				return null;
			}
		}

		// Color and Fill take the place of the background instead of being drawn over it,
		// so a translucent Color blends with what is behind the BoxView.
		Paint? IView.Background
		{
			get
			{
				if ((Fill is not null || Color is not null) &&
					!(AppContext.TryGetSwitch("Microsoft.Maui.Controls.BoxView.UseLegacyBackgroundLayering", out var enabled) && enabled))
					return null;
				if (!Brush.IsNullOrEmpty(Background))
					return Background;
				if (BackgroundColor.IsNotDefault())
					return new SolidPaint(BackgroundColor);

				return null;
			}
		}

		Paint? IStroke.Stroke => null;

		double IStroke.StrokeThickness => 0;

		LineCap IStroke.StrokeLineCap => LineCap.Butt;

		LineJoin IStroke.StrokeLineJoin => LineJoin.Miter;

		float[]? IStroke.StrokeDashPattern => null;

		float IStroke.StrokeDashOffset => 0f;

		float IStroke.StrokeMiterLimit => 0;

		/// <summary>
		/// Creates the path for the BoxView based on its bounds and corner radius.
		/// </summary>
		/// <param name="bounds">The bounds of the BoxView.</param>
		/// <returns>A <see cref="PathF"/> representing the shape of the BoxView.</returns>
		PathF IShape.PathForBounds(Rect bounds) => CreatePath(bounds, CornerRadius);

		// The path that ShapeDrawable draws, kept until the bounds or the corner radius change.
		PathF? _reusablePath;
		Rect _reusablePathBounds;
		CornerRadius _reusablePathCornerRadius;

		PathF IShapeWithReusablePath.GetReusablePathForBounds(Rect bounds)
		{
			// A subclass can reimplement IShape.PathForBounds, which then has to be used.
			if (GetType() != typeof(BoxView))
				return ((IShape)this).PathForBounds(bounds);

			var cornerRadius = CornerRadius;

			if (_reusablePath is null || _reusablePathBounds != bounds || _reusablePathCornerRadius != cornerRadius)
			{
				_reusablePath = CreatePath(bounds, cornerRadius);
				_reusablePathBounds = bounds;
				_reusablePathCornerRadius = cornerRadius;
			}

			return _reusablePath;
		}

		static PathF CreatePath(Rect bounds, CornerRadius cornerRadius)
		{
			var path = new PathF();

			// Without rounded corners, a rectangle has fewer segments to build and convert.
			if (cornerRadius == default)
			{
				path.AppendRectangle(bounds);
			}
			else
			{
				path.AppendRoundedRectangle(
					bounds,
					(float)cornerRadius.TopLeft,
					(float)cornerRadius.TopRight,
					(float)cornerRadius.BottomLeft,
					(float)cornerRadius.BottomRight);
			}

			return path;
		}
#nullable disable

	}
}