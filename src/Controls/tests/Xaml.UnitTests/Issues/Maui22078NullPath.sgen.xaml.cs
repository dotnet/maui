#nullable enable
using System;
using Xunit;

namespace Microsoft.Maui.Controls.Xaml.UnitTests;

public class Maui22078NullPathModel
{
	public Maui22078ViewModel Child { get; init; } = null!;

	public Maui22078ViewModel[] Items { get; } = [null!];

	public string Format(string value) => $"formatted {value}";
}

public partial class Maui22078NullPath : ContentPage
{
	public Maui22078NullPath() => InitializeComponent();

	[Collection("Issue")]
	public class Tests
	{
		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void CompiledGettersFallBackWhenAReceiverIsNull(bool methodBinding)
		{
			var page = new Maui22078NullPath();
			var label = methodBinding ? page.MethodLabel : page.ExpressionLabel;

			label.BindingContext = new Maui22078NullPathModel();
			Assert.Equal(methodBinding ? "missing" : null, label.Text);

			label.BindingContext = new Maui22078NullPathModel { Child = new Maui22078ViewModel() };
			Assert.Equal(methodBinding ? "formatted value" : "value", label.Text);
			var ex = Assert.Throws<NullReferenceException>(() =>
				label.BindingContext = new Maui22078NullPathModel { Child = new Maui22078ViewModel { ThrowFromGetter = true } });
			Assert.Equal("boom", ex.Message);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void IndexedAndCompoundGettersFallBackWhenAReceiverIsNull(bool indexed)
		{
			var page = new Maui22078NullPath();
			var label = indexed ? page.IndexedLabel : page.CompoundLabel;
			var source = new Maui22078NullPathModel { Child = new() };
			source.Items[0] = source.Child;
			label.BindingContext = source;
			Assert.Equal(indexed ? "value" : "2", label.Text);

			label.BindingContext = new Maui22078NullPathModel();
			Assert.Null(label.Text);

			source.Child.ThrowFromGetter = true;
			var ex = Assert.Throws<NullReferenceException>(() => label.BindingContext = source);
			Assert.Equal("boom", ex.Message);
		}

		[Fact]
		public void CompoundGetterPreservesAnExceptionBeforeAnUnreachedNullReceiver()
		{
			var page = new Maui22078NullPath();
			var source = new Maui22078NullPathModel();
			source.Items[0] = new Maui22078ViewModel { ThrowFromGetter = true };

			var ex = Assert.Throws<NullReferenceException>(() => page.OrderedLabel.BindingContext = source);
			Assert.Equal("boom", ex.Message);
		}
	}
}
