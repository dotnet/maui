#nullable enable
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading;
using Java.Interop;
using Microsoft.Maui.Media;
using AndroidUri = Android.Net.Uri;

namespace Microsoft.Maui.ApplicationModel;

/// <summary>
/// Routes MediaPicker AndroidX activity results to the MediaPicker recovery implementation.
/// </summary>
/// <remarks>
/// The AndroidX contracts must be registered for every activity before it starts, so the activity-result
/// classes are always reachable. They only reference this dispatcher, never the recovery implementation.
/// The handler is discovered through the Android type map: MediaPicker code references the Java peer
/// registered as <see cref="RecoveryHookJniName"/>, which carries a
/// <see cref="MediaPickerActivityResultHandlerFactoryAttribute"/>. When the app does not use MediaPicker,
/// trimming removes the peer's type map entry, and with it the recovery, serialization and media-processing code.
/// </remarks>
internal static class MediaPickerActivityResults
{
	internal const string RecoveryHookJniName = "com/microsoft/maui/essentials/MediaPickerRecoveryHook";

	static readonly Lock Locker = new();
	static IMediaPickerActivityResultHandler? s_handler;
	static bool s_discoveryAttempted;

	internal static void SinglePickResult(AndroidUri? uri, bool isOrphaned)
	{
		if (GetHandler() is not { } handler)
			return;

		if (isOrphaned)
			handler.RecoverOrphanedSinglePickResult(uri);
		else
			handler.RecordSinglePickCallbackResult(uri);
	}

	internal static void MultiplePickResult(IReadOnlyList<AndroidUri> uris, bool isOrphaned)
	{
		if (GetHandler() is not { } handler)
			return;

		if (isOrphaned)
			handler.RecoverOrphanedMultiplePickResult(uris);
		else
			handler.RecordMultiplePickCallbackResult(uris);
	}

	internal static void CaptureResult(RecoveredMediaPickerResultKind kind, bool success, bool isOrphaned)
	{
		if (GetHandler() is not { } handler)
			return;

		if (isOrphaned)
			handler.RecoverOrphanedCaptureResult(kind, success);
		else
			handler.RecordCaptureCallbackResult(kind, success);
	}

	internal static bool IsHandlerInstalled
	{
		get
		{
			lock (Locker)
			{
				return s_handler is not null;
			}
		}
	}

	/// <summary>
	/// Installs the MediaPicker recovery handler if MediaPicker survived trimming.
	/// </summary>
	/// <remarks>
	/// Called before the MediaPicker contracts are registered for any activity, so before AndroidX can deliver a result.
	/// </remarks>
	internal static void InstallHandlerIfAvailable()
	{
		lock (Locker)
		{
			if (s_discoveryAttempted)
				return;

			s_discoveryAttempted = true;
			s_handler ??= DiscoverHandler();
		}
	}

	internal static void SetHandlerForTests(IMediaPickerActivityResultHandler? handler)
	{
		lock (Locker)
		{
			s_handler = handler;
			s_discoveryAttempted = true;
		}
	}

	/// <summary>
	/// Installs the handler declared by <paramref name="recoveryHookType"/> unless activity startup already did.
	/// </summary>
	internal static void EnsureHandlerInstalled(Type recoveryHookType)
	{
		lock (Locker)
		{
			s_handler ??= CreateHandler(recoveryHookType);
		}
	}

	internal static IMediaPickerActivityResultHandler? DiscoverHandler()
		=> JniEnvironment.Runtime.TypeManager.GetType(new JniTypeSignature(RecoveryHookJniName)) is { } recoveryHookType
			? CreateHandler(recoveryHookType)
			: null;

	static IMediaPickerActivityResultHandler? CreateHandler(Type recoveryHookType)
		=> recoveryHookType.GetCustomAttribute<MediaPickerActivityResultHandlerFactoryAttribute>()?.CreateHandler();

	static IMediaPickerActivityResultHandler? GetHandler()
	{
		lock (Locker)
		{
			// No handler means the app does not use MediaPicker, so there is no operation to record or recover.
			return s_handler;
		}
	}
}

/// <summary>
/// Creates the MediaPicker recovery handler for <see cref="MediaPickerActivityResults"/>.
/// </summary>
/// <remarks>
/// <see cref="CreateHandler"/> is abstract so that the recovery implementation is only compiled when
/// the derived attribute is kept, which happens only when its Java peer survives trimming.
/// </remarks>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
internal abstract class MediaPickerActivityResultHandlerFactoryAttribute : Attribute
{
	public abstract IMediaPickerActivityResultHandler CreateHandler();
}

internal interface IMediaPickerActivityResultHandler
{
	bool RecordSinglePickCallbackResult(AndroidUri? uri);
	void RecoverOrphanedSinglePickResult(AndroidUri? uri);
	bool RecordMultiplePickCallbackResult(IReadOnlyList<AndroidUri> uris);
	void RecoverOrphanedMultiplePickResult(IReadOnlyList<AndroidUri> uris);
	bool RecordCaptureCallbackResult(RecoveredMediaPickerResultKind kind, bool success);
	void RecoverOrphanedCaptureResult(RecoveredMediaPickerResultKind kind, bool success);
}
