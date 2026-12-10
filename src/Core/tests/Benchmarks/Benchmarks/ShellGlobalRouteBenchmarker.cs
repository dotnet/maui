using System;
using BenchmarkDotNet.Attributes;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Dispatching;

namespace Microsoft.Maui.Handlers.Benchmarks
{
	/// <summary>
	/// Resolves a fixed URI against one Shell tree while only the number of unrelated registrations grows.
	/// This measures routing, not page construction or a completed GoToAsync navigation;
	/// the *AfterNavigation variants add the route-key invalidation each navigation performs.
	/// </summary>
	[MemoryDiagnoser]
	public class ShellGlobalRouteBenchmarker
	{
		const string Prefix = "shell-allocation-benchmark-";
		readonly Uri _literal = new(Prefix + "target", UriKind.Relative);
		readonly Uri _template = new("//item/section/content/" + Prefix + "product/42", UriKind.Relative);
		Shell _shell;

		[Params(100, 1000, 10000)]
		public int RouteCount { get; set; }

		[GlobalSetup]
		public void Setup()
		{
			DispatcherProvider.SetCurrent(new BindablePropertyLegacyBenchmarker.InlineDispatcherProvider());
			for (int i = 0; i < RouteCount; i++)
				Routing.RegisterRoute(Prefix + i, typeof(ContentPage));
			Routing.RegisterRoute(Prefix + "target", typeof(ContentPage));
			Routing.RegisterRoute(Prefix + "product/{id:int}", typeof(ContentPage));
			_shell = new Shell
			{
				Route = "app",
				Items =
				{
					new FlyoutItem
					{
						Route = "item",
						Items =
						{
							new ShellSection
							{
								Route = "section",
								Items = { new ShellContent { Route = "content", Content = new ContentPage() } }
							}
						}
					}
				}
			};
		}

		[GlobalCleanup]
		public void Cleanup()
		{
			for (int i = 0; i < RouteCount; i++)
				Routing.UnRegisterRoute(Prefix + i);
			Routing.UnRegisterRoute(Prefix + "target");
			Routing.UnRegisterRoute(Prefix + "product/{id:int}");
			DispatcherProvider.SetCurrent(null);
		}

		[Benchmark]
		public object LiteralRoute() => ShellUriHandler.GetNavigationRequest(_shell, _literal);

		[Benchmark]
		public object TemplateRoute() => ShellUriHandler.GetNavigationRequest(_shell, _template);

		// Every completed navigation clears the implicit page routes, which invalidates the cached
		// route keys; these variants include that per-GoToAsync cost.
		[Benchmark]
		public object LiteralRouteAfterNavigation()
		{
			Routing.ClearImplicitPageRoutes();
			return ShellUriHandler.GetNavigationRequest(_shell, _literal);
		}

		[Benchmark]
		public object TemplateRouteAfterNavigation()
		{
			Routing.ClearImplicitPageRoutes();
			return ShellUriHandler.GetNavigationRequest(_shell, _template);
		}
	}
}
