#nullable disable
using System;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using CoreAnimation;
using CoreGraphics;
using Foundation;
using MediaPlayer;
using Microsoft.Maui.Controls.Platform;
using ObjCRuntime;
using UIKit;

namespace Microsoft.Maui.Controls.Platform.Compatibility
{
	public class ShellFlyoutRenderer : UIViewController, IShellFlyoutRenderer, IFlyoutBehaviorObserver, IAppearanceObserver
	{
		#region IAppearanceObserver

		void IAppearanceObserver.OnAppearanceChanged(ShellAppearance appearance)
		{
			if (_disposed)
				return;

			if (appearance == null)
			{
				_backdropBrush = Brush.Default;
			}
			else
			{
				_backdropBrush = appearance.FlyoutBackdrop;

				if (SlideFlyoutTransition?.UpdateFlyoutSize(appearance.FlyoutHeight, appearance.FlyoutWidth) ==
					true)
				{
					if (_layoutOccured)
						LayoutSidebar(false, true);
				}
			}

			UpdateTapoffViewBackgroundColor();
		}

		#endregion IAppearanceObserver

		#region IShellFlyoutRenderer

		UIView IShellFlyoutRenderer.View => View;

		UIViewController IShellFlyoutRenderer.ViewController => this;

		public override bool PrefersHomeIndicatorAutoHidden =>
			Detail?.PrefersHomeIndicatorAutoHidden ?? base.PrefersHomeIndicatorAutoHidden;

		public override bool PrefersStatusBarHidden() =>
			Detail?.PrefersStatusBarHidden() ?? base.PrefersStatusBarHidden();

#if !MACCATALYST
		public override UIViewController ChildViewControllerForStatusBarStyle() => Detail;
#endif

		public override UIStatusBarAnimation PreferredStatusBarUpdateAnimation =>
			Detail?.PreferredStatusBarUpdateAnimation ?? base.PreferredStatusBarUpdateAnimation;

		[UnconditionalSuppressMessage("Memory", "MEM0003", Justification = "AttachFlyout subscriptions are torn down in Dispose: Shell.PropertyChanged is unsubscribed and the pan gesture recognizer is removed and disposed.")]
		void IShellFlyoutRenderer.AttachFlyout(IShellContext context, UIViewController content)
		{
			if (_disposed)
				return;

			Context = context;
			Shell = Context.Shell;
			Detail = content;

			Shell.PropertyChanged += OnShellPropertyChanged;

			PanGestureRecognizer = CreatePanGestureRecognizer(new WeakReference<ShellFlyoutRenderer>(this));

			ShellController.AddAppearanceObserver(this, Shell);
			IsOpen = Shell.FlyoutIsPresented;
		}

		// UIKit retains gesture recognizers and their targets, so their callbacks must not hold this renderer
		// strongly: that cycle would keep the renderer, its Shell and its window alive after the window is closed.
		[UnconditionalSuppressMessage("Memory", "MEM0003", Justification = "The recognizer callbacks only hold a weak reference to the renderer.")]
		static UIPanGestureRecognizer CreatePanGestureRecognizer(WeakReference<ShellFlyoutRenderer> weakRenderer)
		{
			var recognizer = new UIPanGestureRecognizer(pan =>
			{
				if (weakRenderer.TryGetTarget(out var renderer))
					renderer.HandlePanGesture(pan);
			});

			recognizer.ShouldRecognizeSimultaneously += (a, b) =>
				weakRenderer.TryGetTarget(out var renderer) && renderer.ShouldRecognizeSimultaneously(a, b);

			recognizer.ShouldReceiveTouch += (sender, touch) =>
				weakRenderer.TryGetTarget(out var renderer) && renderer.ShouldReceiveTouch(touch);

			return recognizer;
		}

		bool ShouldRecognizeSimultaneously(UIGestureRecognizer a, UIGestureRecognizer b)
		{
			// This handles tapping outside the open flyout
			if (a is UIPanGestureRecognizer pr && pr.State == UIGestureRecognizerState.Failed &&
				b is UITapGestureRecognizer && b.State == UIGestureRecognizerState.Ended && IsOpen)
			{
				IsOpen = false;
				LayoutSidebar(true);
			}

			return false;
		}

		bool ShouldReceiveTouch(UITouch touch)
		{
			if (Context is null || !Context.AllowFlyoutGesture || _flyoutBehavior != FlyoutBehavior.Flyout)
				return false;
			var view = View;
			CGPoint loc = touch.LocationInView(View);
			if (touch.View is UISlider ||
				touch.View is MPVolumeView ||
				IsSwipeView(touch.View) ||
				(loc.X > view.Frame.Width * 0.1 && !IsOpen))
				return false;

			return true;
		}

		bool IsSwipeView(UIView view)
		{
			if (view == null)
			{
				return false;
			}

			if (view is MauiSwipeView)
			{
				return true;
			}

			return IsSwipeView(view.Superview);
		}

		#endregion IShellFlyoutRenderer

		#region IFlyoutBehaviorObserver

		void IFlyoutBehaviorObserver.OnFlyoutBehaviorChanged(FlyoutBehavior behavior)
		{
			if (_disposed)
				return;

			_flyoutBehavior = behavior;
			if (behavior == FlyoutBehavior.Locked)
				IsOpen = true;
			else if (behavior == FlyoutBehavior.Disabled)
				IsOpen = false;
			LayoutSidebar(false);
			UpdateFlyoutAccessibility();
		}

		#endregion IFlyoutBehaviorObserver

		const string FlyoutAnimationName = "Flyout";
		bool _disposed;
		FlyoutBehavior _flyoutBehavior;
		bool _gestureActive;
		bool _isOpen;
		bool _focusOverlayOpen;
		[UnconditionalSuppressMessage("Memory", "MEM0002", Justification = "The flyout animation is stopped and cleared when replaced, when completed, and in Dispose.")]
		UIViewPropertyAnimator _flyoutAnimation;
		Brush _backdropBrush;
		bool _layoutOccured;

		public UIViewAnimationCurve AnimationCurve { get; set; } = UIViewAnimationCurve.EaseOut;

		public int AnimationDuration { get; set; } = 250;

		double AnimationDurationInSeconds => ((double)AnimationDuration) / 1000.0;

		public IShellFlyoutTransition FlyoutTransition
		{
			get => _flyoutTransition;
			set
			{
				_flyoutTransition = value;
				SlideFlyoutTransition = value as SlideFlyoutTransition;
			}
		}

		SlideFlyoutTransition SlideFlyoutTransition { get; set; }

		[UnconditionalSuppressMessage("Memory", "MEM0002", Justification = "The shell context is retained for the flyout renderer lifetime and released in Dispose after observers are removed.")]
		IShellContext Context { get; set; }

		[UnconditionalSuppressMessage("Memory", "MEM0002", Justification = "The detail controller is owned by the flyout renderer while attached and released in Dispose.")]
		UIViewController Detail { get; set; }

		[UnconditionalSuppressMessage("Memory", "MEM0002", Justification = "The flyout content renderer is owned by this renderer and released in Dispose.")]
		IShellFlyoutContentRenderer Flyout { get; set; }

		bool IsOpen
		{
			get { return _isOpen; }
			set
			{
				if (_disposed || Shell is null || _isOpen == value)
					return;

				_isOpen = value;
				Shell.SetValueFromRenderer(Shell.FlyoutIsPresentedProperty, value);
				UpdateFlyoutAccessibility();
			}
		}

		void UpdateFlyoutAccessibility()
		{
			if (_disposed)
				return;

			bool flyoutElementsHidden = false;
			bool detailsElementsHidden = false;

			switch (_flyoutBehavior)
			{
				case FlyoutBehavior.Flyout:
					flyoutElementsHidden = !IsOpen;
					detailsElementsHidden = IsOpen;

					break;

				case FlyoutBehavior.Locked:
					flyoutElementsHidden = false;
					detailsElementsHidden = false;

					break;

				case FlyoutBehavior.Disabled:
					flyoutElementsHidden = true;
					detailsElementsHidden = false;

					break;
			}

			if (Flyout?.ViewController?.ViewIfLoaded is UIView flyoutView)
				flyoutView.AccessibilityElementsHidden = flyoutElementsHidden;

			if (Detail?.ViewIfLoaded is UIView detailView)
				detailView.AccessibilityElementsHidden = detailsElementsHidden;
		}

		[UnconditionalSuppressMessage("Memory", "MEM0002", Justification = "The pan gesture recognizer is attached to this renderer's view and removed and disposed in Dispose.")]
		UIPanGestureRecognizer PanGestureRecognizer { get; set; }

		Shell Shell { get; set; }

		IShellController ShellController => Shell;

		[UnconditionalSuppressMessage("Memory", "MEM0002", Justification = "The tap-off view is owned by this renderer and removed and disposed in Dispose.")]
		UIView TapoffView { get; set; }

		public override void ViewDidLayoutSubviews()
		{
			base.ViewDidLayoutSubviews();
			if (_disposed)
				return;

			if (_flyoutAnimation == null)
				LayoutSidebar(false);
		}

		public override void ViewWillAppear(bool animated)
		{
			if (!_disposed)
				UpdateFlowDirection();
			base.ViewWillAppear(animated);
		}

		public override void ViewDidLoad()
		{
			base.ViewDidLoad();

			AddChildViewController(Detail);
			View.AddSubview(Detail.View);

			Flyout = Context.CreateShellFlyoutContentRenderer();
			AddChildViewController(Flyout.ViewController);
			View.AddSubview(Flyout.ViewController.View);
			View.AddGestureRecognizer(PanGestureRecognizer);

			((IShellController)Shell).AddFlyoutBehaviorObserver(this);
			UpdateFlowDirection();
			UpdateFlyoutAccessibility();
		}

		public override void ViewWillTransitionToSize(CGSize toSize, IUIViewControllerTransitionCoordinator coordinator)
		{
			base.ViewWillTransitionToSize(toSize, coordinator);

			coordinator.AnimateAlongsideTransition((IUIViewControllerTransitionCoordinatorContext obj) =>
			{
				if (!_disposed && IsOpen && TapoffView != null)
				{
					TapoffView.Frame = View.Bounds;
				}
			}, null);
		}

		protected override void Dispose(bool disposing)
		{
			if (_disposed)
				return;


			_disposed = true;

			if (disposing)
			{
				_flyoutAnimation?.StopAnimation(true);
				_flyoutAnimation = null;
				_gestureActive = false;
				DisposeTapoffView();

				if (PanGestureRecognizer is not null)
				{
					ViewIfLoaded?.RemoveGestureRecognizer(PanGestureRecognizer);
					PanGestureRecognizer.Dispose();
					PanGestureRecognizer = null;
				}

				if (Shell is not null)
					ShellController.RemoveAppearanceObserver(this);

				if (Shell is not null)
				{
					Shell.PropertyChanged -= OnShellPropertyChanged;
					((IShellController)Shell).RemoveFlyoutBehaviorObserver(this);
				}

				if (Flyout?.ViewController is UIViewController flyoutController)
				{
					(Flyout as IDisconnectable)?.Disconnect();

					flyoutController.ViewIfLoaded?.RemoveFromSuperview();
					flyoutController.RemoveFromParentViewController();
					flyoutController.Dispose();
				}
				Flyout = null;

				if (Detail is UIViewController detailController)
				{
					detailController.ViewIfLoaded?.RemoveFromSuperview();
					detailController.RemoveFromParentViewController();
				}

				_flyoutTransition = null;
				SlideFlyoutTransition = null;
				Context = null;
				Shell = null;
				Detail = null;
			}

			base.Dispose(disposing);
		}

		[UnconditionalSuppressMessage("Memory", "MEM0003", Justification = "The Shell.PropertyChanged subscription is removed in Dispose before the shell reference is released.")]
		protected virtual void OnShellPropertyChanged(object sender, PropertyChangedEventArgs e)
		{
			if (_disposed || Shell is null)
				return;

			if (e.PropertyName == Shell.FlyoutIsPresentedProperty.PropertyName)
			{
				var isPresented = Shell.FlyoutIsPresented;
				if (IsOpen != isPresented)
				{
					IsOpen = isPresented;
					LayoutSidebar(true, true);
				}
			}
			else if (e.PropertyName == VisualElement.FlowDirectionProperty.PropertyName)
			{
				UpdateFlowDirection(true);
			}
		}

		void UpdateFlowDirection(bool readdViews = false)
		{
			if (_disposed || Shell is null)
				return;

			var originalValue = View.SemanticContentAttribute;
			var originalFlyoutValue = Flyout?.ViewController?.View?.SemanticContentAttribute;
			var originalDetailValue = Detail?.View?.SemanticContentAttribute;

			View.UpdateFlowDirection(Shell);
			Flyout?.ViewController?.View.UpdateFlowDirection(Shell);
			Detail?.View?.UpdateFlowDirection(Shell);

			bool update = originalValue == View.SemanticContentAttribute;
			update = Flyout?.ViewController?.View?.SemanticContentAttribute == originalFlyoutValue || update;
			update = Detail?.View?.SemanticContentAttribute == originalDetailValue || update;

			if (update && readdViews)
			{
				if (Detail?.View != null)
					Detail.View.RemoveFromSuperview();

				if (Flyout?.ViewController?.View != null)
					Flyout.ViewController.View.RemoveFromSuperview();

				if (Detail?.View != null)
					View.AddSubview(Detail.View);

				if (Flyout?.ViewController?.View != null)
					View.AddSubview(Flyout.ViewController.View);
			}
		}

		void UpdateTapoffViewBackgroundColor()
		{
			if (_disposed || TapoffView == null)
				return;

			TapoffView.UpdateBackground(_backdropBrush);

			if (Brush.IsNullOrEmpty(_backdropBrush))
			{
				if (UIDevice.CurrentDevice.UserInterfaceIdiom == UIUserInterfaceIdiom.Pad)
				{
					TapoffView.BackgroundColor = UIColor.Clear;
				}
				else
				{
					TapoffView.BackgroundColor = Microsoft.Maui.Platform.ColorExtensions.BackgroundColor.ColorWithAlpha(0.5f);
				}
			}
		}

		void AddTapoffView()
		{
			if (_disposed || Flyout?.ViewController?.ViewIfLoaded is null || TapoffView != null)
				return;

			TapoffView = new UIView(View.Bounds);
			TapoffView.Layer.Opacity = 0;
			View.InsertSubviewBelow(TapoffView, Flyout.ViewController.View);
			UpdateTapoffViewBackgroundColor();
			var weakRenderer = new WeakReference<ShellFlyoutRenderer>(this);
			var recognizer = new UITapGestureRecognizer(t =>
			{
				if (weakRenderer.TryGetTarget(out var renderer))
				{
					renderer.IsOpen = false;
					renderer.LayoutSidebar(true);
				}
			});

			TapoffView.AddGestureRecognizer(recognizer);
		}

		[UnconditionalSuppressMessage("Memory", "MEM0002", Justification = "The flyout transition is retained for the renderer lifetime and cleared in Dispose.")]
		private IShellFlyoutTransition _flyoutTransition;

		public UIView NativeView => throw new NotImplementedException();

		public UIViewController ViewController => throw new NotImplementedException();

		void HandlePanGesture(UIPanGestureRecognizer pan)
		{
			if (_disposed ||
				Flyout?.ViewController?.ViewIfLoaded is null ||
				Detail?.ViewIfLoaded is null)
			{
				return;
			}

			var translation = pan.TranslationInView(View).X;
			double openProgress = 0;
			double openLimit = Flyout.ViewController.View.Frame.Width;

			if (IsOpen)
			{
				openProgress = 1 - (-translation / openLimit);
			}
			else
			{
				openProgress = translation / openLimit;
			}

			openProgress = Math.Min(Math.Max(openProgress, 0.0), 1.0);
			var openPixels = openLimit * openProgress;

			switch (pan.State)
			{
				case UIGestureRecognizerState.Changed:
					_gestureActive = true;

					if (TapoffView == null)
						AddTapoffView();

					if (_flyoutAnimation != null)
					{
						TapoffView.Layer.RemoveAllAnimations();
						_flyoutAnimation?.StopAnimation(true);
						_flyoutAnimation = null;
					}

					TapoffView.Layer.Opacity = (float)openProgress;

					FlyoutTransition.LayoutViews(View.Bounds, (nfloat)openProgress, Flyout.ViewController.View, Detail.View, _flyoutBehavior);
					break;

				case UIGestureRecognizerState.Ended:
					_gestureActive = false;
					if (IsOpen)
					{
						if (openProgress < .8)
							IsOpen = false;
					}
					else
					{
						if (openProgress > 0.2)
						{
							IsOpen = true;
						}
					}
					LayoutSidebar(true);
					break;
			}
		}

		void LayoutSidebar(bool animate, bool cancelExisting = false)
		{
			_layoutOccured = true;
			if (_disposed ||
				Flyout?.ViewController?.ViewIfLoaded is null ||
				Detail?.ViewIfLoaded is null)
			{
				return;
			}

			if (_gestureActive)
				return;

			if (cancelExisting && _flyoutAnimation != null)
			{
				_flyoutAnimation.StopAnimation(true);
				_flyoutAnimation = null;
			}

			if (animate && _flyoutAnimation != null)
				return;

			if (!animate && _flyoutAnimation != null)
			{
				_flyoutAnimation.StopAnimation(true);
				_flyoutAnimation = null;
			}

			if (IsOpen)
				UpdateTapoffView();

			if (animate && TapoffView != null)
			{
				var tapOffViewAnimation = CABasicAnimation.FromKeyPath(@"opacity");
				tapOffViewAnimation.BeginTime = 0;
				tapOffViewAnimation.Duration = AnimationDurationInSeconds;
				tapOffViewAnimation.SetFrom(NSNumber.FromFloat(TapoffView.Layer.Opacity));
				tapOffViewAnimation.SetTo(NSNumber.FromFloat(IsOpen ? 1 : 0));
				tapOffViewAnimation.FillMode = CAFillMode.Forwards;
				tapOffViewAnimation.RemovedOnCompletion = false;

				_flyoutAnimation = new UIViewPropertyAnimator(AnimationDurationInSeconds, UIViewAnimationCurve.EaseOut, () =>
				{
					FlyoutTransition.LayoutViews(View.Bounds, IsOpen ? 1 : 0, Flyout.ViewController.View, Detail.View, _flyoutBehavior);

					TapoffView?.Layer.AddAnimation(tapOffViewAnimation, "opacity");
				});

				_flyoutAnimation.AddCompletion((p) =>
				{
					if (_disposed)
						return;

					if (p == UIViewAnimatingPosition.End)
					{
						if (TapoffView != null)
						{
							TapoffView.Layer.Opacity = IsOpen ? 1 : 0;
							TapoffView.Layer.RemoveAllAnimations();
						}

						UpdateTapoffView();
						_flyoutAnimation = null;

						UIAccessibility.PostNotification(UIAccessibilityPostNotification.ScreenChanged, null);
						UpdateFlyoutFocus();
					}
				});

				_flyoutAnimation.StartAnimation();
				View.LayoutIfNeeded();
			}
			else if (_flyoutAnimation == null)
			{
				FlyoutTransition.LayoutViews(View.Bounds, IsOpen ? 1 : 0, Flyout.ViewController.View, Detail.View, _flyoutBehavior);
				UpdateTapoffView();

				if (TapoffView != null)
				{
					TapoffView.Layer.Opacity = IsOpen ? 1 : 0;
				}

				UIAccessibility.PostNotification(UIAccessibilityPostNotification.ScreenChanged, null);
				UpdateFlyoutFocus();
			}

			void UpdateTapoffView()
			{
				if (IsOpen && _flyoutBehavior == FlyoutBehavior.Flyout)
					AddTapoffView();
				else
					RemoveTapoffView();
			}
		}

		void UpdateFlyoutFocus()
		{
			// Track the overlay state (open with FlyoutBehavior.Flyout), not just IsOpen, so a Locked -> Flyout
			// switch with the flyout still open hands focus to it. LayoutSidebar also runs on every layout pass,
			// so only move focus when that state changes.
			var overlayOpen = IsOpen && _flyoutBehavior == FlyoutBehavior.Flyout;
			if (_focusOverlayOpen == overlayOpen)
				return;

			// Leaving the overlay because the flyout became Locked/Disabled is not a dismissal, so focus stays put.
			if (_flyoutBehavior != FlyoutBehavior.Flyout || ShellFlyoutFocus.Update(Flyout, Detail, overlayOpen))
				_focusOverlayOpen = overlayOpen;
		}

		void RemoveTapoffView()
		{
			if (TapoffView == null)
				return;

			var tapoffView = TapoffView;
			TapoffView = null;
			tapoffView.RemoveFromSuperview();
		}

		void DisposeTapoffView()
		{
			if (TapoffView == null)
				return;

			foreach (var recognizer in TapoffView.GestureRecognizers ?? Array.Empty<UIGestureRecognizer>())
			{
				TapoffView.RemoveGestureRecognizer(recognizer);
				recognizer.Dispose();
			}
			TapoffView.RemoveFromSuperview();
			TapoffView.Dispose();
			TapoffView = null;
		}
	}
}
