using System;
using System.Diagnostics.CodeAnalysis;
using CoreGraphics;
using Microsoft.Maui.Graphics;
using UIKit;
using static Microsoft.Maui.Primitives.Dimension;

namespace Microsoft.Maui.Handlers
{
	public partial class CheckBoxHandler : ViewHandler<ICheckBox, MauiCheckBox>
	{
		public override bool NeedsContainer =>
			(VirtualView as ICheckBoxContent)?.Content is IView || base.NeedsContainer;

		protected override void SetupContainer() => SetupContainer(static bounds => new CheckBoxContentHost(bounds));

		internal void UpdateContentFlowDirection()
		{
			if (ContainerView is CheckBoxContentHost host)
			{
				host.HostedViewParent.SemanticContentAttribute = PlatformView.SemanticContentAttribute;
				if ((VirtualView as ICheckBoxContent)?.Content is IView { FlowDirection: FlowDirection.MatchParent } child)
				{
					child.Handler?.UpdateValue(nameof(IView.FlowDirection));
				}

				host.SetNeedsLayout();
			}
		}

		protected override void RemoveContainer()
		{
			if (ContainerView is CheckBoxContentHost host)
			{
				host.SetContent(null, null);
			}

			base.RemoveContainer();
		}

		partial void DetachPlatformContent()
		{
			if (ContainerView is CheckBoxContentHost host)
			{
				host.DetachContent();
			}
		}

		partial void UpdateContent(object? content)
		{
			if (PlatformView is not { } native)
			{
				return;
			}

			var text = content as string;
			var hasManagedCaption = !string.IsNullOrEmpty(text);
			if (content is not null || native.UsesManagedCaption)
			{
				native.UsesManagedCaption = hasManagedCaption;
				native.SetTitle(hasManagedCaption ? text : null, UIControlState.Normal);
			}

			if (hasManagedCaption && native.TitleLabel is { } title)
			{
				native.SetTitleColor(UIColor.Label, UIControlState.Normal);
				native.SetTitleColor(UIColor.TertiaryLabel, UIControlState.Disabled);
				if (UIFont.GetPreferredFontForTextStyle(UIFontTextStyle.Body) is { } font)
				{
					title.Font = font;
				}
				title.AdjustsFontForContentSizeCategory = true;
				title.Lines = 0;
				title.LineBreakMode = UILineBreakMode.WordWrap;
			}

			var hadViewContent = ContainerView is CheckBoxContentHost { HasContent: true };
			UpdateValue(nameof(IViewHandler.ContainerView));
			if (ContainerView is CheckBoxContentHost host)
			{
				var child = content as IView;
				host.SetContent(child, child?.ToPlatform(MauiContext ?? throw new InvalidOperationException("CheckBox content requires a MAUI context.")));
				UpdateContentFlowDirection();
			}

			if (hadViewContent != (ContainerView is CheckBoxContentHost { HasContent: true }))
			{
				UpdateValue(nameof(ICheckBox.Background));
			}

			native.InvalidateMeasure();
		}

		protected virtual float MinimumSize => 44f;

		public override void SetVirtualView(IView view)
		{
			ArgumentNullException.ThrowIfNull(view);

			if (((IViewHandler)this).VirtualView is ICheckBoxContent { Content: IView previous } oldView &&
				!ReferenceEquals(oldView, view) &&
				!ReferenceEquals(previous, (view as ICheckBoxContent)?.Content))
			{
				if (ContainerView is CheckBoxContentHost host)
				{
					host.DetachContent();
				}

				previous.DisconnectHandlers();
			}

			base.SetVirtualView(view);
		}

		protected override MauiCheckBox CreatePlatformView()
		{
			return new MauiCheckBox
			{
				MinimumViewSize = MinimumSize
			};
		}

		protected override void ConnectHandler(MauiCheckBox platformView)
		{
			base.ConnectHandler(platformView);

			platformView.CheckedChanged += OnCheckedChanged;
		}

		protected override void DisconnectHandler(MauiCheckBox platformView)
		{
			base.DisconnectHandler(platformView);

			platformView.CheckedChanged -= OnCheckedChanged;
		}

		static void MapBackground(ICheckBoxHandler handler, ICheckBox check)
		{
			if (handler.PlatformView is not { } native)
			{
				return;
			}

			var paint = check.Background;
			if (handler.ContainerView is CheckBoxContentHost host)
			{
				if (host.HasContent && paint is not ImageSourcePaint)
				{
					ClearBackground(native);
					if (paint.IsNullOrEmpty())
					{
						ClearBackground(host);
					}
					else
					{
						host.UpdateBackground(paint);
					}

					return;
				}

				ClearBackground(host);
			}

			ViewHandler.MapBackground(handler, check);
			if (paint.IsNullOrEmpty())
			{
				native.BackgroundColor = null;
			}
		}

		static void ClearBackground(UIView view)
		{
			view.RemoveBackgroundLayer();
			view.BackgroundColor = null;
		}

		public static partial void MapIsChecked(ICheckBoxHandler handler, ICheckBox check)
		{
			handler.PlatformView?.UpdateIsChecked(check);
		}

		public static partial void MapForeground(ICheckBoxHandler handler, ICheckBox check)
		{
			handler.PlatformView?.UpdateForeground(check);
		}

		public override Size GetDesiredSize(double widthConstraint, double heightConstraint)
		{
			var measureWidth = widthConstraint;
			if (VirtualView is { } view && view is ICheckBoxContent { Content: IView or string { Length: > 0 } } &&
				IsExplicitSet(view.Width))
			{
				measureWidth = ViewHandlerExtensions.ResolveConstraints(widthConstraint, view.Width, view.MinimumWidth, view.MaximumWidth);
			}

			return ApplyMinimumSize(base.GetDesiredSize(measureWidth, heightConstraint), widthConstraint, heightConstraint, MinimumSize);
		}

		internal static Size ApplyMinimumSize(Size size, double widthConstraint, double heightConstraint, double minimumSize)
		{
			var set = false;

			var width = widthConstraint;
			var height = heightConstraint;

			if (size.Width == 0)
			{
				if (widthConstraint <= 0 || double.IsInfinity(widthConstraint))
				{
					width = minimumSize;
					set = true;
				}
			}

			if (size.Height == 0)
			{
				if (heightConstraint <= 0 || double.IsInfinity(heightConstraint))
				{
					height = minimumSize;
					set = true;
				}
			}

			if (set)
			{
				size = new Size(width, height);
			}

			return size;
		}

		void OnCheckedChanged(object? sender, EventArgs e)
		{
			if (sender is MauiCheckBox platformView && VirtualView != null)
			{
				VirtualView.IsChecked = platformView.IsChecked;
			}
		}

		sealed class CheckBoxContentHost : WrapperView
		{
			WeakReference<IView>? _content;
			[UnconditionalSuppressMessage("Memory", "MEM0002", Justification = "The recognizer uses static callbacks and is removed on native detach or when content is cleared.")]
			UITapGestureRecognizer? _tap;

			public bool HasContent => _content is not null;

			internal override UIView HostedViewParent => base.MeasurementView!;

			internal override UIView? MeasurementView => HasContent ? base.MeasurementView : Glyph;

			MauiCheckBox? Glyph => base.MeasurementView is { } group ? GetGlyph(group) : null;

			static MauiCheckBox? GetGlyph(UIView group) => group.Subviews is [MauiCheckBox glyph, ..] ? glyph : null;

			public CheckBoxContentHost(CGRect bounds) : base(bounds)
			{
				// WrapperView masks its first child, leaving the wrapper's shadow unclipped.
				var group = new UIView(bounds);
				group.MarkAsCrossPlatformLayoutBacking();
				AddSubview(group);
			}

			public void DetachContent()
			{
				if (HostedViewParent.Subviews is [_, var child, ..])
				{
					child.RemoveFromSuperview();
				}
			}

			public void SetContent(IView? content, UIView? nativeContent)
			{
				var group = HostedViewParent;
				var current = group.Subviews is [_, var child, ..] ? child : null;
				if (current != nativeContent)
				{
					current?.RemoveFromSuperview();
					if (nativeContent is not null)
					{
						group.AddSubview(nativeContent);
					}
				}

				_content = content is null ? null : new WeakReference<IView>(content);
				UpdateTapRecognizer(Superview is not null);
				SetNeedsLayout();
			}

			public override void WillMoveToSuperview(UIView? newSuperview)
			{
				base.WillMoveToSuperview(newSuperview);
				UpdateTapRecognizer(newSuperview is not null);
			}

			void UpdateTapRecognizer(bool attached)
			{
				if (HasContent && attached)
				{
					if (_tap is null)
					{
						_tap = new UITapGestureRecognizer(Toggle) { ShouldReceiveTouch = ShouldToggle };
						AddGestureRecognizer(_tap);
					}
				}
				else if (_tap is not null)
				{
					RemoveGestureRecognizer(_tap);
					_tap.ShouldReceiveTouch = null;
					_tap.Dispose();
					_tap = null;
				}
			}

			static bool ShouldToggle(UIGestureRecognizer recognizer, UITouch touch)
			{
				if (recognizer.View is not CheckBoxContentHost { Glyph.Enabled: true } host)
				{
					return false;
				}

				for (var view = touch.View; view is not null && view != host; view = view.Superview)
				{
					if (view is UIControl or UITextView || view.GestureRecognizers is { Length: > 0 })
					{
						return false;
					}
				}

				return true;
			}

			static void Toggle(UITapGestureRecognizer recognizer)
			{
				if (recognizer.View is CheckBoxContentHost { Glyph: { Enabled: true } glyph })
				{
					glyph.SendActionForControlEvents(UIControlEvent.TouchUpInside);
				}
			}

			public override CGSize SizeThatFits(CGSize size)
			{
				if (_content is null || !_content.TryGetTarget(out var content) || Glyph is not { } glyph)
				{
					return base.SizeThatFits(size);
				}

				var glyphSize = glyph.SizeThatFits(size);
				var measured = MeasureContent(content, new Size(glyphSize.Width, glyphSize.Height), size.Width, size.Height);
				return new CGSize(measured.Width, measured.Height);
			}

			public override void LayoutSubviews()
			{
				base.LayoutSubviews();

				if (base.MeasurementView is not { } group || GetGlyph(group) is not { } glyph)
				{
					return;
				}

				var bounds = group.Bounds;
				if (_content is null || !_content.TryGetTarget(out var content))
				{
					glyph.Frame = bounds;
					return;
				}

				var size = glyph.SizeThatFits(bounds.Size);
				var width = Math.Min(size.Width, bounds.Width);
				var height = Math.Min(size.Height, bounds.Height);
				var isRightToLeft = glyph.EffectiveUserInterfaceLayoutDirection == UIUserInterfaceLayoutDirection.RightToLeft;
				var x = isRightToLeft ? bounds.Right - width : bounds.Left;
				glyph.Frame = new CGRect(x, bounds.Y + (bounds.Height - height) / 2, width, height);
				// PlatformArrange mirrors child coordinates relative to the group, not the glyph.
				var groupMirrors = group.EffectiveUserInterfaceLayoutDirection == UIUserInterfaceLayoutDirection.RightToLeft;
				content.Arrange(GetContentBounds(width, bounds.ToRectangle(), isRightToLeft != groupMirrors));
			}
		}
	}
}