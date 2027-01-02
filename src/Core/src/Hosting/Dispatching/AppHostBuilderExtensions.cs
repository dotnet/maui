using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Maui.Dispatching;

namespace Microsoft.Maui.Hosting
{
	public static partial class AppHostBuilderExtensions
	{
		public static MauiAppBuilder ConfigureDispatching(this MauiAppBuilder builder)
		{
			// register the DispatcherProvider as a singleton for the entire app
			builder.Services.TryAddSingleton<IDispatcherProvider>(svc =>
				// the DispatcherProvider might have already been initialized, so ensure that we are grabbing the
				// Current and putting it in the DI container.
				DispatcherProvider.Current);

			// register a fallback dispatcher when the service provider does not support keyed services
			builder.Services.TryAddSingleton<ApplicationDispatcher>((svc) => new ApplicationDispatcher(GetDispatcher(svc, false)));
			// register the initializer so we can init the dispatcher in the app thread for the app
			builder.Services.TryAddEnumerable(ServiceDescriptor.Singleton<IMauiInitializeService, ApplicationDispatcherInitializer>());

			// register the Dispatcher as a scoped service as there may be different dispatchers per window
			builder.Services.TryAddScoped<IDispatcher>((svc) => GetDispatcher(svc, true));
			// register the initializer so we can init the dispatcher in the window thread for that window
			builder.Services.TryAddEnumerable(ServiceDescriptor.Scoped<IMauiInitializeScopedService, DispatcherInitializer>());

			return builder;
		}

		public static MauiAppBuilder ConfigureEnvironmentVariables(this MauiAppBuilder builder)
		{
			if (!RuntimeFeature.EnableMauiAspire)
			{
				return builder;
			}

			var settings = GetAspireConfigurationSettings(Environment.GetEnvironmentVariables());

			// Apps that are not launched by Aspire have none of these variables, so don't add
			// an empty configuration source (and rebuild the configuration) for them.
			if (settings is not null)
			{
				builder.Configuration.AddInMemoryCollection(settings);
			}

			return builder;
		}

		internal static List<KeyValuePair<string, string?>>? GetAspireConfigurationSettings(IDictionary environmentVariables)
		{
			string? devTunnelId = null;
			List<KeyValuePair<string, string?>>? settings = null;

			foreach (DictionaryEntry entry in environmentVariables)
			{
				if (entry.Key is not string variableName || !IsAspireVariable(variableName))
				{
					continue;
				}

				devTunnelId ??= environmentVariables["DEVTUNNEL_ID"] as string ?? string.Empty;
				settings ??= [];

				string value = entry.Value as string ?? string.Empty;

				// Normalize the key, matching the logic here:
				// https://github.dev/dotnet/runtime/blob/main/src/libraries/Microsoft.Extensions.Configuration.EnvironmentVariables/src/EnvironmentVariablesConfigurationProvider.cs
				variableName = variableName.Replace("__", ":", StringComparison.OrdinalIgnoreCase);

				// For defined prefixes, add the variable with the prefix removed, matching the logic
				// in EnvironmentVariablesConfigurationProvider.cs. Also add the variable with the
				// prefix intact, which matches the normal HostApplicationBuilder behavior, where
				// there's an EnvironmentVariablesConfigurationProvider added with and another one
				// without the prefix set.
				int prefixLength = GetRemovablePrefixLength(variableName);
				if (prefixLength > 0)
				{
					settings.Add(new KeyValuePair<string, string?>(variableName, value));
					variableName = variableName.Substring(prefixLength);
				}

				if (devTunnelId.Length > 0)
				{
					value = ReplaceLocalhost(value, devTunnelId);
				}
				settings.Add(new KeyValuePair<string, string?>(variableName, value));
			}

			return settings;
		}

		static bool IsAspireVariable(string variableName) =>
			variableName is "ASPNETCORE_ENVIRONMENT"
				or "ASPNETCORE_URLS"
				or "DOTNET_ENVIRONMENT"
				or "DOTNET_LAUNCH_PROFILE"
				or "DOTNET_SYSTEM_CONSOLE_ALLOW_ANSI_COLOR_REDIRECTION"
			|| variableName.StartsWith("OTEL_", StringComparison.OrdinalIgnoreCase)
			|| variableName.StartsWith("LOGGING__CONSOLE", StringComparison.OrdinalIgnoreCase)
			|| variableName.StartsWith("services__", StringComparison.OrdinalIgnoreCase);

		static int GetRemovablePrefixLength(string variableName)
		{
			if (variableName.StartsWith("ASPNETCORE_", StringComparison.OrdinalIgnoreCase))
			{
				return "ASPNETCORE_".Length;
			}

			if (variableName.StartsWith("DOTNET_", StringComparison.OrdinalIgnoreCase))
			{
				return "DOTNET_".Length;
			}

			return 0;
		}

		internal static string ReplaceLocalhost(string uri, string devTunnelId)
		{
			// source format is `http[s]://localhost:[port]`
			// tunnel format is `http[s]://exciting-tunnel-[port].devtunnels.ms`

			var tunnel = $"://{devTunnelId}-$1.devtunnels.ms$2";

			var replacement = LocalhostRegex().Replace(uri, tunnel);

			return replacement;
		}

		const string LocalhostPattern = @"://localhost\:(\d+)(.*)";

		[GeneratedRegex(LocalhostPattern, RegexOptions.IgnoreCase)]
		private static partial Regex LocalhostRegex();

		internal static IDispatcher GetRequiredApplicationDispatcher(this IServiceProvider provider)
		{
			if (provider is IKeyedServiceProvider keyed)
			{
				var dispatcher = keyed.GetKeyedService<IDispatcher>(typeof(IApplication));
				if (dispatcher is not null)
				{
					return dispatcher;
				}
			}

			return provider.GetRequiredService<ApplicationDispatcher>().Dispatcher;
		}

		internal static IDispatcher? GetOptionalApplicationDispatcher(this IServiceProvider provider)
		{
			if (provider is IKeyedServiceProvider keyed)
			{
				var dispatcher = keyed.GetKeyedService<IDispatcher>(typeof(IApplication));
				if (dispatcher is not null)
				{
					return dispatcher;
				}
			}

			return provider.GetService<ApplicationDispatcher>()?.Dispatcher;
		}

		static IDispatcher GetDispatcher(IServiceProvider services, bool fallBackToApplicationDispatcher)
		{
			var provider = services.GetRequiredService<IDispatcherProvider>();
			if (DispatcherProvider.SetCurrent(provider))
			{
				services.CreateLogger<Dispatcher>()?.LogWarning("Replaced an existing DispatcherProvider with one from the service provider.");
			}

			var result = Dispatcher.GetForCurrentThread();

			if (fallBackToApplicationDispatcher && result is null)
				result = services.GetRequiredService<ApplicationDispatcher>().Dispatcher;

			return result!;
		}

		class ApplicationDispatcherInitializer : IMauiInitializeService
		{
			public void Initialize(IServiceProvider services)
			{
				_ = services.GetOptionalApplicationDispatcher();
			}
		}

		class DispatcherInitializer : IMauiInitializeScopedService
		{
			public void Initialize(IServiceProvider services)
			{
				_ = services.GetRequiredService<IDispatcher>();
			}
		}
	}
}
