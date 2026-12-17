using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Text.Encodings.Web;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Components.HtmlRendering.Infrastructure;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.RenderTree;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

// BL0006: this type intentionally derives from StaticHtmlRenderer and overrides the render-mode
// resolution hook — the same extension point the framework's own renderers use — to host a full
// document in a WebView. These APIs are stable enough for this controlled use.
#pragma warning disable BL0006

namespace Microsoft.AspNetCore.Components.WebView.Maui
{
	/// <summary>
	/// Statically renders a full-document host component (an <c>App.razor</c> equivalent) to an HTML
	/// string that can be served as the <see cref="BlazorWebView"/> host page, and collects the
	/// interactive components declared with a render mode so they can be attached to the live
	/// document after load.
	/// </summary>
	/// <remarks>
	/// Blazor Hybrid has no server endpoint, so it cannot render an interactive island inside the
	/// document like a Blazor Web App does. Instead, an interactive <c>@rendermode</c> boundary is
	/// converted into a mount element plus a selector-based attach registration:
	/// <list type="bullet">
	/// <item><description><c>HeadOutlet</c> (or a type derived from it) is attached at
	/// <c>head::after</c>.</description></item>
	/// <item><description>Other interactive components attach to mount elements identified by
	/// a private data attribute.</description></item>
	/// </list>
	/// The render mode value itself is documentary; every render mode is treated identically, because
	/// Blazor Hybrid is always interactive in-process.
	/// </remarks>
	internal sealed class HybridHostPageRenderer : StaticHtmlRenderer
	{
		internal const string HeadOutletSelector = "head::after";
		internal const string MountAttribute = "data-maui-blazor-root";

		private readonly List<HybridRootComponentRegistration> _registrations = new();
		private readonly ResourceAssetCollection _assets;
		private readonly string? _appRootElementId;
		private string? _mountPrefix;
		private bool _requiresMountValidation;
		private int _mountElementCount;

		private HybridHostPageRenderer(IServiceProvider serviceProvider, ILoggerFactory loggerFactory, ResourceAssetCollection assets, string? appRootElementId)
			: base(serviceProvider, loggerFactory)
		{
			_assets = assets;
			_appRootElementId = appRootElementId;
		}

		/// <summary>
		/// Supplies the fingerprint-aware asset collection so that <c>@Assets["logical"]</c> resolves to
		/// the fingerprinted URL during the static host render. The base <c>Renderer.Assets</c> property is
		/// <c>protected internal virtual</c>, which makes this override the supported extension point
		/// (declared as <c>protected</c> here because the override is in a different assembly).
		/// </summary>
		protected override ResourceAssetCollection Assets => _assets;

		protected override void WriteComponentHtml(int componentId, TextWriter output)
		{
			if (_requiresMountValidation)
			{
				_requiresMountValidation = false;
				var frames = GetCurrentRenderTreeFrames(componentId);
				ValidateMountPlacement(frames.Array.AsSpan(0, frames.Count), parentElement: null);
			}

			base.WriteComponentHtml(componentId, output);
		}

		protected override void RenderChildComponent(TextWriter output, ref RenderTreeFrame componentFrame)
		{
			if (componentFrame.Component is not HybridMountPlaceholder mount)
			{
				base.RenderChildComponent(output, ref componentFrame);
				return;
			}

			var selector = HeadOutletSelector;
			if (!mount.IsHeadOutlet)
			{
				var index = _mountElementCount++;
				var token = $"{_mountPrefix ??= Guid.NewGuid().ToString("N")}-{index}";
				selector = $"[{MountAttribute}=\"{token}\"]";
				output.Write($"<div {MountAttribute}=\"{token}\"");
				if (index == 0 && _appRootElementId is { } id)
				{
					output.Write(" id=\"");
					HtmlEncoder.Default.Encode(output, id);
					output.Write('"');
				}

				output.Write("></div>");
			}

			_registrations.Add(new HybridRootComponentRegistration(selector, mount.ComponentType, mount.Parameters));
		}

		private void ValidateMountPlacement(ReadOnlySpan<RenderTreeFrame> frames, string? parentElement)
		{
			for (var i = 0; i < frames.Length;)
			{
				ref readonly var frame = ref frames[i];
				switch (frame.FrameType)
				{
					case RenderTreeFrameType.Element:
						ValidateMountPlacement(frames.Slice(i + 1, frame.ElementSubtreeLength - 1), frame.ElementName);
						i += frame.ElementSubtreeLength;
						break;
					case RenderTreeFrameType.Region:
						ValidateMountPlacement(frames.Slice(i + 1, frame.RegionSubtreeLength - 1), parentElement);
						i += frame.RegionSubtreeLength;
						break;
					case RenderTreeFrameType.Component:
						if (frame.Component is HybridMountPlaceholder mount)
						{
							mount.ValidatePlacement(parentElement);
						}
						else
						{
							var componentFrames = GetCurrentRenderTreeFrames(frame.ComponentId);
							ValidateMountPlacement(componentFrames.Array.AsSpan(0, componentFrames.Count), parentElement);
						}

						i += frame.ComponentSubtreeLength;
						break;
					default:
						i++;
						break;
				}
			}
		}

		/// <summary>
		/// Asynchronously renders <paramref name="appComponentType"/> to a full HTML document and returns
		/// the markup together with the interactive components that must be attached to the live document.
		/// The render runs on the renderer's own dispatcher (a dedicated, thread-pool-serialized context -
		/// deliberately NOT the MAUI UI thread, since driving this static render on the UI thread deadlocks)
		/// and is awaited rather than blocked. The caller marshals the post-render work back to the MAUI
		/// dispatcher.
		/// </summary>
		/// <param name="services">The application service provider.</param>
		/// <param name="appComponentType">The host component type to render (the <c>App.razor</c> equivalent).</param>
		/// <param name="assets">The fingerprint-aware asset collection, or <c>null</c> to disable <c>@Assets</c> fingerprinting.</param>
		/// <param name="appRootElementId">The optional HTML id of the first non-head mount.</param>
		/// <returns>The rendered document markup and the collected interactive attach registrations.</returns>
		public static Task<HybridHostPageResult> RenderAsync(
			IServiceProvider services,
			[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)] Type appComponentType,
			ResourceAssetCollection? assets = null,
			string? appRootElementId = null)
		{
			ArgumentNullException.ThrowIfNull(services);
			ArgumentNullException.ThrowIfNull(appComponentType);

			var loggerFactory = services.GetService<ILoggerFactory>() ?? NullLoggerFactory.Instance;
			var resolvedAssets = assets ?? ResourceAssetCollection.Empty;

			var renderer = new HybridHostPageRenderer(services, loggerFactory, resolvedAssets, appRootElementId);
			return renderer.Dispatcher.InvokeAsync(async () =>
			{
				try
				{
					var rootComponent = renderer.BeginRenderingComponent(appComponentType, ParameterView.Empty);

					// Wait for the component tree to finish rendering - including any asynchronous
					// initialization (for example OnInitializedAsync) - before serializing, otherwise
					// async host content (and its render-mode registrations) could be omitted from the
					// document. This mirrors how the framework's own static HTML rendering awaits quiescence.
					// No ConfigureAwait(false): this runs inside Dispatcher.InvokeAsync, so the continuation
					// must resume on the renderer's dispatcher - ToHtmlString()/Dispose() require its thread
					// affinity.
					await rootComponent.QuiescenceTask;

					var html = rootComponent.ToHtmlString();
					return new HybridHostPageResult(html, renderer._registrations.ToArray());
				}
				finally
				{
					// Dispose on the renderer's dispatcher (required by Renderer) to release the
					// component tree and avoid leaking the renderer per host render.
					renderer.Dispose();
				}
			});
		}

		/// <inheritdoc />
		protected override IComponent ResolveComponentForRenderMode(
			[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)] Type componentType,
			int? parentComponentId,
			IComponentActivator componentActivator,
			IComponentRenderMode renderMode)
		{
			// Blazor Hybrid is always interactive in-process, so the render mode value is documentary:
			// every render mode - built-in, user-defined, or one added by a future framework release - is
			// intercepted identically and converted into a mount element plus a selector attach. This
			// mirrors WebViewRenderer (which no-ops all render modes for the same reason) and, crucially,
			// avoids the base StaticHtmlRenderer throwing an opaque NotSupportedException for a render mode
			// this method does not recognize.
			var isHeadOutlet = typeof(HeadOutlet).IsAssignableFrom(componentType);
			_requiresMountValidation |= !isHeadOutlet;
			return new HybridMountPlaceholder(componentType, isHeadOutlet);
		}

		/// <summary>
		/// Captures an interactive boundary until the final document is serialized.
		/// </summary>
		private sealed class HybridMountPlaceholder : IComponent
		{
			public HybridMountPlaceholder(
				[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)] Type componentType,
				bool isHeadOutlet)
			{
				ComponentType = componentType;
				IsHeadOutlet = isHeadOutlet;
			}

			[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)]
			public Type ComponentType { get; }
			public bool IsHeadOutlet { get; }
			public IDictionary<string, object?>? Parameters { get; private set; }

			public void Attach(RenderHandle renderHandle) { }

			public void ValidatePlacement(string? parentElement)
			{
				if (IsHeadOutlet)
				{
					return;
				}

				// These table elements cannot contain a div; HTML parsing would not leave it in place.
				var tag = parentElement.AsSpan();
				if (tag.Equals("table", StringComparison.OrdinalIgnoreCase) ||
					tag.Equals("thead", StringComparison.OrdinalIgnoreCase) ||
					tag.Equals("tbody", StringComparison.OrdinalIgnoreCase) ||
					tag.Equals("tfoot", StringComparison.OrdinalIgnoreCase) ||
					tag.Equals("tr", StringComparison.OrdinalIgnoreCase) ||
					tag.Equals("colgroup", StringComparison.OrdinalIgnoreCase))
				{
					throw new NotSupportedException(
						$"The interactive component '{ComponentType.FullName}' declared in the {nameof(BlazorWebView.AppType)} host document cannot be mounted inside <{parentElement}>. Move the interactive boundary into a table cell or around the table.");
				}
			}

			public Task SetParametersAsync(ParameterView parameters)
			{
				// ParameterView borrows the render tree buffer. Snapshot only direct parameter values.
				Dictionary<string, object?>? snapshot = null;
				foreach (var parameter in parameters)
				{
					if (parameter.Cascading)
						continue;

					var value = parameter.Value;
					if (value is Delegate or IComponent or EventCallback ||
						(value?.GetType() is { IsGenericType: true } type && type.GetGenericTypeDefinition() == typeof(EventCallback<>)))
					{
						throw new NotSupportedException(
							$"Parameter '{parameter.Name}' on the interactive component '{ComponentType.FullName}' cannot cross the {nameof(BlazorWebView.AppType)} boundary. Pass data instead of callbacks, render fragments, or component instances.");
					}

					(snapshot ??= new(StringComparer.Ordinal))[parameter.Name] = value;
				}

				Parameters = snapshot;
				return Task.CompletedTask;
			}
		}
	}

	/// <summary>
	/// The result of rendering a host component: the document markup plus the interactive components
	/// to attach to the live document.
	/// </summary>
	internal readonly struct HybridHostPageResult
	{
		public HybridHostPageResult(string html, IReadOnlyList<HybridRootComponentRegistration> registrations)
		{
			Html = html;
			Registrations = registrations;
		}

		/// <summary>Gets the rendered full-document HTML markup.</summary>
		public string Html { get; }

		/// <summary>Gets the interactive components to attach after the document loads.</summary>
		public IReadOnlyList<HybridRootComponentRegistration> Registrations { get; }
	}

	/// <summary>
	/// Describes an interactive component to attach to the live document at a given CSS selector.
	/// </summary>
	internal readonly struct HybridRootComponentRegistration
	{
		public HybridRootComponentRegistration(
			string selector,
			[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)] Type componentType,
			IDictionary<string, object?>? parameters)
		{
			Selector = selector;
			ComponentType = componentType;
			Parameters = parameters;
		}

		/// <summary>Gets the CSS selector the component attaches to (for example <c>#app</c>).</summary>
		public string Selector { get; }

		/// <summary>Gets the interactive component type.</summary>
		[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)]
		public Type ComponentType { get; }

		public IDictionary<string, object?>? Parameters { get; }
	}
}
#pragma warning restore BL0006
