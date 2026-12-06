using Xunit;

namespace Microsoft.Maui.Controls.Xaml.UnitTests;

public class TypedBindablePropertyStyleView : View
{
	// The framework pattern: the public field keeps the BindableProperty type, the instance is typed.
	public static readonly BindableProperty ScoreProperty =
		BindableProperty<double>.Create(nameof(Score), typeof(TypedBindablePropertyStyleView), 0d);

	public double Score
	{
		get => GetValue((BindableProperty<double>)ScoreProperty);
		set => SetValue((BindableProperty<double>)ScoreProperty, value);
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
