#nullable enable
using System;
using Microsoft.Maui.Graphics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Microsoft.Maui.Handlers
{
	public abstract partial class ViewHandler<TVirtualView, TPlatformView> : IPlatformViewHandler
	{
		public override void PlatformArrange(Rect rect) =>
			this.PlatformArrangeHandler(rect);

		public override Size GetDesiredSize(double widthConstraint, double heightConstraint) =>
			this.GetDesiredSizeFromHandler(widthConstraint, heightConstraint);

		protected override void SetupContainer()
		{
			if (PlatformView is null || ContainerView is not null)
			{
				return;
			}

			var oldParentChildren = GetParentChildren(PlatformView);

			var oldIndex = oldParentChildren?.IndexOf(PlatformView);

			if (oldIndex is int oldIdx && oldIdx >= 0)
			{
				oldParentChildren?.RemoveAt(oldIdx);
			}

			ContainerView ??= new WrapperView();
			((WrapperView)ContainerView).Child = PlatformView;

			if (oldIndex is int idx && idx >= 0)
			{
				oldParentChildren?.Insert(idx, ContainerView);
			}
			else
			{
				oldParentChildren?.Add(ContainerView);
			}
		}

		protected override void RemoveContainer()
		{
			if (PlatformView is null || ContainerView is null ||
				(PlatformView.Parent != ContainerView && VisualTreeHelper.GetParent(PlatformView) != ContainerView))
			{
				CleanupContainerView(ContainerView);
				ContainerView = null;
				return;
			}

			var oldParentChildren = GetParentChildren(ContainerView);

			var oldIndex = oldParentChildren?.IndexOf(ContainerView);
			if (oldIndex is int oldIdx && oldIdx >= 0)
			{
				oldParentChildren?.RemoveAt(oldIdx);
			}

			CleanupContainerView(ContainerView);
			ContainerView = null;

			if (oldIndex is int idx && idx >= 0)
			{
				oldParentChildren?.Insert(idx, PlatformView);
			}
			else
			{
				oldParentChildren?.Add(PlatformView);
			}

			static void CleanupContainerView(FrameworkElement? containerView)
			{
				if (containerView is WrapperView wrapperView)
				{
					wrapperView.Child = null;
					wrapperView.Dispose();
				}
			}

			static UIElementCollection? GetParentChildren(FrameworkElement view)
			{
				// A templated content host can be the visual parent without being the logical parent.
				var parent = view.Parent as Panel ?? VisualTreeHelper.GetParent(view) as Panel;
#pragma warning disable RS0030 // Prefer CachedChildren where the parent is a MauiPanel.
				return parent is MauiPanel mauiPanel ? mauiPanel.CachedChildren : parent?.Children;
#pragma warning restore RS0030 // Do not use banned APIs
			}
		}
	}
}