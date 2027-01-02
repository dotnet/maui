using BenchmarkDotNet.Attributes;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Shapes;
using Microsoft.Maui.Graphics;

namespace Microsoft.Maui.Handlers.Benchmarks
{
	/// <summary>
	/// Reads of <see cref="IShapeView.Fill"/>, <see cref="IStroke.Stroke"/> and <see cref="IShadow.Paint"/>,
	/// which handlers do per map and ShapeDrawable does per draw.
	/// </summary>
	[MemoryDiagnoser]
	public class ShapePaintBenchmarker
	{
		IShapeView _solidShape;
		IShapeView _gradientShape;
		IShadow _shadow;
		SolidColorBrush _mutableBrush;
		IShapeView _mutableShape;
		bool _toggle;

		[GlobalSetup]
		public void Setup()
		{
			_solidShape = new Rectangle { Fill = new SolidColorBrush(Colors.Red), Stroke = new SolidColorBrush(Colors.Blue) };
			_gradientShape = new Rectangle
			{
				Fill = new LinearGradientBrush(new GradientStopCollection { new GradientStop(Colors.Red, 0), new GradientStop(Colors.Blue, 1) }),
				Stroke = new RadialGradientBrush(new GradientStopCollection { new GradientStop(Colors.Green, 0), new GradientStop(Colors.Yellow, 1) }),
			};
			_shadow = new Shadow { Brush = new SolidColorBrush(Colors.Black) };
			_mutableBrush = new SolidColorBrush(Colors.Red);
			_mutableShape = new Rectangle { Fill = _mutableBrush };
		}

		// Matches one ShapeDrawable.Draw on main: Stroke read twice, Fill once.
		[Benchmark]
		public Paint ReadSolidFillAndStroke()
		{
			_ = _solidShape.Stroke;
			_ = _solidShape.Stroke;
			return _solidShape.Fill;
		}

		[Benchmark]
		public Paint ReadGradientFillAndStroke()
		{
			_ = _gradientShape.Stroke;
			_ = _gradientShape.Stroke;
			return _gradientShape.Fill;
		}

		[Benchmark]
		public Paint ReadShadowPaint() => _shadow.Paint;

		// A brush that changes before every read still has to produce a new Paint.
		[Benchmark]
		public Paint ChangeColorAndReadFill()
		{
			_toggle = !_toggle;
			_mutableBrush.Color = _toggle ? Colors.Green : Colors.Red;
			return _mutableShape.Fill;
		}
	}
}
