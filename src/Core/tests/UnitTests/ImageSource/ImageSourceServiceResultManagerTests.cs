using System;
using System.Collections;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Maui.Platform;
using NSubstitute;
using Xunit;

namespace Microsoft.Maui.UnitTests.ImageSource
{
	[Category(TestCategory.Core, TestCategory.ImageSource)]
	public class ImageSourceServiceResultManagerTests
	{
		[Fact]
		public void CompletingSupersededLoadDoesNotCompleteCurrentLoad()
		{
			var manager = new ImageSourceServiceResultManager();
			var supersededToken = manager.BeginLoad();
			var currentToken = manager.BeginLoad();

			manager.CompleteLoad(null, supersededToken);

			Assert.True(supersededToken.IsCancellationRequested);
			Assert.True(manager.IsLoading);
			Assert.False(currentToken.IsCancellationRequested);
			Assert.Equal(currentToken, manager.Token);

			var latestToken = manager.BeginLoad();

			Assert.True(currentToken.IsCancellationRequested);
			Assert.False(latestToken.IsCancellationRequested);

			manager.CompleteLoad(null, latestToken);
			Assert.False(manager.IsLoading);
		}

		[Fact]
		public void CancellationSourcesDisposeWithTheirOwnedLoad()
		{
			var manager = new ImageSourceServiceResultManager();
			var supersededToken = manager.BeginLoad();
			var supersededCancellation = GetCancellationSource(manager, supersededToken);
			var currentToken = manager.BeginLoad();
			var currentCancellation = GetCancellationSource(manager, currentToken);

			using var supersededRegistration = supersededToken.Register(static () => { });
			Assert.True(supersededToken.IsCancellationRequested);
			Assert.NotEqual(default, supersededCancellation.Token);

			manager.CompleteLoad(null, supersededToken);

			Assert.Throws<ObjectDisposedException>(() => supersededCancellation.Token);
			Assert.NotEqual(default, currentCancellation.Token);
			using var currentRegistration = currentToken.Register(static () => { });

			manager.CompleteLoad(null, currentToken);
			Assert.False(manager.IsLoading);
			Assert.Throws<ObjectDisposedException>(() => currentCancellation.Token);
		}

		[Fact]
		public void SupersededResultIsDisposedWithoutReplacingCurrentResult()
		{
			var manager = new ImageSourceServiceResultManager();
			var supersededToken = manager.BeginLoad();
			var currentToken = manager.BeginLoad();
			var supersededResult = new TrackingDisposable();
			var currentResult = new TrackingDisposable();

			manager.CompleteLoad(supersededResult, supersededToken);

			Assert.True(supersededResult.IsDisposed);
			Assert.False(currentResult.IsDisposed);
			Assert.True(manager.IsLoading);

			manager.CompleteLoad(currentResult, currentToken);
			Assert.False(currentResult.IsDisposed);

			manager.Reset();

			Assert.True(currentResult.IsDisposed);
			Assert.False(manager.IsLoading);
		}

		[Fact]
		public async Task LoaderCompletesWhenSourceIsNull()
		{
			var handler = Substitute.For<IElementHandler>();
			handler.PlatformView.Returns(new object());
			var setter = Substitute.For<IImageSourcePartSetter>();
			setter.Handler.Returns(handler);
			setter.ImageSourcePart.Returns((IImageSourcePart)null);
			var loader = new ImageSourcePartLoader(setter);

			await loader.UpdateImageSourceAsync();

			Assert.False(loader.SourceManager.IsLoading);
			setter.Received().SetImageSource(null);
		}

		[Fact]
		public async Task LoaderCompletesWhenClearingSourceThrows()
		{
			var handler = Substitute.For<IElementHandler>();
			handler.PlatformView.Returns(new object());
			var setter = Substitute.For<IImageSourcePartSetter>();
			setter.Handler.Returns(handler);
			setter.ImageSourcePart.Returns((IImageSourcePart)null);
			setter.When(x => x.SetImageSource(null))
				.Do(_ => throw new InvalidOperationException("clear failed"));
			var loader = new ImageSourcePartLoader(setter);

			await Assert.ThrowsAsync<InvalidOperationException>(
				() => loader.UpdateImageSourceAsync());

			Assert.False(loader.SourceManager.IsLoading);
		}

		[Fact]
		public async Task LoaderCompletesWhenReadingSourceThrows()
		{
			var handler = Substitute.For<IElementHandler>();
			handler.PlatformView.Returns(new object());
			var setter = Substitute.For<IImageSourcePartSetter>();
			setter.Handler.Returns(handler);
			setter.ImageSourcePart.Returns(
				_ => throw new InvalidOperationException("source failed"));
			var loader = new ImageSourcePartLoader(setter);

			await Assert.ThrowsAsync<InvalidOperationException>(
				() => loader.UpdateImageSourceAsync());

			Assert.False(loader.SourceManager.IsLoading);
		}

		[Fact]
		public void ReentrantCompletionDuringCancellationCannotClearCurrentLoad()
		{
			var manager = new ImageSourceServiceResultManager();
			var supersededToken = manager.BeginLoad();
			var supersededCancellation = GetCancellationSource(manager, supersededToken);
			var supersededResult = new TrackingDisposable();
			using var registration = supersededToken.Register(
				() => manager.CompleteLoad(supersededResult, supersededToken));

			var currentToken = manager.BeginLoad();

			Assert.True(supersededResult.IsDisposed);
			Assert.Throws<ObjectDisposedException>(() => supersededCancellation.Token);
			Assert.True(manager.IsLoading);
			Assert.False(currentToken.IsCancellationRequested);

			manager.CompleteLoad(null, currentToken);
		}

		[Fact]
		public void ResultDisposalCannotReplaceReentrantLoad()
		{
			var manager = new ImageSourceServiceResultManager();
			var reentrantToken = default(CancellationToken);
			var firstToken = manager.BeginLoad();
			var result = new TrackingDisposable(() => reentrantToken = manager.BeginLoad());
			manager.CompleteLoad(result, firstToken);

			manager.Reset();

			Assert.True(result.IsDisposed);
			Assert.NotEqual(default, reentrantToken);
			Assert.True(manager.IsLoading);
			Assert.Equal(reentrantToken, manager.Token);
			Assert.False(reentrantToken.IsCancellationRequested);

			manager.CompleteLoad(null, reentrantToken);
		}

		[Fact]
		public void ResultDisposalCanCompleteTheNewLoad()
		{
			var manager = new ImageSourceServiceResultManager();
			var firstToken = manager.BeginLoad();
			var result = new TrackingDisposable(
				() => manager.CompleteLoad(null, manager.Token));

			manager.CompleteLoad(result, firstToken);

			manager.Reset();

			Assert.True(result.IsDisposed);
			Assert.False(manager.IsLoading);
		}

		[Fact]
		public void BeginLoadCompletesPublishedLoadWhenResultDisposalThrows()
		{
			var manager = new ImageSourceServiceResultManager();
			var firstToken = manager.BeginLoad();
			var result = new TrackingDisposable(() =>
				throw new InvalidOperationException("dispose failed"));
			manager.CompleteLoad(result, firstToken);

			Assert.Throws<InvalidOperationException>(() => manager.BeginLoad());

			Assert.False(manager.IsLoading);
			Assert.Empty(GetLoads(manager));

			var nextToken = manager.BeginLoad();
			manager.CompleteLoad(null, nextToken);
		}

		[Fact]
		public void BeginLoadDisposalFailureDoesNotClearReentrantLoad()
		{
			var manager = new ImageSourceServiceResultManager();
			var reentrantToken = default(CancellationToken);
			var firstToken = manager.BeginLoad();
			var result = new TrackingDisposable(() =>
			{
				reentrantToken = manager.BeginLoad();
				throw new InvalidOperationException("dispose failed");
			});
			manager.CompleteLoad(result, firstToken);

			Assert.Throws<InvalidOperationException>(() => manager.BeginLoad());

			Assert.NotEqual(default, reentrantToken);
			Assert.True(manager.IsLoading);
			Assert.Equal(reentrantToken, manager.Token);
			Assert.False(reentrantToken.IsCancellationRequested);
			Assert.Single(GetLoads(manager));

			manager.CompleteLoad(null, reentrantToken);
			Assert.Empty(GetLoads(manager));
		}

		static CancellationTokenSource GetCancellationSource(
			ImageSourceServiceResultManager manager,
			CancellationToken token)
		{
			var loads = GetLoads(manager);
			var load = loads[token];

			return (CancellationTokenSource)load
				.GetType()
				.GetField("_cancellation", BindingFlags.Instance | BindingFlags.NonPublic)
				.GetValue(load);
		}

		static IDictionary GetLoads(ImageSourceServiceResultManager manager) =>
			(IDictionary)typeof(ImageSourceServiceResultManager)
				.GetField("_loads", BindingFlags.Instance | BindingFlags.NonPublic)
				.GetValue(manager);

		sealed class TrackingDisposable : IDisposable
		{
			readonly Action _onDispose;

			public TrackingDisposable(Action onDispose = null)
			{
				_onDispose = onDispose;
			}

			public bool IsDisposed { get; private set; }

			public void Dispose()
			{
				if (IsDisposed)
					return;

				IsDisposed = true;
				_onDispose?.Invoke();
			}
		}
	}
}
