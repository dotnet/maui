using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Text;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Maps;

namespace Microsoft.Maui.Controls.Maps
{
	/// <summary>
	/// Represents an element which is visually drawn on the <see cref="Map"/> control.
	/// </summary>
	public partial class MapElement : Element
	{
		/// <summary>Bindable property for <see cref="StrokeColor"/>.</summary>
		[BindableProperty<Color>]
		public static readonly BindableProperty StrokeColorProperty = BindableProperty<Color?>.CreateCompatible(
			nameof(StrokeColor),
			typeof(MapElement),
			null);

		/// <summary>Bindable property for <see cref="StrokeWidth"/>.</summary>
		[BindableProperty<float>]
		public static readonly BindableProperty StrokeWidthProperty = BindableProperty<float>.CreateCompatible(
			nameof(StrokeWidth),
			typeof(MapElement),
			5f);

		/// <summary>Bindable property for <see cref="IsVisible"/>.</summary>
		[BindableProperty<bool>]
		public static readonly BindableProperty IsVisibleProperty = BindableProperty<bool>.CreateCompatible(
			nameof(IsVisible),
			typeof(MapElement),
			true);

		/// <summary>Bindable property for <see cref="ZIndex"/>.</summary>
		[BindableProperty<int>]
		public static readonly BindableProperty ZIndexProperty = BindableProperty<int>.CreateCompatible(
			nameof(ZIndex),
			typeof(MapElement),
			0);

		/// <summary>
		/// Gets or sets the stroke color. This is a bindable property.
		/// </summary>
		public Color StrokeColor
		{
			get => GetValue((BindableProperty<Color>)StrokeColorProperty);
			set => SetValue((BindableProperty<Color?>)StrokeColorProperty, value);
		}

		/// <summary>
		/// Gets or sets the stroke width. The default value is <c>5f</c>.
		/// This is a bindable property.
		/// </summary>
		public float StrokeWidth
		{
			get => GetValue((BindableProperty<float>)StrokeWidthProperty);
			set => SetValue((BindableProperty<float>)StrokeWidthProperty, value);
		}

		/// <summary>
		/// Gets or sets a value indicating whether the map element is visible on the map.
		/// The default value is <see langword="true"/>.
		/// This is a bindable property.
		/// </summary>
		public bool IsVisible
		{
			get => GetValue((BindableProperty<bool>)IsVisibleProperty);
			set => SetValue((BindableProperty<bool>)IsVisibleProperty, value);
		}

		/// <summary>
		/// Gets or sets the z-index of the map element, which controls its draw order relative to other elements.
		/// Higher values are drawn on top of lower values. The default value is <c>0</c>.
		/// This is a bindable property.
		/// </summary>
		public int ZIndex
		{
			get => GetValue((BindableProperty<int>)ZIndexProperty);
			set => SetValue((BindableProperty<int>)ZIndexProperty, value);
		}

		/// <summary>
		/// Gets or sets the platform counterpart of this map element.
		/// </summary>
		/// <remarks>This should typically not be set by the developer. Doing so might result in unpredictable behavior.</remarks>
		public object? MapElementId { get; set; }
	}
}
