using System.Threading.Tasks;
using Android.Content;
using Android.Views;
using Android.Widget;
using Java.Interop;
using Microsoft.Maui.DeviceTests.Stubs;
using Microsoft.Maui.Handlers;
using Xunit;
using AColor = Android.Graphics.Color;
using AView = Android.Views.View;

namespace Microsoft.Maui.DeviceTests
{
	public partial class ViewHandlerTests
	{
		[Theory]
		[InlineData(false, double.NaN, 1)]
		[InlineData(true, double.NaN, 1)]
		[InlineData(false, double.PositiveInfinity, 1)]
		[InlineData(true, double.PositiveInfinity, 1)]
		[InlineData(false, 1, double.NegativeInfinity)]
		[InlineData(true, 1, double.NegativeInfinity)]
		[InlineData(false, 2, 1e100)]
		[InlineData(true, 2, 1e100)]
		public Task InvalidScaleProductsPreserveNativeScaleOnUpdate(bool wrapped, double scale, double axisScale)
		{
			return InvokeOnMainThreadAsync(() =>
			{
				var view = new StubBase { InputTransparent = wrapped };
				var handler = new StubBaseHandler();
				InitializeViewHandler(view, handler);
				using var nativeView = handler.PlatformView;
				using var container = handler.ContainerView;
				if (wrapped)
					Assert.IsType<WrapperView>(container);
				else
					Assert.Null(container);
				var transformView = container ?? nativeView;
				transformView.ScaleX = 3;
				transformView.ScaleY = 4;

				view.Scale = scale;
				view.ScaleX = axisScale;
				view.ScaleY = axisScale;
				handler.UpdateValue(nameof(IView.Scale));
				handler.UpdateValue(nameof(IView.ScaleX));
				handler.UpdateValue(nameof(IView.ScaleY));

				Assert.Equal(3f, transformView.ScaleX);
				Assert.Equal(4f, transformView.ScaleY);

				view.Scale = 2;
				view.ScaleX = 0;
				view.ScaleY = -3;
				handler.UpdateValue(nameof(IView.ScaleX));
				handler.UpdateValue(nameof(IView.ScaleY));

				Assert.Equal(0f, transformView.ScaleX);
				Assert.Equal(-6f, transformView.ScaleY);
			});
		}

		[Theory]
		[InlineData(false, 1, double.NaN, 2, 3f, 2f)]
		[InlineData(true, 1, double.NaN, 2, 3f, 2f)]
		[InlineData(false, 1, 2, double.NegativeInfinity, 2f, 4f)]
		[InlineData(true, 1, 2, double.NegativeInfinity, 2f, 4f)]
		[InlineData(false, double.PositiveInfinity, 1, 1, 3f, 4f)]
		[InlineData(true, double.PositiveInfinity, 1, 1, 3f, 4f)]
		[InlineData(false, 2, 1e100, -1e100, 3f, 4f)]
		[InlineData(true, 2, 1e100, -1e100, 3f, 4f)]
		public Task InvalidScaleProductsPreserveNativeScaleOnInitialize(bool wrapped, double scale, double scaleX, double scaleY, float expectedX, float expectedY)
		{
			return InvokeOnMainThreadAsync(() =>
			{
				using var nativeView = new AView(MauiContext.Context);
				using var wrapper = wrapped ? new WrapperView(MauiContext.Context) : null;
				wrapper?.AddView(nativeView);
				var transformView = (AView)wrapper ?? nativeView;
				transformView.ScaleX = 3;
				transformView.ScaleY = 4;

				var view = new StubBase { Scale = scale, ScaleX = scaleX, ScaleY = scaleY };
				nativeView.Initialize(view);

				Assert.Equal(expectedX, transformView.ScaleX);
				Assert.Equal(expectedY, transformView.ScaleY);

				view.Scale = 2;
				view.ScaleX = -3;
				view.ScaleY = 0;
				nativeView.Initialize(view);

				Assert.Equal(-6f, transformView.ScaleX);
				Assert.Equal(0f, transformView.ScaleY);
				if (wrapped)
				{
					Assert.Equal(1f, nativeView.ScaleX);
					Assert.Equal(1f, nativeView.ScaleY);
				}
			});
		}

		[Fact]
		public async Task ChildIsVisibleIfWrapperIsVisible()
		{
			await InvokeOnMainThreadAsync(() =>
			{
				var child = new Button(MauiContext.Context);
				child.Visibility = ViewStates.Gone;

				var wrapper = new WrapperView(MauiContext.Context);
				wrapper.Visibility = ViewStates.Gone;
				wrapper.AddView(child);

				Assert.Equal(ViewStates.Gone, wrapper.Visibility);
				Assert.Equal(ViewStates.Gone, child.Visibility);

				wrapper.Visibility = ViewStates.Visible;

				Assert.Equal(ViewStates.Visible, wrapper.Visibility);
				Assert.Equal(ViewStates.Visible, child.Visibility);
			});
		}

		[Fact]
		public async Task ShadowInvalidationOnlyFollowsImmediateChild()
		{
			await InvokeOnMainThreadAsync(() =>
			{
				var wrapper = new WrapperView(MauiContext.Context);
				var child = new AView(MauiContext.Context);
				var descendant = new AView(MauiContext.Context);

				wrapper.SetSolidShadow(10, 0, 0, AColor.Black.ToArgb());

				Assert.True(wrapper.ShouldInvalidateShadow(child, child));
				Assert.False(wrapper.ShouldInvalidateShadow(child, descendant));

				wrapper.SetNoShadow();

				Assert.False(wrapper.ShouldInvalidateShadow(child, child));
			});
		}

		[Fact]
		public async Task OpacityChangesOnShadowedWrapperInvalidateWithoutCreatingGlobalReferences()
		{
			await InvokeOnMainThreadAsync(async () =>
			{
				var wrapper = new InvalidationCountingWrapperView(MauiContext.Context);
				wrapper.AddView(new AView(MauiContext.Context));
				wrapper.Shadow = new ShadowStub { Paint = new SolidPaint(Colors.Black), Radius = 10, Opacity = 1 };

				await wrapper.AttachAndRun(async () =>
				{
					wrapper.InvalidateCount = 0;
					var globalRefsBefore = JniRuntime.CurrentRuntime.GlobalReferenceCount;

					// One synchronous burst, the way an opacity animation writes frame after frame.
					for (int i = 0; i < 200; i++)
					{
						wrapper.UpdateOpacity(i % 2 == 0 ? 0.5 : 1.0);
					}

					var newGlobalRefs = JniRuntime.CurrentRuntime.GlobalReferenceCount - globalRefsBefore;
					Assert.True(newGlobalRefs < 20, $"200 opacity changes created {newGlobalRefs} JNI global references.");

					// The shadow still has to be redrawn after the opacity changes.
					for (int i = 0; i < 60 && wrapper.InvalidateCount == 0; i++)
					{
						await Task.Delay(16);
					}

					Assert.True(wrapper.InvalidateCount > 0, "The shadowed wrapper was not invalidated after its opacity changed.");
				});
			});
		}

		class InvalidationCountingWrapperView : WrapperView
		{
			public InvalidationCountingWrapperView(Context context) : base(context)
			{
			}

			public int InvalidateCount { get; set; }

			public override void Invalidate()
			{
				InvalidateCount++;
				base.Invalidate();
			}
		}
	}
}