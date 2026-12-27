using System;
using Xunit;

namespace Microsoft.Maui.Controls.Xaml.UnitTests;

[Collection("Xaml Inflation")]
public class RuntimeInflationAllocationTests(ITestOutputHelper output)
{
	// Budgets are calibrated on CI agents, which measure about 16 KB more per page than local runs.
	[Theory]
	[InlineData(false, 64_000)]
	[InlineData(true, 80_000)]
	public void WarmedPageInflation(bool bound, int budgetPerPage)
	{
		var xaml = $$"""
			<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui">
				<VerticalStackLayout>
					<Label Text="{{(bound ? "{Binding First}" : "First")}}" />
					<Label Text="{{(bound ? "{Binding Second}" : "Second")}}" />
				</VerticalStackLayout>
			</ContentPage>
			""";

		var sample = new ContentPage().LoadFromXaml(xaml);
		var layout = Assert.IsType<VerticalStackLayout>(sample.Content);
		Assert.Collection(layout.Children,
			child => CheckLabel(child, "First", bound),
			child => CheckLabel(child, "Second", bound));

		const int iterations = 100;
		for (int i = 0; i < iterations; i++)
			new ContentPage().LoadFromXaml(xaml);

		var pages = new ContentPage[iterations];
		for (int i = 0; i < pages.Length; i++)
			pages[i] = new ContentPage();

		long before = GC.GetAllocatedBytesForCurrentThread();
		foreach (var page in pages)
			page.LoadFromXaml(xaml);
		long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

		output.WriteLine(FormattableString.Invariant($"{(bound ? "Bound" : "Literal")}: {(double)allocated / iterations:F2} bytes per page"));
		Assert.InRange(allocated, 0, (long)budgetPerPage * iterations);
	}

	static void CheckLabel(IView child, string text, bool bound)
	{
		var label = Assert.IsType<Label>(child);
		Assert.Equal(bound, label.GetIsBound(Label.TextProperty));
		if (!bound)
			Assert.Equal(text, label.Text);
	}
}
