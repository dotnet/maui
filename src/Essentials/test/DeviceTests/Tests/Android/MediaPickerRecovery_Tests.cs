using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Android.App;
using Android.Content;
using AndroidX.Activity;
using AndroidX.Activity.Result;
using AndroidX.Activity.Result.Contract;
using AndroidX.Core.App;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Media;
using Microsoft.Maui.Storage;
using Xunit;
using static AndroidX.Activity.Result.Contract.ActivityResultContracts;
using ABitmap = Android.Graphics.Bitmap;
using AColor = Android.Graphics.Color;
using AndroidUri = Android.Net.Uri;
using JavaBoolean = Java.Lang.Boolean;
using JavaList = Android.Runtime.JavaList;
using JavaObject = Java.Lang.Object;

namespace Microsoft.Maui.Essentials.DeviceTests.Shared
{
	[Category("MediaPicker")]
	[Collection(Microsoft.Maui.Essentials.DeviceTests.EssentialsStaticStateCollection.Name)]
	public class MediaPickerRecovery_Tests : IDisposable
	{
		const string ActiveOperationPreferenceKey = "active_operation";
		const string RecoveredResultsPreferenceKey = "recovered_results";
		static string RecoveryPreferencesSharedName => MediaPickerRecoveryStore.PreferencesSharedName;
		readonly List<string> externalMediaFiles = new();

		// These tests drive the recovery manager and AndroidX callback wrappers directly.
		// They avoid launching real camera/picker apps while still preserving the important
		// process-recreation shape: preference-backed state survives, in-process launch state does not.
		public MediaPickerRecovery_Tests()
			=> ResetRecoveryState();

		public void Dispose()
		{
			try
			{
				ResetRecoveryState();
			}
			finally
			{
				foreach (var path in externalMediaFiles)
					File.Delete(path);
			}
		}

		[Fact]
		public void Activity_State_Manager_Registers_All_MediaPicker_Launchers()
		{
			var capturePhotoRegistrations = 0;
			var captureVideoRegistrations = 0;
			var pickVisualMediaRegistrations = 0;
			var pickMultipleVisualMediaRegistrations = 0;

			// MediaPicker launchers must be registered unconditionally so AndroidX can replay a
			// pending picker or capture result after activity or process recreation.
			ActivityStateManagerImplementation.RegisterActivityResultLaunchers(
				() => capturePhotoRegistrations++,
				() => captureVideoRegistrations++,
				() => pickVisualMediaRegistrations++,
				() => pickMultipleVisualMediaRegistrations++);

			Assert.Equal(1, capturePhotoRegistrations);
			Assert.Equal(1, captureVideoRegistrations);
			Assert.Equal(1, pickVisualMediaRegistrations);
			Assert.Equal(1, pickMultipleVisualMediaRegistrations);
		}

		[Fact]
		public void Recovery_Preferences_Namespace_Uses_Android_App_Package()
		{
			var originalAppInfo = AppInfo.Current;
			var expected = Preferences.GetPrivatePreferencesSharedName(
				Assert.IsType<string>(Application.Context.PackageName),
				"media_picker");

			try
			{
				AppInfo.SetCurrent(new StubAppInfo("first.package"));
				Assert.Equal(expected, MediaPickerRecoveryStore.PreferencesSharedName);

				AppInfo.SetCurrent(new StubAppInfo("second.package"));
				Assert.Equal(expected, MediaPickerRecoveryStore.PreferencesSharedName);
			}
			finally
			{
				AppInfo.SetCurrent(originalAppInfo);
			}
		}

		[Fact]
		public void Recovery_Preferences_Bypass_Bridged_Preferences_Facade()
		{
			var originalPreferences = Preferences.Default;
			var bridgedPreferences = new RecordingPreferences();

			try
			{
				Preferences.SetDefault(bridgedPreferences);
				MediaPickerRecoveryStore.WriteRecoveredResults([
					new RecoveredMediaPickerRecord(
						"durable",
						RecoveredMediaPickerResultKind.CapturePhoto,
						["durable.jpg"])
				]);

				var record = Assert.Single(MediaPickerRecoveryStore.ReadRecoveredResults());

				Assert.Equal("durable", record.Id);
				Assert.Equal(0, bridgedPreferences.AccessCount);
			}
			finally
			{
				Preferences.SetDefault(originalPreferences);
			}
		}

		[Fact]
		public async Task Recovered_Results_Are_NonConsuming_And_Clear_By_Id()
		{
			var capturePath = CreateNonEmptyMediaFile(FileExtensions.Jpg);

			var pendingCapture = MediaPickerRecoveryManager.BeginOperation(
				RecoveredMediaPickerResultKind.CapturePhoto,
				[capturePath],
				PersistedPhotoProcessingOptions.Default);

			SimulateProcessRecreation();
			await MediaPickerRecoveryManager.RecoverOrphanedCaptureResultAsync(RecoveredMediaPickerResultKind.CapturePhoto, true);

			Assert.Null(GetActiveOperation());

			var firstRead = await MediaPicker.GetRecoveredMediaPickerResultsAsync();
			var secondRead = await MediaPicker.GetRecoveredMediaPickerResultsAsync();

			var result = Assert.Single(firstRead);
			Assert.Single(secondRead);
			Assert.Equal(pendingCapture.Id, result.Id);
			Assert.Equal(capturePath, GetSingleRecoveredFile(result).FullPath);
			Assert.StartsWith("image/", GetSingleRecoveredFile(result).ContentType, StringComparison.OrdinalIgnoreCase);

			await MediaPicker.ClearRecoveredMediaPickerResultAsync(result.Id);

			Assert.Empty(await MediaPicker.GetRecoveredMediaPickerResultsAsync());
		}

		[Fact]
		public async Task Recovered_Results_Public_Read_Prunes_Record_With_Missing_File()
		{
			var missingPath = CreateMissingMediaFilePath(FileExtensions.Jpg);
			MediaPickerRecoveryStore.WriteRecoveredResults([
				new RecoveredMediaPickerRecord("missing", RecoveredMediaPickerResultKind.CapturePhoto, [missingPath])
			]);

			var results = await MediaPicker.GetRecoveredMediaPickerResultsAsync();

			Assert.Empty(results);
			Assert.Empty(MediaPickerRecoveryStore.ReadRecoveredResults());
			Assert.Null(Preferences.Get(RecoveredResultsPreferenceKey, null, RecoveryPreferencesSharedName));
		}

		[Fact]
		public async Task Recovered_Results_Public_Read_Prunes_Missing_File_Paths_From_Record()
		{
			var availablePath = CreateNonEmptyMediaFile(FileExtensions.Jpg);
			var missingPath = CreateMissingMediaFilePath(FileExtensions.Jpg);
			MediaPickerRecoveryStore.WriteRecoveredResults([
				new RecoveredMediaPickerRecord(
					"partial",
					RecoveredMediaPickerResultKind.PickPhotos,
					[missingPath, availablePath])
			]);

			var results = await MediaPicker.GetRecoveredMediaPickerResultsAsync();

			var result = Assert.Single(results);
			Assert.Equal("partial", result.Id);
			Assert.Equal(availablePath, GetSingleRecoveredFile(result).FullPath);

			var storedResult = Assert.Single(MediaPickerRecoveryStore.ReadRecoveredResults());
			Assert.Equal("partial", storedResult.Id);
			Assert.Equal(availablePath, Assert.Single(storedResult.FilePaths));
		}

		[Fact]
		public async Task Recovered_Results_Public_Read_Caps_Stored_Records_To_Newest()
		{
			var records = Enumerable.Range(0, MediaPickerRecoveryManager.MaxRecoveredResultCount + 3)
				.Select(index => new RecoveredMediaPickerRecord(
					$"result-{index}",
					RecoveredMediaPickerResultKind.CaptureVideo,
					[CreateNonEmptyMediaFile(FileExtensions.Mp4)]))
				.ToList();
			MediaPickerRecoveryStore.WriteRecoveredResults(records);

			var results = await MediaPicker.GetRecoveredMediaPickerResultsAsync();

			var expectedIds = records
				.Skip(3)
				.Select(record => record.Id)
				.ToArray();
			Assert.Equal(expectedIds, results.Select(result => result.Id).ToArray());
			Assert.Equal(expectedIds, MediaPickerRecoveryStore.ReadRecoveredResults().Select(result => result.Id).ToArray());
		}

		[Fact]
		public async Task Recovered_Result_Publish_Caps_Stored_Records_To_Newest()
		{
			var existingRecords = Enumerable.Range(0, MediaPickerRecoveryManager.MaxRecoveredResultCount)
				.Select(index => new RecoveredMediaPickerRecord(
					$"existing-{index}",
					RecoveredMediaPickerResultKind.CaptureVideo,
					[CreateNonEmptyMediaFile(FileExtensions.Mp4)]))
				.ToList();
			MediaPickerRecoveryStore.WriteRecoveredResults(existingRecords);

			var capturePath = CreateNonEmptyMediaFile(FileExtensions.Jpg);
			var pendingCapture = MediaPickerRecoveryManager.BeginOperation(
				RecoveredMediaPickerResultKind.CapturePhoto,
				[capturePath],
				PersistedPhotoProcessingOptions.Default);

			MediaPickerRecoveryManager.RecordCaptureCallbackResult(RecoveredMediaPickerResultKind.CapturePhoto, true);
			SimulateProcessRecreation();

			var results = await MediaPicker.GetRecoveredMediaPickerResultsAsync();

			Assert.Equal(MediaPickerRecoveryManager.MaxRecoveredResultCount, results.Count);
			Assert.DoesNotContain(results, result => result.Id == existingRecords[0].Id);
			Assert.Equal(pendingCapture.Id, results[results.Count - 1].Id);

			var storedResults = MediaPickerRecoveryStore.ReadRecoveredResults();
			Assert.Equal(MediaPickerRecoveryManager.MaxRecoveredResultCount, storedResults.Count);
			Assert.DoesNotContain(storedResults, result => result.Id == existingRecords[0].Id);
			Assert.Equal(pendingCapture.Id, storedResults[storedResults.Count - 1].Id);
		}

		[Fact]
		public async Task Canceled_Capture_Clears_Active_State_Without_Recovered_Result()
		{
			var capturePath = CreateNonEmptyMediaFile(FileExtensions.Mp4);

			MediaPickerRecoveryManager.BeginOperation(
				RecoveredMediaPickerResultKind.CaptureVideo,
				[capturePath],
				PersistedPhotoProcessingOptions.Default);

			SimulateProcessRecreation();
			await MediaPickerRecoveryManager.RecoverOrphanedCaptureResultAsync(RecoveredMediaPickerResultKind.CaptureVideo, false);

			Assert.Null(GetActiveOperation());
			Assert.Empty(await MediaPicker.GetRecoveredMediaPickerResultsAsync());
		}

		[Fact]
		public async Task Missing_Output_File_Clears_Active_State_Without_Recovered_Result()
		{
			var capturePath = CreateMissingMediaFilePath(FileExtensions.Jpg);

			MediaPickerRecoveryManager.BeginOperation(
				RecoveredMediaPickerResultKind.CapturePhoto,
				[capturePath],
				PersistedPhotoProcessingOptions.Default);

			SimulateProcessRecreation();
			await MediaPickerRecoveryManager.RecoverOrphanedCaptureResultAsync(RecoveredMediaPickerResultKind.CapturePhoto, true);

			Assert.Null(GetActiveOperation());
			Assert.Empty(await MediaPicker.GetRecoveredMediaPickerResultsAsync());
		}

		[Fact]
		public async Task Wait_For_Recovered_Results_Returns_Existing_Result()
		{
			var capturePath = CreateNonEmptyMediaFile(FileExtensions.Jpg);
			using var cancellationTokenSource = new CancellationTokenSource();

			var pendingCapture = MediaPickerRecoveryManager.BeginOperation(
				RecoveredMediaPickerResultKind.CapturePhoto,
				[capturePath],
				PersistedPhotoProcessingOptions.Default);

			SimulateProcessRecreation();
			await MediaPickerRecoveryManager.RecoverOrphanedCaptureResultAsync(RecoveredMediaPickerResultKind.CapturePhoto, true);

			var results = await MediaPicker.WaitForRecoveredMediaPickerResultsAsync(cancellationTokenSource.Token);

			var result = Assert.Single(results);
			Assert.Equal(pendingCapture.Id, result.Id);
			Assert.Equal(capturePath, GetSingleRecoveredFile(result).FullPath);
		}

		[Fact]
		public async Task Wait_For_Recovered_Results_Completes_When_Capture_Is_Recovered()
		{
			var capturePath = CreateNonEmptyMediaFile(FileExtensions.Jpg);
			using var cancellationTokenSource = new CancellationTokenSource();

			var waitTask = MediaPicker.WaitForRecoveredMediaPickerResultsAsync(cancellationTokenSource.Token);

			Assert.False(waitTask.IsCompleted);
			Assert.Equal(1, GetPendingWaiterCount());

			var pendingCapture = MediaPickerRecoveryManager.BeginOperation(
				RecoveredMediaPickerResultKind.CapturePhoto,
				[capturePath],
				PersistedPhotoProcessingOptions.Default);

			SimulateProcessRecreation();
			await MediaPickerRecoveryManager.RecoverOrphanedCaptureResultAsync(RecoveredMediaPickerResultKind.CapturePhoto, true);

			var results = await WaitForCompletion(waitTask);
			var result = Assert.Single(results);
			Assert.Equal(pendingCapture.Id, result.Id);
			Assert.Equal(capturePath, GetSingleRecoveredFile(result).FullPath);
			Assert.Equal(0, GetPendingWaiterCount());
		}

		[Fact]
		public async Task Wait_For_Recovered_Results_Completes_Empty_When_Capture_Is_Canceled()
		{
			var capturePath = CreateNonEmptyMediaFile(FileExtensions.Mp4);
			using var cancellationTokenSource = new CancellationTokenSource();

			var waitTask = MediaPicker.WaitForRecoveredMediaPickerResultsAsync(cancellationTokenSource.Token);

			MediaPickerRecoveryManager.BeginOperation(
				RecoveredMediaPickerResultKind.CaptureVideo,
				[capturePath],
				PersistedPhotoProcessingOptions.Default);

			SimulateProcessRecreation();
			await MediaPickerRecoveryManager.RecoverOrphanedCaptureResultAsync(RecoveredMediaPickerResultKind.CaptureVideo, false);

			Assert.Empty(await WaitForCompletion(waitTask));
			Assert.Equal(0, GetPendingWaiterCount());
		}

		[Fact]
		public async Task Wait_For_Recovered_Results_Completes_Empty_When_Output_File_Is_Missing()
		{
			var capturePath = CreateMissingMediaFilePath(FileExtensions.Jpg);
			using var cancellationTokenSource = new CancellationTokenSource();

			var waitTask = MediaPicker.WaitForRecoveredMediaPickerResultsAsync(cancellationTokenSource.Token);

			MediaPickerRecoveryManager.BeginOperation(
				RecoveredMediaPickerResultKind.CapturePhoto,
				[capturePath],
				PersistedPhotoProcessingOptions.Default);

			SimulateProcessRecreation();
			await MediaPickerRecoveryManager.RecoverOrphanedCaptureResultAsync(RecoveredMediaPickerResultKind.CapturePhoto, true);

			Assert.Empty(await WaitForCompletion(waitTask));
			Assert.Equal(0, GetPendingWaiterCount());
		}

		[Fact]
		public async Task Wait_For_Recovered_Results_Can_Be_Canceled()
		{
			using var cancellationTokenSource = new CancellationTokenSource();

			var waitTask = MediaPicker.WaitForRecoveredMediaPickerResultsAsync(cancellationTokenSource.Token);

			Assert.False(waitTask.IsCompleted);
			Assert.Equal(1, GetPendingWaiterCount());

			await cancellationTokenSource.CancelAsync();

			await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waitTask);
			Assert.Equal(0, GetPendingWaiterCount());
		}

		[Fact]
		public async Task Wait_For_Recovered_Results_Throws_When_Token_Is_Already_Canceled()
		{
			using var cancellationTokenSource = new CancellationTokenSource();
			await cancellationTokenSource.CancelAsync();

			await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
				MediaPicker.WaitForRecoveredMediaPickerResultsAsync(cancellationTokenSource.Token));

			Assert.Equal(0, GetPendingWaiterCount());
		}

		[Fact]
		public async Task Wait_For_Recovered_Results_Requires_Cancellable_Token()
		{
			var exception = await Assert.ThrowsAsync<ArgumentException>(() =>
				MediaPicker.WaitForRecoveredMediaPickerResultsAsync(CancellationToken.None));

			Assert.Equal("cancellationToken", exception.ParamName);
			Assert.Equal(0, GetPendingWaiterCount());

			var capturePath = CreateNonEmptyMediaFile(FileExtensions.Jpg);
			MediaPickerRecoveryStore.WriteRecoveredResults([
				new RecoveredMediaPickerRecord("queued", RecoveredMediaPickerResultKind.CapturePhoto, [capturePath])
			]);

			exception = await Assert.ThrowsAsync<ArgumentException>(() =>
				MediaPicker.WaitForRecoveredMediaPickerResultsAsync(CancellationToken.None));

			Assert.Equal("cancellationToken", exception.ParamName);
			Assert.Equal(0, GetPendingWaiterCount());
			Assert.Equal("queued", Assert.Single(MediaPickerRecoveryStore.ReadRecoveredResults()).Id);
		}

		[Fact]
		public async Task Recovery_Waiter_Result_Before_Registration_Disposes_Late_Registration()
		{
			using var cancellationTokenSource = new CancellationTokenSource();
			var callbackCount = 0;
			var waiter = new MediaPickerRecoveryWaiter(cancellationTokenSource.Token);

			waiter.TrySetResult(Array.Empty<RecoveredMediaPickerResult>());
			waiter.SetCancellationRegistration(cancellationTokenSource.Token.Register(
				() => Interlocked.Increment(ref callbackCount)));

			Assert.Empty(await WaitForCompletion(waiter.Task));
			await cancellationTokenSource.CancelAsync();

			Assert.Equal(0, Volatile.Read(ref callbackCount));
		}

		[Fact]
		public async Task Recovery_Waiter_Cancel_Before_Registration_Disposes_Late_Registration()
		{
			using var cancellationTokenSource = new CancellationTokenSource();
			var callbackCount = 0;
			var waiter = new MediaPickerRecoveryWaiter(cancellationTokenSource.Token);

			waiter.TrySetCanceled();
			waiter.SetCancellationRegistration(cancellationTokenSource.Token.Register(
				() => Interlocked.Increment(ref callbackCount)));

			await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waiter.Task);
			await cancellationTokenSource.CancelAsync();

			Assert.Equal(0, Volatile.Read(ref callbackCount));
		}

		[Fact]
		public async Task Recovery_Waiter_Result_Disposes_Registered_Cancellation()
		{
			using var cancellationTokenSource = new CancellationTokenSource();
			var callbackCount = 0;
			var waiter = new MediaPickerRecoveryWaiter(cancellationTokenSource.Token);

			waiter.SetCancellationRegistration(cancellationTokenSource.Token.Register(
				() => Interlocked.Increment(ref callbackCount)));
			waiter.TrySetResult(Array.Empty<RecoveredMediaPickerResult>());

			Assert.Empty(await WaitForCompletion(waiter.Task));
			await cancellationTokenSource.CancelAsync();

			Assert.Equal(0, Volatile.Read(ref callbackCount));
		}

		[Fact]
		public async Task Wait_For_Recovered_Results_Completes_Multiple_Waiters()
		{
			var capturePath = CreateNonEmptyMediaFile(FileExtensions.Jpg);
			using var cancellationTokenSource = new CancellationTokenSource();

			var firstWaitTask = MediaPicker.WaitForRecoveredMediaPickerResultsAsync(cancellationTokenSource.Token);
			var secondWaitTask = MediaPicker.WaitForRecoveredMediaPickerResultsAsync(cancellationTokenSource.Token);

			Assert.Equal(2, GetPendingWaiterCount());

			var pendingCapture = MediaPickerRecoveryManager.BeginOperation(
				RecoveredMediaPickerResultKind.CapturePhoto,
				[capturePath],
				PersistedPhotoProcessingOptions.Default);

			SimulateProcessRecreation();
			await MediaPickerRecoveryManager.RecoverOrphanedCaptureResultAsync(RecoveredMediaPickerResultKind.CapturePhoto, true);

			var firstResults = await WaitForCompletion(firstWaitTask);
			var secondResults = await WaitForCompletion(secondWaitTask);

			Assert.Equal(pendingCapture.Id, Assert.Single(firstResults).Id);
			Assert.Equal(pendingCapture.Id, Assert.Single(secondResults).Id);
			Assert.Equal(0, GetPendingWaiterCount());
		}

		[Fact]
		public async Task App_Startup_Scan_Returns_Recovered_Result_Without_Active_Waiter()
		{
			var capturePath = CreateNonEmptyMediaFile(FileExtensions.Jpg);

			var pendingCapture = MediaPickerRecoveryManager.BeginOperation(
				RecoveredMediaPickerResultKind.CapturePhoto,
				[capturePath],
				PersistedPhotoProcessingOptions.Default);

			MediaPickerRecoveryManager.RecordCaptureCallbackResult(RecoveredMediaPickerResultKind.CapturePhoto, true);
			SimulateProcessRecreation();

			var results = await MediaPicker.GetRecoveredMediaPickerResultsAsync();

			var result = Assert.Single(results);
			Assert.Equal(pendingCapture.Id, result.Id);
			Assert.Equal(capturePath, GetSingleRecoveredFile(result).FullPath);
			Assert.Equal(0, GetPendingWaiterCount());
			Assert.Null(GetActiveOperation());
		}

		[Theory]
		[InlineData(Result.Ok)]
		[InlineData(Result.Canceled)]
		public async Task Video_Capture_Dispatches_Live_Result_To_Recovery(Result resultCode)
		{
			var videoPath = CreateExternalMediaFile(FileExtensions.Mp4);
			using var permissions = TrackPickerUriPermissions();
			using var videoUri = CreateContentUri(videoPath);
			using var resultIntent = new Intent().SetData(videoUri);
			var (capturePath, outputUri) = Android_MediaPicker_Tests.WithCameraOwnedVideoOutput(
				true, () => MediaPickerImplementation.CreateVideoCaptureOutput(33));
			Assert.Null(capturePath);
			var pendingCapture = MediaPickerRecoveryManager.BeginOperation(
				RecoveredMediaPickerResultKind.CaptureVideo,
				capturePath is null ? [] : [capturePath],
				PersistedPhotoProcessingOptions.Default);

			using var result = await MainThread.InvokeOnMainThreadAsync(async () =>
			{
				using var activity = new ComponentActivity();
				using var registry = new VideoCaptureResultRegistry();
				var request = new TestCaptureVideoForResult { Registry = registry };
				request.Register(activity, null);
				try
				{
					var launch = request.Launch(activity, outputUri);
					Assert.False(launch.IsCompleted);
					Assert.True(registry.DispatchResult(registry.RequestCode, (int)resultCode, resultIntent));
					return await WaitForCompletion(launch);
				}
				finally
				{
					request.CancelPendingRequest(activity);
					request.Launcher.Unregister();
				}
			});
			Assert.Equal((int)resultCode, result.ResultCode);

			if (resultCode == Result.Canceled)
			{
				Assert.Null(GetActiveOperation());
				Assert.Empty(await MediaPicker.GetRecoveredMediaPickerResultsAsync());
				return;
			}

			Assert.Equal(PendingMediaPickerState.ResultAccepted, GetActiveOperation()?.State);

			var paths = await MediaPickerRecoveryManager.MaterializeAcceptedFilePathsAsync(
				pendingCapture.Id, throwOnMaterializationFailure: true);
			var copiedPath = Assert.Single(paths);
			try
			{
				Assert.NotEqual(videoPath, copiedPath);
				Assert.Equal(File.ReadAllBytes(videoPath), File.ReadAllBytes(copiedPath));

				MediaPickerRecoveryManager.ClearActiveOperation(pendingCapture.Id);
				Assert.Empty(await MediaPicker.GetRecoveredMediaPickerResultsAsync());
			}
			finally
			{
				File.Delete(copiedPath);
			}
		}

		[Fact]
		public async Task Video_Capture_Returned_Uri_Is_Recovered_After_Process_Recreation()
		{
			var videoPath = CreateExternalMediaFile(FileExtensions.Mp4);
			using var permissions = TrackPickerUriPermissions();
			var request = new TestCaptureVideoForResult();
			using var videoUri = CreateContentUri(videoPath);
			using var resultIntent = new Intent().SetData(videoUri);
			using var callbackResult = new ActivityResult((int)Result.Ok, resultIntent);
			var pendingCapture = MediaPickerRecoveryManager.BeginOperation(
				RecoveredMediaPickerResultKind.CaptureVideo,
				[],
				PersistedPhotoProcessingOptions.Default);

			SimulateProcessRecreation();
			using var cancellationTokenSource = new CancellationTokenSource();
			var waitTask = MediaPicker.WaitForRecoveredMediaPickerResultsAsync(cancellationTokenSource.Token);
			Assert.Equal(1, GetPendingWaiterCount());
			request.DispatchOrphanedResult(callbackResult);

			var result = Assert.Single(await WaitForCompletion(waitTask));
			var copiedPath = GetSingleRecoveredFile(result).FullPath;
			try
			{
				Assert.Equal(pendingCapture.Id, result.Id);
				Assert.Equal(RecoveredMediaPickerResultKind.CaptureVideo, result.Kind);
				Assert.NotEqual(videoPath, copiedPath);
				Assert.Equal(File.ReadAllBytes(videoPath), File.ReadAllBytes(copiedPath));
				Assert.Null(GetActiveOperation());
			}
			finally
			{
				File.Delete(copiedPath);
			}
		}

		[Theory]
		[InlineData(Result.Canceled, true)]
		[InlineData(Result.Ok, false)]
		public async Task Video_Capture_Canceled_Or_Missing_Uri_Does_Not_Recover(Result resultCode, bool hasUri)
		{
			var videoPath = CreateExternalMediaFile(FileExtensions.Mp4);
			var request = new TestCaptureVideoForResult();
			using var videoUri = hasUri ? CreateFileUri(videoPath) : null;
			using var resultIntent = hasUri ? new Intent().SetData(videoUri) : null;
			using var callbackResult = new ActivityResult((int)resultCode, resultIntent);
			MediaPickerRecoveryManager.BeginOperation(
				RecoveredMediaPickerResultKind.CaptureVideo,
				[],
				PersistedPhotoProcessingOptions.Default);

			SimulateProcessRecreation();
			using var cancellationTokenSource = new CancellationTokenSource();
			var waitTask = MediaPicker.WaitForRecoveredMediaPickerResultsAsync(cancellationTokenSource.Token);
			Assert.Equal(1, GetPendingWaiterCount());
			request.DispatchOrphanedResult(callbackResult);

			Assert.Empty(await WaitForCompletion(waitTask));
			Assert.Null(GetActiveOperation());
		}

		[Fact]
		public async Task Video_Capture_With_Output_File_Does_Not_Require_Returned_Uri()
		{
			var capturePath = CreateNonEmptyMediaFile(FileExtensions.Mp4);
			var pendingCapture = MediaPickerRecoveryManager.BeginOperation(
				RecoveredMediaPickerResultKind.CaptureVideo,
				[capturePath],
				PersistedPhotoProcessingOptions.Default);

			Assert.True(MediaPickerRecoveryManager.RecordVideoCaptureCallbackResult(true, null));
			var paths = await MediaPickerRecoveryManager.MaterializeAcceptedFilePathsAsync(
				pendingCapture.Id, throwOnMaterializationFailure: true);

			Assert.Equal(capturePath, Assert.Single(paths));
		}

		[Fact]
		public async Task App_Startup_Scan_Does_Not_Promote_Pending_Capture_When_Callback_Is_Not_Replayed()
		{
			var capturePath = CreateNonEmptyMediaFile(FileExtensions.Jpg);

			var pendingCapture = MediaPickerRecoveryManager.BeginOperation(
				RecoveredMediaPickerResultKind.CapturePhoto,
				[capturePath],
				PersistedPhotoProcessingOptions.Default);

			SimulateProcessRecreation();

			var results = await MediaPicker.GetRecoveredMediaPickerResultsAsync();

			Assert.Empty(results);

			var activeCapture = Assert.IsType<PendingMediaPickerOperation>(GetActiveOperation());
			Assert.Equal(pendingCapture.Id, activeCapture.Id);
			Assert.Equal(PendingMediaPickerState.Pending, activeCapture.State);
			Assert.Equal(capturePath, GetSingleActiveOperationFilePath(activeCapture));
		}

		[Fact]
		public async Task Wait_For_Recovered_Results_Does_Not_Complete_For_Pending_Capture_When_Callback_Is_Not_Replayed()
		{
			var capturePath = CreateNonEmptyMediaFile(FileExtensions.Mp4);
			using var cancellationTokenSource = new CancellationTokenSource();

			var pendingCapture = MediaPickerRecoveryManager.BeginOperation(
				RecoveredMediaPickerResultKind.CaptureVideo,
				[capturePath],
				PersistedPhotoProcessingOptions.Default);

			SimulateProcessRecreation();

			var waitTask = MediaPicker.WaitForRecoveredMediaPickerResultsAsync(cancellationTokenSource.Token);

			Assert.False(waitTask.IsCompleted);
			Assert.Equal(1, GetPendingWaiterCount());

			var activeCapture = Assert.IsType<PendingMediaPickerOperation>(GetActiveOperation());
			Assert.Equal(pendingCapture.Id, activeCapture.Id);
			Assert.Equal(PendingMediaPickerState.Pending, activeCapture.State);
			Assert.Equal(capturePath, GetSingleActiveOperationFilePath(activeCapture));

			await cancellationTokenSource.CancelAsync();
			await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waitTask);
			Assert.Equal(0, GetPendingWaiterCount());
		}

		[Fact]
		public async Task App_Scoped_Wait_Completes_When_AndroidX_Publishes_Orphaned_Result()
		{
			var capturePath = CreateMissingMediaFilePath(FileExtensions.Mp4);
			var captureForResult = new TestMediaCaptureForResult(RecoveredMediaPickerResultKind.CaptureVideo);
			using var cancellationTokenSource = new CancellationTokenSource();

			var pendingCapture = MediaPickerRecoveryManager.BeginOperation(
				RecoveredMediaPickerResultKind.CaptureVideo,
				[capturePath],
				PersistedPhotoProcessingOptions.Default);

			SimulateProcessRecreation();

			Assert.Empty(await MediaPicker.GetRecoveredMediaPickerResultsAsync());

			var waitTask = MediaPicker.WaitForRecoveredMediaPickerResultsAsync(cancellationTokenSource.Token);
			Assert.Equal(1, GetPendingWaiterCount());

			WriteNonEmptyMediaFile(capturePath);
			captureForResult.DispatchResultForTests(JavaBoolean.True);

			var results = await WaitForCompletion(waitTask);
			var result = Assert.Single(results);
			Assert.Equal(pendingCapture.Id, result.Id);
			Assert.Equal(capturePath, GetSingleRecoveredFile(result).FullPath);
			Assert.Equal(0, GetPendingWaiterCount());
			Assert.Null(GetActiveOperation());
		}

		[Fact]
		public async Task App_Scoped_Wait_Cancellation_Does_Not_Strand_Recoverable_Result()
		{
			var capturePath = CreateMissingMediaFilePath(FileExtensions.Jpg);
			using var cancellationTokenSource = new CancellationTokenSource();

			var pendingCapture = MediaPickerRecoveryManager.BeginOperation(
				RecoveredMediaPickerResultKind.CapturePhoto,
				[capturePath],
				PersistedPhotoProcessingOptions.Default);

			SimulateProcessRecreation();

			var waitTask = MediaPicker.WaitForRecoveredMediaPickerResultsAsync(cancellationTokenSource.Token);
			Assert.Equal(1, GetPendingWaiterCount());

			await cancellationTokenSource.CancelAsync();

			await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waitTask);
			Assert.Equal(0, GetPendingWaiterCount());
			Assert.Equal(pendingCapture.Id, GetActiveOperation()?.Id);

			WriteNonEmptyMediaFile(capturePath);
			await MediaPickerRecoveryManager.RecoverOrphanedCaptureResultAsync(RecoveredMediaPickerResultKind.CapturePhoto, true);

			var results = await MediaPicker.GetRecoveredMediaPickerResultsAsync();
			var result = Assert.Single(results);
			Assert.Equal(pendingCapture.Id, result.Id);
			Assert.Equal(capturePath, GetSingleRecoveredFile(result).FullPath);
			Assert.Equal(0, GetPendingWaiterCount());
			Assert.Null(GetActiveOperation());
		}

		[Fact]
		public async Task AndroidX_Orphaned_Success_Publishes_Recovered_Result_And_Completes_Waiter()
		{
			var capturePath = CreateNonEmptyMediaFile(FileExtensions.Mp4);
			var captureForResult = new TestMediaCaptureForResult(RecoveredMediaPickerResultKind.CaptureVideo);
			using var cancellationTokenSource = new CancellationTokenSource();

			var waitTask = MediaPicker.WaitForRecoveredMediaPickerResultsAsync(cancellationTokenSource.Token);
			var pendingCapture = MediaPickerRecoveryManager.BeginOperation(
				RecoveredMediaPickerResultKind.CaptureVideo,
				[capturePath],
				PersistedPhotoProcessingOptions.Default);

			SimulateProcessRecreation();
			captureForResult.DispatchResultForTests(JavaBoolean.True);

			var recoveredResults = await WaitForCompletion(waitTask);
			var recoveredResult = Assert.Single(recoveredResults);
			Assert.Equal(pendingCapture.Id, recoveredResult.Id);
			Assert.Equal(capturePath, GetSingleRecoveredFile(recoveredResult).FullPath);
			Assert.Null(GetActiveOperation());
		}

		[Fact]
		public async Task AndroidX_Orphaned_Canceled_Result_Clears_Active_State_And_Completes_Waiter_Empty()
		{
			var capturePath = CreateNonEmptyMediaFile(FileExtensions.Mp4);
			var captureForResult = new TestMediaCaptureForResult(RecoveredMediaPickerResultKind.CaptureVideo);
			using var cancellationTokenSource = new CancellationTokenSource();

			var waitTask = MediaPicker.WaitForRecoveredMediaPickerResultsAsync(cancellationTokenSource.Token);
			MediaPickerRecoveryManager.BeginOperation(
				RecoveredMediaPickerResultKind.CaptureVideo,
				[capturePath],
				PersistedPhotoProcessingOptions.Default);

			SimulateProcessRecreation();
			captureForResult.DispatchResultForTests(JavaBoolean.False);

			Assert.Empty(await WaitForCompletion(waitTask));
			Assert.Null(GetActiveOperation());
		}

		[Fact]
		public async Task AndroidX_Orphaned_Missing_Output_Clears_Active_State_And_Completes_Waiter_Empty()
		{
			var capturePath = CreateMissingMediaFilePath(FileExtensions.Jpg);
			var captureForResult = new TestMediaCaptureForResult(RecoveredMediaPickerResultKind.CapturePhoto);
			using var cancellationTokenSource = new CancellationTokenSource();

			var waitTask = MediaPicker.WaitForRecoveredMediaPickerResultsAsync(cancellationTokenSource.Token);
			MediaPickerRecoveryManager.BeginOperation(
				RecoveredMediaPickerResultKind.CapturePhoto,
				[capturePath],
				PersistedPhotoProcessingOptions.Default);

			SimulateProcessRecreation();
			captureForResult.DispatchResultForTests(JavaBoolean.True);

			Assert.Empty(await WaitForCompletion(waitTask));
			Assert.Null(GetActiveOperation());
		}

		[Fact]
		public async Task AndroidX_Orphaned_Single_Photo_Pick_Publishes_Recovered_Result_And_Completes_Waiter()
		{
			var pickPath = CreateExternalMediaFile(FileExtensions.Jpg);
			var pickForResult = new TestPickVisualMediaForResult();
			using var cancellationTokenSource = new CancellationTokenSource();

			var waitTask = MediaPicker.WaitForRecoveredMediaPickerResultsAsync(cancellationTokenSource.Token);
			var pendingPick = MediaPickerRecoveryManager.BeginOperation(
				RecoveredMediaPickerResultKind.PickPhoto,
				[],
				PersistedPhotoProcessingOptions.Default);

			SimulateProcessRecreation();
			pickForResult.DispatchResultForTests(CreateFileUri(pickPath));

			var recoveredResult = Assert.Single(await WaitForCompletion(waitTask));
			Assert.Equal(pendingPick.Id, recoveredResult.Id);
			Assert.Equal(RecoveredMediaPickerResultKind.PickPhoto, recoveredResult.Kind);
			Assert.Equal(pickPath, GetSingleRecoveredFile(recoveredResult).FullPath);
			Assert.Null(GetActiveOperation());
		}

		[Fact]
		public async Task AndroidX_Orphaned_Single_Photo_Pick_Content_Uri_Materializes_And_Publishes_Recovered_Result()
		{
			var pickPath = CreateNonEmptyMediaFile(FileExtensions.Jpg);
			var originalBytes = await File.ReadAllBytesAsync(pickPath);
			var pickUri = CreateContentUri(pickPath);
			var pickForResult = new TestPickVisualMediaForResult();
			using var permissions = TrackPickerUriPermissions();
			using var cancellationTokenSource = new CancellationTokenSource();

			var waitTask = MediaPicker.WaitForRecoveredMediaPickerResultsAsync(cancellationTokenSource.Token);
			var pendingPick = MediaPickerRecoveryManager.BeginOperation(
				RecoveredMediaPickerResultKind.PickPhoto,
				[],
				PersistedPhotoProcessingOptions.Default);

			SimulateProcessRecreation();
			pickForResult.DispatchResultForTests(pickUri);

			var recoveredResult = Assert.Single(await WaitForCompletion(waitTask));
			var recoveredFile = GetSingleRecoveredFile(recoveredResult);
			Assert.Equal(pendingPick.Id, recoveredResult.Id);
			Assert.Equal(RecoveredMediaPickerResultKind.PickPhoto, recoveredResult.Kind);
			Assert.True(File.Exists(recoveredFile.FullPath));
			Assert.Equal(originalBytes, await File.ReadAllBytesAsync(recoveredFile.FullPath));
			Assert.Null(GetActiveOperation());
			Assert.Equal(0, GetPendingWaiterCount());
			Assert.Equal(new[] { pickUri.ToString() }, permissions.Persisted);
			Assert.Equal(new[] { pickUri.ToString() }, permissions.Released);
		}

		[Theory]
		[InlineData(RecoveredMediaPickerResultKind.PickPhotos, FileExtensions.Jpg)]
		[InlineData(RecoveredMediaPickerResultKind.PickVideos, FileExtensions.Mp4)]
		public async Task AndroidX_Orphaned_Plural_Pick_From_Single_Picker_Publishes_Recovered_Result(
			RecoveredMediaPickerResultKind kind,
			string extension)
		{
			var pickPath = CreateExternalMediaFile(extension);
			var pickForResult = new TestPickVisualMediaForResult();
			using var cancellationTokenSource = new CancellationTokenSource();

			var waitTask = MediaPicker.WaitForRecoveredMediaPickerResultsAsync(cancellationTokenSource.Token);
			var pendingPick = MediaPickerRecoveryManager.BeginOperation(
				kind,
				[],
				PersistedPhotoProcessingOptions.Default);

			SimulateProcessRecreation();
			pickForResult.DispatchResultForTests(CreateFileUri(pickPath));

			var recoveredResult = Assert.Single(await WaitForCompletion(waitTask));
			Assert.Equal(pendingPick.Id, recoveredResult.Id);
			Assert.Equal(kind, recoveredResult.Kind);
			Assert.Equal(pickPath, GetSingleRecoveredFile(recoveredResult).FullPath);
			Assert.Null(GetActiveOperation());
		}

		[Fact]
		public async Task AndroidX_Orphaned_Multiple_Photo_Pick_Publishes_Recovered_Result_With_Multiple_Files()
		{
			var firstPickPath = CreateExternalMediaFile(FileExtensions.Jpg);
			var secondPickPath = CreateExternalMediaFile(FileExtensions.Jpg);
			var pickForResult = new TestPickMultipleVisualMediaForResult();
			using var cancellationTokenSource = new CancellationTokenSource();

			var waitTask = MediaPicker.WaitForRecoveredMediaPickerResultsAsync(cancellationTokenSource.Token);
			var pendingPick = MediaPickerRecoveryManager.BeginOperation(
				RecoveredMediaPickerResultKind.PickPhotos,
				[],
				PersistedPhotoProcessingOptions.Default);

			SimulateProcessRecreation();
			pickForResult.DispatchResultForTests(CreateUriList(firstPickPath, secondPickPath));

			var recoveredResult = Assert.Single(await WaitForCompletion(waitTask));
			Assert.Equal(pendingPick.Id, recoveredResult.Id);
			Assert.Equal(RecoveredMediaPickerResultKind.PickPhotos, recoveredResult.Kind);
			Assert.Equal(new[] { firstPickPath, secondPickPath }, recoveredResult.Files.Select(file => file.FullPath).ToArray());
			Assert.Null(GetActiveOperation());
		}

		[Fact]
		public void Pick_Callback_Records_Accepted_Uri_Before_Materialization()
		{
			var pickUri = AndroidUri.Parse("content://maui-test/missing-picked-media") ?? throw new InvalidOperationException("Unable to create invalid picker URI.");
			using var permissions = TrackPickerUriPermissions();
			var pendingPick = MediaPickerRecoveryManager.BeginOperation(
				RecoveredMediaPickerResultKind.PickPhoto,
				[],
				PersistedPhotoProcessingOptions.Default);

			var callbackRecorded = false;
			var exception = Record.Exception(() =>
				callbackRecorded = MediaPickerRecoveryManager.RecordSinglePickCallbackResult(pickUri));

			Assert.Null(exception);
			Assert.True(callbackRecorded);
			var activePick = Assert.IsType<PendingMediaPickerOperation>(GetActiveOperation());
			Assert.Equal(pendingPick.Id, activePick.Id);
			Assert.Equal(PendingMediaPickerState.ResultAccepted, activePick.State);
			Assert.Empty(activePick.FilePaths);
			Assert.Equal(pickUri.ToString(), GetSingleActiveOperationPickerUri(activePick));
			Assert.Equal(new[] { pickUri.ToString() }, permissions.Persisted);
			Assert.Empty(permissions.Released);
		}

		[Fact]
		public async Task Accepted_Pick_Materialization_Writes_Accepted_File_Paths()
		{
			var pickPath = CreateExternalMediaFile(FileExtensions.Jpg);
			var pendingPick = MediaPickerRecoveryManager.BeginOperation(
				RecoveredMediaPickerResultKind.PickPhoto,
				[],
				PersistedPhotoProcessingOptions.Default);

			Assert.True(MediaPickerRecoveryManager.RecordSinglePickCallbackResult(CreateFileUri(pickPath)));

			var acceptedPaths = await MediaPickerRecoveryManager.MaterializeAcceptedFilePathsAsync(pendingPick.Id, throwOnMaterializationFailure: true);

			Assert.Equal(pickPath, Assert.Single(acceptedPaths));
			var activePick = Assert.IsType<PendingMediaPickerOperation>(GetActiveOperation());
			Assert.Equal(pendingPick.Id, activePick.Id);
			Assert.Equal(PendingMediaPickerState.ResultAccepted, activePick.State);
			Assert.Equal(pickPath, GetSingleActiveOperationFilePath(activePick));
			Assert.Empty(activePick.PickerUriStrings);
		}

		[Fact]
		public async Task Accepted_Pick_Materialization_Releases_Persisted_Picker_Uri_Access()
		{
			var pickPath = CreateNonEmptyMediaFile(FileExtensions.Jpg);
			var pickUri = CreateContentUri(pickPath);
			using var permissions = TrackPickerUriPermissions();
			var pendingPick = MediaPickerRecoveryManager.BeginOperation(
				RecoveredMediaPickerResultKind.PickPhoto,
				[],
				PersistedPhotoProcessingOptions.Default);

			Assert.True(MediaPickerRecoveryManager.RecordSinglePickCallbackResult(pickUri));

			var acceptedPaths = await MediaPickerRecoveryManager.MaterializeAcceptedFilePathsAsync(pendingPick.Id, throwOnMaterializationFailure: true);

			var acceptedPath = Assert.Single(acceptedPaths);
			Assert.True(File.Exists(acceptedPath));
			var activePick = Assert.IsType<PendingMediaPickerOperation>(GetActiveOperation());
			Assert.Equal(pendingPick.Id, activePick.Id);
			Assert.Equal(PendingMediaPickerState.ResultAccepted, activePick.State);
			Assert.Equal(acceptedPath, GetSingleActiveOperationFilePath(activePick));
			Assert.Empty(activePick.PickerUriStrings);
			Assert.Equal(new[] { pickUri.ToString() }, permissions.Persisted);
			Assert.Equal(new[] { pickUri.ToString() }, permissions.Released);
		}

		[Fact]
		public async Task Accepted_Pick_Materialization_Failure_Throws_And_Clears_Active_State()
		{
			var invalidPickerUri = AndroidUri.Parse("content://maui-test/missing-picked-media") ?? throw new InvalidOperationException("Unable to create invalid picker URI.");
			using var permissions = TrackPickerUriPermissions();
			var pendingPick = MediaPickerRecoveryManager.BeginOperation(
				RecoveredMediaPickerResultKind.PickPhoto,
				[],
				PersistedPhotoProcessingOptions.Default);

			Assert.True(MediaPickerRecoveryManager.RecordSinglePickCallbackResult(invalidPickerUri));

			await Assert.ThrowsAnyAsync<Exception>(async () =>
				await MediaPickerRecoveryManager.MaterializeAcceptedFilePathsAsync(pendingPick.Id, throwOnMaterializationFailure: true));
			Assert.Null(GetActiveOperation());
			Assert.Equal(new[] { invalidPickerUri.ToString() }, permissions.Persisted);
			Assert.Equal(new[] { invalidPickerUri.ToString() }, permissions.Released);
		}

		[Fact]
		public void Pick_Callback_Lost_Active_Operation_Race_Releases_Persisted_Uri_Access()
		{
			var pickUri = AndroidUri.Parse("content://maui-test/picked-media") ?? throw new InvalidOperationException("Unable to create picker URI.");
			PendingMediaPickerOperation pendingPick = null;
			using var permissions = TrackPickerUriPermissions(_ =>
			{
				if (pendingPick is not null)
				{
					MediaPickerRecoveryManager.ClearActiveOperation(pendingPick.Id);
				}
			});
			pendingPick = MediaPickerRecoveryManager.BeginOperation(
				RecoveredMediaPickerResultKind.PickPhoto,
				[],
				PersistedPhotoProcessingOptions.Default);

			Assert.False(MediaPickerRecoveryManager.RecordSinglePickCallbackResult(pickUri));

			Assert.Null(GetActiveOperation());
			Assert.Equal(new[] { pickUri.ToString() }, permissions.Persisted);
			Assert.Equal(new[] { pickUri.ToString() }, permissions.Released);
		}

		[Fact]
		public async Task Accepted_Pick_Materialization_Failure_Clears_Active_State_And_Completes_Waiter_Empty()
		{
			var invalidPickerUri = AndroidUri.Parse("content://maui-test/missing-picked-media") ?? throw new InvalidOperationException("Unable to create invalid picker URI.");
			using var cancellationTokenSource = new CancellationTokenSource();
			MediaPickerRecoveryManager.BeginOperation(
				RecoveredMediaPickerResultKind.PickPhoto,
				[],
				PersistedPhotoProcessingOptions.Default);

			Assert.True(MediaPickerRecoveryManager.RecordSinglePickCallbackResult(invalidPickerUri));
			SimulateProcessRecreation();

			var results = await MediaPicker.WaitForRecoveredMediaPickerResultsAsync(cancellationTokenSource.Token);

			Assert.Empty(results);
			Assert.Null(GetActiveOperation());
		}

		[Fact]
		public async Task AndroidX_Orphaned_Single_Pick_Empty_Result_Clears_Active_State_And_Completes_Waiter_Empty()
		{
			var pickForResult = new TestPickVisualMediaForResult();
			using var cancellationTokenSource = new CancellationTokenSource();

			var waitTask = MediaPicker.WaitForRecoveredMediaPickerResultsAsync(cancellationTokenSource.Token);
			MediaPickerRecoveryManager.BeginOperation(
				RecoveredMediaPickerResultKind.PickVideo,
				[],
				PersistedPhotoProcessingOptions.Default);

			SimulateProcessRecreation();
			pickForResult.DispatchResultForTests(AndroidUri.Empty);

			Assert.Empty(await WaitForCompletion(waitTask));
			Assert.Null(GetActiveOperation());
		}

		[Fact]
		public async Task AndroidX_Orphaned_Multiple_Pick_Empty_Result_Clears_Active_State_And_Completes_Waiter_Empty()
		{
			var pickForResult = new TestPickMultipleVisualMediaForResult();
			using var cancellationTokenSource = new CancellationTokenSource();

			var waitTask = MediaPicker.WaitForRecoveredMediaPickerResultsAsync(cancellationTokenSource.Token);
			MediaPickerRecoveryManager.BeginOperation(
				RecoveredMediaPickerResultKind.PickVideos,
				[],
				PersistedPhotoProcessingOptions.Default);

			SimulateProcessRecreation();
			pickForResult.DispatchResultForTests(new JavaList());

			Assert.Empty(await WaitForCompletion(waitTask));
			Assert.Null(GetActiveOperation());
		}

		[Fact]
		public async Task Live_Process_Pick_Clear_After_Accepted_Result_Prevents_Recovery()
		{
			var pickPath = CreateNonEmptyMediaFile(FileExtensions.Jpg);
			using var cancellationTokenSource = new CancellationTokenSource();

			var waitTask = MediaPicker.WaitForRecoveredMediaPickerResultsAsync(cancellationTokenSource.Token);
			var pendingPick = MediaPickerRecoveryManager.BeginOperation(
				RecoveredMediaPickerResultKind.PickPhoto,
				[],
				PersistedPhotoProcessingOptions.Default);

			Assert.True(MediaPickerRecoveryManager.RecordSinglePickCallbackResult(CreateFileUri(pickPath)));
			MediaPickerRecoveryManager.ClearActiveOperation(pendingPick.Id);
			SimulateProcessRecreation();

			Assert.False(waitTask.IsCompleted);
			Assert.Empty(await MediaPicker.GetRecoveredMediaPickerResultsAsync());

			await cancellationTokenSource.CancelAsync();
			await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waitTask);
		}

		[Fact]
		public async Task AndroidX_Orphaned_Mismatched_Pick_Callback_Does_Not_Complete_Waiter()
		{
			var pickPath = CreateNonEmptyMediaFile(FileExtensions.Jpg);
			var pickForResult = new TestPickMultipleVisualMediaForResult();
			using var cancellationTokenSource = new CancellationTokenSource();

			var pendingPick = MediaPickerRecoveryManager.BeginOperation(
				RecoveredMediaPickerResultKind.PickPhoto,
				[],
				PersistedPhotoProcessingOptions.Default);

			SimulateProcessRecreation();

			var waitTask = MediaPicker.WaitForRecoveredMediaPickerResultsAsync(cancellationTokenSource.Token);
			Assert.Equal(1, GetPendingWaiterCount());

			pickForResult.DispatchResultForTests(CreateUriList(pickPath));

			Assert.False(waitTask.IsCompleted);
			Assert.Equal(1, GetPendingWaiterCount());

			var activePick = Assert.IsType<PendingMediaPickerOperation>(GetActiveOperation());
			Assert.Equal(pendingPick.Id, activePick.Id);
			Assert.Equal(RecoveredMediaPickerResultKind.PickPhoto, activePick.Kind);
			Assert.Equal(PendingMediaPickerState.Pending, activePick.State);

			await cancellationTokenSource.CancelAsync();
			await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waitTask);
			Assert.Equal(0, GetPendingWaiterCount());
		}

		[Fact]
		public async Task ActivityForResultRequest_Rejects_Concurrent_Launch_For_Same_Owner()
		{
			var requestState = new ActivityForResultRequestState<JavaBoolean>("MediaPickerRecovery_Tests.RequestOwner");
			var owner = requestState.RestoreOrCreateOwner(null);
			var otherOwner = requestState.RestoreOrCreateOwner(null);
			var pendingRequest = requestState.BeginRequest(owner);

			await Assert.ThrowsAsync<InvalidOperationException>(() => requestState.BeginRequest(owner));

			var otherPendingRequest = requestState.BeginRequest(otherOwner);
			Assert.False(pendingRequest.IsCompleted);
			Assert.False(otherPendingRequest.IsCompleted);

			Assert.True(requestState.TrySetResult(owner, JavaBoolean.True,
				_ => Assert.False(pendingRequest.IsCompleted)));
			Assert.True((await WaitForCompletion(pendingRequest)).BooleanValue());
			Assert.False(otherPendingRequest.IsCompleted);

			Assert.True(requestState.TrySetResult(otherOwner, JavaBoolean.False));
			Assert.False((await WaitForCompletion(otherPendingRequest)).BooleanValue());

			var nextRequest = requestState.BeginRequest(owner);
			Assert.False(nextRequest.IsCompleted);
			Assert.True(requestState.TrySetCanceled(owner));
			await Assert.ThrowsAnyAsync<OperationCanceledException>(() => nextRequest);
		}

		[Fact]
		public async Task ActivityForResultRequest_Result_Callback_Failure_Faults_Only_Owning_Launch()
		{
			var requestState = new ActivityForResultRequestState<JavaBoolean>("MediaPickerRecovery_Tests.RequestOwner");
			var owner = requestState.RestoreOrCreateOwner(null);
			var otherOwner = requestState.RestoreOrCreateOwner(null);
			var pendingRequest = requestState.BeginRequest(owner);
			var otherPendingRequest = requestState.BeginRequest(otherOwner);
			var expectedException = new IOException("Unable to record the accepted result.");

			Assert.True(requestState.TrySetResult(owner, JavaBoolean.True, _ => throw expectedException));
			var exception = await Assert.ThrowsAsync<IOException>(() => WaitForCompletion(pendingRequest));
			Assert.Same(expectedException, exception);
			Assert.False(requestState.HasPendingRequest(owner));
			Assert.False(otherPendingRequest.IsCompleted);

			Assert.True(requestState.TrySetResult(otherOwner, JavaBoolean.True));
			Assert.True((await WaitForCompletion(otherPendingRequest)).BooleanValue());
		}

		[Fact]
		public async Task ActivityForResultRequest_Unregistered_Launch_Returns_Canceled_Task()
		{
			var captureForResult = new TestMediaCaptureForResult(RecoveredMediaPickerResultKind.CapturePhoto);

			await Assert.ThrowsAnyAsync<OperationCanceledException>(() => captureForResult.Launch(AndroidUri.Empty));
			await Assert.ThrowsAnyAsync<OperationCanceledException>(() => captureForResult.Launch(AndroidUri.Empty));
		}

		[Fact]
		public async Task AndroidX_Orphaned_Mismatched_Media_Type_Does_Not_Complete_Waiter()
		{
			var capturePath = CreateNonEmptyMediaFile(FileExtensions.Jpg);
			using var cancellationTokenSource = new CancellationTokenSource();

			var pendingCapture = MediaPickerRecoveryManager.BeginOperation(
				RecoveredMediaPickerResultKind.CapturePhoto,
				[capturePath],
				PersistedPhotoProcessingOptions.Default);

			SimulateProcessRecreation();

			var waitTask = MediaPicker.WaitForRecoveredMediaPickerResultsAsync(cancellationTokenSource.Token);
			Assert.Equal(1, GetPendingWaiterCount());

			await MediaPickerRecoveryManager.RecoverOrphanedCaptureResultAsync(RecoveredMediaPickerResultKind.CaptureVideo, true);

			Assert.False(waitTask.IsCompleted);
			Assert.Equal(1, GetPendingWaiterCount());

			var activeCapture = Assert.IsType<PendingMediaPickerOperation>(GetActiveOperation());
			Assert.Equal(pendingCapture.Id, activeCapture.Id);
			Assert.Equal(RecoveredMediaPickerResultKind.CapturePhoto, activeCapture.Kind);
			Assert.Equal(PendingMediaPickerState.Pending, activeCapture.State);
			Assert.Equal(capturePath, GetSingleActiveOperationFilePath(activeCapture));

			await cancellationTokenSource.CancelAsync();
			await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waitTask);
			Assert.Equal(0, GetPendingWaiterCount());
		}

		[Fact]
		public void BeginOperation_Rejects_Second_InProcess_Capture_Before_Output_File_Exists()
		{
			var firstCapturePath = CreateMissingMediaFilePath(FileExtensions.Jpg);
			var secondCapturePath = CreateMissingMediaFilePath(FileExtensions.Mp4);

			var firstCapture = MediaPickerRecoveryManager.BeginOperation(
				RecoveredMediaPickerResultKind.CapturePhoto,
				[firstCapturePath],
				PersistedPhotoProcessingOptions.Default);

			var exception = Assert.Throws<InvalidOperationException>(() =>
				MediaPickerRecoveryManager.BeginOperation(
					RecoveredMediaPickerResultKind.CaptureVideo,
					[secondCapturePath],
					PersistedPhotoProcessingOptions.Default));

			Assert.Equal("A MediaPicker operation is already in progress.", exception.Message);

			var activeCapture = Assert.IsType<PendingMediaPickerOperation>(GetActiveOperation());
			Assert.Equal(firstCapture.Id, activeCapture.Id);
			Assert.Equal(RecoveredMediaPickerResultKind.CapturePhoto, activeCapture.Kind);
			Assert.Equal(PendingMediaPickerState.Pending, activeCapture.State);
			Assert.Equal(firstCapturePath, GetSingleActiveOperationFilePath(activeCapture));
		}

		[Fact]
		public void Rejected_Concurrent_Capture_Does_Not_Overwrite_Active_Record()
		{
			var firstCapturePath = CreateMissingMediaFilePath(FileExtensions.Jpg);
			var secondCapturePath = CreateNonEmptyMediaFile(FileExtensions.Mp4);

			var firstCapture = MediaPickerRecoveryManager.BeginOperation(
				RecoveredMediaPickerResultKind.CapturePhoto,
				[firstCapturePath],
				new PersistedPhotoProcessingOptions(640, null, 70, false, true));

			Assert.Throws<InvalidOperationException>(() =>
				MediaPickerRecoveryManager.BeginOperation(
					RecoveredMediaPickerResultKind.CaptureVideo,
					[secondCapturePath],
					new PersistedPhotoProcessingOptions(null, 480, 80, false, true)));

			var activeCapture = Assert.IsType<PendingMediaPickerOperation>(GetActiveOperation());
			Assert.Equal(firstCapture.Id, activeCapture.Id);
			Assert.Equal(RecoveredMediaPickerResultKind.CapturePhoto, activeCapture.Kind);
			Assert.Equal(firstCapturePath, GetSingleActiveOperationFilePath(activeCapture));
			Assert.Equal(640, activeCapture.PhotoProcessingOptions.MaximumWidth.GetValueOrDefault());
			Assert.Null(activeCapture.PhotoProcessingOptions.MaximumHeight);
			Assert.Equal(70, activeCapture.PhotoProcessingOptions.CompressionQuality);
		}

		[Fact]
		public void Recreated_Pending_Capture_Blocks_New_Capture_Until_Replayed()
		{
			var firstCapturePath = CreateMissingMediaFilePath(FileExtensions.Jpg);
			var secondCapturePath = CreateMissingMediaFilePath(FileExtensions.Mp4);

			var firstCapture = MediaPickerRecoveryManager.BeginOperation(
				RecoveredMediaPickerResultKind.CapturePhoto,
				[firstCapturePath],
				PersistedPhotoProcessingOptions.Default);

			SimulateProcessRecreation();

			var exception = Assert.Throws<InvalidOperationException>(() =>
				MediaPickerRecoveryManager.BeginOperation(
					RecoveredMediaPickerResultKind.CaptureVideo,
					[secondCapturePath],
					PersistedPhotoProcessingOptions.Default));

			Assert.Equal("A MediaPicker operation is pending AndroidX result replay.", exception.Message);

			var activeCapture = Assert.IsType<PendingMediaPickerOperation>(GetActiveOperation());
			Assert.Equal(firstCapture.Id, activeCapture.Id);
			Assert.Equal(RecoveredMediaPickerResultKind.CapturePhoto, activeCapture.Kind);
			Assert.Equal(PendingMediaPickerState.Pending, activeCapture.State);
			Assert.Equal(firstCapturePath, GetSingleActiveOperationFilePath(activeCapture));
		}

		[Fact]
		public async Task Recreated_Pending_Capture_Blocked_New_Capture_Does_Not_Complete_Waiter()
		{
			var firstCapturePath = CreateMissingMediaFilePath(FileExtensions.Jpg);
			var secondCapturePath = CreateMissingMediaFilePath(FileExtensions.Mp4);
			using var cancellationTokenSource = new CancellationTokenSource();

			var firstCapture = MediaPickerRecoveryManager.BeginOperation(
				RecoveredMediaPickerResultKind.CapturePhoto,
				[firstCapturePath],
				PersistedPhotoProcessingOptions.Default);

			SimulateProcessRecreation();

			var waitTask = MediaPicker.WaitForRecoveredMediaPickerResultsAsync(cancellationTokenSource.Token);
			Assert.Equal(1, GetPendingWaiterCount());

			var exception = Assert.Throws<InvalidOperationException>(() =>
				MediaPickerRecoveryManager.BeginOperation(
					RecoveredMediaPickerResultKind.CaptureVideo,
					[secondCapturePath],
					PersistedPhotoProcessingOptions.Default));

			Assert.Equal("A MediaPicker operation is pending AndroidX result replay.", exception.Message);
			Assert.False(waitTask.IsCompleted);
			Assert.Equal(1, GetPendingWaiterCount());

			var activeCapture = Assert.IsType<PendingMediaPickerOperation>(GetActiveOperation());
			Assert.Equal(firstCapture.Id, activeCapture.Id);
			Assert.Equal(RecoveredMediaPickerResultKind.CapturePhoto, activeCapture.Kind);
			Assert.Equal(PendingMediaPickerState.Pending, activeCapture.State);
			Assert.Equal(firstCapturePath, GetSingleActiveOperationFilePath(activeCapture));

			await cancellationTokenSource.CancelAsync();
			await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waitTask);
			Assert.Equal(0, GetPendingWaiterCount());
		}

		[Theory]
		[InlineData(RecoveredMediaPickerResultKind.PickPhoto)]
		[InlineData(RecoveredMediaPickerResultKind.PickPhotos)]
		public async Task Recreated_Pending_Pick_Blocks_New_Operation_And_Does_Not_Complete_Waiter(RecoveredMediaPickerResultKind kind)
		{
			var capturePath = CreateMissingMediaFilePath(FileExtensions.Mp4);
			using var cancellationTokenSource = new CancellationTokenSource();

			var pendingPick = MediaPickerRecoveryManager.BeginOperation(
				kind,
				[],
				PersistedPhotoProcessingOptions.Default);

			SimulateProcessRecreation();

			var waitTask = MediaPicker.WaitForRecoveredMediaPickerResultsAsync(cancellationTokenSource.Token);
			Assert.Equal(1, GetPendingWaiterCount());

			var exception = Assert.Throws<InvalidOperationException>(() =>
				MediaPickerRecoveryManager.BeginOperation(
					RecoveredMediaPickerResultKind.CaptureVideo,
					[capturePath],
					PersistedPhotoProcessingOptions.Default));

			Assert.Equal("A MediaPicker operation is pending AndroidX result replay.", exception.Message);
			Assert.False(waitTask.IsCompleted);
			Assert.Equal(1, GetPendingWaiterCount());

			var activePick = Assert.IsType<PendingMediaPickerOperation>(GetActiveOperation());
			Assert.Equal(pendingPick.Id, activePick.Id);
			Assert.Equal(kind, activePick.Kind);
			Assert.Equal(PendingMediaPickerState.Pending, activePick.State);
			Assert.Empty(activePick.FilePaths);
			Assert.Empty(activePick.PickerUriStrings);

			await cancellationTokenSource.CancelAsync();
			await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waitTask);
			Assert.Equal(0, GetPendingWaiterCount());
		}

		[Fact]
		public async Task Discard_Recreated_Pending_Capture_Allows_New_Operation()
		{
			var firstCapturePath = CreateMissingMediaFilePath(FileExtensions.Jpg);
			var secondCapturePath = CreateMissingMediaFilePath(FileExtensions.Mp4);

			var firstCapture = MediaPickerRecoveryManager.BeginOperation(
				RecoveredMediaPickerResultKind.CapturePhoto,
				[firstCapturePath],
				PersistedPhotoProcessingOptions.Default);

			SimulateProcessRecreation();

			await MediaPicker.DiscardPendingMediaPickerOperationAsync();

			Assert.Null(GetActiveOperation());

			var secondCapture = MediaPickerRecoveryManager.BeginOperation(
				RecoveredMediaPickerResultKind.CaptureVideo,
				[secondCapturePath],
				PersistedPhotoProcessingOptions.Default);

			Assert.NotEqual(firstCapture.Id, secondCapture.Id);
			Assert.Equal(secondCapture.Id, GetActiveOperation()?.Id);
		}

		[Theory]
		[InlineData(RecoveredMediaPickerResultKind.PickPhoto)]
		[InlineData(RecoveredMediaPickerResultKind.PickPhotos)]
		public async Task Discard_Recreated_Pending_Pick_Completes_Waiter_Empty(RecoveredMediaPickerResultKind kind)
		{
			using var cancellationTokenSource = new CancellationTokenSource();

			MediaPickerRecoveryManager.BeginOperation(
				kind,
				[],
				PersistedPhotoProcessingOptions.Default);

			SimulateProcessRecreation();

			var waitTask = MediaPicker.WaitForRecoveredMediaPickerResultsAsync(cancellationTokenSource.Token);
			Assert.Equal(1, GetPendingWaiterCount());

			await MediaPicker.DiscardPendingMediaPickerOperationAsync();

			Assert.Empty(await WaitForCompletion(waitTask));
			Assert.Null(GetActiveOperation());
			Assert.Equal(0, GetPendingWaiterCount());
		}

		[Fact]
		public async Task Discard_InProcess_Operation_Throws_And_Leaves_Active_Record()
		{
			var capturePath = CreateMissingMediaFilePath(FileExtensions.Jpg);

			var pendingCapture = MediaPickerRecoveryManager.BeginOperation(
				RecoveredMediaPickerResultKind.CapturePhoto,
				[capturePath],
				PersistedPhotoProcessingOptions.Default);

			var exception = await Assert.ThrowsAsync<InvalidOperationException>(() =>
				MediaPicker.DiscardPendingMediaPickerOperationAsync());

			Assert.Equal("A MediaPicker operation is already in progress.", exception.Message);

			var activeCapture = Assert.IsType<PendingMediaPickerOperation>(GetActiveOperation());
			Assert.Equal(pendingCapture.Id, activeCapture.Id);
			Assert.Equal(RecoveredMediaPickerResultKind.CapturePhoto, activeCapture.Kind);
			Assert.Equal(PendingMediaPickerState.Pending, activeCapture.State);
			Assert.Equal(capturePath, GetSingleActiveOperationFilePath(activeCapture));
		}

		[Fact]
		public async Task Discard_Pending_Operation_Is_NoOp_When_No_Active_Operation()
		{
			await MediaPicker.DiscardPendingMediaPickerOperationAsync();

			Assert.Null(GetActiveOperation());
			Assert.Empty(await MediaPicker.GetRecoveredMediaPickerResultsAsync());
		}

		[Fact]
		public async Task Discard_Recreated_Accepted_Capture_Does_Not_Publish_Recovered_Result()
		{
			var firstCapturePath = CreateNonEmptyMediaFile(FileExtensions.Jpg);
			var secondCapturePath = CreateMissingMediaFilePath(FileExtensions.Mp4);

			var firstCapture = MediaPickerRecoveryManager.BeginOperation(
				RecoveredMediaPickerResultKind.CapturePhoto,
				[firstCapturePath],
				PersistedPhotoProcessingOptions.Default);

			MediaPickerRecoveryManager.RecordCaptureCallbackResult(RecoveredMediaPickerResultKind.CapturePhoto, true);
			SimulateProcessRecreation();

			await MediaPicker.DiscardPendingMediaPickerOperationAsync();

			Assert.Null(GetActiveOperation());
			Assert.Empty(await MediaPicker.GetRecoveredMediaPickerResultsAsync());

			var secondCapture = MediaPickerRecoveryManager.BeginOperation(
				RecoveredMediaPickerResultKind.CaptureVideo,
				[secondCapturePath],
				PersistedPhotoProcessingOptions.Default);

			Assert.NotEqual(firstCapture.Id, secondCapture.Id);
			Assert.Equal(secondCapture.Id, GetActiveOperation()?.Id);
		}

		[Fact]
		public void Recreated_Accepted_Capture_Blocks_New_Capture_Until_Recovered()
		{
			var firstCapturePath = CreateNonEmptyMediaFile(FileExtensions.Jpg);
			var secondCapturePath = CreateMissingMediaFilePath(FileExtensions.Mp4);

			var firstCapture = MediaPickerRecoveryManager.BeginOperation(
				RecoveredMediaPickerResultKind.CapturePhoto,
				[firstCapturePath],
				PersistedPhotoProcessingOptions.Default);

			MediaPickerRecoveryManager.RecordCaptureCallbackResult(RecoveredMediaPickerResultKind.CapturePhoto, true);
			SimulateProcessRecreation();

			var exception = Assert.Throws<InvalidOperationException>(() =>
				MediaPickerRecoveryManager.BeginOperation(
					RecoveredMediaPickerResultKind.CaptureVideo,
					[secondCapturePath],
					PersistedPhotoProcessingOptions.Default));

			Assert.Equal("A MediaPicker result is pending recovery.", exception.Message);

			var activeCapture = Assert.IsType<PendingMediaPickerOperation>(GetActiveOperation());
			Assert.Equal(firstCapture.Id, activeCapture.Id);
			Assert.Equal(RecoveredMediaPickerResultKind.CapturePhoto, activeCapture.Kind);
			Assert.Equal(PendingMediaPickerState.ResultAccepted, activeCapture.State);
			Assert.Equal(firstCapturePath, GetSingleActiveOperationFilePath(activeCapture));
		}

		[Fact]
		public async Task New_Capture_Can_Start_After_Recreated_Pending_Capture_Is_Canceled()
		{
			var firstCapturePath = CreateMissingMediaFilePath(FileExtensions.Jpg);
			var secondCapturePath = CreateMissingMediaFilePath(FileExtensions.Mp4);

			var firstCapture = MediaPickerRecoveryManager.BeginOperation(
				RecoveredMediaPickerResultKind.CapturePhoto,
				[firstCapturePath],
				PersistedPhotoProcessingOptions.Default);

			SimulateProcessRecreation();

			await MediaPickerRecoveryManager.RecoverOrphanedCaptureResultAsync(RecoveredMediaPickerResultKind.CapturePhoto, false);

			Assert.Null(GetActiveOperation());

			var secondCapture = MediaPickerRecoveryManager.BeginOperation(
				RecoveredMediaPickerResultKind.CaptureVideo,
				[secondCapturePath],
				PersistedPhotoProcessingOptions.Default);

			Assert.NotEqual(firstCapture.Id, secondCapture.Id);
			Assert.Equal(secondCapture.Id, GetActiveOperation()?.Id);
		}

		[Fact]
		public void Pending_Capture_Persists_PhotoProcessingOptions()
		{
			var capturePath = CreateMissingMediaFilePath(FileExtensions.Jpg);
			var options = new PersistedPhotoProcessingOptions(640, 480, 70, true, false);

			var pendingCapture = MediaPickerRecoveryManager.BeginOperation(
				RecoveredMediaPickerResultKind.CapturePhoto,
				[capturePath],
				options);

			SimulateProcessRecreation();

			var activeCapture = Assert.IsType<PendingMediaPickerOperation>(GetActiveOperation());
			Assert.Equal(pendingCapture.Id, activeCapture.Id);
			Assert.Equal(options.MaximumWidth, activeCapture.PhotoProcessingOptions.MaximumWidth);
			Assert.Equal(options.MaximumHeight, activeCapture.PhotoProcessingOptions.MaximumHeight);
			Assert.Equal(options.CompressionQuality, activeCapture.PhotoProcessingOptions.CompressionQuality);
			Assert.Equal(options.RotateImage, activeCapture.PhotoProcessingOptions.RotateImage);
			Assert.Equal(options.PreserveMetaData, activeCapture.PhotoProcessingOptions.PreserveMetaData);
		}

		[Fact]
		public void PhotoProcessingOptions_Are_Created_From_MediaPickerOptions()
		{
			var options = new MediaPickerOptions
			{
				MaximumWidth = 640,
				MaximumHeight = 480,
				CompressionQuality = 70,
				RotateImage = true,
				PreserveMetaData = false
			};

			var processingOptions = MediaPickerImplementation.GetPhotoProcessingOptions(options);

			Assert.Equal(options.MaximumWidth, processingOptions.MaximumWidth);
			Assert.Equal(options.MaximumHeight, processingOptions.MaximumHeight);
			Assert.Equal(options.CompressionQuality, processingOptions.CompressionQuality);
			Assert.Equal(options.RotateImage, processingOptions.RotateImage);
			Assert.Equal(options.PreserveMetaData, processingOptions.PreserveMetaData);
		}

		[Fact]
		public void Pending_Operation_Writes_Json_Baseline_And_RoundTrips()
		{
			var id = Guid.NewGuid().ToString("N");
			var capturePath = CreateMissingMediaFilePath(FileExtensions.Jpg);
			var pickerUriString = "content://maui-test/picked-media";
			var operation = new PendingMediaPickerOperation(
				id,
				RecoveredMediaPickerResultKind.PickPhotos,
				PendingMediaPickerState.ResultAccepted,
				[capturePath],
				[pickerUriString],
				new PersistedPhotoProcessingOptions(640, 480, 70, true, false));

			MediaPickerRecoveryStore.WriteActiveOperation(operation);

			var serializedCapture = Assert.IsType<string>(GetSerializedActiveOperation());

			using var jsonDocument = JsonDocument.Parse(serializedCapture);
			var root = jsonDocument.RootElement;
			Assert.Equal(1, root.GetProperty("Version").GetInt32());
			Assert.Equal(id, root.GetProperty("Id").GetString());
			Assert.Equal((int)RecoveredMediaPickerResultKind.PickPhotos, root.GetProperty("Kind").GetInt32());
			Assert.Equal((int)PendingMediaPickerState.ResultAccepted, root.GetProperty("State").GetInt32());
			Assert.Equal(capturePath, Assert.Single(root.GetProperty("FilePaths").EnumerateArray()).GetString());
			Assert.Equal(pickerUriString, Assert.Single(root.GetProperty("PickerUriStrings").EnumerateArray()).GetString());
			Assert.DoesNotContain("OutputUri", serializedCapture, StringComparison.Ordinal);
			Assert.DoesNotContain("outputUri", serializedCapture, StringComparison.Ordinal);

			var photoProcessingOptions = root.GetProperty("PhotoProcessingOptions");
			Assert.Equal(640, photoProcessingOptions.GetProperty("MaximumWidth").GetInt32());
			Assert.Equal(480, photoProcessingOptions.GetProperty("MaximumHeight").GetInt32());
			Assert.Equal(70, photoProcessingOptions.GetProperty("CompressionQuality").GetInt32());
			Assert.True(photoProcessingOptions.GetProperty("RotateImage").GetBoolean());
			Assert.False(photoProcessingOptions.GetProperty("PreserveMetaData").GetBoolean());

			var activeOperation = Assert.IsType<PendingMediaPickerOperation>(GetActiveOperation());
			Assert.Equal(id, activeOperation.Id);
			Assert.Equal(RecoveredMediaPickerResultKind.PickPhotos, activeOperation.Kind);
			Assert.Equal(PendingMediaPickerState.ResultAccepted, activeOperation.State);
			Assert.Equal(capturePath, GetSingleActiveOperationFilePath(activeOperation));
			Assert.Equal(pickerUriString, GetSingleActiveOperationPickerUri(activeOperation));
			Assert.Equal(640, activeOperation.PhotoProcessingOptions.MaximumWidth.GetValueOrDefault());
			Assert.Equal(480, activeOperation.PhotoProcessingOptions.MaximumHeight.GetValueOrDefault());
			Assert.Equal(70, activeOperation.PhotoProcessingOptions.CompressionQuality);
			Assert.True(activeOperation.PhotoProcessingOptions.RotateImage);
			Assert.False(activeOperation.PhotoProcessingOptions.PreserveMetaData);
		}

		[Fact]
		public async Task ProcessPhotoPreservingSource_Writes_Separate_File_And_Leaves_Source_Intact()
		{
			var capturePath = CreateValidJpegMediaFile();
			var originalBytes = await File.ReadAllBytesAsync(capturePath);

			var processedPath = await MediaPickerImplementation.ProcessPhotoPreservingSourceAsync(
				capturePath,
				new PersistedPhotoProcessingOptions(16, null, 70, false, false));

			Assert.NotEqual(capturePath, processedPath);
			Assert.True(File.Exists(capturePath));
			Assert.Equal(originalBytes, await File.ReadAllBytesAsync(capturePath));
			Assert.True(new FileInfo(processedPath).Length > 0);
		}

		[Fact]
		public async Task ProcessPhotoPreservingSource_RotationAndCompression_Deletes_Rotated_Intermediate()
		{
			var capturePath = CreateValidJpegMediaFile();
			var originalBytes = await File.ReadAllBytesAsync(capturePath);
			var temporaryFilesBefore = GetEssentialsTemporaryFiles();

			var processedPath = await MediaPickerImplementation.ProcessPhotoPreservingSourceAsync(
				capturePath,
				new PersistedPhotoProcessingOptions(16, null, 70, true, false));

			var createdTemporaryFiles = GetEssentialsTemporaryFiles()
				.Except(temporaryFilesBefore, StringComparer.Ordinal)
				.ToArray();

			Assert.NotEqual(capturePath, processedPath);
			Assert.True(File.Exists(capturePath));
			Assert.Equal(originalBytes, await File.ReadAllBytesAsync(capturePath));
			Assert.True(new FileInfo(processedPath).Length > 0);
			Assert.Equal(processedPath, Assert.Single(createdTemporaryFiles));
		}

		[Fact]
		public async Task ProcessPhotoPreservingSource_InvalidRotationInput_Leaves_Source_Intact()
		{
			var invalidJpegPath = CreateNonEmptyMediaFile(FileExtensions.Jpg);
			var originalBytes = await File.ReadAllBytesAsync(invalidJpegPath);

			var processedPath = await MediaPickerImplementation.ProcessPhotoPreservingSourceAsync(
				invalidJpegPath,
				new PersistedPhotoProcessingOptions(null, null, 100, true, true));

			Assert.NotEqual(invalidJpegPath, processedPath);
			Assert.True(File.Exists(invalidJpegPath));
			Assert.Equal(originalBytes, await File.ReadAllBytesAsync(invalidJpegPath));
			Assert.True(File.Exists(processedPath));
			Assert.Equal(originalBytes, await File.ReadAllBytesAsync(processedPath));
		}

		[Fact]
		public async Task Recovered_Photo_Processing_Queues_Processed_Result_And_Clears_Active_State()
		{
			var capturePath = CreateValidJpegMediaFile();
			var originalBytes = await File.ReadAllBytesAsync(capturePath);

			var pendingCapture = MediaPickerRecoveryManager.BeginOperation(
				RecoveredMediaPickerResultKind.CapturePhoto,
				[capturePath],
				new PersistedPhotoProcessingOptions(16, null, 70, false, false));

			MediaPickerRecoveryManager.RecordCaptureCallbackResult(RecoveredMediaPickerResultKind.CapturePhoto, true);
			SimulateProcessRecreation();

			var results = await MediaPicker.GetRecoveredMediaPickerResultsAsync();

			var result = Assert.Single(results);
			Assert.Equal(pendingCapture.Id, result.Id);
			Assert.NotEqual(capturePath, GetSingleRecoveredFile(result).FullPath);
			Assert.True(File.Exists(capturePath));
			Assert.Equal(originalBytes, await File.ReadAllBytesAsync(capturePath));
			Assert.True(new FileInfo(GetSingleRecoveredFile(result).FullPath).Length > 0);
			Assert.Null(GetActiveOperation());
		}

		[Fact]
		public async Task Accepted_Result_From_Recreated_Process_Is_Promoted_By_Get()
		{
			var capturePath = CreateNonEmptyMediaFile(FileExtensions.Jpg);

			var pendingCapture = MediaPickerRecoveryManager.BeginOperation(
				RecoveredMediaPickerResultKind.CapturePhoto,
				[capturePath],
				PersistedPhotoProcessingOptions.Default);

			MediaPickerRecoveryManager.RecordCaptureCallbackResult(RecoveredMediaPickerResultKind.CapturePhoto, true);
			SimulateProcessRecreation();

			var results = await MediaPicker.GetRecoveredMediaPickerResultsAsync();

			var result = Assert.Single(results);
			Assert.Equal(pendingCapture.Id, result.Id);
			Assert.Equal(capturePath, GetSingleRecoveredFile(result).FullPath);
			Assert.Null(GetActiveOperation());
		}

		[Fact]
		public async Task Accepted_Result_From_Recreated_Process_Completes_Wait()
		{
			var capturePath = CreateNonEmptyMediaFile(FileExtensions.Mp4);
			using var cancellationTokenSource = new CancellationTokenSource();

			var pendingCapture = MediaPickerRecoveryManager.BeginOperation(
				RecoveredMediaPickerResultKind.CaptureVideo,
				[capturePath],
				PersistedPhotoProcessingOptions.Default);

			MediaPickerRecoveryManager.RecordCaptureCallbackResult(RecoveredMediaPickerResultKind.CaptureVideo, true);
			SimulateProcessRecreation();

			var results = await MediaPicker.WaitForRecoveredMediaPickerResultsAsync(cancellationTokenSource.Token);

			var result = Assert.Single(results);
			Assert.Equal(pendingCapture.Id, result.Id);
			Assert.Equal(capturePath, GetSingleRecoveredFile(result).FullPath);
			Assert.Null(GetActiveOperation());
		}

		[Fact]
		public async Task Accepted_Result_In_Current_Process_Is_Not_Promoted()
		{
			var capturePath = CreateNonEmptyMediaFile(FileExtensions.Jpg);

			var pendingCapture = MediaPickerRecoveryManager.BeginOperation(
				RecoveredMediaPickerResultKind.CapturePhoto,
				[capturePath],
				PersistedPhotoProcessingOptions.Default);

			MediaPickerRecoveryManager.RecordCaptureCallbackResult(RecoveredMediaPickerResultKind.CapturePhoto, true);

			Assert.Empty(await MediaPicker.GetRecoveredMediaPickerResultsAsync());

			var activeCapture = Assert.IsType<PendingMediaPickerOperation>(GetActiveOperation());
			Assert.Equal(pendingCapture.Id, activeCapture.Id);
			Assert.Equal(PendingMediaPickerState.ResultAccepted, activeCapture.State);
		}

		[Fact]
		public async Task Pending_Result_In_Current_Process_Is_Not_Promoted_From_Output_File()
		{
			var capturePath = CreateNonEmptyMediaFile(FileExtensions.Jpg);

			var pendingCapture = MediaPickerRecoveryManager.BeginOperation(
				RecoveredMediaPickerResultKind.CapturePhoto,
				[capturePath],
				PersistedPhotoProcessingOptions.Default);

			Assert.Empty(await MediaPicker.GetRecoveredMediaPickerResultsAsync());

			var activeCapture = Assert.IsType<PendingMediaPickerOperation>(GetActiveOperation());
			Assert.Equal(pendingCapture.Id, activeCapture.Id);
			Assert.Equal(PendingMediaPickerState.Pending, activeCapture.State);
		}

		[Fact]
		public async Task Live_Process_Capture_Clear_After_Accepted_Result_Prevents_Recovery()
		{
			var capturePath = CreateNonEmptyMediaFile(FileExtensions.Jpg);
			using var cancellationTokenSource = new CancellationTokenSource();

			var waitTask = MediaPicker.WaitForRecoveredMediaPickerResultsAsync(cancellationTokenSource.Token);
			var pendingCapture = MediaPickerRecoveryManager.BeginOperation(
				RecoveredMediaPickerResultKind.CapturePhoto,
				[capturePath],
				PersistedPhotoProcessingOptions.Default);

			MediaPickerRecoveryManager.RecordCaptureCallbackResult(RecoveredMediaPickerResultKind.CapturePhoto, true);
			MediaPickerRecoveryManager.ClearActiveOperation(pendingCapture.Id);
			SimulateProcessRecreation();

			Assert.False(waitTask.IsCompleted);
			Assert.Empty(await MediaPicker.GetRecoveredMediaPickerResultsAsync());

			await cancellationTokenSource.CancelAsync();
			await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waitTask);
		}

		[Fact]
		public async Task New_Capture_Can_Start_After_Recreated_Accepted_Result_Is_Recovered()
		{
			var firstCapturePath = CreateNonEmptyMediaFile(FileExtensions.Jpg);
			var secondCapturePath = CreateMissingMediaFilePath(FileExtensions.Mp4);

			var firstCapture = MediaPickerRecoveryManager.BeginOperation(
				RecoveredMediaPickerResultKind.CapturePhoto,
				[firstCapturePath],
				PersistedPhotoProcessingOptions.Default);

			MediaPickerRecoveryManager.RecordCaptureCallbackResult(RecoveredMediaPickerResultKind.CapturePhoto, true);
			SimulateProcessRecreation();

			var recoveredResults = await MediaPickerRecoveryManager.RecoverOperationIfAvailableAsync();

			Assert.Equal(firstCapture.Id, Assert.Single(recoveredResults).Id);

			var secondCapture = MediaPickerRecoveryManager.BeginOperation(
				RecoveredMediaPickerResultKind.CaptureVideo,
				[secondCapturePath],
				PersistedPhotoProcessingOptions.Default);

			Assert.NotEqual(firstCapture.Id, secondCapture.Id);
			Assert.Equal(secondCapture.Id, GetActiveOperation()?.Id);
		}

		[Fact]
		public async Task BeginOperationWithRecoveryAsync_Recovers_Accepted_Result_And_Starts_New_Operation()
		{
			var firstCapturePath = CreateNonEmptyMediaFile(FileExtensions.Mp4);
			var secondCapturePath = CreateMissingMediaFilePath(FileExtensions.Jpg);

			var firstCapture = MediaPickerRecoveryManager.BeginOperation(
				RecoveredMediaPickerResultKind.CaptureVideo,
				[firstCapturePath],
				PersistedPhotoProcessingOptions.Default);

			MediaPickerRecoveryManager.RecordCaptureCallbackResult(RecoveredMediaPickerResultKind.CaptureVideo, true);
			SimulateProcessRecreation();

			var secondCapture = await MediaPickerRecoveryManager.BeginOperationWithRecoveryAsync(
				RecoveredMediaPickerResultKind.CapturePhoto,
				[secondCapturePath],
				PersistedPhotoProcessingOptions.Default);

			var recoveredResults = await MediaPicker.GetRecoveredMediaPickerResultsAsync();
			Assert.Equal(firstCapture.Id, Assert.Single(recoveredResults).Id);
			Assert.NotEqual(firstCapture.Id, secondCapture.Id);
			Assert.Equal(secondCapture.Id, GetActiveOperation()?.Id);
		}

		[Fact]
		public async Task BeginOperationWithRecoveryAsync_Completes_Waiters_When_Recovering_Accepted_Result()
		{
			var firstCapturePath = CreateNonEmptyMediaFile(FileExtensions.Mp4);
			var secondCapturePath = CreateMissingMediaFilePath(FileExtensions.Jpg);
			using var cancellationTokenSource = new CancellationTokenSource();

			var firstCapture = MediaPickerRecoveryManager.BeginOperation(
				RecoveredMediaPickerResultKind.CaptureVideo,
				[firstCapturePath],
				PersistedPhotoProcessingOptions.Default);

			SimulateProcessRecreation();

			var waitTask = MediaPicker.WaitForRecoveredMediaPickerResultsAsync(cancellationTokenSource.Token);
			Assert.Equal(1, GetPendingWaiterCount());

			MediaPickerRecoveryManager.RecordCaptureCallbackResult(RecoveredMediaPickerResultKind.CaptureVideo, true);

			var secondCapture = await MediaPickerRecoveryManager.BeginOperationWithRecoveryAsync(
				RecoveredMediaPickerResultKind.CapturePhoto,
				[secondCapturePath],
				PersistedPhotoProcessingOptions.Default);

			var waiterResults = await WaitForCompletion(waitTask);
			Assert.Equal(firstCapture.Id, Assert.Single(waiterResults).Id);
			Assert.Equal(0, GetPendingWaiterCount());
			Assert.NotEqual(firstCapture.Id, secondCapture.Id);
			Assert.Equal(secondCapture.Id, GetActiveOperation()?.Id);
		}

		[Fact]
		public async Task BeginOperationWithRecoveryAsync_Recreated_Pending_Operation_Still_Blocks_New_Operation()
		{
			var firstCapturePath = CreateMissingMediaFilePath(FileExtensions.Jpg);
			var secondCapturePath = CreateMissingMediaFilePath(FileExtensions.Mp4);

			var firstCapture = MediaPickerRecoveryManager.BeginOperation(
				RecoveredMediaPickerResultKind.CapturePhoto,
				[firstCapturePath],
				PersistedPhotoProcessingOptions.Default);

			SimulateProcessRecreation();

			var exception = await Assert.ThrowsAsync<InvalidOperationException>(() =>
				MediaPickerRecoveryManager.BeginOperationWithRecoveryAsync(
					RecoveredMediaPickerResultKind.CaptureVideo,
					[secondCapturePath],
					PersistedPhotoProcessingOptions.Default));

			Assert.Equal("A MediaPicker operation is pending AndroidX result replay.", exception.Message);

			var activeCapture = Assert.IsType<PendingMediaPickerOperation>(GetActiveOperation());
			Assert.Equal(firstCapture.Id, activeCapture.Id);
			Assert.Equal(PendingMediaPickerState.Pending, activeCapture.State);
			Assert.Equal(firstCapturePath, GetSingleActiveOperationFilePath(activeCapture));
		}

		[Fact]
		public async Task BeginOperationWithRecoveryAsync_InProcess_Operation_Still_Blocks_New_Operation()
		{
			var firstCapturePath = CreateMissingMediaFilePath(FileExtensions.Jpg);
			var secondCapturePath = CreateMissingMediaFilePath(FileExtensions.Mp4);

			var firstCapture = MediaPickerRecoveryManager.BeginOperation(
				RecoveredMediaPickerResultKind.CapturePhoto,
				[firstCapturePath],
				PersistedPhotoProcessingOptions.Default);

			var exception = await Assert.ThrowsAsync<InvalidOperationException>(() =>
				MediaPickerRecoveryManager.BeginOperationWithRecoveryAsync(
					RecoveredMediaPickerResultKind.CaptureVideo,
					[secondCapturePath],
					PersistedPhotoProcessingOptions.Default));

			Assert.Equal("A MediaPicker operation is already in progress.", exception.Message);

			var activeCapture = Assert.IsType<PendingMediaPickerOperation>(GetActiveOperation());
			Assert.Equal(firstCapture.Id, activeCapture.Id);
			Assert.Equal(PendingMediaPickerState.Pending, activeCapture.State);
			Assert.Equal(firstCapturePath, GetSingleActiveOperationFilePath(activeCapture));
		}

		[Fact]
		public async Task PickPhotosAsync_Throws_While_Another_Operation_Is_In_Progress()
		{
			// Without the photo picker, PickPhotosAsync launches the legacy chooser activity instead.
			if (!MediaPickerImplementation.IsPhotoPickerAvailable)
				return;

			// Same state as a double tap: the first pick is still waiting for the photo picker result.
			var firstPick = MediaPickerRecoveryManager.BeginOperation(
				RecoveredMediaPickerResultKind.PickPhotos,
				[],
				PersistedPhotoProcessingOptions.Default);

			var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => MediaPicker.PickPhotosAsync());

			Assert.Equal("A MediaPicker operation is already in progress.", exception.Message);

			var activePick = Assert.IsType<PendingMediaPickerOperation>(GetActiveOperation());
			Assert.Equal(firstPick.Id, activePick.Id);
			Assert.Equal(PendingMediaPickerState.Pending, activePick.State);
		}

		[Fact]
		public async Task BeginOperationWithRecoveryAsync_Promotes_Callback_Race_And_Starts_New_Operation()
		{
			var firstCapturePath = CreateNonEmptyMediaFile(FileExtensions.Mp4);
			var secondCapturePath = CreateMissingMediaFilePath(FileExtensions.Jpg);
			using var cancellationTokenSource = new CancellationTokenSource();

			var firstCapture = MediaPickerRecoveryManager.BeginOperation(
				RecoveredMediaPickerResultKind.CaptureVideo,
				[firstCapturePath],
				PersistedPhotoProcessingOptions.Default);

			SimulateProcessRecreation();

			var waitTask = MediaPicker.WaitForRecoveredMediaPickerResultsAsync(cancellationTokenSource.Token);
			Assert.Equal(1, GetPendingWaiterCount());

			var checkpointHit = false;
			MediaPickerRecoveryManager.SetBeginOperationWithRecoveryCheckpointForTests(() =>
			{
				if (checkpointHit)
				{
					return;
				}

				checkpointHit = true;
				Assert.True(MediaPickerRecoveryManager.RecordCaptureCallbackResult(RecoveredMediaPickerResultKind.CaptureVideo, true));
			});

			try
			{
				var secondCapture = await MediaPickerRecoveryManager.BeginOperationWithRecoveryAsync(
					RecoveredMediaPickerResultKind.CapturePhoto,
					[secondCapturePath],
					PersistedPhotoProcessingOptions.Default);

				var waiterResults = await WaitForCompletion(waitTask);
				var recoveredResults = await MediaPicker.GetRecoveredMediaPickerResultsAsync();

				Assert.True(checkpointHit);
				Assert.Equal(firstCapture.Id, Assert.Single(waiterResults).Id);
				Assert.Equal(firstCapture.Id, Assert.Single(recoveredResults).Id);
				Assert.NotEqual(firstCapture.Id, secondCapture.Id);
				Assert.Equal(secondCapture.Id, GetActiveOperation()?.Id);
				Assert.Equal(0, GetPendingWaiterCount());
			}
			finally
			{
				MediaPickerRecoveryManager.SetBeginOperationWithRecoveryCheckpointForTests(null);
			}
		}

		[Fact]
		public async Task Concurrent_Accepted_Result_Promotion_Queues_Single_Result()
		{
			var capturePath = CreateNonEmptyMediaFile(FileExtensions.Mp4);

			var pendingCapture = MediaPickerRecoveryManager.BeginOperation(
				RecoveredMediaPickerResultKind.CaptureVideo,
				[capturePath],
				PersistedPhotoProcessingOptions.Default);

			MediaPickerRecoveryManager.RecordCaptureCallbackResult(RecoveredMediaPickerResultKind.CaptureVideo, true);
			SimulateProcessRecreation();

			var recoveryTasks = Enumerable.Range(0, 8)
				.Select(_ => MediaPicker.GetRecoveredMediaPickerResultsAsync())
				.ToArray();

			var allResults = await Task.WhenAll(recoveryTasks);
			var queuedResults = await MediaPicker.GetRecoveredMediaPickerResultsAsync();

			foreach (var results in allResults)
			{
				Assert.Equal(pendingCapture.Id, Assert.Single(results).Id);
			}

			Assert.Equal(pendingCapture.Id, Assert.Single(queuedResults).Id);
		}

		static string CreateNonEmptyMediaFile(string extension)
		{
			var path = CreateCacheFilePath(extension);
			WriteNonEmptyMediaFile(path);
			return path;
		}

		// File-backed picker results must be outside private app storage.
		string CreateExternalMediaFile(string extension)
		{
			var cacheDirectory = Application.Context.ExternalCacheDir ??
				throw new InvalidOperationException("External cache directory is not available.");
			using var file = new Java.IO.File(cacheDirectory, $"{Guid.NewGuid():N}{extension}");
			var path = file.CanonicalPath;
			externalMediaFiles.Add(path);
			WriteNonEmptyMediaFile(path);
			return path;
		}

		// Device-test hangs are expensive and obscure the failure, so expected completions go
		// through a bounded wait instead of awaiting recovery waiters directly.
		static async Task<T> WaitForCompletion<T>(Task<T> task)
		{
			var completedTask = await Task.WhenAny(task, Task.Delay(TimeSpan.FromSeconds(5)));
			Assert.Same(task, completedTask);
			return await task;
		}

		static void WriteNonEmptyMediaFile(string path)
			=> File.WriteAllBytes(path, new byte[] { 1, 2, 3, 4 });

		// Some photo-processing tests need a real JPEG. The smaller dummy media files above are
		// enough for recovery state tests, but not for bitmap processing.
		static string CreateValidJpegMediaFile()
		{
			var path = CreateCacheFilePath(FileExtensions.Jpg);

			var bitmapConfig = ABitmap.Config.Argb8888 ?? throw new InvalidOperationException("Unable to create a bitmap config.");
			using var bitmap = ABitmap.CreateBitmap(64, 64, bitmapConfig) ?? throw new InvalidOperationException("Unable to create a bitmap.");
			bitmap.EraseColor(AColor.Red);

			var jpegFormat = ABitmap.CompressFormat.Jpeg ?? throw new InvalidOperationException("Unable to create a JPEG format.");
			using var stream = File.Create(path);
			Assert.True(bitmap.Compress(jpegFormat, 100, stream));

			return path;
		}

		static string CreateMissingMediaFilePath(string extension)
			=> CreateCacheFilePath(extension);

		static AndroidUri CreateContentUri(string path)
			=> FileProvider.GetUriForFile(new Java.IO.File(path)) ?? throw new InvalidOperationException("Unable to create content URI.");

		static void SimulateProcessRecreation()
		{
			// Clear only in-memory operation ownership. Durable preference state remains so the next
			// recovery scan behaves like a recreated app process receiving AndroidX result replay.
			ClearInProcessOperationIds();
		}

		static void ResetRecoveryState()
		{
			ClearInProcessOperationIds();
			CompleteAndClearRecoveryWaiters();
			MediaPickerRecoveryManager.SetPickerUriPermissionHandlersForTests(null, null);
			MediaPickerRecoveryManager.SetBeginOperationWithRecoveryCheckpointForTests(null);
			SetRecoveryReconciliationGeneration(0);
			using var preferences = PreferencesImplementation.GetSharedPreferences(RecoveryPreferencesSharedName);
			using var editor = preferences.Edit() ??
				throw new InvalidOperationException("Unable to edit MediaPicker recovery preferences.");
			editor.Remove(ActiveOperationPreferenceKey);
			editor.Remove(RecoveredResultsPreferenceKey);
			editor.Apply();
		}

		static PendingMediaPickerOperation GetActiveOperation()
			=> MediaPickerRecoveryStore.ReadActiveOperation();

		static int GetPendingWaiterCount()
			=> GetRecoveryWaiters().Count;

		static string GetSerializedActiveOperation()
		{
			using var preferences = PreferencesImplementation.GetSharedPreferences(RecoveryPreferencesSharedName);
			return preferences.GetString(ActiveOperationPreferenceKey, null);
		}

		static void ClearInProcessOperationIds()
		{
			var ids = GetPrivateStaticField<object>("InProcessOperationIds");
			ids.GetType().GetMethod("Clear")?.Invoke(ids, null);
		}

		static void CompleteAndClearRecoveryWaiters()
		{
			var waiters = GetRecoveryWaiters();
			var waiterSnapshot = waiters.Cast<object>().ToArray();

			foreach (var waiter in waiterSnapshot)
			{
				waiter.GetType()
					.GetMethod("TrySetResult")
					?.Invoke(waiter, new object[] { Array.Empty<RecoveredMediaPickerResult>() });
			}

			waiters.Clear();
		}

		static System.Collections.IList GetRecoveryWaiters()
			=> GetPrivateStaticField<System.Collections.IList>("RecoveryWaiters");

		static PickerUriPermissionTracker TrackPickerUriPermissions(Action<AndroidUri> onPersist = null)
		{
			var tracker = new PickerUriPermissionTracker(onPersist);
			MediaPickerRecoveryManager.SetPickerUriPermissionHandlersForTests(tracker.Persist, tracker.Release);
			return tracker;
		}

		static void SetRecoveryReconciliationGeneration(long value)
		{
			var field = typeof(MediaPickerRecoveryManager)
				.GetField("RecoveryReconciliationGeneration", BindingFlags.Static | BindingFlags.NonPublic);
			Assert.NotNull(field);
			field.SetValue(null, value);
		}

		static T GetPrivateStaticField<T>(string name)
		{
			var field = typeof(MediaPickerRecoveryManager)
				.GetField(name, BindingFlags.Static | BindingFlags.NonPublic);
			Assert.NotNull(field);
			var value = field.GetValue(null);
			Assert.NotNull(value);
			return (T)value;
		}

		sealed class PickerUriPermissionTracker : IDisposable
		{
			readonly Action<AndroidUri> onPersist;
			readonly List<string> persisted = [];
			readonly List<string> released = [];

			public PickerUriPermissionTracker(Action<AndroidUri> onPersist)
			{
				this.onPersist = onPersist;
			}

			public IReadOnlyList<string> Persisted => persisted;

			public IReadOnlyList<string> Released => released;

			public bool Persist(AndroidUri uri)
			{
				persisted.Add(uri.ToString());
				onPersist?.Invoke(uri);
				return true;
			}

			public void Release(AndroidUri uri)
				=> released.Add(uri.ToString());

			public void Dispose()
				=> MediaPickerRecoveryManager.SetPickerUriPermissionHandlersForTests(null, null);
		}

		sealed class StubAppInfo : IAppInfo
		{
			readonly string _packageName;

			public StubAppInfo(string packageName)
			{
				_packageName = packageName;
			}

			public string PackageName => _packageName;
			public string Name => "Test";
			public string VersionString => "1.0.0";
			public Version Version => new(1, 0);
			public string BuildString => "1";
			public AppTheme RequestedTheme => AppTheme.Light;
			public AppPackagingModel PackagingModel => AppPackagingModel.Packaged;
			public LayoutDirection RequestedLayoutDirection => LayoutDirection.LeftToRight;
			public void ShowSettingsUI() { }
		}

		sealed class RecordingPreferences : IPreferences
		{
			readonly Dictionary<(string Key, string SharedName), object> _values = [];

			public int AccessCount { get; private set; }

			public bool ContainsKey(string key, string sharedName = null)
			{
				AccessCount++;
				return _values.ContainsKey((key, sharedName));
			}

			public void Remove(string key, string sharedName = null)
			{
				AccessCount++;
				_values.Remove((key, sharedName));
			}

			public void Clear(string sharedName = null)
			{
				AccessCount++;
				foreach (var key in _values.Keys.Where(key => key.SharedName == sharedName).ToArray())
					_values.Remove(key);
			}

			public void Set<T>(string key, T value, string sharedName = null)
			{
				AccessCount++;
				_values[(key, sharedName)] = value;
			}

			public T Get<T>(string key, T defaultValue, string sharedName = null)
			{
				AccessCount++;
				return _values.TryGetValue((key, sharedName), out var value)
					? (T)value!
					: defaultValue;
			}
		}

		static string CreateCacheFilePath(string extension)
		{
			var cacheDirectory = FileSystem.CacheDirectory ?? throw new InvalidOperationException("FileSystem.CacheDirectory is not available.");
			return Path.Combine(cacheDirectory, $"{Guid.NewGuid():N}{extension}");
		}

		static string[] GetEssentialsTemporaryFiles()
		{
			var cacheDirectory = FileSystem.CacheDirectory ?? throw new InvalidOperationException("FileSystem.CacheDirectory is not available.");
			var temporaryRoot = Path.Combine(cacheDirectory, FileSystemUtils.EssentialsFolderHash);
			return Directory.Exists(temporaryRoot)
				? Directory.GetFiles(temporaryRoot, "*", SearchOption.AllDirectories)
				: Array.Empty<string>();
		}

		static AndroidUri CreateFileUri(string path)
			=> AndroidUri.FromFile(new Java.IO.File(path)) ?? throw new InvalidOperationException("Unable to create a file URI.");

		static JavaList CreateUriList(params string[] paths)
		{
			var list = new JavaList();

			foreach (var path in paths)
			{
				list.Add(CreateFileUri(path));
			}

			return list;
		}

		static FileResult GetSingleRecoveredFile(RecoveredMediaPickerResult result)
			=> Assert.Single(result.Files);

		static string GetSingleActiveOperationFilePath(PendingMediaPickerOperation operation)
			=> Assert.Single(operation.FilePaths);

		static string GetSingleActiveOperationPickerUri(PendingMediaPickerOperation operation)
			=> Assert.Single(operation.PickerUriStrings);

		sealed class TestCaptureVideoForResult : CaptureVideoForResult
		{
			internal VideoCaptureResultRegistry Registry { get; init; }

			internal ActivityResultLauncher Launcher { get; private set; }

			protected override ActivityResultLauncher RegisterForActivityResult(
				ComponentActivity componentActivity,
				CaptureVideoResultContract contract,
				ActivityResultCallback<ActivityResult> callback)
				=> Launcher = Registry.Register(nameof(TestCaptureVideoForResult), contract, callback);

			internal void DispatchOrphanedResult(ActivityResult result)
				=> HandleActivityResult(result);
		}

		sealed class VideoCaptureResultRegistry : ActivityResultRegistry
		{
			internal int RequestCode { get; private set; }

			public override void OnLaunch(
				int requestCode, ActivityResultContract contract, JavaObject input, ActivityOptionsCompat options)
				=> RequestCode = requestCode;
		}

		sealed class TestMediaCaptureForResult : MediaCaptureForResult<TakePicture>
		{
			public TestMediaCaptureForResult(RecoveredMediaPickerResultKind kind)
				: base(kind)
			{
			}

			public void DispatchResultForTests(JavaBoolean result)
				=> HandleActivityResult(result);
		}

		sealed class TestPickVisualMediaForResult : PickVisualMediaForResult
		{
			public void DispatchResultForTests(AndroidUri result)
				=> HandleActivityResult(result);
		}

		sealed class TestPickMultipleVisualMediaForResult : PickMultipleVisualMediaForResult
		{
			public void DispatchResultForTests(JavaList result)
				=> HandleActivityResult(result);
		}
	}
}
