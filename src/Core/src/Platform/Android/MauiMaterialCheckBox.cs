using Android.Content.PM;
using Android.Content.Res;
using Google.Android.Material.CheckBox;

namespace Microsoft.Maui.Platform;

internal sealed class MauiMaterialCheckBox(MauiMaterialContextThemeWrapper context) : MaterialCheckBox(context), IMaterialCompoundButton
{
	UiMode _nightMode = context.Resources?.Configuration?.UiMode & UiMode.NightMask ?? default;
	MauiAppCompatActivity? _activity;

	internal bool UsesThemeButtonTint { get; set; }
	internal ColorStateList? ThemeButtonTint { get; private set; }

	protected override void OnConfigurationChanged(Configuration? newConfig)
	{
		base.OnConfigurationChanged(newConfig);
		UpdateThemeTints(newConfig);
	}

	protected override void OnAttachedToWindow()
	{
		base.OnAttachedToWindow();
		_activity = context.GetActivity() as MauiAppCompatActivity;
		_activity?.AddMaterialCompoundButton(this);
		UpdateThemeTints(Context?.Resources?.Configuration);
	}

	protected override void OnDetachedFromWindow()
	{
		_activity?.RemoveMaterialCompoundButton(this);
		_activity = null;
		base.OnDetachedFromWindow();
	}

	void IMaterialCompoundButton.UpdateThemeTints(Configuration configuration) => UpdateThemeTints(configuration);

	void UpdateThemeTints(Configuration? config)
	{
		if (config is null || (config.UiMode & UiMode.NightMask) == _nightMode)
			return;

		_nightMode = config.UiMode & UiMode.NightMask;

		// Both default tints are resolved when the Material view is constructed.
		using var theme = new MauiMaterialContextThemeWrapper(context.BaseContext ?? context);
		using var themedCheckBox = new MaterialCheckBox(theme);
		ButtonIconTintList = themedCheckBox.ButtonIconTintList;
		ThemeButtonTint = themedCheckBox.ButtonTintList;
		if (UsesThemeButtonTint && ThemeButtonTint is not null)
			ButtonTintList = ThemeButtonTint;
	}
}
