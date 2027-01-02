#nullable disable
using Microsoft.Maui.Graphics;

namespace Microsoft.Maui.Controls
{
	public class Shadow : Element, IShadow
	{
		/// <summary>Bindable property for <see cref="Radius"/>.</summary>
		[BindableProperty<float>]
		public static readonly BindableProperty RadiusProperty = BindableProperty<float>.CreateCompatible(nameof(Radius), typeof(Shadow), 10f);

		/// <summary>Bindable property for <see cref="Opacity"/>.</summary>
		[BindableProperty<float>]
		public static readonly BindableProperty OpacityProperty = BindableProperty<float>.CreateCompatible(nameof(Opacity), typeof(Shadow), 1f);

		/// <summary>Bindable property for <see cref="Brush"/>.</summary>
		[BindableProperty<Brush>]
		public static readonly BindableProperty BrushProperty = BindableProperty<Brush>.CreateCompatible(nameof(Brush), typeof(Shadow), Brush.Black);

		/// <summary>Bindable property for <see cref="Offset"/>.</summary>
		[BindableProperty<Point>]
		public static readonly BindableProperty OffsetProperty = BindableProperty<Point>.CreateCompatible(nameof(Offset), typeof(Shadow), default);

		Paint IShadow.Paint => Brush?.GetPaint();

		// Created on first use: most shadows never get an implicit style.
		internal MergedStyle _mergedStyle;

		internal MergedStyle MergedStyle => _mergedStyle ??= new MergedStyle(this);

		public Shadow()
		{
			MergedStyle.RegisterImplicitStyles(this);
		}

		public float Radius
		{
			get { return GetValue((BindableProperty<float>)RadiusProperty); }
			set { SetValue((BindableProperty<float>)RadiusProperty, value); }
		}

		public float Opacity
		{
			get { return GetValue((BindableProperty<float>)OpacityProperty); }
			set { SetValue((BindableProperty<float>)OpacityProperty, value); }
		}

		public Brush Brush
		{
			get { return GetValue((BindableProperty<Brush>)BrushProperty); }
			set { SetValue((BindableProperty<Brush>)BrushProperty, value); }
		}

		public Point Offset
		{
			get { return GetValue((BindableProperty<Point>)OffsetProperty); }
			set { SetValue((BindableProperty<Point>)OffsetProperty, value); }
		}
	}
}
