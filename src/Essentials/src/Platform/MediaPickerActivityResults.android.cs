#nullable enable
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using Android.App;
using Android.Content;
using Microsoft.Maui.Media;
using Microsoft.Maui.Storage;
using AndroidUri = Android.Net.Uri;

namespace Microsoft.Maui.ApplicationModel;

/// <summary>
/// Routes MediaPicker AndroidX activity results to the MediaPicker recovery handlers.
/// </summary>
/// <remarks>
/// The AndroidX contracts must be registered for every activity before it starts, but the recovery
/// implementation is only installed by <see cref="MediaPickerRecoveryManager"/>'s static constructor.
/// The activity-result classes therefore never reference the recovery implementation, so trimming
/// removes it, along with its serialization and media-processing code, when the app does not use MediaPicker.
/// An orphaned result that arrives after process recreation, before the app touches MediaPicker, is
/// stored durably as raw data and replayed when the handlers are installed.
/// </remarks>
internal static class MediaPickerActivityResults
{
	const string PreferencesFeatureName = "media_picker_pending_result";
	const string ResultTypeKey = "type";
	const string CaptureKindKey = "capture_kind";
	const string PayloadKey = "payload";
	const string SinglePickResultType = "single_pick";
	const string MultiplePickResultType = "multiple_pick";
	const string CaptureResultType = "capture";
	const char UriSeparator = '\n';

	static readonly Lock Locker = new();
	static IMediaPickerActivityResultHandler? s_handler;

	internal static void SinglePickResult(AndroidUri? uri, bool isOrphaned)
	{
		var handler = GetHandlerOrBuffer(
			isOrphaned,
			SinglePickResultType,
			null,
			uri is null || uri.Equals(AndroidUri.Empty) ? string.Empty : uri.ToString() ?? string.Empty);

		if (handler is null)
			return;

		if (isOrphaned)
			handler.RecoverOrphanedSinglePickResult(uri);
		else
			handler.RecordSinglePickCallbackResult(uri);
	}

	internal static void MultiplePickResult(IReadOnlyList<AndroidUri> uris, bool isOrphaned)
	{
		var handler = GetHandlerOrBuffer(
			isOrphaned,
			MultiplePickResultType,
			null,
			JoinUris(uris));

		if (handler is null)
			return;

		if (isOrphaned)
			handler.RecoverOrphanedMultiplePickResult(uris);
		else
			handler.RecordMultiplePickCallbackResult(uris);
	}

	internal static void CaptureResult(RecoveredMediaPickerResultKind kind, bool success, bool isOrphaned)
	{
		var handler = GetHandlerOrBuffer(
			isOrphaned,
			CaptureResultType,
			kind,
			success ? bool.TrueString : bool.FalseString);

		if (handler is null)
			return;

		if (isOrphaned)
			handler.RecoverOrphanedCaptureResult(kind, success);
		else
			handler.RecordCaptureCallbackResult(kind, success);
	}

	/// <summary>
	/// Installs the recovery handler and replays a buffered orphaned result, if any.
	/// </summary>
	internal static void Install(IMediaPickerActivityResultHandler handler)
	{
		ArgumentNullException.ThrowIfNull(handler);

		lock (Locker)
		{
			s_handler = handler;
		}

		ReplayBufferedResult(handler);
	}

	internal static void UninstallForTests()
	{
		lock (Locker)
		{
			s_handler = null;
		}
	}

	static IMediaPickerActivityResultHandler? GetHandlerOrBuffer(
		bool isOrphaned,
		string resultType,
		RecoveredMediaPickerResultKind? captureKind,
		string payload)
	{
		lock (Locker)
		{
			if (s_handler is not null)
				return s_handler;

			// An active launch is only started by MediaPicker code, which installs the handler first.
			// Without a handler there is no MediaPicker operation that the result could belong to.
			if (isOrphaned)
				WriteBufferedResult(resultType, captureKind, payload);

			return null;
		}
	}

	static void ReplayBufferedResult(IMediaPickerActivityResultHandler handler)
	{
		string? resultType;
		string? payload;
		int captureKind;

		try
		{
			using var preferences = GetSharedPreferences();
			resultType = preferences.GetString(ResultTypeKey, null);
			payload = preferences.GetString(PayloadKey, null);
			captureKind = preferences.GetInt(CaptureKindKey, -1);
		}
		catch (Exception ex)
		{
			Trace.WriteLine($"Unable to read the buffered MediaPicker activity result: {ex}");
			return;
		}

		if (resultType is null)
			return;

		try
		{
			switch (resultType)
			{
				case SinglePickResultType:
					handler.RecoverOrphanedSinglePickResult(string.IsNullOrEmpty(payload) ? null : AndroidUri.Parse(payload));
					break;
				case MultiplePickResultType:
					handler.RecoverOrphanedMultiplePickResult(SplitUris(payload));
					break;
				case CaptureResultType when captureKind >= 0:
					handler.RecoverOrphanedCaptureResult((RecoveredMediaPickerResultKind)captureKind, payload == bool.TrueString);
					break;
			}
		}
		catch (Exception ex)
		{
			Trace.WriteLine($"Unable to replay the buffered MediaPicker activity result: {ex}");
		}
		finally
		{
			ClearBufferedResult();
		}
	}

	static void WriteBufferedResult(string resultType, RecoveredMediaPickerResultKind? captureKind, string payload)
	{
		try
		{
			using var preferences = GetSharedPreferences();
			using var editor = preferences.Edit() ??
				throw new InvalidOperationException("Unable to edit the MediaPicker pending result preferences.");

			// MediaPicker allows a single active operation, so the latest orphaned result replaces any older one.
			editor.Clear();
			editor.PutString(ResultTypeKey, resultType);
			editor.PutString(PayloadKey, payload);
			if (captureKind is { } kind)
				editor.PutInt(CaptureKindKey, (int)kind);
			editor.Apply();
		}
		catch (Exception ex)
		{
			Trace.WriteLine($"Unable to buffer the MediaPicker activity result: {ex}");
		}
	}

	internal static void ClearBufferedResult()
	{
		try
		{
			using var preferences = GetSharedPreferences();
			using var editor = preferences.Edit() ??
				throw new InvalidOperationException("Unable to edit the MediaPicker pending result preferences.");
			editor.Clear();
			editor.Apply();
		}
		catch (Exception ex)
		{
			Trace.WriteLine($"Unable to clear the buffered MediaPicker activity result: {ex}");
		}
	}

	static ISharedPreferences GetSharedPreferences()
	{
		var context = Application.Context;
		var packageName = context.PackageName ??
			throw new InvalidOperationException("The Android application package name is unavailable.");
		var name = Preferences.GetPrivatePreferencesSharedName(packageName, PreferencesFeatureName);

		return context.GetSharedPreferences(name, FileCreationMode.Private) ??
			throw new InvalidOperationException("Unable to open the MediaPicker pending result preferences.");
	}

	static string JoinUris(IReadOnlyList<AndroidUri> uris)
	{
		var values = new string?[uris.Count];
		for (var i = 0; i < uris.Count; i++)
			values[i] = uris[i].ToString();

		return string.Join(UriSeparator, values);
	}

	static IReadOnlyList<AndroidUri> SplitUris(string? payload)
	{
		if (string.IsNullOrEmpty(payload))
			return Array.Empty<AndroidUri>();

		var values = payload.Split(UriSeparator, StringSplitOptions.RemoveEmptyEntries);
		var uris = new List<AndroidUri>(values.Length);
		foreach (var value in values)
		{
			if (AndroidUri.Parse(value) is { } uri)
				uris.Add(uri);
		}

		return uris;
	}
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
