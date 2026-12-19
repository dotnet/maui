using System;
using System.Diagnostics.CodeAnalysis;
using System.Drawing;
using System.Runtime.CompilerServices;
using CoreGraphics;
using Foundation;
using ObjCRuntime;
using UIKit;

namespace Microsoft.Maui.Platform
{
	public class MauiSearchBar : UISearchBar, IUIViewLifeCycleEvents
	{
		[UnconditionalSuppressMessage("Memory", "MEM0002", Justification = "Proven safe: delegate is cleared in WillMoveToWindow(null) before view is released")]
		SearchEditorDelegate? _searchEditorDelegate;
		UITextFieldViewMode _defaultClearButtonMode;
		UITextFieldViewMode? _appliedClearButtonMode;
		WeakReference<UITextField>? _clearButtonModeEditor;
		// UIKit retains the native button, not necessarily its managed wrapper.
		static readonly ConditionalWeakTable<MauiSearchBar, UIButton> s_clearButtonWithHiddenOverride = new();
		bool _appliedClearButtonHidden;
		bool? _cancelButtonVisibilityBeforeOverride;
		bool? _appliedCancelButtonVisibility;
		int _textVersion;
		(int Attachment, int Text) _textNotificationVersion;

		internal int AttachmentVersion { get; set; }
		internal bool IsTextNotificationCurrent => _textNotificationVersion == (AttachmentVersion, _textVersion);

		public MauiSearchBar() : this(RectangleF.Empty)
		{
		}

		public MauiSearchBar(NSCoder coder) : base(coder)
		{
		}

		public MauiSearchBar(CGRect frame) : base(frame)
		{
		}

		protected MauiSearchBar(NSObjectFlag t) : base(t)
		{
		}

		protected internal MauiSearchBar(NativeHandle handle) : base(handle)
		{
		}

		// Native Changed doesn't fire when the Text Property is set in code
		// We use this event as a way to fire changes whenever the Text changes
		// via code or user interaction.
		[UnconditionalSuppressMessage("Memory", "MEM0001", Justification = "Proven safe in test: MemoryTests.HandlerDoesNotLeak")]
		public event EventHandler<UISearchBarTextChangedEventArgs>? TextSetOrChanged;

		public override string? Text
		{
			get => base.Text;
			set
			{
				var attachmentVersion = AttachmentVersion;
				var old = base.Text;
				var textVersion = old != value ? ++_textVersion : _textVersion;

				base.Text = value;

				if (old != value && TextSetOrChanged is { } textSetOrChanged)
				{
					// Subscribers can set Text again before the outer notification is delivered.
					var previousVersion = _textNotificationVersion;
					_textNotificationVersion = (attachmentVersion, textVersion);
					try
					{
						textSetOrChanged(this, new UISearchBarTextChangedEventArgs(value ?? String.Empty));
					}
					finally
					{
						_textNotificationVersion = previousVersion;
					}
				}
			}
		}

		[UnconditionalSuppressMessage("Memory", "MEM0001", Justification = "Proven safe in test: MemoryTests.HandlerDoesNotLeak")]
		internal event EventHandler? OnMovedToWindow;
		[UnconditionalSuppressMessage("Memory", "MEM0001", Justification = "Proven safe in test: MemoryTests.HandlerDoesNotLeak")]
		internal event EventHandler? EditingChanged;
		// Fires whenever the cursor position or text selection changes in the search field,
		// including user-initiated cursor repositioning (tap, long-press) and keyboard navigation.
		// Mirrors the MauiTextField.SelectionChanged pattern for Entry.
		[UnconditionalSuppressMessage("Memory", "MEM0001", Justification = "Proven safe in test: MemoryTests.HandlerDoesNotLeak")]
		internal event EventHandler? SelectionChanged;

		internal bool ApplyCancelButtonVisibility(bool visible, bool hasOverride)
		{
			if (hasOverride)
			{
				var current = ShowsCancelButton;
				if (_appliedCancelButtonVisibility != current)
					_cancelButtonVisibilityBeforeOverride = current;
				_appliedCancelButtonVisibility = visible;
			}
			else
			{
				_cancelButtonVisibilityBeforeOverride = null;
				_appliedCancelButtonVisibility = null;
			}

			return this.SetCancelButtonVisibility(visible);
		}

		internal void RestoreCancelButtonVisibility()
		{
			var previous = _cancelButtonVisibilityBeforeOverride;
			var applied = _appliedCancelButtonVisibility;
			_cancelButtonVisibilityBeforeOverride = null;
			_appliedCancelButtonVisibility = null;
			if (previous is bool visibility && ShowsCancelButton == applied)
				this.SetCancelButtonVisibility(visibility);
		}

		internal void UpdateClearButtonVisibility(ISearchBar searchBar)
		{
			if (!OperatingSystem.IsMacCatalyst())
				return;

			var button = this.GetClearButton();
			if (s_clearButtonWithHiddenOverride.TryGetValue(this, out var tracked) && tracked != button)
				RestoreClearButtonVisibility();

			if (button is null)
				return;

			var shouldHide = !searchBar.AllowsCancelButton() || string.IsNullOrEmpty(searchBar.Text);
			var hidden = button.Hidden;
			if (hidden != _appliedClearButtonHidden)
				s_clearButtonWithHiddenOverride.Remove(this);
			if (hidden == shouldHide)
				return;

			// Reversing our last write restores the original value instead of taking ownership again.
			if (!s_clearButtonWithHiddenOverride.Remove(this))
				s_clearButtonWithHiddenOverride.Add(this, button);
			_appliedClearButtonHidden = shouldHide;
			button.Hidden = shouldHide;
		}

		internal void RestoreClearButtonVisibility()
		{
			if (!s_clearButtonWithHiddenOverride.TryGetValue(this, out var button))
				return;

			s_clearButtonWithHiddenOverride.Remove(this);
			if (button.Handle != IntPtr.Zero && button.Hidden == _appliedClearButtonHidden)
				button.Hidden = !_appliedClearButtonHidden;
		}

		internal void UpdateClearButtonMode(ClearButtonVisibility? visibility)
		{
			var editor = this.GetSearchTextField();
			var sameEditor = _clearButtonModeEditor?.TryGetTarget(out var previousEditor) == true &&
				ReferenceEquals(editor, previousEditor);
			if (visibility is ClearButtonVisibility mode && editor is not null)
			{
				var currentMode = editor.ClearButtonMode;
				if (!sameEditor)
					_clearButtonModeEditor = new(editor);
				if (!sameEditor || _appliedClearButtonMode != currentMode)
					_defaultClearButtonMode = currentMode;

				var platformMode = mode == ClearButtonVisibility.WhileEditing
					? UITextFieldViewMode.WhileEditing
					: UITextFieldViewMode.Never;
				_appliedClearButtonMode = platformMode;
				if (currentMode != platformMode)
					editor.ClearButtonMode = platformMode;
			}
			else if (visibility is null)
			{
				var applied = _appliedClearButtonMode;
				_appliedClearButtonMode = null;
				_clearButtonModeEditor = null;
				if (sameEditor && editor is not null && editor.ClearButtonMode == applied && applied != _defaultClearButtonMode)
					editor.ClearButtonMode = _defaultClearButtonMode;
			}
		}

		public override void WillMoveToWindow(UIWindow? window)
		{
			var editor = this.GetSearchTextField();

			base.WillMoveToWindow(window);

			if (editor != null)
			{
				editor.EditingChanged -= OnEditingChanged;
				editor.Delegate = null!; // UITextField.Delegate binding is non-nullable, but the underlying ObjC property accepts nil to clear the delegate
				_searchEditorDelegate = null;

				if (window != null)
				{
					editor.EditingChanged += OnEditingChanged;
					// UISearchBar manages its behavior via UISearchBarDelegate (separate hierarchy from
					// UITextFieldDelegate). Setting our own delegate on the internal editor is safe;
					// we only observe DidChangeSelection without interfering with search bar behavior.
					_searchEditorDelegate = new SearchEditorDelegate(this);
					editor.Delegate = _searchEditorDelegate;
				}
			}

			if (window != null)
				OnMovedToWindow?.Invoke(this, EventArgs.Empty);
		}

		[UnconditionalSuppressMessage("Memory", "MEM0003", Justification = "Proven safe in test: MemoryTests.HandlerDoesNotLeak")]
		void OnEditingChanged(object? sender, EventArgs e)
		{
			EditingChanged?.Invoke(this, EventArgs.Empty);
		}

		// Delegate that detects selection/cursor changes on the internal UITextField.
		// UITextFieldDelegate.DidChangeSelection (iOS 13+) fires for tap-to-reposition,
		// long-press selection, keyboard arrow navigation, and text input.
		internal sealed class SearchEditorDelegate : UITextFieldDelegate
		{
			readonly WeakReference<MauiSearchBar> _owner;

			public SearchEditorDelegate(MauiSearchBar owner)
			{
				_owner = new(owner);
			}

			public override void DidChangeSelection(UITextField textField)
			{
				if (_owner.TryGetTarget(out var owner))
				{
					owner.SelectionChanged?.Invoke(owner, EventArgs.Empty);
				}
			}

			// Adds the items of the context flyout of the search bar, or of one of its parents, to the edit menu.
			// Returning null keeps the system's menu.
			[System.Runtime.Versioning.SupportedOSPlatform("ios16.0")]
			[System.Runtime.Versioning.SupportedOSPlatform("maccatalyst16.0")]
			public override UIMenu? GetEditMenu(UITextField textField, NSRange range, UIMenuElement[] suggestedActions) =>
				ContextFlyoutEditMenu.AddItems(textField, null, suggestedActions);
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