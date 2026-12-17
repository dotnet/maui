using System;
using PlatformView = Microsoft.Maui.Platform.ContentView;

namespace Microsoft.Maui.Handlers
{
	public partial class SwipeItemViewHandler : ViewHandler<ISwipeItemView, ContentView>, ISwipeItemViewHandler
	{
		protected override ContentView CreatePlatformView()
		{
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

			_ = VirtualView ?? throw new InvalidOperationException($"{nameof(VirtualView)} should have been set by base class.");
			_ = PlatformView ?? throw new InvalidOperationException($"{nameof(PlatformView)} should have been set by base class.");

			PlatformView.CrossPlatformLayout = VirtualView;
			PlatformView.View = VirtualView;
		}

		bool UpdateContent()
		{
			var host = PlatformView ?? throw new InvalidOperationException($"{nameof(PlatformView)} should have been set by base class.");
			var owner = VirtualView ?? throw new InvalidOperationException($"{nameof(VirtualView)} should have been set by base class.");
			var context = MauiContext ?? throw new InvalidOperationException($"{nameof(MauiContext)} should have been set by base class.");

			// Cleanup the old view when reused
			host.ClearSubviews();

			if (owner.PresentedContent is IView view)
			{
				var contentView = view.ToPlatform(context);
				if (host.Handle == IntPtr.Zero || !ReferenceEquals(((IElementHandler)this).PlatformView, host)
					|| !ReferenceEquals(((IElementHandler)this).VirtualView, owner)
					|| !ReferenceEquals(MauiContext, context)
					|| !ReferenceEquals(owner.PresentedContent, view))
					return false;

				host.AddSubview(contentView);
			}

			return true;
		}

		public static void MapContent(ISwipeItemViewHandler handler, ISwipeItemView page)
		{
			if (handler is SwipeItemViewHandler platformHandler && platformHandler.UpdateContent())
				Platform.SemanticExtensions.ContentMapped(handler);
		}

		public static void MapVisibility(ISwipeItemViewHandler handler, ISwipeItemView view)
		{
			var swipeView = handler.PlatformView.GetParentOfType<MauiSwipeView>();
			swipeView?.UpdateIsVisibleSwipeItem(view);

			handler.PlatformView.UpdateVisibility(view.Visibility);
		}
	}
}
