using System;
using Microsoft.Maui.Devices.Sensors;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Maps;

namespace Microsoft.Maui.Controls.Maps
{
	/// <summary>
	/// Represents a circle drawn on the map control.
	/// </summary>
	public partial class Circle : MapElement
	{
		/// <summary>Bindable property for <see cref="Center"/>.</summary>
		[BindableProperty<Location>]
		public static readonly BindableProperty CenterProperty = BindableProperty<Location?>.CreateCompatible(
			nameof(Center),
			typeof(Circle),
			default(Location));

		/// <summary>Bindable property for <see cref="Radius"/>.</summary>
		[BindableProperty<Distance>]
		public static readonly BindableProperty RadiusProperty = BindableProperty<Distance>.CreateCompatible(
			nameof(Radius),
			typeof(Circle),
			default(Distance));

		/// <summary>Bindable property for <see cref="FillColor"/>.</summary>
		[BindableProperty<Color>]
		public static readonly BindableProperty FillColorProperty = BindableProperty<Color?>.CreateCompatible(
			nameof(FillColor),
			typeof(Circle),
			null);

		/// <summary>
		/// Gets or sets the center location. This is a bindable property.
		/// </summary>
		public Location Center
		{
			get => GetValue((BindableProperty<Location>)CenterProperty);
			set => SetValue((BindableProperty<Location?>)CenterProperty, value);
		}

		/// <summary>
		/// Gets or sets the radius. This is a bindable property.
		/// </summary>
		public Distance Radius
		{
			get => GetValue((BindableProperty<Distance>)RadiusProperty);
			set => SetValue((BindableProperty<Distance>)RadiusProperty, value);
		}

		/// <summary>
		/// Gets or sets the fill color. This is a bindable property.
		/// </summary>
		public Color FillColor
		{
			get => GetValue((BindableProperty<Color>)FillColorProperty);
			set => SetValue((BindableProperty<Color?>)FillColorProperty, value);
		}

		/// <summary>
		/// Occurs when the user clicks/taps on the circle element
		/// </summary>
		public event EventHandler? CircleClicked;

		void IMapElement.Clicked()
		{
			CircleClicked?.Invoke(this, EventArgs.Empty);
		}

	}
}
