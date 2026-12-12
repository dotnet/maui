using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Maui.Graphics;
using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests
{

	public class BoxViewUnitTests : BaseTestFixture
	{
		[Fact]
		public void TestConstructor()
		{
			var box = new BoxView
			{
				Color = new Color(0.2f, 0.3f, 0.4f),
				WidthRequest = 20,
				HeightRequest = 30,
				IsPlatformEnabled = true,
			};

			Assert.Equal(new Color(0.2f, 0.3f, 0.4f), box.Color);
			var request = box.Measure(double.PositiveInfinity, double.PositiveInfinity, MeasureFlags.None).Request;
			Assert.Equal(20, request.Width);
			Assert.Equal(30, request.Height);
		}

		[Fact]
		public void DefaultSize()
		{
			var box = new BoxView
			{
				IsPlatformEnabled = true,
			};

			var request = box.Measure(double.PositiveInfinity, double.PositiveInfinity, MeasureFlags.None).Request;
			Assert.Equal(40, request.Width);
			Assert.Equal(40, request.Height);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void LegacyBackgroundLayeringRestoresBackgroundBehindFill(bool useFill)
		{
			const string switchName = "Microsoft.Maui.Controls.BoxView.UseLegacyBackgroundLayering";
			AppContext.TryGetSwitch(switchName, out var previous);
			try
			{
				var box = new BoxView { BackgroundColor = Colors.Blue, CornerRadius = 20 };
				if (useFill)
					box.Fill = Brush.Red;
				else
					box.Color = Colors.Red;
				IView view = box;

				AppContext.SetSwitch(switchName, false);
				Assert.Null(view.Background);

				AppContext.SetSwitch(switchName, true);
				Assert.Equal(Colors.Blue, Assert.IsType<SolidPaint>(view.Background).Color);
			}
			finally
			{
				AppContext.SetSwitch(switchName, previous);
			}
		}
	}
}
