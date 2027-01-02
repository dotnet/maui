using System;
using Android.App;
using Android.Content;
using Android.Provider;
using AndroidX.Activity.Result;
using AndroidX.Activity.Result.Contract;
using Microsoft.Maui.Media;
using AndroidUri = Android.Net.Uri;
using JavaObject = Java.Lang.Object;

namespace Microsoft.Maui.ApplicationModel;

/// <summary>
/// Preserves the camera's returned video URI as well as the result code for capture recovery.
/// </summary>
internal class CaptureVideoForResult : ActivityForResultRequest<CaptureVideoResultContract, ActivityResult>
{
	static readonly Lazy<CaptureVideoForResult> LazyInstance = new(() => new CaptureVideoForResult());

	public static CaptureVideoForResult Instance => LazyInstance.Value;

	CaptureVideoForResult()
	{
	}

	protected override void OnActivityResultForActiveLaunch(ActivityResult result)
		=> MediaPickerRecoveryManager.RecordVideoCaptureCallbackResult(
			result.ResultCode == (int)Result.Ok, result.Data?.Data);

	protected override void OnActivityResultForOrphanedLaunch(ActivityResult result)
		=> MediaPickerRecoveryManager.RecoverOrphanedVideoCaptureResult(
			result.ResultCode == (int)Result.Ok, result.Data?.Data);
}

internal sealed class CaptureVideoResultContract : ActivityResultContract
{
	public override Intent CreateIntent(Context context, JavaObject input)
	{
		var intent = new Intent(MediaStore.ActionVideoCapture);
		intent.AddFlags(ActivityFlags.GrantReadUriPermission | ActivityFlags.GrantWriteUriPermission);

		// Some cameras cannot finalize an MP4 when given EXTRA_OUTPUT. Let the camera
		// own the output unless Android 12's pending MediaStore ownership requires it.
		if (input is AndroidUri outputUri && !outputUri.Equals(AndroidUri.Empty))
			intent.PutExtra(MediaStore.ExtraOutput, outputUri);

		return intent;
	}

	public override JavaObject ParseResult(int resultCode, Intent intent)
		=> new ActivityResult(resultCode, intent);
}
