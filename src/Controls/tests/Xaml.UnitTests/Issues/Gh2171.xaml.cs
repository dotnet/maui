using System;
using Xunit;

namespace Microsoft.Maui.Controls.Xaml.UnitTests;

public partial class Gh2171 : ContentPage
{
	public Gh2171() => InitializeComponent();

	[Collection("Issue")]
	public class Tests
	{
		[Theory]
		[XamlInflatorData]
		internal void ParsingNestedMarkups(XamlInflator inflator)
		{
			var layout = new Gh2171(inflator);
			var markup = layout.BindingContext as Gh2171Extension;
			Assert.NotNull(markup);
			Assert.Equal("foo", markup.Foo);
			Assert.Equal("bar", markup.Bar);
			Assert.Equal("Text", (markup.Binding as Binding).Path);
		}

#if DEBUG
		[Theory]
		[XamlInflatorData]
		internal void SourceInfoIsAvailableDuringProvideValueAndOnBindingContext(XamlInflator inflator)
		{
			const string diagnosticsSwitch = "Microsoft.Maui.RuntimeFeature.EnableMauiDiagnostics";
			var previous = RuntimeFeature.EnableMauiDiagnostics;
			AppContext.SetSwitch(diagnosticsSwitch, true);
			try
			{
				var page = new Gh2171(inflator);
				var markup = Assert.IsType<Gh2171Extension>(page.BindingContext);
				var before = Assert.IsType<SourceInfo>(markup.SourceInfoDuringProvideValue);
				var retained = Assert.IsType<SourceInfo>(VisualDiagnostics.GetSourceInfo(markup));
				Assert.Contains("Gh2171.xaml;assembly=", before.SourceUri.OriginalString, StringComparison.Ordinal);
				Assert.True(before.LineNumber > 0);
				Assert.Equal(before.SourceUri, retained.SourceUri);
				Assert.Equal(before.LineNumber, retained.LineNumber);
				Assert.Equal(before.LinePosition, retained.LinePosition);
			}
			finally
			{
				AppContext.SetSwitch(diagnosticsSwitch, previous);
			}
		}
#endif
	}
}

[AcceptEmptyServiceProvider]
public class Gh2171Extension : IMarkupExtension
{
	public string Foo { get; set; }
	public string Bar { get; set; }
	public BindingBase Binding { get; set; }
	internal SourceInfo SourceInfoDuringProvideValue { get; private set; }

	object IMarkupExtension.ProvideValue(IServiceProvider serviceProvider)
	{
		SourceInfoDuringProvideValue = VisualDiagnostics.GetSourceInfo(this);
		return this;
	}
}
