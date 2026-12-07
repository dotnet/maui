using System;
using System.IO;
using System.Threading.Tasks;
using Foundation;
using Microsoft.Maui.Storage;
using Xunit;

namespace Microsoft.Maui.Essentials.DeviceTests
{
	[Category("FileSystem")]
	public class FileSystem_iOS_Tests
	{
		[Fact]
		public void BookmarkDataFileResult_Create_Returns_Bookmark_Error_For_Missing_File()
		{
			var filePath = Path.Combine(FileSystem.CacheDirectory, $"{Guid.NewGuid():N}.txt");
			using var url = NSUrl.FromFilename(filePath);

			var result = BookmarkDataFileResult.Create(url, out var error);

			Assert.Null(result);
			Assert.NotNull(error);
		}

		[Fact]
		public async Task EnsurePhysicalFileResultsAsync_Reports_Bookmark_Error_As_Managed_Exception()
		{
			const string domain = "com.example.FileSystemTests.BookmarkCreation";
			const int code = 42;
			var filePath = Path.Combine(FileSystem.CacheDirectory, $"{Guid.NewGuid():N}.txt");

			try
			{
				await File.WriteAllTextAsync(filePath, "Coordinated input");
				using var url = NSUrl.FromFilename(filePath);

				var task = FileSystemUtils.EnsurePhysicalFileResultsAsync([url], FailBookmarkCreation);
				var exception = await Assert.ThrowsAsync<NSErrorException>(() => task.WaitAsync(TimeSpan.FromSeconds(30)));

				Assert.True(task.IsFaulted);
				Assert.Equal(domain, exception.Domain);
				Assert.Equal((nint)code, exception.Code);
			}
			finally
			{
				File.Delete(filePath);
			}

			static BookmarkDataFileResult FailBookmarkCreation(NSUrl _, out NSError error)
			{
				using var nativeDomain = new NSString(domain);
				error = NSError.FromDomain(nativeDomain, code);
				return null;
			}
		}

		[Fact]
		public async Task EnsurePhysicalFileResultsAsync_RoundTrips_Existing_File()
		{
			const string contents = "Contents of the coordinated file";
			var filePath = Path.Combine(FileSystem.CacheDirectory, $"{Guid.NewGuid():N}.txt");

			try
			{
				await File.WriteAllTextAsync(filePath, contents);
				using var url = NSUrl.FromFilename(filePath);

				var results = await FileSystemUtils.EnsurePhysicalFileResultsAsync(url).WaitAsync(TimeSpan.FromSeconds(30));
				var result = Assert.IsType<BookmarkDataFileResult>(Assert.Single(results));
				using var stream = await result.OpenReadAsync();
				using var reader = new StreamReader(stream);

				Assert.Equal(contents, await reader.ReadToEndAsync());
			}
			finally
			{
				File.Delete(filePath);
			}
		}
	}
}
