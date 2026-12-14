#nullable enable
using System.Collections.Generic;
using Android.Content;
using Microsoft.Maui.ApplicationModel;
using Xunit;
using MauiPlatform = Microsoft.Maui.ApplicationModel.Platform;

namespace Microsoft.Maui.Essentials.DeviceTests
{
	public partial class AppActions_Tests
	{
		[Fact]
		public void LifecycleForwardingDoesNotCreateAppActions() => WithAppActions(null, () =>
		{
			MauiPlatform.OnNewIntent(CreateAppActionIntent("lifecycle"));
			MauiPlatform.OnResume();

			Assert.Null(AppActions.CurrentIfCreated);
		});

		[Fact]
		public void AppActionIntentRaisesActivatedOnceAfterAppActionsAreCreated() => WithAppActions(null, () =>
		{
			var activated = new List<string?>();
			AppActions.OnAppAction += OnAppAction;
			try
			{
				var intent = CreateAppActionIntent("created");

				MauiPlatform.OnNewIntent(intent);
				MauiPlatform.OnNewIntent(intent);

				Assert.Equal(new[] { "created" }, activated);
			}
			finally
			{
				AppActions.OnAppAction -= OnAppAction;
			}

			void OnAppAction(object? sender, AppActionEventArgs e) => activated.Add(e.AppAction.Id);
		});

		static Intent CreateAppActionIntent(string id)
		{
			var intent = new Intent(AppActionsImplementation.IntentAction);
			intent.PutExtra("EXTRA_XE_APP_ACTION_ID", id);
			intent.PutExtra("EXTRA_XE_APP_ACTION_TITLE", id);
			return intent;
		}

		static void WithAppActions(IAppActions? implementation, System.Action test)
		{
			var previous = AppActions.CurrentIfCreated;
			AppActions.SetCurrent(implementation);
			try
			{
				test();
			}
			finally
			{
				AppActions.SetCurrent(previous);
			}
		}
	}
}
