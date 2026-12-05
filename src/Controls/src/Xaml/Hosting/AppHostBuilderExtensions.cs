using System;
using System.Diagnostics.CodeAnalysis;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Hosting;

namespace Microsoft.Maui.Controls.Hosting;

public static partial class AppHostBuilderExtensions
{
	/// <summary>
	/// Configures the <see cref="MauiAppBuilder"/> to use the specified <typeparamref name="TApp"/> as the main application type.
	/// </summary>
	/// <typeparam name="TApp">The type to use as the application.</typeparam>
	/// <param name="builder">The <see cref="MauiAppBuilder"/> to configure.</param>
	/// <returns>The configured <see cref="MauiAppBuilder"/>.</returns>
	public static MauiAppBuilder UseMauiApp<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TApp>(this MauiAppBuilder builder)
		where TApp : class, IApplication
	{
		builder.UseMauiPrimaryApp<TApp>();
		builder.SetupXamlDefaults();
		return builder;
	}

	/// <summary>
	/// Configures the <see cref="MauiAppBuilder"/> to use the specified <typeparamref name="TApp"/> as the main application type.
	/// </summary>
	/// <typeparam name="TApp">The type to use as the application.</typeparam>
	/// <param name="builder">The <see cref="MauiAppBuilder"/> to configure.</param>
	/// <param name="implementationFactory">A factory to create the specified <typeparamref name="TApp"/> using the services provided in a <see cref="IServiceProvider"/>.</param>
	/// <returns>The configured <see cref="MauiAppBuilder"/>.</returns>
	public static MauiAppBuilder UseMauiApp<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TApp>(this MauiAppBuilder builder, Func<IServiceProvider, TApp> implementationFactory)
		where TApp : class, IApplication
	{
		builder.UseMauiPrimaryApp<TApp>(implementationFactory);
		builder.SetupXamlDefaults();
		return builder;
	}

	/// <summary>
	/// Registers the default handlers for <see cref="IContentButton"/> and <see cref="IContentView"/>.
	/// </summary>
	/// <remarks>
	/// Existing registrations are preserved. Other built-in Controls handlers are resolved automatically.
	/// Calling this method does not enable the Controls defaults policy; that policy is configured by <c>UseMauiApp</c>.
	/// </remarks>
	/// <param name="handlersCollection">The handlers collection to register handlers with.</param>
	/// <returns>The handlers collection for chaining.</returns>
	public static IMauiHandlersCollection AddMauiControlsHandlers(this IMauiHandlersCollection handlersCollection)
	{
		handlersCollection.TryAddHandler<IContentButton, ContentButtonHandler>();
		handlersCollection.TryAddHandler<IContentView, ContentViewHandler>();
		return handlersCollection;
	}

	static MauiAppBuilder SetupXamlDefaults(this MauiAppBuilder builder)
	{
		// Run interface defaults before app callbacks, including callbacks added before UseMauiApp.
		builder.Services.Insert(0, ServiceDescriptor.Singleton(new HandlerMauiAppBuilderExtensions.HandlerRegistration(
			static handlers => handlers.AddMauiControlsHandlers())));

#if WINDOWS || ANDROID || IOS || MACCATALYST
		DependencyService.Register<Xaml.ValueConverterProvider>();
#endif
		return builder;
	}
}
