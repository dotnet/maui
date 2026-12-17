using System;
using System.Collections.Generic;
using System.Text;
using Microsoft.Maui.Graphics;
using ObjCRuntime;
using UIKit;

namespace Microsoft.Maui.Handlers
{
	public partial class RefreshViewHandler : ViewHandler<IRefreshView, MauiRefreshView>
	{
		readonly MauiRefreshViewProxy _proxy = new();

		protected override MauiRefreshView CreatePlatformView()
		{
			return new MauiRefreshView
			{
				CrossPlatformLayout = VirtualView as ICrossPlatformLayout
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
			PlatformView.CrossPlatformLayout = VirtualView as ICrossPlatformLayout;
		}

		protected override void ConnectHandler(MauiRefreshView platformView)
		{
			_proxy.Connect(VirtualView, platformView);

			base.ConnectHandler(platformView);
		}

		protected override void DisconnectHandler(MauiRefreshView platformView)
		{
			_proxy.Disconnect(platformView);
			platformView.CrossPlatformLayout = null;
			platformView.RemoveFromSuperview();

			base.DisconnectHandler(platformView);
		}

		public static void MapBackground(IRefreshViewHandler handler, IRefreshView view)
			=> handler.PlatformView.RefreshControl.UpdateBackground(view);

		public static void MapIsRefreshing(IRefreshViewHandler handler, IRefreshView refreshView)
			=> handler.PlatformView.IsRefreshing = handler.VirtualView.IsRefreshing;

		public static void MapContent(IRefreshViewHandler handler, IRefreshView refreshView)
		{
			if (handler.PlatformView is not { } platformView || handler.VirtualView is not { } owner)
				return;

			var content = GetContent(owner);
			var context = handler.MauiContext;
			// Preserve the native detach callback's ordering relative to child handler creation.
			platformView.RemoveContent();
			if (!StillOwnsContent())
				return;

			var nativeContent = content is not null && context is not null ? content.ToPlatform(context) : null;
			if (!StillOwnsContent())
				return;

			if (nativeContent is not null)
				platformView.AttachContent(nativeContent);
			Platform.SemanticExtensions.ContentMapped(handler);

			bool StillOwnsContent() =>
				platformView.Handle != IntPtr.Zero
				&& ReferenceEquals(((IElementHandler)handler).PlatformView, platformView)
				&& ReferenceEquals(((IElementHandler)handler).VirtualView, owner)
				&& ReferenceEquals(handler.MauiContext, context)
				&& ReferenceEquals(GetContent(owner), content);
		}

		public static void MapRefreshColor(IRefreshViewHandler handler, IRefreshView refreshView)
			=> UpdateRefreshColor(handler);

		internal static void MapIsRefreshEnabled(IRefreshViewHandler handler, IRefreshView refreshView)
			=> handler.PlatformView.UpdateIsRefreshEnabled(refreshView.IsRefreshEnabled);

		public static void MapIsEnabled(IRefreshViewHandler handler, IRefreshView refreshView)
		{
			handler.PlatformView!.UpdateIsEnabled(refreshView.IsEnabled);

			// Also funnel through the base handler's IsEnabled mapping so UserInteractionEnabled
			// stays correctly derived from both IsEnabled and InputTransparent.
			ViewHandler.MapIsEnabled(handler, refreshView);
		}

		static IView? GetContent(IRefreshView view) =>
			(view as IContentView)?.PresentedContent ?? view.Content;

		static void UpdateRefreshColor(IRefreshViewHandler handler)
		{
			var color = handler.VirtualView?.RefreshColor?.ToColor()?.ToPlatform();

			if (color != null)
				handler.PlatformView.RefreshControl.TintColor = color;
		}

		class MauiRefreshViewProxy
		{
			WeakReference<IRefreshView>? _virtualView;

			IRefreshView? VirtualView => _virtualView is not null && _virtualView.TryGetTarget(out var v) ? v : null;

			public void Connect(IRefreshView virtualView, MauiRefreshView platformView)
			{
				_virtualView = new(virtualView);
				platformView.RefreshControl.ValueChanged += OnRefresh;
			}

			public void Disconnect(MauiRefreshView platformView)
			{
				_virtualView = null;
				platformView.RefreshControl.ValueChanged -= OnRefresh;
			}

			void OnRefresh(object? sender, EventArgs e)
			{
				if (VirtualView is IRefreshView virtualView)
					virtualView.IsRefreshing = true;
			}
		}
	}
}
