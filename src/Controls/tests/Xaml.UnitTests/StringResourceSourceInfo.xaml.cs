using System;
using Xunit;

namespace Microsoft.Maui.Controls.Xaml.UnitTests;

public partial class StringResourceSourceInfo : ContentPage
{
	public StringResourceSourceInfo() => InitializeComponent();

	[Collection("Issue")]
	public class Tests
	{
#if DEBUG
		[Theory]
		[XamlInflatorData]
		internal void RetainedStringResourceKeepsSourceLocation(XamlInflator inflator)
		{
			const string diagnosticsSwitch = "Microsoft.Maui.RuntimeFeature.EnableMauiDiagnostics";
			var previous = RuntimeFeature.EnableMauiDiagnostics;
			AppContext.SetSwitch(diagnosticsSwitch, true);
			try
			{
				var page = new StringResourceSourceInfo(inflator);
				var message = Assert.IsType<string>(page.Resources["message"]);
				var info = Assert.IsType<SourceInfo>(VisualDiagnostics.GetSourceInfo(message));
				Assert.Equal("StringResourceSourceInfo.xaml;assembly=Microsoft.Maui.Controls.Xaml.UnitTests", info.SourceUri.OriginalString.Replace('\\', '/'));
				Assert.Equal(6, info.LineNumber);
				Assert.Equal(10, info.LinePosition);
			}
			finally
			{
				AppContext.SetSwitch(diagnosticsSwitch, previous);
			}
		}
#endif
	}
}
