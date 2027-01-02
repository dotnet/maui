#nullable disable
using System;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Controls.Handlers;

namespace Microsoft.Maui.Controls.Shapes
{
	/// <summary>
	/// A shape that can draw complex geometries defined by a <see cref="PathGeometry"/>.
	/// </summary>
	[ElementHandler<PathHandler>]
	public sealed partial class Path : Shape, IShape
	{
		WeakGeometryChangedProxy _dataProxy;
		EventHandler _dataChanged;
		WeakNotifyPropertyChangedProxy _transformProxy;
		PropertyChangedEventHandler _transformChanged;

		/// <summary>
		/// Initializes a new instance of the <see cref="Path"/> class.
		/// </summary>
		public Path() : base()
		{
		}

		public Path(Geometry data) : this()
		{
			Data = data;
		}

		/// <summary>Bindable property for <see cref="Data"/>.</summary>
		[BindableProperty<Geometry>]
		public static readonly BindableProperty DataProperty =
			 BindableProperty<Geometry>.CreateCompatible(nameof(Data), typeof(Path), null,
				 propertyChanging: (bindable, oldValue, newValue) =>
				 {
					 if (oldValue != null)
						 (bindable as Path)?.StopNotifyingDataChanges();
				 },
				 propertyChanged: (bindable, oldValue, newValue) =>
				 {
					 if (newValue != null)
						 (bindable as Path)?.NotifyDataChanges();
				 });

		/// <summary>Bindable property for <see cref="RenderTransform"/>.</summary>
		[BindableProperty<Transform>]
		public static readonly BindableProperty RenderTransformProperty =
			BindableProperty<Transform>.CreateCompatible(nameof(RenderTransform), typeof(Path), null,
				propertyChanging: (bindable, oldValue, newValue) =>
				{
					if (oldValue != null)
						(bindable as Path)?.StopNotifyingTransformChanges();
				},
				propertyChanged: (bindable, oldValue, newValue) =>
				{
					if (newValue != null)
						(bindable as Path)?.NotifyTransformChanges();
				});

		/// <summary>
		/// Gets or sets the <see cref="Geometry"/> that specifies the shape to be drawn. This is a bindable property.
		/// </summary>
		[System.ComponentModel.TypeConverter(typeof(PathGeometryConverter))]
		public Geometry Data
		{
			set { SetValue((BindableProperty<Geometry>)DataProperty, value); }
			get { return GetValue((BindableProperty<Geometry>)DataProperty); }
		}

		/// <summary>
		/// Gets or sets the <see cref="Transform"/> applied to the path geometry. This is a bindable property.
		/// </summary>
		/// <remarks>
		/// On Android, iOS, and Mac Catalyst, set the AppContext switch
		/// <c>Microsoft.Maui.Controls.Path.EnableRenderTransformOverflow</c> to enable drawing
		/// beyond layout bounds. An explicit <see cref="VisualElement.Clip"/> still applies.
		/// </remarks>
		public Transform RenderTransform
		{
			set { SetValue((BindableProperty<Transform>)RenderTransformProperty, value); }
			get { return GetValue((BindableProperty<Transform>)RenderTransformProperty); }
		}

		void NotifyDataChanges()
		{
			var data = Data;

			if (data != null)
			{
				_dataChanged ??= (sender, e) => OnPropertyChanged(nameof(Data));
				_dataProxy ??= new WeakGeometryChangedProxy();
				TrackWeakEventProxy(_dataProxy);
				_dataProxy.Subscribe(data, _dataChanged);
			}
		}

		void StopNotifyingDataChanges()
		{
			_dataProxy?.Unsubscribe();
		}

		void NotifyTransformChanges()
		{
			var renderTransform = RenderTransform;

			if (renderTransform != null)
			{
				_transformChanged ??= OnTransformPropertyChanged;
				_transformProxy ??= new WeakNotifyPropertyChangedProxy();
				TrackWeakEventProxy(_transformProxy);
				_transformProxy.Subscribe(renderTransform, _transformChanged);
			}
		}

		void StopNotifyingTransformChanges()
		{
			_transformProxy?.Unsubscribe();
		}

		void OnTransformPropertyChanged(object sender, PropertyChangedEventArgs args)
		{
			if (args.PropertyName == Transform.ValueProperty.PropertyName)
			{
				OnPropertyChanged(nameof(RenderTransform));
			}
		}

		// Not in the mapper: custom handlers that don't use ShapeViewHandler.Mapper also need this update.
		protected override void OnPropertyChanged([CallerMemberName] string propertyName = null)
		{
			base.OnPropertyChanged(propertyName);

			if (propertyName == DataProperty.PropertyName)
			{
				Handler?.UpdateValue(nameof(IShapeView.Shape));
			}
		}

#if ANDROID || IOS || MACCATALYST
		private protected override void UpdateHandlerValue(string property, bool valueChanged)
		{
			base.UpdateHandlerValue(property, valueChanged);
			// Leave aspect and stroke mappings inherited so application mapper customizations still run.
			if (valueChanged && Handler is Handlers.PathHandler handler)
			{
				switch (property)
				{
					case nameof(Data):
						handler.RefreshRenderingBounds(dataChanged: true);
						break;
					case nameof(Aspect):
					case nameof(Stroke):
					case nameof(StrokeThickness):
					case nameof(StrokeMiterLimit):
						handler.RefreshRenderingBounds();
						break;
					case nameof(FlowDirection):
						handler.UpdateRenderingFlowDirection();
						break;
				}
			}
		}
#endif

		public override PathF GetPath()
		{
			var path = new PathF();

			Data?.AppendPath(path);

			return path;
		}

		internal bool CanCacheGeometry()
		{
			var data = Data;
			if (data is PathGeometry geometry)
			{
				// Poly segments' point edits and custom segments may not raise change
				// notifications, so only cache the known, individually observable types.
				var figures = geometry.Figures;
				for (int i = 0; i < figures.Count; i++)
				{
					var segments = figures[i].Segments;
					for (int j = 0; j < segments.Count; j++)
					{
						var segmentType = segments[j]?.GetType();
						if (segmentType != typeof(LineSegment) && segmentType != typeof(ArcSegment) &&
							segmentType != typeof(BezierSegment) && segmentType != typeof(QuadraticBezierSegment))
							return false;
					}
				}

				return true;
			}

			// A group may include custom geometries or nested changes it doesn't report.
			var type = data?.GetType();
			return type is null || type == typeof(LineGeometry) || type == typeof(RectangleGeometry) || type == typeof(EllipseGeometry);
		}
	}
}
