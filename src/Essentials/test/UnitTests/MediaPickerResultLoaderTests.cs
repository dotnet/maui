using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Maui.Media;
using Microsoft.Maui.Storage;
using Xunit;

namespace EssentialsTests;

public class MediaPickerResultLoaderTests
{
	[Theory]
	[InlineData(0)]
	[InlineData(1)]
	[InlineData(2)]
	public async Task FailedPhotoDoesNotDiscardTheOtherPhotos(int failedIndex)
	{
		var photos = CreatePhotos();
		photos[failedIndex].Failure = new IOException("Photo unavailable from iCloud");

		var loaded = await MediaPickerResultLoader.LoadAsync(photos, photo => photo.LoadAsync());

		Assert.Equal(photos.Where((_, index) => index != failedIndex).Cast<FileResult>(), loaded);
		for (var i = 0; i < photos.Length; i++)
		{
			Assert.Equal(1, photos[i].LoadCount);
			Assert.Equal(i == failedIndex ? 1 : 0, photos[i].DisposeCount);
		}
	}

	[Fact]
	public async Task SuccessfulResultsRemainOwnedByTheCaller()
	{
		var photos = CreatePhotos();
		var loaded = await MediaPickerResultLoader.LoadAsync(photos, photo => photo.LoadAsync());
		Assert.Equal(photos.Cast<FileResult>(), loaded);
		Assert.All(photos, photo => Assert.Equal(0, photo.DisposeCount));
	}

	[Fact]
	public async Task AllFailuresPreserveTheFirstErrorAndDisposeEveryResult()
	{
		var photos = CreatePhotos();
		foreach (var photo in photos)
			photo.Failure = new IOException(photo.FileName);

		var error = await Assert.ThrowsAsync<IOException>(() => MediaPickerResultLoader.LoadAsync(photos, photo => photo.LoadAsync()));

		Assert.Same(photos[0].Failure, error);
		Assert.All(photos, photo =>
		{
			Assert.Equal(1, photo.LoadCount);
			Assert.Equal(1, photo.DisposeCount);
		});
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task CancellationDisposesLoadedCurrentAndUnattemptedResults(bool previousFailure)
	{
		var photos = CreatePhotos();
		if (previousFailure)
			photos[0].Failure = new IOException("Unavailable photo");
		var canceled = new OperationCanceledException();
		photos[1].Failure = canceled;

		var error = await Assert.ThrowsAsync<OperationCanceledException>(() => MediaPickerResultLoader.LoadAsync(photos, photo => photo.LoadAsync()));

		Assert.Same(canceled, error);
		Assert.Equal(0, photos[2].LoadCount);
		Assert.All(photos, photo => Assert.Equal(1, photo.DisposeCount));
	}

	[Fact]
	public async Task EmptySelectionDoesNotLoadAnyPhoto()
	{
		var loaded = await MediaPickerResultLoader.LoadAsync(Array.Empty<TestFileResult>(), _ => throw new InvalidOperationException());
		Assert.Empty(loaded);
	}

	static TestFileResult[] CreatePhotos() => new[]
	{
		new TestFileResult("first.jpg"), new TestFileResult("second.jpg"), new TestFileResult("third.jpg")
	};

	sealed class TestFileResult(string name) : FileResult(name), IDisposable
	{
		public Exception Failure { get; set; }
		public int LoadCount { get; private set; }
		public int DisposeCount { get; private set; }

		public async Task LoadAsync()
		{
			LoadCount++;
			await Task.Yield();
			if (Failure != null)
				throw Failure;
		}

		public void Dispose() => DisposeCount++;
	}
}
