using Xunit;
using System.IO;
using System.Threading.Tasks;

namespace Microsoft.Maui.Graphics.Tests
{
	public class PictureWriterNullTests
	{
		[Fact]
		public void NullPictureReturnsNullAcrossOutputFormats()
		{
			IPictureWriter writer = new UnusedWriter();
			Assert.Null(writer.SaveAsBytes(null));
			Assert.Null(writer.SaveAsStream(null));
			Assert.Null(writer.SaveAsBase64(null));
		}

		sealed class UnusedWriter : IPictureWriter
		{
			public void Save(IPicture picture, Stream stream) => throw new System.InvalidOperationException();
			public Task SaveAsync(IPicture picture, Stream stream) => throw new System.InvalidOperationException();
		}
	}
}
