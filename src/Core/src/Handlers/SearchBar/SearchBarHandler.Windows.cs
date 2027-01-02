#nullable enable
using System;
using System.Runtime.CompilerServices;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Data;

namespace Microsoft.Maui.Handlers
{
	public partial class SearchBarHandler : ViewHandler<ISearchBar, AutoSuggestBox>
	{
		public AutoSuggestBox? QueryEditor => null;

		TextBox? _queryTextBox;
		long _queryTemplateCallback;
		long _searchTemplateCallback;
		long _textPropertyCallback;
		EventHandler<object>? _searchTemplateLayout;
		EventHandler<object>? _queryTemplateLayout;
		bool? _nativeQueryHasText;
		int _nativeQueryVersion;
		int _attachmentVersion;

		static readonly ConditionalWeakTable<AutoSuggestBox, DeleteButtonState> s_deleteButtonStates = new();

		sealed class DeleteButtonState(object localValue, Binding? binding)
		{
			public object LocalValue { get; } = binding is null ? localValue : DependencyProperty.UnsetValue;
			public Binding? PendingBinding { get; set; } = binding;
			public bool? AppliedValue { get; set; }
			public bool AppliedBinding { get; set; }

			public bool OwnsValue(AutoSuggestBox view, DependencyProperty property)
			{
				var expression = view.GetBindingExpression(property);
				if (AppliedBinding)
					return MauiTextBox.GetSuppressedBinding(expression?.ParentBinding) is not null;
				if (expression is not null)
					return false;

				var local = view.ReadLocalValue(property);
				return AppliedValue is bool value ? local is bool enabled && enabled == value
					: local == DependencyProperty.UnsetValue;
			}
		}

		protected override AutoSuggestBox CreatePlatformView() => new AutoSuggestBox
		{
			AutoMaximizeSuggestionArea = false,
			QueryIcon = new SymbolIcon(Symbol.Find),
		};

		protected override void ConnectHandler(AutoSuggestBox platformView)
		{
			platformView.Loaded += OnLoaded;
			_searchTemplateCallback = platformView.RegisterPropertyChangedCallback(Control.TemplateProperty, OnSearchTemplateChanged);
			_textPropertyCallback = platformView.RegisterPropertyChangedCallback(AutoSuggestBox.TextProperty, OnTextPropertyChanged);
			platformView.QuerySubmitted += OnQuerySubmitted;
			platformView.TextChanged += OnTextChanged;
			//In ViewHandler.Windows, FocusManager.GotFocus and LostFocus are handled for other controls. 
			// However, for AutoSuggestBox, when handling the GotFocus or LostFocus methods, tapping the AutoSuggestBox causes e.NewFocusedElement and e.OldFocusedElement to be a TextBox (which receives the focus). 
			// As a result, when comparing the PlatformView with the appropriate handler in FocusManagerMapping, the condition is not satisfied, causing the focus and unfocus methods to not work correctly. 
			// To address this, I have specifically handled the focus and unfocus events for AutoSuggestBox here. 
			platformView.GotFocus += OnGotFocus;
			platformView.LostFocus += OnLostFocus;

			if (platformView.IsLoaded)
				SetQueryTextBox(platformView.GetFirstDescendant<TextBox>());
		}

		protected override void DisconnectHandler(AutoSuggestBox platformView)
		{
			platformView.Loaded -= OnLoaded;
			platformView.UnregisterPropertyChangedCallback(Control.TemplateProperty, _searchTemplateCallback);
			platformView.UnregisterPropertyChangedCallback(AutoSuggestBox.TextProperty, _textPropertyCallback);
			_attachmentVersion++;
			InvalidateNativeQuery();
			CancelSearchTemplateLayout(platformView);
			platformView.QuerySubmitted -= OnQuerySubmitted;
			platformView.TextChanged -= OnTextChanged;
			platformView.GotFocus -= OnGotFocus;
			platformView.LostFocus -= OnLostFocus;
			SetQueryTextBox(null);
		}

		private protected override void OnDisconnected(object platformView)
		{
			base.OnDisconnected(platformView);
			RestoreDeleteButtonEnabled((AutoSuggestBox)platformView);
		}

		/// <inheritdoc/>
		public override void SetVirtualView(IView view)
		{
			var handler = (IElementHandler)this;
			var retainedPlatformView = handler.PlatformView as AutoSuggestBox;
			var replacing = !ReferenceEquals(handler.VirtualView, view);
			if (replacing)
			{
				_attachmentVersion++;
				InvalidateNativeQuery();
			}
			base.SetVirtualView(view);

			if (replacing && ReferenceEquals(handler.VirtualView, view) &&
				handler.PlatformView is AutoSuggestBox platformView &&
				(retainedPlatformView is null || ReferenceEquals(retainedPlatformView, platformView)))
			{
				handler.SynchronizeRetainedFocus(view, platformView,
					HasNativeFocus(platformView, retainedPlatformView is not null || platformView.IsLoaded));
			}
		}

		static bool HasNativeFocus(AutoSuggestBox platformView, bool checkEditor) =>
			platformView.FocusState != FocusState.Unfocused ||
			(checkEditor && platformView.GetFirstDescendant<TextBox>() is { FocusState: not FocusState.Unfocused });

		public static void MapBackground(ISearchBarHandler handler, ISearchBar searchBar)
		{
			handler.PlatformView?.UpdateBackground(searchBar);
		}

		public static void MapIsEnabled(ISearchBarHandler handler, ISearchBar searchBar)
		{
			handler.PlatformView?.UpdateIsEnabled(searchBar);
		}

		public static void MapText(ISearchBarHandler handler, ISearchBar searchBar)
		{
			handler.PlatformView?.UpdateText(searchBar);
			handler.UpdateValue(nameof(ISearchBarClearButtonVisibility.ClearButtonVisibility));
		}

		public static void MapPlaceholder(ISearchBarHandler handler, ISearchBar searchBar)
		{
			handler.PlatformView?.UpdatePlaceholder(searchBar);
		}

		public static void MapVerticalTextAlignment(ISearchBarHandler handler, ISearchBar searchBar)
		{
			handler.PlatformView?.UpdateVerticalTextAlignment(searchBar);
		}

		public static void MapPlaceholderColor(ISearchBarHandler handler, ISearchBar searchBar)
		{
			handler.PlatformView?.UpdatePlaceholderColor(searchBar);
		}

		public static void MapHorizontalTextAlignment(ISearchBarHandler handler, ISearchBar searchBar)
		{
			handler.PlatformView?.UpdateHorizontalTextAlignment(searchBar);
		}

		public static void MapFont(ISearchBarHandler handler, ISearchBar searchBar)
		{
			var fontManager = handler.GetRequiredService<IFontManager>();

			handler.PlatformView?.UpdateFont(searchBar, fontManager);
		}

		public static void MapCharacterSpacing(ISearchBarHandler handler, ISearchBar searchBar)
		{
			handler.PlatformView?.UpdateCharacterSpacing(searchBar);
		}

		public static void MapTextColor(ISearchBarHandler handler, ISearchBar searchBar)
		{
			handler?.PlatformView?.UpdateTextColor(searchBar);
		}

		public static void MapIsTextPredictionEnabled(ISearchBarHandler handler, ISearchBar searchBar)
		{
			handler.PlatformView?.UpdateIsTextPredictionEnabled(searchBar);
		}

		public static void MapIsSpellCheckEnabled(ISearchBarHandler handler, ISearchBar searchBar)
		{
			handler.PlatformView?.UpdateIsSpellCheckEnabled(searchBar);
		}

		public static void MapMaxLength(ISearchBarHandler handler, ISearchBar searchBar)
		{
			handler.PlatformView?.UpdateMaxLength(searchBar);
		}

		public static void MapIsReadOnly(ISearchBarHandler handler, ISearchBar searchBar)
		{
			handler.PlatformView?.UpdateIsReadOnly(searchBar);
		}

		public static void MapCursorPosition(ISearchBarHandler handler, ISearchBar searchBar)
		{
			if (handler is SearchBarHandler searchBarHandler && searchBarHandler._queryTextBox is TextBox textBox)
			{
				textBox.UpdateCursorPosition(searchBar);
			}
		}

		public static void MapSelectionLength(ISearchBarHandler handler, ISearchBar searchBar)
		{
			if (handler is SearchBarHandler searchBarHandler && searchBarHandler._queryTextBox is TextBox textBox)
			{
				textBox.UpdateSelectionLength(searchBar);
			}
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
			if (!ReferenceEquals(elementHandler.VirtualView, searchBar) ||
				elementHandler.PlatformView is not AutoSuggestBox { IsLoaded: true } platformView)
				return;

			var visibility = searchBar.GetClearButtonVisibilityOverride();
			if (visibility is null)
			{
				RestoreDeleteButtonEnabled(platformView);
				return;
			}

			var property = MauiTextBox.IsDeleteButtonEnabledProperty;
			if (!s_deleteButtonStates.TryGetValue(platformView, out var state) || !state.OwnsValue(platformView, property))
			{
				// An equal effective value can still come from a binding or style.
				s_deleteButtonStates.Remove(platformView);
				var binding = platformView.GetBindingExpression(property)?.ParentBinding;
				state = new(platformView.ReadLocalValue(property), binding);
				s_deleteButtonStates.Add(platformView, state);
				if (binding is not null)
				{
					platformView.ClearValue(property);

					// Clearing the binding can reenter the mapper or change the attachment.
					if (!ReferenceEquals(elementHandler.VirtualView, searchBar) ||
						!ReferenceEquals(elementHandler.PlatformView, platformView) ||
						!platformView.IsLoaded ||
						!s_deleteButtonStates.TryGetValue(platformView, out var currentState) ||
						!ReferenceEquals(currentState, state))
						return;

					visibility = searchBar.GetClearButtonVisibilityOverride();
					if (visibility is null)
					{
						RestoreDeleteButtonEnabled(platformView);
						return;
					}

					// A nested remap may already own the value; only an external write replaces the snapshot.
					if (!state.OwnsValue(platformView, property))
					{
						s_deleteButtonStates.Remove(platformView);
						var localValue = platformView.ReadLocalValue(property);
						var replacementBinding = platformView.GetBindingExpression(property)?.ParentBinding;
						state = new(localValue, replacementBinding);
						s_deleteButtonStates.Add(platformView, state);
					}
				}
			}

			// Bulk mapping runs before the incoming view has synchronized its focus with WinUI.
			var showCancelButton = visibility is ClearButtonVisibility.WhileEditing &&
				(PropertyMapperPassScope.Current is { Cancelled: false } pass && ReferenceEquals(pass.Handler, elementHandler)
					? HasNativeFocus(platformView, checkEditor: true)
					: searchBar.IsFocused) &&
				(handler is SearchBarHandler searchBarHandler
					? searchBarHandler.HasNativeQueryText(platformView)
					: !string.IsNullOrEmpty(platformView.Text));
			var valueUnchanged = showCancelButton == MauiTextBox.GetIsDeleteButtonEnabled(platformView);
			var updatePending = valueUnchanged && MauiTextBox.HasPendingSearchDeleteButtonUpdate(platformView);
			if (state.AppliedValue == showCancelButton && valueUnchanged)
			{
				if (updatePending || (showCancelButton && MauiTextBox.HasSuppressedSearchDeleteButton(platformView)))
					MauiTextBox.OnIsDeleteButtonEnabledPropertyChanged(platformView);
				return;
			}

			var originalBinding = MauiTextBox.GetSuppressedBinding(platformView.GetBindingExpression(property)?.ParentBinding) ?? state.PendingBinding;
			state.PendingBinding = null;
			state.AppliedValue = showCancelButton;
			state.AppliedBinding = originalBinding is not null;
			if (originalBinding is not null)
				MauiTextBox.SetSuppressedBinding(platformView, property, showCancelButton, originalBinding);
			else
				MauiTextBox.SetIsDeleteButtonEnabled(platformView, showCancelButton);
			if (valueUnchanged && (!showCancelButton || updatePending))
			{
				// An existing false value may predate the loaded template parts.
				MauiTextBox.OnIsDeleteButtonEnabledPropertyChanged(platformView);
			}
		}

		static void RestoreDeleteButtonEnabled(AutoSuggestBox platformView)
		{
			if (!s_deleteButtonStates.TryGetValue(platformView, out var state))
				return;

			s_deleteButtonStates.Remove(platformView);
			var property = MauiTextBox.IsDeleteButtonEnabledProperty;
			if (!state.OwnsValue(platformView, property))
				return;

			var binding = MauiTextBox.GetSuppressedBinding(platformView.GetBindingExpression(property)?.ParentBinding) ?? state.PendingBinding;
			if (binding is not null)
				platformView.SetBinding(property, binding);
			else if (state.LocalValue is bool enabled)
				MauiTextBox.SetIsDeleteButtonEnabled(platformView, enabled);
			else
				platformView.ClearValue(property);

			// WinUI can restore an equal attached value without notifying the retained template.
			if (!s_deleteButtonStates.TryGetValue(platformView, out _) &&
				MauiTextBox.GetIsDeleteButtonEnabled(platformView) &&
				MauiTextBox.HasSuppressedSearchDeleteButton(platformView))
				MauiTextBox.OnIsDeleteButtonEnabledPropertyChanged(platformView);
		}

		internal static void MapSearchIconColor(ISearchBarHandler handler, ISearchBar searchBar)
		{
			handler.PlatformView?.UpdateSearchIconColor(searchBar);
		}

		public static void MapKeyboard(ISearchBarHandler handler, ISearchBar searchBar)
		{
			handler.PlatformView?.UpdateKeyboard(searchBar);
		}

		public static void MapReturnType(ISearchBarHandler handler, ISearchBar searchBar)
		{
			handler.PlatformView?.UpdateReturnType(searchBar);
		}

		void OnLoaded(object sender, UI.Xaml.RoutedEventArgs e)
		{
			if (VirtualView != null)
			{
				PlatformView?.UpdateTextColor(VirtualView);
				PlatformView?.UpdatePlaceholderColor(VirtualView);
				PlatformView?.UpdateHorizontalTextAlignment(VirtualView);
				PlatformView?.UpdateMaxLength(VirtualView);
				PlatformView?.UpdateIsReadOnly(VirtualView);
				PlatformView?.UpdateIsTextPredictionEnabled(VirtualView);
				PlatformView?.UpdateIsSpellCheckEnabled(VirtualView);
				PlatformView?.UpdateCancelButtonColor(VirtualView);
				PlatformView?.UpdateSearchIconColor(VirtualView);
				PlatformView?.UpdateKeyboard(VirtualView);
				PlatformView?.UpdateReturnType(VirtualView);
			}

			RefreshQueryTextBox();
		}

		void RefreshQueryTextBox()
		{
			SetQueryTextBox(PlatformView?.GetFirstDescendant<TextBox>());
			RefreshClearButtonVisibility();
		}

		void RefreshClearButtonVisibility()
		{
			if (((IViewHandler)this).VirtualView is ISearchBar searchBar &&
				searchBar.GetClearButtonVisibilityOverride() is not null &&
				((IElementHandler)this).PlatformView is AutoSuggestBox { IsLoaded: true } platformView &&
				!MauiTextBox.GetIsDeleteButtonEnabled(platformView))
			{
				// New template parts have not received an already-false attached value.
				MauiTextBox.OnIsDeleteButtonEnabledPropertyChanged(platformView);
			}

			UpdateValue(nameof(ISearchBarClearButtonVisibility.ClearButtonVisibility));
		}

		void OnSearchTemplateChanged(DependencyObject sender, DependencyProperty property)
		{
			if (sender is AutoSuggestBox platformView && ReferenceEquals(platformView, ((IElementHandler)this).PlatformView))
			{
				// TemplateProperty changes before the replacement visual tree is ready.
				CancelSearchTemplateLayout(platformView);
				_searchTemplateLayout = OnSearchTemplateLayout;
				platformView.LayoutUpdated += _searchTemplateLayout;

				void OnSearchTemplateLayout(object? sender, object args)
				{
					if (_searchTemplateLayout != OnSearchTemplateLayout ||
						!ReferenceEquals(platformView, ((IElementHandler)this).PlatformView) ||
						!platformView.IsLoaded)
						return;

					CancelSearchTemplateLayout(platformView);
					RefreshQueryTextBox();
				}
			}
		}

		void CancelSearchTemplateLayout(AutoSuggestBox platformView)
		{
			if (_searchTemplateLayout is { } callback)
			{
				_searchTemplateLayout = null;
				platformView.LayoutUpdated -= callback;
			}
		}

		void SetQueryTextBox(TextBox? queryTextBox)
		{
			if (ReferenceEquals(_queryTextBox, queryTextBox))
				return;

			if (_queryTextBox is { } previous)
			{
				previous.SelectionChanged -= OnPlatformSelectionChanged;
				CancelQueryTemplateLayout(previous);
				previous.UnregisterPropertyChangedCallback(Control.TemplateProperty, _queryTemplateCallback);
			}

			_queryTextBox = queryTextBox;
			if (queryTextBox is not null)
			{
				queryTextBox.SelectionChanged += OnPlatformSelectionChanged;
				_queryTemplateCallback = queryTextBox.RegisterPropertyChangedCallback(Control.TemplateProperty, OnQueryTemplateChanged);
			}
		}

		void OnQueryTemplateChanged(DependencyObject sender, DependencyProperty property)
		{
			if (sender is TextBox editor && ReferenceEquals(editor, _queryTextBox))
			{
				// TemplateProperty changes before the replacement visual tree is ready.
				CancelQueryTemplateLayout(editor);
				_queryTemplateLayout = OnQueryTemplateLayout;
				editor.LayoutUpdated += _queryTemplateLayout;

				void OnQueryTemplateLayout(object? sender, object args)
				{
					if (_queryTemplateLayout != OnQueryTemplateLayout ||
						!ReferenceEquals(editor, _queryTextBox) || !editor.IsLoaded)
						return;

					CancelQueryTemplateLayout(editor);
					RefreshClearButtonVisibility();
				}
			}
		}

		void CancelQueryTemplateLayout(TextBox editor)
		{
			if (_queryTemplateLayout is { } callback)
			{
				_queryTemplateLayout = null;
				editor.LayoutUpdated -= callback;
			}
		}

		void OnQuerySubmitted(AutoSuggestBox? sender, AutoSuggestBoxQuerySubmittedEventArgs e) =>
			SubmitQuery(sender, e.QueryText);

		internal void SubmitQuery(AutoSuggestBox? sender, string queryText)
		{
			var handler = (IElementHandler)this;
			if (sender is null || !ReferenceEquals(sender, handler.PlatformView) ||
				handler.VirtualView is not ISearchBar searchBar)
				return;

			// Modifies the text of the control if it does not match the query.
			// This is possible because OnTextChanged is fired with a delay
			var attachmentVersion = _attachmentVersion;
			if (queryText != searchBar.Text)
				searchBar.Text = queryText;

			if (attachmentVersion == _attachmentVersion &&
				ReferenceEquals(sender, handler.PlatformView) && ReferenceEquals(searchBar, handler.VirtualView))
				searchBar.SearchButtonPressed();
		}

		void OnTextChanged(AutoSuggestBox? sender, AutoSuggestBoxTextChangedEventArgs e)
		{
			var handler = (IElementHandler)this;
			if (sender is null || !ReferenceEquals(sender, handler.PlatformView))
				return;

			var searchBar = e.Reason != AutoSuggestionBoxTextChangeReason.ProgrammaticChange ? handler.VirtualView as ISearchBar : null;
			var text = searchBar is not null ? ReadNativeQuery(sender) : string.Empty;
			var version = _nativeQueryVersion;
			var attachmentVersion = _attachmentVersion;
			UpdateValue(nameof(ISearchBarClearButtonVisibility.ClearButtonVisibility));

			if (searchBar is not null && attachmentVersion == _attachmentVersion &&
				ReferenceEquals(sender, handler.PlatformView) && ReferenceEquals(searchBar, handler.VirtualView))
			{
				// A custom visibility mapper may have changed the text synchronously.
				searchBar.Text = version == _nativeQueryVersion ? text : ReadNativeQuery(sender);
			}
		}

		void OnTextPropertyChanged(DependencyObject sender, DependencyProperty property) =>
			InvalidateNativeQuery();

		void InvalidateNativeQuery()
		{
			_nativeQueryHasText = null;
			_nativeQueryVersion++;
		}

		bool HasNativeQueryText(AutoSuggestBox platformView) =>
			_nativeQueryHasText ?? !string.IsNullOrEmpty(ReadNativeQuery(platformView));

		string ReadNativeQuery(AutoSuggestBox platformView)
		{
			var text = platformView.Text;
			_nativeQueryHasText = !string.IsNullOrEmpty(text);
			return text;
		}

		void OnGotFocus(object sender, UI.Xaml.RoutedEventArgs e)
		{
			UpdateIsFocused(true);
			UpdateValue(nameof(ISearchBarClearButtonVisibility.ClearButtonVisibility));
		}

		void OnLostFocus(object sender, UI.Xaml.RoutedEventArgs e)
		{
			UpdateIsFocused(false);
			UpdateValue(nameof(ISearchBarClearButtonVisibility.ClearButtonVisibility));
		}

		void OnPlatformSelectionChanged(object sender, UI.Xaml.RoutedEventArgs e)
		{
			if (VirtualView is null || _queryTextBox is null)
			{
				return;
			}

			var cursorPosition = _queryTextBox.GetCursorPosition();
			var selectedTextLength = _queryTextBox.SelectionLength;

			if (VirtualView.CursorPosition != cursorPosition)
			{
				VirtualView.CursorPosition = cursorPosition;
			}

			if (VirtualView.SelectionLength != selectedTextLength)
			{
				VirtualView.SelectionLength = selectedTextLength;
			}
		}
	}
}
