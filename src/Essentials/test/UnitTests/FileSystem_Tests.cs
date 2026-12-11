using System.IO;
using System.Threading.Tasks;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Storage;
using Xunit;

namespace Tests
{
	public class FileSystem_Tests
	{
		[Fact]
		public void FileSystem_Fail_On_NetStandard()
		{
			Assert.Throws<NotImplementedInReferenceAssemblyException>(() => FileSystem.AppDataDirectory);
		}

		[Fact]
		public async Task OpenAppPackageFileAsync_Fail_On_NetStandard()
		{
			await Assert.ThrowsAsync<NotImplementedInReferenceAssemblyException>(() => FileSystem.OpenAppPackageFileAsync("filename.txt"));
		}

		[Fact]
		public async Task FileResult_OpenReadAsync_ReadsLocalFile()
		{
			var path = Path.GetTempFileName();
			try
			{
				const string contents = "FileResult content";
				File.WriteAllText(path, contents);

				using var stream = await new FileResult(path).OpenReadAsync();
				using var reader = new StreamReader(stream);
				Assert.Equal(contents, await reader.ReadToEndAsync(TestContext.Current.CancellationToken));
			}
			finally
			{
				File.Delete(path);
			}
		}

		[Theory]
		[InlineData("sample.txt", "text/plain")]
		[InlineData("photo.JPG", "image/jpeg")]
		[InlineData("sample.unknown", "application/octet-stream")]
		public void FileResult_ContentType_UsesFileExtension(string path, string contentType)
		{
			Assert.Equal(contentType, new FileResult(path).ContentType);
		}

		[Fact]
		public void FileResult_CopyConstructor_PreservesMetadata()
		{
			var file = new FileResult("sample.txt", "application/custom") { FileName = "display.txt" };

			var copy = new FileResult(file);

			Assert.Equal(file.FullPath, copy.FullPath);
			Assert.Equal(file.ContentType, copy.ContentType);
			Assert.Equal(file.FileName, copy.FileName);
		}

		[Theory]
		[InlineData(null, "")]
		[InlineData("", "")]
		[InlineData(".", ".")]
		[InlineData(".txt", ".txt")]
		[InlineData("*.txt", ".txt")]
		[InlineData("*.*", ".*")]
		[InlineData("txt", ".txt")]
		[InlineData("test.txt", ".test.txt")]
		[InlineData("test.", ".test.")]
		[InlineData("....txt", ".txt")]
		[InlineData("******txt", ".txt")]
		[InlineData("******.txt", ".txt")]
		[InlineData("******.......txt", ".txt")]
		public void Extensions_Clean_Correctly_Cleans_Extensions(string input, string output)
		{
			var cleaned = FileExtensions.Clean(input);

			Assert.Equal(output, cleaned);
		}
	}
}
