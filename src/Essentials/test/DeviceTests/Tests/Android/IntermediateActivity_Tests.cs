#nullable enable
using System;
using System.Threading.Tasks;
using Android.App;
using Android.Content;
using Android.OS;
using Android.Runtime;
using Microsoft.Maui.ApplicationModel;
using Xunit;
using MauiPlatform = Microsoft.Maui.ApplicationModel.Platform;

namespace Microsoft.Maui.Essentials.DeviceTests.Shared
{
	[Category("MediaPicker")]
	public class IntermediateActivity_Tests
	{
		[Fact]
		public Task StartingWithoutExtrasFinishesTheActivity() =>
			AssertFinishesWithoutCrashing(_ => { });

		[Fact]
		public Task StartingWithoutTheActualIntentFinishesTheActivity() =>
			AssertFinishesWithoutCrashing(intent =>
			{
				intent.PutExtra("guid", Guid.NewGuid().ToString());
				intent.PutExtra("request_code", 12345);
			});

		static async Task AssertFinishesWithoutCrashing(Action<Intent> addExtras)
		{
			var hostActivity = MauiPlatform.CurrentActivity
				?? throw new InvalidOperationException("The device-test host activity is unavailable.");
			var application = hostActivity.Application
				?? throw new InvalidOperationException("The Android application is unavailable.");

			var callbacks = new IntermediateActivityCallbacks();
			application.RegisterActivityLifecycleCallbacks(callbacks);

			// Android calls the activity's lifecycle methods, so an exception thrown there would crash the app instead of failing the test
			Exception? unhandledException = null;
			AndroidEnvironment.UnhandledExceptionRaiser += OnUnhandledException;

			try
			{
				await MainThread.InvokeOnMainThreadAsync(() =>
				{
					var intent = new Intent(hostActivity, typeof(IntermediateActivity));
					addExtras(intent);
					hostActivity.StartActivity(intent);
				});

				await Task.WhenAny(callbacks.Destroyed.Task, Task.Delay(TimeSpan.FromSeconds(15)));
			}
			finally
			{
				AndroidEnvironment.UnhandledExceptionRaiser -= OnUnhandledException;
				application.UnregisterActivityLifecycleCallbacks(callbacks);

				await MainThread.InvokeOnMainThreadAsync(() =>
				{
					if (callbacks.Activity is { IsDestroyed: false, IsFinishing: false } activity)
						activity.Finish();
				});
			}

			Assert.Null(unhandledException);
			Assert.True(callbacks.Destroyed.Task.IsCompleted, "The activity should finish itself");

			void OnUnhandledException(object? sender, RaiseThrowableEventArgs e)
			{
				unhandledException ??= e.Exception;
				e.Handled = true;
			}
		}

		class IntermediateActivityCallbacks : Java.Lang.Object, Application.IActivityLifecycleCallbacks
		{
			public Activity? Activity { get; private set; }

			public TaskCompletionSource Destroyed { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

			public void OnActivityCreated(Activity activity, Bundle? savedInstanceState)
			{
				if (activity is IntermediateActivity)
					Activity = activity;
			}

			public void OnActivityDestroyed(Activity activity)
			{
				if (activity is IntermediateActivity)
					Destroyed.TrySetResult();
			}

			public void OnActivityPaused(Activity activity)
			{
			}

			public void OnActivityResumed(Activity activity)
			{
			}

			public void OnActivitySaveInstanceState(Activity activity, Bundle outState)
			{
			}

			public void OnActivityStarted(Activity activity)
			{
			}

			public void OnActivityStopped(Activity activity)
			{
			}
		}
	}
}
