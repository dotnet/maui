using System;
using CoreGraphics;
using Microsoft.Maui.Graphics;
using UIKit;

namespace Microsoft.Maui.Handlers
{
	public partial class ViewHandler<TVirtualView, TPlatformView> : IPlatformViewHandler
	{
		public new WrapperView? ContainerView
		{
			get => (WrapperView?)base.ContainerView;
			protected set => base.ContainerView = value;
		}

		/// <inheritdoc/>
		protected override void ValidateContainerView(UIView containerView)
		{
			if (containerView is not WrapperView)
			{
				throw new ArgumentException(
					$"The container view must be a {nameof(WrapperView)} because {GetType().Name} exposes {nameof(ContainerView)} as a {nameof(WrapperView)}.",
					nameof(containerView));
			}

			base.ValidateContainerView(containerView);
		}

		// Only the stock WrapperView created by SetupContainer is known to be inert once its
		// clip, shadow and border are cleared; custom containers keep the remove-on-demand behavior.
		private protected override bool CanRetainUnneededContainer =>
			ContainerView is { } containerView &&
			containerView.GetType() == typeof(WrapperView) &&
			PlatformView?.Superview == containerView;

		public UIViewController? ViewController { get; set; }

		public override void PlatformArrange(Rect rect) =>
			this.PlatformArrangeHandler(rect);

		public override Size GetDesiredSize(double widthConstraint, double heightConstraint) =>
			this.GetDesiredSizeFromHandler(widthConstraint, heightConstraint);

		protected override void SetupContainer() => SetupContainer(static bounds => new WrapperView(bounds));

		private protected void SetupContainer(Func<CGRect, WrapperView> createWrapperView)
		{
			if (PlatformView == null || ContainerView != null)
				return;

			var oldParent = (UIView?)PlatformView.Superview;

			var oldIndex = oldParent?.IndexOfSubview(PlatformView);
			PlatformView.RemoveFromSuperview();

			ContainerView = createWrapperView(PlatformView.Bounds);
			ContainerView.HostedViewParent.AddSubview(PlatformView);

			// Re-apply transforms from the cross-platform view model so the wrapper
			// becomes the transform owner when shadows require a container.
			ContainerView.UpdateTransformation(VirtualView);
			PlatformView.ResetLayerTransform();

			if (oldIndex is int idx && idx >= 0)
				oldParent?.InsertSubview(ContainerView, idx);
			else
				oldParent?.AddSubview(ContainerView);
		}

		protected override void RemoveContainer()
		{
			if (PlatformView == null || ContainerView == null)
			{
				CleanupContainerView(ContainerView);
				ContainerView = null;
				return;
			}

			if (PlatformView.Superview != ContainerView.HostedViewParent)
			{
				CleanupContainerView(ContainerView);
				ContainerView = null;

				// Ensure the platform view keeps the current model transform even when
				// the wrapper was no longer the direct parent.
				PlatformView.UpdateTransformation(VirtualView);
				return;
			}

			var oldParent = (UIView?)ContainerView.Superview;

			var oldIndex = oldParent?.IndexOfSubview(ContainerView);

			CleanupContainerView(ContainerView);
			ContainerView = null;

			if (oldIndex is int idx && idx >= 0)
				oldParent?.InsertSubview(PlatformView, idx);
			else if (oldParent is not null)
				oldParent.AddSubview(PlatformView);
			else
				PlatformView.RemoveFromSuperview();

			PlatformView.UpdateTransformation(VirtualView);

			void CleanupContainerView(UIView? containerView)
			{
				if (containerView is WrapperView wrapperView)
				{
					wrapperView.RemoveFromSuperview();
					wrapperView.Disconnect();
				}
			}
		}
	}
}