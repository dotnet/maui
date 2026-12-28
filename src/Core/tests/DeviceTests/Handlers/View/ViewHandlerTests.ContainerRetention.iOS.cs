using System;
using System.Threading.Tasks;
using CoreGraphics;
using Microsoft.Maui.DeviceTests.Stubs;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Platform;
using UIKit;
using Xunit;

namespace Microsoft.Maui.DeviceTests
{
	public partial class ViewHandlerTests
	{
		[Fact]
		public async Task ClearingClipRemovesWrapperAndRestoresParentSlotByDefault()
		{
			await RunWithIdleWrapperRetention(false, async () =>
			{
				var view = new StubBase();
				var handler = await CreateHandlerAsync(view);

				await InvokeOnMainThreadAsync(() =>
				{
					var parent = CreateParentWithSiblings(handler.PlatformView);

					SetClip(handler, view, CreateClip());
					var wrapper = Assert.IsType<WrapperView>(handler.ContainerView);
					Assert.Same(wrapper, handler.PlatformView.Superview);
					Assert.Same(wrapper, parent.Subviews[1]);

					SetClip(handler, view, null);

					Assert.False(handler.HasContainer);
					Assert.Null(handler.ContainerView);
					Assert.Null(wrapper.Superview);
					Assert.Same(parent, handler.PlatformView.Superview);
					Assert.Same(handler.PlatformView, parent.Subviews[1]);
					Assert.Same(handler.PlatformView, view.ToPlatform());
					Assert.Null(handler.PlatformView.Layer.Mask);
				});
			});
		}

		[Fact]
		public async Task ClearingShadowRemovesWrapperByDefault()
		{
			await RunWithIdleWrapperRetention(false, async () =>
			{
				var view = new StubBase();
				var handler = await CreateHandlerAsync(view);

				await InvokeOnMainThreadAsync(() =>
				{
					var parent = CreateParentWithSiblings(handler.PlatformView);

					SetShadow(handler, view, CreateShadow());
					var wrapper = Assert.IsType<WrapperView>(handler.ContainerView);
					Assert.True(wrapper.Layer.ShadowOpacity > 0);

					SetShadow(handler, view, null);

					Assert.False(handler.HasContainer);
					Assert.Null(handler.ContainerView);
					Assert.Null(wrapper.Superview);
					Assert.Same(parent, handler.PlatformView.Superview);
					Assert.Same(handler.PlatformView, parent.Subviews[1]);
					Assert.Same(handler.PlatformView, view.ToPlatform());
				});
			});
		}

		[Fact]
		public async Task ClearingShadowPaintClearsLayerWithoutRemovingShadow()
		{
			var view = new StubBase();
			var handler = await CreateHandlerAsync(view);

			await InvokeOnMainThreadAsync(() =>
			{
				var shadow = CreateShadow();
				SetShadow(handler, view, shadow);
				var wrapper = Assert.IsType<WrapperView>(handler.ContainerView);
				Assert.True(wrapper.Layer.ShadowOpacity > 0);

				shadow.Paint = null;
				SetShadow(handler, view, shadow);

				Assert.Same(wrapper, handler.ContainerView);
				Assert.Equal(0, wrapper.Layer.ShadowOpacity);

				shadow.Paint = new SolidPaint(Colors.Black);
				SetShadow(handler, view, shadow);
				Assert.True(wrapper.Layer.ShadowOpacity > 0);
			});
		}

		[Fact]
		public async Task OptInRetainsIdleWrapperAcrossClipAndShadowToggles()
		{
			await RunWithIdleWrapperRetention(true, async () =>
			{
				var view = new StubBase();
				var handler = await CreateHandlerAsync(view);

				await InvokeOnMainThreadAsync(() =>
				{
					var parent = CreateParentWithSiblings(handler.PlatformView);

					SetClip(handler, view, CreateClip());
					var wrapper = Assert.IsType<WrapperView>(handler.ContainerView);
					Assert.NotNull(handler.PlatformView.Layer.Mask);

					SetClip(handler, view, null);

					Assert.True(handler.HasContainer);
					Assert.Same(wrapper, handler.ContainerView);
					Assert.Same(wrapper, handler.PlatformView.Superview);
					Assert.Same(wrapper, parent.Subviews[1]);
					Assert.Same(wrapper, view.ToPlatform());
					Assert.Null(wrapper.Clip);
					Assert.Null(handler.PlatformView.Layer.Mask);

					SetShadow(handler, view, CreateShadow());
					Assert.Same(wrapper, handler.ContainerView);
					Assert.True(wrapper.Layer.ShadowOpacity > 0);

					SetShadow(handler, view, null);
					Assert.Same(wrapper, handler.ContainerView);
					Assert.Equal(0, wrapper.Layer.ShadowOpacity);

					SetClip(handler, view, CreateClip());
					Assert.Same(wrapper, handler.ContainerView);
					Assert.NotNull(wrapper.Clip);
					Assert.NotNull(handler.PlatformView.Layer.Mask);

					SetClip(handler, view, null);
					handler.HasContainer = false;

					Assert.Null(handler.ContainerView);
					Assert.Null(wrapper.Superview);
					Assert.Same(handler.PlatformView, parent.Subviews[1]);
					Assert.Same(handler.PlatformView, view.ToPlatform());
				});
			});
		}

		[Fact]
		public async Task OptInRetainedWrapperIsRemovedWhenHandlerDisconnects()
		{
			await RunWithIdleWrapperRetention(true, async () =>
			{
				var view = new StubBase();
				var handler = await CreateHandlerAsync(view);

				await InvokeOnMainThreadAsync(() =>
				{
					var platformView = handler.PlatformView;
					var parent = CreateParentWithSiblings(platformView);

					SetClip(handler, view, CreateClip());
					SetClip(handler, view, null);
					var wrapper = Assert.IsType<WrapperView>(handler.ContainerView);

					((IElementHandler)handler).DisconnectHandler();

					Assert.False(handler.HasContainer);
					Assert.Null(handler.ContainerView);
					Assert.Null(wrapper.Superview);
					Assert.Same(platformView, parent.Subviews[1]);
				});
			});
		}

		[Fact]
		public async Task OptInDoesNotRetainWrapperAfterPlatformViewIsReparented()
		{
			await RunWithIdleWrapperRetention(true, async () =>
			{
				var view = new StubBase();
				var handler = await CreateHandlerAsync(view);

				await InvokeOnMainThreadAsync(() =>
				{
					SetClip(handler, view, CreateClip());
					var wrapper = Assert.IsType<WrapperView>(handler.ContainerView);

					using var otherParent = new UIView();
					otherParent.AddSubview(handler.PlatformView);

					SetClip(handler, view, null);

					Assert.False(handler.HasContainer);
					Assert.Null(handler.ContainerView);
					Assert.Same(otherParent, handler.PlatformView.Superview);
				});
			});
		}

		[Fact]
		public async Task OptInDoesNotRetainCustomWrapperSubclass()
		{
			await RunWithIdleWrapperRetention(true, async () =>
			{
				var view = new StubBase();
				var handler = await InvokeOnMainThreadAsync(() => CreateHandler<CustomWrapperStubHandler>(view));

				await InvokeOnMainThreadAsync(() =>
				{
					var parent = CreateParentWithSiblings(handler.PlatformView);

					SetClip(handler, view, CreateClip());
					var wrapper = Assert.IsType<CustomWrapperView>(handler.ContainerView);
					Assert.Same(wrapper, parent.Subviews[1]);

					SetClip(handler, view, null);

					Assert.False(handler.HasContainer);
					Assert.Null(handler.ContainerView);
					Assert.Same(handler.PlatformView, parent.Subviews[1]);
				});
			});
		}

		[Fact]
		public async Task WrapperViewLaysOutCurrentFirstSubviewAfterSubviewChanges()
		{
			await InvokeOnMainThreadAsync(() =>
			{
				using var wrapper = new WrapperView(new CGRect(0, 0, 100, 50));
				using var first = new UIView();
				using var inserted = new UIView();

				wrapper.AddSubview(first);
				wrapper.LayoutSubviews();
				Assert.Equal(wrapper.Bounds, first.Frame);

				wrapper.InsertSubview(inserted, 0);
				wrapper.Frame = new CGRect(0, 0, 120, 60);
				wrapper.LayoutSubviews();
				Assert.Equal(wrapper.Bounds, inserted.Frame);
				Assert.NotEqual(wrapper.Bounds, first.Frame);

				inserted.RemoveFromSuperview();
				wrapper.Frame = new CGRect(0, 0, 140, 70);
				wrapper.LayoutSubviews();
				Assert.Equal(wrapper.Bounds, first.Frame);

				first.RemoveFromSuperview();
				wrapper.Frame = new CGRect(0, 0, 160, 80);
				wrapper.LayoutSubviews();
				Assert.Equal(new CGRect(0, 0, 140, 70), first.Frame);
			});
		}

		[Fact]
		public async Task WrapperViewMasksCurrentFirstSubviewAfterSubviewChanges()
		{
			await InvokeOnMainThreadAsync(() =>
			{
				using var wrapper = new WrapperView(new CGRect(0, 0, 100, 50));
				using var first = new UIView();
				using var replacement = new UIView();

				wrapper.AddSubview(first);
				wrapper.LayoutSubviews();

				first.RemoveFromSuperview();
				wrapper.AddSubview(replacement);
				wrapper.Clip = CreateClip();

				Assert.NotNull(replacement.Layer.Mask);
				Assert.Null(first.Layer.Mask);
			});
		}

		[Fact]
		public async Task WrapperViewKeepsContentFirstWhenBorderIsBroughtToFront()
		{
			await InvokeOnMainThreadAsync(() =>
			{
				using var wrapper = new WrapperView(new CGRect(0, 0, 100, 50));
				using var content = new UIView();

				wrapper.AddSubview(content);
				wrapper.Border = new RetentionBorderStrokeStub();
				wrapper.LayoutSubviews();

				Assert.Same(content, wrapper.Subviews[0]);
				Assert.Equal(wrapper.Bounds, content.Frame);

				wrapper.Clip = CreateClip();
				Assert.NotNull(content.Layer.Mask);
			});
		}

		static async Task RunWithIdleWrapperRetention(bool enabled, Func<Task> test)
		{
			var original = RuntimeFeature.IsiOSIdleWrapperViewRetentionEnabled;
			RuntimeFeature.IsiOSIdleWrapperViewRetentionEnabled = enabled;
			try
			{
				await test();
			}
			finally
			{
				RuntimeFeature.IsiOSIdleWrapperViewRetentionEnabled = original;
			}
		}

		static UIView CreateParentWithSiblings(UIView platformView)
		{
			var parent = new UIView();
			parent.AddSubview(new UIView());
			parent.AddSubview(platformView);
			parent.AddSubview(new UIView());
			return parent;
		}

		static EllipseGeometryStub CreateClip() =>
			new EllipseGeometryStub(new Point(50, 25), 50, 25);

		static ShadowStub CreateShadow() =>
			new ShadowStub { Radius = 4, Opacity = 0.5f, Paint = new SolidPaint(Colors.Black), Offset = new Point(2, 2) };

		static void SetClip(IViewHandler handler, StubBase view, IShape clip)
		{
			view.Clip = clip;
			handler.UpdateValue(nameof(IView.Clip));
		}

		static void SetShadow(IViewHandler handler, StubBase view, IShadow shadow)
		{
			view.Shadow = shadow;
			handler.UpdateValue(nameof(IView.Shadow));
		}

		class CustomWrapperView : WrapperView
		{
		}

		class RetentionBorderStrokeStub : IBorderStroke
		{
			public IShape Shape { get; set; } = CreateClip();
			public Paint Stroke { get; set; } = new SolidPaint(Colors.Red);
			public double StrokeThickness { get; set; } = 1;
			public LineCap StrokeLineCap { get; set; }
			public LineJoin StrokeLineJoin { get; set; }
			public float[] StrokeDashPattern { get; set; }
			public float StrokeDashOffset { get; set; }
			public float StrokeMiterLimit { get; set; }
		}

		class CustomWrapperStubHandler : StubBaseHandler
		{
			protected override void SetupContainer()
			{
				if (PlatformView is null || ContainerView is not null)
					return;

				var parent = PlatformView.Superview;
				var index = parent?.IndexOfSubview(PlatformView) ?? -1;
				PlatformView.RemoveFromSuperview();

				ContainerView = new CustomWrapperView();
				ContainerView.AddSubview(PlatformView);

				if (index >= 0)
					parent!.InsertSubview(ContainerView, index);
			}
		}
	}
}
