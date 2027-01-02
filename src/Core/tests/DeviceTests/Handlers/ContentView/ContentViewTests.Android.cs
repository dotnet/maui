using System;
using System.Threading.Tasks;
using Microsoft.Maui.DeviceTests.Stubs;
using Xunit;

namespace Microsoft.Maui.DeviceTests.Handlers.ContentView
{
	public partial class ContentViewTests
	{
		[Fact]
		public Task DisconnectHandlerSkipsDisposedPlatformView()
		{
			return InvokeOnMainThreadAsync(() =>
			{
				var handler = CreateHandler(new ContentViewStub { Content = new LabelStub() });
				handler.PlatformView.Dispose();
				Assert.Equal(IntPtr.Zero, handler.PlatformView.Handle);

				((IElementHandler)handler).DisconnectHandler();
			});
		}
	}
}
