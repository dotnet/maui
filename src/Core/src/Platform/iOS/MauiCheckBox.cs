using System;
using System.Diagnostics.CodeAnalysis;
using CoreGraphics;
using Microsoft.Maui.Graphics;
using ObjCRuntime;
using UIKit;

namespace Microsoft.Maui.Platform
{
	public class MauiCheckBox : UIButton, IUIViewLifeCycleEvents
	{
		// All these values were chosen to just match the android drawables that are used
		const float DefaultSize = 18.0f;
		const float LineWidth = 2.0f;

		static UIImage? Checked;
		static UIImage? Unchecked;
		static UIImage? Indeterminate;
		UIImage? CheckedDisabledAndTinted;
		UIImage? UncheckedDisabledAndTinted;
		UIImage? _image;
		UIImage? IndeterminateDisabledAndTinted;

		UIAccessibilityTrait _accessibilityTraits;

		Color? _tintColor;
		Color? _managedTintColor;
		UIColor? _managedTintUIColor;
		bool _isChecked;
		bool _isIndeterminate;
		bool _isEnabled;
		bool _disposed;

		readonly WeakEventManager _weakEventManager = new WeakEventManager();

		public event EventHandler? CheckedChanged
		{
			add => _weakEventManager.AddEventHandler(value);
			remove => _weakEventManager.RemoveEventHandler(value);
		}

		public MauiCheckBox()
		{
			ContentMode = UIViewContentMode.Center;
			ImageView.ContentMode = UIViewContentMode.ScaleAspectFit;
			HorizontalAlignment = UIControlContentHorizontalAlignment.Center;
			VerticalAlignment = UIControlContentVerticalAlignment.Center;
#pragma warning disable CA1416 // TODO: both has [UnsupportedOSPlatform("ios15.0")]
#pragma warning disable CA1422 // Validate platform compatibility
			AdjustsImageWhenDisabled = false;
			AdjustsImageWhenHighlighted = false;
#pragma warning restore CA1422 // Validate platform compatibility
#pragma warning restore CA1416
			TouchUpInside += OnTouchUpInside;
		}

		// Raised instead of flipping IsChecked when UsesManagedToggle is set (used by TriStateCheckboxHandler).
		internal event EventHandler? ToggleRequested
		{
			add => _weakEventManager.AddEventHandler(value);
			remove => _weakEventManager.RemoveEventHandler(value);
		}

		internal bool UsesManagedToggle { get; set; }

		void OnTouchUpInside(object? sender, EventArgs e)
		{
			if (UsesManagedToggle)
			{
				_weakEventManager.HandleEvent(this, e, nameof(ToggleRequested));
				return;
			}

			IsChecked = !IsChecked;
			_weakEventManager.HandleEvent(this, e, nameof(CheckedChanged));
		}

		internal float MinimumViewSize { get; set; }

		bool UsesManagedCaption { get; set; }

		internal void UpdateManagedCaption(object? content)
		{
			var text = content as string;
			var hasManagedCaption = !string.IsNullOrEmpty(text);
			if (content is not null || UsesManagedCaption)
			{
				UsesManagedCaption = hasManagedCaption;
				SetTitle(hasManagedCaption ? text : null, UIControlState.Normal);
			}

			if (hasManagedCaption && TitleLabel is { } title)
			{
				SetTitleColor(UIColor.Label, UIControlState.Normal);
				SetTitleColor(UIColor.TertiaryLabel, UIControlState.Disabled);
				if (UIFont.GetPreferredFontForTextStyle(UIFontTextStyle.Body) is { } font)
					title.Font = font;
				title.AdjustsFontForContentSizeCategory = true;
				title.Lines = 0;
				title.LineBreakMode = UILineBreakMode.WordWrap;
			}
		}

		internal uint BackgroundColorVersion { get; private set; }

		public override UIColor? BackgroundColor
		{
			set
			{
				// UIKit can return a different UIColor object for the same assignment.
				BackgroundColorVersion++;
				base.BackgroundColor = value;
			}
		}

		public bool IsChecked
		{
			get => _isChecked;
			set => SetCheckedState(value, _isIndeterminate);
		}

		internal void SetTriState(bool? isChecked) => SetCheckedState(isChecked == true, isChecked is null);

		void SetCheckedState(bool isChecked, bool isIndeterminate)
		{
			if (_isChecked == isChecked && _isIndeterminate == isIndeterminate)
				return;

			_isChecked = isChecked;
			_isIndeterminate = isIndeterminate;
			UpdateDisplay();
		}

		public bool IsEnabled
		{
			get => _isEnabled;
			set
			{
				if (value == _isEnabled)
					return;

				_isEnabled = value;
				UserInteractionEnabled = IsEnabled;
				UpdateDisplay();
			}
		}

		public Color? CheckBoxTintColor
		{
			get => _managedTintColor ?? _tintColor;
			set
			{
				if (_tintColor == value)
					return;

				CheckedDisabledAndTinted = null;
				UncheckedDisabledAndTinted = null;
				IndeterminateDisabledAndTinted = null;
				_tintColor = value;
				CheckBoxTintUIColor = value?.ToPlatform();
			}
		}

		// Rendering an override leaves UIKit's explicit or inherited tints untouched.
		internal void SetManagedCheckBoxTint(Color? value)
		{
			if (_managedTintColor == value)
				return;

			_managedTintColor = value;
			_managedTintUIColor = value?.ToPlatform();
			CheckedDisabledAndTinted = null;
			UncheckedDisabledAndTinted = null;
			IndeterminateDisabledAndTinted = null;
			UpdateDisplay();
		}

		UIColor? _checkBoxTintUIColor;
		UIColor? CheckBoxTintUIColor
		{
			get
			{
				return _managedTintUIColor ?? _checkBoxTintUIColor ?? UIColor.White;
			}
			set
			{
				if (value == _checkBoxTintUIColor)
					return;

				_checkBoxTintUIColor = value;
				ImageView.TintColor = value;
				TintColor = value;

				if (Enabled)
					SetNeedsDisplay();
				else
					UpdateDisplay();
			}
		}

		// Only the setter is overridden: UIKit reads isEnabled several times in every layout pass and measure, and an
		// overridden getter would make each of those reads call into managed code.
		public override bool Enabled
		{
			set
			{
				bool changed = base.Enabled != value;
				base.Enabled = value;

				if (changed)
					UpdateDisplay();
			}
		}

		protected virtual UIImage GetCheckBoxImage()
		{
			// Ideally I would use the static images here but when disabled it always tints them grey
			// and I don't know how to make it not tint them gray
			if (_managedTintColor is not null || (!Enabled && _tintColor is not null))
			{
				if (_isIndeterminate)
				{
					return IndeterminateDisabledAndTinted ??=
						CreateCheckBox(CreateDashMark()).ImageWithRenderingMode(UIImageRenderingMode.AlwaysOriginal);
				}
				if (IsChecked)
				{
					return CheckedDisabledAndTinted ??=
						CreateCheckBox(CreateCheckMark()).ImageWithRenderingMode(UIImageRenderingMode.AlwaysOriginal);
				}

				return UncheckedDisabledAndTinted ??=
					CreateCheckBox(null).ImageWithRenderingMode(UIImageRenderingMode.AlwaysOriginal);
			}

			Checked ??= CreateCheckBox(CreateCheckMark()).ImageWithRenderingMode(UIImageRenderingMode.AlwaysTemplate);
			Unchecked ??= CreateCheckBox(null).ImageWithRenderingMode(UIImageRenderingMode.AlwaysTemplate);

			if (_isIndeterminate)
			{
				return Indeterminate ??= CreateCheckBox(CreateDashMark(), UIColor.White)
					.ImageWithRenderingMode(UIImageRenderingMode.AlwaysTemplate);
			}
			return IsChecked ? Checked : Unchecked;
		}

		static UIBezierPath CreateBoxPath(CGRect backgroundRect) => UIBezierPath.FromOval(backgroundRect);
		static UIBezierPath CreateCheckPath() => new UIBezierPath
		{
			LineWidth = (nfloat)0.077,
			LineCapStyle = CGLineCap.Round,
			LineJoinStyle = CGLineJoin.Round
		};

		static void DrawCheckMark(UIBezierPath path)
		{
			path.MoveTo(new CGPoint(0.72f, 0.22f));
			path.AddLineTo(new CGPoint(0.33f, 0.6f));
			path.AddLineTo(new CGPoint(0.15f, 0.42f));
		}

		UIImage CreateCheckBox(UIImage? check, UIColor? color = null)
		{
			var renderer = new UIGraphicsImageRenderer(new CGSize(DefaultSize, DefaultSize));
			var image = renderer.CreateImage((UIGraphicsImageRendererContext ctx) =>
			{
				var context = ctx.CGContext;
				RenderCheckMark(context, check, color ?? CheckBoxTintUIColor ?? UIColor.White);
			});
			return image;
		}

		static void RenderCheckMark(CGContext context, UIImage? check, UIColor color)
		{
			color.SetFill();
			color.SetStroke();

			var vPadding = LineWidth / 2;
			var hPadding = LineWidth / 2;
			var diameter = DefaultSize - LineWidth;

			var backgroundRect = new CGRect(hPadding, vPadding, diameter, diameter);
			var boxPath = CreateBoxPath(backgroundRect);
			boxPath.LineWidth = LineWidth;
			boxPath.Stroke();

			if (check != null)
			{
				boxPath.Fill();
				check.Draw(new CGPoint(0, 0), CGBlendMode.DestinationOut, 1);
			}
		}

		static UIImage CreateCheckMark()
		{
			using var renderer = new UIGraphicsImageRenderer(new CGSize(DefaultSize, DefaultSize));
			var image = renderer.CreateImage((UIGraphicsImageRendererContext ctx) =>
			{
				var context = ctx.CGContext;
				RenderCheckMark(context);
			});
			return image;
		}

		static void RenderCheckMark(CGContext context)
		{
			context.SaveState();

			var vPadding = LineWidth / 2;
			var hPadding = LineWidth / 2;
			var diameter = DefaultSize - LineWidth;

			var checkPath = CreateCheckPath();

			context.TranslateCTM(hPadding + (nfloat)(0.05 * diameter), vPadding + (nfloat)(0.1 * diameter));
			context.ScaleCTM(diameter, diameter);
			DrawCheckMark(checkPath);
			UIColor.White.SetStroke();
			checkPath.Stroke();

			context.RestoreState();
		}

		static UIImage CreateDashMark()
		{
			using var renderer = new UIGraphicsImageRenderer(new CGSize(DefaultSize, DefaultSize));
			var image = renderer.CreateImage((UIGraphicsImageRendererContext ctx) =>
			{
				var context = ctx.CGContext;
				context.SaveState();
				var padding = LineWidth / 2;
				var diameter = DefaultSize - LineWidth;
				var dashPath = CreateCheckPath();
				context.TranslateCTM(padding, padding);
				context.ScaleCTM(diameter, diameter);
				dashPath.MoveTo(new CGPoint(0.27f, 0.5f));
				dashPath.AddLineTo(new CGPoint(0.73f, 0.5f));
				UIColor.White.SetStroke();
				dashPath.Stroke();
				context.RestoreState();
			});
			return image;
		}

		public override CGSize SizeThatFits(CGSize size)
		{
			if (UsesManagedCaption && CurrentTitle is { Length: > 0 } && TitleLabel is { } title)
			{
				var glyphSize = Math.Max(MinimumViewSize, DefaultSize);
				var textSize = title.SizeThatFits(new CGSize(Math.Max(0, size.Width - glyphSize), size.Height));
				return new CGSize(glyphSize + textSize.Width, Math.Max(glyphSize, textSize.Height));
			}

			var result = base.SizeThatFits(size);
			var height = Math.Max(MinimumViewSize, result.Height);
			var width = Math.Max(MinimumViewSize, result.Width);
			var final = Math.Min(width, height);

			return new CGSize(final, final);
		}

		public override void LayoutSubviews()
		{
			base.LayoutSubviews();

			// The state the image depends on sets it when it changes. Layout sets the first image, and another one that an
			// override of GetCheckBoxImage returns, but doesn't set the same image again on every layout pass.
			var image = GetCheckBoxImage();
			if (!ReferenceEquals(image, _image))
			{
				UpdateDisplay(image);
			}

			if (UsesManagedCaption && CurrentTitle is { Length: > 0 } && TitleLabel is { } title && ImageView is { } glyph)
			{
				var glyphArea = Math.Min(Bounds.Width, Math.Max(MinimumViewSize, DefaultSize));
				var glyphSize = Math.Min(DefaultSize, Math.Min(glyphArea, Bounds.Height));
				var rightToLeft = EffectiveUserInterfaceLayoutDirection == UIUserInterfaceLayoutDirection.RightToLeft;
				var glyphStart = rightToLeft ? Bounds.Right - glyphArea : Bounds.Left;
				glyph.Frame = new CGRect(glyphStart + (glyphArea - glyphSize) / 2, Bounds.Y + (Bounds.Height - glyphSize) / 2, glyphSize, glyphSize);
				title.Frame = new CGRect(rightToLeft ? Bounds.Left : Bounds.Left + glyphArea, Bounds.Y, Bounds.Width - glyphArea, Bounds.Height);
			}
		}

		protected override void Dispose(bool disposing)
		{
			if (_disposed)
				return;

			_disposed = true;
			if (disposing)
				TouchUpInside -= OnTouchUpInside;

			base.Dispose(disposing);
		}

		void UpdateDisplay() => UpdateDisplay(GetCheckBoxImage());

		void UpdateDisplay(UIImage image)
		{
			_image = image;
			var displayedImage = _managedTintUIColor is { } tint && image.RenderingMode != UIImageRenderingMode.AlwaysOriginal
				? TintTemplateImage(image, tint)
				: image;
			SetImage(displayedImage, UIControlState.Normal);
			SetNeedsDisplay();
		}

		static UIImage TintTemplateImage(UIImage image, UIColor tint)
		{
			using var format = new UIGraphicsImageRendererFormat
			{
				Opaque = false,
				Scale = image.CurrentScale,
				PreferredRange = UIGraphicsImageRendererFormatRange.Standard,
			};
			using var renderer = new UIGraphicsImageRenderer(image.Size, format);
			// A factory template may use a grayscale color space. Repaint its alpha mask in color.
			var bounds = new CGRect(CGPoint.Empty, image.Size);
			var tinted = renderer.CreateImage(context =>
			{
				image.Draw(bounds);
				tint.SetFill();
				context.FillRect(bounds, CGBlendMode.SourceIn);
			});
			return tinted.ImageWithRenderingMode(UIImageRenderingMode.AlwaysOriginal);
		}

		static UIKit.UIAccessibilityTrait? s_switchAccessibilityTraits;
		UIKit.UIAccessibilityTrait SwitchAccessibilityTraits
		{
			get
			{
				// Accessibility Traits are none if VO is off
				// So we return None until we detect that it's been turned on
				if (base.AccessibilityTraits == UIAccessibilityTrait.None)
					return UIAccessibilityTrait.None;

				if (s_switchAccessibilityTraits == null ||
					s_switchAccessibilityTraits == UIKit.UIAccessibilityTrait.None)
				{
					s_switchAccessibilityTraits = new UIKit.UISwitch().AccessibilityTraits;
				}

				return s_switchAccessibilityTraits ?? UIKit.UIAccessibilityTrait.None;
			}
		}

		public override UIAccessibilityTrait AccessibilityTraits
		{
			get => _accessibilityTraits |= SwitchAccessibilityTraits;
			set => _accessibilityTraits = value | SwitchAccessibilityTraits;
		}

		public override string? AccessibilityValue
		{
			get => _isIndeterminate ? "mixed" : (IsChecked) ? "1" : "0";
			set { }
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