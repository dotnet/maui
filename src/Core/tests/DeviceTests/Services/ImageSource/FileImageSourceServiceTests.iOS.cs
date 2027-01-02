#nullable enable

using Microsoft.Maui.Controls;
using Xunit;

namespace Microsoft.Maui.DeviceTests
{
	public partial class FileImageSourceServiceTests
	{
		[Theory]
		[InlineData(null)]
		[InlineData("")]
		public void EmptyFileImageSourceHasNoPlatformImage(string? file)
		{
			var source = new FileImageSource { File = file };

			Assert.Null(source.GetPlatformImage());
		}
	}
}