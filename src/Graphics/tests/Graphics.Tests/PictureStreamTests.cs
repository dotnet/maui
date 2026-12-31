using System.IO;
using System.Threading.Tasks;
using Xunit;

namespace Microsoft.Maui.Graphics.Tests;

public class PictureStreamTests
{
	[Theory]
	[InlineData(false, 0)]
	[InlineData(true, 0)]
	[InlineData(false, 2)]
	[InlineData(true, 2)]
	[InlineData(false, 4)]
	[InlineData(true, 4)]
	public async Task ReadsOnlyRemainingBytesAndAdvancesPosition(bool asyncRead, int position)
	{
		var reader = new RecordingReader();
		using var stream = new MemoryStream(new byte[] { 1, 2, 3, 4 });
		stream.Position = position;
		if (asyncRead)
			await reader.ReadAsync(stream);
		else
			reader.Read(stream);
		Assert.Equal(new byte[] { 1, 2, 3, 4 }[position..], reader.Data);
		Assert.Equal(stream.Length, stream.Position);
		Assert.True(stream.CanRead);
	}

	sealed class RecordingReader : IPictureReader
	{
		public byte[] Data { get; set; }

		public IPicture Read(byte[] data)
		{
			Data = data;
			return new StandardPicture(0, 0, 1, 1, null);
		}
	}
}
