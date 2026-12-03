using System;
using Android.Content;
using Android.Runtime;
using Google.Android.Material.CheckBox;

namespace Microsoft.Maui.Platform
{
	/// <summary>Routes native checkbox activation through the managed three-state cycle.</summary>
	internal class MauiTriStateCheckBox : MaterialCheckBox
	{
		public MauiTriStateCheckBox(Context context) : base(context)
		{
			SoundEffectsEnabled = false;
			this.SetClipToOutline(true);

			// Legacy themes need the Material icon layer to render the indeterminate dash.
			if (ButtonIconDrawable is null)
			{
				SetButtonDrawable(Resource.Drawable.mtrl_checkbox_button);
				SetButtonIconDrawableResource(Resource.Drawable.mtrl_checkbox_button_icon);
				ButtonIconTintList ??= AndroidX.AppCompat.Content.Res.AppCompatResources.GetColorStateList(
					context, Resource.Color.m3_checkbox_button_icon_tint);
			}
		}

		protected MauiTriStateCheckBox(IntPtr javaReference, JniHandleOwnership transfer) : base(javaReference, transfer)
		{
		}

		internal event EventHandler? ToggleRequested;

		public override void Toggle()
		{
			if (ToggleRequested is { } handler)
			{
				handler(this, EventArgs.Empty);
			}
			else
			{
				base.Toggle();
			}
		}
	}
}
