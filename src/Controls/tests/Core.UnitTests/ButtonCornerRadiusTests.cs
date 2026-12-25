using Microsoft.Maui.Controls.Shapes;
using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests
{
	public class ButtonCornerRadiusTests : BaseTestFixture
	{
		static readonly CornerRadius PlatformDefault = new CornerRadius(-1);

		[Fact]
		public void DefaultsKeepThePlatformShape()
		{
			Assert.Equal(PlatformDefault, new Button().CornerRadius);
			Assert.Equal(PlatformDefault, new ImageButton().CornerRadius);
			Assert.Equal(PlatformDefault, new RadioButton().CornerRadius);
			Assert.Equal(PlatformDefault, new ContentButton().CornerRadius);
		}

		[Fact]
		public void SingleValueRoundsEveryCorner()
		{
			var button = new Button { CornerRadius = 25 };

			Assert.Equal(new CornerRadius(25, 25, 25, 25), button.CornerRadius);
		}

		[Fact]
		public void PerCornerValueReachesTheHandlerInterface()
		{
			var radius = new CornerRadius(1, 2, 3, 4);

			Assert.Equal(radius, ((IButtonStroke)new Button { CornerRadius = radius }).CornerRadius);
			Assert.Equal(radius, ((IButtonStroke)new ImageButton { CornerRadius = radius }).CornerRadius);
			Assert.Equal(radius, ((IButtonStroke)new RadioButton { CornerRadius = radius }).CornerRadius);
			Assert.Equal(radius, ((IButtonStroke)new ContentButton { CornerRadius = radius }).CornerRadius);
		}

		[Fact]
		public void IntegerBindingStillConverts()
		{
			// View models written against the old int property keep working.
			var button = new Button { BindingContext = new { Radius = 12 } };
			button.SetBinding(Button.CornerRadiusProperty, "Radius");

			Assert.Equal(new CornerRadius(12), button.CornerRadius);
		}

		[Fact]
		public void IntegerStyleSetterStillConverts()
		{
			var style = new Style(typeof(Button));
			style.Setters.Add(new Setter { Property = Button.CornerRadiusProperty, Value = 7 });

			var button = new Button { Style = style };

			Assert.Equal(new CornerRadius(7), button.CornerRadius);
		}

		[Fact]
		public void ChangingOneCornerRaisesPropertyChanged()
		{
			var button = new Button { CornerRadius = 10 };
			var raised = false;
			button.PropertyChanged += (_, e) => raised |= e.PropertyName == nameof(Button.CornerRadius);

			button.CornerRadius = new CornerRadius(10, 10, 0, 10);

			Assert.True(raised);
		}

		[Fact]
		public void LegacyBorderElementReportsTopLeft()
		{
			var button = new Button { CornerRadius = new CornerRadius(6, 1, 2, 3) };

			Assert.Equal(6, ((IBorderElement)button).CornerRadius);
			Assert.Equal(-1, ((IBorderElement)button).CornerRadiusDefaultValue);
		}

		[Theory]
		[InlineData(4, 8, 12, 16, 4, 8, 12, 16)]
		[InlineData(-8, 12, 0, -1, 0, 12, 0, 0)]
		[InlineData(-1, -2, -3, -4, -1, -1, -1, -1)]
		public void RadioButtonTemplateUsesEachCorner(int topLeft, int topRight, int bottomLeft, int bottomRight,
			int expectedTopLeft, int expectedTopRight, int expectedBottomLeft, int expectedBottomRight)
		{
			var radioButton = new RadioButton
			{
				ControlTemplate = RadioButton.DefaultTemplate,
				CornerRadius = new CornerRadius(topLeft, topRight, bottomLeft, bottomRight),
			};

			var root = Assert.IsType<Border>((radioButton as IControlTemplated).TemplateRoot);
			var shape = Assert.IsType<RoundRectangle>(root.StrokeShape);

			Assert.Equal(new CornerRadius(expectedTopLeft, expectedTopRight, expectedBottomLeft, expectedBottomRight), shape.CornerRadius);
		}

		[Fact]
		public void RadioButtonTemplateKeepsLegacyShapeWhenRadiusIsUnset()
		{
			var radioButton = new RadioButton { ControlTemplate = RadioButton.DefaultTemplate };
			var root = Assert.IsType<Border>(((IControlTemplated)radioButton).TemplateRoot);

			Assert.Equal(PlatformDefault, Assert.IsType<RoundRectangle>(root.StrokeShape).CornerRadius);

			radioButton.CornerRadius = 0;
			Assert.Equal(new CornerRadius(0), Assert.IsType<RoundRectangle>(root.StrokeShape).CornerRadius);

			radioButton.ClearValue(RadioButton.CornerRadiusProperty);
			Assert.Equal(PlatformDefault, Assert.IsType<RoundRectangle>(root.StrokeShape).CornerRadius);
		}
	}
}
