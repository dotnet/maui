using System;
using Android.Content;
using Android.Content.Res;
using Android.Graphics;
using Android.Runtime;
using Google.Android.Material.CheckBox;

namespace Microsoft.Maui.Platform
{
	/// <summary>Routes native checkbox activation through the managed three-state cycle.</summary>
	/// <remarks>Android platform view factories for the tri-state checkbox can return this view or a subclass.</remarks>
	public class MauiTriStateCheckBox : MaterialCheckBox
	{
		/// <summary>Creates a native tri-state checkbox using the supplied Android context.</summary>
		public MauiTriStateCheckBox(Context context) : base(context)
		{
			SoundEffectsEnabled = false;

			// Replace only the stock legacy button; a custom button can draw its own glyphs.
			if (ButtonIconDrawable is null && (ButtonDrawable is null || UsesLegacyButton(Context ?? context)))
			{
				SetButtonDrawable(Resource.Drawable.mtrl_checkbox_button);
				SetButtonIconDrawableResource(Resource.Drawable.mtrl_checkbox_button_icon);
				ButtonIconTintList ??= AndroidX.AppCompat.Content.Res.AppCompatResources.GetColorStateList(
					context, Resource.Color.m3_checkbox_button_icon_tint);
			}
		}

		static bool UsesLegacyButton(Context context)
		{
			using var attributes = context.ObtainStyledAttributes(null,
				[global::Android.Resource.Attribute.Button, Resource.Attribute.buttonCompat],
				Resource.Attribute.checkboxStyle, Resource.Style.Widget_MaterialComponents_CompoundButton_CheckBox);
			try
			{
				int compatButton = attributes.GetResourceId(1, 0);
				if (compatButton != 0)
					return compatButton == Resource.Drawable.abc_btn_check_material_anim;

				int button = attributes.GetResourceId(0, 0);
				return button != 0 && button == Resources.System?.GetIdentifier("btn_check_material_anim", "drawable", "android");
			}
			finally
			{
				attributes.Recycle();
			}
		}

		/// <inheritdoc/>
		protected MauiTriStateCheckBox(IntPtr javaReference, JniHandleOwnership transfer) : base(javaReference, transfer)
		{
		}

		internal event EventHandler? ToggleRequested;

		internal PorterDuff.Mode? GetMaterialButtonTintMode()
		{
			// MaterialCheckBox writes ButtonTintMode to AppCompat, not the framework tint slot.
#pragma warning disable XAOBS001 // Read the same slot as MaterialCheckBox's setter.
			return SupportButtonTintMode;
#pragma warning restore XAOBS001
		}

		/// <inheritdoc/>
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
