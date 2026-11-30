using System.Globalization;
using BenchmarkDotNet.Attributes;
using Microsoft.Maui.Converters;

namespace Microsoft.Maui.Benchmarks
{
	[MemoryDiagnoser]
	public class CoreConverterBenchmarker
	{
		readonly ThicknessTypeConverter _thickness = new();
		readonly CornerRadiusTypeConverter _cornerRadius = new();
		readonly SafeAreaEdgesTypeConverter _safeArea = new();
		readonly EasingTypeConverter _easing = new();
		readonly KeyboardTypeConverter _keyboard = new();

		[Benchmark]
		public object ThicknessFromXaml() => _thickness.ConvertFrom(null, CultureInfo.InvariantCulture, "10, 20, 30, 40");

		[Benchmark]
		public object ThicknessFromCss() => _thickness.ConvertFrom(null, CultureInfo.InvariantCulture, "10 20 30");

		[Benchmark]
		public object ThicknessToString() => _thickness.ConvertTo(null, CultureInfo.InvariantCulture, new Thickness(1.5, 2, 3, 4), typeof(string));

		[Benchmark]
		public object CornerRadiusFromXaml() => _cornerRadius.ConvertFrom(null, CultureInfo.InvariantCulture, "1,2,3,4");

		[Benchmark]
		public object CornerRadiusToString() => _cornerRadius.ConvertTo(null, CultureInfo.InvariantCulture, new CornerRadius(1, 2, 3, 4), typeof(string));

		[Benchmark]
		public object SafeAreaFromString() => _safeArea.ConvertFrom(null, CultureInfo.InvariantCulture, "Container, SoftInput, All, None");

		[Benchmark]
		public object EasingFromString() => _easing.ConvertFrom(null, CultureInfo.InvariantCulture, "Easing.CubicInOut");

		[Benchmark]
		public object KeyboardFromString() => _keyboard.ConvertFrom(null, CultureInfo.InvariantCulture, "Keyboard.Telephone");
	}
}
