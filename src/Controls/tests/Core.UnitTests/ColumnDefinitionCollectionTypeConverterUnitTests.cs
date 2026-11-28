using System;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests;

public class ColumnDefinitionCollectionTypeConverterUnitTests : BaseTestFixture
{
	private readonly ColumnDefinitionCollectionTypeConverter _converter = new();

	[Fact]
	public void ConvertNullTest()
	{
		Assert.Throws<InvalidOperationException>(() => _converter.ConvertFromInvariantString(null));
	}

	[Theory]
	[InlineData(false, 1)]
	[InlineData(false, 4)]
	[InlineData(true, 1)]
	[InlineData(true, 4)]
	public void ConvertToRoundTripsMixedLengths(bool rows, int repetitions)
	{
		TypeConverter converter = rows ? new RowDefinitionCollectionTypeConverter() : _converter;
		var expected = string.Join(", ", Enumerable.Repeat("auto, 1*, 2.5*, 42, 0.125", repetitions));
		var definitions = converter.ConvertFromInvariantString(expected);

		var output = Assert.IsType<string>(converter.ConvertTo(null, CultureInfo.GetCultureInfo("fr-FR"), definitions, typeof(string)));
		Assert.Equal(expected, output);
		Assert.Equal(expected, converter.ConvertToInvariantString(converter.ConvertFromInvariantString(output)));
	}

	[Theory]
	[InlineData(false, 0)]
	[InlineData(false, 1)]
	[InlineData(false, 2)]
	[InlineData(false, 18)]
	[InlineData(false, 19)]
	[InlineData(false, 20)]
	[InlineData(false, 100)]
	[InlineData(true, 0)]
	[InlineData(true, 1)]
	[InlineData(true, 2)]
	[InlineData(true, 18)]
	[InlineData(true, 19)]
	[InlineData(true, 20)]
	[InlineData(true, 100)]
	public void ConvertToFormatsExtremeLengths(bool rows, int count)
	{
		// GridLength rejects negative values and NaN, so -0.0 is the only "negative" input
		var lengths = new[]
		{
			new GridLength(double.MaxValue, GridUnitType.Star),
			new GridLength(double.MaxValue),
			new GridLength(double.Epsilon),
			new GridLength(double.PositiveInfinity, GridUnitType.Star),
			GridLength.Auto,
			new GridLength(0.00012345678901234567, GridUnitType.Star),
			new GridLength(-0.0)
		};
		var values = Enumerable.Range(0, count).Select(i => lengths[i % lengths.Length]).ToArray();
		TypeConverter converter = rows ? new RowDefinitionCollectionTypeConverter() : _converter;
		object definitions = rows
			? new RowDefinitionCollection(values.Select(length => new RowDefinition(length)).ToArray())
			: new ColumnDefinitionCollection(values.Select(length => new ColumnDefinition(length)).ToArray());
		var expected = string.Join(", ", values.Select(length =>
			length.IsAuto ? "auto" : length.Value.ToString(CultureInfo.InvariantCulture) + (length.IsStar ? "*" : "")));

		Assert.Equal(expected, converter.ConvertTo(null, CultureInfo.GetCultureInfo("fr-FR"), definitions, typeof(string)));
	}
}