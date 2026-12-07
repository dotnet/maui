#nullable enable
using System;
using Microsoft.Maui.Devices;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.System;

namespace Microsoft.Maui.Handlers
{
	public partial class EntryHandler : ViewHandler<IEntry, TextBox>
	{
		static readonly bool s_shouldBeDelayed = DeviceInfo.Idiom != DeviceIdiom.Desktop;
		bool _set;
		bool _suppressTextFeedback;
		bool _preservingNativeSelection;

		// Some Windows IMEs use Enter to confirm the current composition.
		// Those Enter presses should not trigger Entry.Completed.
		bool _enterKeyDownSeen;

		protected override TextBox CreatePlatformView() =>
			new MauiPasswordTextBox()
			{
				IsObfuscationDelayed = s_shouldBeDelayed
			};

		public override void SetVirtualView(IView view)
		{
			base.SetVirtualView(view);

			if (!_set)
				PlatformView.SelectionChanged += OnPlatformSelectionChanged;

			_set = true;
		}

		protected override void ConnectHandler(TextBox platformView)
		{
			platformView.KeyDown += OnPlatformKeyDown;
			platformView.KeyUp += OnPlatformKeyUp;
			platformView.LostFocus += OnPlatformLostFocus;
			platformView.TextChanged += OnPlatformTextChanged;
			platformView.SizeChanged += OnPlatformViewSizeChanged;
		}

		protected override void DisconnectHandler(TextBox platformView)
		{
			platformView.SizeChanged -= OnPlatformViewSizeChanged;
			platformView.KeyDown -= OnPlatformKeyDown;
			platformView.KeyUp -= OnPlatformKeyUp;
			platformView.LostFocus -= OnPlatformLostFocus;
			platformView.TextChanged -= OnPlatformTextChanged;

			_enterKeyDownSeen = false;

			if (_set)
				platformView.SelectionChanged -= OnPlatformSelectionChanged;

			_set = false;
		}

		public static void MapText(IEntryHandler handler, IEntry entry) =>
			handler.PlatformView?.UpdateText(entry);

		public static void MapIsPassword(IEntryHandler handler, IEntry entry) =>
			handler.PlatformView?.UpdateIsPassword(entry);

		public static void MapBackground(IEntryHandler handler, IEntry entry) =>
			handler.PlatformView?.UpdateBackground(entry);

		public static void MapTextColor(IEntryHandler handler, IEntry entry) =>
			handler.PlatformView?.UpdateTextColor(entry);

		public static void MapHorizontalTextAlignment(IEntryHandler handler, IEntry entry) =>
			handler.PlatformView?.UpdateHorizontalTextAlignment(entry);

		public static void MapVerticalTextAlignment(IEntryHandler handler, IEntry entry) =>
			handler.PlatformView?.UpdateVerticalTextAlignment(entry);

		public static void MapIsTextPredictionEnabled(IEntryHandler handler, IEntry entry) =>
			handler.PlatformView?.UpdateIsTextPredictionEnabled(entry);

		public static void MapIsSpellCheckEnabled(IEntryHandler handler, IEntry entry) =>
			handler.PlatformView?.UpdateIsSpellCheckEnabled(entry);

		public static void MapMaxLength(IEntryHandler handler, IEntry entry)
		{
			if (handler.PlatformView is not TextBox platformView)
				return;

			if (handler is not EntryHandler entryHandler || !entryHandler.HasPendingPropertyUpdateDuringMapping(nameof(IEntry.Text)))
			{
				platformView.UpdateMaxLength(entry);
				return;
			}

			var previous = entryHandler._suppressTextFeedback;
			entryHandler._suppressTextFeedback = true;
			try
			{
				platformView.UpdateMaxLength(entry);
			}
			finally
			{
				entryHandler._suppressTextFeedback = previous;
			}
		}

		public static void MapPlaceholder(IEntryHandler handler, IEntry entry) =>
			handler.PlatformView?.UpdatePlaceholder(entry);

		public static void MapPlaceholderColor(IEntryHandler handler, IEntry entry) =>
			handler.PlatformView?.UpdatePlaceholderColor(entry);

		public static void MapIsReadOnly(IEntryHandler handler, IEntry entry) =>
			handler.PlatformView?.UpdateIsReadOnly(entry);

		public static void MapFont(IEntryHandler handler, IEntry entry) =>
			handler.PlatformView?.UpdateFont(entry, handler.GetRequiredService<IFontManager>());

		public static void MapReturnType(IEntryHandler handler, IEntry entry) =>
			handler.PlatformView?.UpdateReturnType(entry);

		public static void MapClearButtonVisibility(IEntryHandler handler, IEntry entry) =>
			handler.PlatformView?.UpdateClearButtonVisibility(entry);

		public static void MapCharacterSpacing(IEntryHandler handler, IEntry entry) =>
			handler.PlatformView?.UpdateCharacterSpacing(entry);

		public static void MapKeyboard(IEntryHandler handler, IEntry entry) =>
			handler.PlatformView?.UpdateKeyboard(entry);

		public static void MapCursorPosition(IEntryHandler handler, IEntry entry) =>
			handler.PlatformView?.UpdateCursorPosition(entry);

		public static void MapSelectionLength(IEntryHandler handler, IEntry entry) =>
			UpdateTextInputSelectionLength(handler, entry);

		void OnPlatformTextChanged(object sender, TextChangedEventArgs args)
		{
			IElementHandler handler = this;
			if (_suppressTextFeedback || sender is not TextBox platformView || handler.VirtualView is not IEntry entry ||
				!ReferenceEquals(PlatformViewWithoutUpdateBarrier, platformView))
				return;

			var text = platformView is MauiPasswordTextBox passwordBox ? passwordBox.Password : platformView.Text;
			if (ReferenceEquals(handler.PlatformView, platformView) && ReferenceEquals(handler.VirtualView, entry))
				entry.UpdateText(text);
		}

		void OnPlatformLostFocus(object sender, RoutedEventArgs args)
		{
			_enterKeyDownSeen = false;
		}

		void OnPlatformKeyDown(object? sender, KeyRoutedEventArgs args) =>
			ProcessPlatformKeyDown(args.Key);

		internal void ProcessPlatformKeyDown(VirtualKey key)
		{
			if (key == VirtualKey.Enter)
			{
				_enterKeyDownSeen = true;
			}
		}

		void OnPlatformKeyUp(object? sender, KeyRoutedEventArgs args) =>
			ProcessPlatformKeyUp(sender, args.Key);

		internal void ProcessPlatformKeyUp(object? sender, VirtualKey key)
		{
			if (key != VirtualKey.Enter)
			{
				return;
			}

			// Some Windows IMEs raise KeyDown(Process) followed by KeyUp(Enter)
			// when Enter is used to confirm an IME candidate. Since this is not a
			// user submission, suppress Completed unless an actual Enter KeyDown
			// preceded the KeyUp.
			if (!_enterKeyDownSeen)
			{
				return;
			}

			_enterKeyDownSeen = false;

			IElementHandler handler = this;
			if (sender is not TextBox platformView ||
				!ReferenceEquals(PlatformViewWithoutUpdateBarrier, platformView) || handler.VirtualView is not IEntry entry)
				return;

			if (entry.ReturnType == ReturnType.Next)
			{
				if (!ReferenceEquals(handler.PlatformView, platformView) || !ReferenceEquals(handler.VirtualView, entry))
					return;

				if (entry.ReturnType == ReturnType.Next)
					platformView.TryMoveFocus(FocusNavigationDirection.Next);
			}

			if (ReferenceEquals(PlatformViewWithoutUpdateBarrier, platformView) && ReferenceEquals(handler.VirtualView, entry))
				entry.Completed();
		}

		void OnPlatformSelectionChanged(object sender, RoutedEventArgs e)
		{
			if (_preservingNativeSelection || sender is not TextBox platformView ||
				!ReferenceEquals(PlatformViewWithoutUpdateBarrier, platformView) || VirtualView is not IEntry view)
				return;

			var cursorPosition = platformView.GetCursorPosition();
			var selectedTextLength = platformView.SelectionLength;
			if (DiscardPendingPropertyUpdateFromPlatform(nameof(IEntry.CursorPosition)) |
				DiscardPendingPropertyUpdateFromPlatform(nameof(IEntry.SelectionLength)))
			{
				// A later native selection supersedes the queued range, not unrelated mappings.
				_preservingNativeSelection = true;
				try
				{
					FlushPendingPropertyUpdatesBeforePlatformViewAccess();
					if (!IsAttached())
						return;

					var textLength = platformView.Text.Length;
					cursorPosition = System.Math.Min(cursorPosition, textLength);
					selectedTextLength = System.Math.Min(selectedTextLength, textLength - cursorPosition);
					if (platformView.SelectionStart != cursorPosition || platformView.SelectionLength != selectedTextLength)
						platformView.Select(cursorPosition, selectedTextLength);
				}
				finally
				{
					_preservingNativeSelection = false;
				}
			}
			else
			{
				FlushPendingPropertyUpdatesBeforePlatformViewAccess();
				if (!IsAttached())
					return;

				cursorPosition = platformView.GetCursorPosition();
				selectedTextLength = platformView.SelectionLength;
			}

			// An earlier mapper (such as Text) can reset native selection before the
			// queued selection mappers have applied the application's values.
			if (IsAttached() && view.CursorPosition != cursorPosition &&
				!HasPendingPropertyUpdateDuringMapping(nameof(IEntry.CursorPosition)))
				view.CursorPosition = cursorPosition;

			if (IsAttached() && view.SelectionLength != selectedTextLength && !ShouldPreserveTextInputSelectionLength(view))
				view.SelectionLength = selectedTextLength;

			bool IsAttached() =>
				ReferenceEquals(PlatformViewWithoutUpdateBarrier, platformView) && ReferenceEquals(VirtualView, view);
		}

		void OnPlatformViewSizeChanged(object sender, SizeChangedEventArgs e) =>
			InvalidateTextInputAttachedProperties(sender);
	}
}