using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using Microsoft.Maui.Devices.Sensors;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Maps;

namespace Microsoft.Maui.Controls.Maps
{
	/// <summary>
	/// Represents a polygon drawn on the map control.
	/// </summary>
	public partial class Polygon : MapElement
	{
		/// <summary>Bindable property for <see cref="FillColor"/>.</summary>
		[BindableProperty<Color>]
		public static readonly BindableProperty FillColorProperty = BindableProperty<Color?>.CreateCompatible(
			nameof(FillColor),
			typeof(Polygon),
			default(Color));

		/// <summary>
		/// Gets or sets the fill color. This is a bindable property.
		/// </summary>
		public Color FillColor
		{
			get => GetValue((BindableProperty<Color>)FillColorProperty);
			set => SetValue((BindableProperty<Color?>)FillColorProperty, value);
		}

		/// <summary>
		/// Gets a list of locations on the map which forms the outline of this polygon on the map.
		/// </summary>
		public IList<Location> Geopath { get; }

		/// <summary>
		/// Occurs when the user clicks/taps on the polygon element
		/// </summary>
		public event EventHandler? PolygonClicked;

		void IMapElement.Clicked()
		{
			PolygonClicked?.Invoke(this, EventArgs.Empty);
		}

		/// <summary>
		/// Initializes a new instance of the <see cref="Polygon"/> class.
		/// </summary>
		public Polygon()
		{
			var observable = new ObservableCollection<Location>();
			observable.CollectionChanged += (sender, args) => OnPropertyChanged(nameof(Geopath));
			Geopath = observable;
		}
	}
}
