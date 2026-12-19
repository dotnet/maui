using System;
using Foundation;
using Microsoft.Maui.Graphics;
using UIKit;
using static Microsoft.Maui.Primitives.Dimension;

namespace Microsoft.Maui.Handlers
{
	public partial class SearchBarHandler : ViewHandler<ISearchBar, MauiSearchBar>
	{
		UITextField? _editor;
		readonly MauiSearchBarProxy _proxy = new();

		public UITextField? QueryEditor => _editor;

		/// <inheritdoc/>
		public override void SetVirtualView(IView view)
		{
			var handler = (IElementHandler)this;
			var retainedPlatformView = handler.PlatformView as MauiSearchBar;
			var replacing = !ReferenceEquals(handler.VirtualView, view);
			if (replacing && retainedPlatformView is not null)
			{
				retainedPlatformView.AttachmentVersion++;
				_proxy.SubscribeToAttachmentEvents(retainedPlatformView, _editor);
			}

			base.SetVirtualView(view);

			// Focus callbacks can disconnect the handler. Wait until bulk mapping has completed.
			if (replacing && ReferenceEquals(handler.VirtualView, view) &&
				handler.PlatformView is MauiSearchBar platformView &&
				(retainedPlatformView is null || ReferenceEquals(platformView, retainedPlatformView)) &&
				QueryEditor is UITextField editor)
			{
				var isFocused = editor.IsFirstResponder;
				handler.SynchronizeRetainedFocus(view, platformView, isFocused);
			}
		}

		protected override MauiSearchBar CreatePlatformView() => new() { BarStyle = UIBarStyle.Default };

		protected override void ConnectHandler(MauiSearchBar platformView)
		{
			_editor = platformView.GetSearchTextField();
			_proxy.Connect(this, platformView);

			base.ConnectHandler(platformView);

			// Prevent UIKit double safe-area inset (#34551)
			platformView.InsetsLayoutMarginsFromSafeArea = false;
		}

		protected override void DisconnectHandler(MauiSearchBar platformView)
		{
			platformView.AttachmentVersion++;
			_proxy.Disconnect(platformView);
			platformView.UpdateClearButtonMode(null);
			platformView.RestoreCancelButtonVisibility();
			platformView.RestoreClearButtonVisibility();
			_editor = null;

			base.DisconnectHandler(platformView);
		}

		public override Size GetDesiredSize(double widthConstraint, double heightConstraint)
		{
			if (double.IsInfinity(widthConstraint) || double.IsInfinity(heightConstraint))
			{
				PlatformView.SizeToFit();

				double intrinsicHeight = PlatformView.IntrinsicContentSize.Height;
				double constrainedWidth = ViewHandlerExtensions.ResolveConstraints(PlatformView.Frame.Width, VirtualView.Width, VirtualView.MinimumWidth, VirtualView.MaximumWidth);
				double constrainedHeight = ViewHandlerExtensions.ResolveConstraints(intrinsicHeight, VirtualView.Height, VirtualView.MinimumHeight, VirtualView.MaximumHeight);

				// On iOS/MacCatalyst 26, setting SearchBar height below its intrinsic size can shrink only the background
				// while the internal UITextField keeps its native size (platform limitation). Clamp height to the intrinsic minimum.
				if (OperatingSystem.IsIOSVersionAtLeast(26) || OperatingSystem.IsMacCatalystVersionAtLeast(26))
				{
					constrainedHeight = Math.Max(constrainedHeight, intrinsicHeight);
				}

				return new Size(constrainedWidth, constrainedHeight);
			}

			return base.GetDesiredSize(widthConstraint, heightConstraint);
		}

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
			var elementHandler = (IElementHandler)handler;
			if (!ReferenceEquals(elementHandler.VirtualView, searchBar) ||
				elementHandler.PlatformView is not MauiSearchBar platformView)
				return;

			var attachmentVersion = platformView.AttachmentVersion;
			platformView.UpdateText(searchBar);
			UpdateTextFormattingAndVisibility(handler, searchBar, platformView, attachmentVersion);
		}

		internal static void UpdateTextFormattingAndVisibility(ISearchBarHandler handler, ISearchBar searchBar, MauiSearchBar platformView, int attachmentVersion)
		{
			// Both assigning and truncating native text can invoke a visibility customization.
			var elementHandler = (IElementHandler)handler;
			if (!IsCurrentAttachment())
				return;

			MapFormatting(handler, searchBar);

			if (IsCurrentAttachment())
				handler.UpdateValue(nameof(ISearchBarClearButtonVisibility.ClearButtonVisibility));

			bool IsCurrentAttachment() => platformView.AttachmentVersion == attachmentVersion &&
				ReferenceEquals(elementHandler.PlatformView, platformView) && ReferenceEquals(elementHandler.VirtualView, searchBar);
		}

		public static void MapPlaceholder(ISearchBarHandler handler, ISearchBar searchBar)
		{
			handler.PlatformView?.UpdatePlaceholder(searchBar, handler.QueryEditor);
		}

		public static void MapPlaceholderColor(ISearchBarHandler handler, ISearchBar searchBar)
		{
			handler.PlatformView?.UpdatePlaceholder(searchBar, handler.QueryEditor);
		}

		public static void MapFont(ISearchBarHandler handler, ISearchBar searchBar)
		{
			var fontManager = handler.GetRequiredService<IFontManager>();

			handler.QueryEditor?.UpdateFont(searchBar, fontManager);
		}

		public static void MapHorizontalTextAlignment(ISearchBarHandler handler, ISearchBar searchBar)
		{
			handler.QueryEditor?.UpdateHorizontalTextAlignment(searchBar);
		}

		public static void MapVerticalTextAlignment(ISearchBarHandler handler, ISearchBar searchBar)
		{
			handler.PlatformView?.UpdateVerticalTextAlignment(searchBar, handler?.QueryEditor);
		}

		public static void MapCharacterSpacing(ISearchBarHandler handler, ISearchBar searchBar)
		{
			handler.QueryEditor?.UpdateCharacterSpacing(searchBar);
		}

		public static void MapFormatting(ISearchBarHandler handler, ISearchBar searchBar)
		{
			// Update all of the attributed text formatting properties
			handler.QueryEditor?.UpdateCharacterSpacing(searchBar);

			// Setting any of those may have removed text alignment settings,
			// so we need to make sure those are applied, too
			handler.QueryEditor?.UpdateHorizontalTextAlignment(searchBar);

			// We also update MaxLength which depends on the text
			handler.PlatformView?.UpdateMaxLength(searchBar);
		}

		public static void MapTextColor(ISearchBarHandler handler, ISearchBar searchBar)
		{
			if (handler is SearchBarHandler platformHandler)
				handler.QueryEditor?.UpdateTextColor(searchBar);
		}

		public static void MapIsTextPredictionEnabled(ISearchBarHandler handler, ISearchBar searchBar)
		{
			handler.PlatformView?.UpdateIsTextPredictionEnabled(searchBar, handler?.QueryEditor);
		}

		public static void MapIsSpellCheckEnabled(ISearchBarHandler handler, ISearchBar searchBar)
		{
			handler.PlatformView?.UpdateIsSpellCheckEnabled(searchBar, handler?.QueryEditor);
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
			handler.QueryEditor?.UpdateCursorPosition(searchBar, ((IElementHandler)handler).PlatformView as MauiSearchBar);
		}

		public static void MapSelectionLength(ISearchBarHandler handler, ISearchBar searchBar)
		{
			handler.QueryEditor?.UpdateSelectionLength(searchBar, ((IElementHandler)handler).PlatformView as MauiSearchBar);
		}

		public static void MapCancelButtonColor(ISearchBarHandler handler, ISearchBar searchBar)
		{
			handler.PlatformView?.UpdateCancelButtonColor(searchBar);
		}

		/// <summary>
		/// Maps the search bar's cancel and clear button visibility.
		/// </summary>
		/// <param name="handler">The search bar handler.</param>
		/// <param name="searchBar">The search bar.</param>
		public static void MapClearButtonVisibility(ISearchBarHandler handler, ISearchBar searchBar)
		{
			var elementHandler = (IElementHandler)handler;
			if (!ReferenceEquals(elementHandler.VirtualView, searchBar) ||
				elementHandler.PlatformView is not MauiSearchBar platformView)
				return;

			var visibilityOverride = searchBar.GetClearButtonVisibilityOverride();
			platformView.UpdateClearButtonMode(visibilityOverride);
			var visibilityChanged = platformView.ApplyCancelButtonVisibility(searchBar.ShouldShowCancelButton(), visibilityOverride.HasValue);
			if (platformView.ShowsCancelButton &&
				(visibilityChanged || (searchBar.CancelButtonColor is not null && platformView.HasStaleCancelButtonOverlay())))
			{
				handler.UpdateValue(nameof(ISearchBar.CancelButtonColor));

				// The nested mapper can disconnect the handler or change its attachment.
				if (!ReferenceEquals(elementHandler.PlatformView, platformView) ||
					!ReferenceEquals(elementHandler.VirtualView, searchBar))
				{
					return;
				}
			}

			platformView.UpdateClearButtonVisibility(searchBar);
		}

		internal static void MapSearchIconColor(ISearchBarHandler handler, ISearchBar searchBar)
		{
			handler.PlatformView?.UpdateSearchIcon(searchBar);
		}
		public static void MapKeyboard(ISearchBarHandler handler, ISearchBar searchBar)
		{
			handler.PlatformView?.UpdateKeyboard(searchBar);
		}

		public static void MapReturnType(ISearchBarHandler handler, ISearchBar searchBar)
		{
			handler.PlatformView?.UpdateReturnType(searchBar);
		}

		void UpdateButtonVisibility()
		{
			UpdateValue(nameof(ISearchBarClearButtonVisibility.ClearButtonVisibility));
		}

		class MauiSearchBarProxy
		{
			WeakReference<SearchBarHandler>? _handler;
			AttachmentSubscription? _attachment;

			ISearchBar? VirtualView => Handler is SearchBarHandler handler
				? ((IViewHandler)handler).VirtualView as ISearchBar
				: null;

			SearchBarHandler? Handler => _handler is not null && _handler.TryGetTarget(out var h) ? h : null;

			public void Connect(SearchBarHandler handler, MauiSearchBar platformView)
			{
				_handler = new(handler);

				SubscribeToAttachmentEvents(platformView, handler.QueryEditor);
				platformView.TextSetOrChanged += OnTextPropertySet;
				platformView.OnMovedToWindow += OnMovedToWindow;
				platformView.ShouldChangeTextInRange += ShouldChangeText;
				platformView.OnEditingStarted += OnEditingStarted;
				platformView.OnEditingStopped += OnEditingStopped;
				platformView.SelectionChanged += OnSelectionChanged;
			}

			public void Disconnect(MauiSearchBar platformView)
			{
				_handler = null;

				UnsubscribeFromAttachmentEvents(platformView);
				platformView.TextSetOrChanged -= OnTextPropertySet;
				platformView.ShouldChangeTextInRange -= ShouldChangeText;
				platformView.OnMovedToWindow -= OnMovedToWindow;
				platformView.OnEditingStarted -= OnEditingStarted;
				platformView.OnEditingStopped -= OnEditingStopped;
				platformView.SelectionChanged -= OnSelectionChanged;
			}

			void OnMovedToWindow(object? sender, EventArgs e)
			{
				// The cancel button doesn't exist until the control has moved to the window
				// so we fire this off again so it can set the color
				if (Handler is SearchBarHandler handler)
				{
					if (sender is MauiSearchBar { ShowsCancelButton: true })
						handler.UpdateValue(nameof(ISearchBar.CancelButtonColor));

					handler.UpdateValue(nameof(ISearchBarClearButtonVisibility.ClearButtonVisibility));
				}
			}

			public void SubscribeToAttachmentEvents(MauiSearchBar platformView, UITextField? editor)
			{
				UnsubscribeFromAttachmentEvents(platformView);

				// An earlier native subscriber can replace the attachment while the outgoing delegate is in flight.
				_attachment = new(this, editor);
				platformView.CancelButtonClicked += _attachment.OnCancelClicked;
				platformView.SearchButtonClicked += _attachment.OnSearchButtonClicked;
				if (editor is not null)
					editor.EditingChanged += _attachment.EditingChanged;
			}

			void UnsubscribeFromAttachmentEvents(MauiSearchBar platformView)
			{
				if (_attachment is not { } attachment)
					return;

				_attachment = null;
				platformView.CancelButtonClicked -= attachment.OnCancelClicked;
				platformView.SearchButtonClicked -= attachment.OnSearchButtonClicked;
				if (attachment.Editor is { } editor)
					editor.EditingChanged -= attachment.EditingChanged;
			}

			sealed class AttachmentSubscription
			{
				readonly MauiSearchBarProxy _proxy;

				public AttachmentSubscription(MauiSearchBarProxy proxy, UITextField? editor)
				{
					_proxy = proxy;
					Editor = editor;
					if (editor is not null)
						EditingChanged = OnEditingChanged;
				}

				public UITextField? Editor { get; }
				public EventHandler? EditingChanged { get; }

				bool IsCurrent => ReferenceEquals(_proxy._attachment, this);

				ISearchBar? GetVirtualView(object? sender) =>
					IsCurrent &&
					sender is MauiSearchBar platformView &&
					_proxy.Handler is SearchBarHandler handler &&
					ReferenceEquals(((IElementHandler)handler).PlatformView, platformView)
						? ((IViewHandler)handler).VirtualView as ISearchBar
						: null;

				public void OnCancelClicked(object? sender, EventArgs args)
				{
					if (GetVirtualView(sender) is ISearchBar virtualView)
						virtualView.Text = string.Empty;
				}

				public void OnSearchButtonClicked(object? sender, EventArgs args) =>
					GetVirtualView(sender)?.SearchButtonPressed();

				void OnEditingChanged(object? sender, EventArgs args)
				{
					if (!IsCurrent || sender is not UITextField editor || !ReferenceEquals(Editor, editor) ||
						_proxy.Handler is not SearchBarHandler handler || !ReferenceEquals(handler.QueryEditor, editor) ||
						((IViewHandler)handler).VirtualView is not ISearchBar virtualView)
						return;

					virtualView.UpdateText(editor.Text);

					if (IsCurrent)
						handler.UpdateButtonVisibility();
				}
			}

			void OnTextPropertySet(object? sender, UISearchBarTextChangedEventArgs a)
			{
				if (sender is not MauiSearchBar { IsTextNotificationCurrent: true } platformView ||
					Handler is not SearchBarHandler handler ||
					!ReferenceEquals(((IElementHandler)handler).PlatformView, platformView) ||
					((IViewHandler)handler).VirtualView is not ISearchBar virtualView)
					return;

				virtualView.UpdateText(a.SearchText);
				handler.UpdateButtonVisibility();
			}

			bool ShouldChangeText(UISearchBar searchBar, NSRange range, string text)
			{
				var newLength = searchBar?.Text?.Length + text.Length - range.Length;
				return newLength <= VirtualView?.MaxLength;
			}

			void OnEditingStarted(object? sender, EventArgs e) => UpdateFocus(sender, true);

			void UpdateFocus(object? sender, bool isFocused)
			{
				if (sender is not MauiSearchBar platformView || Handler is not SearchBarHandler handler ||
					!ReferenceEquals(((IElementHandler)handler).PlatformView, platformView) ||
					VirtualView is not ISearchBar virtualView || virtualView.IsFocused == isFocused ||
					handler.QueryEditor is not UITextField editor || editor.IsFirstResponder != isFocused)
					return;

				var attachmentVersion = platformView.AttachmentVersion;
				virtualView.IsFocused = isFocused;

				if (platformView.AttachmentVersion == attachmentVersion && editor.IsFirstResponder == isFocused)
					handler.UpdateButtonVisibility();
			}

			void OnSelectionChanged(object? sender, EventArgs e)
			{
				if (Handler is SearchBarHandler handler && VirtualView is ISearchBar virtualView)
				{
					var editor = handler.QueryEditor;
					if (editor != null && editor.SelectedTextRange != null && editor.IsFirstResponder)
					{
						var cursorPosition = editor.GetCursorPosition();
						var selectedTextLength = editor.GetSelectedTextLength();

						if (virtualView.CursorPosition != cursorPosition)
						{
							virtualView.CursorPosition = cursorPosition;
						}

						if (virtualView.SelectionLength != selectedTextLength)
						{
							virtualView.SelectionLength = selectedTextLength;
						}
					}
				}
			}

			void OnEditingStopped(object? sender, EventArgs e) => UpdateFocus(sender, false);
		}
	}
}
