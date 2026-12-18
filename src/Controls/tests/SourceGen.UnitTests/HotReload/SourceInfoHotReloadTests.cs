using System;
using System.Collections.Generic;
using Xunit;

namespace Microsoft.Maui.Controls.SourceGen.UnitTests.HotReload;

[Collection("XamlHotReloadTests")]
public class SourceInfoHotReloadTests
{
	[MetadataUpdateTheory]
	[InlineData(true)]
	[InlineData(false)]
	public void NewElementsHaveSourceInfoAtAddWhenDiagnosticsAreEnabled(bool enableDiagnostics)
	{
		const string pageSource = """
			namespace TestSourceInfo;
			public partial class MainPage
			{
				public MainPage() => InitializeComponent();
			}
			""";
		const string before = """
			<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
			             x:Class="TestSourceInfo.MainPage">
			  <Label Text="Before" />
			</ContentPage>
			""";
		const string after = """
			<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
			             x:Class="TestSourceInfo.MainPage">
			  <VerticalStackLayout>
			    <Border>
			      <Label Text="After" />
			    </Border>
			  </VerticalStackLayout>
			</ContentPage>
			""";

		using var harness = new XamlHotReloadTestHarness(
			nameof(NewElementsHaveSourceInfoAtAddWhenDiagnosticsAreEnabled), "TestSourceInfo.MainPage", pageSource);
		Dictionary<string, XamlHotReloadDocument> Snapshot(string xaml) =>
			new() { ["MainPage.xaml"] = new(xaml, EnableDiagnostics: enableDiagnostics) };
		var generation = harness.GenerateDocuments(Snapshot(before), Snapshot(after));

		const string diagnosticsSwitch = "Microsoft.Maui.RuntimeFeature.EnableMauiDiagnostics";
		AppContext.TryGetSwitch(diagnosticsSwitch, out var previousDiagnostics);
		AppContext.SetSwitch(diagnosticsSwitch, true);
		try
		{
			harness.RunLive(generation, live =>
			{
				var additions = new Dictionary<object, SourceInfo?>(ReferenceEqualityComparer.Instance);
				void OnTreeChanged(object? sender, VisualTreeChangeEventArgs args)
				{
					if (args.ChangeType == VisualTreeChangeType.Add)
						additions.TryAdd(args.Child, VisualDiagnostics.GetSourceInfo(args.Child));
				}

				var page = live.GetInstance<ContentPage>();
				VisualDiagnostics.VisualTreeChanged += OnTreeChanged;
				try
				{
					live.ApplyUpdate<ContentPage>(1);
				}
				finally
				{
					VisualDiagnostics.VisualTreeChanged -= OnTreeChanged;
				}

				var layout = Assert.IsType<VerticalStackLayout>(page.Content);
				var border = Assert.IsType<Border>(Assert.Single(layout.Children));
				var label = Assert.IsType<Label>(border.Content);
				AssertSourceInfo(layout, 4, 4);
				AssertSourceInfo(border, 5, 6);
				AssertSourceInfo(label, 6, 8);

				void AssertSourceInfo(VisualElement element, int line, int column)
				{
					Assert.True(additions.TryGetValue(element, out var source));
					if (enableDiagnostics)
					{
						Assert.NotNull(source);
						Assert.Equal($"MainPage.xaml;assembly={harness.AssemblyName}", source.SourceUri.OriginalString);
						Assert.Equal(line, source.LineNumber);
						Assert.Equal(column, source.LinePosition);
					}
					else
					{
						Assert.Null(source);
					}
				}
			});
		}
		finally
		{
			AppContext.SetSwitch(diagnosticsSwitch, previousDiagnostics);
		}
	}
}
