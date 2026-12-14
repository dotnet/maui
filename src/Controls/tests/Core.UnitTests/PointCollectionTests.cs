using System.Globalization;
using Microsoft.Maui.Graphics;
using Xunit;

namespace Microsoft.Maui.Controls.Shapes.UnitTests
{
	public class PointCollectionTests
	{
		PointCollectionConverter _pointCollectionConverter;


		public PointCollectionTests()
		{
			_pointCollectionConverter = new PointCollectionConverter();
		}

		[Fact]
		public void ConvertStringToPointCollectionTest()
		{
			PointCollection result = _pointCollectionConverter.ConvertFromInvariantString("0 48, 0 144, 96 150, 100 0, 192 0, 192 96, 50 96, 48 192, 150 200 144 48") as PointCollection;

			Assert.NotNull(result);
			Assert.Equal(10, result.Count);
		}

		[Fact]
		public void ConvertEmptyPointCollectionToString()
		{
			Assert.Equal("", _pointCollectionConverter.ConvertToInvariantString(new PointCollection()));
		}

		[Fact]
		public void ConvertPointCollectionToStringUsesInvariantCulture()
		{
			var original = CultureInfo.CurrentCulture;
			try
			{
				CultureInfo.CurrentCulture = new CultureInfo("fr-FR");
				Assert.Equal("1.5, -2", _pointCollectionConverter.ConvertToInvariantString(new PointCollection { new Point(1.5, -2) }));
				Assert.Equal("0, 48, 0.25, 144, 96.5, 150", _pointCollectionConverter.ConvertToInvariantString(new PointCollection { new Point(0, 48), new Point(0.25, 144), new Point(96.5, 150) }));
			}
			finally
			{
				CultureInfo.CurrentCulture = original;
			}
		}
	}
}