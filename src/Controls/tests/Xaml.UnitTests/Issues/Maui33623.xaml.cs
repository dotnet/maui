using System;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Xunit;

using static Microsoft.Maui.Controls.Xaml.UnitTests.MockSourceGenerator;

namespace Microsoft.Maui.Controls.Xaml.UnitTests;

public partial class Maui33623 : ContentPage
{
	public Maui33623() => InitializeComponent();

	[Collection("Issue")]
	public class Tests
	{
		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		internal void NamedFontSizeEmitsObsoleteDiagnostic(bool treatWarningsAsErrors)
		{
			var compilation = (CSharpCompilation)CreateMauiCompilation();
			if (treatWarningsAsErrors)
				compilation = compilation.WithOptions(compilation.Options.WithGeneralDiagnosticOption(ReportDiagnostic.Error));

			var result = compilation.WithAdditionalSource(
"""
namespace Microsoft.Maui.Controls.Xaml.UnitTests;

[XamlProcessing(XamlInflator.Runtime, true)]
public partial class Maui33623 : ContentPage
{
	public Maui33623() => InitializeComponent();
}
""")
				.RunMauiSourceGenerator(typeof(Maui33623));

			var obsoleteWarnings = result.Diagnostics.Where(d => d.Id == "MAUIX2025").ToArray();
			Assert.Equal(2, obsoleteWarnings.Length);
			Assert.Contains(obsoleteWarnings, d => d.GetMessage().Contains("NamedSize.Large", StringComparison.Ordinal));
			Assert.Contains(obsoleteWarnings, d => d.GetMessage().Contains("NamedSize.Medium", StringComparison.Ordinal));
			Assert.All(obsoleteWarnings, d => Assert.Equal(treatWarningsAsErrors ? DiagnosticSeverity.Error : DiagnosticSeverity.Warning, d.Severity));
		}

		[Theory]
		[XamlInflatorData]
		internal void NamedFontSizeStillInflatesCorrectly(XamlInflator inflator)
		{
			var page = new Maui33623(inflator);
			Assert.Equal(24, page.numericLabel.FontSize);

#pragma warning disable CS0612 // Type or member is obsolete
			Assert.Equal(Device.GetNamedSize(NamedSize.Large, page.largeLabel), page.largeLabel.FontSize);
			Assert.Equal(Device.GetNamedSize(NamedSize.Medium, page.mediumButton), page.mediumButton.FontSize);
#pragma warning restore CS0612 // Type or member is obsolete
		}
	}
}
