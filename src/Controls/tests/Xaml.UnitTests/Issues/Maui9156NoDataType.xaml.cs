using System;
using Microsoft.Maui.Controls.Core.UnitTests;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Dispatching;
using Microsoft.Maui.UnitTests;
using Xunit;

namespace Microsoft.Maui.Controls.Xaml.UnitTests;

public partial class Maui9156NoDataType : ContentPage
{
	public Maui9156NoDataType() => InitializeComponent();

	[Collection("Issue")]
	public class Tests : IDisposable
	{
		public Tests() => DispatcherProvider.SetCurrent(new DispatcherProviderStub());
		public void Dispose() => DispatcherProvider.SetCurrent(null);

		[Theory]
		[XamlInflatorData]
		internal void AttachedGetterCanTakeANarrowerTypeThanInferredSource(XamlInflator inflator)
		{
			var page = new Maui9156NoDataType(inflator);
			var source = new ContentPage();
			NavigationPage.SetHasBackButton(source, false);
			page.backButtonLabel.BindingContext = source;

			Assert.Equal(bool.FalseString, page.backButtonLabel.Text);
			NavigationPage.SetHasBackButton(source, true);
			Assert.Equal(bool.TrueString, page.backButtonLabel.Text);

			if (inflator is XamlInflator.SourceGen)
				Assert.IsAssignableFrom<TypedBindingBase>(page.backButtonLabel.GetContext(Label.TextProperty).Bindings.GetValue());
		}

		[Theory]
		[InlineData(XamlInflator.SourceGen)]
		internal void InferredAttachedBindingUsesFallbackForIncompatibleReceiver(XamlInflator inflator)
		{
			var page = new Maui9156NoDataType(inflator);

			page.visualStatesLabel.BindingContext = new Span();

			Assert.Equal("missing", page.visualStatesLabel.Text);
			Assert.IsAssignableFrom<TypedBindingBase>(page.visualStatesLabel.GetContext(Label.TextProperty).Bindings.GetValue());
		}

		[Theory]
		[XamlInflatorData]
		internal void PrefixedAttachedPropertyWithoutAnyDataType(XamlInflator inflator)
		{
			var page = new Maui9156NoDataType(inflator);
			// Set from code so SourceGen can't infer the source type from the XAML.
			page.tagLabel.BindingContext = page.source;

			Assert.Equal("initial", page.tagLabel.Text);
			Maui9156Layout.SetTag(page.source, "changed");
			Assert.Equal("changed", page.tagLabel.Text);

			var binding = page.tagLabel.GetContext(Label.TextProperty).Bindings.GetValue();
			if (inflator is XamlInflator.SourceGen)
				Assert.IsAssignableFrom<TypedBindingBase>(binding);
		}

		[Theory]
		[XamlInflatorData]
		internal void AttachedPropertyAfterUnknownSegmentKeepsReflectionFallback(XamlInflator inflator)
		{
			var page = new Maui9156NoDataType(inflator);
			page.nestedTagLabel.BindingContext = new Maui9156ObjectItemViewModel { Item = new Label() };
			Assert.IsType<Binding>(page.nestedTagLabel.GetContext(Label.TextProperty).Bindings.GetValue());
		}
	}
}
