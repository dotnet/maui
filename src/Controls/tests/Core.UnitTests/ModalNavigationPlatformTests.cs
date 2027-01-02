using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Maui.Controls.Platform;
using Microsoft.Maui.Dispatching;
using Microsoft.Maui.UnitTests;
using NSubstitute;
using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests
{
	public class ModalNavigationPlatformTests : BaseTestFixture
	{
		sealed class ExceptionRecordingSynchronizationContext : SynchronizationContext
		{
			readonly TaskCompletionSource<Exception> _exception = new(TaskCreationOptions.RunContinuationsAsynchronously);

			public Task<Exception> Exception => _exception.Task;

			public override void Post(SendOrPostCallback callback, object state) =>
				ThreadPool.QueueUserWorkItem(_ =>
				{
					try
					{
						callback(state);
					}
					catch (Exception exception)
					{
						_exception.TrySetResult(exception);
					}
				});
		}

		static Window CreateWindow(Action<IServiceProvider> configureServices = null, IElementHandler windowHandler = null)
		{
			var services = Substitute.For<IServiceProvider>();
			configureServices?.Invoke(services);

			var mauiContext = Substitute.For<IMauiContext>();
			mauiContext.Services.Returns(services);

			windowHandler ??= Substitute.For<IElementHandler>();
			windowHandler.MauiContext.Returns(mauiContext);

			var window = new Window
			{
				Handler = windowHandler
			};

			var app = Substitute.For<Element, IApplication>();
			window.Parent = app;
			s_windowApplications.Add(window, app);

			return window;
		}

		static (Window Window, RecordingModalNavigationPlatform Platform, StubModalNavigationPlatformFactory Factory) CreateWindowWithPlatform(
			Func<IModalNavigationHost, IModalNavigationPlatform> create = null)
		{
			RecordingModalNavigationPlatform platform = null;
			var factory = new StubModalNavigationPlatformFactory(host =>
			{
				if (create is not null)
					return create(host);

				platform = new RecordingModalNavigationPlatform(host);
				return platform;
			});

			var window = CreateWindow(services => RegisterFactory(services, factory));

			return (window, platform, factory);
		}

		static void RegisterFactory(IServiceProvider services, IModalNavigationPlatformFactory factory) =>
			services.GetService(Arg.Is<Type>(t => t == typeof(IModalNavigationPlatformFactory))).Returns(factory);

		// Builds a fresh handler backed by its own service scope, which is what an Android activity
		// recreation does.
		static IElementHandler CreateHandler(IModalNavigationPlatformFactory factory)
		{
			var services = Substitute.For<IServiceProvider>();
			if (factory is not null)
				RegisterFactory(services, factory);

			var mauiContext = Substitute.For<IMauiContext>();
			mauiContext.Services.Returns(services);

			var handler = Substitute.For<IElementHandler>();
			handler.MauiContext.Returns(mauiContext);
			return handler;
		}

		static ContentPage AttachRootPage(Window window)
		{
			var page = new ContentPage { Handler = Substitute.For<IViewHandler>() };
			window.Page = page;
			return page;
		}

		static IModalNavigationHost Host(Window window) => window.ModalNavigationManager;

		static List<Page> MutablePlatformModalStack(Window window) =>
			Assert.IsType<List<Page>>(typeof(ModalNavigationManager)
				.GetField("_platformModalPages", BindingFlags.Instance | BindingFlags.NonPublic)
				.GetValue(window.ModalNavigationManager));

		static Dictionary<Page, bool> PendingPopAnimations(Window window) =>
			Assert.IsType<Dictionary<Page, bool>>(typeof(ModalNavigationManager)
				.GetField("_pendingPopAnimations", BindingFlags.Instance | BindingFlags.NonPublic)
				.GetValue(window.ModalNavigationManager));

		// Forces the lazy factory resolution through the same entry point the framework uses when the
		// window's page handler is attached.
		static void ForceResolvePlatform(Window window) => window.ModalNavigationManager.PageAttachedHandler();

		[Fact]
		public void ModalNavigationSeamInterfacesArePublic()
		{
			// These are the extensibility contract an external platform backend implements. If they are
			// ever re-hidden to internal the PublicAPI baseline could be updated in the same commit and
			// the behavioral tests would still compile (InternalsVisibleTo), so assert visibility here.
			Assert.True(typeof(IModalNavigationPlatform).IsPublic, "IModalNavigationPlatform must be public.");
			Assert.True(typeof(IModalNavigationPlatformFactory).IsPublic, "IModalNavigationPlatformFactory must be public.");
			Assert.True(typeof(IModalNavigationHost).IsPublic, "IModalNavigationHost must be public.");
		}

		[Fact]
		public async Task NoRegistrationUsesBuiltInPlatform()
		{
			var window = CreateWindow();
			AttachRootPage(window);

			var modal = new ContentPage();
			await window.Navigation.PushModalAsync(modal);

			Assert.Same(modal, Assert.Single(window.Navigation.ModalStack));
			Assert.Same(modal, Assert.Single(Host(window).PlatformModalStack));

			var popped = await window.Navigation.PopModalAsync();

			Assert.Same(modal, popped);
			Assert.Empty(window.Navigation.ModalStack);
			Assert.Empty(Host(window).PlatformModalStack);
		}

		[Fact]
		public async Task BuiltInPlatformMaintainsTheSameStackOrderingAsTheSeam()
		{
			// The fallback path applies the same stack bookkeeping the seam promises: the modal is on
			// PlatformModalStack for the duration of a push, and off it for the duration of a pop.
			var window = CreateWindow();
			var root = AttachRootPage(window);
			var host = Host(window);

			var first = new ContentPage();
			var second = new ContentPage();

			await window.Navigation.PushModalAsync(first);
			Assert.Equal(new[] { first }, host.PlatformModalStack);
			Assert.Same(first, host.CurrentPlatformPage);

			await window.Navigation.PushModalAsync(second);
			Assert.Equal(new[] { first, second }, host.PlatformModalStack);
			Assert.Same(second, host.CurrentPlatformPage);

			await window.Navigation.PopModalAsync();
			Assert.Equal(new[] { first }, host.PlatformModalStack);
			Assert.Same(first, host.CurrentPlatformPage);

			await window.Navigation.PopModalAsync();
			Assert.Empty(host.PlatformModalStack);
			Assert.Same(root, host.CurrentPlatformPage);
		}

		[Fact]
		public void PlatformModalStackCannotBeMutatedByABackend()
		{
			var window = CreateWindow();
			AttachRootPage(window);

			var stack = Assert.IsAssignableFrom<IList<Page>>(Host(window).PlatformModalStack);

			Assert.True(stack.IsReadOnly);
			Assert.Throws<NotSupportedException>(() => stack.Add(new ContentPage()));
		}

		[Fact]
		public async Task CustomPlatformResolvedFromDependencyInjection()
		{
			var (window, _, factory) = CreateWindowWithPlatform();
			AttachRootPage(window);

			var platform = (RecordingModalNavigationPlatform)factory.Created[0];

			var modal = new ContentPage();
			await window.Navigation.PushModalAsync(modal);

			Assert.Same(modal, Assert.Single(platform.Pushed).Page);
			Assert.Same(modal, Assert.Single(window.Navigation.ModalStack));
		}

		[Fact]
		public async Task ReentrantPopDoesNotPublishBeforeItsPush()
		{
			var (window, _, factory) = CreateWindowWithPlatform(host => new LifecycleRecordingModalNavigationPlatform(host));
			AttachRootPage(window);
			var platform = (RecordingModalNavigationPlatform)factory.Created[0];
			var modal = new ContentPage();
			var events = new List<string>();
			Task<Page> pop = null;
			window.ModalPushed += (_, _) => events.Add("pushed");
			window.ModalPopped += (_, _) => events.Add("popped");
			platform.PushBehavior = (_, _) => pop = window.Navigation.PopModalAsync();

			await window.Navigation.PushModalAsync(modal);
			await pop.WaitAsync(TimeSpan.FromSeconds(5));

			Assert.Equal(new[] { "pushed", "popped" }, events);
			Assert.Empty(window.Navigation.ModalStack);
			Assert.Null(modal.Parent);
		}

		[Fact]
		public async Task NestedPushAndPopCompleteInsideOuterPlatformPush()
		{
			var (window, _, factory) = CreateWindowWithPlatform(host => new LifecycleRecordingModalNavigationPlatform(host));
			AttachRootPage(window);
			var platform = (RecordingModalNavigationPlatform)factory.Created[0];
			var outer = new ContentPage();
			var nested = new ContentPage();
			platform.PushBehavior = (page, _) =>
			{
				if (page != outer)
					return;

				var push = window.Navigation.PushModalAsync(nested);
				Assert.True(push.Wait(TimeSpan.FromSeconds(5)));
				var pop = window.Navigation.PopModalAsync();
				Assert.True(pop.Wait(TimeSpan.FromSeconds(5)));
				Assert.Same(nested, pop.Result);
			};

			await window.Navigation.PushModalAsync(outer);

			Assert.Same(outer, Assert.Single(window.Navigation.ModalStack));
		}

		[Fact]
		public async Task DeferredPopRepushAndPopRunInOrder()
		{
			var (window, _, factory) = CreateWindowWithPlatform(host => new LifecycleRecordingModalNavigationPlatform(host));
			AttachRootPage(window);
			var platform = (RecordingModalNavigationPlatform)factory.Created[0];
			var modal = new ContentPage();
			var events = new List<string>();
			Task<Page> firstPop = null;
			Task repush = null;
			Task<Page> secondPop = null;
			bool first = true;
			window.ModalPushed += (_, _) => events.Add("push");
			window.ModalPopped += (_, _) => events.Add("pop");
			platform.PushBehavior = (_, _) =>
			{
				if (!first)
					return;
				first = false;
				firstPop = window.Navigation.PopModalAsync();
				repush = window.Navigation.PushModalAsync(modal);
				secondPop = window.Navigation.PopModalAsync();
			};

			await window.Navigation.PushModalAsync(modal);
			Assert.Same(modal, await firstPop.WaitAsync(TimeSpan.FromSeconds(5)));
			await repush.WaitAsync(TimeSpan.FromSeconds(5));
			Assert.Same(modal, await secondPop.WaitAsync(TimeSpan.FromSeconds(5)));
			Assert.Equal(new[] { "push", "pop", "push", "pop" }, events);
			Assert.Empty(window.Navigation.ModalStack);
			Assert.Empty(Host(window).PlatformModalStack);
			Assert.Null(modal.Parent);
		}

		[Fact]
		public Task LaterPushCanCompleteWhileQueuedPushIsPending() =>
			SingleThreadSimulator.Run(async () =>
			{
				var (window, _, factory) = CreateWindowWithPlatform(host => new LifecycleRecordingModalNavigationPlatform(host));
				AttachRootPage(window);
				var platform = (LifecycleRecordingModalNavigationPlatform)factory.Created[0];
				var outer = new ContentPage();
				var second = new ContentPage();
				var third = new ContentPage();
				var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
				var finish = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
				Task<Page> pop = null;
				Task secondPush = null;
				platform.PushBehavior = (page, _) =>
				{
					if (page == outer)
					{
						pop = window.Navigation.PopModalAsync();
						secondPush = window.Navigation.PushModalAsync(second);
					}
				};
				platform.PushTaskBehavior = (page, _) =>
				{
					if (page != second)
						return Task.CompletedTask;
					started.SetResult();
					return finish.Task;
				};

				await window.Navigation.PushModalAsync(outer);
				await started.Task.WaitAsync(TimeSpan.FromSeconds(5));
				var thirdPush = window.Navigation.PushModalAsync(third);
				try
				{
					await thirdPush.WaitAsync(TimeSpan.FromSeconds(3));
					Assert.False(secondPush.IsCompleted);
					Assert.Contains(platform.Pushed, operation => operation.Page == third);
				}
				finally
				{
					finish.TrySetResult();
				}

				await Task.WhenAll(pop, secondPush, thirdPush).WaitAsync(TimeSpan.FromSeconds(5));
				Assert.Equal(new[] { second, third }, window.Navigation.ModalStack);
				Assert.Equal(new[] { second, third }, Host(window).PlatformModalStack);
			});

		[Fact]
		public Task QueuedPushAllowsInlineNestedPushAndPop() =>
			SingleThreadSimulator.Run(async () =>
			{
				var (window, _, factory) = CreateWindowWithPlatform(host => new LifecycleRecordingModalNavigationPlatform(host));
				AttachRootPage(window);
				var platform = (RecordingModalNavigationPlatform)factory.Created[0];
				var outer = new ContentPage();
				var queued = new ContentPage();
				var nested = new ContentPage();
				Task<Page> pop = null;
				Task queuedPush = null;
				platform.PushBehavior = (page, _) =>
				{
					if (page == outer)
					{
						pop = window.Navigation.PopModalAsync();
						queuedPush = window.Navigation.PushModalAsync(queued);
					}
					else if (page == queued)
					{
						var nestedPush = window.Navigation.PushModalAsync(nested);
						Assert.True(nestedPush.Wait(TimeSpan.FromSeconds(5)));
						var nestedPop = window.Navigation.PopModalAsync();
						Assert.True(nestedPop.Wait(TimeSpan.FromSeconds(5)));
						Assert.Same(nested, nestedPop.Result);
					}
				};

				await window.Navigation.PushModalAsync(outer);
				await Task.WhenAll(pop, queuedPush).WaitAsync(TimeSpan.FromSeconds(7));
				Assert.Same(queued, Assert.Single(window.Navigation.ModalStack));
				Assert.Same(queued, Assert.Single(Host(window).PlatformModalStack));
			});

		[Fact]
		public Task ReplacementPushWaitsForDeferredPopInQueuedPushCallback() =>
			SingleThreadSimulator.Run(async () =>
			{
				var (window, _, factory) = CreateWindowWithPlatform(host => new LifecycleRecordingModalNavigationPlatform(host));
				AttachRootPage(window);
				var platform = (LifecycleRecordingModalNavigationPlatform)factory.Created[0];
				var outer = new ContentPage();
				var queued = new ContentPage();
				var replacement = new ContentPage();
				Task<Page> outerPop = null;
				Task queuedPush = null;
				Task<Page> queuedPop = null;
				Task replacementPush = null;
				platform.PushBehavior = (page, _) =>
				{
					if (page == outer)
					{
						outerPop = window.Navigation.PopModalAsync();
						queuedPush = window.Navigation.PushModalAsync(queued);
					}
					else if (page == queued)
					{
						queuedPop = window.Navigation.PopModalAsync();
						replacementPush = window.Navigation.PushModalAsync(replacement);
					}
				};

				await window.Navigation.PushModalAsync(outer);
				Assert.Same(outer, await outerPop.WaitAsync(TimeSpan.FromSeconds(5)));
				await queuedPush.WaitAsync(TimeSpan.FromSeconds(5));
				Assert.Same(queued, await queuedPop.WaitAsync(TimeSpan.FromSeconds(5)));
				await replacementPush.WaitAsync(TimeSpan.FromSeconds(5));
				Assert.Same(replacement, Assert.Single(window.Navigation.ModalStack));
				Assert.Same(replacement, Assert.Single(Host(window).PlatformModalStack));
				Assert.Null(queued.Parent);
			});

		[Fact]
		public Task WorkScheduledByQueuedPushCanCompleteWhilePlatformTaskIsPending() =>
			SingleThreadSimulator.Run(async () =>
			{
				var (window, _, factory) = CreateWindowWithPlatform(host => new LifecycleRecordingModalNavigationPlatform(host));
				AttachRootPage(window);
				var platform = (LifecycleRecordingModalNavigationPlatform)factory.Created[0];
				var outer = new ContentPage();
				var second = new ContentPage();
				var third = new ContentPage();
				var follower = new ContentPage();
				var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
				var finish = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
				var allowLater = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
				Task<Page> pop = null;
				Task secondPush = null;
				Task followerPush = null;
				Task later = null;
				async Task PushLater()
				{
					await allowLater.Task;
					await window.Navigation.PushModalAsync(third);
				}
				platform.PushBehavior = (page, _) =>
				{
					if (page == outer)
					{
						pop = window.Navigation.PopModalAsync();
						secondPush = window.Navigation.PushModalAsync(second);
						followerPush = window.Navigation.PushModalAsync(follower);
					}
					else if (page == second)
						later = PushLater();
				};
				platform.PushTaskBehavior = (page, _) =>
				{
					if (page != second)
						return Task.CompletedTask;
					started.SetResult();
					return finish.Task;
				};

				await window.Navigation.PushModalAsync(outer);
				await started.Task.WaitAsync(TimeSpan.FromSeconds(5));
				allowLater.SetResult();
				try
				{
					await later.WaitAsync(TimeSpan.FromSeconds(3));
					Assert.False(secondPush.IsCompleted);
					Assert.Contains(platform.Pushed, operation => operation.Page == third);
				}
				finally
				{
					finish.TrySetResult();
				}
				await Task.WhenAll(pop, secondPush, followerPush, later).WaitAsync(TimeSpan.FromSeconds(5));
				Assert.Equal(new[] { second, follower, third }, window.Navigation.ModalStack);
				Assert.Equal(new[] { second, follower, third }, Host(window).PlatformModalStack);
			});

		[Fact]
		public Task QueuedPushAllowsInlineNestedNavigationAfterPlatformAwait() =>
			SingleThreadSimulator.Run(async () =>
			{
				var (window, _, factory) = CreateWindowWithPlatform(host => new LifecycleRecordingModalNavigationPlatform(host));
				AttachRootPage(window);
				var platform = (LifecycleRecordingModalNavigationPlatform)factory.Created[0];
				var outer = new ContentPage();
				var queued = new ContentPage();
				var nested = new ContentPage();
				var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
				var finish = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
				Task<Page> pop = null;
				Task queuedPush = null;
				platform.PushBehavior = (page, _) =>
				{
					if (page == outer)
					{
						pop = window.Navigation.PopModalAsync();
						queuedPush = window.Navigation.PushModalAsync(queued);
					}
				};
				platform.PushTaskBehavior = (page, _) =>
				{
					if (page != queued)
						return Task.CompletedTask;
					started.SetResult();
					return finish.Task;
				};
				window.ModalPushed += (_, args) =>
				{
					if (args.Modal != queued)
						return;
					var nestedPush = window.Navigation.PushModalAsync(nested);
					Assert.True(nestedPush.Wait(TimeSpan.FromSeconds(5)));
					var nestedPop = window.Navigation.PopModalAsync();
					Assert.True(nestedPop.Wait(TimeSpan.FromSeconds(5)));
					Assert.Same(nested, nestedPop.Result);
				};

				await window.Navigation.PushModalAsync(outer);
				await started.Task.WaitAsync(TimeSpan.FromSeconds(5));
				finish.SetResult();
				await Task.WhenAll(pop, queuedPush).WaitAsync(TimeSpan.FromSeconds(7));
				Assert.Same(queued, Assert.Single(window.Navigation.ModalStack));
				Assert.Same(queued, Assert.Single(Host(window).PlatformModalStack));
			});

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task QueuedPushCanAwaitNestedPushBeforeItsQueuedFollower(bool yieldBeforeNestedPush) =>
			SingleThreadSimulator.Run(async () =>
			{
				var (window, _, factory) = CreateWindowWithPlatform(host => new LifecycleRecordingModalNavigationPlatform(host));
				AttachRootPage(window);
				var platform = (LifecycleRecordingModalNavigationPlatform)factory.Created[0];
				var outer = new ContentPage();
				var queued = new ContentPage();
				var nested = new ContentPage();
				var follower = new ContentPage();
				var events = new List<string>();
				Task<Page> pop = null;
				Task queuedPush = null;
				Task followerPush = null;
				window.ModalPushed += (_, args) =>
					events.Add(args.Modal == outer ? "outer" : args.Modal == queued ? "queued" : args.Modal == nested ? "nested" : "follower");
				platform.PushBehavior = (page, _) =>
				{
					if (page == outer)
					{
						pop = window.Navigation.PopModalAsync();
						queuedPush = window.Navigation.PushModalAsync(queued);
						followerPush = window.Navigation.PushModalAsync(follower);
					}
				};
				platform.PushTaskBehavior = async (page, _) =>
				{
					if (page != queued)
						return;
					if (yieldBeforeNestedPush)
						await Task.Yield();
					await window.Navigation.PushModalAsync(nested);
				};

				await window.Navigation.PushModalAsync(outer);
				await Task.WhenAll(pop, queuedPush, followerPush).WaitAsync(TimeSpan.FromSeconds(3));
				Assert.Equal(yieldBeforeNestedPush
					? new[] { "outer", "follower", "nested", "queued" }
					: new[] { "outer", "nested", "queued", "follower" }, events);
				var expectedStack = yieldBeforeNestedPush
					? new[] { queued, follower, nested }
					: new[] { queued, nested, follower };
				Assert.Equal(expectedStack, window.Navigation.ModalStack);
				Assert.Equal(expectedStack, Host(window).PlatformModalStack);
			});

		[Fact]
		public Task LegacyPlatformCompletesAsyncNestedPushWithAnotherPushPending() =>
			SingleThreadSimulator.Run(async () =>
			{
				var (window, _, factory) = CreateWindowWithPlatform();
				AttachRootPage(window);
				var platform = (RecordingModalNavigationPlatform)factory.Created[0];
				var outer = new ContentPage();
				var first = new ContentPage();
				var nested = new ContentPage();
				var follower = new ContentPage();
				var events = new List<Page>();
				Task<Page> pop = null;
				Task firstPush = null;
				Task followerPush = null;
				window.ModalPushed += (_, args) => events.Add(args.Modal);
				platform.PushBehavior = (page, _) =>
				{
					if (page == outer)
					{
						pop = window.Navigation.PopModalAsync();
						firstPush = window.Navigation.PushModalAsync(first);
						followerPush = window.Navigation.PushModalAsync(follower);
					}
				};
				platform.PushTaskBehavior = async (page, _) =>
				{
					if (page != first)
						return;
					await Task.Yield();
					await window.Navigation.PushModalAsync(nested);
				};

				await window.Navigation.PushModalAsync(outer);
				await Task.WhenAll(pop, firstPush, followerPush).WaitAsync(TimeSpan.FromSeconds(3));
				Assert.Contains(follower, events);
				Assert.Contains(nested, events);
				Assert.Contains(first, events);
				Assert.True(events.IndexOf(follower) < events.IndexOf(nested));
				Assert.True(events.IndexOf(nested) < events.IndexOf(first));
			});

		[Fact]
		public Task LegacyPlatformAllowsLaterUnawaitedPushDuringPendingPush() =>
			SingleThreadSimulator.Run(async () =>
			{
				var (window, _, factory) = CreateWindowWithPlatform();
				AttachRootPage(window);
				var platform = (RecordingModalNavigationPlatform)factory.Created[0];
				var outer = new ContentPage();
				var first = new ContentPage();
				var nested = new ContentPage();
				var follower = new ContentPage();
				var events = new List<Page>();
				var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
				var finish = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
				var allowLater = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
				Task<Page> pop = null;
				Task firstPush = null;
				Task followerPush = null;
				Task later = null;
				window.ModalPushed += (_, args) => events.Add(args.Modal);
				async Task PushLater()
				{
					await allowLater.Task;
					await window.Navigation.PushModalAsync(nested);
				}
				platform.PushBehavior = (page, _) =>
				{
					if (page == outer)
					{
						pop = window.Navigation.PopModalAsync();
						firstPush = window.Navigation.PushModalAsync(first);
						followerPush = window.Navigation.PushModalAsync(follower);
					}
					else if (page == first)
						later = PushLater();
				};
				platform.PushTaskBehavior = (page, _) =>
				{
					if (page != first)
						return Task.CompletedTask;
					started.SetResult();
					return finish.Task;
				};

				await window.Navigation.PushModalAsync(outer);
				await started.Task.WaitAsync(TimeSpan.FromSeconds(5));
				allowLater.SetResult();
				try
				{
					await later.WaitAsync(TimeSpan.FromSeconds(3));
					Assert.False(firstPush.IsCompleted);
				}
				finally
				{
					finish.TrySetResult();
				}
				await Task.WhenAll(pop, firstPush, followerPush).WaitAsync(TimeSpan.FromSeconds(5));
				Assert.Contains(follower, events);
				Assert.Contains(nested, events);
				Assert.Contains(first, events);
				Assert.True(events.IndexOf(follower) < events.IndexOf(nested));
				Assert.True(events.IndexOf(nested) < events.IndexOf(first));
			});

		[Fact]
		public async Task NestedPublishingAttemptDoesNotMaskUnpublishedOuterAttempt()
		{
			var (window, _, factory) = CreateWindowWithPlatform(host => new LifecycleRecordingModalNavigationPlatform(host));
			AttachRootPage(window);
			var platform = (RecordingModalNavigationPlatform)factory.Created[0];
			var outer = new ContentPage();
			var nested = new ContentPage();
			var events = new List<string>();
			Task<Page> outerPop = null;
			window.ModalPushed += (_, args) =>
			{
				events.Add(args.Modal == nested ? "nested push" : "outer push");
				if (args.Modal != nested)
					return;
				var nestedPop = window.Navigation.PopModalAsync();
				Assert.True(nestedPop.Wait(TimeSpan.FromSeconds(5)));
				Assert.Same(nested, nestedPop.Result);
				outerPop = window.Navigation.PopModalAsync();
				Assert.False(outerPop.IsCompleted);
			};
			window.ModalPopped += (_, args) => events.Add(args.Modal == nested ? "nested pop" : "outer pop");
			platform.PushBehavior = (page, _) =>
			{
				if (page == outer)
				{
					var nestedPush = window.Navigation.PushModalAsync(nested);
					Assert.True(nestedPush.Wait(TimeSpan.FromSeconds(5)));
				}
			};

			await window.Navigation.PushModalAsync(outer);
			Assert.Same(outer, await outerPop.WaitAsync(TimeSpan.FromSeconds(5)));
			Assert.Equal(new[] { "nested push", "nested pop", "outer push", "outer pop" }, events);
			Assert.Empty(window.Navigation.ModalStack);
			Assert.Empty(Host(window).PlatformModalStack);
		}

		[Fact]
		public async Task DeferredPopFailureDoesNotFaultPublishedPush()
		{
			var (window, _, factory) = CreateWindowWithPlatform(host => new LifecycleRecordingModalNavigationPlatform(host));
			var root = AttachRootPage(window);
			var platform = (LifecycleRecordingModalNavigationPlatform)factory.Created[0];
			var modal = new ContentPage();
			Task<Page> pop = null;
			var events = new List<string>();
			window.ModalPushed += (_, _) => events.Add("push");
			window.ModalPopped += (_, _) => events.Add("pop");
			root.NavigatedTo += (_, args) =>
			{
				if (args.NavigationType == NavigationType.Pop)
					throw new InvalidOperationException("pop navigated to");
			};
			platform.PushBehavior = (_, _) => pop = window.Navigation.PopModalAsync();

			await window.Navigation.PushModalAsync(modal);
			var error = await Assert.ThrowsAsync<InvalidOperationException>(async () => await pop.WaitAsync(TimeSpan.FromSeconds(5)));
			Assert.Equal("pop navigated to", error.Message);
			Assert.Equal(new[] { "push", "pop" }, events);
			Assert.Equal(ModalNavigationPushOutcome.Published, Assert.Single(platform.Completed).Outcome);
		}

		[Fact]
		public async Task AbortedPushSettlesTiedPopWithoutPublishing()
		{
			var (window, _, factory) = CreateWindowWithPlatform(host => new LifecycleRecordingModalNavigationPlatform(host));
			var root = AttachRootPage(window);
			var platform = (LifecycleRecordingModalNavigationPlatform)factory.Created[0];
			var modal = new ContentPage();
			Task<Page> pop = null;
			var events = new List<string>();
			var app = window.Parent;
			root.SendAppearing();
			root.Disappearing += (_, _) => events.Add("root disappearing");
			root.Appearing += (_, _) => events.Add("root appearing");
			modal.Appearing += (_, _) => events.Add("modal appearing");
			modal.Disappearing += (_, _) => events.Add("modal disappearing");
			window.ModalPushed += (_, _) => events.Add("push");
			window.ModalPopped += (_, _) => events.Add("pop");
			root.NavigatedFrom += (_, _) => throw new InvalidOperationException("push navigated from");
			platform.PushBehavior = (_, _) => pop = window.Navigation.PopModalAsync();

			await Assert.ThrowsAsync<InvalidOperationException>(() => window.Navigation.PushModalAsync(modal));
			Assert.Null(await pop.WaitAsync(TimeSpan.FromSeconds(5)));
			Assert.Equal(new[] { "root disappearing", "modal appearing", "modal disappearing", "root appearing" }, events);
			Assert.Empty(window.Navigation.ModalStack);
			Assert.Empty(Host(window).PlatformModalStack);
			Assert.Null(modal.Parent);
			Assert.Empty(platform.Popped);
			Assert.Equal(ModalNavigationPushOutcome.Aborted, Assert.Single(platform.Completed).Outcome);
			GC.KeepAlive(app);
		}

		[Fact]
		public async Task DestroyDuringPushCancelsPushAndTiedPop()
		{
			var (window, _, factory) = CreateWindowWithPlatform(host => new LifecycleRecordingModalNavigationPlatform(host));
			var root = AttachRootPage(window);
			var platform = (LifecycleRecordingModalNavigationPlatform)factory.Created[0];
			var modal = new ContentPage();
			Task<Page> pop = null;
			var events = new List<string>();
			bool nativePresented = false;
			var app = window.Parent;
			root.SendAppearing();
			root.Disappearing += (_, _) => events.Add("root disappearing");
			modal.Appearing += (_, _) => events.Add("modal appearing");
			modal.Disappearing += (_, _) => events.Add("modal disappearing");
			window.ModalPushed += (_, _) => events.Add("modal pushed");
			window.ModalPopped += (_, _) => events.Add("modal popped");
			platform.CompletedBehavior = (_, outcome) =>
			{
				events.Add(outcome.ToString());
				nativePresented = false;
			};
			platform.PushBehavior = (_, _) =>
			{
				nativePresented = true;
				pop = window.Navigation.PopModalAsync();
				((IWindow)window).Destroying();
				throw new ObjectDisposedException("window");
			};

			await Assert.ThrowsAnyAsync<OperationCanceledException>(() => window.Navigation.PushModalAsync(modal));
			await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await pop);
			Assert.Equal(ModalNavigationPushOutcome.Invalidated, Assert.Single(platform.Completed).Outcome);
			Assert.Equal(new[] { "root disappearing", "modal appearing", "modal disappearing", "Invalidated" }, events);
			Assert.False(nativePresented);
			Assert.Empty(Host(window).PlatformModalStack);
			Assert.Same(modal, Assert.Single(window.Navigation.ModalStack));
			Assert.Same(window, modal.Parent);
			GC.KeepAlive(app);
		}

		[Fact]
		public async Task FailedPlatformPushCanRetryWithANewAttempt()
		{
			var (window, _, factory) = CreateWindowWithPlatform(host => new LifecycleRecordingModalNavigationPlatform(host));
			AttachRootPage(window);
			var platform = (LifecycleRecordingModalNavigationPlatform)factory.Created[0];
			var modal = new ContentPage();
			int published = 0;
			window.ModalPushed += (_, _) => published++;
			platform.PushBehavior = (_, _) => throw new InvalidOperationException("platform push");

			await Assert.ThrowsAsync<InvalidOperationException>(() => window.Navigation.PushModalAsync(modal));
			Assert.Empty(platform.Completed);
			Assert.Same(modal, Assert.Single(platform.Attempts).Page);
			Assert.Same(modal, Assert.Single(window.Navigation.ModalStack));

			var exceptionContext = new ExceptionRecordingSynchronizationContext();
			var originalContext = SynchronizationContext.Current;
			try
			{
				SynchronizationContext.SetSynchronizationContext(exceptionContext);
				platform.Host.RequestSync();
			}
			finally
			{
				SynchronizationContext.SetSynchronizationContext(originalContext);
			}

			Assert.Equal(2, platform.Attempts.Count);
			Assert.NotSame(platform.Attempts[0], platform.Attempts[1]);
			Assert.Equal(ModalNavigationPushOutcome.Aborted, await platform.Attempts[1].Completion.WaitAsync(TimeSpan.FromSeconds(5)));
#if DEBUG
			Assert.Equal("platform push", (await exceptionContext.Exception.WaitAsync(TimeSpan.FromSeconds(5))).Message);
#endif
			Assert.Empty(platform.Completed);
			Assert.Same(modal, Assert.Single(window.Navigation.ModalStack));
			Assert.Same(window, modal.Parent);

			platform.PushBehavior = null;
			platform.Host.RequestSync();
			Assert.Equal(3, platform.Attempts.Count);
			Assert.NotSame(platform.Attempts[1], platform.Attempts[2]);
			Assert.Equal(ModalNavigationPushOutcome.Published, Assert.Single(platform.Completed).Outcome);
			Assert.Equal(1, published);
			Assert.Same(modal, Assert.Single(Host(window).PlatformModalStack));
		}

		[Fact]
		public async Task FailedReconciliationOfPublishedRequestAbortsAttemptAndCanRetry()
		{
			var (window, _, factory) = CreateWindowWithPlatform(host => new LifecycleRecordingModalNavigationPlatform(host));
			AttachRootPage(window);
			var platform = (LifecycleRecordingModalNavigationPlatform)factory.Created[0];
			var modal = new ContentPage();
			platform.IsReadyValue = false;
			await window.Navigation.PushModalAsync(modal);
			Assert.Same(modal, Assert.Single(window.Navigation.ModalStack));

			platform.IsReadyValue = true;
			platform.PushBehavior = (_, _) => throw new InvalidOperationException("retry failed");
			var exceptionContext = new ExceptionRecordingSynchronizationContext();
			var originalContext = SynchronizationContext.Current;
			try
			{
				SynchronizationContext.SetSynchronizationContext(exceptionContext);
				platform.Host.RequestSync();
			}
			finally
			{
				SynchronizationContext.SetSynchronizationContext(originalContext);
			}
			var failed = Assert.Single(platform.Attempts);
			Assert.Equal(ModalNavigationPushOutcome.Aborted, await failed.Completion.WaitAsync(TimeSpan.FromSeconds(5)));
#if DEBUG
			Assert.Equal("retry failed", (await exceptionContext.Exception.WaitAsync(TimeSpan.FromSeconds(5))).Message);
#endif
			Assert.Empty(platform.Completed);
			Assert.Same(modal, Assert.Single(window.Navigation.ModalStack));
			Assert.Empty(Host(window).PlatformModalStack);

			platform.PushBehavior = null;
			platform.Host.RequestSync();
			Assert.Equal(2, platform.Attempts.Count);
			Assert.NotSame(failed, platform.Attempts[1]);
			Assert.Equal(ModalNavigationPushOutcome.Published, await platform.Attempts[1].Completion.WaitAsync(TimeSpan.FromSeconds(5)));
			Assert.Same(modal, Assert.Single(Host(window).PlatformModalStack));
		}

		[Fact]
		public Task RootChangeDuringPendingPushDoesNotDismissBeforeAbortCleanup() =>
			SingleThreadSimulator.Run(async () =>
			{
				var (window, _, factory) = CreateWindowWithPlatform(host => new LifecycleRecordingModalNavigationPlatform(host));
				AttachRootPage(window);
				var platform = (LifecycleRecordingModalNavigationPlatform)factory.Created[0];
				var pending = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
				var modal = new ContentPage();
				var events = new List<string>();
				Task<Page> pop = null;
				platform.PushBehavior = (_, _) => pop = window.Navigation.PopModalAsync();
				platform.PushTaskBehavior = (_, _) => pending.Task;
				platform.PopBehavior = (_, _) => events.Add("platform pop");
				platform.CompletedBehavior = (_, outcome) => events.Add(outcome.ToString());
				window.ModalPushed += (_, _) => events.Add("modal pushed");
				window.ModalPopped += (_, _) => events.Add("modal popped");

				var push = window.Navigation.PushModalAsync(modal);
				window.Page = new ContentPage { Handler = Substitute.For<IViewHandler>() };
				platform.Host.RequestSync();
				try
				{
					Assert.Empty(events);
				}
				finally
				{
					pending.TrySetResult();
				}
				await push.WaitAsync(TimeSpan.FromSeconds(5));
				Assert.Null(await pop.WaitAsync(TimeSpan.FromSeconds(5)));
				Assert.Equal(new[] { "Aborted" }, events);
				Assert.Empty(window.Navigation.ModalStack);
				Assert.Empty(Host(window).PlatformModalStack);
				Assert.Null(modal.Parent);
			});

		[Fact]
		public async Task SamePageRepushWaitsUntilAbortedCallbackReturns()
		{
			var (window, _, factory) = CreateWindowWithPlatform(host => new LifecycleRecordingModalNavigationPlatform(host));
			var root = AttachRootPage(window);
			var platform = (LifecycleRecordingModalNavigationPlatform)factory.Created[0];
			var modal = new ContentPage();
			var events = new List<string>();
			Task repush = null;
			bool fail = true;
			root.NavigatedFrom += (_, _) =>
			{
				if (fail)
				{
					fail = false;
					throw new InvalidOperationException("first push");
				}
			};
			platform.PushBehavior = (_, _) => events.Add("platform push");
			platform.CompletedBehavior = (_, outcome) =>
			{
				if (outcome != ModalNavigationPushOutcome.Aborted)
					return;
				events.Add("abort start");
				repush = window.Navigation.PushModalAsync(modal);
				events.Add("abort end");
			};

			await Assert.ThrowsAsync<InvalidOperationException>(() => window.Navigation.PushModalAsync(modal));
			await repush.WaitAsync(TimeSpan.FromSeconds(5));
			Assert.Equal(new[] { "platform push", "abort start", "abort end", "platform push" }, events);
			Assert.Same(modal, Assert.Single(window.Navigation.ModalStack));
			Assert.Same(modal, Assert.Single(Host(window).PlatformModalStack));
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task SamePageRepushRetriesNavigatedToAfterCallbackThrows(bool useContainer)
		{
			var (window, _, factory) = CreateWindowWithPlatform(host => new LifecycleRecordingModalNavigationPlatform(host));
			AttachRootPage(window);
			var platform = (LifecycleRecordingModalNavigationPlatform)factory.Created[0];
			var page = new ContentPage();
			Page modal = useContainer ? new NavigationPage(page) : page;
			int navigatedTo = 0;
			page.NavigatedTo += (_, _) =>
			{
				if (++navigatedTo == 1)
					throw new InvalidOperationException("first NavigatedTo");
			};

			var error = await Assert.ThrowsAsync<InvalidOperationException>(() => window.Navigation.PushModalAsync(modal));
			Assert.Equal("first NavigatedTo", error.Message);
			Assert.Equal(ModalNavigationPushOutcome.Aborted, Assert.Single(platform.Completed).Outcome);
			Assert.Null(modal.Parent);
			Assert.Empty(window.Navigation.ModalStack);
			Assert.Empty(Host(window).PlatformModalStack);

			await window.Navigation.PushModalAsync(modal);

			Assert.Equal(2, navigatedTo);
			Assert.Equal(ModalNavigationPushOutcome.Published, platform.Completed[1].Outcome);
			Assert.Same(modal, Assert.Single(window.Navigation.ModalStack));
			Assert.Same(modal, Assert.Single(Host(window).PlatformModalStack));
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task SamePageRepushRestartsLifecycleAfterNavigatedToReplacesRoot(bool useContainer)
		{
			var (window, _, factory) = CreateWindowWithPlatform(host => new LifecycleRecordingModalNavigationPlatform(host));
			AttachRootPage(window);
			var platform = (LifecycleRecordingModalNavigationPlatform)factory.Created[0];
			var page = new ContentPage();
			Page modal = useContainer ? new NavigationPage(page) : page;
			var replacement = new ContentPage { Handler = Substitute.For<IViewHandler>() };
			int appearing = 0, disappearing = 0, navigatedTo = 0, published = 0;
			page.Appearing += (_, _) => appearing++;
			page.Disappearing += (_, _) => disappearing++;
			page.NavigatedTo += (_, _) =>
			{
				if (++navigatedTo == 1)
					window.Page = replacement;
			};
			window.ModalPushed += (_, _) => published++;

			await window.Navigation.PushModalAsync(modal);

			Assert.Equal(ModalNavigationPushOutcome.Aborted, Assert.Single(platform.Completed).Outcome);
			Assert.Same(replacement, window.Page);
			Assert.Null(modal.Parent);
			Assert.Empty(window.Navigation.ModalStack);
			Assert.Empty(Host(window).PlatformModalStack);
			Assert.Equal(0, published);

			await window.Navigation.PushModalAsync(modal);

			Assert.Equal((2, 1, 2, 1), (appearing, disappearing, navigatedTo, published));
			Assert.Equal(ModalNavigationPushOutcome.Published, platform.Completed[1].Outcome);
			Assert.Same(modal, Assert.Single(window.Navigation.ModalStack));
			Assert.Same(modal, Assert.Single(Host(window).PlatformModalStack));
		}

		[Fact]
		public async Task ContainerNavigatedToAbandonmentDoesNotNotifyChild()
		{
			var (window, _, factory) = CreateWindowWithPlatform(host => new LifecycleRecordingModalNavigationPlatform(host));
			AttachRootPage(window);
			var platform = (LifecycleRecordingModalNavigationPlatform)factory.Created[0];
			var child = new ContentPage();
			var modal = new NavigationPage(child);
			var replacement = new ContentPage { Handler = Substitute.For<IViewHandler>() };
			int containerNavigatedTo = 0, childNavigatedTo = 0;
			modal.NavigatedTo += (_, _) =>
			{
				if (++containerNavigatedTo == 1)
					window.Page = replacement;
			};
			child.NavigatedTo += (_, _) => childNavigatedTo++;

			await window.Navigation.PushModalAsync(modal);

			Assert.Equal((1, 0), (containerNavigatedTo, childNavigatedTo));
			Assert.Equal(ModalNavigationPushOutcome.Aborted, Assert.Single(platform.Completed).Outcome);

			await window.Navigation.PushModalAsync(modal);

			Assert.Equal((2, 1), (containerNavigatedTo, childNavigatedTo));
			Assert.Equal(ModalNavigationPushOutcome.Published, platform.Completed[1].Outcome);
		}

		[Fact]
		public async Task NavigatedToPromotingModalToRootBeforeThrowPreservesNavigationState()
		{
			var (window, _, factory) = CreateWindowWithPlatform(host => new LifecycleRecordingModalNavigationPlatform(host));
			AttachRootPage(window);
			var platform = (LifecycleRecordingModalNavigationPlatform)factory.Created[0];
			var modal = new ContentPage { Handler = Substitute.For<IViewHandler>() };
			modal.NavigatedTo += (_, _) =>
			{
				window.Page = modal;
				throw new InvalidOperationException("promoted root");
			};

			await Assert.ThrowsAsync<InvalidOperationException>(() => window.Navigation.PushModalAsync(modal));

			Assert.Equal(ModalNavigationPushOutcome.Aborted, Assert.Single(platform.Completed).Outcome);
			Assert.Same(modal, window.Page);
			Assert.Same(window, modal.Parent);
			Assert.True(modal.HasNavigatedTo);
			Assert.Empty(window.Navigation.ModalStack);
			Assert.Empty(Host(window).PlatformModalStack);
		}

		[Fact]
		public async Task PopDuringFailedPlatformPushCancelsItsRetainedRequest()
		{
			var (window, _, factory) = CreateWindowWithPlatform(host => new LifecycleRecordingModalNavigationPlatform(host));
			var root = AttachRootPage(window);
			var platform = (LifecycleRecordingModalNavigationPlatform)factory.Created[0];
			var modal = new ContentPage();
			Task<Page> pop = null;
			var events = new List<string>();
			var app = window.Parent;
			root.SendAppearing();
			root.Disappearing += (_, _) => events.Add("root disappearing");
			root.Appearing += (_, _) => events.Add("root appearing");
			modal.Appearing += (_, _) => events.Add("modal appearing");
			modal.Disappearing += (_, _) => events.Add("modal disappearing");
			window.ModalPushed += (_, _) => events.Add("modal pushed");
			window.ModalPopped += (_, _) => events.Add("modal popped");
			platform.PushBehavior = (_, _) =>
			{
				pop = window.Navigation.PopModalAsync();
				throw new InvalidOperationException("platform push");
			};

			await Assert.ThrowsAsync<InvalidOperationException>(() => window.Navigation.PushModalAsync(modal));
			Assert.Null(await pop.WaitAsync(TimeSpan.FromSeconds(5)));
			Assert.Equal(new[] { "root disappearing", "modal appearing", "modal disappearing", "root appearing" }, events);
			Assert.Empty(window.Navigation.ModalStack);
			Assert.Empty(Host(window).PlatformModalStack);
			Assert.Null(modal.Parent);
			Assert.Empty(platform.Completed);
			GC.KeepAlive(app);
		}

		[Fact]
		public Task FailedPushWithTiedPopCannotReconcileBeforePopCleanup() =>
			SingleThreadSimulator.Run(async () =>
			{
				var (window, _, factory) = CreateWindowWithPlatform(host => new LifecycleRecordingModalNavigationPlatform(host));
				AttachRootPage(window);
				var platform = (LifecycleRecordingModalNavigationPlatform)factory.Created[0];
				var modal = new ContentPage();
				Task<Page> pop = null;
				platform.PushBehavior = (_, _) =>
				{
					pop = window.Navigation.PopModalAsync();
					throw new InvalidOperationException("platform push");
				};

				await Assert.ThrowsAsync<InvalidOperationException>(() => window.Navigation.PushModalAsync(modal));
				Assert.False(pop.IsCompleted);
				platform.PushBehavior = null;
				platform.Host.RequestSync();
				Assert.Single(platform.Attempts);
				Assert.Empty(Host(window).PlatformModalStack);

				Assert.Null(await pop.WaitAsync(TimeSpan.FromSeconds(5)));
				Assert.Empty(window.Navigation.ModalStack);
				Assert.Empty(Host(window).PlatformModalStack);
				Assert.Null(modal.Parent);
				Assert.Empty(platform.Completed);
			});

		[Fact]
		public Task SyncBlockedByFailedPushPopContinuesAfterCleanup() =>
			SingleThreadSimulator.Run(async () =>
			{
				var (window, _, factory) = CreateWindowWithPlatform(host => new LifecycleRecordingModalNavigationPlatform(host));
				var root = AttachRootPage(window);
				var app = window.Parent;
				root.SendAppearing();
				var platform = (LifecycleRecordingModalNavigationPlatform)factory.Created[0];
				var modal = new ContentPage();
				var replacement = new ContentPage();
				Task<Page> pop = null;
				Task replacementPush = null;
				platform.PushBehavior = (_, _) =>
				{
					pop = window.Navigation.PopModalAsync();
					throw new InvalidOperationException("platform push");
				};
				modal.Disappearing += (_, _) =>
				{
					platform.IsReadyValue = false;
					replacementPush = window.Navigation.PushModalAsync(replacement);
					platform.IsReadyValue = true;
				};

				await Assert.ThrowsAsync<InvalidOperationException>(() => window.Navigation.PushModalAsync(modal));
				platform.PushBehavior = null;
				platform.Host.RequestSync();
				Assert.Single(platform.Attempts);
				Assert.Null(await pop.WaitAsync(TimeSpan.FromSeconds(5)));
				await replacementPush.WaitAsync(TimeSpan.FromSeconds(5));
				Assert.Same(replacement, Assert.Single(window.Navigation.ModalStack));
				Assert.Same(replacement, Assert.Single(Host(window).PlatformModalStack));
				Assert.Equal(ModalNavigationPushOutcome.Published, Assert.Single(platform.Completed).Outcome);
				GC.KeepAlive(app);
			});

		[Fact]
		public async Task FailedPushCleanupFailureFaultsTiedPopAndStillRevealsRoot()
		{
			var (window, _, factory) = CreateWindowWithPlatform(host => new LifecycleRecordingModalNavigationPlatform(host));
			var root = AttachRootPage(window);
			var platform = (LifecycleRecordingModalNavigationPlatform)factory.Created[0];
			var modal = new ContentPage();
			var events = new List<string>();
			Task<Page> pop = null;
			var app = window.Parent;
			root.SendAppearing();
			root.Appearing += (_, _) => events.Add("root appearing");
			modal.Disappearing += (_, _) => throw new InvalidOperationException("disappearing");
			platform.PushBehavior = (_, _) =>
			{
				pop = window.Navigation.PopModalAsync();
				throw new InvalidOperationException("platform push");
			};

			var pushError = await Assert.ThrowsAsync<InvalidOperationException>(() => window.Navigation.PushModalAsync(modal));
			var popError = await Assert.ThrowsAsync<InvalidOperationException>(() => pop.WaitAsync(TimeSpan.FromSeconds(5)));
			Assert.Equal("platform push", pushError.Message);
			Assert.Equal("disappearing", popError.Message);
			Assert.Equal(new[] { "root appearing" }, events);
			Assert.Empty(window.Navigation.ModalStack);
			Assert.Empty(Host(window).PlatformModalStack);
			Assert.Null(modal.Parent);
			GC.KeepAlive(app);
		}

		[Fact]
		public Task PopOfRunningQueuedPushDoesNotDismissLowerModalWhenPushAborts() =>
			SingleThreadSimulator.Run(async () =>
			{
				var (window, _, factory) = CreateWindowWithPlatform(host => new LifecycleRecordingModalNavigationPlatform(host));
				AttachRootPage(window);
				var platform = (LifecycleRecordingModalNavigationPlatform)factory.Created[0];
				var lower = new ContentPage();
				var outer = new ContentPage();
				var modal = new ContentPage();
				var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
				var finish = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
				Task<Page> outerPop = null;
				Task push = null;
				await window.Navigation.PushModalAsync(lower);
				lower.NavigatedFrom += (_, args) =>
				{
					if (args.NavigationType == NavigationType.Push && args.DestinationPage == modal)
						throw new InvalidOperationException("abort queued push");
				};
				platform.PushBehavior = (page, _) =>
				{
					if (page == outer)
					{
						outerPop = window.Navigation.PopModalAsync();
						push = window.Navigation.PushModalAsync(modal);
					}
				};
				platform.PushTaskBehavior = (page, _) =>
				{
					if (page != modal)
						return Task.CompletedTask;
					started.SetResult();
					return finish.Task;
				};

				await window.Navigation.PushModalAsync(outer);
				await started.Task.WaitAsync(TimeSpan.FromSeconds(5));
				var pop = window.Navigation.PopModalAsync();
				finish.SetResult();
				Assert.Same(outer, await outerPop.WaitAsync(TimeSpan.FromSeconds(5)));
				var error = await Assert.ThrowsAsync<InvalidOperationException>(() => push.WaitAsync(TimeSpan.FromSeconds(5)));
				Assert.Equal("abort queued push", error.Message);
				Assert.Null(await pop.WaitAsync(TimeSpan.FromSeconds(5)));
				Assert.Same(lower, Assert.Single(window.Navigation.ModalStack));
				Assert.Same(lower, Assert.Single(Host(window).PlatformModalStack));
				Assert.Same(window, lower.Parent);
				Assert.Null(modal.Parent);
			});

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task TiedPopCannotSilentlyRemoveADifferentModalAfterNestedPush(bool failOuterPush) =>
			SingleThreadSimulator.Run(async () =>
			{
				var (window, _, factory) = CreateWindowWithPlatform(host => new LifecycleRecordingModalNavigationPlatform(host));
				AttachRootPage(window);
				var platform = (LifecycleRecordingModalNavigationPlatform)factory.Created[0];
				var outer = new ContentPage();
				var temporary = new ContentPage();
				var nested = new ContentPage();
				var finishTemporaryPop = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
				var finishOuterPush = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
				Task<Page> temporaryPop = null;
				Task<Page> outerPop = null;
				Task nestedPush = null;
				platform.PushBehavior = (page, _) =>
				{
					if (page != outer)
						return;
					var temporaryPush = window.Navigation.PushModalAsync(temporary);
					Assert.True(temporaryPush.Wait(TimeSpan.FromSeconds(2)));
					temporaryPop = window.Navigation.PopModalAsync();
					nestedPush = window.Navigation.PushModalAsync(nested);
					outerPop = window.Navigation.PopModalAsync();
				};
				platform.PushTaskBehavior = (page, _) =>
					page == outer ? finishOuterPush.Task : Task.CompletedTask;
				platform.PopTaskBehavior = (page, _) =>
					page == temporary ? finishTemporaryPop.Task : Task.CompletedTask;

				var outerPush = window.Navigation.PushModalAsync(outer);
				finishTemporaryPop.SetResult();
				Assert.Same(temporary, await temporaryPop.WaitAsync(TimeSpan.FromSeconds(5)));
				await nestedPush.WaitAsync(TimeSpan.FromSeconds(5));
				if (failOuterPush)
				{
					finishOuterPush.SetException(new InvalidOperationException("outer failed"));
					await Assert.ThrowsAsync<InvalidOperationException>(() => outerPush.WaitAsync(TimeSpan.FromSeconds(5)));
					Assert.Null(await outerPop.WaitAsync(TimeSpan.FromSeconds(5)));
					Assert.Same(nested, Assert.Single(window.Navigation.ModalStack));
					Assert.Same(nested, Assert.Single(Host(window).PlatformModalStack));
					Assert.Null(outer.Parent);
				}
				else
				{
					finishOuterPush.SetResult();
					await outerPush.WaitAsync(TimeSpan.FromSeconds(5));
					await Assert.ThrowsAnyAsync<OperationCanceledException>(() => outerPop.WaitAsync(TimeSpan.FromSeconds(5)));
					Assert.Equal(new[] { outer, nested }, window.Navigation.ModalStack);
					Assert.Equal(new[] { outer, nested }, Host(window).PlatformModalStack);
				}
				Assert.DoesNotContain(platform.Popped, operation => operation.Page == outer || operation.Page == nested);
			});

		[Fact]
		public Task InvalidatedQueueDoesNotEraseNewScopeRunningOperation() =>
			SingleThreadSimulator.Run(async () =>
			{
				var (window, _, factory) = CreateWindowWithPlatform(host => new LifecycleRecordingModalNavigationPlatform(host));
				AttachRootPage(window);
				var oldPlatform = (LifecycleRecordingModalNavigationPlatform)factory.Created[0];
				var outer = new ContentPage();
				var queued = new ContentPage();
				var newModal = new ContentPage();
				var nested = new ContentPage();
				var popStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
				var finishPop = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
				Task<Page> oldPop = null;
				Task canceledPush = null;
				oldPlatform.PushBehavior = (page, _) =>
				{
					if (page == outer)
					{
						oldPop = window.Navigation.PopModalAsync();
						canceledPush = window.Navigation.PushModalAsync(queued);
					}
				};
				oldPlatform.PopTaskBehavior = (_, _) =>
				{
					popStarted.SetResult();
					return finishPop.Task;
				};
				await window.Navigation.PushModalAsync(outer);
				await popStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));
				var marker = typeof(ModalNavigationManager).GetField("_runningQueuedOperation", BindingFlags.Instance | BindingFlags.NonPublic);
				var oldMarker = marker.GetValue(window.ModalNavigationManager);
				Assert.NotNull(oldMarker);
				window.Handler = CreateHandler(factory);
				await Assert.ThrowsAnyAsync<OperationCanceledException>(() => canceledPush.WaitAsync(TimeSpan.FromSeconds(5)));
				window.ModalPushed += (_, args) =>
				{
					if (args.Modal != newModal)
						return;
					var nestedPush = window.Navigation.PushModalAsync(nested);
					Assert.True(nestedPush.Wait(TimeSpan.FromSeconds(2)));
					var nestedPop = window.Navigation.PopModalAsync();
					Assert.True(nestedPop.Wait(TimeSpan.FromSeconds(2)));
				};
				var newPush = window.Navigation.PushModalAsync(newModal);
				for (int i = 0; i < 100 && ReferenceEquals(oldMarker, marker.GetValue(window.ModalNavigationManager)); i++)
					await Task.Yield();
				Assert.NotSame(oldMarker, marker.GetValue(window.ModalNavigationManager));
				Assert.NotNull(marker.GetValue(window.ModalNavigationManager));
				finishPop.SetResult();
				await oldPop.WaitAsync(TimeSpan.FromSeconds(5));
				await newPush.WaitAsync(TimeSpan.FromSeconds(5));
				Assert.Same(newModal, Assert.Single(window.Navigation.ModalStack));
				Assert.Same(newModal, Assert.Single(Host(window).PlatformModalStack));
			});

		[Fact]
		public async Task RootChangeDuringRetryDoesNotPopAnAbortedPresentation()
		{
			var (window, _, factory) = CreateWindowWithPlatform(host => new LifecycleRecordingModalNavigationPlatform(host));
			AttachRootPage(window);
			var platform = (LifecycleRecordingModalNavigationPlatform)factory.Created[0];
			var modal = new ContentPage();
			platform.PushBehavior = (_, _) => throw new InvalidOperationException("platform push");
			await Assert.ThrowsAsync<InvalidOperationException>(() => window.Navigation.PushModalAsync(modal));

			var pending = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
			platform.PushBehavior = null;
			platform.PushTaskBehavior = (_, _) => pending.Task;
			platform.Host.RequestSync();
			var retry = platform.Attempts[1];
			window.Page = new ContentPage { Handler = Substitute.For<IViewHandler>() };
			pending.SetResult(true);

			Assert.Equal(ModalNavigationPushOutcome.Aborted, await retry.Completion.WaitAsync(TimeSpan.FromSeconds(5)));
			Assert.Empty(Host(window).PlatformModalStack);
			Assert.Empty(platform.Popped);
			Assert.Null(modal.Parent);
		}

		[Fact]
		public async Task RootChangeDuringPlatformPushAbortsWithoutPublishing()
		{
			var (window, _, factory) = CreateWindowWithPlatform(host => new LifecycleRecordingModalNavigationPlatform(host));
			AttachRootPage(window);
			var platform = (LifecycleRecordingModalNavigationPlatform)factory.Created[0];
			var modal = new ContentPage();
			int published = 0;
			window.ModalPushed += (_, _) => published++;
			platform.PushBehavior = (_, _) =>
				window.Page = new ContentPage { Handler = Substitute.For<IViewHandler>() };

			await window.Navigation.PushModalAsync(modal);

			Assert.Equal(0, published);
			Assert.Equal(ModalNavigationPushOutcome.Aborted, Assert.Single(platform.Completed).Outcome);
			Assert.Empty(Host(window).PlatformModalStack);
			Assert.Null(modal.Parent);
		}

		[Fact]
		public Task FailedPlatformPushAfterRootChangeReleasesModalForReuse() =>
			SingleThreadSimulator.Run(async () =>
			{
				var (window, _, factory) = CreateWindowWithPlatform(host => new LifecycleRecordingModalNavigationPlatform(host));
				AttachRootPage(window);
				var platform = (LifecycleRecordingModalNavigationPlatform)factory.Created[0];
				var modal = new ContentPage();
				var pending = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
				var failure = new InvalidOperationException("platform push");
				var replacement = new ContentPage { Handler = Substitute.For<IViewHandler>() };
				int appearing = 0, disappearing = 0, replacementAppearing = 0, published = 0;
				modal.Appearing += (_, _) => appearing++;
				modal.Disappearing += (_, _) => disappearing++;
				replacement.Appearing += (_, _) => replacementAppearing++;
				window.ModalPushed += (_, _) => published++;
				platform.PushTaskBehavior = (_, _) => pending.Task;

				var push = window.Navigation.PushModalAsync(modal);
				var attempt = Assert.Single(platform.Attempts);
				window.Page = replacement;
				pending.SetException(failure);

				Assert.Same(failure, await Assert.ThrowsAsync<InvalidOperationException>(() => push.WaitAsync(TimeSpan.FromSeconds(5))));
				Assert.Equal(ModalNavigationPushOutcome.Aborted, await attempt.Completion);
				Assert.Empty(platform.Completed);
				Assert.Empty(window.Navigation.ModalStack);
				Assert.Empty(Host(window).PlatformModalStack);
				Assert.Null(modal.Parent);
				Assert.DoesNotContain(modal, window.LogicalChildrenInternal);
				Assert.Equal(1, disappearing);
				Assert.Equal(1, replacementAppearing);
				Assert.Equal(0, published);

				platform.PushTaskBehavior = null;
				await window.Navigation.PushModalAsync(modal);
				Assert.Equal(2, appearing);
				Assert.Equal(1, published);
			});

		[Fact]
		public async Task PromotingPendingModalToRootPreservesWindowOwnership()
		{
			var (window, _, factory) = CreateWindowWithPlatform(host => new LifecycleRecordingModalNavigationPlatform(host));
			AttachRootPage(window);
			var platform = (LifecycleRecordingModalNavigationPlatform)factory.Created[0];
			var modal = new ContentPage { Handler = Substitute.For<IViewHandler>() };
			var pending = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			platform.PushTaskBehavior = (_, _) => pending.Task;

			var push = window.Navigation.PushModalAsync(modal);
			var attempt = Assert.Single(platform.Attempts);
			Assert.False(push.IsCompleted);
			window.Page = modal;
			pending.SetResult();

			await push.WaitAsync(TimeSpan.FromSeconds(5));

			Assert.Equal(ModalNavigationPushOutcome.Aborted, await attempt.Completion.WaitAsync(TimeSpan.FromSeconds(5)));
			Assert.Same(modal, window.Page);
			Assert.Same(window, modal.Parent);
			Assert.Contains(modal, window.LogicalChildrenInternal);
			Assert.Contains(modal, ((IVisualTreeElement)window).GetVisualChildren());
			Assert.Empty(window.Navigation.ModalStack);
			Assert.Empty(Host(window).PlatformModalStack);
			Assert.Empty(platform.Popped);
		}

		[Fact]
		public async Task TiedPopDoesNotDismissAfterItsRequestWasCleared()
		{
			var (window, _, factory) = CreateWindowWithPlatform(host => new LifecycleRecordingModalNavigationPlatform(host));
			AttachRootPage(window);
			var platform = (LifecycleRecordingModalNavigationPlatform)factory.Created[0];
			var modal = new ContentPage();
			Task<Page> pop = null;
			platform.PushBehavior = (_, _) => pop = window.Navigation.PopModalAsync();
			window.ModalPushed += (_, _) =>
				window.Page = new ContentPage { Handler = Substitute.For<IViewHandler>() };

			await window.Navigation.PushModalAsync(modal);

			Assert.Null(await pop.WaitAsync(TimeSpan.FromSeconds(5)));
			Assert.Equal(ModalNavigationPushOutcome.Published, Assert.Single(platform.Completed).Outcome);
		}

		[Fact]
		public async Task InvalidationSettlesAnAttemptWhilePlatformPushIsPending()
		{
			var (window, _, factory) = CreateWindowWithPlatform(host => new LifecycleRecordingModalNavigationPlatform(host));
			var root = AttachRootPage(window);
			var platform = (LifecycleRecordingModalNavigationPlatform)factory.Created[0];
			var pending = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
			Task<Page> pop = null;
			var modal = new ContentPage();
			var events = new List<string>();
			bool nativePresented = false;
			var app = window.Parent;
			root.SendAppearing();
			root.Disappearing += (_, _) => events.Add("root disappearing");
			modal.Appearing += (_, _) => events.Add("modal appearing");
			modal.Disappearing += (_, _) => events.Add("modal disappearing");
			window.ModalPushed += (_, _) => events.Add("modal pushed");
			window.ModalPopped += (_, _) => events.Add("modal popped");
			platform.PushBehavior = (_, _) =>
			{
				nativePresented = true;
				pop = window.Navigation.PopModalAsync();
			};
			platform.CompletedBehavior = (_, outcome) =>
			{
				events.Add(outcome.ToString());
				nativePresented = false;
			};
			platform.PushTaskBehavior = (_, _) => pending.Task;

			var push = window.Navigation.PushModalAsync(modal);
			Assert.False(push.IsCompleted);
			((IWindow)window).Destroying();

			await Assert.ThrowsAnyAsync<OperationCanceledException>(() => push.WaitAsync(TimeSpan.FromSeconds(5)));
			await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pop.WaitAsync(TimeSpan.FromSeconds(5)));
			var completed = Assert.Single(platform.Completed);
			Assert.Equal(ModalNavigationPushOutcome.Invalidated, completed.Outcome);
			Assert.Equal(ModalNavigationPushOutcome.Invalidated, await completed.Attempt.Completion);
			Assert.Equal(new[] { "root disappearing", "modal appearing", "modal disappearing", "Invalidated" }, events);
			Assert.False(nativePresented);
			Assert.Empty(Host(window).PlatformModalStack);
			Assert.Same(modal, Assert.Single(window.Navigation.ModalStack));
			Assert.Same(window, modal.Parent);
			pending.SetResult(true);
			GC.KeepAlive(app);
		}

		[Fact]
		public Task DestroyedPendingPushNeedsReconciliationAfterHandlerReattachment() =>
			SingleThreadSimulator.Run(async () =>
			{
				var (window, _, factory) = CreateWindowWithPlatform(host => new LifecycleRecordingModalNavigationPlatform(host));
				AttachRootPage(window);
				var first = (LifecycleRecordingModalNavigationPlatform)factory.Created[0];
				var pending = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
				var modal = new ContentPage();
				Task<Page> pop = null;
				first.PushBehavior = (_, _) => pop = window.Navigation.PopModalAsync();
				first.PushTaskBehavior = (_, _) => pending.Task;

				var push = window.Navigation.PushModalAsync(modal);
				((IWindow)window).Destroying();
				await Assert.ThrowsAnyAsync<OperationCanceledException>(() => push.WaitAsync(TimeSpan.FromSeconds(5)));
				await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pop.WaitAsync(TimeSpan.FromSeconds(5)));
				Assert.Same(modal, Assert.Single(window.Navigation.ModalStack));
				Assert.Same(window, modal.Parent);
				Assert.Empty(Host(window).PlatformModalStack);

				window.Handler = CreateHandler(factory);
				ForceResolvePlatform(window);
				var second = (LifecycleRecordingModalNavigationPlatform)factory.Created[1];
				Assert.Equal(1, second.PageAttachedCount);
				Assert.Empty(second.Attempts);
				Assert.Empty(Host(window).PlatformModalStack);
				Assert.Same(modal, Assert.Single(window.Navigation.ModalStack));

				second.Host.RequestSync();
				Assert.Equal(ModalNavigationPushOutcome.Published,
					await Assert.Single(second.Attempts).Completion.WaitAsync(TimeSpan.FromSeconds(5)));
				Assert.Same(modal, Assert.Single(Host(window).PlatformModalStack));
				Assert.Same(modal, Assert.Single(window.Navigation.ModalStack));
				Assert.Same(window, modal.Parent);
				pending.SetResult();
			});

		[Theory]
		[InlineData(true)]
		[InlineData(false)]
		public Task ReplacementPlatformRequestsSyncWhenReady(bool readyAtAttachment) =>
			SingleThreadSimulator.Run(async () =>
			{
				int created = 0;
				var (window, _, factory) = CreateWindowWithPlatform(host =>
					new LifecycleRecordingModalNavigationPlatform(host)
					{
						IsReadyValue = created++ == 0 || readyAtAttachment,
						PageAttachedBehavior = host.RequestSync
					});
				AttachRootPage(window);
				var first = (LifecycleRecordingModalNavigationPlatform)factory.Created[0];
				var pending = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
				var modal = new ContentPage();
				first.PushTaskBehavior = (_, _) => pending.Task;
				var push = window.Navigation.PushModalAsync(modal);
				((IWindow)window).Destroying();
				await Assert.ThrowsAnyAsync<OperationCanceledException>(() => push.WaitAsync(TimeSpan.FromSeconds(5)));

				window.Handler = CreateHandler(factory);
				ForceResolvePlatform(window);
				var second = (LifecycleRecordingModalNavigationPlatform)factory.Created[1];
				if (!readyAtAttachment)
				{
					Assert.Empty(second.Attempts);
					Assert.Empty(Host(window).PlatformModalStack);
					second.IsReadyValue = true;
					second.Host.RequestSync();
				}

				Assert.Equal(ModalNavigationPushOutcome.Published,
					await Assert.Single(second.Attempts).Completion.WaitAsync(TimeSpan.FromSeconds(5)));
				Assert.Same(modal, Assert.Single(window.Navigation.ModalStack));
				Assert.Same(modal, Assert.Single(Host(window).PlatformModalStack));
				pending.SetResult();
			});

		[Fact]
		public Task HandlerReplacementReconcilesAnInvalidatedPendingPush() =>
			SingleThreadSimulator.Run(async () =>
			{
				var (window, _, factory) = CreateWindowWithPlatform(host => new LifecycleRecordingModalNavigationPlatform(host));
				AttachRootPage(window);
				var first = (LifecycleRecordingModalNavigationPlatform)factory.Created[0];
				var pending = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
				var modal = new ContentPage();
				var events = new List<string>();
				Task<Page> pop = null;
				bool oldNativePresented = false;
				first.PushBehavior = (_, _) =>
				{
					oldNativePresented = true;
					pop = window.Navigation.PopModalAsync();
				};
				first.PushTaskBehavior = (_, _) => pending.Task;
				first.CompletedBehavior = (_, outcome) =>
				{
					events.Add(outcome.ToString());
					oldNativePresented = false;
				};
				window.ModalPushed += (_, _) => events.Add("modal pushed");
				window.ModalPopped += (_, _) => events.Add("modal popped");

				var push = window.Navigation.PushModalAsync(modal);
				window.Handler = CreateHandler(factory);
				Host(window).RequestSync();
				await Assert.ThrowsAnyAsync<OperationCanceledException>(() => push.WaitAsync(TimeSpan.FromSeconds(5)));
				await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pop.WaitAsync(TimeSpan.FromSeconds(5)));
				Assert.False(oldNativePresented);
				Assert.Equal(2, factory.Created.Count);
				var second = (LifecycleRecordingModalNavigationPlatform)factory.Created[1];
				await Assert.Single(second.Attempts).Completion.WaitAsync(TimeSpan.FromSeconds(5));
				Assert.Equal(new[] { "Invalidated", "modal pushed" }, events);
				Assert.Equal(ModalNavigationPushOutcome.Published, Assert.Single(second.Completed).Outcome);
				Assert.Same(modal, Assert.Single(window.Navigation.ModalStack));
				Assert.Same(modal, Assert.Single(Host(window).PlatformModalStack));
				Assert.Same(window, modal.Parent);
				pending.SetResult();
			});

		[Theory]
		[InlineData(false, false, false)]
		[InlineData(true, false, false)]
		[InlineData(false, true, false)]
		[InlineData(false, false, true)]
		public Task HandlerReplacementPublishesPendingPushOnCurrentPlatform(bool useBuiltIn, bool replacePendingLegacy, bool throwInNavigatedTo) =>
			SingleThreadSimulator.Run(async () =>
			{
				var (window, _, factory) = CreateWindowWithPlatform(host => new LifecycleRecordingModalNavigationPlatform(host));
				AttachRootPage(window);
				var first = (LifecycleRecordingModalNavigationPlatform)factory.Created[0];
				var pending = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
				var pendingLegacy = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
				var published = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
				var modal = new ContentPage();
				var events = new List<string>();
				first.PushTaskBehavior = (_, _) => pending.Task;
				var navigationFailure = new InvalidOperationException("navigated to");
				modal.NavigatedTo += (_, _) =>
				{
					events.Add("navigated to");
					if (throwInNavigatedTo)
						throw navigationFailure;
				};
				window.ModalPushed += (_, _) =>
				{
					events.Add("pushed");
					published.TrySetResult();
				};
				window.ModalPopped += (_, _) => events.Add("popped");

				var push = window.Navigation.PushModalAsync(modal);
				var legacyFactory = useBuiltIn ? null : new StubModalNavigationPlatformFactory(host =>
					new RecordingModalNavigationPlatform(host)
					{
						PushTaskBehavior = replacePendingLegacy ? (_, _) => pendingLegacy.Task : null
					});
				try
				{
					window.Handler = CreateHandler(legacyFactory);
					await Assert.ThrowsAnyAsync<OperationCanceledException>(() => push.WaitAsync(TimeSpan.FromSeconds(5)));
					if (throwInNavigatedTo)
					{
						var exceptionContext = new ExceptionRecordingSynchronizationContext();
						var originalContext = SynchronizationContext.Current;
						try
						{
							SynchronizationContext.SetSynchronizationContext(exceptionContext);
							Host(window).RequestSync();
						}
						finally
						{
							SynchronizationContext.SetSynchronizationContext(originalContext);
						}
#if DEBUG
						Assert.Same(navigationFailure, await exceptionContext.Exception.WaitAsync(TimeSpan.FromSeconds(5)));
#endif
					}
					else
					{
						Host(window).RequestSync();
					}

					if (replacePendingLegacy)
					{
						Assert.Empty(events);
						var finalFactory = new StubModalNavigationPlatformFactory(host =>
							new RecordingModalNavigationPlatform(host) { PushBehavior = (_, _) => events.Add("final presentation") });
						window.Handler = CreateHandler(finalFactory);
						Host(window).RequestSync();
						pendingLegacy.SetResult();
					}

					await published.Task.WaitAsync(TimeSpan.FromSeconds(5));
					var expected = replacePendingLegacy
						? new[] { "final presentation", "navigated to", "pushed" }
						: new[] { "navigated to", "pushed" };
					Assert.Equal(expected, events);
					Assert.Same(modal, Assert.Single(window.Navigation.ModalStack));
					Assert.Same(modal, Assert.Single(Host(window).PlatformModalStack));
					Assert.Contains(modal, ((IVisualTreeElement)window).GetVisualChildren());
					Assert.Same(modal, await window.Navigation.PopModalAsync());
					Assert.Equal("popped", events[^1]);
					Assert.Equal(expected.Length + 1, events.Count);
				}
				finally
				{
					pending.SetResult();
					pendingLegacy.TrySetResult();
				}
			});

		[Fact]
		public async Task InvalidationCancelsQueuedOperationsBehindPendingPop()
		{
			var (window, _, factory) = CreateWindowWithPlatform(host => new LifecycleRecordingModalNavigationPlatform(host));
			AttachRootPage(window);
			var platform = (LifecycleRecordingModalNavigationPlatform)factory.Created[0];
			var started = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
			var pending = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
			Task<Page> pop = null;
			Task queuedPush = null;
			Task<Page> queuedPop = null;
			platform.PushBehavior = (_, _) =>
			{
				pop = window.Navigation.PopModalAsync();
				queuedPush = window.Navigation.PushModalAsync(new ContentPage());
				queuedPop = window.Navigation.PopModalAsync();
			};
			platform.PopTaskBehavior = (_, _) =>
			{
				started.TrySetResult(true);
				return pending.Task;
			};

			await window.Navigation.PushModalAsync(new ContentPage());
			await started.Task.WaitAsync(TimeSpan.FromSeconds(5));
			((IWindow)window).Destroying();

			try
			{
				await Assert.ThrowsAnyAsync<OperationCanceledException>(() => queuedPush.WaitAsync(TimeSpan.FromSeconds(5)));
				await Assert.ThrowsAnyAsync<OperationCanceledException>(() => queuedPop.WaitAsync(TimeSpan.FromSeconds(5)));
			}
			finally
			{
				pending.SetResult(true);
				await pop.WaitAsync(TimeSpan.FromSeconds(5));
			}
		}

		[Fact]
		public async Task DestroyDuringModalPushedReportsPublished()
		{
			var (window, _, factory) = CreateWindowWithPlatform(host => new LifecycleRecordingModalNavigationPlatform(host));
			AttachRootPage(window);
			var platform = (LifecycleRecordingModalNavigationPlatform)factory.Created[0];
			window.ModalPushed += (_, _) => ((IWindow)window).Destroying();

			await window.Navigation.PushModalAsync(new ContentPage());

			Assert.Equal(ModalNavigationPushOutcome.Published, Assert.Single(platform.Completed).Outcome);
		}

		[Fact]
		public async Task TerminalCallbackFailureIsReportedByTheOwningPush()
		{
			var (window, _, factory) = CreateWindowWithPlatform(host => new LifecycleRecordingModalNavigationPlatform(host));
			AttachRootPage(window);
			var platform = (LifecycleRecordingModalNavigationPlatform)factory.Created[0];
			platform.CompletedBehavior = (_, _) => throw new InvalidOperationException("callback");

			var error = await Assert.ThrowsAsync<InvalidOperationException>(() => window.Navigation.PushModalAsync(new ContentPage()));

			Assert.Equal("callback", error.Message);
			var completed = Assert.Single(platform.Completed);
			Assert.Equal(ModalNavigationPushOutcome.Published, completed.Outcome);
			Assert.Equal(ModalNavigationPushOutcome.Published, await completed.Attempt.Completion);
		}

		[Fact]
		public async Task PushAndTerminalCallbackFailuresAreBothReported()
		{
			var (window, _, factory) = CreateWindowWithPlatform(host => new LifecycleRecordingModalNavigationPlatform(host));
			var root = AttachRootPage(window);
			var platform = (LifecycleRecordingModalNavigationPlatform)factory.Created[0];
			root.NavigatedFrom += (_, _) => throw new InvalidOperationException("navigation");
			platform.CompletedBehavior = (_, _) => throw new ArgumentException("callback");

			var error = await Assert.ThrowsAsync<AggregateException>(() => window.Navigation.PushModalAsync(new ContentPage()));

			Assert.Collection(error.InnerExceptions,
				e => Assert.Equal("navigation", e.Message),
				e => Assert.Equal("callback", e.Message));
			Assert.Equal(ModalNavigationPushOutcome.Aborted, Assert.Single(platform.Completed).Outcome);
		}

		[Fact]
		public async Task AbortLifecycleFailureStillNotifiesPlatformAndPreservesFailures()
		{
			var (window, _, factory) = CreateWindowWithPlatform(host => new LifecycleRecordingModalNavigationPlatform(host));
			var root = AttachRootPage(window);
			var platform = (LifecycleRecordingModalNavigationPlatform)factory.Created[0];
			var modal = new ContentPage();
			var app = window.Parent;
			root.SendAppearing();
			root.NavigatedFrom += (_, _) => throw new InvalidOperationException("navigation");
			modal.Disappearing += (_, _) => throw new InvalidOperationException("disappearing");
			platform.CompletedBehavior = (_, _) => throw new InvalidOperationException("callback");

			var error = await Assert.ThrowsAsync<AggregateException>(() => window.Navigation.PushModalAsync(modal));
			Assert.Collection(error.Flatten().InnerExceptions,
				e => Assert.Equal("navigation", e.Message),
				e => Assert.Equal("disappearing", e.Message),
				e => Assert.Equal("callback", e.Message));
			Assert.Equal(ModalNavigationPushOutcome.Aborted, Assert.Single(platform.Completed).Outcome);
			Assert.Empty(window.Navigation.ModalStack);
			Assert.Empty(Host(window).PlatformModalStack);
			Assert.Null(modal.Parent);
			GC.KeepAlive(app);
		}

		[Fact]
		public async Task AbortDetachFailureStillNotifiesPlatformAndPreservesFailures()
		{
			var (window, _, factory) = CreateWindowWithPlatform(host => new LifecycleRecordingModalNavigationPlatform(host));
			var root = AttachRootPage(window);
			var platform = (LifecycleRecordingModalNavigationPlatform)factory.Created[0];
			var modal = new ContentPage();
			root.NavigatedFrom += (_, _) => throw new InvalidOperationException("navigation");
			modal.ParentChanged += (_, _) =>
			{
				if (modal.Parent is null)
					throw new InvalidOperationException("detach");
			};

			var error = await Assert.ThrowsAsync<AggregateException>(() => window.Navigation.PushModalAsync(modal));
			Assert.Collection(error.Flatten().InnerExceptions,
				e => Assert.Equal("navigation", e.Message),
				e => Assert.Equal("detach", e.Message));
			Assert.Equal(ModalNavigationPushOutcome.Aborted, Assert.Single(platform.Completed).Outcome);
			Assert.Equal(ModalNavigationPushOutcome.Aborted, await Assert.Single(platform.Attempts).Completion);
		}

		[Fact]
		public void FactoryIsCalledExactlyOncePerWindow()
		{
			var (window, _, factory) = CreateWindowWithPlatform();

			AttachRootPage(window);
			_ = window.Navigation.ModalStack;
			ForceResolvePlatform(window);
			ForceResolvePlatform(window);

			Assert.Equal(1, factory.CallCount);
		}

		[Fact]
		public async Task EachWindowGetsItsOwnPlatformInstance()
		{
			var factory = new StubModalNavigationPlatformFactory(host => new RecordingModalNavigationPlatform(host));

			var firstWindow = CreateWindow(services => RegisterFactory(services, factory));
			var secondWindow = CreateWindow(services => RegisterFactory(services, factory));

			AttachRootPage(firstWindow);
			AttachRootPage(secondWindow);

			Assert.Equal(2, factory.CallCount);

			var first = (RecordingModalNavigationPlatform)factory.Created[0];
			var second = (RecordingModalNavigationPlatform)factory.Created[1];

			Assert.NotSame(first, second);
			Assert.Same(firstWindow, first.Host.Window);
			Assert.Same(secondWindow, second.Host.Window);

			var modal = new ContentPage();
			await firstWindow.Navigation.PushModalAsync(modal);

			Assert.Single(first.Pushed);
			Assert.Empty(second.Pushed);
			Assert.Empty(second.Host.PlatformModalStack);
		}

		[Fact]
		public async Task PushAndPopArriveInStackOrder()
		{
			var (window, _, factory) = CreateWindowWithPlatform();
			AttachRootPage(window);
			var platform = (RecordingModalNavigationPlatform)factory.Created[0];

			var first = new ContentPage();
			var second = new ContentPage();

			await window.Navigation.PushModalAsync(first);
			await window.Navigation.PushModalAsync(second);
			await window.Navigation.PopModalAsync();
			await window.Navigation.PopModalAsync();

			Assert.Equal(
				new[] { "Push:0", "Push:1", "Pop:1", "Pop:0" },
				platform.Operations);

			Assert.Equal(new[] { first, second }, new[] { platform.Pushed[0].Page, platform.Pushed[1].Page });
			Assert.Equal(new[] { second, first }, new[] { platform.Popped[0].Page, platform.Popped[1].Page });
		}

		[Fact]
		public async Task PlatformStackReflectsTheRequestedStateDuringPushAndPop()
		{
			var (window, _, factory) = CreateWindowWithPlatform();
			var root = AttachRootPage(window);
			var platform = (RecordingModalNavigationPlatform)factory.Created[0];

			var modal = new ContentPage();
			await window.Navigation.PushModalAsync(modal);

			// The modal is already on the platform stack while the push is running, so
			// CurrentPlatformPage points at the page being presented.
			Assert.Same(modal, platform.Pushed[0].CurrentPlatformPage);
			Assert.Equal(new[] { modal }, platform.Pushed[0].PlatformStack);

			await window.Navigation.PopModalAsync();

			// The modal is already off the platform stack while the pop is running, so
			// CurrentPlatformPage points at the page being revealed.
			Assert.Same(root, platform.Popped[0].CurrentPlatformPage);
			Assert.Empty(platform.Popped[0].PlatformStack);
		}

		[Fact]
		public async Task ModalPoppedSubscribersSeeReplacementPushedByEarlierSubscriber()
		{
			var (window, _, _) = CreateWindowWithPlatform();
			window.Page = new NavigationPage(new ContentPage()) { Handler = Substitute.For<IViewHandler>() };
			var modal = new ContentPage();
			var replacement = new ContentPage();
			await window.Navigation.PushModalAsync(modal);

			Task push = null;
			bool replacementPushing = false;
			bool observedPush = false;
			bool observedDetach = false;
			Page[] observedStack = null;
			window.ModalPushing += (_, e) => replacementPushing |= e.Modal == replacement;
			window.ModalPopped += (_, _) => push = window.Navigation.PushModalAsync(replacement);
			window.ModalPopped += (_, _) =>
			{
				observedPush = replacementPushing;
				observedDetach = modal.Parent is null;
				observedStack = new List<Page>(window.Navigation.ModalStack).ToArray();
			};

			Assert.Same(modal, await window.Navigation.PopModalAsync());
			Assert.NotNull(push);
			await push.WaitAsync(TimeSpan.FromSeconds(5));
			Assert.True(observedPush);
			Assert.True(observedDetach);
			Assert.Same(replacement, Assert.Single(observedStack));
		}

		[Fact]
		public Task QueuedPushWaitsForBothModalDismissals() =>
			SingleThreadSimulator.Run(async () =>
			{
				var (window, _, factory) = CreateWindowWithPlatform();
				AttachRootPage(window);
				var platform = (RecordingModalNavigationPlatform)factory.Created[0];
				var first = new ContentPage();
				var second = new ContentPage();
				var replacement = new ContentPage();
				var navigation = window.Navigation;
				await navigation.PushModalAsync(first);
				await navigation.PushModalAsync(second);

				var finishSecond = new TaskCompletionSource();
				var finishFirst = new TaskCompletionSource();
				var firstStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
				platform.PopTaskBehavior = (page, _) =>
				{
					if (page == second)
						return finishSecond.Task;

					Assert.Same(first, page);
					Assert.Same(second, Assert.Single(platform.Popped).Page);
					firstStarted.SetResult();
					return finishFirst.Task;
				};
				platform.PushBehavior = (page, _) =>
				{
					Assert.Same(replacement, page);
					Assert.Equal(2, platform.Popped.Count);
				};

				var popSecond = navigation.PopModalAsync();
				var popFirst = navigation.PopModalAsync();
				var push = navigation.PushModalAsync(replacement);
				Assert.Same(first, Assert.Single(navigation.ModalStack));

				finishSecond.SetResult();
				await firstStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));
				// Give the queued push a turn while the second dismissal is still blocked.
				await Task.Yield();
				Assert.Empty(navigation.ModalStack);
				finishFirst.SetResult();

				await Task.WhenAll(popSecond, popFirst, push).WaitAsync(TimeSpan.FromSeconds(5));
				Assert.Same(second, await popSecond);
				Assert.Same(first, await popFirst);
				Assert.Same(replacement, Assert.Single(navigation.ModalStack));
				Assert.Same(replacement, Assert.Single(Host(window).PlatformModalStack));
			});

		[Theory]
		[InlineData(true)]
		[InlineData(false)]
		public async Task AnimationFlagIsForwardedToThePlatform(bool animated)
		{
			var (window, _, factory) = CreateWindowWithPlatform();
			AttachRootPage(window);
			var platform = (RecordingModalNavigationPlatform)factory.Created[0];

			var modal = new ContentPage();
			await window.Navigation.PushModalAsync(modal, animated);
			Assert.Equal(animated, Assert.Single(platform.Pushed).Animated);

			await window.Navigation.PopModalAsync(animated);
			Assert.Equal(animated, Assert.Single(platform.Popped).Animated);
		}

		[Fact]
		public async Task DeferredPushUsesTheAnimationFlagFromTheOriginalRequest()
		{
			RecordingModalNavigationPlatform platform = null;
			var factory = new StubModalNavigationPlatformFactory(host =>
			{
				platform = new RecordingModalNavigationPlatform(host) { IsReadyValue = false };
				return platform;
			});

			var window = CreateWindow(services => RegisterFactory(services, factory));
			AttachRootPage(window);

			var modal = new ContentPage();
			await window.Navigation.PushModalAsync(modal, animated: false);

			// Not ready: the cross-platform stack records the push but the platform is untouched.
			Assert.Empty(platform.Pushed);
			Assert.Same(modal, Assert.Single(window.Navigation.ModalStack));
			Assert.Empty(Host(window).PlatformModalStack);

			platform.IsReadyValue = true;
			platform.Host.RequestSync();

			Assert.False(Assert.Single(platform.Pushed).Animated);
			Assert.Same(modal, platform.Pushed[0].Page);
			Assert.Same(modal, Assert.Single(Host(window).PlatformModalStack));
		}

		[Fact]
		public async Task PlatformIsNotInvokedWhenPopIsCanceled()
		{
			var (window, _, factory) = CreateWindowWithPlatform();
			AttachRootPage(window);
			var platform = (RecordingModalNavigationPlatform)factory.Created[0];

			var modal = new ContentPage();
			await window.Navigation.PushModalAsync(modal);

			window.ModalPopping += (_, e) => e.Cancel = true;

			var popped = await window.Navigation.PopModalAsync();

			Assert.Null(popped);
			Assert.Empty(platform.Popped);
			Assert.Same(modal, Assert.Single(window.Navigation.ModalStack));
			Assert.Same(modal, Assert.Single(Host(window).PlatformModalStack));
		}

		[Fact]
		public async Task PlatformDismissalPopsTheDismissedModal()
		{
			var (window, _, factory) = CreateWindowWithPlatform();
			AttachRootPage(window);
			var platform = (RecordingModalNavigationPlatform)factory.Created[0];

			var modal = new ContentPage();
			await window.Navigation.PushModalAsync(modal);

			await window.ModalNavigationManager.OnPlatformModalDismissedAsync(modal);

			Assert.Empty(window.Navigation.ModalStack);
			Assert.Empty(Host(window).PlatformModalStack);

			// Popping an already dismissed modal is idempotent for a platform, so it is popped like any other.
			Assert.Same(modal, Assert.Single(platform.Popped).Page);
		}

		[Fact]
		public async Task PlatformDismissalOfAModalThatIsNotOnTopIsIgnored()
		{
			var (window, _, factory) = CreateWindowWithPlatform();
			AttachRootPage(window);
			var platform = (RecordingModalNavigationPlatform)factory.Created[0];

			var first = new ContentPage();
			var second = new ContentPage();
			await window.Navigation.PushModalAsync(first);
			await window.Navigation.PushModalAsync(second);

			// A late notification for a modal that is no longer on top must not pop the one that is.
			await window.ModalNavigationManager.OnPlatformModalDismissedAsync(first);
			await window.ModalNavigationManager.OnPlatformModalDismissedAsync(new ContentPage());

			Assert.Equal(new Page[] { first, second }, window.Navigation.ModalStack);
			Assert.Empty(platform.Popped);
		}

		[Fact]
		public async Task CanceledPlatformDismissalPresentsTheModalAgain()
		{
			var (window, _, factory) = CreateWindowWithPlatform();
			AttachRootPage(window);
			var platform = (RecordingModalNavigationPlatform)factory.Created[0];

			var modal = new ContentPage();
			await window.Navigation.PushModalAsync(modal);
			window.ModalPopping += (_, e) => e.Cancel = true;

			// The user already dismissed it natively: canceling the pop must put it back on screen.
			await window.ModalNavigationManager.OnPlatformModalDismissedAsync(modal);

			Assert.Same(modal, Assert.Single(window.Navigation.ModalStack));
			Assert.Same(modal, Assert.Single(Host(window).PlatformModalStack));
			Assert.Equal(2, platform.Pushed.Count);
			Assert.Empty(platform.Popped);
		}

		[Fact]
		public async Task FactoryReturningNullFallsBackToTheBuiltInPlatform()
		{
			var factory = new StubModalNavigationPlatformFactory(_ => null);
			var window = CreateWindow(services => RegisterFactory(services, factory));
			AttachRootPage(window);

			var modal = new ContentPage();
			await window.Navigation.PushModalAsync(modal);

			Assert.Equal(1, factory.CallCount);
			Assert.Same(modal, Assert.Single(Host(window).PlatformModalStack));

			var popped = await window.Navigation.PopModalAsync();

			Assert.Same(modal, popped);
			Assert.Empty(Host(window).PlatformModalStack);
		}

		[Fact]
		public async Task FailedPushRollsBackThePlatformStack()
		{
			var (window, _, factory) = CreateWindowWithPlatform();
			AttachRootPage(window);
			var platform = (RecordingModalNavigationPlatform)factory.Created[0];
			platform.PushBehavior = (_, _) => throw new InvalidOperationException("boom");

			var modal = new ContentPage();

			var exception = await Assert.ThrowsAsync<InvalidOperationException>(
				() => window.Navigation.PushModalAsync(modal));

			Assert.Equal("boom", exception.Message);

			// Nothing was presented, so the platform stack must not claim it was. The requested stack
			// keeps the page so a later reconciliation pass can retry.
			Assert.Empty(Host(window).PlatformModalStack);
			Assert.Same(modal, Assert.Single(window.Navigation.ModalStack));
		}

		[Fact]
		public async Task FailedPopRestoresThePlatformStack()
		{
			var (window, _, factory) = CreateWindowWithPlatform();
			AttachRootPage(window);
			var platform = (RecordingModalNavigationPlatform)factory.Created[0];

			var modal = new ContentPage();
			await window.Navigation.PushModalAsync(modal);

			platform.PopBehavior = (_, _) => throw new InvalidOperationException("pop boom");

			var exception = await Assert.ThrowsAsync<InvalidOperationException>(
				() => window.Navigation.PopModalAsync());

			Assert.Equal("pop boom", exception.Message);

			// The dismissal failed so the modal is presumed to still be on screen. If the platform stack
			// dropped it here it would be absent from BOTH stacks and unreachable forever.
			Assert.Same(modal, Assert.Single(Host(window).PlatformModalStack));
			Assert.Empty(window.Navigation.ModalStack);
		}

		[Fact]
		public async Task FailedPopRetryPreservesTheRequestedAnimationFlag()
		{
			var (window, _, factory) = CreateWindowWithPlatform();
			AttachRootPage(window);
			var platform = (RecordingModalNavigationPlatform)factory.Created[0];

			// Push unanimated so a leaked push flag cannot masquerade as the pop flag.
			var modal = new ContentPage();
			await window.Navigation.PushModalAsync(modal, animated: false);

			// The pop is applied INLINE (the platform is ready), and fails. The animation intent must
			// survive the failure, otherwise the retry silently downgrades to unanimated.
			platform.PopBehavior = (_, _) => throw new InvalidOperationException("pop boom");
			await Assert.ThrowsAsync<InvalidOperationException>(() => window.Navigation.PopModalAsync(animated: true));

			Assert.Empty(platform.Popped);

			platform.PopBehavior = null;
			platform.Host.RequestSync();

			Assert.True(Assert.Single(platform.Popped).Animated);
			Assert.Empty(Host(window).PlatformModalStack);
		}

		[Fact]
		public async Task FailedPopIsRetriedByTheNextSync()
		{
			var (window, _, factory) = CreateWindowWithPlatform();
			AttachRootPage(window);
			var platform = (RecordingModalNavigationPlatform)factory.Created[0];

			var modal = new ContentPage();
			await window.Navigation.PushModalAsync(modal);

			platform.PopBehavior = (_, _) => throw new InvalidOperationException("pop boom");
			await Assert.ThrowsAsync<InvalidOperationException>(() => window.Navigation.PopModalAsync());

			// Recovery: with the modal restored on the platform stack and gone from the requested stack,
			// reconciliation converges by dismissing it again.
			platform.PopBehavior = null;
			platform.Host.RequestSync();

			Assert.Same(modal, Assert.Single(platform.Popped).Page);
			Assert.Empty(Host(window).PlatformModalStack);
			Assert.Empty(window.Navigation.ModalStack);
		}

		[Fact]
		public async Task DelayedPopFailureAfterTeardownDoesNotRestorePlatformState()
		{
			var (window, _, factory) = CreateWindowWithPlatform();
			AttachRootPage(window);
			var platform = (RecordingModalNavigationPlatform)factory.Created[0];

			var modal = new ContentPage();
			await window.Navigation.PushModalAsync(modal);

			var failure = new TaskCompletionSource<object>(TaskCreationOptions.RunContinuationsAsynchronously);
			platform.PopTaskBehavior = (_, _) => failure.Task;

			var popTask = window.Navigation.PopModalAsync();
			Assert.Empty(Host(window).PlatformModalStack);

			((IWindow)window).Destroying();
			failure.SetException(new InvalidOperationException("pop boom"));

			await Assert.ThrowsAsync<InvalidOperationException>(() => popTask);
			Assert.Empty(Host(window).PlatformModalStack);
		}

		[Fact]
		public async Task DelayedPushFailureFromReplacedHandlerDoesNotRollbackNewPlatformState()
		{
			var (window, _, factory) = CreateWindowWithPlatform();
			AttachRootPage(window);
			var first = (RecordingModalNavigationPlatform)factory.Created[0];

			var failure = new TaskCompletionSource<object>(TaskCreationOptions.RunContinuationsAsynchronously);
			first.PushTaskBehavior = (_, _) => failure.Task;

			var modal = new ContentPage();
			var pushTask = window.Navigation.PushModalAsync(modal);
			Assert.Same(modal, Assert.Single(Host(window).PlatformModalStack));

			window.Handler = CreateHandler(factory);
			ForceResolvePlatform(window);

			// The replacement backend has established the same modal as its current platform state
			// while the outgoing backend's push is still completing.
			MutablePlatformModalStack(window).Add(modal);
			Assert.Same(modal, Assert.Single(Host(window).PlatformModalStack));

			failure.SetException(new InvalidOperationException("push boom"));

			await Assert.ThrowsAsync<InvalidOperationException>(() => pushTask);
			Assert.Same(modal, Assert.Single(Host(window).PlatformModalStack));
		}

		[Fact]
		public async Task RequestSyncQueuedBehindStaleFailureReconcilesReplacementPlatform()
		{
			var (window, _, factory) = CreateWindowWithPlatform();
			AttachRootPage(window);
			var first = (RecordingModalNavigationPlatform)factory.Created[0];

			first.IsReadyValue = false;
			var modal = new ContentPage();
			await window.Navigation.PushModalAsync(modal);

			var failure = new TaskCompletionSource<object>(TaskCreationOptions.RunContinuationsAsynchronously);
			first.PushTaskBehavior = (_, _) => failure.Task;
			first.IsReadyValue = true;
			var exceptionContext = new ExceptionRecordingSynchronizationContext();
			var originalContext = SynchronizationContext.Current;
			try
			{
				SynchronizationContext.SetSynchronizationContext(exceptionContext);
				first.Host.RequestSync();
			}
			finally
			{
				SynchronizationContext.SetSynchronizationContext(originalContext);
			}

			Assert.Same(modal, Assert.Single(Host(window).PlatformModalStack));
			Assert.Empty(first.Pushed);

			window.Handler = CreateHandler(factory);
			ForceResolvePlatform(window);
			var second = (RecordingModalNavigationPlatform)factory.Created[1];
			var secondPushed = new TaskCompletionSource<object>(TaskCreationOptions.RunContinuationsAsynchronously);
			// Signal only after the push is recorded; the awaiting continuation can run on another thread.
			second.PushRecordedBehavior = (_, _) => secondPushed.TrySetResult(null);

			second.Host.RequestSync();
			failure.SetException(new InvalidOperationException("push boom"));

			await secondPushed.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
#if DEBUG
			// FireAndForget rethrows in Debug; observe that expected async-void error explicitly.
			var exception = await exceptionContext.Exception.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
			Assert.Equal("push boom", Assert.IsType<InvalidOperationException>(exception).Message);
#endif
			Assert.Same(modal, Assert.Single(second.Pushed).Page);
			Assert.Same(modal, Assert.Single(Host(window).PlatformModalStack));
		}

		[Fact]
		public async Task DeferredPopPreservesTheRequestedAnimationFlag()
		{
			RecordingModalNavigationPlatform platform = null;
			var factory = new StubModalNavigationPlatformFactory(host =>
			{
				platform = new RecordingModalNavigationPlatform(host);
				return platform;
			});

			var window = CreateWindow(services => RegisterFactory(services, factory));
			AttachRootPage(window);

			var modal = new ContentPage();

			// Push without animation so a leaked push flag can't masquerade as the pop flag.
			await window.Navigation.PushModalAsync(modal, animated: false);

			// Go not-ready so the pop has to be deferred. The pop request is taken off the logical stack
			// immediately, so the animation flag has to be remembered separately.
			platform.IsReadyValue = false;
			await window.Navigation.PopModalAsync(animated: true);

			Assert.Empty(platform.Popped);

			platform.IsReadyValue = true;
			platform.Host.RequestSync();

			Assert.True(Assert.Single(platform.Popped).Animated);
			Assert.Empty(Host(window).PlatformModalStack);
		}

		[Fact]
		public async Task DeferredPresentationReplaysItsSavedTransition()
		{
			RecordingModalNavigationPlatform platform = null;
			var factory = new StubModalNavigationPlatformFactory(host =>
			{
				platform = new RecordingModalNavigationPlatform(host) { IsReadyValue = false };
				return platform;
			});

			var window = CreateWindow(services => RegisterFactory(services, factory));
			AttachRootPage(window);

			// The modal's own (attached) transition differs from the one the push was requested with.
			var modal = new ContentPage();
			Microsoft.Maui.Controls.Animations.PageTransitions.SetModalTransition(modal, new Microsoft.Maui.Controls.Animations.SlideTransition());
			await Microsoft.Maui.Controls.Animations.PageTransitions.PushModalAsync(window.Navigation, modal, new Microsoft.Maui.Controls.Animations.FadeTransition());
			Assert.Empty(platform.Pushed);

			Microsoft.Maui.Controls.Animations.PageTransition resolved = null;
			platform.PushBehavior = (page, animated) => resolved = Microsoft.Maui.Controls.Animations.PageTransitionResolver
				.Prepare(Microsoft.Maui.Controls.Animations.NavigationTransitionKind.PushModal, null, page, animated).Request.Transition;

			platform.IsReadyValue = true;
			platform.Host.RequestSync();

			Assert.Same(modal, Assert.Single(platform.Pushed).Page);
			Assert.IsType<Microsoft.Maui.Controls.Animations.FadeTransition>(resolved);

			// Nothing of it is left for a later presentation of the same page.
			Assert.False(Microsoft.Maui.Controls.Animations.PageTransitionResolver.HasPending(modal));
			Assert.IsType<Microsoft.Maui.Controls.Animations.SlideTransition>(Microsoft.Maui.Controls.Animations.PageTransitionResolver
				.Prepare(Microsoft.Maui.Controls.Animations.NavigationTransitionKind.PushModal, null, modal, true).Request.Transition);
		}

		[Fact]
		public async Task DeferredDismissalReplaysItsSavedTransition()
		{
			RecordingModalNavigationPlatform platform = null;
			var factory = new StubModalNavigationPlatformFactory(host =>
			{
				platform = new RecordingModalNavigationPlatform(host);
				return platform;
			});

			var window = CreateWindow(services => RegisterFactory(services, factory));
			AttachRootPage(window);

			var modal = new ContentPage();
			Microsoft.Maui.Controls.Animations.PageTransitions.SetModalTransition(modal, new Microsoft.Maui.Controls.Animations.SlideTransition());
			await window.Navigation.PushModalAsync(modal);

			platform.IsReadyValue = false;
			await Microsoft.Maui.Controls.Animations.PageTransitions.PopModalAsync(window.Navigation, new Microsoft.Maui.Controls.Animations.ScaleTransition());
			Assert.Empty(platform.Popped);

			Microsoft.Maui.Controls.Animations.PageTransition resolved = null;
			platform.PopBehavior = (page, animated) => resolved = Microsoft.Maui.Controls.Animations.PageTransitionResolver
				.Prepare(Microsoft.Maui.Controls.Animations.NavigationTransitionKind.PopModal, page, null, animated).Request.Transition;

			platform.IsReadyValue = true;
			platform.Host.RequestSync();

			Assert.Same(modal, Assert.Single(platform.Popped).Page);
			Assert.IsType<Microsoft.Maui.Controls.Animations.ScaleTransition>(resolved);
			Assert.False(Microsoft.Maui.Controls.Animations.PageTransitionResolver.HasPending(modal));
		}

		[Fact]
		public async Task DeferredPopWithoutAnimationStaysUnanimated()
		{
			RecordingModalNavigationPlatform platform = null;
			var factory = new StubModalNavigationPlatformFactory(host =>
			{
				platform = new RecordingModalNavigationPlatform(host);
				return platform;
			});

			var window = CreateWindow(services => RegisterFactory(services, factory));
			AttachRootPage(window);

			var modal = new ContentPage();
			await window.Navigation.PushModalAsync(modal, animated: true);

			platform.IsReadyValue = false;
			await window.Navigation.PopModalAsync(animated: false);

			platform.IsReadyValue = true;
			platform.Host.RequestSync();

			// The push was animated; the deferred pop must not inherit that.
			Assert.False(Assert.Single(platform.Popped).Animated);
		}

		[Fact]
		public async Task PushAndPopBeforePlatformIsReadyLeavesNothingToReconcile()
		{
			RecordingModalNavigationPlatform platform = null;
			var factory = new StubModalNavigationPlatformFactory(host =>
			{
				platform = new RecordingModalNavigationPlatform(host) { IsReadyValue = false };
				return platform;
			});

			var window = CreateWindow(services => RegisterFactory(services, factory));
			AttachRootPage(window);

			var modal = new ContentPage();
			await window.Navigation.PushModalAsync(modal);
			await window.Navigation.PopModalAsync();

			Assert.Empty(platform.Pushed);
			Assert.Empty(platform.Popped);
			Assert.Empty(PendingPopAnimations(window));

			platform.IsReadyValue = true;
			platform.Host.RequestSync();

			Assert.Empty(platform.Pushed);
			Assert.Empty(platform.Popped);
			Assert.Empty(Host(window).PlatformModalStack);
		}

		[Fact]
		public void PlatformCanConsultWindowReadinessFromIsReadyWithoutRecursing()
		{
			// IModalNavigationHost.IsWindowReady must not fold IModalNavigationPlatform.IsReady back in.
			// The natural implementation below would otherwise recurse into an uncatchable
			// StackOverflowException that no test could observe as a failure.
			SelfConsultingModalNavigationPlatform platform = null;
			var factory = new StubModalNavigationPlatformFactory(host =>
			{
				platform = new SelfConsultingModalNavigationPlatform(host);
				return platform;
			});

			var window = CreateWindow(services => RegisterFactory(services, factory));
			var page = AttachRootPage(window);

			Assert.True(platform.IsReady);
			Assert.True(Host(window).IsWindowReady);

			// And it tracks the framework state rather than being hardcoded.
			window.Page = new ContentPage();

			Assert.False(Host(window).IsWindowReady);
			Assert.False(platform.IsReady);
		}

		[Fact]
		public async Task PlatformInitiatedDismissalRoundTripsThroughNavigation()
		{
			var (window, _, factory) = CreateWindowWithPlatform();
			AttachRootPage(window);
			var platform = (RecordingModalNavigationPlatform)factory.Created[0];

			var modal = new ContentPage();
			await window.Navigation.PushModalAsync(modal);

			int modalPopped = 0;
			window.ModalPopped += (_, _) => modalPopped++;

			// The backend dismissed the modal natively and now tells the framework about it. Its
			// PopModalAsync is still called for the page, so it has to tolerate an already-gone modal.
			bool alreadyDismissed = true;
			platform.PopBehavior = (_, _) => Assert.True(alreadyDismissed);

			await window.Navigation.PopModalAsync(animated: false);

			Assert.Same(modal, Assert.Single(platform.Popped).Page);
			Assert.Equal(1, modalPopped);
			Assert.Empty(window.Navigation.ModalStack);
			Assert.Empty(Host(window).PlatformModalStack);
		}

		// Window.Dispatcher is captured from the creating thread in the BindableObject constructor, so
		// these tests drive the thread's dispatcher stub rather than registering an IDispatcher in DI.
		// That is the point of the change: RequestSync must not depend on the window handler's scope.
		static IDisposable UseThreadDispatcher(Func<bool> isDispatchRequired, Action<Action> dispatch)
		{
			DispatcherProviderStubOptions.IsInvokeRequired = isDispatchRequired;
			DispatcherProviderStubOptions.InvokeOnMainThread = dispatch;

			return new ActionDisposable(() =>
			{
				DispatcherProviderStubOptions.IsInvokeRequired = null;
				DispatcherProviderStubOptions.InvokeOnMainThread = null;
			});
		}

		sealed class ActionDisposable : IDisposable
		{
			Action _action;

			public ActionDisposable(Action action) => _action = action;

			public void Dispose()
			{
				_action?.Invoke();
				_action = null;
			}
		}

		[Fact]
		public void RequestSyncFromABackgroundThreadIsMarshalledToTheUIThread()
		{
			bool dispatchRequired = false;
			var queue = new List<Action>();

			using var _ = UseThreadDispatcher(() => dispatchRequired, queue.Add);

			RecordingModalNavigationPlatform platform = null;
			var factory = new StubModalNavigationPlatformFactory(host =>
			{
				platform = new RecordingModalNavigationPlatform(host);
				return platform;
			});

			var window = CreateWindow(services => RegisterFactory(services, factory));
			AttachRootPage(window);

			platform.IsReadyValue = false;
			var modal = new ContentPage();
			window.Navigation.PushModalAsync(modal).Wait();

			Assert.Empty(platform.Pushed);

			platform.IsReadyValue = true;
			platform.IsReadyReadThreadIds.Clear();

			// Pretend the caller is on a background thread. The whole reconciliation entry — readiness
			// checks, lifecycle events and the platform call — has to run through the dispatcher.
			dispatchRequired = true;
			platform.Host.RequestSync();

			// Nothing ran inline; it was queued instead.
			Assert.Empty(platform.Pushed);
			Assert.Empty(platform.IsReadyReadThreadIds);
			Assert.Single(queue);

			dispatchRequired = false;
			foreach (var action in queue.ToArray())
				action();

			Assert.Same(modal, Assert.Single(platform.Pushed).Page);
		}

		[Fact]
		public void RequestSyncOnTheUIThreadRunsInline()
		{
			var queue = new List<Action>();

			using var _ = UseThreadDispatcher(() => false, queue.Add);

			RecordingModalNavigationPlatform platform = null;
			var factory = new StubModalNavigationPlatformFactory(host =>
			{
				platform = new RecordingModalNavigationPlatform(host);
				return platform;
			});

			var window = CreateWindow(services => RegisterFactory(services, factory));
			AttachRootPage(window);

			platform.IsReadyValue = false;
			var modal = new ContentPage();
			window.Navigation.PushModalAsync(modal).Wait();

			platform.IsReadyValue = true;
			platform.Host.RequestSync();

			Assert.Empty(queue);
			Assert.Same(modal, Assert.Single(platform.Pushed).Page);
		}

		[Fact]
		public void RequestSyncStillMarshalsWhenTheWindowHandlerIsNull()
		{
			bool dispatchRequired = false;
			var queue = new List<Action>();

			using var _ = UseThreadDispatcher(() => dispatchRequired, queue.Add);

			RecordingModalNavigationPlatform platform = null;
			var factory = new StubModalNavigationPlatformFactory(host =>
			{
				platform = new RecordingModalNavigationPlatform(host);
				return platform;
			});

			var window = CreateWindow(services => RegisterFactory(services, factory));
			AttachRootPage(window);

			// Handler teardown takes the handler's MauiContext — and the IDispatcher registered in its
			// scope — with it. Resolving the dispatcher from the handler would silently degrade the
			// documented any-thread guarantee to inline execution exactly when it matters.
			window.Handler = null;

			dispatchRequired = true;
			platform.Host.RequestSync();

			Assert.Single(queue);
		}

		[Fact]
		public void RequestSyncQueuedBeforeDestroyIsDroppedAfterTeardown()
		{
			bool dispatchRequired = false;
			var queue = new List<Action>();

			using var _ = UseThreadDispatcher(() => dispatchRequired, queue.Add);

			RecordingModalNavigationPlatform platform = null;
			var factory = new StubModalNavigationPlatformFactory(host =>
			{
				platform = new RecordingModalNavigationPlatform(host);
				return platform;
			});

			var window = CreateWindow(services => RegisterFactory(services, factory));
			AttachRootPage(window);

			platform.IsReadyValue = false;
			var modal = new ContentPage();
			window.Navigation.PushModalAsync(modal).Wait();

			platform.IsReadyValue = true;

			// Queue the sync from a "background thread", then let teardown overtake it.
			dispatchRequired = true;
			platform.Host.RequestSync();
			Assert.Single(queue);

			((IWindow)window).Destroying();

			dispatchRequired = false;
			foreach (var action in queue.ToArray())
				action();

			// The stale callback must not repopulate modal state on a torn-down window or drive
			// presentation through a disposed scope.
			Assert.Empty(platform.Pushed);
			Assert.Empty(Host(window).PlatformModalStack);
		}

		[Fact]
		public void RequestSyncQueuedBeforeAHandlerSwapIsDropped()
		{
			bool dispatchRequired = false;
			var queue = new List<Action>();

			using var _ = UseThreadDispatcher(() => dispatchRequired, queue.Add);

			var factory = new StubModalNavigationPlatformFactory(host => new RecordingModalNavigationPlatform(host));

			var window = CreateWindow(services => RegisterFactory(services, factory));
			AttachRootPage(window);
			var first = (RecordingModalNavigationPlatform)factory.Created[0];

			first.IsReadyValue = false;
			window.Navigation.PushModalAsync(new ContentPage()).Wait();
			first.IsReadyValue = true;

			dispatchRequired = true;
			first.Host.RequestSync();
			Assert.Single(queue);

			// The handler (and therefore the whole service scope) is replaced before the callback runs.
			window.Handler = CreateHandler(factory);

			dispatchRequired = false;
			foreach (var action in queue.ToArray())
				action();

			// The queued callback belonged to the previous scope, so the disposed platform must not be
			// driven by it.
			Assert.Empty(first.Pushed);
		}

		[Fact]
		public void HandlerChangeDoesNotResolveFromTheOutgoingScope()
		{
			var oldFactory = new StubModalNavigationPlatformFactory(host => new RecordingModalNavigationPlatform(host));
			var newFactory = new StubModalNavigationPlatformFactory(host => new RecordingModalNavigationPlatform(host));

			var window = CreateWindow(services => RegisterFactory(services, oldFactory));
			AttachRootPage(window);

			Assert.Equal(1, oldFactory.CallCount);

			int oldCallsDuringTransition = -1;
			window.HandlerChanging += (_, _) =>
			{
				// During HandlerChanging, Window.Handler still points at the OUTGOING handler. A reentrant
				// resolution here must not latch an override built from the scope that is going away.
				ForceResolvePlatform(window);
				oldCallsDuringTransition = oldFactory.CallCount;
			};

			window.Handler = CreateHandler(newFactory);
			ForceResolvePlatform(window);

			Assert.Equal(1, oldCallsDuringTransition);
			Assert.Equal(1, oldFactory.CallCount);

			// Resolution happened once the new handler was actually installed, against the NEW scope.
			Assert.Equal(1, newFactory.CallCount);
		}

		[Fact]
		public async Task RequestSyncFromDisposeDoesNotFallBackToTheBuiltInPlatform()
		{
			RecordingModalNavigationPlatform first = null;
			var factory = new StubModalNavigationPlatformFactory(host =>
			{
				var platform = new RecordingModalNavigationPlatform(host);
				first ??= platform;
				return platform;
			});

			var window = CreateWindow(services => RegisterFactory(services, factory));
			AttachRootPage(window);

			first.IsReadyValue = false;
			var modal = new ContentPage();
			await window.Navigation.PushModalAsync(modal);

			first.DisposeBehavior = first.Host.RequestSync;
			window.Handler = CreateHandler(factory);

			Assert.Empty(Host(window).PlatformModalStack);

			ForceResolvePlatform(window);
			var second = (RecordingModalNavigationPlatform)factory.Created[1];
			second.Host.RequestSync();

			Assert.Same(modal, Assert.Single(second.Pushed).Page);
			Assert.Same(modal, Assert.Single(Host(window).PlatformModalStack));
		}

		[Fact]
		public void ThrowingFactoryFallsBackToTheBuiltInPlatformWithoutRetrying()
		{
			var factory = new StubModalNavigationPlatformFactory(_ => throw new InvalidOperationException("factory boom"));
			var window = CreateWindow(services => RegisterFactory(services, factory));

			// The throw must not surface from whatever navigation code happened to trigger resolution.
			var page = AttachRootPage(window);

			Assert.Equal(1, factory.CallCount);

			// And it must not be retried on every subsequent access.
			ForceResolvePlatform(window);
			ForceResolvePlatform(window);

			Assert.Equal(1, factory.CallCount);
		}

		[Fact]
		public async Task ThrowingFactoryStillAllowsModalNavigation()
		{
			var factory = new StubModalNavigationPlatformFactory(_ => throw new InvalidOperationException("factory boom"));
			var window = CreateWindow(services => RegisterFactory(services, factory));
			AttachRootPage(window);

			var modal = new ContentPage();
			await window.Navigation.PushModalAsync(modal);

			// Fell back to the built-in platform, which tracks the presentation itself.
			Assert.Same(modal, Assert.Single(Host(window).PlatformModalStack));

			var popped = await window.Navigation.PopModalAsync();

			Assert.Same(modal, popped);
			Assert.Empty(Host(window).PlatformModalStack);
		}

		[Fact]
		public void DestroyedWindowDoesNotResurrectThePlatform()
		{
			var (window, _, factory) = CreateWindowWithPlatform();
			AttachRootPage(window);
			var platform = (RecordingModalNavigationPlatform)factory.Created[0];

			((IWindow)window).Destroying();

			Assert.Equal(1, platform.DisposeCount);

			// Any lazy access after teardown must not build a new platform against a dying scope.
			ForceResolvePlatform(window);
			ForceResolvePlatform(window);
			_ = Host(window).IsWindowReady;

			Assert.Equal(1, factory.CallCount);
			Assert.Equal(1, platform.DisposeCount);
		}

		[Fact]
		public void DestroyedWindowRecreatesThePlatformOnlyWhenANewHandlerArrives()
		{
			var (window, _, factory) = CreateWindowWithPlatform();
			AttachRootPage(window);
			var first = (RecordingModalNavigationPlatform)factory.Created[0];

			((IWindow)window).Destroying();
			ForceResolvePlatform(window);

			Assert.Equal(1, factory.CallCount);

			// An Android activity recreation attaches a new handler, which brings a new service scope and
			// is the only thing that lifts the terminal destroyed state.
			var secondHandler = Substitute.For<IElementHandler>();
			var secondContext = Substitute.For<IMauiContext>();
			var secondServices = Substitute.For<IServiceProvider>();
			RegisterFactory(secondServices, factory);
			secondContext.Services.Returns(secondServices);
			secondHandler.MauiContext.Returns(secondContext);

			window.Handler = secondHandler;
			ForceResolvePlatform(window);

			Assert.Equal(2, factory.CallCount);
			Assert.NotSame(first, factory.Created[1]);
		}

		[Fact]
		public async Task TeardownWithPresentedModalsDoesNotCallPopAndOnlyDisposes()
		{
			var (window, _, factory) = CreateWindowWithPlatform();
			AttachRootPage(window);
			var platform = (RecordingModalNavigationPlatform)factory.Created[0];

			await window.Navigation.PushModalAsync(new ContentPage());
			await window.Navigation.PushModalAsync(new ContentPage());

			Assert.Equal(2, Host(window).PlatformModalStack.Count);

			((IWindow)window).Destroying();

			// Documented contract: teardown does NOT pop still-presented modals. Dispose is solely
			// responsible for dismissing them.
			Assert.Empty(platform.Popped);
			Assert.Equal(1, platform.DisposeCount);
			Assert.Empty(Host(window).PlatformModalStack);
		}

		[Fact]
		public void LateResolutionDeliversPageAttachedExactlyOnce()
		{
			var factory = new StubModalNavigationPlatformFactory(host => new RecordingModalNavigationPlatform(host));

			// Page handler attaches while the window has no service scope, so the override cannot exist
			// yet and would otherwise never learn that the page is attached.
			var window = new Window();
			var page = new ContentPage { Handler = Substitute.For<IViewHandler>() };
			window.Page = page;

			Assert.Equal(0, factory.CallCount);

			var services = Substitute.For<IServiceProvider>();
			RegisterFactory(services, factory);
			var mauiContext = Substitute.For<IMauiContext>();
			mauiContext.Services.Returns(services);
			var handler = Substitute.For<IElementHandler>();
			handler.MauiContext.Returns(mauiContext);

			window.Handler = handler;
			ForceResolvePlatform(window);

			var platform = (RecordingModalNavigationPlatform)factory.Created[0];

			// Delivered by the late creation, and not doubled by the call that triggered it.
			Assert.Equal(1, platform.PageAttachedCount);

			// A genuinely new attachment still notifies.
			AttachRootPage(window);

			Assert.Equal(2, platform.PageAttachedCount);
		}

		[Fact]
		public async Task ThrowingPageAttachedDoesNotEscapePageAttachment()
		{
			RecordingModalNavigationPlatform platform = null;
			var factory = new StubModalNavigationPlatformFactory(host =>
			{
				platform = new RecordingModalNavigationPlatform(host)
				{
					PageAttachedBehavior = () => throw new InvalidOperationException("attach boom")
				};
				return platform;
			});

			var window = CreateWindow(services => RegisterFactory(services, factory));

			var exception = Record.Exception(() => AttachRootPage(window));

			Assert.Null(exception);

			platform.PageAttachedBehavior = null;
			AttachRootPage(window);

			var modal = new ContentPage();
			await window.Navigation.PushModalAsync(modal);

			Assert.Equal(1, platform.PageAttachedCount);
			Assert.Same(modal, Assert.Single(platform.Pushed).Page);
		}

		[Fact]
		public void PlatformIsDisposedWhenTheWindowIsDestroyed()
		{
			var (window, _, factory) = CreateWindowWithPlatform();
			AttachRootPage(window);
			var platform = (RecordingModalNavigationPlatform)factory.Created[0];

			((IWindow)window).Destroying();

			Assert.Equal(1, platform.DisposeCount);
		}

		[Fact]
		public void PlatformIsDisposedAndRecreatedWhenTheWindowHandlerChanges()
		{
			var (window, _, factory) = CreateWindowWithPlatform();
			AttachRootPage(window);
			var first = (RecordingModalNavigationPlatform)factory.Created[0];

			var secondHandler = Substitute.For<IElementHandler>();
			var secondContext = Substitute.For<IMauiContext>();
			var secondServices = Substitute.For<IServiceProvider>();
			RegisterFactory(secondServices, factory);
			secondContext.Services.Returns(secondServices);
			secondHandler.MauiContext.Returns(secondContext);

			window.Handler = secondHandler;

			Assert.Equal(1, first.DisposeCount);

			// The next access resolves a fresh instance from the new scope.
			ForceResolvePlatform(window);

			Assert.Equal(2, factory.CallCount);
			Assert.NotSame(first, factory.Created[1]);
		}

		[Fact]
		public void ThrowingDisposeDoesNotEscapeHandlerReplacement()
		{
			var (window, _, factory) = CreateWindowWithPlatform();
			AttachRootPage(window);
			var first = (RecordingModalNavigationPlatform)factory.Created[0];
			first.DisposeBehavior = () => throw new InvalidOperationException("dispose boom");

			var exception = Record.Exception(() => window.Handler = CreateHandler(factory));

			Assert.Null(exception);
			Assert.Equal(1, first.DisposeCount);

			ForceResolvePlatform(window);

			Assert.Equal(2, factory.CallCount);
			Assert.NotSame(first, factory.Created[1]);
		}

		[Fact]
		public void PageAttachedIsCalledWhenTheWindowPageGetsAHandler()
		{
			var (window, _, factory) = CreateWindowWithPlatform();

			AttachRootPage(window);
			var platform = (RecordingModalNavigationPlatform)factory.Created[0];

			Assert.Equal(1, platform.PageAttachedCount);

			AttachRootPage(window);

			Assert.Equal(2, platform.PageAttachedCount);
		}

		[Fact]
		public async Task HostExposesTheFrameworkNavigationState()
		{
			var (window, _, factory) = CreateWindowWithPlatform();
			var root = AttachRootPage(window);
			var platform = (RecordingModalNavigationPlatform)factory.Created[0];
			var host = platform.Host;

			Assert.Same(window, host.Window);
			Assert.Same(window.Handler.MauiContext, host.MauiContext);
			Assert.Same(root, host.CurrentPage);
			Assert.Same(root, host.CurrentPlatformPage);
			Assert.True(host.IsWindowReady);
			Assert.False(host.IsBatchPopping);
			Assert.False(host.IsBatchPushing);

			var modal = new ContentPage();
			await window.Navigation.PushModalAsync(modal);

			Assert.Same(modal, host.CurrentPage);
			Assert.Same(modal, host.CurrentPlatformPage);
			Assert.Equal(new[] { modal }, host.PlatformModalStack);
		}

		[Fact]
		public async Task PushIsAppliedOnceTheWindowPageGetsAHandler()
		{
			var (window, _, factory) = CreateWindowWithPlatform();

			// No page yet, so the framework is not ready even though the platform is.
			var modal = new ContentPage();
			await window.Navigation.PushModalAsync(modal);

			Assert.Same(modal, Assert.Single(window.Navigation.ModalStack));
			Assert.Empty(Host(window).PlatformModalStack);

			AttachRootPage(window);

			var platform = (RecordingModalNavigationPlatform)factory.Created[0];

			Assert.Same(modal, Assert.Single(platform.Pushed).Page);
			Assert.Same(modal, Assert.Single(Host(window).PlatformModalStack));
		}

		[Fact]
		public void ResolutionIsDeferredUntilTheWindowHasAServiceScope()
		{
			var factory = new StubModalNavigationPlatformFactory(host => new RecordingModalNavigationPlatform(host));

			var services = Substitute.For<IServiceProvider>();
			RegisterFactory(services, factory);

			var mauiContext = Substitute.For<IMauiContext>();
			mauiContext.Services.Returns(services);

			var handler = Substitute.For<IElementHandler>();
			handler.MauiContext.Returns(mauiContext);

			// No handler yet, so there is no MauiContext and no service scope to resolve from. The
			// resolution must not latch on to "nothing registered" while the window is still bare.
			var window = new Window();
			_ = window.Navigation.ModalStack;
			ForceResolvePlatform(window);

			Assert.Equal(0, factory.CallCount);

			window.Handler = handler;
			AttachRootPage(window);

			Assert.Equal(1, factory.CallCount);
		}

		sealed class StubModalNavigationPlatformFactory : IModalNavigationPlatformFactory
		{
			readonly Func<IModalNavigationHost, IModalNavigationPlatform> _create;

			public StubModalNavigationPlatformFactory(Func<IModalNavigationHost, IModalNavigationPlatform> create)
			{
				_create = create;
			}

			public int CallCount { get; private set; }

			public List<IModalNavigationPlatform> Created { get; } = new();

			public IModalNavigationPlatform CreateModalNavigationPlatform(IModalNavigationHost host)
			{
				CallCount++;
				var platform = _create(host);
				if (platform is not null)
					Created.Add(platform);

				return platform;
			}
		}

		sealed record ModalOperation(Page Page, bool Animated, Page CurrentPlatformPage, IReadOnlyList<Page> PlatformStack);

		// The shape a backend would naturally write. It exists to prove IsWindowReady is recursion-free.
		sealed class SelfConsultingModalNavigationPlatform : IModalNavigationPlatform
		{
			readonly IModalNavigationHost _host;

			public SelfConsultingModalNavigationPlatform(IModalNavigationHost host)
			{
				_host = host;
			}

			public bool IsReady => _host.IsWindowReady;

			public Task PushModalAsync(Page modal, bool animated) => Task.CompletedTask;

			public Task PopModalAsync(Page modal, bool animated) => Task.CompletedTask;

			public void PageAttached()
			{
			}

			public void Dispose()
			{
			}
		}

		class RecordingModalNavigationPlatform : IModalNavigationPlatform
		{
			public RecordingModalNavigationPlatform(IModalNavigationHost host)
			{
				Host = host;
			}

			public IModalNavigationHost Host { get; set; }

			public bool IsReady
			{
				get
				{
					IsReadyReadThreadIds.Add(Environment.CurrentManagedThreadId);
					return IsReadyValue;
				}
			}

			public bool IsReadyValue { get; set; } = true;

			public List<int> IsReadyReadThreadIds { get; } = new();

			public List<string> Operations { get; } = new();

			public List<ModalOperation> Pushed { get; } = new();

			public List<ModalOperation> Popped { get; } = new();

			public List<int> OperationThreadIds { get; } = new();

			public int PageAttachedCount { get; private set; }

			public int DisposeCount { get; private set; }

			public Action PageAttachedBehavior { get; set; }

			public Action DisposeBehavior { get; set; }

			public Action<Page, bool> PushBehavior { get; set; }

			public Action<Page, bool> PopBehavior { get; set; }

			public Func<Page, bool, Task> PushTaskBehavior { get; set; }

			public Action<Page, bool> PushRecordedBehavior { get; set; }

			public Func<Page, bool, Task> PopTaskBehavior { get; set; }

			public async Task PushModalAsync(Page modal, bool animated)
			{
				PushBehavior?.Invoke(modal, animated);
				if (PushTaskBehavior is not null)
					await PushTaskBehavior(modal, animated);

				OperationThreadIds.Add(Environment.CurrentManagedThreadId);
				Operations.Add($"Push:{Pushed.Count}");
				Pushed.Add(new ModalOperation(modal, animated, Host.CurrentPlatformPage, new List<Page>(Host.PlatformModalStack)));
				PushRecordedBehavior?.Invoke(modal, animated);
			}

			public async Task PopModalAsync(Page modal, bool animated)
			{
				PopBehavior?.Invoke(modal, animated);
				if (PopTaskBehavior is not null)
					await PopTaskBehavior(modal, animated);

				OperationThreadIds.Add(Environment.CurrentManagedThreadId);
				Operations.Add($"Pop:{Pushed.Count - Popped.Count - 1}");
				Popped.Add(new ModalOperation(modal, animated, Host.CurrentPlatformPage, new List<Page>(Host.PlatformModalStack)));
			}

			public void PageAttached()
			{
				PageAttachedBehavior?.Invoke();
				PageAttachedCount++;
			}

			public void Dispose()
			{
				DisposeCount++;
				DisposeBehavior?.Invoke();
			}
		}

		sealed class LifecycleRecordingModalNavigationPlatform : RecordingModalNavigationPlatform, IModalNavigationPlatformWithPushLifecycle
		{
			public LifecycleRecordingModalNavigationPlatform(IModalNavigationHost host) : base(host)
			{
			}

			public List<ModalNavigationPushAttempt> Attempts { get; } = new();

			public Task PushModalAsync(Page modal, bool animated, ModalNavigationPushAttempt attempt)
			{
				Attempts.Add(attempt);
				return base.PushModalAsync(modal, animated);
			}

			public List<(ModalNavigationPushAttempt Attempt, ModalNavigationPushOutcome Outcome)> Completed { get; } = new();
			public Action<ModalNavigationPushAttempt, ModalNavigationPushOutcome> CompletedBehavior { get; set; }

			public void OnModalPushCompleted(ModalNavigationPushAttempt attempt, ModalNavigationPushOutcome outcome)
			{
				Completed.Add((attempt, outcome));
				CompletedBehavior?.Invoke(attempt, outcome);
			}
		}
	}
}
