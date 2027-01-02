using System.Collections.Generic;
using System.Threading.Tasks;
using Android.Content;
using Android.Views;
using Android.Widget;
using AndroidX.RecyclerView.Widget;
using Java.Interop;
using Microsoft.Maui.DeviceTests.Stubs;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Platform;
using Xunit;
using AColor = Android.Graphics.Color;
using AView = Android.Views.View;

namespace Microsoft.Maui.DeviceTests
{
	public partial class ViewHandlerTests
	{
		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task DeferredLayoutRequestsAreCoalescedPerView(bool duringViewLayout)
		{
			await InvokeOnMainThreadAsync(() =>
			{
				using var outer = new LayoutTrackingRecyclerView(MauiContext.Context);
				using var inner = new RecyclerView(MauiContext.Context);
				using var container = new FrameLayout(MauiContext.Context);
				using var first = new LayoutRequestTrackingView(MauiContext.Context);
				using var second = new LayoutRequestTrackingView(MauiContext.Context);
				outer.SetLayoutManager(new LinearLayoutManager(MauiContext.Context));
				inner.SetLayoutManager(new LinearLayoutManager(MauiContext.Context));
				outer.AddView(inner, new RecyclerView.LayoutParams(100, 100));
				inner.AddView(container, new RecyclerView.LayoutParams(100, 100));
				container.AddView(first);
				container.AddView(second);

				for (var pass = 0; pass < 2; pass++)
				{
					outer.ComputingLayout = !duringViewLayout;
					first.DuringLayout = second.DuringLayout = duringViewLayout;
					var firstRequests = first.LayoutRequests;
					var secondRequests = second.LayoutRequests;

					for (var mapping = 0; mapping < 7; mapping++)
					{
						first.RequestLayoutIfNeeded();
						second.RequestLayoutIfNeeded();
					}

					Assert.Single(first.PendingRequests);
					Assert.Single(second.PendingRequests);
					Assert.Equal(firstRequests, first.LayoutRequests);
					Assert.Equal(secondRequests, second.LayoutRequests);

					// A retry which still encounters layout must leave exactly one replacement.
					first.ReplayRequest();
					Assert.Single(first.PendingRequests);
					Assert.Equal(firstRequests, first.LayoutRequests);

					outer.ComputingLayout = false;
					first.DuringLayout = second.DuringLayout = false;
					first.RequestLayoutIfNeeded();
					Assert.Equal(firstRequests + 1, first.LayoutRequests);

					first.ReplayRequest();
					second.ReplayRequest();
					Assert.Empty(first.PendingRequests);
					Assert.Empty(second.PendingRequests);
					Assert.Equal(firstRequests + 2, first.LayoutRequests);
					Assert.Equal(secondRequests + 1, second.LayoutRequests);
				}
			});
		}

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
		public async Task ShadowWithNullColorClearsExistingShadow()
		{
			await InvokeOnMainThreadAsync(() =>
			{
				var wrapper = new WrapperView(MauiContext.Context);
				var child = new AView(MauiContext.Context);
				wrapper.AddView(child);
				wrapper.Shadow = new ShadowStub { Paint = new SolidPaint(Colors.Black), Opacity = 1 };

				Assert.True(wrapper.ShouldInvalidateShadow(child, child));

				wrapper.Shadow = new ShadowStub { Paint = new SolidPaint(), Opacity = 1 };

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

		class LayoutTrackingRecyclerView : RecyclerView
		{
			public LayoutTrackingRecyclerView(Context context) : base(context)
			{
			}

			public bool ComputingLayout { get; set; }

			public override bool IsComputingLayout => ComputingLayout;
		}

		class LayoutRequestTrackingView : AView
		{
			public LayoutRequestTrackingView(Context context) : base(context)
			{
			}

			public bool DuringLayout { get; set; }
			public override bool IsInLayout => DuringLayout;
			public int LayoutRequests { get; private set; }
			public List<Java.Lang.IRunnable> PendingRequests { get; } = new();

			public override bool Post(Java.Lang.IRunnable action)
			{
				PendingRequests.Add(action);
				return true;
			}

			public override void RequestLayout()
			{
				LayoutRequests++;
				base.RequestLayout();
			}

			public void ReplayRequest()
			{
				using var request = PendingRequests[0];
				PendingRequests.RemoveAt(0);
				request.Run();
			}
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