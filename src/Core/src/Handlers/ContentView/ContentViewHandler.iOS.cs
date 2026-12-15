using System;
using PlatformView = UIKit.UIView;

namespace Microsoft.Maui.Handlers
{
	public partial class ContentViewHandler : ViewHandler<IContentView, ContentView>
	{
		protected override ContentView CreatePlatformView()
		{
			_ = VirtualView ?? throw new InvalidOperationException($"{nameof(VirtualView)} must be set to create a {nameof(ContentView)}");
			_ = MauiContext ?? throw new InvalidOperationException($"{nameof(MauiContext)} cannot be null");

			return new ContentView
			{
				CrossPlatformLayout = VirtualView
			};
		}

		public override void SetVirtualView(IView view)
		{
			base.SetVirtualView(view);
			if (!ReferenceEquals(((IElementHandler)this).VirtualView, view))
				return;

			_ = PlatformView ?? throw new InvalidOperationException($"{nameof(PlatformView)} should have been set by base class.");
			_ = VirtualView ?? throw new InvalidOperationException($"{nameof(VirtualView)} should have been set by base class.");

			PlatformView.View = view;
			PlatformView.CrossPlatformLayout = VirtualView;
		}

		static bool UpdateContent(IContentViewHandler handler)
		{
			var host = handler.PlatformView ?? throw new InvalidOperationException($"{nameof(PlatformView)} should have been set by base class.");
			var owner = handler.VirtualView ?? throw new InvalidOperationException($"{nameof(VirtualView)} should have been set by base class.");
			var context = handler.MauiContext ?? throw new InvalidOperationException($"{nameof(MauiContext)} should have been set by base class.");

			// Cleanup the old view when reused
			host.ClearSubviews();

			if (owner.PresentedContent is IView view)
			{
				var platformView = view.ToPlatform(context);
				// The child's mappings can change the owner or replace its content.
				if (host.Handle == IntPtr.Zero || !ReferenceEquals(((IElementHandler)handler).PlatformView, host)
					|| !ReferenceEquals(((IElementHandler)handler).VirtualView, owner)
					|| !ReferenceEquals(handler.MauiContext, context)
					|| !ReferenceEquals(owner.PresentedContent, view))
					return false;

				platformView.RemoveFromSuperview();
				host.AddSubview(platformView);

				if (view.FlowDirection == FlowDirection.MatchParent)
				{
					platformView.UpdateFlowDirection(view);
				}

				// we need to trigger an invalidation of ancestor measures after the view has been added
				// so that it can walk up the hierarchy
				platformView.InvalidateAncestorsMeasures();
			}
			else
			{
				var bounds = host.Bounds;
				if (owner.PresentedContent is null && (bounds.Width > 0 || bounds.Height > 0))
				{
					// // When content is removed, we need to invalidate measures so the ContentView can resize to 0x0
					// // Only invalidate if the ContentView actually had a non-zero size (optimization to avoid unnecessary invalidation)
					// // Invalidate both the ContentView itself and its ancestors
					host.InvalidateMeasure();
				}

			}

			return true;
		}

		public static partial void MapContent(IContentViewHandler handler, IContentView page)
		{
			if (UpdateContent(handler))
				Platform.SemanticExtensions.ContentMapped(handler);
		}

		protected override void DisconnectHandler(ContentView platformView)
		{
			platformView.CrossPlatformLayout = null;
			platformView.RemoveFromSuperview();
			base.DisconnectHandler(platformView);
		}
	}
}
