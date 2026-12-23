#nullable disable
using System.Collections.ObjectModel;
using System.ComponentModel;
using Microsoft.Maui.Graphics;

namespace Microsoft.Maui.Controls
{
	[System.ComponentModel.TypeConverter(typeof(Shapes.PointCollectionConverter))]
	public sealed class PointCollection : ObservableCollection<Point>
	{
		internal int Version { get; private set; }

		protected override void OnPropertyChanged(PropertyChangedEventArgs e)
		{
			unchecked
			{
				Version++;
			}

			base.OnPropertyChanged(e);
		}

		public PointCollection() : base()
		{
		}

		public PointCollection(Point[] p)
			: base(p)
		{
		}

		public static implicit operator PointCollection(Point[] d)
			=> d == null ? new() : new(d);
	}
}