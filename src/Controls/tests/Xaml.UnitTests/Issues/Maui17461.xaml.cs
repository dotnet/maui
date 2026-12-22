using System;
using Microsoft.CodeAnalysis;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Controls.Core.UnitTests;
using Xunit;

namespace Microsoft.Maui.Controls.Xaml.UnitTests;

public partial class Maui17461 : ContentPage
{

	public Maui17461() => InitializeComponent();

	[Collection("Issue")]
	public class Test : IDisposable
	{
		public Test() => AppInfo.SetCurrent(new MockAppInfo());

		public void Dispose() => AppInfo.SetCurrent(null);

		[Theory]
		[InlineData("net7.0-ios", XamlInflator.SourceGen, true)]
		[InlineData("net7.0-android", XamlInflator.SourceGen, false)]
		[InlineData("net7.0-macos", XamlInflator.SourceGen, false)]
		internal void MissingKeyException(string targetFramework, XamlInflator inflator, bool warns)
		{
			if (inflator == XamlInflator.SourceGen)
			{
				var result = MockSourceGenerator.RunMauiSourceGenerator(MockSourceGenerator.CreateMauiCompilation(), typeof(Maui17461), targetFramework);
				if (!warns)
				{
					Assert.Empty(result.Diagnostics);
					return;
				}

				var diagnostic = Assert.Single(result.Diagnostics);
				Assert.Equal("MAUIG2065", diagnostic.Id);
				Assert.Equal(DiagnosticSeverity.Warning, diagnostic.Severity);
				Assert.Contains("LightSmoke", diagnostic.GetMessage(), StringComparison.Ordinal);
			}
		}
	}
}