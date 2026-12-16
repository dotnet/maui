using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebView.Maui;
using Microsoft.Extensions.DependencyInjection;

namespace Microsoft.Maui.MauiBlazorWebView.UnitTests;

public class HybridHostPageRendererTests
{
	[Fact]
	public async Task CustomRenderModeCreatesMountAndRegistersBoundary()
	{
		using var services = new ServiceCollection().BuildServiceProvider();

		var result = await HybridHostPageRenderer.RenderAsync(services, typeof(HostWithCustomRenderMode));

		Assert.Equal("<div id=\"app\"></div>", result.Html);
		var registration = Assert.Single(result.Registrations);
		Assert.Equal("#app", registration.Selector);
		Assert.Equal(typeof(LiveBoundary), registration.ComponentType);
	}

	[Fact]
	public async Task InteractiveBoundaryRejectsAuthoredParameter()
	{
		using var services = new ServiceCollection().BuildServiceProvider();

		var exception = await Assert.ThrowsAsync<NotSupportedException>(
			() => HybridHostPageRenderer.RenderAsync(services, typeof(HostWithParameterizedBoundary)));

		Assert.Contains($"'{typeof(ParameterizedBoundary).FullName}'", exception.Message, StringComparison.Ordinal);
		Assert.Contains($"'{nameof(ParameterizedBoundary.Label)}'", exception.Message, StringComparison.Ordinal);
	}

	[Fact]
	public async Task InteractiveBoundaryInTableBodyIsRejected()
	{
		using var services = new ServiceCollection().BuildServiceProvider();

		var exception = await Assert.ThrowsAsync<NotSupportedException>(
			() => HybridHostPageRenderer.RenderAsync(services, typeof(HostWithTableBodyBoundary)));

		Assert.Contains($"'{typeof(LiveBoundary).FullName}'", exception.Message, StringComparison.Ordinal);
		Assert.Contains("<tbody>", exception.Message, StringComparison.Ordinal);
	}

	[Fact]
	public async Task InteractiveBoundaryInTableCellKeepsItsMount()
	{
		using var services = new ServiceCollection().BuildServiceProvider();

		var result = await HybridHostPageRenderer.RenderAsync(services, typeof(HostWithTableCellBoundary));

		Assert.Equal("<table><tbody><tr><td><div id=\"app\"></div></td></tr></tbody></table>", result.Html);
		Assert.Equal("#app", Assert.Single(result.Registrations).Selector);
	}

	[Fact]
	public async Task AsyncHostRegistersOnlySurvivingInteractiveBoundaries()
	{
		var gate = new RenderGate();
		using var services = new ServiceCollection().AddSingleton(gate).BuildServiceProvider();

		var render = HybridHostPageRenderer.RenderAsync(services, typeof(AsyncHost));
		await gate.LoadingRendered.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
		Assert.False(render.IsCompleted);
		gate.Completion.SetResult();
		var result = await render.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

		Assert.Equal(new[] { HybridHostPageRenderer.HeadOutletSelector, "#app-1", "#app-2" },
			result.Registrations.Select(registration => registration.Selector));
		Assert.All(result.Registrations.Skip(1), registration =>
		{
			Assert.Equal(typeof(LiveBoundary), registration.ComponentType);
			Assert.Contains($"id=\"{registration.Selector[1..]}\"", result.Html, StringComparison.Ordinal);
		});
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

	private sealed class HostWithTableBodyBoundary : ComponentBase
	{
		protected override void BuildRenderTree(RenderTreeBuilder builder)
		{
			builder.OpenElement(0, "table");
			builder.OpenElement(1, "tbody");
			builder.OpenComponent<HostWithCustomRenderMode>(2);
			builder.CloseComponent();
			builder.CloseElement();
			builder.CloseElement();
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

	private sealed class HostWithParameterizedBoundary : ComponentBase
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
	}
}
