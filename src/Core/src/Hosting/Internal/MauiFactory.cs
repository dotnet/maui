#nullable enable
using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
using Microsoft.Extensions.DependencyInjection;

namespace Microsoft.Maui.Hosting.Internal
{
	class MauiFactory : IMauiFactory
	{
		readonly IMauiServiceCollection _collection;

		protected IMauiServiceCollection InternalCollection => _collection;

		// TODO: do this properly and support scopes
		readonly ConcurrentDictionary<ServiceDescriptor, Lazy<object?>> _singletons;

		public MauiFactory(IMauiServiceCollection collection)
		{
			_collection = collection ?? throw new ArgumentNullException(nameof(collection));
			_singletons = new ConcurrentDictionary<ServiceDescriptor, Lazy<object?>>();

			// to make things easier, just add the provider
			collection.AddSingleton<IServiceProvider>(this);
		}

		public object? GetService(Type serviceType)
			=> GetService(serviceType, this);

		protected object? GetService(Type serviceType, IServiceProvider implementationFactoryServiceProvider)
		{
			if (serviceType == null)
				throw new ArgumentNullException(nameof(serviceType));

			if (!_collection.TryGetService(serviceType, out ServiceDescriptor? descriptor) || descriptor == null)
				return null;

			if (descriptor.Lifetime == ServiceLifetime.Singleton)
				return GetSingleton(descriptor, implementationFactoryServiceProvider);

			return CreateInstance(descriptor, implementationFactoryServiceProvider);
		}

		object? GetSingleton(ServiceDescriptor descriptor, IServiceProvider implementationFactoryServiceProvider)
		{
			if (_singletons.TryGetValue(descriptor, out var singleton))
				return singleton.Value;

			return CreateSingleton(descriptor, implementationFactoryServiceProvider);
		}

		object? CreateSingleton(ServiceDescriptor descriptor, IServiceProvider implementationFactoryServiceProvider)
		{
			var candidate = new Lazy<object?>(
				() => CreateInstance(descriptor, implementationFactoryServiceProvider),
				LazyThreadSafetyMode.ExecutionAndPublication);
			var singleton = _singletons.GetOrAdd(descriptor, candidate);

			try
			{
				return singleton.Value;
			}
			catch
			{
				// A failed creation is retried later, but a waiter must not remove a replacement lazy.
				((ICollection<KeyValuePair<ServiceDescriptor, Lazy<object?>>>)_singletons)
					.Remove(new KeyValuePair<ServiceDescriptor, Lazy<object?>>(descriptor, singleton));
				throw;
			}
		}

		protected virtual object? CreateInstance(ServiceDescriptor item, IServiceProvider implementationFactoryServiceProvider)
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