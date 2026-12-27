using System;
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
		FocusChangeListener FocusListener { get; } = new FocusChangeListener();

		static ColorStateList? DefaultPlaceholderTextColors { get; set; }

		MauiSearchView? _platformSearchView;
		bool _updatingQuery;
		Action? _updateQueryEditorSelection;

		public EditText? QueryEditor => _platformSearchView?._queryEditor;

		/// <inheritdoc/>
		public override void SetVirtualView(IView view)
		{
			var handler = (IElementHandler)this;
			var retainedPlatformView = handler.PlatformView;
			var replacing = !ReferenceEquals(handler.VirtualView, view);
			base.SetVirtualView(view);

			if (replacing && ReferenceEquals(handler.VirtualView, view) &&
				handler.PlatformView is SearchView searchView &&
				(retainedPlatformView is null || ReferenceEquals(retainedPlatformView, searchView)))
			{
				var isFocused = searchView is MauiSearchView mauiSearchView
					? mauiSearchView.IsNativeQueryEditorFocused
					: searchView.FindViewById<EditText>(Resource.Id.search_src_text) is { HasFocus: true };
				handler.SynchronizeRetainedFocus(view, searchView, isFocused);
			}
		}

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
			FocusListener.CancelPendingVisibilityUpdate();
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

			platformView.RestoreCancelButtonVisibility();

			base.DisconnectHandler(platformView);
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
			=> UpdateTextAndClearButtonVisibility(handler, searchBar, searchBar.Text);

		internal static void UpdateTextAndClearButtonVisibility(ISearchBarHandler handler, ISearchBar searchBar, string? query)
		{
			if (handler is not SearchBarHandler searchBarHandler)
			{
				handler.PlatformView?.UpdateQueryText(query);
				handler.UpdateValue(nameof(ISearchBarClearButtonVisibility.ClearButtonVisibility));
				return;
			}

			IElementHandler elementHandler = handler;
			if (!ReferenceEquals(elementHandler.VirtualView, searchBar) ||
				elementHandler.PlatformView is not SearchView platformView)
				return;

			bool updatingQuery = searchBarHandler._updatingQuery;
			searchBarHandler._updatingQuery = true;
			try
			{
				platformView.UpdateQueryText(query);
			}
			finally
			{
				searchBarHandler._updatingQuery = updatingQuery;
			}

			if (!updatingQuery && ReferenceEquals(elementHandler.VirtualView, searchBar) &&
				ReferenceEquals(elementHandler.PlatformView, platformView))
				handler.UpdateValue(nameof(ISearchBarClearButtonVisibility.ClearButtonVisibility));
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
			if (handler is not SearchBarHandler searchBarHandler)
			{
				handler.PlatformView?.UpdateMaxLength(searchBar, handler.QueryEditor);
				return;
			}

			IElementHandler elementHandler = handler;
			if (!ReferenceEquals(elementHandler.VirtualView, searchBar) ||
				elementHandler.PlatformView is not SearchView platformView)
				return;

			var query = platformView.Query;
			bool updatingQuery = searchBarHandler._updatingQuery;
			searchBarHandler._updatingQuery = true;
			try
			{
				platformView.UpdateMaxLength(searchBar, handler.QueryEditor);
			}
			finally
			{
				searchBarHandler._updatingQuery = updatingQuery;
			}

			if (!updatingQuery && ReferenceEquals(elementHandler.VirtualView, searchBar) &&
				ReferenceEquals(elementHandler.PlatformView, platformView) && platformView.Query != query)
				handler.UpdateValue(nameof(ISearchBarClearButtonVisibility.ClearButtonVisibility));
		}

		public static void MapIsReadOnly(ISearchBarHandler handler, ISearchBar searchBar)
		{
			IElementHandler elementHandler = handler;
			var platformView = elementHandler.PlatformView as SearchView;
			handler.UpdateValue(nameof(ISearchBar.Text));

			if (platformView is null || !ReferenceEquals(elementHandler.PlatformView, platformView) ||
				!ReferenceEquals(elementHandler.VirtualView, searchBar))
				return;

			handler.QueryEditor?.UpdateIsReadOnly(searchBar);
			if (ReferenceEquals(elementHandler.PlatformView, platformView) && ReferenceEquals(elementHandler.VirtualView, searchBar))
				platformView.UpdateCancelButtonState(searchBar);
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

		/// <summary>Maps the search bar's cancel and clear button visibility.</summary>
		/// <param name="handler">The search bar handler.</param>
		/// <param name="searchBar">The search bar.</param>
		public static void MapClearButtonVisibility(ISearchBarHandler handler, ISearchBar searchBar)
		{
			var elementHandler = (IElementHandler)handler;
			if (ReferenceEquals(elementHandler.VirtualView, searchBar) && elementHandler.PlatformView is SearchView platformView)
				platformView.UpdateCancelButtonVisibility(searchBar);
		}

		internal static void MapSearchIconColor(ISearchBarHandler handler, ISearchBar searchBar)
		{
			handler.PlatformView?.UpdateSearchIconColor(searchBar);
		}

		public static void MapKeyboard(ISearchBarHandler handler, ISearchBar searchBar)
		{
			IElementHandler elementHandler = handler;
			var platformView = elementHandler.PlatformView as SearchView;
			handler.UpdateValue(nameof(ISearchBar.Text));

			if (platformView is not null && ReferenceEquals(elementHandler.PlatformView, platformView) &&
				ReferenceEquals(elementHandler.VirtualView, searchBar))
				platformView.UpdateKeyboard(searchBar);
		}

		public static void MapFocus(ISearchBarHandler handler, ISearchBar searchBar, object? args)
		{
			if (args is FocusRequest request)
			{
				ViewHandler.RememberForFocusTracking(handler);
				handler.QueryEditor?.Focus(request);
			}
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
			IViewHandler handler = this;
			if (handler.VirtualView is ISearchBar searchBar && handler.PlatformView is SearchView platformView)
			{
				searchBar.UpdateText(e.NewText);
				// SetQuery finishes updating the native selection after this callback returns.
				if (!_updatingQuery && ReferenceEquals(handler.VirtualView, searchBar) &&
					ReferenceEquals(handler.PlatformView, platformView))
					UpdateValue(nameof(ISearchBarClearButtonVisibility.ClearButtonVisibility));
			}
			e.Handled = true;
			// Typing always repositions the cursor; schedule a deferred cursor/selection read.
			OnQueryEditorSelectionChanged();
		}

		internal void OnQueryEditorSelectionChanged()
		{
			if (((IViewHandler)this).VirtualView is not ISearchBar ||
				((IViewHandler)this).PlatformView is not SearchView)
				return;

			QueryEditor?.Post(_updateQueryEditorSelection ??= UpdateQueryEditorSelection);
		}

		void UpdateQueryEditorSelection()
		{
			if (((IViewHandler)this).VirtualView is ISearchBar searchBar &&
				((IViewHandler)this).PlatformView is SearchView &&
				QueryEditor is EditText queryEditor)
			{
				var cursorPosition = queryEditor.GetCursorPosition();
				var selectedTextLength = queryEditor.GetSelectedTextLength();

				if (searchBar.CursorPosition != cursorPosition)
				{
					searchBar.CursorPosition = cursorPosition;
				}

				if (searchBar.SelectionLength != selectedTextLength)
				{
					searchBar.SelectionLength = selectedTextLength;
				}
			}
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

		class FocusChangeListener : Java.Lang.Object, SearchView.IOnFocusChangeListener, Java.Lang.IRunnable
		{
			SearchView? _pendingVisibilityView;

			public SearchBarHandler? Handler { get; set; }

			public void CancelPendingVisibilityUpdate()
			{
				_pendingVisibilityView?.RemoveCallbacks(this);
				_pendingVisibilityView = null;
			}

			public void OnFocusChange(View? v, bool hasFocus)
			{
				if (Handler is not SearchBarHandler handler ||
					((IViewHandler)handler).VirtualView is not ISearchBar virtualView ||
					((IViewHandler)handler).PlatformView is not SearchView platformView)
					return;

				virtualView.IsFocused = hasFocus;
				if (ReferenceEquals(((IViewHandler)handler).VirtualView, virtualView) &&
					ReferenceEquals(((IViewHandler)handler).PlatformView, platformView))
					v?.HideSoftInputIfReadOnly(virtualView, hasFocus);

				// SearchAutoComplete updates the close button after the external focus listener.
				if (Handler == handler &&
					ReferenceEquals(((IViewHandler)handler).PlatformView, platformView) &&
					_pendingVisibilityView is null)
				{
					_pendingVisibilityView = platformView;
					if (!platformView.Post(this))
						_pendingVisibilityView = null;
				}
			}

			public void Run()
			{
				var platformView = _pendingVisibilityView;
				_pendingVisibilityView = null;
				if (platformView is not null && Handler is { } handler &&
					ReferenceEquals(((IViewHandler)handler).PlatformView, platformView))
					handler.UpdateValue(nameof(ISearchBarClearButtonVisibility.ClearButtonVisibility));
			}
		}
	}
}
