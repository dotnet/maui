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
	/// Statically renders an <c>App.razor</c>-style host component to a full HTML document. Blazor Hybrid has no
	/// server, so each interactive <c>@rendermode</c> boundary becomes a mount element plus a root component
	/// registration (<c>HeadOutlet</c> attaches at <c>head::after</c>). Every render mode is treated the same,
	/// because Blazor Hybrid is always interactive in-process.
	/// </summary>
	internal sealed class HybridHostPageRenderer : StaticHtmlRenderer
	{
		internal const string HeadOutletSelector = "head::after";
		internal const string MountAttribute = "data-maui-blazor-root";

		private readonly List<HybridRootComponentRegistration> _registrations = new();
		private readonly ResourceAssetCollection _assets;
		private readonly string? _appRootElementId;
		private string? _mountPrefix;
		private int _mountElementCount;

		private HybridHostPageRenderer(IServiceProvider serviceProvider, ILoggerFactory loggerFactory, ResourceAssetCollection assets, string? appRootElementId)
			: base(serviceProvider, loggerFactory)
		{
			_assets = assets;
			_appRootElementId = appRootElementId;
		}

		// Resolves @Assets["logical"] to fingerprinted URLs during the static render.
		protected override ResourceAssetCollection Assets => _assets;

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

		/// <summary>
		/// Renders <paramref name="appComponentType"/> on the renderer's own dispatcher. Never drive this on the
		/// MAUI UI thread: the static render deadlocks there.
		/// </summary>
		public static Task<(string Html, HybridRootComponentRegistration[] Roots)> RenderAsync(
			IServiceProvider services,
			[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)] Type appComponentType,
			ResourceAssetCollection? assets = null,
			string? appRootElementId = null)
		{
			var loggerFactory = services.GetService<ILoggerFactory>() ?? NullLoggerFactory.Instance;
			var renderer = new HybridHostPageRenderer(services, loggerFactory, assets ?? ResourceAssetCollection.Empty, appRootElementId);
			return renderer.Dispatcher.InvokeAsync(async () =>
			{
				try
				{
					var rootComponent = renderer.BeginRenderingComponent(appComponentType, ParameterView.Empty);

					// Include async initialization. Resume on the renderer's dispatcher, which ToHtmlString and Dispose require.
					await rootComponent.QuiescenceTask;

					return (rootComponent.ToHtmlString(), renderer._registrations.ToArray());
				}
				finally
				{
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
			// Like WebViewRenderer, every render mode is accepted; the base renderer would throw for unknown ones.
			return new HybridMountPlaceholder(componentType, typeof(HeadOutlet).IsAssignableFrom(componentType));
		}

		// Captures an interactive boundary until the final document is serialized.
		private sealed class HybridMountPlaceholder(
			[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)] Type componentType,
			bool isHeadOutlet) : IComponent
		{
			[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)]
			public Type ComponentType { get; } = componentType;
			public bool IsHeadOutlet { get; } = isHeadOutlet;
			public IDictionary<string, object?>? Parameters { get; private set; }

			public void Attach(RenderHandle renderHandle) { }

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

	/// <summary>An interactive component to attach to the live document at a CSS selector.</summary>
	internal readonly record struct HybridRootComponentRegistration(
		string Selector,
		[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)][property: DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)] Type ComponentType,
		IDictionary<string, object?>? Parameters);
}
#pragma warning restore BL0006
