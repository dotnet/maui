using System.Linq;
using System.Threading.Tasks;
using Android.Runtime;
using AndroidX.Fragment.App;
using Microsoft.Maui.Platform;
using Xunit;

namespace Microsoft.Maui.DeviceTests
{
	[Category(TestCategory.Application)]
	public class FragmentManagerExtensionsTests : TestBase
	{
		[Fact]
		public async Task DisposingPendingResumeRemovesLifecycleCallback()
		{
			await InvokeOnMainThreadAsync(() =>
			{
				var activity = (FragmentActivity)Microsoft.Maui.ApplicationModel.Platform.CurrentActivity;
				var manager = activity.SupportFragmentManager;
				using var managerClass = Java.Lang.Class.ForName("androidx.fragment.app.FragmentManager");
				using var stateField = managerClass.GetDeclaredField("mStateSaved");
				stateField.Accessible = true;
				var originalState = stateField.GetBoolean(manager);
				var before = CallbackCount(manager);

				try
				{
					// Exercise the pending-resume branch without stopping the test activity.
					stateField.SetBoolean(manager, true);
					Assert.True(manager.IsStateSaved);
					using (var pending = manager.RunOrWaitForResume(activity, _ => Assert.Fail("Must wait for resume.")))
					{
						Assert.NotNull(pending);
						Assert.Equal(before + 1, CallbackCount(manager));
					}

					Assert.Equal(before, CallbackCount(manager));
				}
				finally
				{
					stateField.SetBoolean(manager, originalState);
				}
			});
		}

		static int CallbackCount(FragmentManager manager)
		{
			using var managerClass = Java.Lang.Class.ForName("androidx.fragment.app.FragmentManager");
			using var dispatcherField = managerClass.GetDeclaredField("mLifecycleCallbacksDispatcher");
			dispatcherField.Accessible = true;
			using var dispatcher = dispatcherField.Get(manager);
			using var callbacksField = dispatcher.Class.GetDeclaredFields()
				.Single(field => field.Type?.Name == "java.util.concurrent.CopyOnWriteArrayList");
			callbacksField.Accessible = true;
			using var callbacks = callbacksField.Get(dispatcher).JavaCast<Java.Util.IList>();
			return callbacks.Size();
		}
	}
}
