using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using Foundation;
using Microsoft.Maui.Controls.PlatformConfiguration.iOSSpecific;
using Microsoft.Maui.Graphics;
#if IOS
using ObjCRuntime;
#endif
using UIKit;

namespace Microsoft.Maui.Controls.Platform
{
	internal class ControlsModalWrapper : ModalWrapper, IUIAdaptivePresentationControllerDelegate, IUISheetPresentationControllerDelegate
	{
		[UnconditionalSuppressMessage("Memory", "MEM0002", Justification = "The modal handler is owned by this wrapper while presented and is released in Dispose.")]
		IPlatformViewHandler? _modal;
		BottomSheetPresentation? _bottomSheet;
		bool _isDisposed;
		Rect _arrangedBounds;
		Page Page => ((Page?)_modal?.VirtualView) ?? throw new InvalidOperationException("Page cannot be null here");

		internal ControlsModalWrapper(IPlatformViewHandler modal)
		{
			_modal = modal;

			if (_modal.VirtualView is Page sheetPage && BottomSheet.GetIsEnabled(sheetPage))
			{
				// Configured before anything reads a presentation controller, which UIKit creates for the style set at that time.
				_bottomSheet = new BottomSheetPresentation(this, sheetPage);
			}
			else if (_modal.VirtualView is IElementConfiguration<Page> elementConfiguration)
			{
				if (elementConfiguration.On<PlatformConfiguration.iOS>()?.ModalPresentationStyle() is PlatformConfiguration.iOSSpecific.UIModalPresentationStyle style)
				{
					var result = style.ToPlatformModalPresentationStyle();

					if (result == UIKit.UIModalPresentationStyle.FullScreen)
					{
						var modalPage = (Page)_modal.VirtualView;
						Color modalBkgndColor = modalPage.BackgroundColor;
						Brush modalBackground = modalPage.Background;

						bool shouldUseOverFullScreen = !Brush.IsNullOrEmpty(modalBackground)
							? Brush.HasTransparency(modalBackground)
							: modalBkgndColor?.Alpha < 1;

						if (shouldUseOverFullScreen)
						{
							result = UIKit.UIModalPresentationStyle.OverFullScreen;
						}
					}
					ModalPresentationStyle = result;
				}
				if (PopoverPresentationController != null)
				{
					if (elementConfiguration.On<PlatformConfiguration.iOS>()?.ModalPopoverSourceView() is View popoverSourceView)
					{
						PopoverPresentationController.SourceView = popoverSourceView.ToPlatform();
					}
					if (elementConfiguration.On<PlatformConfiguration.iOS>()?.ModalPopoverRect() is System.Drawing.Rectangle rect)
					{
						if (!rect.IsEmpty)
						{
							PopoverPresentationController.SourceRect = new CoreGraphics.CGRect(rect.X, rect.Y, rect.Width, rect.Height);
						}
					}
				}
			}

			UpdateBackgroundColor();
			_ = modal?.ViewController?.View ?? throw new InvalidOperationException("View Controller Not Initialized on Modal Page");

			View!.AddSubview(modal.ViewController.View);
			TransitioningDelegate = modal.ViewController.TransitioningDelegate;
			AddChildViewController(modal.ViewController);

			modal.ViewController.DidMoveToParentViewController(this);

			if (PresentationController != null &&
				(OperatingSystem.IsIOSVersionAtLeast(13) || OperatingSystem.IsTvOSVersionAtLeast(13)))
			{
				PresentationController.Delegate = this;
			}

			if (modal.VirtualView is Page page)
				page.PropertyChanged += OnModalPagePropertyChanged;
		}

		[Export("presentationControllerDidDismiss:")]
		[Microsoft.Maui.Controls.Internals.Preserve(Conditional = true)]
		public void DidDismiss(UIPresentationController presentationController)
		{
			if (_modal?.VirtualView is Page page && page.Window is Window window)
				window.ModalNavigationManager.OnPlatformModalDismissedAsync(page, isBottomSheet: _bottomSheet is not null).FireAndForget(page.Handler);
		}

		[Export("sheetPresentationControllerDidChangeSelectedDetentIdentifier:")]
		[Microsoft.Maui.Controls.Internals.Preserve(Conditional = true)]
		public void DidChangeSelectedDetentIdentifier(UISheetPresentationController sheetPresentationController)
		{
			_bottomSheet?.OnPlatformSelectedDetentChanged(sheetPresentationController);
		}

		public override void DismissViewController(bool animated, Action? completionHandler)
		{
			base.DismissViewController(animated, completionHandler);
		}

		public override UIInterfaceOrientationMask GetSupportedInterfaceOrientations()
		{
			if ((ChildViewControllers != null) && (ChildViewControllers.Length > 0))
			{
				return ChildViewControllers[0].GetSupportedInterfaceOrientations();
			}

			return base.GetSupportedInterfaceOrientations();
		}

		public override UIInterfaceOrientation PreferredInterfaceOrientationForPresentation()
		{
			if ((ChildViewControllers != null) && (ChildViewControllers.Length > 0))
			{
				return ChildViewControllers[0].PreferredInterfaceOrientationForPresentation();
			}
			return base.PreferredInterfaceOrientationForPresentation();
		}

		// TODO: [UnsupportedOSPlatform("ios16.0")]
#pragma warning disable CA1416, CA1422
		public override bool ShouldAutorotate()
		{
			if ((ChildViewControllers != null) && (ChildViewControllers.Length > 0))
			{
				return ChildViewControllers[0].ShouldAutorotate();
			}
			return base.ShouldAutorotate();
		}

		public override bool ShouldAutorotateToInterfaceOrientation(UIInterfaceOrientation toInterfaceOrientation)
		{
			if ((ChildViewControllers != null) && (ChildViewControllers.Length > 0))
			{
				return ChildViewControllers[0].ShouldAutorotateToInterfaceOrientation(toInterfaceOrientation);
			}
			return base.ShouldAutorotateToInterfaceOrientation(toInterfaceOrientation);
		}
#pragma warning restore CA1416, CA1422

		public override bool ShouldAutomaticallyForwardRotationMethods => true;

		public override void ViewDidLayoutSubviews()
		{
			base.ViewDidLayoutSubviews();
			
			// Defensive check to prevent crashes during iOS snapshot creation
			// when VirtualView may be disposed during app state transitions
			if (_modal?.VirtualView is Page)
			{
				var bounds = new Rect(0, 0, View!.Bounds.Width, View.Bounds.Height);

				// While a sheet animates, arranging the page again at the same size makes UIKit lay the sheet out again, endlessly.
				if (_bottomSheet is null || bounds != _arrangedBounds)
				{
					_arrangedBounds = bounds;
					_modal?.PlatformArrange(bounds);
				}
			}

			_bottomSheet?.OnLayout();
		}

		public override void ViewWillAppear(bool animated)
		{
			if (!_isDisposed)
				UpdateBackgroundColor();

			base.ViewWillAppear(animated);
		}

		public override void ViewDidAppear(bool animated)
		{
			base.ViewDidAppear(animated);
			_bottomSheet?.OnAppeared();
		}

		protected override void Dispose(bool disposing)
		{
			if (_isDisposed)
				return;

			_isDisposed = true;

			if (disposing)
			{
				_bottomSheet?.Dispose();
				_bottomSheet = null;

				if (_modal?.VirtualView is Page modalPage)
				{
					modalPage.PropertyChanged -= OnModalPagePropertyChanged;
				}
				_modal = null;
			}

			base.Dispose(disposing);
		}

		public override void ViewDidLoad()
		{
			base.ViewDidLoad();
			SetNeedsStatusBarAppearanceUpdate();
			if (OperatingSystem.IsIOSVersionAtLeast(11))
				SetNeedsUpdateOfHomeIndicatorAutoHidden();
		}

		public override UIViewController ChildViewControllerForStatusBarStyle()
		{
			var children = ChildViewControllers;
			return children is { Length: > 0 } ? children[children.Length - 1] : base.ChildViewControllerForStatusBarStyle()!;
		}

		internal void DetachModal()
		{
			if (_modal?.VirtualView is Page modalPage)
			{
				modalPage.PropertyChanged -= OnModalPagePropertyChanged;
			}

			if (_modal?.ViewController is UIViewController controller && controller.ParentViewController == this)
			{
				controller.WillMoveToParentViewController(null);
				controller.ViewIfLoaded?.RemoveFromSuperview();
				controller.RemoveFromParentViewController();
			}

			_modal = null;
			IsModalDetached = true;
		}

		[UnconditionalSuppressMessage("Memory", "MEM0003", Justification = "The modal page PropertyChanged subscription is removed in Dispose before the modal handler is released.")]
		void OnModalPagePropertyChanged(object? sender, PropertyChangedEventArgs e)
		{
			if (e.PropertyName == Page.BackgroundColorProperty.PropertyName)
				UpdateBackgroundColor();
		}

		void UpdateBackgroundColor()
		{
			if (_isDisposed || _modal is null)
				return;

			if (ModalPresentationStyle == UIKit.UIModalPresentationStyle.FullScreen)
			{
				Color modalBkgndColor = Page.BackgroundColor;
				View!.BackgroundColor = modalBkgndColor?.ToPlatform() ?? Maui.Platform.ColorExtensions.BackgroundColor;
			}
			else
			{
				View!.BackgroundColor = UIColor.Clear;
			}

			// Since iOS 26 the sheet draws its own adaptive material, which an opaque page background would hide.
			if (_bottomSheet is not null &&
				(OperatingSystem.IsIOSVersionAtLeast(26) || OperatingSystem.IsMacCatalystVersionAtLeast(26)) &&
				Brush.IsNullOrEmpty(Page.Background) && Page.BackgroundColor is null &&
				_modal?.ViewController?.View is UIView pageView)
			{
				pageView.BackgroundColor = UIColor.Clear;
			}
		}
	}
}