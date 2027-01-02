using System;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;
using CoreGraphics;
using Foundation;
using ObjCRuntime;
using UIKit;

namespace Microsoft.Maui.Platform
{
	public class MauiTextView : UITextView, IUIViewLifeCycleEvents
	{
		[UnconditionalSuppressMessage("Memory", "MEM0002", Justification = "Proven safe in test: MemoryTests.HandlerDoesNotLeak")]
		readonly MauiLabel _placeholderLabel;
		nfloat? _defaultPlaceholderSize;
		TextAlignment _verticalTextAlignment;

		public MauiTextView()
		{
			_placeholderLabel = InitPlaceholderLabel();
			UpdatePlaceholderLabelFrame();
			Changed += OnChanged;
		}

		public MauiTextView(CGRect frame)
			: base(frame)
		{
			_placeholderLabel = InitPlaceholderLabel();
			UpdatePlaceholderLabelFrame();
			Changed += OnChanged;
		}

		public override void WillMoveToWindow(UIWindow? window)
		{
			base.WillMoveToWindow(window);
		}

		/// <inheritdoc/>
		/// <remarks>Adds the items of the context flyout of the text input, or of one of its parents, to the edit menu.</remarks>
		[System.Runtime.Versioning.SupportedOSPlatform("ios16.0")]
		[System.Runtime.Versioning.SupportedOSPlatform("maccatalyst16.0")]
		public override UIMenu? GetEditMenu(UITextRange textRange, UIMenuElement[] suggestedActions) =>
			ContextFlyoutEditMenu.AddItems(this, base.GetEditMenu(textRange, suggestedActions), suggestedActions);

		public override UITextAlignment TextAlignment
		{
			get => base.TextAlignment;
			set
			{
				if (base.TextAlignment != value)
				{
					base.TextAlignment = value;
					UpdateHorizontalTextAlignment(value);
				}
			}
		}

		// Native Changed doesn't fire when the Text Property is set in code
		// We use this event as a way to fire changes whenever the Text changes
		// via code or user interaction.
		[UnconditionalSuppressMessage("Memory", "MEM0001", Justification = "Proven safe in test: MemoryTests.HandlerDoesNotLeak")]
		public event EventHandler? TextSetOrChanged;

		public string? PlaceholderText
		{
			get => _placeholderLabel.Text;
			set
			{
				_placeholderLabel.Text = value;
				_placeholderLabel.SizeToFit();
			}
		}

		public NSAttributedString? AttributedPlaceholderText
		{
			get => _placeholderLabel.AttributedText;
			set
			{
				_placeholderLabel.AttributedText = value;
				_placeholderLabel.SizeToFit();
			}
		}

		public UIColor? PlaceholderTextColor
		{
			get => _placeholderLabel.TextColor;
			set => _placeholderLabel.TextColor = value;
		}

		public TextAlignment VerticalTextAlignment
		{
			get => _verticalTextAlignment;
			set
			{
				if (_verticalTextAlignment != value)
				{
					_verticalTextAlignment = value;
					ShouldCenterVertically();
				}
			}
		}

		/// <summary>
		/// When true, the Editor is allowed to grow beyond its current frame to fit content
		/// (AutoSize=TextChanges mode). When false, GetDesiredSize may cap the height to
		/// preserve scrollability.
		/// </summary>
		internal bool AllowAutoGrowth { get; set; }

		public override string? Text
		{
			get => base.Text;
			set
			{
				var old = base.Text;

				base.Text = value;

				if (old != value)
				{
					HidePlaceholderIfTextIsPresent(value);
					TextSetOrChanged?.Invoke(this, EventArgs.Empty);
				}
			}
		}

		public override UIFont? Font
		{
			get => base.Font;
			set
			{
				base.Font = value;
				UpdatePlaceholderFont(value);

			}
		}

		public override NSAttributedString AttributedText
		{
			get => base.AttributedText;
			set
			{
				var old = base.AttributedText;

				base.AttributedText = value;

				if (old?.Value != value?.Value)
				{
					HidePlaceholderIfTextIsPresent(value?.Value);
					TextSetOrChanged?.Invoke(this, EventArgs.Empty);
				}
			}
		}

		public override CGSize SizeThatFits(CGSize size)
		{
			var result = base.SizeThatFits(size);

			if (!IsPlaceholderMeasured)
				return result;

			var constraint = size.Width > 0 && size.Width < nfloat.MaxValue ? size.Width : nfloat.MaxValue;
			var placeholderWidth = GetPlaceholderSize(constraint).Width + (TextContainer.LineFragmentPadding * 2);
			var width = (nfloat)Math.Max(result.Width, Math.Min(constraint, placeholderWidth));

			return new CGSize(width, (nfloat)Math.Max(result.Height, GetPlaceholderContentHeight(width)));
		}

		bool IsPlaceholderMeasured =>
			AllowAutoGrowth && _placeholderLabel is not null && !_placeholderLabel.Hidden && !string.IsNullOrEmpty(_placeholderLabel.Text);

		CGSize GetPlaceholderSize(nfloat width) =>
			_placeholderLabel.SizeThatFits(new CGSize(width - (TextContainer.LineFragmentPadding * 2), nfloat.MaxValue));

		nfloat GetPlaceholderContentHeight(nfloat width) =>
			GetPlaceholderSize(width).Height + TextContainerInset.Top + TextContainerInset.Bottom;

		public override CGSize ContentSize
		{
			get => base.ContentSize;
			set
			{
				var changed = base.ContentSize != value;
				base.ContentSize = value;

				if (changed
					&& _verticalTextAlignment != Maui.TextAlignment.Start
					&& Bounds.Height > value.Height * ZoomScale)
					SetNeedsLayout();
			}
		}

		public override void LayoutSubviews()
		{
			base.LayoutSubviews();

			UpdatePlaceholderLabelFrame();
			ShouldCenterVertically();
		}

		MauiLabel InitPlaceholderLabel()
		{
			var placeholderLabel = new MauiLabel
			{
				BackgroundColor = UIColor.Clear,
				TextColor = ColorExtensions.PlaceholderColor,
				Lines = 0,
				VerticalAlignment = UIControlContentVerticalAlignment.Top
			};

			AddSubview(placeholderLabel);

			return placeholderLabel;
		}

		void UpdateHorizontalTextAlignment(UITextAlignment textAlignment)
		{
			if (_placeholderLabel is null)
				return;

			_placeholderLabel.TextAlignment = textAlignment;
		}

		void UpdatePlaceholderLabelFrame()
		{
			if (Bounds != CGRect.Empty && _placeholderLabel is not null)
			{
				var x = TextContainer.LineFragmentPadding;
				var y = TextContainerInset.Top;
				var width = Bounds.Width - (x * 2);
				var height = Frame.Height - (TextContainerInset.Top + TextContainerInset.Bottom);

				_placeholderLabel.Frame = new CGRect(x, y, width, height);
			}
		}

		void HidePlaceholderIfTextIsPresent(string? value)
		{
			_placeholderLabel.Hidden = !string.IsNullOrEmpty(value);
		}

		void OnChanged(object? sender, EventArgs e)
		{
			HidePlaceholderIfTextIsPresent(Text);
			TextSetOrChanged?.Invoke(this, EventArgs.Empty);
		}

		void ShouldCenterVertically()
		{
			var contentHeight = ContentSize.Height;
			if (IsPlaceholderMeasured)
				contentHeight = (nfloat)Math.Max(contentHeight, GetPlaceholderContentHeight(Bounds.Width));

			var availableSpace = Bounds.Height - contentHeight * ZoomScale;
			if (availableSpace <= 0)
			{
				if (IsPlaceholderMeasured && ContentOffset.Y < 0)
					ContentOffset = default;
				return;
			}
			ContentOffset = VerticalTextAlignment switch
			{
				Maui.TextAlignment.Center => new CGPoint(0, -Math.Max(1, availableSpace / 2)),
				Maui.TextAlignment.End => new CGPoint(0, -Math.Max(1, availableSpace)),
				_ => default,
			};

			// Scroll the content to the cursor position if it is hidden by the keyboard
			if (KeyboardAutoManagerScroll.IsKeyboardShowing && (VerticalTextAlignment == Maui.TextAlignment.Center || VerticalTextAlignment == Maui.TextAlignment.End))
			{
				var cursorRect = KeyboardAutoManagerScroll.FindCursorPosition();
				var keyboardTop = KeyboardAutoManagerScroll.KeyboardFrame.Top;

				if (cursorRect.HasValue && cursorRect.Value.Bottom > keyboardTop)
				{
					var offset = cursorRect.Value.Bottom - KeyboardAutoManagerScroll.KeyboardFrame.Top;
					ContentOffset = new CGPoint(ContentOffset.X, ContentOffset.Y + offset);
				}
			}
		}

		void UpdatePlaceholderFont(UIFont? value)
		{
			_defaultPlaceholderSize ??= _placeholderLabel.Font.PointSize;
			_placeholderLabel.Font = value ?? _placeholderLabel.Font.WithSize(
				value?.PointSize ?? _defaultPlaceholderSize.Value)!;
		}

		[UnconditionalSuppressMessage("Memory", "MEM0002", Justification = IUIViewLifeCycleEvents.UnconditionalSuppressMessage)]
		EventHandler? _movedToWindow;
		event EventHandler IUIViewLifeCycleEvents.MovedToWindow
		{
			add => _movedToWindow += value;
			remove => _movedToWindow -= value;
		}

		public override void MovedToWindow()
		{
			base.MovedToWindow();
			_movedToWindow?.Invoke(this, EventArgs.Empty);
		}
	}
}
