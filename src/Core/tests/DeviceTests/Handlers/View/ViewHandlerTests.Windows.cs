using System.Threading.Tasks;
using Microsoft.Maui.DeviceTests.Stubs;
using Microsoft.Maui.Platform;
using Microsoft.UI.Xaml.Media;
using Xunit;

namespace Microsoft.Maui.DeviceTests
{
	public partial class ViewHandlerTests
	{
		[Fact]
		public Task ScaleUpdatePreservesMatrix3DProjection()
		{
			return InvokeOnMainThreadAsync(() =>
			{
				var view = new StubBase();
				var handler = CreateHandler(view);
				var platformView = handler.ToPlatform();
				var projection = new Matrix3DProjection();
				platformView.Projection = projection;

				view.Scale = 0.5;
				handler.UpdateValue(nameof(IView.Scale));

				Assert.Equal(0.5, Assert.IsType<CompositeTransform>(platformView.RenderTransform).ScaleX);
				Assert.Same(projection, platformView.Projection);
			});
		}
	}
}
