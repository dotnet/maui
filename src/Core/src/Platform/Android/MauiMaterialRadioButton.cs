using Android.Content.PM;
using Android.Content.Res;
using Google.Android.Material.RadioButton;

namespace Microsoft.Maui.Platform;

internal sealed class MauiMaterialRadioButton(MauiMaterialContextThemeWrapper context) : MaterialRadioButton(context), IMaterialCompoundButton
{
	UiMode _nightMode = context.Resources?.Configuration?.UiMode & UiMode.NightMask ?? default;
	MauiAppCompatActivity? _activity;

	protected override void OnConfigurationChanged(Configuration? newConfig)
	{
		base.OnConfigurationChanged(newConfig);
		UpdateThemeTint(newConfig);
	}

	protected override void OnAttachedToWindow()
	{
		base.OnAttachedToWindow();
		_activity = context.GetActivity() as MauiAppCompatActivity;
		_activity?.AddMaterialCompoundButton(this);
		UpdateThemeTint(Context?.Resources?.Configuration);
	}

	protected override void OnDetachedFromWindow()
	{
		_activity?.RemoveMaterialCompoundButton(this);
		_activity = null;
		base.OnDetachedFromWindow();
	}

	void IMaterialCompoundButton.UpdateThemeTints(Configuration configuration) => UpdateThemeTint(configuration);

	void UpdateThemeTint(Configuration? config)
	{
		if (config is null || (config.UiMode & UiMode.NightMask) == _nightMode)
			return;

		_nightMode = config.UiMode & UiMode.NightMask;

		// Read the indicator tint from a fresh theme and the same Material widget style.
		using var theme = new MauiMaterialContextThemeWrapper(context.BaseContext ?? context);
		using var themedRadioButton = new MaterialRadioButton(theme);
		ButtonTintList = themedRadioButton.ButtonTintList;
	}
}
