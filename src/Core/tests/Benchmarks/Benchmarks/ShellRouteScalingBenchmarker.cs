using System;
using System.Threading.Tasks;
using BenchmarkDotNet.Attributes;
using Microsoft.Maui.Controls;

namespace Microsoft.Maui.Benchmarks
{
	[MemoryDiagnoser]
	public class ShellRouteScalingBenchmarker
	{
		Shell _shell;
		Uri _shellRoute;
		Uri _globalRoute;
		readonly Uri _ambiguousRoute = new Uri("//shared", UriKind.Relative);

		[Params(10, 100, 500)]
		public int Count { get; set; }

		[GlobalSetup]
		public void Setup()
		{
			Routing.Clear();
			_shell = new Shell();
			for (int i = 0; i < Count; i++)
			{
				Routing.RegisterRoute($"shared/details{i}", typeof(ContentPage));
				_shell.Items.Add(new ShellItem
				{
					Route = $"item{i}",
					Items =
					{
						new ShellSection
						{
							Route = "tab",
							Items = { new ShellContent { Route = "shared", Content = new ContentPage() } }
						}
					}
				});
			}

			_shellRoute = new Uri($"//item{Count - 1}/tab/shared", UriKind.Relative);
			_globalRoute = new Uri($"//item{Count - 1}/tab/shared/details{Count - 1}", UriKind.Relative);
			var shellRequest = ShellUriHandler.GetNavigationRequest(_shell, _shellRoute);
			var globalRequest = ShellUriHandler.GetNavigationRequest(_shell, _globalRoute);
			if (shellRequest.Request.Item != _shell.Items[Count - 1] ||
				globalRequest.Request.GlobalRoutes.Count != 1 ||
				globalRequest.Request.GlobalRoutes[0] != $"shared/details{Count - 1}")
			{
				throw new InvalidOperationException("Unexpected route resolution.");
			}
		}

		[GlobalCleanup]
		public void Cleanup() => Routing.Clear();

		[Benchmark]
		public Task GoToShellRoute() => _shell.GoToAsync(new ShellNavigationState(_shellRoute), false);

		[Benchmark]
		public object ResolveGlobalRoute() => ShellUriHandler.GetNavigationRequest(_shell, _globalRoute);

		[Benchmark]
		public string ResolveAmbiguousRoute()
		{
			try
			{
				ShellUriHandler.GetNavigationRequest(_shell, _ambiguousRoute);
			}
			catch (ArgumentException exception) when (exception.Message.StartsWith("Ambiguous routes matched", StringComparison.Ordinal))
			{
				return exception.Message;
			}

			throw new InvalidOperationException("Expected ambiguous Shell routes.");
		}
	}
}
