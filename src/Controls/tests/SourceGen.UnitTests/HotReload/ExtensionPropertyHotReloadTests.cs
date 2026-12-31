using Microsoft.CodeAnalysis;
using Xunit;

namespace Microsoft.Maui.Controls.SourceGen.UnitTests.HotReload;

[Collection("XamlHotReloadTests")]
public class ExtensionPropertyHotReloadTests
{
	const string PageStub = """
		namespace Test;
		public partial class MainPage : global::Microsoft.Maui.Controls.ContentPage
		{
			private partial void InitializeComponent();
			private global::Microsoft.Maui.Controls.Label Existing = default!;
			private global::Microsoft.Maui.Controls.Label Added = default!;
			public void InitializeComponentRuntime() { }
			public MainPage() => InitializeComponent();
		}
		""";

	[MetadataUpdateTheory]
	[InlineData(false, null, "300", false, 300)]
	[InlineData(true, null, "300", false, 300)]
	[InlineData(false, "300", "150", false, 150)]
	[InlineData(true, "300", "150", false, 150)]
	[InlineData(false, "300", null, false, 0)]
	[InlineData(true, "300", null, false, 0)]
	[InlineData(false, null, null, true, -1)]
	[InlineData(true, null, null, true, -1)]
	public void ExtensionProperty_SetChangeClearAndAddedElement(bool qualified, string? before, string? after, bool addLabel, double expected)
	{
		var property = qualified ? "ext:HotReloadExtensions.Wide" : "Wide";
		string Xaml(string? value, bool addLabel = false) => $$"""
			<m:ContentPage xmlns="clr-namespace:Microsoft.Maui.Controls.SourceGen.UnitTests.HotReload;assembly=Microsoft.Maui.Controls.SourceGen.UnitTests"
				xmlns:m="http://schemas.microsoft.com/dotnet/2021/maui"
				xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
				xmlns:ext="clr-namespace:Microsoft.Maui.Controls.SourceGen.UnitTests.HotReload;assembly=Microsoft.Maui.Controls.SourceGen.UnitTests"
				x:Class="Test.MainPage" {{(value is null ? "" : $"{property}=\"{value}\"")}}>
				<m:VerticalStackLayout>
					<m:Label x:Name="Existing" {{(value is null ? "" : $"{property}=\"{value}\"")}} />
					{{(addLabel ? $"<m:Label x:Name=\"Added\" {property}=\"200\" />" : "")}}
				</m:VerticalStackLayout>
			</m:ContentPage>
			""";

		using var harness = new XamlHotReloadTestHarness(
			nameof(ExtensionProperty_SetChangeClearAndAddedElement), "Test.MainPage", PageStub)
		{
			AdditionalReferences = [MetadataReference.CreateFromFile(typeof(HotReloadExtensions).Assembly.Location)]
		};
		var generation = harness.Generate(Xaml(before), Xaml(after, addLabel));

		harness.RunLive(generation, live =>
		{
			var page = live.GetInstance<ContentPage>();
			var label = page.FindByName<Label>("Existing");
			Assert.Equal(before is null ? -1 : 300, page.WidthRequest);
			Assert.Equal(before is null ? -1 : 300, label.WidthRequest);

			live.ApplyUpdate<ContentPage>(1);
			Assert.Equal(expected, page.WidthRequest);
			Assert.Equal(expected, label.WidthRequest);
			if (addLabel)
				Assert.Equal(200, page.FindByName<Label>("Added").WidthRequest);
			Assert.Same(label, page.FindByName<Label>("Existing"));
		});
	}
}

public static class HotReloadExtensions
{
	extension(VisualElement element)
	{
		public double Wide
		{
			get => element.WidthRequest;
			set => element.WidthRequest = value;
		}
	}
}
