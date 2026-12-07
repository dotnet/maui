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
		public async Task EnsurePhysicalFileResultsAsync_Reports_Missing_File_As_Managed_Exception()
		{
			var filePath = Path.Combine(FileSystem.CacheDirectory, $"{Guid.NewGuid():N}.txt");
			using var url = NSUrl.FromFilename(filePath);

			await Assert.ThrowsAsync<NSErrorException>(() =>
				FileSystemUtils.EnsurePhysicalFileResultsAsync(url).WaitAsync(TimeSpan.FromSeconds(30)));
		}
	}
}
