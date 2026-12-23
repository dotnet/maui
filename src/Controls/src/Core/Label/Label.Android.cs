#nullable disable
using System;
using Android.Text;
using Android.Widget;
using Microsoft.Maui.Controls.Handlers.Items;
using Microsoft.Maui.Controls.Platform;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;

namespace Microsoft.Maui.Controls
{
	public partial class Label
	{
		MauiTextView _mauiTextView;
		MauiMaterialTextView _mauiMaterialTextView;
		MauiFrameworkTextView _mauiFrameworkTextView;

		private protected override void OnHandlerChangedCore()
		{
			base.OnHandlerChangedCore();

			// Detach from previous views
			DetachLayoutChanged();

			if (Handler is not ILabelHandler { PlatformView: var platformView })
			{
				return;
			}

			switch (platformView)
			{
				case MauiTextView textView:
					_mauiTextView = textView;
					_mauiTextView.LayoutChanged += OnLayoutChanged;
					UpdatePlatformWidthFixed();
					break;
				case MauiMaterialTextView materialTextView:
					_mauiMaterialTextView = materialTextView;
					_mauiMaterialTextView.LayoutChanged += OnLayoutChanged;
					break;
				case MauiFrameworkTextView frameworkTextView:
					_mauiFrameworkTextView = frameworkTextView;
					_mauiFrameworkTextView.LayoutChanged += OnLayoutChanged;
					UpdatePlatformWidthFixed();
					break;
			}

			UpdateLayoutChangedEnabled();
		}

		/// <summary>
		/// The span regions calculated on layout are only used to hit test span gesture recognizers,
		/// so the platform view only reports layouts of formatted text while a span has one.
		/// </summary>
		void UpdateLayoutChangedEnabled()
		{
			var enabled = HasSpanGestureRecognizers();
			_mauiTextView?.SetLayoutChangedEnabled(enabled);
			_mauiMaterialTextView?.SetLayoutChangedEnabled(enabled);
			_mauiFrameworkTextView?.SetLayoutChangedEnabled(enabled);
		}

		/// <summary>
		/// Native-driven parents can rely on the platform view requesting layout when text height changes.
		/// Managed layouts and external measure subscribers still need managed invalidation.
		/// </summary>
		bool PlatformViewGuardsTextSize
		{
			get
			{
				var textView = (TextView)_mauiFrameworkTextView ?? _mauiTextView;
				if (textView is null || !IsHorizontallyFixed)
				{
					return false;
				}

				if (Parent is Layout)
				{
					return !HasMeasureInvalidatedSubscribers();
				}

				if (Parent is StructuredItemsView
					&& GetValue((BindableProperty<bool>)StructuredItemsView.IsItemTemplateRootProperty))
				{
					var platformView = (Handler as IPlatformViewHandler)?.ContainerView ?? textView;
					return platformView.Parent is ItemContentView itemContentView
						&& itemContentView.CanSkipMeasureInvalidation(this);
				}

				return false;
			}
		}

		bool IsHorizontallyFixed => (Constraint & LayoutConstraint.HorizontallyFixed) != 0;

		internal override void OnConstraintChanged(LayoutConstraint oldConstraint, LayoutConstraint newConstraint)
		{
			base.OnConstraintChanged(oldConstraint, newConstraint);
			UpdatePlatformWidthFixed();
		}

		void UpdatePlatformWidthFixed()
		{
			_mauiTextView?.SetWidthFixedByParent(IsHorizontallyFixed);
			_mauiFrameworkTextView?.SetWidthFixedByParent(IsHorizontallyFixed);
		}

		void DetachLayoutChanged()
		{
			if (_mauiTextView is not null)
			{
				_mauiTextView.SetLayoutChangedEnabled(false);
				_mauiTextView.SetWidthFixedByParent(false);
				_mauiTextView.LayoutChanged -= OnLayoutChanged;
				_mauiTextView = null;
			}

			if (_mauiMaterialTextView is not null)
			{
				_mauiMaterialTextView.SetLayoutChangedEnabled(false);
				_mauiMaterialTextView.LayoutChanged -= OnLayoutChanged;
				_mauiMaterialTextView = null;
			}

			if (_mauiFrameworkTextView is not null)
			{
				_mauiFrameworkTextView.SetLayoutChangedEnabled(false);
				_mauiFrameworkTextView.SetWidthFixedByParent(false);
				_mauiFrameworkTextView.LayoutChanged -= OnLayoutChanged;
				_mauiFrameworkTextView = null;
			}
		}

		partial void OnSpanGestureRecognizersChanged()
		{
			UpdateLayoutChangedEnabled();

			// Span regions are skipped while no span has gesture recognizers, so calculate them now
			if (Handler is ILabelHandler { PlatformView: { } platformView } && HasFormattedTextSpans)
			{
				platformView.RequestLayout();
			}
		}

		public static void MapText(LabelHandler handler, Label label) => MapText((ILabelHandler)handler, label);
		public static void MapLineBreakMode(LabelHandler handler, Label label) => MapLineBreakMode((ILabelHandler)handler, label);

		public static void MapText(ILabelHandler handler, Label label)
		{
			// Spans with gesture recognizers may have been added or removed with the text
			label.UpdateLayoutChangedEnabled();
			Platform.TextViewExtensions.UpdateText(handler.PlatformView, label);
		}

		public static void MapLineBreakMode(ILabelHandler handler, Label label)
		{
			handler.PlatformView?.UpdateLineBreakMode(label);
		}

		static void MapIsTextSelectableFocusable(ILabelHandler handler, Label label)
		{
			// With a wrapper (shadow, clip) the gesture manager makes the wrapper focusable, which selection never touches.
			if (!label.IsConnectingHandler() && !label.IsTextSelectable && handler.ContainerView is null &&
				(label.HasAccessibleTapGesture() || label.HasAccessibleLongPressGesture()))
			{
				handler.PlatformView.Focusable = true;
				ViewHandler.RememberFocusableForFocusTracking(handler);
			}
		}

		public static void MapMaxLines(ILabelHandler handler, Label label)
		{
			handler.PlatformView?.UpdateMaxLines(label);
		}

		void OnLayoutChanged(object sender, LayoutChangedEventArgs args)
		{
			if (Handler is not ILabelHandler labelHandler)
			{
				return;
			}

			var platformView = labelHandler.PlatformView;
			var virtualView = labelHandler.VirtualView as Label;

			if (platformView == null || virtualView == null)
			{
				return;
			}

			var text = virtualView.FormattedText;

			// don't attempt to layout if this is not a formatted text WITH some text
			if (virtualView.TextType != TextType.Text || text?.Spans == null || text.Spans.Count == 0)
			{
				return;
			}

			// Span regions are only used to hit test span gesture recognizers
			if (!virtualView.HasSpanGestureRecognizers())
			{
				return;
			}

			var spannableString = virtualView.ToSpannableString();

			platformView.RecalculateSpanPositions(virtualView, spannableString, new Size(args.Right - args.Left, args.Bottom - args.Top));
		}
	}
}
