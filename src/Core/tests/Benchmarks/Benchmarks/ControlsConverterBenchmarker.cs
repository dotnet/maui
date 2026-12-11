using System.Globalization;
using BenchmarkDotNet.Attributes;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Shapes;

namespace Microsoft.Maui.Benchmarks
{
	[MemoryDiagnoser]
	public class ControlsConverterBenchmarker
	{
		readonly PointCollectionConverter _pointConverter = new();
		readonly FontAttributesConverter _fontAttributesConverter = new();
		readonly BrushTypeConverter _brushConverter = new();
		readonly PathFigureCollectionConverter _pathConverter = new();
		readonly BindablePropertyConverter _bindablePropertyConverter = new();
		readonly Label _label = new();
		int _toggle;

		[Benchmark]
		public object PointCollection() => _pointConverter.ConvertFromInvariantString("10,20 30.5,40 50,60.25 70,80 90,100");

		[Benchmark]
		public object FontAttributes() => _fontAttributesConverter.ConvertFromInvariantString("Bold, Italic");

		[Benchmark]
		public object LinearGradientBrush() => _brushConverter.ConvertFromInvariantString("linear-gradient(90deg, rgb(255, 0, 0) 0%, #00FF00 50%, #0000FF 100%)");

		[Benchmark]
		public object RadialGradientBrush() => _brushConverter.ConvertFromInvariantString("radial-gradient(circle at left top, #FF0000 10%, #0000FF 90%)");

		[Benchmark]
		public object PathFigureCollection() => _pathConverter.ConvertFrom(null, CultureInfo.InvariantCulture, "M 10.5,100.25 L 100.75,100 C 120.5,90.5 140.25,110.75 160,100 Z");

		[Benchmark]
		public object BindableProperty() => _bindablePropertyConverter.ConvertFromInvariantString("Label.Text");

		[Benchmark]
		public void Transform()
		{
			_toggle ^= 1;
			_label.SetValue(VisualElement.TransformProperty, _toggle == 0
				? "translate(10,20) scale(1.5) rotate(45)"
				: "translate(5,10) scale(2,3) rotateX(30)");
		}
	}
}
