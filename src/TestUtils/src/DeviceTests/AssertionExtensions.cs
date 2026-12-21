using System;
#if ANDROID
using System.Diagnostics;
#endif
using System.Linq;
using System.Net.Http;
using System.Reflection.Metadata;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui.Dispatching;
using Microsoft.Maui.Platform;
using Xunit;
using Xunit.Sdk;
using static Microsoft.Maui.DeviceTests.AssertHelpers;

namespace Microsoft.Maui.DeviceTests
{
	public static partial class AssertionExtensions
	{
		public static async Task Collect()
		{
			await Task.Yield();
			GC.Collect();
			GC.WaitForPendingFinalizers();
			GC.Collect(2, GCCollectionMode.Forced, true);
			GC.WaitForPendingFinalizers();
			GC.Collect(2, GCCollectionMode.Forced, true);
			await Task.Yield();
#if IOS || MACCATALYST
			// A finalized wrapper releases its native peer on the main thread (NSObject_Disposer), and a
			// released view hands its layer to the pending Core Animation transaction, which frees it only
			// when it commits. Each of those is what lets the next object in a native retain chain (a view's
			// layer, the layer's sublayers) become collectable. Let the drain run and commit the transaction
			// before the caller collects again: queued the same way the disposer queues itself, so it lands
			// after the drain. Without this, on iOS 17 the collection loop outruns the commit and reports a
			// leak that is only a pending release.
			var drained = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			Foundation.NSRunLoop.Main.BeginInvokeOnMainThread(() =>
			{
				CoreAnimation.CATransaction.Flush();
				drained.TrySetResult();
			});
			await drained.Task;
#elif WINDOWS
			// WinRT finalization can queue native release onto the owning UI thread.
			var queue = await Microsoft.Maui.ApplicationModel.MainThread.InvokeOnMainThreadAsync(
				Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread);
			var drained = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			if (queue is null || !queue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () => drained.TrySetResult()))
				throw new InvalidOperationException("Unable to drain the Windows UI queue after collection.");
			await drained.Task.WaitAsync(TimeSpan.FromSeconds(30));
#endif
#if ANDROID
			// On CoreCLR the GC bridge and the Java-side release of collected peers run asynchronously
			// after the collection (dotnet/android#12861), so neither WaitForPendingFinalizers nor waiting
			// for the bridge generation to advance is enough: views released by the bridge only become
			// collectable a little later. Give that release time before the caller collects again.
			// Mono processes the bridge synchronously during the GC.
			if (Type.GetType("Mono.Runtime") is null)
			{
				await Task.Delay(100);
			}
#endif
		}


		public static async Task<bool> WaitForCollect(this WeakReference reference)
		{
#if ANDROID
			return await WaitForAndroidCollection(() => reference.IsAlive);
#else
			for (int i = 0; i < 40 && reference.IsAlive; i++)
			{
				await Collect();
			}

			return reference.IsAlive;
#endif
		}

		public static async Task<bool> WaitForCollect(this WeakReference<object> reference)
		{
#if ANDROID
			return await WaitForAndroidCollection(() => reference.TryGetTarget(out _));
#else
			for (int i = 0; i < 40 && reference.TryGetTarget(out _); i++)
			{
				await Collect();
			}

			return reference.TryGetTarget(out _);
#endif
		}

#if ANDROID
		static async Task<bool> WaitForAndroidCollection(Func<bool> isAlive)
		{
			// Java-side release can finish after managed finalization.
			var stopwatch = Stopwatch.StartNew();
			while (isAlive() && stopwatch.Elapsed < TimeSpan.FromSeconds(10))
			{
				await Collect();
				if (isAlive())
					await Task.Delay(10);
			}

			return isAlive();
		}
#endif

		public static async Task<bool> WaitForCollect(params WeakReference[] references)
		{
			foreach (var reference in references)
			{
				Assert.NotNull(reference);
				await reference.WaitForCollect();
			}

			return references.All(reference => !reference.IsAlive);
		}

		public static async Task WaitForGC(params WeakReference[] references)
		{
			Assert.NotEmpty(references);

			var collectResult = await WaitForCollect(references);

			Assert.True(collectResult, $"Expected all references to be collected, but some are still alive. {ListLivingReferences(references)}");
		}

		static string ListLivingReferences(WeakReference[] references)
		{
			StringBuilder stringBuilder = new StringBuilder();

			foreach (var weakReference in references)
			{
				if (weakReference.IsAlive && weakReference.Target is object x)
				{
					stringBuilder.Append($"Reference to {x.GetType()} is still alive.\n");
				}
			}

			return stringBuilder.ToString();
		}

		public static void AssertHasFlag(this Enum self, Enum flag)
		{
			var hasFlag = self.HasFlag(flag);

			if (!hasFlag)
				throw ContainsException.ForSetItemNotFound(flag.ToString(), self.ToString());
		}

		public static void CloseEnough(double expected, double actual, double epsilon = 0.2, string? message = null)
		{
			if (!String.IsNullOrWhiteSpace(message))
				message = " " + message;

			var diff = Math.Abs(expected - actual);
			Assert.True(diff <= epsilon, $"Expected: {expected}. Actual: {actual}. Diff: {diff} Epsilon: {epsilon}.{message}");
		}

		public static Task AssertHasContainer(this IView view, bool expectation)
		{
			// On Windows the `Parent` of an element only initializes when the view is added
			// to the Visual Tree
			var platformViewHandler = (IPlatformViewHandler)view.Handler!;
			var platformView = platformViewHandler.PlatformView!;
			var mauiContext = platformViewHandler.MauiContext ?? throw new InvalidOperationException("MauiContext cannot be null here");
			var dispatcher = mauiContext.GetDispatcher();

#if WINDOWS
			return dispatcher.DispatchAsync(async () =>
			{
				if (platformView.XamlRoot is null)
				{
					if (!expectation)
						await AttachAndRun(platformView, RunAssertions, mauiContext);
					else
						await AttachAndRun(platformViewHandler.ContainerView!, RunAssertions, mauiContext);
				}
				else
					RunAssertions();
			});

#else
			return dispatcher.DispatchAsync(RunAssertions);
#endif
			void RunAssertions()
			{
				Assert.Equal(expectation, view.Handler?.HasContainer ?? false);
				Assert.Equal(expectation, view.Handler?.ContainerView is not null);
				var parentView = platformView?.GetParent();
#if IOS || MACCATALYST
				if (expectation)
				{
					var wrapper = Assert.IsAssignableFrom<WrapperView>(platformViewHandler.ContainerView);
					Assert.Same(wrapper.HostedViewParent, parentView);
					return;
				}
#endif
				Assert.Equal(expectation, parentView is WrapperView);
			}
		}

		public static Task AttachAndRun<THandler>(this IView view, Action<THandler> action, IMauiContext mauiContext, Func<IView, Task<THandler>> createHandler)
		where THandler : IPlatformViewHandler =>
			view.AttachAndRun<bool, THandler>((handler) =>
			{
				action(handler);
				return Task.FromResult(true);
			}, mauiContext, createHandler);

		public static Task AttachAndRun<THandler>(this IView view, Func<THandler, Task> action, IMauiContext mauiContext, Func<IView, Task<THandler>> createHandler)
			where THandler : IPlatformViewHandler =>
				view.AttachAndRun<bool, THandler>(async (handler) =>
				{
					await action(handler);
					return true;
				}, mauiContext, createHandler);

		public static Task<T> AttachAndRun<T, THandler>(this IView view, Func<THandler, T> action, IMauiContext mauiContext, Func<IView, Task<THandler>> createHandler)
			where THandler : IPlatformViewHandler
		{
			Func<THandler, Task<T>> boop = (handler) =>
			{
				return Task.FromResult(action.Invoke(handler));
			};

			return view.AttachAndRun<T, THandler>(boop, mauiContext, createHandler);
		}

		public static Task<T> AttachAndRun<T, THandler>(this IView view, Func<THandler, Task<T>> action, IMauiContext mauiContext, Func<IView, Task<THandler>> createHandler)
			where THandler : IPlatformViewHandler
		{
			var dispatcher = mauiContext.GetDispatcher();

			if (dispatcher.IsDispatchRequired)
				return dispatcher.DispatchAsync(Run);

			return Run();

			async Task<T> Run()
			{
				var handler = await createHandler(view);
#if WINDOWS
				return await view.ToPlatform(mauiContext).AttachAndRun<T>((window) => action(handler), mauiContext);
#else
				return await view.ToPlatform().AttachAndRun(() => action(handler));
#endif
			}
		}

		public static Task WaitForKeyboardToShow(this IView view, int timeout = 1000)
		{
			return view.ToPlatform().WaitForKeyboardToShow(timeout);
		}

		public static Task WaitForKeyboardToHide(this IView view, int timeout = 1000) =>
			view.ToPlatform().WaitForKeyboardToHide(timeout);

		/// <summary>
		/// Shane: I haven't fully tested this API. I was trying to use this to send "ReturnType"
		/// and then found the correct API. But, I figured this would be useful to have so I left it here
		/// so a future tester can hopefully use it and be successful!
		/// </summary>
		/// <param name="view"></param>
		/// <param name="value"></param>
		/// <param name="timeout"></param>
		/// <returns></returns>
		public static Task SendValueToKeyboard(this IView view, char value, int timeout = 1000) =>
			view.ToPlatform().SendValueToKeyboard(value, timeout);

		public static Task SendKeyboardReturnType(this IView view, ReturnType returnType, int timeout = 1000) =>
			view.ToPlatform().SendKeyboardReturnType(returnType, timeout);

		public static Task ShowKeyboardForView(this IView view, int timeout = 1000, string? message = null)
		{
			try
			{
				return view.ToPlatform().ShowKeyboardForView(timeout);
			}
			catch (Exception ex)
			{
				if (!string.IsNullOrEmpty(message))
					throw new Exception(message, ex);
				else
					throw;
			}
		}

		public static Task HideKeyboardForView(this IView view, int timeout = 1000, string? message = null) =>
			view.ToPlatform().HideKeyboardForView(timeout, message);

		public static Task WaitForUnFocused(this IView view, int timeout = 1000) =>
			view.ToPlatform().WaitForUnFocused(timeout);

		public static Task WaitForFocused(this IView view, int timeout = 1000) =>
			view.ToPlatform().WaitForFocused(timeout);

		public static Task FocusView(this IView view, int timeout = 1000) =>
			view.ToPlatform().FocusView(timeout);

		public static bool IsAccessibilityElement(this IView view) =>
			(view.Handler as IPlatformViewHandler)?.PlatformView?.IsAccessibilityElement() == true;

		public static bool IsExcludedWithChildren(this IView view) =>
			(view.Handler as IPlatformViewHandler)?.PlatformView?.IsExcludedWithChildren() == true;

		public static IDisposable OnUnloaded(this IElement element, Action action)
		{
			if (element.Handler is IPlatformViewHandler platformViewHandler &&
				platformViewHandler.PlatformView is not null)
			{
				return platformViewHandler.PlatformView.OnUnloaded(action);
			}

			throw new InvalidOperationException("Handler is not set on element");
		}

		public static IDisposable OnLoaded(this IElement element, Action action)
		{
			if (element.Handler is IPlatformViewHandler platformViewHandler &&
				platformViewHandler.PlatformView is not null)
			{
				return platformViewHandler.PlatformView.OnLoaded(action);
			}

			throw new InvalidOperationException("Handler is not set on element");
		}

		public static bool IsLoadedOnPlatform(this IElement element)
		{
			if (element.Handler is not IPlatformViewHandler pvh)
				return false;

			return pvh.PlatformView?.IsLoaded() == true;
		}

		public static async Task AssertEventually(this Func<bool> assertion, int timeout = 1000, int interval = 100, string message = "Assertion timed out")
		{
			do
			{
				if (assertion())
				{
					return;
				}

				await Task.Delay(interval);
				timeout -= interval;

			}
			while (timeout >= 0);

			if (!assertion())
			{
				throw new XunitException(message);
			}
		}

		public static async Task AssertEventuallyAsync(this Func<Task<bool>> assertion, int timeout = 1000, int interval = 100, string message = "Assertion timed out")
		{
			do
			{
				if (await assertion())
				{
					return;
				}

				await Task.Delay(interval);
				timeout -= interval;

			}
			while (timeout >= 0);

			if (!await assertion())
			{
				throw new XunitException(message);
			}
		}
		// Add these methods to AssertionExtensions class
		/// <summary>
		/// Checks if internet connection is available by making an HTTP request
		/// </summary>
		/// <returns>True if internet connection is available</returns>
		public static async Task<bool> HasInternetConnection()
		{
			try
			{
				using var httpClient = new HttpClient();
				httpClient.Timeout = TimeSpan.FromSeconds(5);
				using var response = await httpClient.GetAsync("https://1.1.1.1");
				return response.IsSuccessStatusCode;
			}
			catch
			{
				return false;
			}
		}

		/// <summary>
		/// Skips the current test if no internet connection is available
		/// </summary>
		/// <param name="message">Custom message to display when skipping the test</param>
		/// <returns>True if test should be skipped (no internet), false if test can continue</returns>
		public static async Task<bool> SkipTestIfNoInternetConnection(string message = "Test requires internet connection")
		{
			if (!await HasInternetConnection())
			{
				Assert.True(true, $"TEST SKIPPED: {message}");
				return true; // Test should be skipped
			}
			return false; // Test can proceed
		}
	}
}
