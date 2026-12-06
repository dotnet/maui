using Android.Content;
using Android.Views;
using Android.Views.InputMethods;
using Android.Widget;
using Java.IO;
using SearchView = AndroidX.AppCompat.Widget.SearchView;

namespace Microsoft.Maui.Platform
{
	public class MauiSearchView : SearchView
	{
		internal EditText? NativeQueryEditor { get; }
		internal ImageView? NativeCancelButton { get; }
		internal EditText? _queryEditor;
		internal bool PreserveMappedCancelButtonVisibility { get; set; }

		internal bool IsNativeQueryEditorFocused =>
			(NativeQueryEditor ?? _queryEditor) is { HasFocus: true };

		public MauiSearchView(Context context) : base(context)
		{
			// A custom SearchView layout may have other EditText descendants.
			NativeQueryEditor = FindViewById<EditText>(Resource.Id.search_src_text);
			var searchCloseButtonIdentifier = Resource.Id.search_close_btn;
			if (searchCloseButtonIdentifier > 0)
				NativeCancelButton = FindViewById<ImageView>(searchCloseButtonIdentifier);
			Initialize();
		}

		void Initialize()
		{
			SetIconifiedByDefault(false);
			MaxWidth = int.MaxValue;

			_queryEditor = this.GetFirstChildOfType<EditText>();

			// Disable Android's built-in instance state saving on the internal EditText
			// to prevent query text from being incorrectly restored across multiple
			// SearchView instances during navigation. The EditText shares a fixed
			// resource ID (search_src_text) across all SearchViews, causing state
			// to bleed between instances.
			if (_queryEditor is not null)
			{
				_queryEditor.SaveEnabled = false;
				_queryEditor.EnsureNoFullscreenFlag();
			}

			if (_queryEditor?.LayoutParameters is LinearLayout.LayoutParams layoutParams)
			{
				layoutParams.Height = LinearLayout.LayoutParams.MatchParent;
				layoutParams.Gravity = GravityFlags.FillVertical;
			}

			NativeCancelButton?.SetMinimumWidth((int?)Context?.ToPixels(44) ?? 0);
		}

		protected override void OnLayout(bool changed, int left, int top, int right, int bottom)
		{
			var cancelButton = PreserveMappedCancelButtonVisibility ? this.GetCancelButton() : null;
			var visibility = cancelButton?.Visibility;

			base.OnLayout(changed, left, top, right, bottom);

			// SearchView may reapply its default visibility while laying out. Preserve
			// the value produced by the complete mapper chain, including app customizations.
			if (PreserveMappedCancelButtonVisibility && visibility is ViewStates desiredVisibility && cancelButton is not null &&
				cancelButton.Visibility != desiredVisibility)
				cancelButton.Visibility = desiredVisibility;
		}
	}
}
