using Microsoft.Maui.Graphics;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Microsoft.Maui.Platform
{
	public static class CheckBoxExtensions
	{
		public static void UpdateIsChecked(this CheckBox platformCheckBox, ICheckBox check)
		{
			platformCheckBox.IsChecked = check.IsChecked;
		}

		public static void UpdateForeground(this CheckBox platformCheckBox, ICheckBox check) =>
			platformCheckBox.UpdateCheckBoxForeground(check.Foreground, _tintColorResourceKeys);

		internal static void UpdateCheckBoxForeground(this CheckBox platformCheckBox, Paint? foreground, string[] tintColorResourceKeys)
		{
			var tintBrush = foreground?.ToPlatform();

			if (tintBrush == null)
			{
				platformCheckBox.Resources.RemoveKeys(tintColorResourceKeys);
				platformCheckBox.Foreground = null;
			}
			else
			{
				platformCheckBox.Resources.SetValueForAllKey(tintColorResourceKeys, tintBrush);
				platformCheckBox.Foreground = tintBrush;
			}

			platformCheckBox.RefreshThemeResources();
		}

		// ResourceKeys controlling the stroke and the checked fill color of the CheckBox.
		// https://docs.microsoft.com/en-us/windows/winui/api/microsoft.ui.xaml.controls.checkbox?view=winui-3.0#control-style-and-template
		static readonly string[] _tintColorResourceKeys =
		{
			"CheckBoxCheckBackgroundFillChecked",
			"CheckBoxCheckBackgroundFillCheckedPointerOver",
			"CheckBoxCheckBackgroundFillCheckedPressed",
			"CheckBoxCheckBackgroundFillCheckedDisabled",
			"CheckBoxCheckBackgroundStrokeUnchecked",
			"CheckBoxCheckBackgroundStrokeUncheckedPointerOver",
			"CheckBoxCheckBackgroundStrokeUncheckedPressed",
			"CheckBoxCheckBackgroundStrokeUncheckedDisabled",
			"CheckBoxCheckBackgroundStrokeChecked",
			"CheckBoxCheckBackgroundStrokeCheckedPointerOver",
			"CheckBoxCheckBackgroundStrokeCheckedPressed",
			"CheckBoxCheckBackgroundStrokeCheckedDisabled",
			"CheckBoxCheckBackgroundStrokeIndeterminate",
			"CheckBoxCheckBackgroundStrokeIndeterminatePointerOver",
			"CheckBoxCheckBackgroundStrokeIndeterminatePressed",
			"CheckBoxCheckBackgroundStrokeIndeterminateDisabled",
		};

		internal static readonly string[] TriStateTintColorResourceKeys =
		[
			.. _tintColorResourceKeys,
			"CheckBoxCheckBackgroundFillIndeterminate",
			"CheckBoxCheckBackgroundFillIndeterminatePointerOver",
			"CheckBoxCheckBackgroundFillIndeterminatePressed",
			"CheckBoxCheckBackgroundFillIndeterminateDisabled",
		];
	}
}