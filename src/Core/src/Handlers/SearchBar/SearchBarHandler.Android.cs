using Android.Content;
using Android.Content.Res;
using Android.Views;
using Android.Widget;
using AndroidX.AppCompat.Widget;
using Microsoft.Maui.Platform;
using static AndroidX.AppCompat.Widget.SearchView;
using AView = Android.Views.View;
using SearchView = AndroidX.AppCompat.Widget.SearchView;

namespace Microsoft.Maui.Handlers
{
	public partial class SearchBarHandler : ViewHandler<ISearchBar, SearchView>
	{
		bool _suppressMaxLengthTextFeedback;

		FocusChangeListener FocusListener { get; } = new FocusChangeListener();

		static ColorStateList? DefaultPlaceholderTextColors { get; set; }

		MauiSearchView? _platformSearchView;

		public EditText? QueryEditor => _platformSearchView?._queryEditor;

		protected override SearchView CreatePlatformView()
		{
			_platformSearchView = new MauiSearchView(Context);
			return _platformSearchView;
		}

		QueryEditorTouchListener? _queryEditorTouchListener;
		QueryEditorKeyListener? _queryEditorKeyListener;

		protected override void ConnectHandler(SearchView platformView)
		{
			FocusListener.Handler = this;
			platformView.SetOnQueryTextFocusChangeListener(FocusListener);

			platformView.QueryTextChange += OnQueryTextChange;
			platformView.QueryTextSubmit += OnQueryTextSubmit;

			// QueryEditor is SearchView.SearchAutoComplete (not MauiAppCompatEditText), so there is
			// no SelectionChanged event available. Track cursor/selection via three hooks:
			//   1. OnQueryTextChange: fires on every keystroke (typing)
			//   2. QueryEditorTouchListener (ACTION_UP): tap-to-reposition / drag-to-select
			//   3. QueryEditorKeyListener (ACTION_UP): hardware keyboard navigation (Shift+Arrow, etc.)
			if (QueryEditor is EditText queryEditor)
			{
				_queryEditorTouchListener = new QueryEditorTouchListener(this);
				queryEditor.SetOnTouchListener(_queryEditorTouchListener);

				_queryEditorKeyListener = new QueryEditorKeyListener(this);
				queryEditor.SetOnKeyListener(_queryEditorKeyListener);
			}
		}

		protected override void DisconnectHandler(SearchView platformView)
		{
			FocusListener.Handler = null;
			platformView.SetOnQueryTextFocusChangeListener(null);

			platformView.QueryTextChange -= OnQueryTextChange;
			platformView.QueryTextSubmit -= OnQueryTextSubmit;

			if (QueryEditor is EditText queryEditor)
			{
				queryEditor.SetOnTouchListener(null);
				_queryEditorTouchListener?.Dispose();
				_queryEditorTouchListener = null;

				queryEditor.SetOnKeyListener(null);
				_queryEditorKeyListener?.Dispose();
				_queryEditorKeyListener = null;
			}
		}

		public static void MapBackground(ISearchBarHandler handler, ISearchBar searchBar)
		{
			handler.PlatformView?.UpdateBackground(searchBar);
		}

		// This is a Android-specific mapping
		public static void MapIsEnabled(ISearchBarHandler handler, ISearchBar searchBar)
		{
			handler.PlatformView?.UpdateIsEnabled(searchBar, handler.QueryEditor);
		}

		public static void MapText(ISearchBarHandler handler, ISearchBar searchBar)
		{
			if (TryApplyPendingTextInputMaxLength(handler, searchBar))
				handler.PlatformView?.UpdateText(searchBar);
		}

		public static void MapPlaceholder(ISearchBarHandler handler, ISearchBar searchBar)
		{
			handler.PlatformView?.UpdatePlaceholder(searchBar);
		}

		public static void MapPlaceholderColor(ISearchBarHandler handler, ISearchBar searchBar)
		{
			handler.PlatformView?.UpdatePlaceholderColor(searchBar, DefaultPlaceholderTextColors, handler.QueryEditor);
		}

		internal static void MapFlowDirection(ISearchBarHandler handler, ISearchBar searchBar)
		{
			if (searchBar.FlowDirection == FlowDirection.MatchParent && searchBar.Parent != null && searchBar.Parent is IView parentView)
			{
				// When FlowDirection is MatchParent, respect the parent's FlowDirection
				if (handler.PlatformView is AView platformView)
					Microsoft.Maui.Platform.ViewExtensions.UpdateFlowDirection(platformView, parentView);

				if (handler.QueryEditor is TextView textView)
					Microsoft.Maui.Platform.TextViewExtensions.UpdateFlowDirection(textView, parentView);
			}
			else
			{
				// Otherwise, use the SearchBar's own FlowDirection
				handler.PlatformView?.UpdateFlowDirection(searchBar);
				handler.QueryEditor?.UpdateFlowDirection(searchBar);
			}
		}

		public static void MapFont(ISearchBarHandler handler, ISearchBar searchBar)
		{
			var fontManager = handler.GetRequiredService<IFontManager>();
			handler.PlatformView?.UpdateFont(searchBar, fontManager, handler.QueryEditor);
		}

		public static void MapHorizontalTextAlignment(ISearchBarHandler handler, ISearchBar searchBar)
		{
			handler.QueryEditor?.UpdateHorizontalTextAlignment(searchBar);
		}

		public static void MapVerticalTextAlignment(ISearchBarHandler handler, ISearchBar searchBar)
		{
			handler.PlatformView?.UpdateVerticalTextAlignment(searchBar, handler.QueryEditor);
		}

		public static void MapCharacterSpacing(ISearchBarHandler handler, ISearchBar searchBar)
		{
			handler.QueryEditor?.UpdateCharacterSpacing(searchBar);
		}

		public static void MapTextColor(ISearchBarHandler handler, ISearchBar searchBar)
		{
			handler.QueryEditor?.UpdateTextColor(searchBar);
			handler.PlatformView?.UpdateTextColor(searchBar);
		}

		public static void MapIsTextPredictionEnabled(ISearchBarHandler handler, ISearchBar searchBar)
		{
			handler.PlatformView?.UpdateIsTextPredictionEnabled(searchBar, handler.QueryEditor);
		}

		public static void MapIsSpellCheckEnabled(ISearchBarHandler handler, ISearchBar searchBar)
		{
			handler.PlatformView?.UpdateIsSpellCheckEnabled(searchBar, handler.QueryEditor);
		}

		public static void MapMaxLength(ISearchBarHandler handler, ISearchBar searchBar)
		{
			if (handler is not SearchBarHandler searchBarHandler || !searchBarHandler.HasTextToMapAfterMaxLength)
			{
				handler.PlatformView?.UpdateMaxLength(searchBar, handler.QueryEditor);
				return;
			}

			var previous = searchBarHandler._suppressMaxLengthTextFeedback;
			searchBarHandler._suppressMaxLengthTextFeedback = true;
			try
			{
				handler.PlatformView?.UpdateMaxLength(searchBar, handler.QueryEditor);
			}
			finally
			{
				searchBarHandler._suppressMaxLengthTextFeedback = previous;
			}
		}

		public static void MapIsReadOnly(ISearchBarHandler handler, ISearchBar searchBar)
		{
			if (TryUpdateTextInputText(handler, searchBar))
			{
				handler.QueryEditor?.UpdateIsReadOnly(searchBar);
				handler.PlatformView?.UpdateCancelButtonState(searchBar);
			}
		}

		public static void MapCursorPosition(ISearchBarHandler handler, ISearchBar searchBar)
		{
			handler.QueryEditor?.UpdateCursorPosition(searchBar);
		}

		public static void MapSelectionLength(ISearchBarHandler handler, ISearchBar searchBar)
		{
			handler.QueryEditor?.UpdateSelectionLength(searchBar);
		}

		public static void MapCancelButtonColor(ISearchBarHandler handler, ISearchBar searchBar)
		{
			handler.PlatformView?.UpdateCancelButtonColor(searchBar);
		}

		internal static void MapSearchIconColor(ISearchBarHandler handler, ISearchBar searchBar)
		{
			handler.PlatformView?.UpdateSearchIconColor(searchBar);
		}

		public static void MapKeyboard(ISearchBarHandler handler, ISearchBar searchBar)
		{
			if (TryUpdateTextInputText(handler, searchBar))
				handler.PlatformView?.UpdateKeyboard(searchBar);
		}

		public static void MapFocus(ISearchBarHandler handler, ISearchBar searchBar, object? args)
		{
			if (args is FocusRequest request)
				handler.QueryEditor?.Focus(request);
		}

		public static void MapReturnType(ISearchBarHandler handler, ISearchBar searchBar)
		{
			handler.PlatformView?.UpdateReturnType(searchBar);
		}

		void OnQueryTextSubmit(object? sender, QueryTextSubmitEventArgs e)
		{
			VirtualView.SearchButtonPressed();
			e.Handled = true;
		}

		void OnQueryTextChange(object? sender, QueryTextChangeEventArgs e)
		{
			if (!_suppressMaxLengthTextFeedback)
				VirtualView.UpdateText(e.NewText);
			e.Handled = true;
			// Typing always repositions the cursor; schedule a deferred cursor/selection read.
			OnQueryEditorSelectionChanged();
		}

		internal void OnQueryEditorSelectionChanged()
		{
			IElementHandler handler = this;
			if (QueryEditor is not EditText queryEditor || handler.VirtualView is not ISearchBar searchBar ||
				PlatformViewWithoutUpdateBarrier is not SearchView platformView)
				return;

			queryEditor.Post(() =>
			{
				if (!IsAttached())
					return;

				var cursorPosition = queryEditor.GetCursorPosition();
				var selectedTextLength = queryEditor.GetSelectedTextLength();

				// Mapping selection on a focused editor also posts a native write, so flushing
				// here would not make the queued selection immediately available to read.
				if (searchBar.CursorPosition != cursorPosition &&
					!HasPendingPropertyUpdate(nameof(ISearchBar.CursorPosition)))
					searchBar.CursorPosition = cursorPosition;

				if (IsAttached() && searchBar.SelectionLength != selectedTextLength &&
					!HasPendingPropertyUpdate(nameof(ISearchBar.SelectionLength)))
					searchBar.SelectionLength = selectedTextLength;
			});

			bool IsAttached() => ReferenceEquals(handler.VirtualView, searchBar) &&
				ReferenceEquals(PlatformViewWithoutUpdateBarrier, platformView) && ReferenceEquals(QueryEditor, queryEditor);
		}

		class QueryEditorTouchListener : Java.Lang.Object, AView.IOnTouchListener
		{
			readonly SearchBarHandler _handler;

			public QueryEditorTouchListener(SearchBarHandler handler)
			{
				_handler = handler;
			}

			public bool OnTouch(AView? v, MotionEvent? e)
			{
				// After ACTION_UP the gesture is complete and the cursor/selection is finalized.
				if (e?.Action == MotionEventActions.Up)
					_handler.OnQueryEditorSelectionChanged();
				return false;
			}
		}

		class QueryEditorKeyListener : Java.Lang.Object, AView.IOnKeyListener
		{
			readonly SearchBarHandler _handler;

			public QueryEditorKeyListener(SearchBarHandler handler)
			{
				_handler = handler;
			}

			public bool OnKey(AView? v, Keycode keyCode, KeyEvent? e)
			{
				// Fire for navigation keys (arrow, Home, End, PageUp/Down) that can reposition
				// the cursor, and for Ctrl+A (select-all) which changes the selection range.
				// Text-modifying keys are already handled by OnQueryTextChange; modifier-only
				// keys (Shift, Ctrl, …) alone cannot move the cursor.
				if (e?.Action == KeyEventActions.Up &&
					(IsNavigationKey(keyCode) || IsSelectAllShortcut(keyCode, e)))
				{
					_handler.OnQueryEditorSelectionChanged();
				}

				return false;
			}

			// Returns true for keys that can reposition the cursor or change the
			// selection range without altering the text content.
			static bool IsNavigationKey(Keycode keyCode) =>
				keyCode == Keycode.DpadLeft ||
				keyCode == Keycode.DpadRight ||
				keyCode == Keycode.DpadUp ||
				keyCode == Keycode.DpadDown ||
				keyCode == Keycode.MoveHome ||
				keyCode == Keycode.MoveEnd ||
				keyCode == Keycode.PageUp ||
				keyCode == Keycode.PageDown;

			// Returns true for Ctrl+A which selects all text without modifying it.
			static bool IsSelectAllShortcut(Keycode keyCode, KeyEvent e) =>
				keyCode == Keycode.A && e.IsCtrlPressed;
		}

		class FocusChangeListener : Java.Lang.Object, SearchView.IOnFocusChangeListener
		{
			public SearchBarHandler? Handler { get; set; }

			public void OnFocusChange(View? v, bool hasFocus)
			{
				if (Handler == null)
					return;

				var virtualView = Handler.VirtualView;

				if (virtualView != null)
				{
					virtualView.IsFocused = hasFocus;
					v?.HideSoftInputIfReadOnly(virtualView, hasFocus);
				}
			}
		}
	}
}
