#nullable enable
using System;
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
			location["Latitude"] = latitude;
			location["Longitude"] = longitude;
			location["LatitudeRef"] = north;
			location["LongitudeRef"] = east;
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
