using System;
using Xunit;

namespace Microsoft.Maui.Controls.Xaml.UnitTests;

public partial class RuntimeSourceInfoUri : ContentPage
{
	public RuntimeSourceInfoUri() => InitializeComponent();

	[Collection("Issue")]
	public class Tests
	{
		[Fact]
		public void RuntimeInflationSharesSourceUriAcrossInstancesAndTemplateContent()
		{
			const string diagnosticsSwitch = "Microsoft.Maui.RuntimeFeature.EnableMauiDiagnostics";
			var previous = RuntimeFeature.EnableMauiDiagnostics;
			AppContext.SetSwitch(diagnosticsSwitch, true);
			try
			{
				var first = new RuntimeSourceInfoUri();
				var second = new RuntimeSourceInfoUri();
				var template = Assert.IsType<Microsoft.Maui.Controls.DataTemplate>(first.Resources["template"]);
				var label = Assert.IsType<Label>(template.CreateContent());
				var page = Assert.IsType<SourceInfo>(VisualDiagnostics.GetSourceInfo(first));
				var child = Assert.IsType<SourceInfo>(VisualDiagnostics.GetSourceInfo(first.Content));
				var nextPage = Assert.IsType<SourceInfo>(VisualDiagnostics.GetSourceInfo(second));
				var templateChild = Assert.IsType<SourceInfo>(VisualDiagnostics.GetSourceInfo(label));

				Assert.Equal("RuntimeSourceInfoUri.rt.xaml;assembly=Microsoft.Maui.Controls.Xaml.UnitTests", page.SourceUri.OriginalString.Replace('\\', '/'));
				Assert.Same(page.SourceUri, child.SourceUri);
				Assert.Same(page.SourceUri, nextPage.SourceUri);
				Assert.Same(page.SourceUri, templateChild.SourceUri);
				Assert.Equal(7, templateChild.LineNumber);
				Assert.Equal(14, templateChild.LinePosition);

				var other = Assert.IsType<SourceInfo>(VisualDiagnostics.GetSourceInfo(new Gh2171(XamlInflator.Runtime)));
				Assert.NotSame(page.SourceUri, other.SourceUri);
				Assert.Equal("Issues/Gh2171.xaml;assembly=Microsoft.Maui.Controls.Xaml.UnitTests", other.SourceUri.OriginalString.Replace('\\', '/'));
				Assert.Equal(2, other.LineNumber);
				Assert.Equal(2, other.LinePosition);
			}
			finally
			{
				AppContext.SetSwitch(diagnosticsSwitch, previous);
			}
		}
	}
}
