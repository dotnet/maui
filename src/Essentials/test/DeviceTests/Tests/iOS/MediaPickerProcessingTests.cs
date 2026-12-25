#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using CoreGraphics;
using Foundation;
using ImageIO;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Media;
using Microsoft.Maui.Storage;
using UIKit;
using Xunit;

namespace Microsoft.Maui.Essentials.DeviceTests
{
	[Category("MediaPicker")]
	public class MediaPickerProcessingTests
	{
		[Fact]
		public async Task WriteFailureDoesNotReturnOriginalWhenRemovingMetadata()
		{
			var photo = await MainThread.InvokeOnMainThreadAsync(CreatePhotoWithLocation);
			var originalPath = PHPickerFileResult.CreateTemporaryFilePath(".jpg");
			string? partialPath = null;
			var writeError = new IOException("Unable to finish writing the resized image.");
			try
			{
				await File.WriteAllBytesAsync(originalPath, photo);
				var options = new MediaPickerOptions { MaximumWidth = 8, PreserveMetaData = false };
				var error = await Assert.ThrowsAsync<IOException>(() =>
					MediaPickerImplementation.ProcessPickedFilesAsync([new FileResult(originalPath)], options, async (image, path) =>
					{
						partialPath = path;
						await WritePartialFileAsync(image, path);
						throw writeError;
					}));

				Assert.Same(writeError, error);
				Assert.NotNull(partialPath);
				Assert.False(File.Exists(partialPath));
			}
			finally
			{
				PHPickerFileResult.TryDeleteTemporaryFile(partialPath);
				PHPickerFileResult.TryDeleteTemporaryFile(originalPath);
			}
		}

		[Fact]
		public async Task WriteFailureKeepsOriginalAndStillResizesTheNextPhoto()
		{
			var photo = await MainThread.InvokeOnMainThreadAsync(CreatePhotoWithLocation);
			var originalPath = PHPickerFileResult.CreateTemporaryFilePath(".jpg");
			var nextPath = PHPickerFileResult.CreateTemporaryFilePath(".jpg");
			string? partialPath = null;
			List<FileResult>? results = null;
			try
			{
				await File.WriteAllBytesAsync(originalPath, photo);
				await File.WriteAllBytesAsync(nextPath, photo);
				var options = new MediaPickerOptions { MaximumWidth = 8, CompressionQuality = 80, PreserveMetaData = true };
				results = await MediaPickerImplementation.ProcessPickedFilesAsync(
					[new FileResult(originalPath), new FileResult(nextPath)], options, async (image, path) =>
					{
						if (partialPath is null)
						{
							partialPath = path;
							await WritePartialFileAsync(image, path);
							throw new IOException("Unable to finish writing the resized image.");
						}

						await PHPickerProcessedFileResult.WriteProcessedFileAsync(image, path);
					});

				Assert.Equal(2, results.Count);
				Assert.NotNull(partialPath);
				Assert.False(File.Exists(partialPath));
				Assert.Equal(originalPath, results[0].FullPath);
				using var original = await results[0].OpenReadAsync();
				using var originalBytes = new MemoryStream();
				await original.CopyToAsync(originalBytes);
				Assert.Equal(photo, originalBytes.ToArray());

				Assert.NotEqual(nextPath, results[1].FullPath);
				using var resized = await results[1].OpenReadAsync();
				using var data = NSData.FromStream(resized);
				using var source = CGImageSource.FromData(data!);
				using var image = source!.CreateImage(0, new CGImageOptions());
				Assert.NotNull(image);
				Assert.Equal(8d, (double)image.Width);
			}
			finally
			{
				if (results is not null)
				{
					foreach (var result in results)
						(result as IDisposable)?.Dispose();
				}

				PHPickerFileResult.TryDeleteTemporaryFile(partialPath);
				PHPickerFileResult.TryDeleteTemporaryFile(originalPath);
				PHPickerFileResult.TryDeleteTemporaryFile(nextPath);
			}
		}

		static async Task WritePartialFileAsync(Stream image, string path)
		{
			using var file = File.Create(path);
			var firstByte = image.ReadByte();
			Assert.InRange(firstByte, 0, byte.MaxValue);
			await file.WriteAsync(new[] { (byte)firstByte });
		}

		static byte[] CreatePhotoWithLocation()
		{
			using var format = new UIGraphicsImageRendererFormat { Scale = 1 };
			using var renderer = new UIGraphicsImageRenderer(new CGSize(32, 24), format);
			using var image = renderer.CreateImage(context => context.FillRect(new CGRect(0, 0, 32, 24)));
			using var location = new NSMutableDictionary();
			using var latitude = NSNumber.FromDouble(45);
			using var longitude = NSNumber.FromDouble(90);
			using var north = new NSString("N");
			using var east = new NSString("E");
			using var latitudeKey = new NSString("Latitude");
			using var longitudeKey = new NSString("Longitude");
			using var latitudeRefKey = new NSString("LatitudeRef");
			using var longitudeRefKey = new NSString("LongitudeRef");
			location[latitudeKey] = latitude;
			location[longitudeKey] = longitude;
			location[latitudeRefKey] = north;
			location[longitudeRefKey] = east;
			using var gpsKey = new NSString("{GPS}");
			using var properties = NSDictionary.FromObjectAndKey(location, gpsKey);
			using var data = NSMutableData.FromCapacity(0);
			using var destination = CGImageDestination.Create(data, "public.jpeg", 1);
			Assert.NotNull(destination);
			destination.AddImage(image.CGImage!, properties);
			Assert.True(destination.Close());
			using var source = CGImageSource.FromData(data);
			using var encodedProperties = source!.CopyProperties((NSDictionary?)null, 0);
			Assert.IsAssignableFrom<NSDictionary>(encodedProperties?[gpsKey]);
			return data.ToArray();
		}
	}
}
