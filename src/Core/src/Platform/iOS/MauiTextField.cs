using System;
using System.Diagnostics.CodeAnalysis;
using CoreGraphics;
using Foundation;
using Microsoft.Maui.Graphics;
using UIKit;

namespace Microsoft.Maui.Platform
{

	public class MauiTextField : UITextField, IUIViewLifeCycleEvents, IInputBorderTextField
	{
		internal const string ReadOnlyEntryGesturesSwitch = "Microsoft.Maui.RuntimeFeature.EnableReadOnlyEntryGestures";

		// UITextField's RoundedRect border uses an approximately 5pt corner radius.
		const float roundedRectCornerRadius = 5f;

		CGSize _lastFocusHaloBoundsSize;
		UITextBorderStyle _lastFocusHaloBorderStyle;
		InputBorderShape? _inputBorderShape;
		InputBorderShape? _lastFocusHaloInputBorderShape;
		UIEdgeInsets _inputBorderTextInsets;

		public MauiTextField(CGRect frame)
			: base(frame)
		{
		}

		public MauiTextField()
		{
		}

		internal bool IsReadOnly { get; set; }

		internal bool ReadOnlyEntryGesturesEnabled { get; } =
			AppContext.TryGetSwitch(ReadOnlyEntryGesturesSwitch, out var enabled) && enabled;

		internal bool RestrictsReadOnlyFocus => ReadOnlyEntryGesturesEnabled && IsReadOnly;

		// The manager for the incoming Entry can install gestures before the outgoing one is disposed.
		internal IEntry? MauiGestureEntry
		{
			get => _mauiGestureEntry?.TryGetTarget(out var entry) == true ? entry : null;
			set
			{
				if (value is null)
					_mauiGestureEntry = null;
				else if (_mauiGestureEntry is null)
					_mauiGestureEntry = new(value);
				else
					_mauiGestureEntry.SetTarget(value);
			}
		}

		internal bool IsEntryInteractionEnabled(IEntry entry) =>
			!entry.InputTransparent && (!entry.IsReadOnly || (entry.IsEnabled && ReferenceEquals(MauiGestureEntry, entry)));

		public override bool CanBecomeFirstResponder => !RestrictsReadOnlyFocus && base.CanBecomeFirstResponder;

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

		public override CGRect TextRect(CGRect forBounds) =>
			base.TextRect(forBounds.InsetForInputBorder(_inputBorderTextInsets));

		public override CGRect EditingRect(CGRect forBounds) =>
			base.EditingRect(forBounds.InsetForInputBorder(_inputBorderTextInsets));

		public override CGRect PlaceholderRect(CGRect forBounds) =>
			base.PlaceholderRect(forBounds.InsetForInputBorder(_inputBorderTextInsets));

		/// <inheritdoc/>
		public override CGSize SizeThatFits(CGSize size)
		{
			var desired = base.SizeThatFits(size);
			return new CGSize(desired.Width, desired.Height + _inputBorderTextInsets.Top + _inputBorderTextInsets.Bottom);
		}

		void IInputBorderTextField.UpdateInputBorder(InputBorderShape? shape, UIEdgeInsets textInsets)
		{
			var insetsChanged = !_inputBorderTextInsets.Equals(textInsets);

			_inputBorderShape = shape;
			_inputBorderTextInsets = textInsets;

			if (shape is null && _lastFocusHaloInputBorderShape is not null)
			{
				// Let LayoutSubviews rebuild the native halo for the restored border style.
				_lastFocusHaloInputBorderShape = null;
				_lastFocusHaloBoundsSize = default;
				if (OperatingSystem.IsMacCatalystVersionAtLeast(26))
					FocusEffect = null;
			}

			if (insetsChanged || shape is not null)
				SetNeedsLayout();
		}

		public override void LayoutSubviews()
		{
			base.LayoutSubviews();

			// On MacCatalyst 26+, the system's default keyboard focus halo around a
			// UITextField with BorderStyle == RoundedRect renders as a fully rounded
			// (pill-shaped) outline that doesn't match the field's actual corner radius.
			// Provide a custom UIFocusHaloEffect whose path follows the field's
			// rounded-rect bounds so the halo aligns with the border.
			// See: https://developer.apple.com/documentation/uikit/uifocushaloeffect
			if (OperatingSystem.IsMacCatalystVersionAtLeast(26))
			{
				// A custom IInputBorder replaces the rounded-rect border, so the halo follows its shape instead.
				if (_inputBorderShape is not null)
				{
					if (Bounds.Width > 0 && Bounds.Height > 0
					 && (Bounds.Size != _lastFocusHaloBoundsSize || !ReferenceEquals(_inputBorderShape, _lastFocusHaloInputBorderShape)))
					{
						_lastFocusHaloBoundsSize = Bounds.Size;
						_lastFocusHaloBorderStyle = BorderStyle;
						_lastFocusHaloInputBorderShape = _inputBorderShape;
						FocusEffect = _inputBorderShape.CreateInputBorderFocusHalo(Bounds);
					}
				}
				else if (BorderStyle == UITextBorderStyle.RoundedRect
				 && Bounds.Width > 0 && Bounds.Height > 0
				 && (Bounds.Size != _lastFocusHaloBoundsSize || BorderStyle != _lastFocusHaloBorderStyle))
				{
					_lastFocusHaloBoundsSize = Bounds.Size;
					_lastFocusHaloBorderStyle = BorderStyle;
					var path = UIBezierPath.FromRoundedRect(Bounds, roundedRectCornerRadius);
					FocusEffect = UIFocusHaloEffect.Create(path);
				}
				else if (BorderStyle != UITextBorderStyle.RoundedRect && _lastFocusHaloBorderStyle == UITextBorderStyle.RoundedRect)
				{
					_lastFocusHaloBorderStyle = BorderStyle;
					FocusEffect = null;
				}
			}
		}

		public override string? Text
		{
			get => base.Text;
			set
			{
				var old = base.Text;

				base.Text = value;

				if (old != value && !_suppressTextPropertySet)
					TextPropertySet?.Invoke(this, EventArgs.Empty);
			}
		}

		public override NSAttributedString? AttributedText
		{
			get => base.AttributedText;
			set
			{
				var old = base.AttributedText;

				base.AttributedText = value;

				if (old?.Value != value?.Value)
					TextPropertySet?.Invoke(this, EventArgs.Empty);
			}
		}

		public override UITextRange? SelectedTextRange
		{
			get => base.SelectedTextRange;
			set
			{
				var old = base.SelectedTextRange;

				base.SelectedTextRange = value;

				if (old?.Start != value?.Start || old?.End != value?.End)
					SelectionChanged?.Invoke(this, EventArgs.Empty);
			}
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

		[UnconditionalSuppressMessage("Memory", "MEM0001", Justification = "Proven safe in test: MemoryTests.HandlerDoesNotLeak")]
		public event EventHandler? TextPropertySet;
		[UnconditionalSuppressMessage("Memory", "MEM0001", Justification = "Proven safe in test: MemoryTests.HandlerDoesNotLeak")]
		internal event EventHandler? SelectionChanged;

		/// <summary>
		/// When set to <c>true</c>, suppresses the <see cref="TextPropertySet"/> event during
		/// controlled text updates (e.g., preserving text across IsPassword toggles) to avoid
		/// triggering unintended binding/handler side effects.
		/// </summary>
		bool _suppressTextPropertySet;

		internal void SuppressTextPropertySet(bool suppress)
		{
			_suppressTextPropertySet = suppress;
		}
	}
}