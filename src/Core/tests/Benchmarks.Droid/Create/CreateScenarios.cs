using Android.Views;
using Android.Widget;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using AView = Android.Views.View;
using MauiApplication = Microsoft.Maui.Controls.Application;
using View = Microsoft.Maui.Controls.View;

namespace Benchmarks.Droid;

/// <summary>
/// Item templates for the item creation benchmarks: the sample-content app's XAML item templates
/// (compiled by the XAML source generator) and every control of the rebind suite.
/// </summary>
static class CreateScenarios
{
	public const double Width = 360;
	public const double MaxHeight = 400;

	static CreateTemplates? s_templates;
	static SampleResources? s_resources;

	public static readonly string[] XamlScenarios = ["Task", "ProjectCard", "InlineRow", "Label"];

	public static IEnumerable<string> All =>
		XamlScenarios.Select(static name => "Xaml" + name).Concat(RebindTemplates.Scenarios.Where(static s => s != "Mixed"));

	public static bool IsXaml(string scenario) => scenario.StartsWith("Xaml", StringComparison.Ordinal);

	/// <summary>Applies the sample app's resources (implicit styles and colors) to the application.</summary>
	public static void ApplySampleResources()
	{
		var app = MauiApplication.Current!;
		s_resources ??= new SampleResources();
		if (!app.Resources.MergedDictionaries.Contains(s_resources))
			app.Resources.MergedDictionaries.Add(s_resources);
	}

	public static void RemoveSampleResources()
	{
		if (s_resources is not null)
			MauiApplication.Current!.Resources.MergedDictionaries.Remove(s_resources);
	}

	public static DataTemplate Template(string scenario)
	{
		if (IsXaml(scenario))
		{
			s_templates ??= new CreateTemplates();
			return (DataTemplate)s_templates[scenario["Xaml".Length..]];
		}

		return new DataTemplate(() => RebindTemplates.Create(scenario));
	}

	public static object[] Items(string scenario, int count)
	{
		var items = new object[count];
		for (var i = 0; i < count; i++)
		{
			items[i] = scenario switch
			{
				"XamlProjectCard" => new CreateProject(i),
				_ when IsXaml(scenario) => new CreateTask(i),
				_ => new RebindItem(i % 2 == 1),
			};
		}
		return items;
	}

	public static AView NativeView(View view)
	{
		var handler = view.Handler as IPlatformViewHandler
			?? throw new InvalidOperationException($"{view.GetType().Name} has no Android handler.");
		return handler.ContainerView ?? handler.PlatformView
			?? throw new InvalidOperationException($"{view.GetType().Name} has no Android platform view.");
	}

	public static int CountViews(AView view)
	{
		var count = 1;
		if (view is ViewGroup group)
		{
			for (var i = 0; i < group.ChildCount; i++)
				count += CountViews(group.GetChildAt(i)!);
		}
		return count;
	}
}

/// <summary>
/// An attached container that, like RecyclerView during its layout, doesn't propagate its children's
/// layout requests, so that item views are measured and laid out only by the benchmark.
/// </summary>
sealed class CreateHost : FrameLayout
{
	public CreateHost(Android.Content.Context context) : base(context)
	{
	}

	public bool PassLayoutRequests { get; set; } = true;

	public override void RequestLayout()
	{
		if (PassLayoutRequests)
			base.RequestLayout();
	}
}
