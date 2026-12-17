#nullable enable
using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using Microsoft.Extensions.DependencyInjection;

namespace Microsoft.Maui.Hosting.Internal
{
	class MauiFactory : IMauiFactory
	{
		readonly IMauiServiceCollection _collection;

		protected IMauiServiceCollection InternalCollection => _collection;

		// TODO: do this properly and support scopes
		readonly ConcurrentDictionary<ServiceDescriptor, object?> _singletons;

		public MauiFactory(IMauiServiceCollection collection)
		{
			_collection = collection ?? throw new ArgumentNullException(nameof(collection));
			_singletons = new ConcurrentDictionary<ServiceDescriptor, object?>();

			// to make things easier, just add the provider
			collection.AddSingleton<IServiceProvider>(this);
		}

		public object? GetService(Type serviceType)
			=> GetService(serviceType, this);

#if IOS || MACCATALYST
		protected object? GetCachedSingleton(Type serviceType) =>
			_collection.TryGetService(serviceType, out var descriptor) && descriptor is not null
				&& descriptor.Lifetime == ServiceLifetime.Singleton
				&& _singletons.TryGetValue(descriptor, out var value) ? value : null;
#endif

		protected object? GetService(Type serviceType, IServiceProvider implementationFactoryServiceProvider)
		{
			if (serviceType == null)
				throw new ArgumentNullException(nameof(serviceType));

			if (!_collection.TryGetService(serviceType, out ServiceDescriptor? descriptor) || descriptor == null)
				return null;

			if (descriptor.Lifetime == ServiceLifetime.Singleton)
			{
				if (_singletons.TryGetValue(descriptor, out var singletonInstance))
					return singletonInstance;
			}

			var typeInstance = CreateInstance(descriptor, implementationFactoryServiceProvider);
			if (descriptor.Lifetime == ServiceLifetime.Singleton)
			{
				_singletons[descriptor] = typeInstance;
			}
			return typeInstance;
		}

		static object? CreateInstance(ServiceDescriptor item, IServiceProvider implementationFactoryServiceProvider)
		{
			if (item.ImplementationType != null)
			{
				return Activator.CreateInstance(item.ImplementationType);
			}

			if (item.ImplementationInstance != null)
				return item.ImplementationInstance;

			if (item.ImplementationFactory != null)
				return item.ImplementationFactory(implementationFactoryServiceProvider);

			throw new InvalidOperationException($"You need to provide an {nameof(item.ImplementationType)}, an {nameof(item.ImplementationFactory)} or an {nameof(item.ImplementationInstance)}.");
		}
	}
}