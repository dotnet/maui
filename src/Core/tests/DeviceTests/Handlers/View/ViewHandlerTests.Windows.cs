using System.Threading.Tasks;
using Microsoft.Maui.DeviceTests.Stubs;
using Microsoft.Maui.Platform;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Xunit;

namespace Microsoft.Maui.DeviceTests
{
	public partial class ViewHandlerTests
	{
		[Fact]
		public Task InitialScalePreservesStyledPlaneProjection()
		{
			return InvokeOnMainThreadAsync(() =>
			{
				var projection = new PlaneProjection { RotationY = 20 };
				var handler = new StyledProjectionStubHandler(projection);
				InitializeViewHandler(new StubBase { Scale = 0.5 }, handler);

				var platformView = handler.ToPlatform();
				Assert.Equal(0.5, Assert.IsType<CompositeTransform>(platformView.RenderTransform).ScaleX);
				Assert.Same(projection, platformView.Projection);
			});
		}

		[Fact]
		public Task RotationResetRestoresStyledPlaneProjection()
		{
			return InvokeOnMainThreadAsync(() =>
			{
				var projection = new PlaneProjection { RotationY = 20 };
				var view = new StubBase { RotationX = 30, Scale = 0.5 };
				var handler = new StyledProjectionStubHandler(projection);
				InitializeViewHandler(view, handler);

				var platformView = handler.ToPlatform();
				Assert.Equal(-30, Assert.IsType<PlaneProjection>(platformView.Projection).RotationX);

				view.RotationX = 0;
				handler.UpdateValue(nameof(IView.RotationX));

				Assert.Same(projection, platformView.Projection);
				Assert.Equal(0.5, Assert.IsType<CompositeTransform>(platformView.RenderTransform).ScaleX);
			});
		}

		[Fact]
		public Task RotationResetPreservesReplacementPlaneProjection()
		{
			return InvokeOnMainThreadAsync(() =>
			{
				var view = new StubBase { RotationX = 30, Scale = 0.5 };
				var handler = CreateHandler(view);
				var platformView = handler.ToPlatform();
				Assert.Equal(-30, Assert.IsType<PlaneProjection>(platformView.Projection).RotationX);
				var projection = new PlaneProjection { RotationY = 20 };
				platformView.Projection = projection;

				view.RotationX = 0;
				handler.UpdateValue(nameof(IView.RotationX));

				Assert.Equal(0.5, Assert.IsType<CompositeTransform>(platformView.RenderTransform).ScaleX);
				Assert.Same(projection, platformView.Projection);
			});
		}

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

		sealed class StyledProjectionStubHandler(PlaneProjection projection) : StubBaseHandler
		{
			protected override StubPlatformView CreatePlatformView()
			{
				var platformView = base.CreatePlatformView();
				var style = new Microsoft.UI.Xaml.Style(typeof(FrameworkElement));
				style.Setters.Add(new Setter { Property = UIElement.ProjectionProperty, Value = projection });
				platformView.Style = style;
				return platformView;
			}
		}
	}
}
