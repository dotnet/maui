using System;
using Foundation;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform;
using ObjCRuntime;
using UIKit;

namespace Microsoft.Maui.Handlers
{
	public partial class EntryHandler : ViewHandler<IEntry, MauiTextField>
	{
		readonly MauiTextFieldProxy _proxy = new();

		protected override MauiTextField CreatePlatformView()
		{
			var platformEntry = new MauiTextField
			{
				BorderStyle = UITextBorderStyle.RoundedRect,
				ClipsToBounds = true
			};

			platformEntry.AddMauiDoneAccessoryView(this);
			return platformEntry;
		}

		public override void SetVirtualView(IView view)
		{
			base.SetVirtualView(view);

			_proxy.SetVirtualView(PlatformView);
		}

		protected override void ConnectHandler(MauiTextField platformView)
		{
			_proxy.Connect(this, VirtualView, platformView);
		}

		protected override void DisconnectHandler(MauiTextField platformView)
		{
			_proxy.Disconnect(platformView);
		}

		public static void MapText(IEntryHandler handler, IEntry entry)
		{
			handler.PlatformView?.UpdateText(entry);

			// Any text update requires that we update any attributed string formatting
			MapFormatting(handler, entry);
		}

		public static void MapBackground(IEntryHandler handler, IEntry entry)
		{
			if (handler.PlatformView is not MauiTextField platformView)
				return;

			if (entry.Background is ImageSourcePaint image)
			{
				var provider = handler.GetRequiredService<IImageSourceServiceProvider>();
				platformView.UpdateBackgroundImageSourceAsync(image.ImageSource, provider)
					.FireAndForget(handler);
				return;
			}
			else if (entry.Background.IsNullOrEmpty())
			{
				platformView.RemoveBackgroundLayer();
				platformView.BackgroundColor = null;
				return;
			}
			else
			{
				platformView.UpdateBackground(entry);
			}
		}

		public static void MapTextColor(IEntryHandler handler, IEntry entry)
		{
			handler.PlatformView?.UpdateTextColor(entry);
			if (entry.ClearButtonVisibility == ClearButtonVisibility.WhileEditing)
			{
				handler.PlatformView?.UpdateClearButtonColor(entry);
			}
		}

		public static void MapIsPassword(IEntryHandler handler, IEntry entry) =>
			handler.PlatformView?.UpdateIsPassword(entry);

		public static void MapHorizontalTextAlignment(IEntryHandler handler, IEntry entry) =>
			handler.PlatformView?.UpdateHorizontalTextAlignment(entry);

		public static void MapVerticalTextAlignment(IEntryHandler handler, IEntry entry) =>
			handler?.PlatformView?.UpdateVerticalTextAlignment(entry);

		public static void MapIsTextPredictionEnabled(IEntryHandler handler, IEntry entry) =>
			handler.PlatformView?.UpdateIsTextPredictionEnabled(entry);

		public static void MapIsSpellCheckEnabled(IEntryHandler handler, IEntry entry) =>
			handler.PlatformView?.UpdateIsSpellCheckEnabled(entry);

		public static void MapMaxLength(IEntryHandler handler, IEntry entry) =>
			handler.PlatformView?.UpdateMaxLength(entry);

		public static void MapPlaceholder(IEntryHandler handler, IEntry entry) =>
			handler.PlatformView?.UpdatePlaceholder(entry);

		public static void MapPlaceholderColor(IEntryHandler handler, IEntry entry) =>
			handler.PlatformView?.UpdatePlaceholder(entry);

		public static void MapIsReadOnly(IEntryHandler handler, IEntry entry) =>
			handler.PlatformView?.UpdateIsReadOnly(entry);

		public static void MapKeyboard(IEntryHandler handler, IEntry entry) =>
			handler.PlatformView?.UpdateKeyboard(entry);

		public static void MapReturnType(IEntryHandler handler, IEntry entry) =>
			handler.PlatformView?.UpdateReturnType(entry);

		public static void MapFont(IEntryHandler handler, IEntry entry) =>
			handler.PlatformView?.UpdateFont(entry, handler.GetRequiredService<IFontManager>());

		public static void MapCharacterSpacing(IEntryHandler handler, IEntry entry) =>
			handler.PlatformView?.UpdateCharacterSpacing(entry);

		public static void MapCursorPosition(IEntryHandler handler, IEntry entry) =>
			handler.PlatformView?.UpdateCursorPosition(entry);

		public static void MapSelectionLength(IEntryHandler handler, IEntry entry) =>
			handler.PlatformView?.UpdateSelectionLength(entry);

		public static void MapClearButtonVisibility(IEntryHandler handler, IEntry entry) =>
			handler.PlatformView?.UpdateClearButtonVisibility(entry);

		public static void MapFormatting(IEntryHandler handler, IEntry entry)
		{
			handler.PlatformView?.UpdateMaxLength(entry);

			// Update all of the attributed text formatting properties
			handler.PlatformView?.UpdateCharacterSpacing(entry);

			// Setting any of those may have removed text alignment settings,
			// so we need to make sure those are applied, too
			handler.PlatformView?.UpdateHorizontalTextAlignment(entry);
		}

		protected virtual bool OnShouldReturn(UITextField view) =>
			_proxy.OnShouldReturn(view);

		class MauiTextFieldProxy
		{
			bool _set;
			WeakReference<EntryHandler>? _handler;
			WeakReference<IEntry>? _virtualView;

			IEntry? VirtualView => _virtualView is not null && _virtualView.TryGetTarget(out var v) ? v : null;

			EntryHandler? Handler => _handler is not null && _handler.TryGetTarget(out var h) ? h : null;

			public void Connect(EntryHandler handler, IEntry virtualView, MauiTextField platformView)
			{
				_handler = new(handler);
				_virtualView = new(virtualView);

				platformView.ShouldReturn += OnShouldReturn;
				platformView.EditingDidBegin += OnEditingBegan;
				platformView.EditingChanged += OnEditingChanged;
				platformView.EditingDidEnd += OnEditingEnded;
				platformView.TextPropertySet += OnTextPropertySet;
				if (OperatingSystem.IsIOSVersionAtLeast(26) || OperatingSystem.IsMacCatalystVersionAtLeast(26))
				{
					platformView.ShouldChangeCharactersInRanges += ShouldChangeCharactersInRanges;
				}
				else
				{
					platformView.ShouldChangeCharacters += OnShouldChangeCharacters;
				}
			}

			public void Disconnect(MauiTextField platformView)
			{
				_virtualView = null;
				_handler = null;

				platformView.ShouldReturn -= OnShouldReturn;
				platformView.EditingDidBegin -= OnEditingBegan;
				platformView.EditingChanged -= OnEditingChanged;
				platformView.EditingDidEnd -= OnEditingEnded;
				platformView.TextPropertySet -= OnTextPropertySet;
				if (OperatingSystem.IsIOSVersionAtLeast(26) || OperatingSystem.IsMacCatalystVersionAtLeast(26))
				{
					platformView.ShouldChangeCharactersInRanges -= ShouldChangeCharactersInRanges;
				}
				else
				{
					platformView.ShouldChangeCharacters -= OnShouldChangeCharacters;
				}

				if (_set)
					platformView.SelectionChanged -= OnSelectionChanged;

				_set = false;
			}

			public void SetVirtualView(MauiTextField platformView)
			{
				if (!_set)
					platformView.SelectionChanged += OnSelectionChanged;
				_set = true;
			}

			public bool OnShouldReturn(UITextField view)
			{
				KeyboardAutoManager.GoToNextResponderOrResign(view);

				VirtualView?.Completed();

				return false;
			}

			void OnEditingBegan(object? sender, EventArgs e)
			{
				if (sender is MauiTextField platformView && VirtualView is IEntry virtualView)
				{
					if (virtualView.SelectionLength > 0)
					{
						platformView.UpdateSelectionLength(virtualView);
					}
					else
					{
						platformView.UpdateCursorPosition(virtualView);
					}
					virtualView.IsFocused = true;
				}
			}

			void OnEditingChanged(object? sender, EventArgs e)
			{
				if (sender is MauiTextField platformView && VirtualView is IEntry virtualView)
				{
					// Update cursor position before updating text so that when TextChanged event fires,
					// the CursorPosition property reflects the current native cursor position
					virtualView.UpdateCursorPosition(platformView.GetCursorPosition());

					if (ReferenceEquals(VirtualView, virtualView))
						virtualView.UpdateTextFromEchoingHandler(Handler, platformView.Text);
				}
			}

			void OnEditingEnded(object? sender, EventArgs e)
			{
				if (sender is MauiTextField platformView && VirtualView is IEntry virtualView)
				{
					virtualView.UpdateTextFromEchoingHandler(Handler, platformView.Text);
					virtualView.IsFocused = false;
				}
			}

			void OnTextPropertySet(object? sender, EventArgs e)
			{
				if (sender is MauiTextField platformView)
					VirtualView?.UpdateTextFromEchoingHandler(Handler, platformView.Text);
			}

			bool ShouldChangeCharactersInRanges(UITextField textField, NSValue[] ranges, string replacementString)
			{
				if (ranges == null || ranges.Length == 0)
					return true;

				var maxLength = VirtualView?.MaxLength ?? -1;
				if (maxLength < 0)
					return true;

				// Handle null replacement string defensively
				replacementString ??= string.Empty;

				var currentText = textField.Text ?? string.Empty;

				// Copy and sort ranges (existing code is correct)
				var count = ranges.Length;
				var rangeArray = new NSRange[count];
				for (int i = 0; i < count; i++)
					rangeArray[i] = ranges[i].RangeValue;

				Array.Sort(rangeArray, (a, b) => (int)(b.Location - a.Location));

				// Simulate all range replacements (existing code is correct)
				for (int i = 0; i < count; i++)
				{
					var range = rangeArray[i];
					var start = (int)range.Location;
					var length = (int)range.Length;

					if (start < 0 || length < 0 || start > currentText.Length || start + length > currentText.Length)
						return false;

					var before = start > 0 ? currentText.Substring(0, start) : string.Empty;
					var afterIndex = start + length;
					var after = afterIndex < currentText.Length ? currentText.Substring(afterIndex) : string.Empty;
					currentText = before + replacementString + after;
				}

				var shouldChange = currentText.Length <= maxLength;

				// Paste truncation feature (matches pre-iOS 26 behavior)
				if (VirtualView is IEntry virtualView && !shouldChange && !string.IsNullOrWhiteSpace(replacementString) &&
					replacementString.Length >= maxLength)
				{
					virtualView.SetTextFromHandler(replacementString.AsSpan(0, maxLength).ToString(), Handler, rejectedNativeEdit: true);
				}

				return shouldChange;
			}

			bool OnShouldChangeCharacters(UITextField textField, NSRange range, string replacementString) =>
				VirtualView?.TextWithinMaxLength(textField.Text, range, replacementString, Handler) ?? false;

			void OnSelectionChanged(object? sender, EventArgs e)
			{
				if (sender is MauiTextField platformView && VirtualView is IEntry virtualView)
				{
					var cursorPosition = platformView.GetCursorPosition();
					var selectedTextLength = platformView.GetSelectedTextLength();

					if (virtualView.CursorPosition != cursorPosition)
						virtualView.CursorPosition = cursorPosition;

					if (virtualView.SelectionLength != selectedTextLength)
						virtualView.SelectionLength = selectedTextLength;
				}
			}
		}
	}
}
