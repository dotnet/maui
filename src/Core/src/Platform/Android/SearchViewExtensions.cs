using System;
using System.Runtime.CompilerServices;
using Android.Content;
using Android.Content.Res;
using Android.Graphics;
using Android.Graphics.Drawables;
using Android.Runtime;
using Android.Text;
using Android.Util;
using Android.Views;
using Android.Views.InputMethods;
using Android.Widget;
using Google.Android.Material.TextField;
using static Android.Content.Res.Resources;
using AAttribute = Android.Resource.Attribute;
using SearchView = AndroidX.AppCompat.Widget.SearchView;

namespace Microsoft.Maui.Platform
{
	public static class SearchViewExtensions
	{
		static readonly int[] s_DisabledState = [-AAttribute.StateEnabled];
		static readonly int[] s_EnabledState = [AAttribute.StateEnabled];
		static readonly ConditionalWeakTable<SearchView, CloseButtonVisibilityOverride> s_closeButtonOverrides = new();

		sealed class CloseButtonVisibilityOverride(ImageView button, ViewStates nativeVisibility, ViewStates appliedVisibility, bool hasQuery)
		{
			internal ImageView Button { get; } = button;
			internal ViewStates NativeVisibility = nativeVisibility;
			internal ViewStates AppliedVisibility = appliedVisibility;
			internal bool HasQuery = hasQuery;
		}

		public static void UpdateText(this SearchView searchView, ISearchBar searchBar) =>
			searchView.UpdateQueryText(searchBar.Text);

		internal static void UpdateQueryText(this SearchView searchView, string? query)
		{
			// Setting the same query again would move the cursor to the end and drop the selection
			if ((searchView.Query ?? string.Empty) == (query ?? string.Empty))
				return;

			searchView.SetQuery(query, false);
		}

		public static void UpdatePlaceholder(this SearchView searchView, ISearchBar searchBar)
		{
			searchView.QueryHint = searchBar.Placeholder;
		}

		public static void UpdatePlaceholderColor(this SearchView searchView, ISearchBar searchBar, ColorStateList? defaultPlaceholderColor, EditText? editText = null)
		{
			editText ??= searchView.GetFirstChildOfType<EditText>();

			if (editText is null)
				return;

			if (searchBar?.PlaceholderColor is Graphics.Color placeholderTextColor)
			{
				if (PlatformInterop.CreateEditTextColorStateList(editText.HintTextColors, placeholderTextColor.ToPlatform()) is ColorStateList c)
				{
					editText.SetHintTextColor(c);
				}
			}
			else if (TryGetDefaultStateColor(searchView, AAttribute.TextColorHint, out var color))
			{
				editText.SetHintTextColor(color);

				var searchMagIconImage = searchView.FindViewById<ImageView>(Resource.Id.search_mag_icon);
				SafeSetTint(searchMagIconImage, color);
			}
		}

		internal static void UpdateTextColor(this SearchView searchView, ITextStyle entry)
		{
			if (TryGetDefaultStateColor(searchView, AAttribute.TextColorPrimary, out var color) &&
				searchView.GetFirstChildOfType<EditText>() is EditText editText)
			{
				if (entry.TextColor is null)
					editText.SetTextColor(color);

				var searchMagIconImage = searchView.FindViewById<ImageView>(Resource.Id.search_mag_icon);
				SafeSetTint(searchMagIconImage, color);
			}
		}

		public static void UpdateFont(this SearchView searchView, ISearchBar searchBar, IFontManager fontManager, EditText? editText = null)
		{
			editText ??= searchView.GetFirstChildOfType<EditText>();

			if (editText == null)
				return;

			editText.UpdateFont(searchBar, fontManager);
		}

		public static void UpdateVerticalTextAlignment(this SearchView searchView, ISearchBar searchBar)
		{
			searchView.UpdateVerticalTextAlignment(searchBar, null);
		}

		public static void UpdateVerticalTextAlignment(this SearchView searchView, ISearchBar searchBar, EditText? editText)
		{
			editText ??= searchView.GetFirstChildOfType<EditText>();

			if (editText == null)
				return;

			editText.UpdateVerticalAlignment(searchBar.VerticalTextAlignment, TextAlignment.Center.ToVerticalGravityFlags());
		}

		public static void UpdateMaxLength(this SearchView searchView, ISearchBar searchBar)
		{
			searchView.UpdateMaxLength(searchBar.MaxLength, null);
		}

		public static void UpdateMaxLength(this SearchView searchView, ISearchBar searchBar, EditText? editText)
		{
			searchView.UpdateMaxLength(searchBar.MaxLength, editText);
		}

		public static void UpdateMaxLength(this SearchView searchView, int maxLength, EditText? editText)
		{
			editText ??= searchView.GetFirstChildOfType<EditText>();
			editText?.SetLengthFilter(maxLength);

			var query = searchView.Query;
			var trimmedQuery = query.TrimToMaxLength(maxLength);

			if (query != trimmedQuery)
			{
				searchView.SetQuery(trimmedQuery, false);
			}
		}

		public static void UpdateIsReadOnly(this EditText editText, ISearchBar searchBar)
		{
			editText.SetInputType(searchBar);
			editText.SetCursorVisible(!searchBar.IsReadOnly);
		}

		internal static void UpdateCancelButtonState(this SearchView searchView, ISearchBar searchBar)
		{
			var cancelButton = searchView.GetCancelButton();
			if (cancelButton is not null)
			{
				cancelButton.Enabled = !searchBar.IsReadOnly;
			}
		}

		internal static void UpdateCancelButtonVisibility(this SearchView searchView, ISearchBar searchBar)
		{
			var mode = searchBar.GetClearButtonVisibilityOverride();
			if (mode is null)
			{
				searchView.RestoreCancelButtonVisibility();
				return;
			}

			s_closeButtonOverrides.TryGetValue(searchView, out var previousOverride);
			var allowsCancelButton = mode == ClearButtonVisibility.WhileEditing && searchBar.IsFocused;
			if (searchView is MauiSearchView mauiSearchView)
				mauiSearchView.PreserveMappedCancelButtonVisibility = !allowsCancelButton;

			var cancelButton = searchView.GetCancelButton();
			if (previousOverride is not null && !ReferenceEquals(previousOverride.Button, cancelButton))
			{
				ReleaseCancelButtonOverride(searchView, previousOverride);
				previousOverride = null;
			}

			if (cancelButton is null)
				return;

			var hasQuery = HasQuery(searchView);
			var visibility = cancelButton.Visibility;

			var desiredVisibility = allowsCancelButton && hasQuery
				? ViewStates.Visible
				: ViewStates.Gone;

			if (previousOverride is not null)
			{
				// AppCompat or the app can update the button while the override is active.
				if (hasQuery != previousOverride.HasQuery || visibility != previousOverride.AppliedVisibility)
					previousOverride.NativeVisibility = visibility;
				previousOverride.AppliedVisibility = desiredVisibility;
				previousOverride.HasQuery = hasQuery;
			}
			else if (visibility != desiredVisibility)
				s_closeButtonOverrides.Add(searchView, new(cancelButton, visibility, desiredVisibility, hasQuery));

			if (visibility != desiredVisibility)
				cancelButton.Visibility = desiredVisibility;
		}

		internal static void RestoreCancelButtonVisibility(this SearchView searchView)
		{
			if (searchView is MauiSearchView mauiSearchView)
				mauiSearchView.PreserveMappedCancelButtonVisibility = false;

			if (s_closeButtonOverrides.TryGetValue(searchView, out var previousOverride))
				ReleaseCancelButtonOverride(searchView, previousOverride);
		}

		static void ReleaseCancelButtonOverride(SearchView searchView, CloseButtonVisibilityOverride previousOverride)
		{
			s_closeButtonOverrides.Remove(searchView);
			if (previousOverride.Button.IsAlive() &&
				previousOverride.Button.Visibility == previousOverride.AppliedVisibility &&
				previousOverride.AppliedVisibility != previousOverride.NativeVisibility &&
				HasQuery(searchView) == previousOverride.HasQuery)
			{
				previousOverride.Button.Visibility = previousOverride.NativeVisibility;
			}
		}

		static bool HasQuery(SearchView searchView) =>
			(searchView is MauiSearchView mauiSearchView && searchView.GetType() == typeof(MauiSearchView)
				? mauiSearchView.NativeQueryEditor
				: searchView.FindViewById<EditText>(Resource.Id.search_src_text)) is EditText editor
				? editor.Length() > 0
				: !string.IsNullOrEmpty(searchView.Query);

		public static void UpdateCancelButtonColor(this SearchView searchView, ISearchBar searchBar)
		{
			var cancelButton = searchView.GetCancelButton();
			if (cancelButton?.Drawable is not null)
			{
				if (cancelButton.Enabled)
				{
					if (searchBar.CancelButtonColor is not null)
					{
						SafeSetTint(cancelButton, searchBar.CancelButtonColor.ToPlatform());
					}
					else if (TryGetDefaultStateColor(searchView, AAttribute.TextColorPrimary, out var color))
					{
						SafeSetTint(cancelButton, color);
					}
				}
				else
				{
					cancelButton.Drawable.ClearColorFilter();
				}
			}
		}

		internal static void UpdateSearchIconColor(this SearchView searchView, ISearchBar searchBar)
		{
			if (searchView.Resources is null)
				return;

			var searchIconIdentifier = Resource.Id.search_mag_icon;

			if (searchIconIdentifier > 0)
			{
				var image = searchView.FindViewById<ImageView>(searchIconIdentifier);

				if (image?.Drawable is not null)
				{
					if (searchBar.SearchIconColor is not null)
					{
						SafeSetTint(image, searchBar.SearchIconColor.ToPlatform());
					}
					else if (TryGetDefaultStateColor(searchView, AAttribute.TextColorPrimary, out var color))
					{
						SafeSetTint(image, color);
					}
				}
			}
		}

		internal static ImageView? GetCancelButton(this SearchView searchView)
		{
			// A custom SearchView subclass can replace its inflated parts.
			if (searchView is MauiSearchView mauiSearchView && searchView.GetType() == typeof(MauiSearchView))
				return mauiSearchView.NativeCancelButton;

			if (searchView.Resources is null)
			{
				return null;
			}

			var closeButtonId = Resource.Id.search_close_btn;
			if (closeButtonId <= 0)
			{
				return null;
			}

			return searchView.FindViewById<ImageView>(closeButtonId);
		}

		public static void UpdateIsTextPredictionEnabled(this SearchView searchView, ISearchBar searchBar, EditText? editText = null)
		{
			editText ??= searchView.GetFirstChildOfType<EditText>();

			// Read-only text has no InputType (see EditTextExtensions.SetInputType)
			if (editText == null || searchBar.IsReadOnly)
				return;

			if (searchBar.IsTextPredictionEnabled)
				editText.InputType |= InputTypes.TextFlagAutoCorrect;
			else
				editText.InputType &= ~InputTypes.TextFlagAutoCorrect;
		}

		public static void UpdateIsSpellCheckEnabled(this SearchView searchView, ISearchBar searchBar, EditText? editText = null)
		{
			editText ??= searchView.GetFirstChildOfType<EditText>();

			// Read-only text has no InputType (see EditTextExtensions.SetInputType)
			if (editText == null || searchBar.IsReadOnly)
				return;

			if (!searchBar.IsSpellCheckEnabled)
				editText.InputType |= InputTypes.TextFlagNoSuggestions;
			else
				editText.InputType &= ~InputTypes.TextFlagNoSuggestions;
		}

		public static void UpdateIsEnabled(this SearchView searchView, ISearchBar searchBar, EditText? editText = null)
		{
			editText ??= searchView.GetFirstChildOfType<EditText>();

			if (editText == null)
				return;

			editText?.Enabled = searchBar.IsEnabled;
		}

		public static void UpdateKeyboard(this SearchView searchView, ISearchBar searchBar)
		{
			searchView.SetInputType(searchBar);
		}

		public static void UpdateReturnType(this SearchView searchView, ISearchBar searchBar)
		{
			// Resolve the inner EditText once and reuse it to avoid two tree-walk calls.
			var editText = searchView.GetFirstChildOfType<EditText>();
			searchView.SetInputType(searchBar, editText);
			// Keep SearchView's own ImeOptions current (including NoFullscreen) so Android
			// doesn't re-propagate a stale stored value back to the EditText after
			// configuration changes or focus resets.
			searchView.ImeOptions = (int)((int)searchBar.ReturnType.ToPlatform() | (int)ImeFlags.NoFullscreen);
			// Also set directly on the inner EditText: SearchView.setImeOptions propagates to
			// the inner query EditText on most API levels, but does not reliably forward ImeFlags
			// (e.g., NoFullscreen) on older APIs. Writing to EditText directly and then calling
			// EnsureNoFullscreenFlag guarantees the flag is always present regardless of API level.
			if (editText is not null)
			{
				editText.ImeOptions = searchBar.ReturnType.ToPlatform();
				editText.EnsureNoFullscreenFlag();
			}
		}

		internal static void SetInputType(this SearchView searchView, ISearchBar searchBar, EditText? editText = null)
		{
			editText ??= searchView.GetFirstChildOfType<EditText>();

			if (editText == null)
				return;

			editText.SetInputType(searchBar);
		}

		static bool TryGetDefaultStateColor(SearchView searchView, int attribute, out Color color)
		{
			color = default;

			if (!OperatingSystem.IsAndroidVersionAtLeast(23))
				return false;

			if (searchView.Context?.Theme is not Theme theme)
				return false;

			using var ta = theme.ObtainStyledAttributes([attribute]);
			var cs = ta.GetColorStateList(0);
			if (cs is null)
				return false;

			var state = searchView.Enabled ? s_EnabledState : s_DisabledState;
			color = new Color(cs.GetColorForState(state, Color.Black));
			return true;
		}

		/// <summary>
		/// Safely applies tint to an ImageView's drawable by mutating it first.
		/// This prevents crashes when the drawable is shared across multiple views.
		/// </summary>
		/// <remarks>
		/// Android shares Drawable resources for memory efficiency. Modifying a shared
		/// drawable without calling Mutate() first causes race conditions and crashes.
		/// See: https://developer.android.com/reference/android/graphics/drawable/Drawable#mutate()
		/// </remarks>
		internal static void SafeSetTint(ImageView? imageView, Color color)
		{
			if (imageView?.Drawable is not Drawable drawable)
				return;

			var safe = drawable.Mutate();
			safe.SetTint(color);
			imageView?.SetImageDrawable(safe);
		}

		// material3 searchbar extension methods
		public static void UpdateText(this EditText editText, ISearchBar searchBar)
		{
			// Check if text is already the same to prevent unnecessary updates and TextWatcher loops
			var currentText = editText.Text ?? string.Empty;
			var newText = searchBar.Text ?? string.Empty;

			if (currentText == newText)
			{
				return;
			}

			editText.Text = newText;
		}

		public static void UpdateBackground(this TextInputLayout textInputLayout, ISearchBar searchBar)
		{
			var background = searchBar.Background;

			if (background is Microsoft.Maui.Graphics.SolidPaint solidPaint)
			{
				// For Material 3 filled TextInputLayout, use ColorStateList to maintain
				// the same background color across all states (enabled, disabled, focused)
				// This prevents Material Design from applying its default disabled state styling
				var platformColor = solidPaint.Color.ToPlatform();
				var colorInt = (int)platformColor;

				// Use the same color for both enabled and disabled states
				var colorStateList = ColorStateListExtensions.CreateEditText(colorInt, colorInt);

				textInputLayout.SetBoxBackgroundColorStateList(colorStateList);
			}
			else if (background is null)
			{
				// Clear the custom background and restore Material 3 default
				if (TryGetDefaultStateColor(textInputLayout, AAttribute.ColorBackground, out var defaultColor))
				{
					var colorInt = (int)defaultColor;
					var colorStateList = ColorStateListExtensions.CreateEditText(colorInt, colorInt);
					textInputLayout.SetBoxBackgroundColorStateList(colorStateList);
				}
			}
		}

		internal static void UpdateSearchIconColor(this TextInputLayout textInputLayout, ISearchBar searchBar)
		{
			// For TextInputLayout, the search icon is the start icon
			if (searchBar.SearchIconColor is not null)
			{
				var color = searchBar.SearchIconColor.ToPlatform();
				textInputLayout.SetStartIconTintList(ColorStateList.ValueOf(color));
			}
			else if (TryGetDefaultStateColor(textInputLayout, AAttribute.TextColorPrimary, out var defaultColor))
			{
				// Restore default theme color
				textInputLayout.SetStartIconTintList(ColorStateList.ValueOf(defaultColor));
			}
		}

		public static void UpdateCancelButtonColor(this TextInputLayout textInputLayout, ISearchBar searchBar)
		{
			// For TextInputLayout, the cancel/clear button is the end icon
			if (searchBar.CancelButtonColor is not null)
			{
				var color = searchBar.CancelButtonColor.ToPlatform();
				textInputLayout.SetEndIconTintList(ColorStateList.ValueOf(color));
			}
			else if (TryGetDefaultStateColor(textInputLayout, AAttribute.TextColorPrimary, out var defaultColor))
			{
				// Restore default theme color
				textInputLayout.SetEndIconTintList(ColorStateList.ValueOf(defaultColor));
			}
		}

		static bool TryGetDefaultStateColor(TextInputLayout textInputLayout, int attribute, out Color color)
		{
			color = default;

			if (!OperatingSystem.IsAndroidVersionAtLeast(23))
			{
				return false;
			}

			if (textInputLayout.Context?.Theme is not Theme theme)
			{
				return false;
			}

			using var ta = theme.ObtainStyledAttributes([attribute]);
			var cs = ta.GetColorStateList(0);
			if (cs is null)
			{
				return false;
			}

			var state = textInputLayout.Enabled ? s_EnabledState : s_DisabledState;
			color = new Color(cs.GetColorForState(state, Color.Black));
			return true;
		}

		public static void UpdateReturnType(this EditText editText, ISearchBar searchBar)
		{
			editText.ImeOptions = searchBar.ReturnType.ToPlatform();
			editText.EnsureNoFullscreenFlag();

			// Restart the input on the current focused EditText
			var imm = editText.Context?.GetSystemService(Context.InputMethodService)?.JavaCast<InputMethodManager>();
			imm?.RestartInput(editText);
		}

	}
}