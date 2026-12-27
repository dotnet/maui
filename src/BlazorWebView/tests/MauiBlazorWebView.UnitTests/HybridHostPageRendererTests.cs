using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebView.Maui;
using Microsoft.Extensions.DependencyInjection;

namespace Microsoft.Maui.MauiBlazorWebView.UnitTests;

public class HybridHostPageRendererTests
{
	[Fact]
	public async Task ScopedDependencyUsesTheStaticHostNavigationContext()
	{
		var registrations = new ServiceCollection();
		registrations.AddMauiBlazorWebView();
		registrations.AddMauiBlazorWebView();
		registrations.AddScoped<HostUrl>();
		await using var services = registrations.BuildServiceProvider();

		var page = await RenderedHostPage.RenderAsync(typeof(HostWithScopedUrl), services, new Uri("https://localhost/"), "/orders", null);

		Assert.Equal("https://localhost/orders", page.Html);
		await using var interactiveScope = services.CreateAsyncScope();
		var interactiveNavigation = interactiveScope.ServiceProvider.GetRequiredService<NavigationManager>();
		Assert.Throws<InvalidOperationException>(() => { _ = interactiveNavigation.Uri; });
	}

	private sealed class HostUrl(NavigationManager navigation)
	{
		public string Uri => navigation.Uri;
	}

	private sealed class HostWithScopedUrl : ComponentBase
	{
		[Inject] private HostUrl Url { get; set; } = null!;

		protected override void BuildRenderTree(RenderTreeBuilder builder) => builder.AddContent(0, Url.Uri);
	}

	[Fact]
	public async Task CustomRenderModeCreatesMountAndRegistersBoundary()
	{
		using var services = new ServiceCollection().BuildServiceProvider();

		var result = await HybridHostPageRenderer.RenderAsync(services, typeof(HostWithCustomRenderMode));

		var registration = Assert.Single(result.Roots);
		Assert.StartsWith($"[{HybridHostPageRenderer.MountAttribute}=\"", registration.Selector, StringComparison.Ordinal);
		Assert.Equal($"<div {registration.Selector[1..^1]}></div>", result.Html);
		Assert.Equal(typeof(LiveBoundary), registration.ComponentType);
	}

	[Fact]
	public async Task InteractiveBoundaryForwardsAuthoredParameter()
	{
		using var services = new ServiceCollection().BuildServiceProvider();

		var result = await HybridHostPageRenderer.RenderAsync(services, typeof(HostWithParameterizedBoundary));

		var parameter = Assert.Single(Assert.Single(result.Roots).Parameters!);
		Assert.Equal(nameof(ParameterizedBoundary.Label), parameter.Key);
		Assert.Equal("Authored label", parameter.Value);
	}

	[Fact]
	public async Task InteractiveBoundaryRejectsRenderFragment()
	{
		using var services = new ServiceCollection().BuildServiceProvider();

		var exception = await Assert.ThrowsAsync<NotSupportedException>(
			() => HybridHostPageRenderer.RenderAsync(services, typeof(HostWithFragment)));

		Assert.Contains($"'{typeof(ParameterizedBoundary).FullName}'", exception.Message, StringComparison.Ordinal);
		Assert.Contains($"'{nameof(ParameterizedBoundary.ChildContent)}'", exception.Message, StringComparison.Ordinal);
	}

	[Fact]
	public async Task InteractiveBoundaryInTableCellKeepsItsMount()
	{
		using var services = new ServiceCollection().BuildServiceProvider();

		var result = await HybridHostPageRenderer.RenderAsync(services, typeof(HostWithTableCellBoundary));

		var selector = Assert.Single(result.Roots).Selector;
		Assert.Equal($"<table><tbody><tr><td><div {selector[1..^1]}></div></td></tr></tbody></table>", result.Html);
	}

	[Fact]
	public async Task AsyncHostRegistersOnlySurvivingInteractiveBoundaries()
	{
		var gate = new RenderGate();
		using var services = new ServiceCollection().AddSingleton(gate).BuildServiceProvider();

		var render = HybridHostPageRenderer.RenderAsync(services, typeof(AsyncHost), appRootElementId: "app");
		await gate.LoadingRendered.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
		Assert.False(render.IsCompleted);
		gate.Completion.SetResult();
		var result = await render.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

		Assert.Equal(3, result.Roots.Length);
		Assert.Equal(HybridHostPageRenderer.HeadOutletSelector, result.Roots[0].Selector);
		var first = result.Roots[1].Selector;
		var second = result.Roots[2].Selector;
		Assert.NotEqual(first, second);
		Assert.Contains($"<div {first[1..^1]} id=\"app\"></div>", result.Html, StringComparison.Ordinal);
		Assert.Contains($"<div {second[1..^1]}></div>", result.Html, StringComparison.Ordinal);
		Assert.All(result.Roots.Skip(1), registration => Assert.Equal(typeof(LiveBoundary), registration.ComponentType));
	}

	internal sealed class RenderGate
	{
		public TaskCompletionSource LoadingRendered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
		public TaskCompletionSource Completion { get; set; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
	}

	internal sealed class AsyncHost : ComponentBase
	{
		[Inject] public RenderGate Gate { get; set; } = null!;

		protected override Task OnInitializedAsync() => Gate.Completion.Task;

		protected override void BuildRenderTree(RenderTreeBuilder builder)
		{
			builder.OpenComponent<HeadOutlet>(0);
			builder.AddComponentRenderMode(RenderMode.InteractiveAuto);
			builder.CloseComponent();

			if (!Gate.Completion.Task.IsCompleted)
			{
				builder.OpenComponent<LoadingBoundary>(1);
				builder.AddComponentRenderMode(RenderMode.InteractiveAuto);
				builder.CloseComponent();
				builder.OpenComponent<HeadOutlet>(2);
				builder.AddComponentRenderMode(RenderMode.InteractiveAuto);
				builder.CloseComponent();
				Gate.LoadingRendered.TrySetResult();
			}
			else
			{
				builder.OpenComponent<LiveBoundary>(3);
				builder.AddComponentRenderMode(RenderMode.InteractiveAuto);
				builder.CloseComponent();
				builder.OpenComponent<LiveBoundary>(4);
				builder.AddComponentRenderMode(RenderMode.InteractiveAuto);
				builder.CloseComponent();
			}
		}
	}

	private sealed class LoadingBoundary : ComponentBase { }
	internal sealed class LiveBoundary : ComponentBase { }

	private sealed class CustomRenderMode : IComponentRenderMode { }

	private sealed class HostWithCustomRenderMode : ComponentBase
	{
		protected override void BuildRenderTree(RenderTreeBuilder builder)
		{
			builder.OpenComponent<LiveBoundary>(0);
			builder.AddComponentRenderMode(new CustomRenderMode());
			builder.CloseComponent();
		}
	}

	private sealed class HostWithTableCellBoundary : ComponentBase
	{
		protected override void BuildRenderTree(RenderTreeBuilder builder)
		{
			builder.OpenElement(0, "table");
			builder.OpenElement(1, "tbody");
			builder.OpenElement(2, "tr");
			builder.OpenElement(3, "td");
			builder.OpenComponent<HostWithCustomRenderMode>(4);
			builder.CloseComponent();
			builder.CloseElement();
			builder.CloseElement();
			builder.CloseElement();
			builder.CloseElement();
		}
	}

	internal sealed class HostWithParameterizedBoundary : ComponentBase
	{
		protected override void BuildRenderTree(RenderTreeBuilder builder)
		{
			builder.OpenComponent<ParameterizedBoundary>(0);
			builder.AddComponentParameter(1, nameof(ParameterizedBoundary.Label), "Authored label");
			builder.AddComponentRenderMode(RenderMode.InteractiveAuto);
			builder.CloseComponent();
		}
	}

	private sealed class ParameterizedBoundary : ComponentBase
	{
		[Parameter, EditorRequired] public string Label { get; set; } = "";
		[Parameter] public RenderFragment? ChildContent { get; set; }
	}

	private sealed class HostWithFragment : ComponentBase
	{
		protected override void BuildRenderTree(RenderTreeBuilder builder)
		{
			builder.OpenComponent<ParameterizedBoundary>(0);
			builder.AddComponentParameter(1, nameof(ParameterizedBoundary.ChildContent), (RenderFragment)(static _ => { }));
			builder.AddComponentRenderMode(new CustomRenderMode());
			builder.CloseComponent();
		}
	}
}
