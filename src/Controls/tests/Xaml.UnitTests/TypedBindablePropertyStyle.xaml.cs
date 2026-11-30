using Xunit;

namespace Microsoft.Maui.Controls.Xaml.UnitTests;

public class TypedBindablePropertyStyleView : View
{
	public static readonly BindableProperty<double> ScoreProperty =
		BindableProperty<double>.Create(nameof(Score), typeof(TypedBindablePropertyStyleView), 0d);

	public double Score
	{
		get => GetValue(ScoreProperty);
		set => SetValue(ScoreProperty, value);
	}
}

public partial class TypedBindablePropertyStyle : ContentPage
{
	public TypedBindablePropertyStyle() => InitializeComponent();

	[Collection("Xaml Inflation")]
	public class Tests
	{
		[Theory]
		[XamlInflatorData]
		internal void StyleSetterResolvesTypedBindablePropertyField(XamlInflator inflator)
		{
			var page = new TypedBindablePropertyStyle(inflator);

			Assert.Equal(3.5, page.styled.Score);
			Assert.Equal(2d, page.direct.Score);
		}
	}
}
