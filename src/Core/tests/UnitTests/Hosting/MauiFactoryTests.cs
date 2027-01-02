using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui.Hosting.Internal;
using Xunit;

namespace Microsoft.Maui.UnitTests.Hosting
{
	[Category(TestCategory.Core, TestCategory.Hosting)]
	public class MauiFactoryTests
	{
		[Fact]
		public async Task SingletonIsCreatedOnceUnderConcurrentResolution()
		{
			var creationCount = 0;
			using var firstCreationStarted = new ManualResetEventSlim();
			using var additionalCreationStarted = new ManualResetEventSlim();
			using var releaseCreation = new ManualResetEventSlim();
			var collection = new MauiServiceCollection();
			collection.AddSingleton<SingletonService>(_ =>
			{
				var creation = Interlocked.Increment(ref creationCount);
				if (creation == 1)
					firstCreationStarted.Set();
				else
					additionalCreationStarted.Set();

				releaseCreation.Wait();
				return new SingletonService();
			});
			var factory = new MauiFactory(collection);

			var firstResolution = StartLongRunning(() => factory.GetRequiredService<SingletonService>());
			Assert.True(firstCreationStarted.Wait(TimeSpan.FromSeconds(5)));

			using var secondResolutionStarted = new ManualResetEventSlim();
			var secondResolution = StartLongRunning(() =>
			{
				secondResolutionStarted.Set();
				return factory.GetRequiredService<SingletonService>();
			});
			Assert.True(secondResolutionStarted.Wait(TimeSpan.FromSeconds(5)));

			try
			{
				var createdTwice = additionalCreationStarted.Wait(TimeSpan.FromSeconds(1));
				releaseCreation.Set();

				var results = await Task.WhenAll(firstResolution, secondResolution);
				Assert.False(createdTwice, "A singleton implementation factory ran more than once under contention.");
				Assert.Equal(1, creationCount);
				Assert.Same(results[0], results[1]);
			}
			finally
			{
				releaseCreation.Set();
			}
		}

		[Fact]
		public void SingletonFactoryExceptionIsNotCached()
		{
			var creationCount = 0;
			var collection = new MauiServiceCollection();
			collection.AddSingleton<SingletonService>(_ =>
			{
				if (Interlocked.Increment(ref creationCount) == 1)
					throw new FactoryException();

				return new SingletonService();
			});
			var factory = new MauiFactory(collection);

			Assert.Throws<FactoryException>(() => factory.GetRequiredService<SingletonService>());
			var service = factory.GetRequiredService<SingletonService>();

			Assert.Equal(2, creationCount);
			Assert.Same(service, factory.GetRequiredService<SingletonService>());
			Assert.Equal(2, creationCount);
		}

		[Fact]
		public async Task ConcurrentSingletonFactoryExceptionIsSharedButRetried()
		{
			var creationCount = 0;
			using var firstCreationStarted = new ManualResetEventSlim();
			using var additionalCreationStarted = new ManualResetEventSlim();
			using var releaseCreation = new ManualResetEventSlim();
			var collection = new MauiServiceCollection();
			collection.AddSingleton<SingletonService>(_ =>
			{
				var creation = Interlocked.Increment(ref creationCount);
				if (creation == 1)
				{
					firstCreationStarted.Set();
					releaseCreation.Wait();
					throw new FactoryException();
				}

				additionalCreationStarted.Set();
				return new SingletonService();
			});
			var factory = new MauiFactory(collection);

			var firstResolution = StartLongRunning(() => factory.GetRequiredService<SingletonService>());
			Assert.True(firstCreationStarted.Wait(TimeSpan.FromSeconds(5)));

			using var secondResolutionStarted = new ManualResetEventSlim();
			var secondResolution = StartLongRunning(() =>
			{
				secondResolutionStarted.Set();
				return factory.GetRequiredService<SingletonService>();
			});
			Assert.True(secondResolutionStarted.Wait(TimeSpan.FromSeconds(5)));

			try
			{
				var createdTwice = additionalCreationStarted.Wait(TimeSpan.FromSeconds(1));
				releaseCreation.Set();

				var firstException = await Assert.ThrowsAsync<FactoryException>(() => firstResolution);
				var secondException = await Assert.ThrowsAsync<FactoryException>(() => secondResolution);
				Assert.False(createdTwice, "Concurrent waiters retried a singleton after one attempt failed.");
				Assert.Equal(1, creationCount);
				Assert.Same(firstException, secondException);

				var service = factory.GetRequiredService<SingletonService>();
				Assert.Equal(2, creationCount);
				Assert.Same(service, factory.GetRequiredService<SingletonService>());
			}
			finally
			{
				releaseCreation.Set();
			}
		}

		[Fact]
		public void SingletonFactoryNullResultIsCached()
		{
			var creationCount = 0;
			var collection = new MauiServiceCollection();
			collection.AddSingleton<SingletonService>(_ =>
			{
				Interlocked.Increment(ref creationCount);
				return null!;
			});
			var factory = new MauiFactory(collection);

			Assert.Null(factory.GetService<SingletonService>());
			Assert.Null(factory.GetService<SingletonService>());
			Assert.Equal(1, creationCount);
		}

		[Fact]
		public void TransientServiceIsCreatedForEveryResolution()
		{
			var creationCount = 0;
			var collection = new MauiServiceCollection();
			collection.AddTransient<SingletonService>(_ =>
			{
				Interlocked.Increment(ref creationCount);
				return new SingletonService();
			});
			var factory = new MauiFactory(collection);

			var first = factory.GetRequiredService<SingletonService>();
			var second = factory.GetRequiredService<SingletonService>();

			Assert.NotSame(first, second);
			Assert.Equal(2, creationCount);
		}

		[Fact]
		public void LastSingletonRegistrationReplacesPreviouslyResolvedDescriptor()
		{
			var collection = new MauiServiceCollection();
			collection.AddSingleton<SingletonService>();
			var factory = new MauiFactory(collection);
			var first = factory.GetRequiredService<SingletonService>();

			collection.AddSingleton<SingletonService>();
			var second = factory.GetRequiredService<SingletonService>();

			Assert.NotSame(first, second);
			Assert.Same(second, factory.GetRequiredService<SingletonService>());
		}

		static Task<T> StartLongRunning<T>(Func<T> action) =>
			Task.Factory.StartNew(action, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);

		sealed class SingletonService
		{
		}

		sealed class FactoryException : Exception
		{
		}
	}
}
