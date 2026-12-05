#nullable enable
using System;
using Android.Runtime;
using Microsoft.Maui.ApplicationModel;

namespace Microsoft.Maui.Media;

/// <summary>
/// Java peer whose Android type map entry tells activity startup that MediaPicker recovery is present.
/// </summary>
/// <remarks>
/// The type is never instantiated. Trimming keeps its type map entry only when MediaPicker code references it,
/// see <see cref="MediaPickerRecoveryManager.EnsureActivityResultHandlerInstalled"/>.
/// </remarks>
[Register(MediaPickerActivityResults.RecoveryHookJniName)]
[MediaPickerRecoveryHandlerFactory]
sealed class MediaPickerRecoveryHook : Java.Lang.Object
{
	MediaPickerRecoveryHook(IntPtr handle, JniHandleOwnership transfer)
		: base(handle, transfer)
	{
	}
}

[AttributeUsage(AttributeTargets.Class, Inherited = false)]
sealed class MediaPickerRecoveryHandlerFactoryAttribute : MediaPickerActivityResultHandlerFactoryAttribute
{
	public override IMediaPickerActivityResultHandler CreateHandler()
		=> new MediaPickerRecoveryManager.ActivityResultHandler();
}
